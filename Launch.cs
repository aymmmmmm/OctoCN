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
    const string LaunchProfile="_forever_/WTF/OctoCN_Community563/zhCN.wtf";
    const string GameArgs=@"-config OctoCN_Community563\zhCN.wtf";
    const string ClientExe="_forever_/Wow.exe", ConnectorExe="_piece/svptr-install.exe";
    // Only the audited 70938/prod20 program pair is eligible for a direct start.
    // Unknown releases can still use the official launcher and the English overlay.
    const string WowDigest="a8d5c6f44ce720954179205a7366a8dbda5755cf952dac54f7763d613ad086f1";
    const string VerifyDigest="2c858d26675078d917c56ffcd27780d78f3e99b09e959586cfbac9c3b0e15bce";
    const string LauncherDigest="b22c6536fdee05dab4e383c84102f5bb26de668497864d2a3a77e869ec630db5";
    const string OfficialAdvice="中文文件已保留。请使用官方启动器进入游戏。";
    internal abstract class PlayHost {
        internal abstract bool Trusted(string path,string digest,PinnedFiles pins);
        internal abstract bool Verify(string program,string work,string args);
        internal abstract void Open(string program,string work,string args);
        internal virtual string Launcher(string root){return Path.Combine(root,"OctoLauncher.exe");}
        internal abstract void Link(string file,string program,string root);
    }
    internal bool Started,ManageShortcut;
    static bool PlayError(Exception ex){
        return OptionalFailure(ex) || ex is Win32Exception || ex is COMException ||
            ex is TargetInvocationException || ex is MissingMethodException;
    }
