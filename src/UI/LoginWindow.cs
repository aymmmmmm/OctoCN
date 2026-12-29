#if !TEST
using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

// The UI and coordinator are shared by the portable package and the installed
// desktop entry. A confirmation is scoped to one book, process and window.
internal sealed partial class Window : Form {
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hwnd,int id,uint mods,uint key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hwnd,int id);
    readonly Stopwatch sequenceWatch=new Stopwatch();
    LoginSequence sequence;
    LoginTarget target;
    LoginBook.Entry pending;
    bool offerAfterLearning;
    bool quickLaunching;
    QuickLogin quickRequest;
    LoginPoint assistedPoint;
    void CancelQuick(){
        if(quickRequest!=null)quickRequest.Cancel();
        quickRequest=null;assistedPoint=null;
    }
    async void StartQuick(int pid){
        var book=data.Book;
        var person=data.Selected;
        var client=data.Client;
        var dest=new LoginTarget(data.Root);
        long started;
        try{
            using(var proc=Process.GetProcessById(pid))started=proc.StartTime.ToUniversalTime().Ticks;
        }catch(Exception){data.Notice="游戏进程已变化，请重新选择账号。";return;}
        var request=new QuickLogin(data.Root,pid,started);
        var owner=Handle;var profiles=data.Store;
        quickRequest=request;data.Popup="quickWait";data.Seconds=QuickLogin.LimitSeconds;
        QuickResult result;
        try{
            result=await Task.Run(()=>dest.TryQuick(request,owner,profiles,book,person));
        }catch(Exception){result=QuickResult.Stopped;}
        if(IsDisposed || request!=quickRequest)return;
        quickRequest=null;data.Popup="";
        if(!request.Active || client!=data.Client || book!=data.Book || person!=data.Selected || !data.QuickAllowed)
            result=QuickResult.Stopped;
        request.Cancel();
        switch(result){
            case QuickResult.Assisted:
                assistedPoint=dest.AssistedPoint;
                data.Zh=data.ConfigChinese();
                if(data.Layout==null){
                    data.Popup="confirm";data.Notice="请先校准，之后可直接用 F8、F9 辅助填写。";
                }else try{
                    BeginSequence(false,false);
                    if(sequence!=null)data.Notice=person.Available?"已转为辅助填写，请先清空两个输入框。":"仅辅助填写账号，密码请自行输入。";
                }catch(Exception){assistedPoint=null;data.Notice="无法开始辅助填写，请手动登录。";}
                break;
            case QuickResult.Manual:data.Notice="账号已填写，请自行输入密码并登录。";break;
            case QuickResult.Conflict:data.Notice="登录页已有其他账号，未覆盖，请手动核对。";break;
            case QuickResult.Inspect:data.Notice="填写或提交结果未确认，已停止，请核对游戏窗口。";break;
            case QuickResult.Submitted:data.Notice="已请求登录一次，请在游戏中查看结果。";break;
            default:data.Notice="未确认窗口或登录控件，已停止，请手动登录。";break;
        }
        if(data.Notice!="")data.Last=data.Notice;
        SyncView();
    }
    int keyId;
    void BeginSequence(bool learn,bool offer){
        if(sequence!=null || data.Book==null || !data.Ready)return;
        data.Zh=data.ConfigChinese();
        if(!learn && (!data.SelectedHere || data.Layout==null))throw new InvalidOperationException("请重新选择账号并核对校准。");
        target=new LoginTarget(data.Root);
        pending=learn?null:data.Selected;
        sequence=new LoginSequence(learn,data.Layout,pending!=null && pending.Available);
        sequenceWatch.Restart();offerAfterLearning=offer;
        data.Popup="sequence";data.Seconds=45;Bind();
    }
    void Bind(){
        int key=sequence.Key;
        if(!RegisterHotKey(Handle,4500+key,0x4000,(uint)(key==8?Keys.F8:Keys.F9))){
            Stop("F"+key+" 已被占用。可继续手动登录。");return;
        }
        keyId=4500+key;
        data.Message=(sequence.Learning?"校准":"填写")+"  ·  点击"+(key==8?"账号":"密码")+"框中央，按 F"+key+" 确认";
    }
    void ReleaseKey(){if(keyId!=0){UnregisterHotKey(Handle,keyId);keyId=0;}}
    void Stop(string message){
        ReleaseKey();sequenceWatch.Reset();pending=null;sequence=null;target=null;
        data.Popup="";data.Notice=message;offerAfterLearning=false;assistedPoint=null;
    }
    protected override void WndProc(ref Message m){
        if(m.Msg!=0x0312){base.WndProc(ref m);return;}
        if(sequence==null || keyId==0 || m.WParam.ToInt64()!=keyId)return;
        int key=keyId-4500;ReleaseKey();
        try{
            var point=target.Capture();
            if(assistedPoint!=null && !assistedPoint.Same(point))throw new InvalidOperationException();
            if(sequence.Confirm(key,sequenceWatch.ElapsedMilliseconds,point,password=>{
                if(password)data.Book.WithSecret(pending,value=>target.Write(point,value));
                else target.Write(point,pending.Name.ToCharArray());
            })){Bind();SyncView();return;}
            if(sequence.Learning){
                bool offer=offerAfterLearning;
                data.Client.Layout(data.Zh,sequence.Learned);
                var original=assistedPoint;
                Stop("已完成校准。");data.Persist();
                if(offer && data.SelectedHere){assistedPoint=original;data.Popup="confirm";}
            }else Stop("请核对填写结果，补充缺少的内容，最后手动提交。");
        }catch(Exception){
            Stop("未确认登录页或位置有变化，已停止。请核对已填写内容并手动登录。");
        }
        SyncView();
    }
    // Only inspect the selected game's own login-state record. No screen
    // capture, global input monitoring, forced focus or password submission.
    static int GameStatus(string folder){
        string exe=Path.Combine(folder,@"_forever_\Wow.exe");
        var procs=Process.GetProcessesByName("Wow");int count=0;bool ready=false,dialog=false;
        try{
            foreach(var p in procs)try{
                if(p.HasExited || !ClientProfile.Same(p.MainModule.FileName,exe))continue;
                count++;
                dialog=LoginTarget.HasDialog(p.MainWindowHandle);
                var started=p.StartTime.ToUniversalTime();
                ready=LoginState.FromFile(Path.Combine(folder,@"_forever_\Diagnostics\login-state.jsonl"),p.Id,started);
            }catch(Exception){}
            return count==0?0:count>1?3:dialog?4:ready?2:1;
        }finally{foreach(var p in procs)p.Dispose();}
    }
    LoginBook.Entry requested;
    DateTime until;
    void OfferWhenReady(){
        requested=data.Selected;until=DateTime.UtcNow.AddSeconds(90);
        data.Notice="已启动。确认登录页后将提示填写，也可以手动登录。";
    }
    void Poll(){
        if(data.Busy){data.Seconds=(int)work.Elapsed.TotalSeconds;Invalidate();return;}
        if(quickRequest!=null){
            data.Seconds=Math.Max(0,QuickLogin.LimitSeconds-(int)quickRequest.Clock.Elapsed.TotalSeconds);
            if(!quickRequest.Active){
                CancelQuick();data.Popup="";data.Notice="快捷登录超时，已停止后续操作，请核对游戏窗口。";SyncView();
            }else Invalidate();
            return;
        }
        if(sequence!=null){
            data.Seconds=Math.Max(0,45-(int)sequenceWatch.Elapsed.TotalSeconds);
            if(data.Seconds<=0){Stop("已过 45 秒，请重新确认。");SyncView();}
            else Invalidate();
            return;
        }
        if(data.Popup!="" || !data.Ready || polling || ++ticks%5!=0)return;
        PollGame();
    }
    bool polling;
    int ticks;
    async void PollGame(){
        polling=true;var client=data.Client;int mark=revision;
        try{
            int status=await System.Threading.Tasks.Task.Run(()=>GameStatus(client.Root));
            if(IsDisposed || mark!=revision || client!=data.Client || data.Popup!="" || data.Busy)return;
            if(status!=data.GameState){
                data.GameState=status;data.Running=status>0;
                data.Zh=data.ConfigChinese();
                if(status==0)data.Last="游戏已退出";
                Invalidate();
            }
            if(requested!=null){
                if(requested!=data.Selected || !data.SelectedHere || !data.Prompt ||
                   DateTime.UtcNow>=until || status==3){
                    requested=null;data.Notice=status==3?"有多个游戏窗口，请手动登录。":"未自动提示，进入登录页后仍可点「准备填写」。";
                    SyncView();
                }
                else if(status==2 && data.Page==0 && !input.Visible && down=="" && data.Drag<0){
                    requested=null;data.Popup="confirm";data.Notice="";SyncView();
                }
            }
        }catch(Exception){}finally{polling=false;}
    }
}
#endif
