using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;

#if SEALED_LAB
[assembly: AssemblyTitle("OctoCN 5.6 原生简中离线测试")]
[assembly: AssemblyDescription("OctoWoW Forever enUS / zhCN experimental language resources")]
#else
[assembly: AssemblyTitle("OctoCN 简体中文安装工具 (5.6 双分支实验版)")]
[assembly: AssemblyDescription("OctoWoW Forever Dual Locale Experimental")]
#endif
[assembly: AssemblyVersion("5.6.2.0")]
[assembly: AssemblyFileVersion("5.6.2.0")]

// The picker describes the next action. Only the installer can approve a write.
internal enum EntryMode { Choose, Invalid, Download, Conflict, Legacy, Interrupted, Lost,
    Fresh, Addon, Active, Update, Upgrade, Mixed, Manager, Unsupported, Recheck }

internal sealed partial class Installer {
    internal bool SwitchPending {get{return HasSwitch;}}
    internal bool RestoringNow(){
        try{return HasSwitch?SwitchToEnglish():ReadState()=="restoring";}catch(Exception){return false;}
    }
    internal EntryMode EntryForWindow(bool setup) {
        if(!File.Exists(P(".octo-forever")) || !Directory.Exists(P("Data/data")))return EntryMode.Invalid;
        if(DownloadPending())return EntryMode.Download;
        var markers=Recoverable.Where(d=>File.Exists(P(d+"/active.txt")) || File.Exists(P(d+"/pending.txt"))).ToArray();
        if(markers.Length>1 || File.Exists(P("OctoCN_70938/active.json")) ||
            LegacyStores.Except(Recoverable).Any(d=>File.Exists(P(d+"/active.txt")) || File.Exists(P(d+"/pending.txt"))))
            return EntryMode.Conflict;
        if(HasSwitch){
            if(markers.Length==1 && markers[0]!=Store)return EntryMode.Conflict;
            Finding=SwitchToEnglish()?"上次选择了还原英文。请继续完成还原。":"检测到升级中断。点「恢复安装」核对并恢复中文，或选择「还原英文」。";
            return EntryMode.Interrupted;
        }
        if(markers.Length==1 && markers[0]!=Store)return EntryMode.Legacy;
        if(HasPending || (Installed && ReadState()!="installed"))return EntryMode.Interrupted;
        if(!File.Exists(P(Build)) || !File.Exists(P("_forever_/Wow.exe")))return EntryMode.Invalid;
        if(Installed)return PreviewInstalled(setup);
        if(!setup)return EntryMode.Manager;
        return Partial?EntryMode.Addon:EntryMode.Fresh;
    }
}

internal sealed class Window : Form {
    static readonly Color Gold = Color.FromArgb(255, 189, 85), TextWhite = Color.FromArgb(241, 244, 248),
        Dim = Color.FromArgb(181, 192, 209), Slate = Color.FromArgb(47, 60, 80);
    static readonly string Title = "OctoCN  /  简体中文 5.6.2 实验版（双分支）";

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
    readonly Button browse, check, install, restore, donorButton, export;
    bool changeSource;
    string lastFailure="";
    readonly Label hint;
    readonly TextBox details;
    readonly ProgressBar bar;
    bool working,continuingRestore;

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

