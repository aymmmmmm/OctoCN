using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;

internal sealed partial class Installer {
    // Official 70938 prod20 release artifact. A changed program is handed
    // back to the graphical launcher, never patched or replaced locally.
    const string ForeverHelperDigest="2c858d26675078d917c56ffcd27780d78f3e99b09e959586cfbac9c3b0e15bce";
    internal abstract class ForeverHost : PlayHost {
        internal abstract int RunningGame(string game);
        internal abstract bool HelperBusy(string path);
        internal abstract int LaunchOfficial(string helper,string gameDirectory);
    }
    internal static ProcessStartInfo OfficialCommand(string helper,string gameDirectory){
        string work=Path.GetDirectoryName(helper);
        string root=Path.GetDirectoryName(gameDirectory);
        Need(Path.IsPathRooted(helper) && Path.GetFullPath(helper)==helper &&
             Path.IsPathRooted(gameDirectory) && Path.GetFullPath(gameDirectory)==gameDirectory &&
             String.Equals(Path.GetFileName(gameDirectory),"_forever_",StringComparison.OrdinalIgnoreCase) &&
             String.Equals(Path.GetFileName(helper),"svptr-install.exe",StringComparison.OrdinalIgnoreCase) &&
             (String.Equals(Path.Combine(root,"_piece"),work,StringComparison.OrdinalIgnoreCase) ||
              String.Equals(gameDirectory,work,StringComparison.OrdinalIgnoreCase)),OfficialAdvice);
        return new ProcessStartInfo(helper,"launch \""+gameDirectory+"\""){
            WorkingDirectory=work,UseShellExecute=false,CreateNoWindow=true
        };
    }
    // Wait for the normal command to return. Never kill a component that
    // might still be updating, and never interpret a timeout as success.
    static int? RequestOfficialLaunch(string helper,string dir){
        using(var official=Process.Start(OfficialCommand(helper,dir))){
            if(official==null)return -2;
            if(!official.WaitForExit(120000))return null;
            return official.ExitCode;
        }
    }
#if !TEST
    sealed partial class DesktopPlay {
        static int RunningFrom(string file){
            var all=Process.GetProcessesByName(Path.GetFileNameWithoutExtension(file));
            try{
                foreach(var p in all)try{
                    if(!p.HasExited && String.Equals(p.MainModule.FileName,file,StringComparison.OrdinalIgnoreCase))return p.Id;
                }catch(InvalidOperationException){}catch(Win32Exception){}
                return 0;
            }finally{foreach(var p in all)p.Dispose();}
        }
        internal override int RunningGame(string game){return RunningFrom(game);}
        internal override bool HelperBusy(string path){return RunningFrom(path)>0;}
        internal override int LaunchOfficial(string helper,string dir){
            var exit=RequestOfficialLaunch(helper,dir);
            if(!exit.HasValue)return -1;
            if(exit.Value!=0)return -2;
            return RunningGame(Path.Combine(dir,"Wow.exe"));
        }
    }
#endif
    bool ChineseInstallReady(){
        if(!Installed || HasSwitch || HasPending || ReadState()!="installed")return false;
        if(!File.Exists(P(".octo-forever")) || !File.Exists(P(Build)) ||
           !File.Exists(P("_forever_/Wow.exe")) || !Directory.Exists(P("Data/data")) || DownloadPending())return false;
        // No scan of player archives here. Reuse the installation receipt and
        // live build ownership, including the dual 5.6.6 installation.
        var plan=LoadPlan();
        return plan.ExplicitLocale && plan.OutputLanguage==LanguageBranch.Chinese &&
               plan.Checks.Count>0 && plan.EnglishChecks.Count>0 && plan.PairSeal!=null &&
               plan.NewFiles.ContainsKey(Build) && LiveOwner(plan)==BuildOwner.Chinese;
    }
    bool PreferForever(ForeverHost host){
        string game=P("_forever_/Wow.exe"),dir=Path.GetDirectoryName(game);
        int current=host.RunningGame(game);
        if(current>0){
            host.Pid=current;launchStage="game-running";
            Result="当前目录的游戏已打开。未重复启动，也未更改语言。";return true;
        }
        if(!ChineseInstallReady()){launchReason="no-current-dual";return false;}
        string helper=P("_piece/svptr-install.exe");
        if(!File.Exists(helper))helper=P("_forever_/svptr-install.exe");
        if(!File.Exists(helper)){launchReason="missing-helper";return false;}
        if(host.HelperBusy(helper)){
            launchStage="launch-in-progress";Result="官方组件正在处理请求，请等待完成。";return true;
        }
        using(var pins=new PinnedFiles()){
            if(!host.Trusted(helper,ForeverHelperDigest,pins)){
                launchReason="unrecognized-helper";return false;
            }
            launchStage="official-request";
            int pid;
            try{pid=host.LaunchOfficial(helper,dir);}
            catch(Exception e){
                if(!PlayError(e))throw;
                launchReason=e.GetType().Name;launchStage="unconfirmed";
                Result="无法确认启动结果。若游戏未打开，请使用官方启动器。";return true;
            }
            if(pid==-1){
                launchStage="timeout";
                Result="官方组件仍未返回。请先确认启动结果，避免重复打开。";return true;
            }
            if(pid==0){
                launchStage="unconfirmed";
                Result="官方组件已返回，未确认当前目录的游戏进程。保留原配置，请检查游戏窗口。";return true;
            }
            if(pid<0){
                launchStage="official-declined";launchReason="helper-failure";
                // Opening the graphical launcher never issues a second Play.
                if(host.RunningGame(game)>0){Result="检测到游戏已打开，未再次启动。";return true;}
                return false;
            }
            host.Pid=pid;Started=true;launchStage="game-started";
        }
        var clock=Stopwatch.StartNew();
        try{preference=ClientTextPreference.Apply(P(Wtf));}
        catch(Exception e){
            if(!PlayError(e))throw;
            launchReason=e.GetType().Name;preference="unavailable";
        }
        preferenceMs=clock.ElapsedMilliseconds;
        bool applied=preference=="already-zhCN" || preference=="wrote-zhCN";
        Result=applied?"游戏已启动，已回读简中配置。实际语言请在游戏内验证。":
            "游戏已启动，未确认简中配置。请继续登录，保留兼容汉化。";
        return true;
    }
}
