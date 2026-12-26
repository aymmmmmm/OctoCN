using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;

[assembly: AssemblyTitle("OctoCN 简体中文安装工具 (热更自适应原生版)")]
[assembly: AssemblyDescription("OctoWoW Forever Hotfix-Resilient Native Simplified Chinese")]
[assembly: AssemblyVersion("5.5.12.2")]
[assembly: AssemblyFileVersion("5.5.12.2")]

// The picker describes the next action. Only the installer can approve a write.
internal enum EntryMode { Choose, Invalid, Download, Conflict, Legacy, Interrupted, Lost,
    Fresh, Addon, Active, Update, Manager, Unsupported, Recheck }

internal sealed partial class Installer {
    internal EntryMode EntryForWindow(bool setup) {
        if(!File.Exists(P(".octo-forever")) || !Directory.Exists(P("Data/data")))return EntryMode.Invalid;
        if(DownloadPending())return EntryMode.Download;
        var markers=Recoverable.Where(d=>File.Exists(P(d+"/active.txt")) || File.Exists(P(d+"/pending.txt"))).ToArray();
        if(markers.Length>1 || File.Exists(P("OctoCN_70938/active.json")) ||
            LegacyStores.Except(Recoverable).Any(d=>File.Exists(P(d+"/active.txt")) || File.Exists(P(d+"/pending.txt"))))
            return EntryMode.Conflict;
        if(markers.Length==1 && markers[0]!=Store)return EntryMode.Legacy;
        if(HasPending || (Installed && ReadState()!="installed"))return EntryMode.Interrupted;
        if(!File.Exists(P(Build)) || !File.Exists(P("_forever_/Wow.exe")))return EntryMode.Invalid;
        if(Installed){
            // Detect a return to the same original separately from a possible new build.
            // No full-volume scans or loss recording while the player edits the path.
            var plan=LoadPlan();
            string current=CascHash.Sha256File(P(Build));
            if(current==plan.NewFiles[Build])return EntryMode.Active;
            if(current==plan.OrigFiles[Build])return EntryMode.Lost;
            if(plan.BaseKey!=null && CascStoreReader.ActiveBuildKey(Root)==plan.BaseKey)return EntryMode.Lost;
        }
        if(!setup)return EntryMode.Manager;
        if(Installed)return EntryMode.Update;
        return Partial?EntryMode.Addon:EntryMode.Fresh;
    }
}

internal sealed class Window : Form {
    static readonly Color Gold = Color.FromArgb(255, 189, 85), TextWhite = Color.FromArgb(241, 244, 248),
        Dim = Color.FromArgb(181, 192, 209), Slate = Color.FromArgb(47, 60, 80);
    static readonly string Title = "OctoCN  /  简体中文 5.5.12.2（字体与插件兼容版）";

