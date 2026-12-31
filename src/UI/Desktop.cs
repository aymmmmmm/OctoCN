#if !TEST
using System;
using System.Linq;
using System.IO;
using System.Drawing;
using System.Reflection;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed partial class Window : Form {
    readonly Hub data;
    readonly View view=new View();
    readonly TextBox input=new TextBox();
    readonly TextBox[] fields=new TextBox[4];
    readonly TextBox report=new TextBox();
    readonly Timer timer=new Timer{Interval=300},hide=new Timer{Interval=4300};
    readonly Stopwatch work=new Stopwatch();
    string hovered="",focused="",down="";
    Point dragFrom,windowFrom,accountFrom;
    bool dragging,changing;
    int revision;
    float scale;

    [STAThread] static void Main(string[] args){
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        var exe=Assembly.GetExecutingAssembly().Location;
        try{
            if(!Installer.IsSetup(exe))throw new InvalidOperationException("请重新解压完整的 5.7.0 程序。");
            var list=Profiles.Load(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
            list.LegacySelection();
            string dir=Path.GetDirectoryName(exe);
            ClientProfile current=null;
            if(File.Exists(Path.Combine(dir,".octo-forever"))){
                try{current=list.Find(dir)??list.Add(dir,"");}catch(Exception){}
            }
            if(current==null)current=list.Find(list.Last)??list.Clients.FirstOrDefault();
            if(current==null)try{
                string auto=ClientFolders.DetectOcto(exe);
                if(!String.IsNullOrEmpty(auto))current=list.Add(auto,"");
            }catch(Exception){}
            var h=new Hub(list,exe);h.Select(current);
            if(h.Ready && h.Fresh)h.Page=1;
            if(h.Ready && args.Length==1 && args[0]=="--restore")h.Popup="restore";
            if(list.Unavailable)h.Notice="客户端列表暂不可用。可重新选择目录，原资料已保留。";
            using(var form=new Window(h))Application.Run(form);
        }catch(Exception e){MessageBox.Show(e.Message,"OctoCN 5.7.0",MessageBoxButtons.OK,MessageBoxIcon.Warning);}
    }
    Window(Hub hub){
        data=hub;Text="无限 · OctoCN 5.7.0 汉化预览版 3";
        AutoScaleMode=AutoScaleMode.None;
        FormBorderStyle=FormBorderStyle.None;
        StartPosition=FormStartPosition.CenterScreen;
        DoubleBuffered=true;KeyPreview=true;BackColor=View.C(0x17191b);
        try{Icon=Icon.ExtractAssociatedIcon(data.Package);}catch(ArgumentException){ShowIcon=false;}
        var area=Screen.FromPoint(Cursor.Position).WorkingArea;
        using(var g=CreateGraphics())scale=Math.Max(.65f,Math.Min(g.DpiX/96f,
            Math.Min((area.Height-24)/(float)View.H,(area.Width-24)/(float)View.W)));
        ClientSize=new Size((int)Math.Ceiling(View.W*scale),(int)Math.Ceiling(View.H*scale));
        for(int i=0;i<4;i++){
            var t=fields[i]=new TextBox{AccessibleName=View.EditorLabels[i],MaxLength=i==3?24:128,TabIndex=i};
            if(i==1){t.UseSystemPasswordChar=true;}
        }
        foreach(var t in fields.Concat(new[]{input,report})){
            t.Visible=false;t.Font=new Font("Microsoft YaHei UI",14*scale,FontStyle.Regular,GraphicsUnit.Pixel);
            t.ForeColor=View.C(0xeee9de);t.BackColor=View.C(0x111417);t.BorderStyle=BorderStyle.None;
            Controls.Add(t);
        }
        input.MaxLength=128;input.AccessibleName="搜索账号、备注、分组";
        input.TextChanged+=(o,e)=>{if(!changing){data.Input(input.Text);data.Notice="";Invalidate();}};
        report.Multiline=true;report.ReadOnly=true;report.ScrollBars=ScrollBars.Vertical;report.AccessibleName="操作详情";
        timer.Tick+=(o,e)=>Poll();
        hide.Tick+=(o,e)=>{hide.Stop();data.Notice="";Invalidate();};
        FormClosing+=(o,e)=>{if(data.Busy)e.Cancel=true;else ReleaseKey();};
        Shown+=(o,e)=>{timer.Start();SyncView();if(data.Ready && data.Page==1 && data.Popup=="")ScheduleScan();};
    }
    protected override void Dispose(bool disposing){
        if(disposing){
            CancelQuick();ReleaseKey();if(data.Book!=null)data.Book.EndSession();timer.Dispose();hide.Dispose();fields[1].Clear();
            foreach(var box in fields.Concat(new[]{input,report}))box.Font.Dispose();
            view.Dispose();
        }
        base.Dispose(disposing);
    }
    protected override void OnPaint(PaintEventArgs e){
        e.Graphics.ScaleTransform(scale,scale);view.Draw(e.Graphics,data,hovered,focused,down,input.Visible);
        base.OnPaint(e);
    }
    Point Logical(Point p){return new Point((int)(p.X/scale),(int)(p.Y/scale));}
    void Place(TextBox t,Rectangle r){
        t.SetBounds((int)Math.Round(r.X*scale),(int)Math.Round((r.Y+r.Height*.5)*scale-t.PreferredHeight*.5),
            (int)Math.Round(r.Width*scale),t.PreferredHeight);
    }
    void BeginInput(){
        if(data.SearchInput=="")return;
        requested=null;
        data.Notice="";focused="search";changing=true;input.Text=data.Query;changing=false;
        Invalidate();Update();Place(input,view.Field);input.Visible=true;input.Focus();input.SelectAll();
    }
    void EndInput(){if(input.Visible){input.Visible=false;Focus();}}
    void SyncView(){
        if(IsDisposed)return;
        bool edit=data.Popup=="edit",rename=data.Popup=="rename";
        if(!edit && !rename){foreach(var t in fields){if(t.Visible)t.Visible=false;t.Clear();}}
        if(edit || rename){
            for(int i=0;i<fields.Length;i++){
                var box=fields[i];box.Visible=edit || i==0;
                var r=View.EditorRect(i);r.Inflate(-7,-1);Place(box,r);
            }
            fields[1].Enabled=edit;
        }
        report.Visible=data.Popup=="report";
        if(report.Visible){
            report.SetBounds((int)(177*scale),(int)(140*scale),(int)(394*scale),(int)(250*scale));
            report.Text=(data.Details==""?ClientFolders.Guidance(data.Mode):data.Details).Replace("\r\n","\n").Replace("\n","\r\n");
            report.Select(0,0);
        }
        if(data.Notice!=""){hide.Stop();hide.Start();}
        hovered=focused=down="";Cursor=Cursors.Default;Invalidate();Update();
    }
    void Switch(ClientProfile c){
        CancelQuick();requested=null;revision++;data.Select(c);data.Persist();
        if(data.Fresh)data.Page=1;
        if(c!=null){PollGame();if(data.Page==1)ScheduleScan();}
    }
    async void ScheduleScan(){
        if(!data.Ready || data.Busy || data.Running)return;
        int mark=++revision;
        var op=new TaskRunner(data,"scan");
        try{
            await Task.Run(()=>op.Run(null,null));
            if(IsDisposed||revision!=mark||data.Busy)return;
            data.Mode=op.Mode;data.Continuing=op.Continuing;data.UpdatingEntry=op.Missing;
            if(data.Details=="" || !data.CanApply)data.Details=op.Result;
            Invalidate();
        }catch(Exception ex){
            if(!IsDisposed && mark==revision){data.Details=ex.Message;Invalidate();}
        }
    }
    void Progress(int pct,string msg){
        if(IsDisposed)return;
        BeginInvoke(new Action(()=>{if(!data.Busy)return;data.Percent=Math.Max(0,Math.Min(100,pct));data.Message=msg;Invalidate();}));
    }
    bool ConfirmRetry(string message){
        return (bool)Invoke(new Func<bool>(()=>MessageBox.Show(this,message,Text,MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)==DialogResult.Yes));
    }
    async void Operate(string kind,bool auto=false,string export=null,bool quick=false){
        if(data.Busy)return;
        revision++;
        var op=new TaskRunner(data,kind){Export=export};
        quickLaunching=quick;
        data.Busy=true;data.Popup="busy";data.Message=kind=="play"?"正在请求官方组件启动…":"正在核对当前客户端…";
        data.Seconds=data.Percent=0;work.Restart();SyncView();
        try{
            await Task.Run(()=>op.Run(Progress,ConfirmRetry));
            data.Details=op.Result??"已完成。";data.Failure=op.Failure;data.Popup="";
            if(kind=="play"){
                data.Running=op.Started;data.GameState=op.Started?1:0;data.Zh=data.ConfigChinese();
                data.Last=op.Started?(op.LaunchStage=="game-running"?"游戏已在运行":"游戏已启动，配置 "+data.ConfigLabel):"请查看启动详情";
                if(op.Started){
                    if(quick){
                        if(quickLaunching && data.QuickAllowed && op.GamePid>0)StartQuick(op.GamePid);
                        else data.Notice="已取消快捷登录，请手动登录。";
                    }else if(auto && data.SelectedHere && data.Prompt){
                        OfferWhenReady();
                        if(!data.Zh)data.Notice="未确认简中配置，仍可继续登录。";
                    }else data.Notice=data.Details;
                }else data.Popup="report";
            }else if(kind=="export"){data.Notice="诊断已导出到本机。";}
            else{
                if(kind=="restore" || kind=="residual" || kind=="check" || kind=="install")data.Residual=false;
                if(op.WroteOptions)data.CommitOptions();
                data.InspectQuick();
                if(kind=="check"){data.Mode=op.Mode;data.Continuing=op.Continuing;}
                data.Popup="report";
            }
        }catch(Exception ex){
            data.Failure=op.Failed(ex);
            if(kind=="check" || kind=="install")data.Residual=op.ResidualHint;
            data.Details=ex.Message;data.Popup="report";if(kind=="play")data.Last="启动未确认，请查看详情";
            data.InspectQuick();
        }finally{
            quickLaunching=false;data.Busy=false;work.Stop();SyncView();
            if(kind!="play" && kind!="export")ScheduleScan();
        }
    }
    void Browse(bool art){
        using(var pick=new FolderBrowserDialog{ShowNewFolderButton=false,Description=art?"选择战网版魔兽世界根目录（含 Data）":"选择无限客户端根目录（含 _forever_ 和 Data）"}){
            if(pick.ShowDialog(this)!=DialogResult.OK)return;
            if(art){
                string dir=ClientFolders.NormalizeDonor(pick.SelectedPath);
                if(!ClientFolders.Local(dir)||File.Exists(Path.Combine(dir,".octo-forever"))||
                   !Directory.Exists(Path.Combine(dir,"Data","data"))||!File.Exists(Path.Combine(dir,".build.info")))
                    throw new ArgumentException("请选择含 Data 的战网魔兽世界目录。");
                Installer.CheckTree(dir);data.Donor=dir;data.Maps=true;data.Popup="";
            }else{
                string path=ClientFolders.Normalize(pick.SelectedPath);
                Switch(data.Store.Find(path)??data.Store.Add(path,""));
            }
        }
    }
    void Export(){
        using(var dlg=new SaveFileDialog{Title="保存本地诊断报告",Filter="文本文件|*.txt",FileName="OctoCN-5.7.0-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".txt",RestoreDirectory=true}){
            if(dlg.ShowDialog(this)==DialogResult.OK)Operate("export",false,dlg.FileName);
        }
    }
    void Edit(int id){
        data.Edited=id<0?null:data.Entry(id);
        var row=data.Edited;
        fields[0].Text=row==null?"":row.Name;fields[1].Clear();
        fields[2].Text=row==null?"":row.Note;fields[3].Text=row==null?data.Filter:data.Client.Labels[id].Group;
        data.Remember=row!=null && row.Saved;data.Popup="edit";
    }
    void Launch(bool manual,bool doubleClick=false){
        if(!data.Ready){data.PopupList("clients");return;}
        if(doubleClick && !data.Running && data.Fresh){
            data.Page=1;data.Notice="请先安装中文，完成后再双击账号。";return;
        }
        if(doubleClick && data.QuickAllowed){
            if(data.GameState==3){data.Notice="同目录存在多个游戏窗口，请手动登录。";return;}
            if(!data.Store.IsCurrent()){data.Notice="客户端设置已变更，请重新打开助手。";return;}
            Operate("play",quick:true);
            return;
        }
        if(data.Running){
            if(data.GameState==4){data.Notice="请先处理游戏弹窗，再准备填写。";return;}
            if(data.GameState==3){data.Notice="同目录存在多个游戏窗口，请手动登录。";return;}
            if(data.SelectedHere){data.Zh=data.ConfigChinese();data.Popup="confirm";}
            else data.Notice="当前游戏已启动，请先选择账号或直接手动登录。";
            return;
        }
        if(!manual && data.Fresh){data.Page=1;Operate("install");return;}
        Operate("play",!manual && data.SelectedHere);
    }
    void Run(string id){
        ForgetClick();
        if(id=="" || data.Busy)return;
        if(id=="close"){Close();return;}
        if(quickRequest!=null){
            if(id!="cancel")return;
            CancelQuick();data.Popup="";data.Notice="已停止后续操作，请核对游戏中的填写和提交结果。";SyncView();return;
        }
        if(id=="cancel")assistedPoint=null;
        if(id=="min"){WindowState=FormWindowState.Minimized;return;}
        if(id=="search"){requested=null;BeginInput();return;}
        EndInput();requested=null;data.Notice="";
        try{
            string[] p=id.Split(':');int n=p.Length>1?Int32.Parse(p[1]):0;
            if(!data.Ready && new[]{"primary","manual","edit","add","patch","restore","check","prompt","quickSetting","calibrate","diagnose","defaults","rescan","export","reload"}.Contains(p[0])){
                data.PopupList("clients");SyncView();return;
            }
            switch(p[0]){
                case "browse":Browse(false);break;
                case "paths":data.PopupList("clients");break;
                case "client":Switch(data.Store.Clients[n]);break;
                case "reload":Switch(data.Client);break;
                case "rename":
                    data.ClientIndex=n;fields[0].Text=data.Store.Clients[n].Title;data.Popup="rename";break;
                case "saveTitle":
                    string title=fields[0].Text.Trim();
                    if(!LoginBook.Field(title,36))throw new ArgumentException("请使用 1 至 36 个字符命名。");
                    data.Store.Clients[data.ClientIndex].Title=title;data.Persist();data.PopupList("clients");break;
                case "drop":data.Popup="drop";break;
                case "yesDrop":
                    var item=data.Store.Clients[data.ClientIndex];data.Store.Clients.Remove(item);
                    if(data.Client==item)Switch(data.Store.Clients.FirstOrDefault());
                    else{data.PopupList("clients");data.Persist();}break;
                case "more":data.Offset+=4;break;
                case "less":data.Offset=Math.Max(0,data.Offset-4);break;
                case "add":case "edit":
                    if(data.Book==null){data.Notice="本机账号库不可用，请重新读取或手动登录。";break;}
                    Edit(id=="add"?-1:n);break;
                case "save":data.SaveAccount(fields[0].Text,fields[2].Text,fields[3].Text,fields[1].Text);break;
                case "remember":data.Remember=!data.Remember;break;
                case "askDelete":data.Popup="delete";break;
                case "choose":if(data.Popup=="source" && n==1)Browse(true);else data.Action(id);break;
                case "quick":
                    if(data.Page!=0 || data.Popup!="" || !data.Visible.Skip(data.PageNum*4).Take(4).Contains(n))break;
                    data.Pick(n);Launch(false,true);break;
                case "primary":Launch(false);break;
                case "manual":Launch(true);break;
                case "calibrate":data.Zh=data.ConfigChinese();data.Popup="calibrate";break;
                case "learn":case "approve":
                    if(data.Book==null){data.Popup="";data.Notice="请手动登录，账号库暂不可用。";break;}
                    BeginSequence(id=="learn"||data.Layout==null,id=="approve");break;
                case "cancel":if(sequence!=null)Stop("已取消。");else data.Action(id);break;
                case "diagnose":data.Zh=data.ConfigChinese();data.Action(id);break;
                case "details":case "log":data.Popup="report";break;
                case "export":Export();break;
                case "rescan":data.InspectQuick();data.Details="";ScheduleScan();data.Notice="已重新读取客户端状态。";break;
                case "defaults":if(data.Popup!="reset")data.Popup="reset";else{data.Action(id);data.Popup="";}break;
                case "patch":
                    if(data.NeedsRestore)data.Popup="restore";
                    else if(!data.CanApply)Operate("check");
                    else if(data.Mode==EntryMode.Active && !data.Changed){
                        if(data.UpdatingEntry)Operate("entry");else data.Popup="again";
                    }else Operate("install");
                    break;
                case "restore":data.Popup="restore";break;
                case "yesResidual":Operate("residual");break;
                case "yesRestore":Operate("restore");break;
                case "yesInstall":Operate("install");break;
                case "check":Operate("check");break;
                case "tab":case "link":
                    data.Action(id);if(data.Page==1)ScheduleScan();break;
                default:data.Action(id);break;
            }
        }catch(ArgumentException e){data.Notice=e.Message;}
        catch(InvalidOperationException e){data.Notice=e.Message;}
        catch(Exception){data.Notice="操作未完成，请重新读取本机资料，或手动登录。";}
        if(IsDisposed)return;
        SyncView();
        if((id=="add" || id.StartsWith("edit:") || id.StartsWith("rename:")) && fields[0].Visible)fields[0].Focus();
    }
}
#endif
