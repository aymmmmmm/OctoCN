using System;
using System.IO;
using System.Text;
using System.Drawing;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

// Read only the status fields used by the supplied login assistant. Do not
// interpret a missing or malformed record as "waiting for a password".
[DataContract]
internal sealed class LoginState {
    [DataMember] public string kind {get;set;}
    [DataMember] public int? pid {get;set;}
    [DataMember] public int? generation {get;set;}
    [DataMember] public int? frame_command {get;set;}
    [DataMember] public int? credentials_state {get;set;}
    [DataMember] public int? auth_state {get;set;}
    internal static bool AtLogin(string text,int process){
        int generation;
        return AtLogin(text,process,out generation);
    }
    internal static bool AtLogin(string text,int process,out int generation){
        generation=0;
        if(process<=0 || text==null || text.Length>65536)return false;
        var lines=text.Split('\n');
        var parser=new DataContractJsonSerializer(typeof(LoginState));
        for(int i=lines.Length-1;i>=0;--i){
            var line=lines[i].Trim().TrimStart('\ufeff');
            if(line.Length==0)continue;
            if(line.Length>16384 || line[0]!='{' || line[line.Length-1]!='}')return false;
            LoginState row;
            try{
                using(var input=new MemoryStream(Encoding.UTF8.GetBytes(line)))
                    row=(LoginState)parser.ReadObject(input);
            }catch(SerializationException){return false;}
            catch(System.Xml.XmlException){return false;}
            if(row==null || row.kind!="login-state-v1")continue;
            if(!row.pid.HasValue)return false;
            if(row.pid!=process)continue;
            if(row.generation>=1 && row.frame_command==2 && row.credentials_state==0 && row.auth_state==0){
                generation=row.generation.Value;
                return true;
            }
            return false;
        }
        return false;
    }
    internal static bool FromFile(string file,int pid,DateTime started){
        int generation;
        return FromFile(file,pid,started,out generation);
    }
    internal static bool FromFile(string file,int pid,DateTime started,out int generation){
        generation=0;
        Installer.CheckTree(file);
        if(!File.Exists(file) || File.GetLastWriteTimeUtc(file)<started)return false;
        using(var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
            long length=stream.Length;
            int n=(int)Math.Min(length,65536);
            if(n==0)return false;
            stream.Position=length-n;
            using(var r=new BinaryReader(stream)){
                byte[] bytes=r.ReadBytes(n);
                if(bytes.Length!=n || stream.Length!=length)return false;
                int offset=n==length?0:Array.IndexOf(bytes,(byte)10)+1;
                if(n!=length && offset==0)return false;
                return AtLogin(Encoding.UTF8.GetString(bytes,offset,n-offset),pid,out generation);
            }
        }
    }
}

internal sealed class LoginPoint {
    internal Size Size;
    internal Point Cursor;
    internal int Pid,Generation;
    internal long Born;
    internal IntPtr Window;
    internal bool Same(LoginPoint b){
        return b!=null && b.Window==Window && Window!=IntPtr.Zero && b.Pid==Pid && Pid>0 && Born==b.Born && Generation==b.Generation && Size==b.Size;
    }
}
// A one-shot confirmation authorizes at most one field. A second confirmation
// can only address the same foreground client, in the same login session.
internal sealed class LoginSequence {
    internal readonly bool Learning;
    readonly LoginBook.Layout positions;
    readonly bool second;
    LoginPoint first;
    internal int Step {get;private set;}
    internal int Key {get{return Step==1?9:8;}}
    internal LoginBook.Layout Learned {get;private set;}
    internal LoginSequence(bool learn,LoginBook.Layout pos,bool hasPassword){
        Learning=learn;positions=pos;second=learn||hasPassword;
        if(!learn && (pos==null || !pos.Valid))throw new InvalidOperationException("请先校准两个输入框。");
    }
    internal bool Confirm(int key,long elapsed,LoginPoint point,Action<bool> fill){
        int index=Step;Step=2;
        if(index>=2 || key!=8+index || elapsed<0 || elapsed>=45000 || point==null ||
           point.Pid<=0 || point.Window==IntPtr.Zero || (index==1 && !first.Same(point)))
            throw new InvalidOperationException("确认已取消或目标窗口已变化。请重新开始。");
        bool password=index==1;
        if(Learning){
            if(password){
                var saved=new LoginBook.Layout{Size=point.Size,Account=first.Cursor,Password=point.Cursor};
                if(!saved.Valid)throw new InvalidOperationException("请按顺序校准账号框和下方的密码框。");
                Learned=saved;
            }
        }else{
            if(!positions.Near(point.Size,point.Cursor,password))
                throw new InvalidOperationException("鼠标位置或窗口大小与校准不符，请移到框中央或重新校准。");
            fill(password);
        }
        if(!password && second){first=point;Step=1;return true;}
        return false;
    }
}