    readonly CheckBox dual=new OptionControl();
    bool? choice;
    bool syncing;
    readonly CheckBox locale=new OptionControl();
    readonly ComboBox fontMode=new FontChoice();
    readonly CheckBox art=new OptionControl();
    readonly Label lockedFont;
    EntryMode mode;
    bool prechecked, installCandidate;
    string entryError;
    EntryMode? lastProblem;
    sealed class Detection {
        internal EntryMode State;
        internal string Error;
        internal bool Restoring,Switch,Dual;
    }
    readonly System.Threading.SemaphoreSlim scanLock=new System.Threading.SemaphoreSlim(1,1);
    int scanVersion;
    bool scanning,switchRecovery;
#if TEST
    internal int ScanCount;
    internal void WaitScan(){
        var timer=System.Diagnostics.Stopwatch.StartNew();
        while(scanning){
            Application.DoEvents();
            if(timer.ElapsedMilliseconds>30000)throw new Exception("recognition timeout");
            System.Threading.Thread.Sleep(2);
        }
    }
#endif
    static Detection ReadEntry(string value,string package,bool changed,bool? chosen){
        if(string.IsNullOrWhiteSpace(value))return new Detection{State=EntryMode.Choose};
        try {
            var app=new Installer(Normalize(value),package,null){ChangeSource=changed};
            if(chosen.HasValue)app.SelectDual(chosen.Value);else app.FollowInstalled=true;
            var state=app.EntryForWindow(Installer.IsSetup(package));
            string history=app.HistorySummary();
            return new Detection{State=state,Dual=app.DualSelected,Switch=state==EntryMode.Interrupted && app.SwitchPending,Restoring=state==EntryMode.Interrupted && app.RestoringNow(),
                Error=String.IsNullOrEmpty(app.Finding+history)?null:app.Finding+history};
        }catch(Exception ex){return new Detection{State=EntryMode.Invalid,Error=ex.Message};}
    }
    async Task<bool> Detect(bool reset,bool debounce){
        int request=++scanVersion;
        string value=path.Text,package=source;
        bool changed=changeSource;bool? chosen=choice;
        scanning=true;
        RefreshState();
        if(debounce)await Task.Delay(120);
        if(IsDisposed || request!=scanVersion)return false;
        await scanLock.WaitAsync();
        try{
            if(IsDisposed || request!=scanVersion)return false;
#if TEST
            ScanCount++;
#endif
            var found=await Task.Run(()=>ReadEntry(value,package,changed,chosen));
            if(IsDisposed || request!=scanVersion)return false;
            syncing=true;dual.Checked=chosen??found.Dual;syncing=false;
            mode=found.State;switchRecovery=found.Switch;entryError=found.Error;continuingRestore=found.Restoring;
            installCandidate=CanInstall(mode);
            if(lastProblem.HasValue && installCandidate && !dual.Checked)mode=lastProblem.Value;
            scanning=false;
            RefreshState(reset);
            return true;
        }finally{scanLock.Release();}
    }
    async void QueueScan(bool reset){await Detect(reset,true);}
    static string Guidance(EntryMode state){
        switch(state){
            case EntryMode.Choose: return "请选择游戏根目录。";
            case EntryMode.Invalid: return "目录或安装记录无法读取。请检查路径及文件完整性，保留原备份。";
            case EntryMode.Download: return "下载文件刚刚变化或正在占用。请退出游戏和启动器，稍后重新检查。";
            case EntryMode.Conflict: return "多个活动记录或不支持的旧版记录。请保留备份，勿叠装或交叉还原。";
            case EntryMode.Legacy: return "检测到旧版活动记录。请先点「还原英文」，核对通过后再安装新版。";
            case EntryMode.Interrupted: return "检测到中断。将先撤回未完成步骤。还原中断时只继续还原。";
            case EntryMode.Lost: return "中文资源需要修复。点「修复中文」核对原版并重新合入。";
            case EntryMode.Mixed: return "无法确认资源归属。请查看下方原因，可导出诊断。";
            case EntryMode.Upgrade: return "中文内容或贴图来源已更改。升级前将完整暂存并验证。";
            case EntryMode.Active: return "点「检查中文」核验安装。可直接更换贴图目录后升级。";
            case EntryMode.Update: return "检测到官方资源变化。更新中文会保留当前官方版本。";
            case EntryMode.Addon: return "已安装提示插件。可直接升级为简体中文，安装前会核对插件文件。";
            case EntryMode.Manager: return "这是还原工具。安装中文请使用完整安装包。";
            case EntryMode.Unsupported: return "当前资源不支持汉化安装。请查看检查结果，勿强行覆盖。";
            case EntryMode.Recheck: return "文件检查未通过。请按下方提示处理后重新检查。";
            default: return "可直接点「安装中文」，工具会先检查文件。已成功还原的玩家无需再还原。";
        }
    }

