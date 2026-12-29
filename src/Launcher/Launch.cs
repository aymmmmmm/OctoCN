using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.ComponentModel;
using System.Collections.Generic;

internal sealed partial class Installer {
    const string LauncherDigest="b22c6536fdee05dab4e383c84102f5bb26de668497864d2a3a77e869ec630db5";
    const string OfficialAdvice="中文文件已保留。请使用官方启动器进入游戏。";
    internal abstract class PlayHost {
        internal abstract bool Trusted(string path,string digest,PinnedFiles pins);
        internal abstract void Open(string program,string work);
        internal virtual string Launcher(string root){return Path.Combine(root,"OctoLauncher.exe");}
        internal int Pid;
        internal virtual bool Resident(string path){return false;}
        internal abstract string Desktop();
        internal abstract void Link(string file,string program,string root);
    }
    internal bool Started,ManageShortcut;
    static bool PlayError(Exception ex){
        return OptionalFailure(ex) || ex is Win32Exception || ex is COMException ||
            ex is TargetInvocationException || ex is MissingMethodException;
    }
#if !TEST
    sealed partial class DesktopPlay:ForeverHost {
        internal override bool Trusted(string path,string digest,PinnedFiles pins){
            CheckTree(path);
            return File.Exists(path) && Digest(pins.Read(path))==digest;
        }
        internal override string Launcher(string root){
            string local=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Programs","OctoLauncher","OctoLauncher.exe");
            return File.Exists(local)?local:base.Launcher(root);
        }
        internal override bool Resident(string path){
            var all=Process.GetProcessesByName("OctoLauncher");
            try{
                foreach(var p in all)try{
                    if(!p.HasExited && String.Equals(p.MainModule.FileName,path,StringComparison.OrdinalIgnoreCase))return true;
                }catch(InvalidOperationException){}catch(Win32Exception){}
                return false;
            }finally{foreach(var p in all)p.Dispose();}
        }
        static ProcessStartInfo Command(string exe,string dir){
            Need(String.Equals(Path.GetFileName(exe),"OctoLauncher.exe",StringComparison.OrdinalIgnoreCase) &&
                Path.IsPathRooted(exe) && dir==Path.GetDirectoryName(exe),OfficialAdvice);
            return new ProcessStartInfo(exe){WorkingDirectory=dir,UseShellExecute=false};
        }
        internal override void Open(string program,string work){
            using(var child=Process.Start(Command(program,work))){
                Need(child!=null,OfficialAdvice);
                Pid=child.Id;
            }
        }
        // WSH automation is optional. Saving the link never invokes the target.
        internal override string Desktop(){return Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);}
        internal override void Link(string file,string program,string root){
            var type=Type.GetTypeFromProgID("WScript.Shell");
            Need(type!=null,"系统不支持快捷方式。");
            object shell=Activator.CreateInstance(type),link=null;
            try{
                link=type.InvokeMember("CreateShortcut",BindingFlags.InvokeMethod,null,shell,new object[]{file});
                var attrs=new Dictionary<string,string>{{"TargetPath",program},{"WorkingDirectory",Path.GetDirectoryName(program)},
                    {"Arguments","--play \""+root+"\""},{"Description","OctoCN 5.7.0 启动无限"}};
                foreach(var p in attrs)link.GetType().InvokeMember(p.Key,BindingFlags.SetProperty,null,link,new object[]{p.Value});
                link.GetType().InvokeMember("Save",BindingFlags.InvokeMethod,null,link,null);
            }finally{
                if(link!=null)Marshal.FinalReleaseComObject(link);
                if(shell!=null)Marshal.FinalReleaseComObject(shell);
            }
        }
    }
#endif
    void StartSelected(){
#if TEST
        throw new InvalidOperationException("测试程序禁止启动进程。");
#else
        PlaySelected(new DesktopPlay());
#endif
    }
    // Only an explicit launch command can reach this method. An install,
    // inspection or restore never starts a process, even after a failure.
    internal string Stage {get{return launchStage;}}
    internal int GamePid {get;private set;}
    internal string Preference {get{return preference;}}
    string launchStage,launchReason,preference;
    long preferenceMs;
    internal bool CanOfferAssistant {get{return Started || launchStage=="official-running" || launchStage=="game-running";}}
    internal bool LanguageNotice {get{return launchStage=="game-started" && preference!="wrote-zhCN" && preference!="already-zhCN";}}
    internal void PlaySelected(PlayHost host){
        Started=false;GamePid=0;
        launchStage="preflight";launchReason="none";preference="not-requested";preferenceMs=0;
        var watch=Stopwatch.StartNew();
        try{
            PlayCore(host);
            if(launchStage=="game-running" || launchStage=="game-started")GamePid=host.Pid;
        }
        finally{
            watch.Stop();
            try{
                var status="OctoCN-5.7.0\n";
                string file=Store+"/last-launch-570.txt";
                if(Installed && (!File.Exists(P(file)) || (new FileInfo(P(file)).Length<1024 && File.ReadAllText(P(file)).StartsWith(status,StringComparison.Ordinal))))
                    Atomic(file,Encoding.UTF8.GetBytes(status+DateTime.UtcNow.ToString("o")+" stage="+launchStage+
                        " reason="+launchReason+" pid="+host.Pid+" preference="+preference+" preferenceMs="+preferenceMs+
                        " runtimeLocale=unverified ms="+watch.ElapsedMilliseconds+
                        " reused="+ReusedVolumes+" hashed="+ReadVolumes+"\n"),true);
            }catch(Exception ex){if(!PlayError(ex))throw;}
        }
    }
    // The official component owns game creation and login. A fallback opens
    // the launcher only. It never triggers another launch request.
    void PlayCore(PlayHost host){
        host.Pid=0;
        Result=OfficialAdvice;
        try{
            Need(!HasSwitch && !HasPending,"请先完成未结束的汉化安装或还原，再打开官方启动器。");
            var forever=host as ForeverHost;
            if(forever!=null)try{
                if(PreferForever(forever))return;
            }catch(Exception ex){
                if(!PlayError(ex))throw;
                launchReason=ex.GetType().Name;
                if(launchStage!="preflight"){
                    Result="请确认当前游戏状态。已保留现有配置，未重复启动。";return;
                }
            }
            string launcher=host.Launcher(Root);
            if(host.Resident(launcher)){
                launchStage="official-running";
                Result="官方启动器已打开，请在 Forever 页面点击 Play。";return;
            }
            using(var pins=new PinnedFiles()){
                if(!host.Trusted(launcher,LauncherDigest,pins)){
                    launchStage="manual";
                    Result="未找到已核对版本的 OctoLauncher。请从官方启动器点击 Play，中文文件已保留。";return;
                }
                launchStage="official";
                host.Open(launcher,Path.GetDirectoryName(launcher));
                Started=true;
                Result="已打开官方启动器，请在 Forever 页面点击 Play。";
            }
        }catch(Exception ex){
            if(!PlayError(ex))throw;
            launchReason=ex.GetType().Name;
            if(launchStage=="preflight" && ex is InvalidOperationException)Result=ex.Message;
            launchStage="manual";
        }
    }
}
