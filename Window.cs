using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;

[assembly: AssemblyTitle("OctoCN 简体中文安装工具 (热更自适应原生版)")]
[assembly: AssemblyDescription("OctoWoW Forever Hotfix-Resilient Native Simplified Chinese")]
[assembly: AssemblyVersion("5.5.12.0")]
[assembly: AssemblyFileVersion("5.5.12.0")]

internal sealed class Window : Form {
    static readonly Color Gold = Color.FromArgb(255, 189, 85), TextWhite = Color.FromArgb(241, 244, 248),
        Dim = Color.FromArgb(181, 192, 209), Slate = Color.FromArgb(47, 60, 80);
    static readonly string Title = "OctoCN  /  简体中文 5.5.12（字体与插件兼容版）";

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
        var b = new Button {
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
    readonly CheckBox locale=new CheckBox();
    readonly ComboBox fontMode=new ComboBox();
    readonly CheckBox art = new CheckBox(); 
    bool Interrupted() {return File.Exists(Path.Combine(Normalize(path.Text), Installer.Store, "pending.txt"));}
    bool Older() {return Installer.Recoverable.Skip(1).Any(n=>File.Exists(Path.Combine(Normalize(path.Text),n,"active.txt")) || File.Exists(Path.Combine(Normalize(path.Text),n,"pending.txt")));}
    bool Partial() { return Directory.Exists(Path.Combine(Normalize(path.Text), Installer.Addon)); }
    bool RawStateExists() { return File.Exists(Path.Combine(Normalize(path.Text), Installer.Store, "active.txt")); }
    bool Superseded() {
        try {
            if (!RawStateExists()) return false;
            return new Installer(Normalize(path.Text), source, null).IsSupersededByLauncherUpdate();
        } catch { return false; }
    }
    bool Active() { return RawStateExists() && !Superseded(); }

    void RefreshState() {
        bool valid = path.Text.Trim().Length > 2;
        bool active = false, partial = false, superseded = false, interrupted=false,older=false;
        try {
            if (valid) {
                interrupted=Interrupted();older=Older();superseded = Superseded();
                active = RawStateExists() && !superseded;
                partial = Partial();
            }
        } catch { valid = false; }
        check.Enabled = valid && !working;
        art.Enabled=valid && !working && !older && !active && !interrupted;
        locale.Enabled=fontMode.Enabled=art.Enabled;
        restore.Enabled = (active || partial || superseded || older || interrupted || valid) && !working;
        compat.Enabled = valid && !working && !active && !partial && Installer.IsSetup(source);
        browse.Enabled = path.Enabled = !working;
        install.Enabled = valid && !working && (active || Installer.IsSetup(source));
        install.Text = active ? "检查中文" : superseded ? "热更后重装中文" : partial ? "升级为原生中文" : "安装简体中文";
        if(older || interrupted) {
            check.Enabled=install.Enabled=compat.Enabled=false;
            hint.Text=interrupted?"上次重装中断，请点击还原英文。只撤回未完成的事务。":"检测到旧版记录。请先点「还原英文」核对备份，完成后再安装新版。";
            return;
        }
        if(valid && !active && !working){
            try{
                var inspector=new Installer(Normalize(path.Text),source,null);
                if(inspector.RetryPaused()){
                    install.Enabled=false;
                    install.Text="已暂停重装";
                    hint.Text="同构建已两次失效。可使用「仅装提示」，官方更换构建后请重新检查。";
                    return;
                }
            } catch(IOException){} catch(UnauthorizedAccessException){} catch(InvalidOperationException){}
        }
        hint.Text = active
            ? "检测到安装记录。点击「检查中文」核验当前资源、构建和索引。"
            : superseded
                ? "构建已变化。请先检查文件。若启动器补回原版，请先还原英文。"
                : partial
                    ? "检测到已装兼容提示插件。请先点击「检查文件」确认是否支持原生安装。"
                    : "按表结构与行 ID 动态合入原生中文：按当前客户端合并，新增或改动内容自动保留新版原文。";
    }

    void Progress(int percent, string msg) {
        if (InvokeRequired) { Invoke(new Action<int, string>(Progress), percent, msg); return; }
        bar.Value = Math.Max(0, Math.Min(100, percent));
        if (percent < 100) details.Text = msg;
    }

    async void Operate(string op) {
        if (working) return;
        string folder = Normalize(path.Text);
        if ((op == "restore" || op == "install") && MessageBox.Show(this,
            (op == "install"
                ? "将读取原分卷计算摘要，备份并替换当前 16 个索引和构建指针，另写中文分卷。更新前请先还原英文。\n"+fontMode.Text+"。"+(locale.Checked?"加载插件时优先简中（兼容的 AceLocale 插件）。":"不启用插件简中兼容。")
                : "还原前将核对原分卷和英文构建，可能需要几分钟。若官方已换版，将保留新版文件。仅对可确认的未引用旧分卷或跨目录缓存进行备份隔离。") +
            "\n\n目标目录：" + folder + "\n\n操作期间请确保游戏与 Octo 启动器均已关闭。",
            Title, MessageBoxButtons.OKCancel, MessageBoxIcon.Information) != DialogResult.OK) return;

        string donor = null;
        bool allowNoDonor = !art.Checked;
        if (art.Checked && (op == "install" || op == "check") && !Active()) {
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

        working = true; RefreshState(); bar.Value = 0;
        try {
            var app = new Installer(folder, source, Progress) { FontMode=fontMode.SelectedIndex, PluginLocale=locale.Checked, Donor = donor, AllowNoDonor = allowNoDonor, TextOnly = !art.Checked || donor==null };
            await Task.Run(() => app.Run(op == "install" ? "auto" : op == "check" ? "inspect" : op));
            details.Text = app.Result != "" ? app.Result : op == "restore" ? "已还原英文原版。请使用 Octo 启动器。" : "操作完成。";
            bar.Value = 100;

        } catch (Exception e) {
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

        Caption("OCTOCN    /    FOREVER    •    5.5.12 HOTFIX-RESILIENT NATIVE", 28, 22, 585, 24, 10, Gold, true);
        Caption("简体中文补丁", 26, 52, 415, 51, 24, TextWhite, true);
        Caption("5.5.12  /  插件兼容版", 435, 67, 215, 32, 11, Gold, true);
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
        fontMode.Items.AddRange(new string[]{"字体 · 优先沿用玩家中文字体","字体 · 智能补全缺失字形","字体 · 内置中文（保留外置）","字体 · 完全不处理"});
        fontMode.Location=new Point(32,437);fontMode.Width=270; fontMode.SelectedIndex=0;
        Controls.Add(fontMode);
        locale.Text="插件简中兼容（AceLocale、任务与指南）";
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
        path.TextChanged += (s, e) => { bar.Value = 0; details.Text = "选择目录后请点击「检查文件」或「安装简体中文」。"; RefreshState(); };
        browse.Click += (s, e) => {
            using (var f = new FolderBrowserDialog { ShowNewFolderButton = false, Description = "请选择 OctoWoW Forever 游戏根目录" }) {
                if (Directory.Exists(path.Text)) f.SelectedPath = path.Text;
                if (f.ShowDialog(this) == DialogResult.OK) path.Text = Normalize(f.SelectedPath);
            }
        };
        check.Click += (s, e) => Operate("check");
        restore.Click += (s, e) => Operate("restore");
        install.Click += (s, e) => Operate(Active() ? "check" : "install");
        FormClosing += (s, e) => { if (working) e.Cancel = true; };
        RefreshState();

        Shown += (s, e) => {
            if (RawStateExists() && string.Equals(Normalize(path.Text), Path.GetDirectoryName(exe), StringComparison.OrdinalIgnoreCase)) {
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