    static bool CanInstall(EntryMode state){
        return state==EntryMode.Fresh || state==EntryMode.Update || state==EntryMode.Addon ||
            state==EntryMode.Lost || state==EntryMode.Upgrade || state==EntryMode.Interrupted;
    }
    static bool RecoveryFirst(EntryMode state){
        return state==EntryMode.Legacy;
    }
    void Highlight(Button b,bool primary){
        b.BackColor=primary?Gold:Slate;
        b.ForeColor=primary?BackColor:TextWhite;
    }
    void RefreshState(bool resetDetails=false) {
        bool ready=!working && !scanning;
        bool canInstall=ready && CanInstall(mode);
        bool recovery=RecoveryFirst(mode);
        bool checking=mode==EntryMode.Active;
        bool retryCheck=mode==EntryMode.Unsupported || mode==EntryMode.Recheck;
        bool refresh=mode==EntryMode.Mixed || mode==EntryMode.Download || mode==EntryMode.Invalid || mode==EntryMode.Conflict;
        bool checkFirst=retryCheck || refresh;
        check.Enabled=ready && (canInstall || retryCheck || refresh) && mode!=EntryMode.Interrupted;
        check.Text=refresh || retryCheck || mode==EntryMode.Lost || mode==EntryMode.Upgrade ? "重新检查" : "检查文件";
        bool editOptions=(canInstall && !switchRecovery && !(mode==EntryMode.Interrupted && continuingRestore)) || (ready && mode==EntryMode.Recheck && installCandidate);
        dual.Enabled=ready && !switchRecovery && mode!=EntryMode.Interrupted &&
            (editOptions || checking || retryCheck) && Installer.IsSetup(source);
        art.Enabled=locale.Enabled=fontMode.Enabled=editOptions || (retryCheck && ready && installCandidate);
        fontMode.Visible=fontMode.Enabled;
        lockedFont.Text=fontMode.Text;
        lockedFont.Visible=!fontMode.Enabled;
        restore.Enabled=ready && (canInstall || recovery || checking || retryCheck || mode==EntryMode.Manager);
        browse.Enabled=!working;
        export.Enabled=ready && mode!=EntryMode.Choose;
        donorButton.Enabled=ready && (editOptions || checking) && mode!=EntryMode.Interrupted;
        path.ReadOnly=working;
        install.Enabled=canInstall || (ready && checking);
        install.Text=checking?"检查中文":mode==EntryMode.Update?"更新中文":
            mode==EntryMode.Lost?"修复中文":mode==EntryMode.Upgrade?"升级中文":
            mode==EntryMode.Interrupted?(continuingRestore?"继续还原":"恢复安装"):
            mode==EntryMode.Addon?"升级为简体中文":"安装中文";
        Highlight(restore,recovery);
        Highlight(browse,mode==EntryMode.Choose);
        Highlight(check,checkFirst);
        Highlight(install,!checkFirst);
        hint.Text=scanning?"正在识别安装状态，可继续选择目录…":working?"正在处理，请保持游戏与启动器关闭。":prechecked && CanInstall(mode)?"预检通过。可继续安装，写入前仍会核对原分卷和索引容量。":Guidance(mode);
        if(resetDetails){
            bar.Value=0;
            details.Text=entryError!=null?entryError:recovery?"核对通过后，贴图、字体和插件选项将自动开放。请保留备份目录。":
                mode==EntryMode.Choose?"请选择含 Data 和 _forever_ 的 OctoWoW Forever 文件夹。":
                CanInstall(mode)?"安装前请退出游戏和 Octo 启动器。安装后请通过官方启动器进入游戏。":"";
        }
    }
    readonly System.Diagnostics.Stopwatch operationTime=new System.Diagnostics.Stopwatch();
    void ShowElapsed(){
        if(!working || !operationTime.IsRunning)return;
        var elapsed=operationTime.Elapsed;
        hint.Text="已用 "+((int)elapsed.TotalMinutes).ToString("D2")+" 分 "+elapsed.Seconds.ToString("D2")+" 秒，请保持游戏和启动器关闭。";
    }
    void Progress(int percent, string msg) {
        if (InvokeRequired) { Invoke(new Action<int, string>(Progress), percent, msg); return; }
        bar.Value = Math.Max(bar.Value, Math.Min(100, percent));
        if (percent < 100) details.Text = msg;
    }

