#if !TEST
using System;
using System.IO;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Automation;

// This adapter runs on a worker, never the WinForms thread. It deliberately
// does not drive a rendered canvas with guessed clicks, Tab or Enter.
internal sealed class QuickForm : ILoginForm {
    readonly int pid;
    readonly QuickLogin request;
    readonly string expectedName;
    readonly IntPtr window;
    readonly AutomationElement account,password,login;
    readonly ValuePattern user,secret;
    readonly InvokePattern submit;
    QuickForm(QuickLogin attempt,string name,IntPtr handle,AutomationElement a,AutomationElement p,AutomationElement b){
        request=attempt;expectedName=name;
        pid=request.Pid;window=handle;account=a;password=p;login=b;
        user=(ValuePattern)a.GetCurrentPattern(ValuePattern.Pattern);
        secret=(ValuePattern)p.GetCurrentPattern(ValuePattern.Pattern);
        submit=(InvokePattern)b.GetCurrentPattern(InvokePattern.Pattern);
    }
    static bool Exposed(AutomationElement a,int pid){
        return a.Current.ProcessId==pid && !a.Current.IsOffscreen && !a.Current.BoundingRectangle.IsEmpty;
    }
    static bool Find(int pid,IntPtr window,out AutomationElement a,out AutomationElement p,out AutomationElement b){
        a=p=b=null;
        var root=AutomationElement.FromHandle(window);
        if(root.Current.ProcessId!=pid || !root.Current.IsEnabled || root.Current.IsOffscreen)throw new InvalidOperationException();
        var type=AutomationElement.ControlTypeProperty;
        var controls=root.FindAll(TreeScope.Descendants,new OrCondition(
            new PropertyCondition(type,ControlType.Edit),new PropertyCondition(type,ControlType.Button),
            new PropertyCondition(type,ControlType.Window)));
        bool any=false;
        foreach(AutomationElement c in controls){
            if(!Exposed(c,pid))continue;
            any=true;
            if(c.Current.ControlType==ControlType.Window)throw new InvalidOperationException();
            if(c.Current.ControlType==ControlType.Button){
                if(!QuickLogin.LoginButton(c.Current.Name))continue;
                if(b!=null)throw new InvalidOperationException();
                b=c;
            }else if(c.Current.ControlType==ControlType.Edit){
                if(!c.Current.IsEnabled || !c.Current.IsKeyboardFocusable)throw new InvalidOperationException();
                if(c.Current.IsPassword){
                    if(p!=null)throw new InvalidOperationException();
                    p=c;
                }else{
                    if(a!=null || !(QuickLogin.AccountLabel(c.Current.Name) ||
                       QuickLogin.AccountLabel(c.Current.AutomationId)))throw new InvalidOperationException();
                    a=c;
                }
            }
        }
        if(any && (a==null || p==null || b==null))throw new InvalidOperationException();
        return any;
    }
    internal static QuickForm Open(QuickLogin request,LoginPoint point,string name){
        AutomationElement a,p,b;
        // No exposed controls is the normal canvas fallback. Ambiguous or
        // read-only forms are not equivalent to an empty canvas.
        if(!Find(point.Pid,point.Window,out a,out p,out b))return null;
        var form=new QuickForm(request,name,point.Window,a,p,b);
        if(!form.Writable())throw new InvalidOperationException();
        return form;
    }
    bool Writable(){
        return !user.Current.IsReadOnly && !secret.Current.IsReadOnly &&
               password.Current.IsPassword && !account.Current.IsPassword;
    }
    public bool Matches(){
        AutomationElement a,p,b;
        return Find(pid,window,out a,out p,out b) && Automation.Compare(a,account) &&
            Automation.Compare(p,password) && Automation.Compare(b,login) && Writable();
    }
    public string Account {get{return user.Current.Value;}}
    void FinalCheck(string name){
        if(Account!=name || !LoginTarget.Foreground(window) || !request.Active)throw new InvalidOperationException();
    }
    public void SetAccount(string name){FinalCheck("");user.SetValue(name);}
    public void SetPassword(char[] value){
        // ValuePattern sets the field as a whole. Never read its contents.
        if(!password.Current.IsPassword)throw new InvalidOperationException();
        FinalCheck(expectedName);
        secret.SetValue(new string(value));
    }
    public void Submit(){
        if(!login.Current.IsEnabled)throw new InvalidOperationException();
        FinalCheck(expectedName);
        submit.Invoke();
    }
}