    static readonly Color Muted = Color.FromArgb(194,205,220), Inactive = Color.FromArgb(38,49,67);
    const TextFormatFlags SingleLine=TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter |
        TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
    sealed class ActionControl : Button {
        protected override void OnPaint(PaintEventArgs e) {
            if(Enabled){base.OnPaint(e); return;}
            e.Graphics.Clear(Inactive);
            TextRenderer.DrawText(e.Graphics,Text,Font,ClientRectangle,Muted,SingleLine|TextFormatFlags.HorizontalCenter);
        }
    }
    sealed class FontChoice : ComboBox {
        public FontChoice(){
            SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer,true);
        }
        protected override void OnSelectedIndexChanged(EventArgs e){base.OnSelectedIndexChanged(e);Invalidate();}
        protected override void OnPaint(PaintEventArgs e){
            e.Graphics.Clear(Slate);
            int x=Width-Height/2,y=Height/2,r=Math.Max(4,Height/6);
            using(var brush=new SolidBrush(TextWhite))
                e.Graphics.FillPolygon(brush,new[]{new Point(x-r,y-r/2),new Point(x+r,y-r/2),new Point(x,y+r/2+1)});
            TextRenderer.DrawText(e.Graphics,Text,Font,new Rectangle(4,0,Width-Height-4,Height),TextWhite,SingleLine);
            if(Focused && ShowFocusCues)ControlPaint.DrawFocusRectangle(e.Graphics,Rectangle.Inflate(ClientRectangle,-2,-2),TextWhite,Slate);
        }
    }
    sealed class OptionControl : CheckBox {
        protected override void OnPaint(PaintEventArgs e) {
            if(Enabled){base.OnPaint(e); return;}
            e.Graphics.Clear(BackColor);
            int edge=Math.Max(13,Font.Height*2/3);
            var box=new Rectangle(1,(Height-edge)/2,edge,edge);
            using(var pen=new Pen(Muted,Math.Max(1,edge/11))){
                e.Graphics.DrawRectangle(pen,box);
                if(Checked){
                    pen.Width=Math.Max(2,edge/7);
                    e.Graphics.DrawLines(pen,new[]{new Point(box.X+edge/5,box.Y+edge/2),
                        new Point(box.X+edge*2/5,box.Y+edge*3/4),new Point(box.X+edge*4/5,box.Y+edge/4)});
                }
            }
            int x=edge+Math.Max(6,edge/2);
            TextRenderer.DrawText(e.Graphics,Text,Font,new Rectangle(x,0,Width-x,Height),Muted,SingleLine);
        }
    }

    readonly string source;
    readonly TextBox path;
    readonly Button browse, check, install, restore;
    readonly Label hint;
    readonly TextBox details;
    readonly ProgressBar bar;
    bool working;

    Label Caption(string text, int x, int y, int width, int h, float sz, Color c, bool strong) {
        var label = new Label {
            Text = text, AutoSize = false, ForeColor = c, Location = new Point(x, y), Size = new Size(width, h),
            Font = new Font("Microsoft YaHei UI", sz, strong ? FontStyle.Bold : FontStyle.Regular), UseMnemonic = false
        };
        Controls.Add(label);
        return label;
    }

    Button ActionButton(string text, int x, int y, int w, int h, bool gold) {
        var b = new ActionControl {
            Text = text, Location = new Point(x, y), Size = new Size(w, h), FlatStyle = FlatStyle.Flat,
            BackColor = gold ? Gold : Slate, ForeColor = gold ? BackColor : TextWhite, Cursor = Cursors.Hand,
            Font = new Font("Microsoft YaHei UI", 10, FontStyle.Bold), UseVisualStyleBackColor = false
        };
        b.FlatAppearance.BorderSize = 0;
        Controls.Add(b);
        return b;
    }

    static string Normalize(string p) {
        p = p.Trim().Trim('"').TrimEnd('\\');
        if (p.EndsWith(@"\_forever_", StringComparison.OrdinalIgnoreCase)) p = Path.GetDirectoryName(p);
        return p;
    }

    static string NormalizeDonor(string p) {
        if (string.IsNullOrWhiteSpace(p)) return p;
        p = p.Trim().Trim('"').TrimEnd('\\');
        foreach (string sub in new[] { @"\_retail_", @"\_classic_", @"\_classic_era_", @"\_classic_titan_", @"\_ptr_", @"\Data" }) {
            if (p.EndsWith(sub, StringComparison.OrdinalIgnoreCase)) p = Path.GetDirectoryName(p);
        }
        return p;
    }

    static string DetectOcto(string exe) {
        var from = Path.GetDirectoryName(exe);
        if (File.Exists(Path.Combine(from, ".octo-forever"))) return from;
        var paths = DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed)
            .Select(d => Path.Combine(d.Name, "OctoWoW Forever"))
            .Concat(new[] { Path.Combine(from, "OctoWoW Forever"), Path.GetDirectoryName(from) })
            .Where(p => !string.IsNullOrEmpty(p) && File.Exists(Path.Combine(p, ".octo-forever")))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return paths.Count == 1 ? paths[0] : "";
    }

    static string DetectDonor(string octoFolder) {
        foreach (var drive in DriveInfo.GetDrives()) {
            if (drive.DriveType != DriveType.Fixed) continue;
            foreach (string rel in new[] { "World of Warcraft", @"Battle.net\World of Warcraft", @"Games\World of Warcraft", @"Program Files (x86)\World of Warcraft" }) {
                string dir = Path.Combine(drive.Name, rel);
                if (!string.Equals(dir, octoFolder, StringComparison.OrdinalIgnoreCase) &&
                    !File.Exists(Path.Combine(dir, ".octo-forever")) &&
                    Directory.Exists(Path.Combine(dir, "Data", "data")) &&
                    File.Exists(Path.Combine(dir, ".build.info"))) {
                    return dir;
                }
            }
        }
        return "";
    }

    Button compat;
    readonly CheckBox locale=new OptionControl();
    readonly ComboBox fontMode=new FontChoice();
    readonly CheckBox art=new OptionControl();
    readonly Label lockedFont;
    EntryMode mode;
    bool prechecked, allowCompat, installCandidate;
    string entryError;
    EntryMode? lastProblem;
    EntryMode ReadEntry(){
        entryError=null; allowCompat=installCandidate=false;
        if(string.IsNullOrWhiteSpace(path.Text))return EntryMode.Choose;
        try {
            var app=new Installer(Normalize(path.Text),source,null);
            var state=app.EntryForWindow(Installer.IsSetup(source));
            installCandidate=CanInstall(state);
            allowCompat=state==EntryMode.Fresh;
            return state;
        } catch(Exception ex){entryError=ex.Message; return EntryMode.Invalid;}
    }

    static string Guidance(EntryMode state){
        switch(state){
            case EntryMode.Choose: return "请选择游戏根目录。";
            case EntryMode.Invalid: return "目录或安装记录无法读取。请检查路径及文件完整性，保留原备份。";
            case EntryMode.Download: return "检测到未完成的下载。请完成官方更新，退出启动器后重新检查。";
            case EntryMode.Conflict: return "多个活动记录或不支持的旧版记录。请保留备份，勿叠装或交叉还原。";
            case EntryMode.Legacy: return "检测到旧版活动记录。请先点「还原英文」，核对通过后再安装新版。";
            case EntryMode.Interrupted: return "上次操作中断。请点「还原英文」撤回未完成的操作，再按提示继续。";
            case EntryMode.Lost: return "中文已失效，仍有安装记录。请先点「还原英文」核对并清理本次记录。";
            case EntryMode.Active: return "已有中文安装记录。点「检查中文」确认。要更换安装选项，请先还原。";
            case EntryMode.Update: return "构建已变化。请检查文件，确认新构建完整后再重装。";
            case EntryMode.Addon: return "已安装提示插件。可直接升级为原生中文，安装前会核对插件文件。";
            case EntryMode.Manager: return "这是还原工具。安装中文请使用完整安装包。";
            case EntryMode.Unsupported: return "当前资源不支持原生安装。请查看检查结果，勿强行覆盖。";
            case EntryMode.Recheck: return "文件检查未通过。请按下方提示处理后重新检查。";
            default: return "可直接点「安装简体中文」，工具会先检查文件。已成功还原的玩家无需再还原。";
        }
    }

    static bool CanInstall(EntryMode state){
        return state==EntryMode.Fresh || state==EntryMode.Update || state==EntryMode.Addon;
    }
    static bool RecoveryFirst(EntryMode state){
        return state==EntryMode.Legacy || state==EntryMode.Interrupted || state==EntryMode.Lost;
    }
    void Highlight(Button b,bool primary){
        b.BackColor=primary?Gold:Slate;
        b.ForeColor=primary?BackColor:TextWhite;
    }
    void RefreshState(bool resetDetails=false) {
        if(!working){
            mode=ReadEntry();
            if(lastProblem.HasValue && (CanInstall(mode)||mode==EntryMode.Active))mode=lastProblem.Value;
        }
        bool ready=!working;
        bool canInstall=ready && CanInstall(mode);
        bool recovery=RecoveryFirst(mode);
        bool checking=mode==EntryMode.Active;
        bool retryCheck=mode==EntryMode.Unsupported || mode==EntryMode.Recheck;
        bool refresh=mode==EntryMode.Download || mode==EntryMode.Invalid || mode==EntryMode.Conflict;
        bool checkFirst=(mode==EntryMode.Update && !prechecked) || retryCheck || refresh;
        check.Enabled=ready && (canInstall || retryCheck || refresh);
        check.Text=refresh || retryCheck ? "重新检查" : "检查文件";
        bool editOptions=canInstall || (ready && mode==EntryMode.Recheck && installCandidate);
        art.Enabled=locale.Enabled=fontMode.Enabled=editOptions;
        fontMode.Visible=editOptions;
        lockedFont.Text=fontMode.Text;
        lockedFont.Visible=!editOptions;
        restore.Enabled=ready && (canInstall || recovery || checking || retryCheck || mode==EntryMode.Manager);
        compat.Enabled=ready && allowCompat && (mode==EntryMode.Fresh || mode==EntryMode.Unsupported);
        browse.Enabled=ready;
        path.ReadOnly=working;
        install.Enabled=canInstall || (ready && checking);
        install.Text=checking?"检查中文":mode==EntryMode.Update?"热更后重装中文":
            mode==EntryMode.Addon?"升级为原生中文":"安装简体中文";
        Highlight(restore,recovery);
        Highlight(browse,mode==EntryMode.Choose);
        Highlight(check,checkFirst);
        Highlight(install,!checkFirst);
        hint.Text=working?"正在处理，请保持游戏与启动器关闭。":prechecked && CanInstall(mode)?"预检通过。可继续安装，写入前仍会核对原分卷和索引容量。":Guidance(mode);
        if(resetDetails){
            bar.Value=0;
            details.Text=entryError!=null?entryError:recovery?"核对通过后，贴图、字体和插件选项将自动开放。请保留备份目录。":
                mode==EntryMode.Choose?"请选择含 Data 和 _forever_ 的 OctoWoW Forever 文件夹。":
                CanInstall(mode)?"安装前请退出游戏和 Octo 启动器。安装后请通过官方启动器进入游戏。":"";
        }
    }
    void Progress(int percent, string msg) {
        if (InvokeRequired) { Invoke(new Action<int, string>(Progress), percent, msg); return; }
        bar.Value = Math.Max(0, Math.Min(100, percent));
        if (percent < 100) details.Text = msg;
    }

    async void Operate(string op) {
        if (working) return;
        var previous=mode;
        if(op=="check" || op=="restore"){lastProblem=null;prechecked=false;}
        RefreshState();
        if(op=="check" && !CanInstall(mode) && mode!=EntryMode.Active){
            RefreshState(true);
            return;
        }
        if(op=="install" && (!CanInstall(mode) || previous!=mode)) {RefreshState(true);return;}
        if((op=="compat" && !compat.Enabled) || (op=="restore" && !restore.Enabled))return;
        string folder = Normalize(path.Text);
        if ((op == "restore" || op == "install") && MessageBox.Show(this,
            (op == "install"
                ? "将读取原分卷计算摘要，备份并替换当前 16 个索引和构建指针，另写中文分卷。更新前请先还原英文。\n"+fontMode.Text+"。"+(locale.Checked?"加载插件时优先简中（兼容的 AceLocale 插件）。":"不启用插件简中兼容。")
                : "还原前将核对原分卷和英文构建，可能需要几分钟。若官方已换版，将保留新版文件。仅对可确认的未引用旧分卷或跨目录缓存进行备份隔离。") +
            "\n\n目标目录：" + folder + "\n\n操作期间请确保游戏与 Octo 启动器均已关闭。",
            Title, MessageBoxButtons.OKCancel, MessageBoxIcon.Information) != DialogResult.OK) return;

        string donor = null;
        bool allowNoDonor = !art.Checked;
        if (art.Checked && (op == "install" || op == "check") && CanInstall(mode)) {
            using (var dlg = new FolderBrowserDialog {
                ShowNewFolderButton = false,
                Description = "（可选）请选择战网魔兽世界根目录（World of Warcraft，含 Data）以提取中文地图/载入贴图；若未安装战网客户端，可点「取消」直接用内置核心词库安装原生中文。"
            }) {
                string autoDonor = DetectDonor(folder);
                if (!string.IsNullOrEmpty(autoDonor)) dlg.SelectedPath = autoDonor;
                if (dlg.ShowDialog(this) == DialogResult.OK) {
                    donor = NormalizeDonor(dlg.SelectedPath);
                } else {
                    var skip = MessageBox.Show(this,
                        "未选择战网客户端目录。\n\n" +
                        "• 点击「是」：直接安装【原生简体中文】（252 张中文数据表与 45 份界面脚本均已内置，未匹配内容保留英文）。\n" +
                        "• 点击「否」：取消本次操作，稍后重新选择目录。",
                        Title, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                    if (skip != DialogResult.Yes) return;
                    allowNoDonor = true;
                }
            }
        }

        working = true; prechecked=false; RefreshState(); bar.Value = 0;
        Installer app=null;
        try {
            app = new Installer(folder, source, Progress) { FontMode=fontMode.SelectedIndex, PluginLocale=locale.Checked, Donor = donor, AllowNoDonor = allowNoDonor, TextOnly = !art.Checked || donor==null };
            if(op=="install")
                app.ConfirmRetry = message => (bool)Invoke(new Func<bool>(() =>
                    MessageBox.Show(this, message, Title, MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                        MessageBoxDefaultButton.Button2)==DialogResult.Yes));
            await Task.Run(() => app.Run(op == "install" ? "auto" : op == "check" ? "inspect" : op));
            if(app.Unsupported)lastProblem=EntryMode.Unsupported;
            prechecked=op=="check" && !app.Unsupported && CanInstall(mode);
            details.Text = app.Result != "" ? app.Result : op == "restore" ? "已还原英文原版。请使用 Octo 启动器。" : "操作完成。";
            bar.Value = 100;

        } catch (OperationCanceledException e) {
            bar.Value = 0;
            details.Text = e.Message;
        } catch (Exception e) {
            if(app!=null && app.NeedsRestore)lastProblem=EntryMode.Lost;
            else if(app!=null && app.Unsupported)lastProblem=EntryMode.Unsupported;
            else if(op=="check" || op=="install")lastProblem=EntryMode.Recheck;
            bar.Value = 0;
            details.Text = e.Message;
            MessageBox.Show(this, e.Message, Title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        } finally {
            working = false;
            if (!IsDisposed) RefreshState();
        }
    }

    public Window(string exe, string command) {
        source = exe; Text = Title;
        Font = new Font("Microsoft YaHei UI", 10);
        BackColor = Color.FromArgb(22, 30, 44); ForeColor = TextWhite;
        FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; StartPosition = FormStartPosition.CenterScreen;
        AutoScaleDimensions = new SizeF(96, 96); AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(674, 572);

        Caption("OCTOCN    /    FOREVER    •    5.5.12.2 HOTFIX-RESILIENT NATIVE", 28, 22, 585, 24, 10, Gold, true);
        Caption("简体中文补丁", 26, 52, 415, 51, 24, TextWhite, true);
        Caption("5.5.12.2  /  兼容版", 435, 67, 215, 32, 11, Gold, true);
        Caption("选择 OctoWoW Forever 游戏根目录（内含 Data 和 _forever_ 文件夹）", 29, 122, 610, 29, 10, Dim, false);

        path = new TextBox {
            Location = new Point(32, 157), Size = new Size(494, 30), BackColor = Slate, ForeColor = TextWhite,
            Font = new Font("Microsoft YaHei UI", 11), BorderStyle = BorderStyle.FixedSingle
        };
        Controls.Add(path);
        browse = ActionButton("选择目录", 538, 153, 104, 35, false);
        hint = Caption("", 29, 203, 620, 44, 9.5f, Dim, false);
        bar = new ProgressBar { Location = new Point(32, 249), Size = new Size(610, 7), Style = ProgressBarStyle.Continuous };
        Controls.Add(bar);
        details = new TextBox { ReadOnly=true, Multiline=true, ScrollBars=ScrollBars.Vertical,
            Location=new Point(32,269), Size=new Size(610,122), BackColor=BackColor,
            ForeColor=TextWhite, BorderStyle=BorderStyle.None, TabStop=false,
            Text="选择 Octo 目录后点击「检查文件」或「安装简体中文」。" };
        Controls.Add(details);

        art.Text="可选：从战网提取经校验的中文贴图（默认保留原图）";
        art.Location=new Point(32,394);art.Size=new Size(609,30);
        art.Checked=false; Controls.Add(art);
        fontMode.DropDownStyle=ComboBoxStyle.DropDownList;
        fontMode.BackColor=Color.White;
        fontMode.ForeColor=BackColor;
        fontMode.Items.AddRange(new string[]{"字体 · 优先沿用玩家中文字体","字体 · 智能补全缺失字形","字体 · 内置中文（保留外置）","字体 · 完全不处理"});
        fontMode.Location=new Point(32,437);fontMode.Width=270; fontMode.SelectedIndex=0;
        Controls.Add(fontMode);
        lockedFont=Caption("",32,435,270,32,9.5f,Muted,false);
        lockedFont.BackColor=Inactive;
        lockedFont.TextAlign=ContentAlignment.MiddleLeft;
        lockedFont.Padding=new Padding(5,0,0,0);
        locale.Text="插件简中兼容（AceLocale）";
        locale.Location=new Point(312,434);locale.Size=new Size(339,36);locale.Checked=true;
        Controls.Add(locale);
        check = ActionButton("检查文件", 32, 489, 135, 44, false);
        restore = ActionButton("还原英文", 181, 489, 138, 44, false);
        install = ActionButton("安装简体中文", 434, 489, 208, 44, true);

        compat = ActionButton("仅装提示", 329,489,96,44,false);
        compat.Click += (s,e) => {
            if (MessageBox.Show(this,"仅安装游戏内中文名称提示插件，保留官方资源。适合启动器反复恢复英文的情况。继续吗？",Title,MessageBoxButtons.OKCancel)==DialogResult.OK) Operate("compat");
        };
        string local=Path.GetDirectoryName(source);
        path.Text = File.Exists(Path.Combine(local,".octo-forever")) ? local : "";
        path.TextChanged += (s, e) => { prechecked=false; lastProblem=null; RefreshState(true); };
        art.CheckedChanged += (s,e) => { prechecked=false; RefreshState(); };
        fontMode.SelectedIndexChanged += (s,e) => { prechecked=false; RefreshState(); };
        locale.CheckedChanged += (s,e) => { prechecked=false; RefreshState(); };
        browse.Click += (s, e) => {
            using (var f = new FolderBrowserDialog { ShowNewFolderButton = false, Description = "请选择 OctoWoW Forever 游戏根目录" }) {
                if (Directory.Exists(path.Text)) f.SelectedPath = path.Text;
                if (f.ShowDialog(this) == DialogResult.OK) path.Text = Normalize(f.SelectedPath);
            }
        };
        check.Click += (s, e) => Operate("check");
        restore.Click += (s, e) => Operate("restore");
        install.Click += (s, e) => Operate(mode==EntryMode.Active ? "check" : "install");
        FormClosing += (s, e) => { if (working) e.Cancel = true; };
        RefreshState(true);

        Shown += (s, e) => {
            if ((mode==EntryMode.Active || mode==EntryMode.Update || RecoveryFirst(mode)) && string.Equals(Normalize(path.Text), Path.GetDirectoryName(exe), StringComparison.OrdinalIgnoreCase)) {
                if (command == "--play") Operate("check");
                if (command == "--restore") Operate("restore");
            }
        };
    }

    [STAThread]
    static void Main(string[] args) {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new Window(Assembly.GetExecutingAssembly().Location, args.Length == 1 ? args[0] : ""));
    }
}