    async void Operate(string op) {
        if (working || scanning) return;
        var previous=mode;
        if(op=="check" || op=="restore"){lastProblem=null;prechecked=false;}
        if(!await Detect(false,false))return;
        if(op=="check" && !CanInstall(mode) && mode!=EntryMode.Active){
            RefreshState(true);
            return;
        }
        if(op=="install" && (!CanInstall(mode) || previous!=mode)) {RefreshState(true);return;}
        if(op=="restore" && !restore.Enabled)return;
        string folder = Normalize(path.Text);
        if ((op == "restore" || op == "install") && MessageBox.Show(this,
            (op=="install" && switchRecovery ? "将核对升级记录和当前官方版本，恢复最近一次可用中文。若官方已经换版，将保留新版本。":
             op == "install"
                ? (dual.Checked?"将生成原生简中和英文兼容两套资源。官方启动语言仍待验证。首次安装如原生失败，将尝试兼容模式。\n":"")+"将核对游戏文件并备份原版。修复或升级会先暂存并验证新资源。确认归属的异常中文分卷会单独隔离保留。\n"+fontMode.Text+"。"+(locale.Checked?"加载插件时优先简中（兼容的 AceLocale 插件）。":"不启用插件简中兼容。")
                : "还原前将核对原分卷和英文构建，可能需要几分钟。若官方已换版，将保留新版文件。仅对可确认的未引用旧分卷或跨目录缓存进行备份隔离。") +
            "\n\n目标目录：" + folder + "\n\n操作期间请确保游戏与 Octo 启动器均已关闭。",
            Title, MessageBoxButtons.OKCancel, MessageBoxIcon.Information) != DialogResult.OK) return;

        string donor = null;
        bool allowNoDonor = !art.Checked;
        if (!switchRecovery && art.Checked && (op == "install" || op == "check") && CanInstall(mode)) {
            if(lastDonor!=null && Local(lastDonor) && Directory.Exists(lastDonor) && File.Exists(Path.Combine(lastDonor,".build.info")))donor=lastDonor;
            else using (var dlg = new FolderBrowserDialog {
                ShowNewFolderButton = false,
                Description = "（可选）请选择战网魔兽世界根目录（World of Warcraft，含 Data）以提取中文地图/载入贴图；若未安装战网客户端，可点「取消」直接用内置核心词库安装简体中文。"
            }) {
                string autoDonor = DetectDonor(folder);
                if (!string.IsNullOrEmpty(autoDonor)) dlg.SelectedPath = autoDonor;
                if (dlg.ShowDialog(this) == DialogResult.OK) {
                    donor = NormalizeDonor(dlg.SelectedPath);
                } else {
                    var skip = MessageBox.Show(this,
                        "未选择战网客户端目录。\n\n" +
                        "• 点击「是」：直接安装【简体中文】（252 张中文数据表与 45 份界面脚本均已内置，未匹配内容保留英文）。\n" +
                        "• 点击「否」：取消本次操作，稍后重新选择目录。",
                        Title, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                    if (skip != DialogResult.Yes) return;
                    allowNoDonor = true;
                }
            }
        }

        working = true; prechecked=false; RefreshState(); bar.Value = 0;
        var clock=new System.Windows.Forms.Timer{Interval=1000};
        clock.Tick+=(sender,tick)=>ShowElapsed();
        operationTime.Restart();clock.Start();
        Installer app=null;
        try {
            app = new Installer(folder, source, Progress) { ChangeSource=changeSource, FontMode=fontMode.SelectedIndex, PluginLocale=locale.Checked, Donor = donor, AllowNoDonor = allowNoDonor, TextOnly = !art.Checked || donor==null };
            app.SelectDual(dual.Checked);
            if(op=="install")app.Requested=mode;
            if(op=="install")
                app.ConfirmRetry = message => (bool)Invoke(new Func<bool>(() =>
                    MessageBox.Show(this, message, Title, MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                        MessageBoxDefaultButton.Button2)==DialogResult.Yes));
            await Task.Run(() => app.Run(op == "install" ? "smart" : op == "check" ? "inspect" : op));
            lastFailure="";
            if(op!="check"){changeSource=false;choice=null;}
            if(!switchRecovery && op=="install")SaveSelection(folder,donor);
            if(app.Unsupported)lastProblem=EntryMode.Unsupported;
            prechecked=op=="check" && !app.LimitedCheck && !app.Unsupported && CanInstall(mode);
            details.Text = app.Result != "" ? app.Result : op == "restore" ? "已还原英文原版。请使用 Octo 启动器。" : "操作完成。";
            bar.Value = 100;

        } catch (OperationCanceledException e) {
            bar.Value = 0;
            details.Text = e.Message;
        } catch (Exception e) {
            lastFailure=op+" "+e.GetType().Name+" "+Installer.ErrorCategory(e.Message);
            if(op!="restore" && (dual.Checked || mode==EntryMode.Upgrade)){choice=null;lastProblem=null;changeSource=false;}
            else if(app!=null && app.NeedsRestore)lastProblem=null;
            else if(app!=null && app.Unsupported)lastProblem=EntryMode.Unsupported;
            else if((op=="check" || op=="install") && mode!=EntryMode.Interrupted && mode!=EntryMode.Lost && mode!=EntryMode.Upgrade)lastProblem=EntryMode.Recheck;
            bar.Value = 0;
            details.Text = e.Message;
            MessageBox.Show(this, e.Message, Title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        } finally {
            operationTime.Stop();clock.Stop();clock.Dispose();
            working = false;
            if (!IsDisposed) QueueScan(false);
        }
    }

    internal void SetDonor(string value){
        string dir=NormalizeDonor(value);
        if(!Local(dir) || !Directory.Exists(Path.Combine(dir,"Data","data")) ||
            File.Exists(Path.Combine(dir,".octo-forever")) || !File.Exists(Path.Combine(dir,".build.info")))
            throw new InvalidOperationException("请选择战网魔兽世界根目录，不能选择 Octo 目录。");
        Installer.CheckTree(dir);
        changeSource=changeSource || mode==EntryMode.Active;
        if(mode==EntryMode.Active)mode=EntryMode.Upgrade;
        lastProblem=null;prechecked=false;lastDonor=dir;
        art.Checked=true;RefreshState(true);
        details.Text="已选择贴图目录 "+dir+"\r\n请检查文件或点击主按钮应用。";
    }
    string lastDonor;
    static string Settings(){
#if TEST
        return Path.GetFullPath("selection-test.txt");
#else
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"OctoCN","selection.txt");
#endif
    }
    static bool Local(string folder){
        return !String.IsNullOrEmpty(folder) && folder.Length>3 && folder.Length<=200 &&
            Char.IsLetter(folder[0]) && folder.Substring(1,2)==@":\" &&
            new DriveInfo(folder.Substring(0,3)).DriveType==DriveType.Fixed;
    }
    void ReadSelection(){
        try{
            string file=Settings();Installer.CheckTree(file);
            if(!File.Exists(file) || new FileInfo(file).Length>4096)return;
            var lines=File.ReadAllLines(file);
            int m;
            if(lines.Length!=5 || !Local(lines[0]) || !int.TryParse(lines[1],out m) || m<0 || m>3)return;
            Installer.CheckTree(lines[0]);
            if(path.Text=="" && File.Exists(Path.Combine(lines[0],".octo-forever")))path.Text=lines[0];
            if(!String.Equals(path.Text,lines[0],StringComparison.OrdinalIgnoreCase))return;
            fontMode.SelectedIndex=m;locale.Checked=lines[2]=="yes";
            if(lines[3]=="yes" && Local(lines[4])){lastDonor=lines[4];art.Checked=true;}
        }catch(Exception){}
    }
    void SaveSelection(string folder,string donor){
        try{
            if(!Local(folder))return;
            string file=Settings();Installer.CheckTree(file);
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            if(donor!=null)lastDonor=donor;
            var lines=new[]{folder,fontMode.SelectedIndex.ToString(),locale.Checked?"yes":"no",
                art.Checked?"yes":"no",lastDonor??""};
            string tmp=Path.Combine(Path.GetDirectoryName(file),Guid.NewGuid().ToString("N")+".tmp");
            try{
                using(var writer=new StreamWriter(new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)))
                    foreach(string line in lines)writer.WriteLine(line);
                if(File.Exists(file))File.Replace(tmp,file,null);else File.Move(tmp,file);
            }finally{if(File.Exists(tmp))File.Delete(tmp);}
        }catch(Exception){}
    }