#if !TEST
    sealed class DesktopPlay:PlayHost {
        internal override bool Trusted(string path,string digest,PinnedFiles pins){
            CheckTree(path);
            return File.Exists(path) && Digest(pins.Read(path))==digest;
        }
        internal override string Launcher(string root){
            string local=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Programs","OctoLauncher","OctoLauncher.exe");
            return File.Exists(local)?local:base.Launcher(root);
        }
        static ProcessStartInfo Command(string exe,string dir,string args,bool hidden){
            return new ProcessStartInfo(exe,args){WorkingDirectory=dir,UseShellExecute=false,CreateNoWindow=hidden};
        }
        internal override bool Verify(string program,string work,string args){
            using(var child=Process.Start(Command(program,work,args,true))){
                return child!=null && child.WaitForExit(40000) && child.ExitCode==0;
            }
        }
        internal override void Open(string program,string work,string args){
            using(var child=Process.Start(Command(program,work,args,false))){
                Need(child!=null,"未能启动。"+OfficialAdvice);
            }
        }
        // WSH automation is optional. Saving the link never invokes the target.
        internal override void Link(string file,string program,string root){
            var type=Type.GetTypeFromProgID("WScript.Shell");
            Need(type!=null,"系统不支持快捷方式。");
            object shell=Activator.CreateInstance(type),link=null;
            try{
                link=type.InvokeMember("CreateShortcut",BindingFlags.InvokeMethod,null,shell,new object[]{file});
                var attrs=new Dictionary<string,string>{{"TargetPath",program},{"WorkingDirectory",Path.GetDirectoryName(program)},
                    {"Arguments","--play \""+root+"\""},{"Description","OctoCN 5.6.3 启动中文"}};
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
    string ReadLaunchSource(){
        // Preserve a player's edits to this dedicated profile. Never change the
        // default file, 5.4 file, account data, or another transaction.
        foreach(string rel in new[]{LaunchProfile,Wtf,BackupDir+"zhCN.wtf"})
            if(File.Exists(P(rel)))return P(rel);
        return null;
    }
    void PrepareProfile(){
        string file=ReadLaunchSource();
        if(file!=null)Need(new FileInfo(file).Length<=1024*1024,"配置过大。");
        var before=file==null?new byte[0]:File.ReadAllBytes(file);
        var data=ProfileData(before);
        string dest=P(LaunchProfile);
        if(file==dest && before.SequenceEqual(data))return;
        Atomic(LaunchProfile,data,file==dest);
        Need(File.ReadAllBytes(dest).SequenceEqual(data),"独立配置写入后核对失败。");
    }
    void OpenOfficial(PlayHost host,string note){
        Result=note+"。"+OfficialAdvice;
        try{
            Idle(); CheckNoDownloads();
            using(var pins=new PinnedFiles()){
                string launcher=host.Launcher(Root);
                if(!host.Trusted(launcher,LauncherDigest,pins))return;
                host.Open(launcher,Path.GetDirectoryName(launcher),"");
                Started=true;
                Result=note+"。已打开官方启动器，请点击 Play。";
            }
        }catch(Exception e){if(!PlayError(e))throw;}
    }
    // Only an explicit launch command can reach this method. An install,
    // inspection or restore never starts a process, even after a failure.
    internal void PlaySelected(PlayHost host){
        Started=false;
        Idle();
        using(var fence=new DownloadFence()){
            downloadFence=fence;
            try{
                CheckNoDownloads();
                storeDir=Store; FollowInstalled=true; BeginMemo();
                Need(!HasSwitch && !HasPending && Installed && ReadState()=="installed","请先完成安装或恢复。");
                Need(EntryForWindow(false)==EntryMode.Active,"文件已变化，请重新检查。");
                var plan=LoadPlan();
                if(plan.OutputLanguage!=LanguageBranch.Chinese || plan.PairSeal==null || plan.EnglishChecks.Count==0){
                    OpenOfficial(host,"已自动使用兼容汉化");return;
                }
                string game=P(ClientExe),verify=P(ConnectorExe),dir=P("_forever_");
                string reason=null;
                bool dispatched=false;
                try{
                    using(var binaries=new PinnedFiles()){
                        if(plan.BaseKey!=Build70938 || !host.Trusted(game,WowDigest,binaries) || !host.Trusted(verify,VerifyDigest,binaries)){
                            reason="当前客户端或连接组件需由官方启动";
                        }else{
                            progress(30,"正在核对中文安装与原版文件…");
                            // Retain the exact transaction and file identities across verify.
                            // No expensive rebuild and no need to decode two TVFS trees on each start.
                            using(var pins=new PinnedFiles()){
                            foreach(var rel in new[]{State,PlanRel,ConfigPath(plan.BaseKey)})pins.Read(P(rel));
                            foreach(var kv in plan.NewFiles){
                                var f=pins.Read(P(kv.Key));
                                Need((IsVolume(kv.Key)?VolumeHash(kv.Key,f):Digest(f))==kv.Value,"安装文件已变化。");
                            }
                            foreach(var kv in plan.Volumes){
                                var f=pins.Read(P(kv.Key));
                                Need(VolumeHash(kv.Key,f)==kv.Value,"原版分卷已变化。");
                            }
                            CheckRecoveryInputs(plan);CheckGenerations(plan);
                            progress(65,"正在核对官方连接组件…");
                            Idle();CheckNoDownloads();
                            if(!host.Verify(verify,Path.GetDirectoryName(verify),"verify \""+dir+"\"")){
                                reason="连接组件未通过校验";
                            }else{
                                Idle();CheckNoDownloads();CheckGenerations(plan);
                                Need(!HasPending && !HasSwitch && LiveOwner(plan)==BuildOwner.Chinese,"构建已变化。");
                                PrepareProfile();
                                progress(90,"正在请求以简体中文启动…");
                                Idle();CheckNoDownloads();
                            }
                            }
                            if(reason==null){
                                dispatched=true;
                                host.Open(game,dir,GameArgs);
                                Started=true;
                                Result="已提交中文启动请求。实际语言由客户端决定。";
                            }
                        }
                    }
                }catch(Exception ex){
                    if(!PlayError(ex))throw;
                    if(dispatched){Result="未确认游戏是否已启动，请勿重复启动。"+OfficialAdvice;return;}
                    reason="独立启动准备未完成";
                }
                if(!Started)OpenOfficial(host,reason??"本次使用官方启动器");
            }finally{downloadFence=null;}
        }
    }
    const string LaunchLink="启动中文5.6.3.lnk";
    const string LinkReceipt=Store+"/launch-563.sha256";
    internal void ManageLink(PlayHost host,bool remove){
        string file=P(LaunchLink),receipt=P(LinkReceipt);
        bool exists=File.Exists(file);
        string known=File.Exists(receipt) && new FileInfo(receipt).Length==64?File.ReadAllText(receipt):"";
        if(exists && (known.Length!=64 || CascHash.Sha256File(file)!=known))return;
        if(remove){
            if(exists)File.Delete(file);
            if(known.Length==64)File.Delete(receipt);
            return;
        }
        Need(!String.IsNullOrEmpty(source) && File.Exists(source),"请保留完整安装器。");
        string tmp=P(Store+"/"+Guid.NewGuid().ToString("N")+".lnk");
        try{
            host.Link(tmp,Path.GetFullPath(source),Root);
            CheckTree(tmp);
            string digest=CascHash.Sha256File(tmp);
            if(exists){
                Need(CascHash.Sha256File(file)==known,"快捷方式已更改。");
                File.Replace(tmp,file,null);
            }else File.Move(tmp,file);
            Atomic(LinkReceipt,Encoding.ASCII.GetBytes(digest),true);
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    internal void RefreshLink(bool restoring){
#if !TEST
        try{
            if(restoring){if(!Installed && !HasPending && !HasSwitch)ManageLink(new DesktopPlay(),true);}
            else if(Installed && !HasPending && !HasSwitch && ReadState()=="installed" && IsSetup(source))
                ManageLink(new DesktopPlay(),false);
        }catch(Exception ex){
            if(!PlayError(ex))throw;
            Result+="\r\n快捷方式未更新。请保留安装器，重新打开即可管理中文。";
        }
#endif
    }
}