#if !TEST
internal sealed partial class LoginTarget {
    readonly string exe,log;
    internal LoginTarget(string root){
        exe=Path.Combine(root,"_forever_","Wow.exe");
        log=Path.Combine(root,"_forever_","Diagnostics","login-state.jsonl");
    }
    [StructLayout(LayoutKind.Sequential)] struct Rect {internal int L,T,R,B;}
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr w,out int pid);
    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr w,out Rect size);
    [DllImport("user32.dll")] static extern bool GetCursorPos(out Point cursor);
    [DllImport("user32.dll")] static extern bool ScreenToClient(IntPtr w,ref Point cursor);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point pt);
    [DllImport("user32.dll")] static extern bool IsWindowUnicode(IntPtr window);
    [DllImport("user32.dll",ExactSpelling=true)] static extern IntPtr SendMessageTimeoutW(
        IntPtr window,uint message,IntPtr value,IntPtr repeat,uint options,uint timeout,out IntPtr result);
    [DllImport("user32.dll")] static extern bool IsWindowEnabled(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] static extern IntPtr GetLastActivePopup(IntPtr hwnd);
    internal static bool HasDialog(IntPtr main){
        if(main==IntPtr.Zero)return false;
        IntPtr popup=GetLastActivePopup(main);
        return !IsWindowEnabled(main) || (popup!=IntPtr.Zero && popup!=main && IsWindowVisible(popup));
    }
    static void Check(bool ok){
        if(!ok)throw new InvalidOperationException("请确认选定目录的游戏在前台登录页，且鼠标在输入框中央。");
    }
    static LoginPoint Active(){
        IntPtr h=GetForegroundWindow();
        int pid;Rect rc;Point p;
        Check(h!=IntPtr.Zero && IsWindowUnicode(h));
        Check(GetWindowThreadProcessId(h,out pid)!=0);
        Check(GetClientRect(h,out rc));Check(GetCursorPos(out p));
        Check(WindowFromPoint(p)==h && ScreenToClient(h,ref p));
        return new LoginPoint{Pid=pid,Window=h,Cursor=p,Size=new Size(rc.R-rc.L,rc.B-rc.T)};
    }
    internal LoginPoint Capture(){
        var pt=Active();
        Installer.CheckTree(exe);
        using(var proc=Process.GetProcessById(pt.Pid)){
            Check(!proc.HasExited && String.Equals(proc.MainModule.FileName,exe,StringComparison.OrdinalIgnoreCase));
            Check(proc.MainWindowHandle==pt.Window && !HasDialog(pt.Window));
            var time=proc.StartTime.ToUniversalTime();
            pt.Born=time.Ticks;
            if(!LoginState.FromFile(log,pt.Pid,time,out pt.Generation))
                throw new InvalidOperationException("未确认当前进程停在账号登录页。请手动输入，启动和汉化不受影响。");
        }
        return pt;
    }
    // Address one verified window only. No clipboard, mouse clicks, focus
    // changes, key simulation across applications, submit key or retries.
    internal void Write(LoginPoint expected,char[] characters){
        var current=Capture();Check(expected.Same(current));
        using(var proc=Process.GetProcessById(expected.Pid)){
            Check(proc.StartTime.ToUniversalTime().Ticks==expected.Born);
            foreach(char c in characters){
                var active=Active();
                Check(!proc.HasExited && !HasDialog(expected.Window) && active.Window==expected.Window && active.Pid==expected.Pid &&
                    active.Size==expected.Size && active.Cursor==expected.Cursor && !Char.IsControl(c));
                IntPtr result;
                Check(SendMessageTimeoutW(active.Window,0x102,(IntPtr)(int)c,(IntPtr)1,0x22,120,out result)!=IntPtr.Zero);
            }
        }
    }
}
#endif