    public Window(string exe, string command) {
        source = exe; Text = Title;
        Font = new Font("Microsoft YaHei UI", 10);
        BackColor = Color.FromArgb(22, 30, 44); ForeColor = TextWhite;
        FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; StartPosition = FormStartPosition.CenterScreen;
        AutoScaleDimensions = new SizeF(96, 96); AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(674, 572);

        Caption("OCTOCN    /    FOREVER    •    5.6.2 EXP    /    DUAL", 28, 22, 585, 24, 10, Gold, true);
        Caption("简体中文补丁", 26, 52, 415, 51, 24, TextWhite, true);
        Caption("5.6.2  /  实验版", 435, 67, 215, 32, 11, Gold, true);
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
            Location=new Point(32,269), Size=new Size(610,90), BackColor=BackColor,
            ForeColor=TextWhite, BorderStyle=BorderStyle.None, TabStop=false,
            Text="选择 Octo 目录后点击「检查文件」或「安装中文」。" };
        Controls.Add(details);

        dual.Text="原生简中实验（保留 enUS 中文，官方启动语言待验证）";
        dual.Location=new Point(32,360);dual.Size=new Size(610,30); Controls.Add(dual);
        art.Text="可选：从战网提取中文贴图（默认保留原图）";
        art.Location=new Point(32,394);art.Size=new Size(440,30);
        donorButton=ActionButton("更换贴图目录",480,392,162,34,false);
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
        check = ActionButton("检查文件",32,489,125,44,false);
        restore = ActionButton("还原英文",166,489,125,44,false);
        export = ActionButton("导出诊断",300,489,125,44,false);
        install = ActionButton("安装中文",434,489,208,44,true);
        donorButton.Click+=(s,e)=>{
            using(var dlg=new FolderBrowserDialog{ShowNewFolderButton=false,Description="选择战网魔兽世界根目录（含 Data）"}){
                if(lastDonor!=null && Directory.Exists(lastDonor))dlg.SelectedPath=lastDonor;
                if(dlg.ShowDialog(this)!=DialogResult.OK)return;
                try{SetDonor(dlg.SelectedPath);}
                catch(Exception ex){details.Text=ex.Message;}
            }
        };
        export.Click+=async (s,e)=>{
            using(var dlg=new SaveFileDialog{Title="保存诊断报告（不会自动发送）",Filter="文本文件|*.txt",FileName="OctoCN-5.6.2-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".txt",RestoreDirectory=true}){
                if(dlg.ShowDialog(this)!=DialogResult.OK)return;
                try{
                    var app=new Installer(Normalize(path.Text),source,null){ChangeSource=changeSource};
                    string destination=dlg.FileName, failure=lastFailure;
                    working=true;RefreshState();
                    await Task.Run(()=>app.ExportDiagnostic(destination,failure));
                    details.Text="诊断已保存，可将此文件发给维护者。未包含账号、聊天或完整路径。"+Environment.NewLine+dlg.FileName;
                }catch(Exception ex){details.Text="未导出，请另选本地目录或新文件名。"+ex.Message;}
                finally{working=false;RefreshState();}
            }
        };

        string local=Path.GetDirectoryName(source);
        path.Text = File.Exists(Path.Combine(local,".octo-forever")) ? local : "";
        ReadSelection();
#if !TEST
        if(path.Text=="")path.Text=DetectOcto(source);
#endif
        path.TextChanged += (s, e) => { prechecked=false; lastProblem=null; lastDonor=null;choice=null; changeSource=false; lastFailure=""; QueueScan(true); };
        dual.CheckedChanged+=(s,e)=>{
            if(syncing || working)return;
            choice=dual.Checked;lastProblem=null;prechecked=false;QueueScan(true);
        };
        art.CheckedChanged += (s,e) => { if(!art.Checked)lastDonor=null;prechecked=false;lastProblem=null;QueueScan(false); };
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
        install.Click += (s, e) => Operate(mode==EntryMode.Active ? "check" : mode==EntryMode.Interrupted && continuingRestore ? "restore" : "install");
        FormClosing += (s, e) => { if (working) e.Cancel = true; };
        QueueScan(true);

        Shown += async (s, e) => {
            if(command!="--play" && command!="--restore")return;
            if(!await Detect(true,false))return;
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