internal sealed partial class LoginTarget {
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr window);

    internal static bool Foreground(IntPtr window){
        return GetForegroundWindow()==window && !HasDialog(window);
    }

    // Scope enumeration to the selected installation. Do not choose the first
    // instance or use an unrelated process from the same-named game.
    bool Unique(QuickLogin request){
        int count=0;
        var all=Process.GetProcessesByName("Wow");
        try{
            foreach(var p in all){
                if(p.HasExited)continue;
                if(!ClientProfile.Same(p.MainModule.FileName,exe))continue;
                count++;
                if(!request.Matches(Path.GetDirectoryName(Path.GetDirectoryName(exe)),p.Id,
                    p.StartTime.ToUniversalTime().Ticks,count))return false;
            }
            return count==1;
        }finally{foreach(var p in all)p.Dispose();}
    }
    LoginPoint Observe(QuickLogin request,Process p){
        if(!request.Active || p.HasExited || !Unique(request))throw new InvalidOperationException();
        p.Refresh();
        var handle=p.MainWindowHandle;
        if(handle==IntPtr.Zero || !IsWindowVisible(handle) || IsIconic(handle) || HasDialog(handle))return null;
        int pid,generation;
        Rect r;
        if(GetWindowThreadProcessId(handle,out pid)==0 || pid!=request.Pid || !GetClientRect(handle,out r))
            throw new InvalidOperationException();
        if(!LoginState.FromFile(log,pid,p.StartTime.ToUniversalTime(),out generation))return null;
        return new LoginPoint{Pid=pid,Born=request.Started,Window=handle,Generation=generation,
            Size=new System.Drawing.Size(r.R-r.L,r.B-r.T)};
    }
    internal LoginPoint AssistedPoint {get;private set;}
    internal QuickResult TryQuick(QuickLogin request,IntPtr owner,Profiles profiles,LoginBook book,LoginBook.Entry entry){
        Installer.CheckTree(exe);
        using(var guard=new Mutex(false,@"Local\OctoCN.Quick."+request.Pid))
        using(var process=Process.GetProcessById(request.Pid)){
            try{if(!guard.WaitOne(0))return QuickResult.Stopped;}
            catch(AbandonedMutexException){guard.ReleaseMutex();return QuickResult.Stopped;}
            try{
                bool activated=false;
                LoginPoint pinned=null;
                while(request.Active){
                    var point=Observe(request,process);
                    if(pinned!=null && !pinned.Same(point))return QuickResult.Stopped;
                    if(point!=null){
                        if(pinned==null)pinned=point;
                        IntPtr foreground=GetForegroundWindow();
                        // Only hand off our own active window, once, on a double-click.
                        if(!activated && foreground==owner && request.Active){
                            activated=true;
                            SetForegroundWindow(point.Window);
                        }
                        if(GetForegroundWindow()==point.Window){
                            Func<bool> ready=()=>request.Active && profiles.IsCurrent() &&
                                point.Same(Observe(request,process)) && Foreground(point.Window);
                            var form=QuickForm.Open(request,point,entry.Name);
                            Action<Action<char[]>> read=null;
                            if(entry.Available)read=use=>book.WithSecret(entry,use);
                            var result=request.Run(entry.Name,read,form,ready);
                            if(result==QuickResult.Assisted)AssistedPoint=point;
                            return result;
                        }
                    }
                    Thread.Sleep(300);
                }
                return QuickResult.Stopped;
            }finally{guard.ReleaseMutex();}
        }
    }
}
#endif
