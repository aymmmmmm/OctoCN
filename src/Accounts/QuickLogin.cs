using System;
using System.Diagnostics;
using System.Threading;

// Only a deliberate double-click may create one request. No stored password,
// screen coordinates, keystrokes or automatic retries belong in this policy.
internal enum QuickResult { Assisted, Stopped, Conflict, Manual, Inspect, Submitted }
internal interface ILoginForm {
    bool Matches();
    string Account {get;}
    void SetAccount(string name);
    void SetPassword(char[] value);
    void Submit();
}

internal sealed class QuickLogin {
    internal const int LimitSeconds=90;
    internal readonly string Root;
    internal readonly int Pid;
    internal readonly long Started;
    internal readonly Stopwatch Clock=Stopwatch.StartNew();
    int claimed;
    volatile bool cancelled;
    internal bool Active {get{return !cancelled && Clock.ElapsedMilliseconds<LimitSeconds*1000;}}
    internal void Cancel(){cancelled=true;}
    internal QuickLogin(string root,int pid,long started){
        if(String.IsNullOrWhiteSpace(root) || pid<=0 || started<=0)throw new ArgumentException();
        Root=root;Pid=pid;Started=started;
    }
    internal bool Matches(string root,int pid,long started,int count){
        return Active && count==1 && pid==Pid && started==Started &&
            String.Equals(root,Root,StringComparison.OrdinalIgnoreCase);
    }
    // A launcher may trust a positively identified field, never a screen location.
    internal static bool AccountLabel(string name){
        switch((name??"").Trim().TrimEnd(':','：').Trim().ToLowerInvariant()){
            case "account":case "account name":case "accountname":case "username":case "user name":
            case "email":case "email address":case "e-mail":case "帐号":case "账号":
            case "用户名":case "电子邮件":case "邮箱":case "游戏账号":return true;
            default:return false;
        }
    }
    internal static bool LoginButton(string name){
        switch((name??"").Trim().ToLowerInvariant()){
            case "登录":case "登 录":case "登錄":case "log in":case "login":case "sign in":return true;
            default:return false;
        }
    }
    internal QuickResult Run(string name,Action<Action<char[]>> secret,ILoginForm form,Func<bool> ready){
        if(Interlocked.Exchange(ref claimed,1)!=0 || String.IsNullOrEmpty(name))return QuickResult.Stopped;
        bool changed=false;
        try{
            if(!Active || !ready())return QuickResult.Stopped;
            if(form==null)return QuickResult.Assisted;
            if(!form.Matches())return QuickResult.Stopped;
            string before=form.Account;
            if(before!=name && before!="")return QuickResult.Conflict;
            if(secret==null)return before==""?QuickResult.Assisted:QuickResult.Manual;
            if(before==""){
                if(!form.Matches() || !ready() || form.Account!="" || !Active)return QuickResult.Stopped;
                changed=true;
                form.SetAccount(name);
            }
            if(!Active || !form.Matches() || form.Account!=name)
                return changed?QuickResult.Inspect:QuickResult.Stopped;
            bool filled=false,attempted=false;
            secret(value=>{
                if(attempted || value==null || value.Length==0 || !Active || !form.Matches() ||
                   !ready() || form.Account!=name || !Active)throw new InvalidOperationException();
                attempted=changed=true;
                form.SetPassword(value);
                filled=true;
            });
            if(!filled || !Active || !form.Matches() || !ready() || form.Account!=name || !Active)
                return changed?QuickResult.Inspect:QuickResult.Stopped;
            form.Submit();
            return QuickResult.Submitted;
        }catch(Exception){
            // A provider may have performed a write even if the call failed.
            // Never repeat a partial write or submit, or arm automatic fallback.
            return changed?QuickResult.Inspect:QuickResult.Stopped;
        }
    }
}
