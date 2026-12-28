using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Reflection;

internal sealed partial class Installer {
    internal const string PlayFile="启动无限.exe";
    const string ProgramReceipt=Store+"/play-564.sha256";
    const string LinkReceipt=Store+"/desktop-564.sha256";
    const string LaunchLink="启动无限.lnk";
    const string PriorReceipt=Store+"/launch-563.sha256";
    const string PriorLink="启动中文5.6.3.lnk";

    // Only files whose exact bytes match this root's receipt belong to us.
    bool OwnedEntry(string file,string receipt){
        CheckTree(file);
        var note=P(receipt);
        return File.Exists(file) && File.Exists(note) && new FileInfo(note).Length==64 &&
            CascHash.Sha256File(file)==File.ReadAllText(note);
    }
    void ForgetEntry(string file,string receipt){
        if(File.Exists(file)){
            if(!OwnedEntry(file,receipt))return;
            File.Delete(file);
        }
        var note=P(receipt);
        if(File.Exists(note) && new FileInfo(note).Length==64 &&
            System.Text.RegularExpressions.Regex.IsMatch(File.ReadAllText(note),@"^[0-9a-f]{64}\z"))File.Delete(note);
    }
    internal bool MissingEntry(){
        try{return !OwnedEntry(P(PlayFile),ProgramReceipt) || !CurrentStub(P(PlayFile));}
        catch(Exception ex){if(!PlayError(ex))throw;return false;}
    }
    bool CurrentStub(string file){
        if(!IsSetup(source))return true;
        using(var fs=File.OpenRead(source)){
            var len=fs.Length-Map.PayloadSize;
            if(len<=0 || len>=3145728 || len!=new FileInfo(file).Length)return false;
            var bytes=new byte[(int)len];
            return fs.Read(bytes,0,bytes.Length)==bytes.Length && CascHash.Sha256Hex(bytes)==CascHash.Sha256File(file);
        }
    }
    void SaveEntryReceipt(string receipt,string digest){
        string file=P(receipt);
        if(File.Exists(file))Need(new FileInfo(file).Length==64 &&
            System.Text.RegularExpressions.Regex.IsMatch(File.ReadAllText(file),@"^[0-9a-f]{64}\z"),"启动入口记录已变化。");
        Atomic(receipt,Encoding.ASCII.GetBytes(digest),true);
    }
    void InstallProgram(){
        string dest=P(PlayFile);
        bool exists=File.Exists(dest);
        Need(!exists || OwnedEntry(dest,ProgramReceipt),"已保留同名程序。");
        Need(IsSetup(source),"请使用完整安装包更新启动入口。");
        CheckTree(source);
        byte[] stub;
        using(var input=File.OpenRead(source))stub=ReadStubAndVerifyPayload(input);
        var hash=CascHash.Sha256Hex(stub);
        if(exists && hash==CascHash.Sha256File(dest))return;
        // A new file is never replaced without a matching receipt.
        Need(!exists || OwnedEntry(dest,ProgramReceipt),"同名程序已变化。");
        Atomic(PlayFile,stub,exists);
        Need(CascHash.Sha256File(dest)==hash,"官方启动器入口写入核对失败。");
        SaveEntryReceipt(ProgramReceipt,hash);
    }
    void ManageLink(PlayHost host,bool remove){
        if(!remove)InstallProgram();
        try{
            string folder=host.Desktop();
            Need(!String.IsNullOrWhiteSpace(folder) && Path.IsPathRooted(folder) && Directory.Exists(folder) &&
                !folder.StartsWith(@"\\",StringComparison.Ordinal),"桌面暂不可用。");
            CheckTree(folder);
            string file=Path.Combine(folder,LaunchLink);
            CheckTree(file);
            if(remove){ForgetEntry(file,LinkReceipt);return;}
            bool exists=File.Exists(file);
            if(exists && !OwnedEntry(file,LinkReceipt)){
                Result+="\r\n已保留桌面同名快捷方式。请从游戏目录运行「启动无限.exe」。";return;
            }
            string tmp=Path.Combine(folder,"OctoCN-"+Guid.NewGuid().ToString("N")+".lnk");
            try{
                host.Link(tmp,P(PlayFile),Root);
                CheckTree(tmp);
                string digest=CascHash.Sha256File(tmp);
                if(exists){
                    Need(OwnedEntry(file,LinkReceipt),"桌面快捷方式已变化。");
                    File.Replace(tmp,file,null);
                }else File.Move(tmp,file);
                SaveEntryReceipt(LinkReceipt,digest);
                Result+="\r\n桌面「启动无限」已就绪。安装包可以移走，请保留一份以便还原。";
            }finally{if(File.Exists(tmp)){CheckTree(tmp);File.Delete(tmp);}}
        }finally{
            if(remove)ForgetEntry(P(PlayFile),ProgramReceipt);
            if(remove || OwnedEntry(P(PlayFile),ProgramReceipt))ForgetEntry(P(PriorLink),PriorReceipt);
        }
    }
    internal void RefreshLink(bool restoring){
#if !TEST
        try{
            if(restoring){if(!Installed && !HasPending && !HasSwitch)ManageLink(new DesktopPlay(),true);}
            else if(Installed && !HasPending && !HasSwitch && ReadState()=="installed" && IsSetup(source))
                ManageLink(new DesktopPlay(),false);
        }catch(Exception ex){
            if(!PlayError(ex))throw;
            Result+="\r\n"+(restoring?"部分启动入口未清理，已保留有变化的文件。":
                MissingEntry()?"启动入口未更新，请勿使用旧入口。请直接从官方启动器点击 Play。":"桌面快捷方式不可用。请从游戏目录运行「启动无限.exe」。");
        }
#endif
    }
    // This stripped copy contains the normal launch implementation and no
    // payload. It cannot install, recover, or target a different game root.
    internal static bool IsPlayer(string exe,string[] args){
        return String.Equals(Path.GetFileName(exe),PlayFile,StringComparison.OrdinalIgnoreCase) && !IsSetup(exe) &&
            (args.Length==0 || (args.Length==2 && args[0]=="--play" &&
             String.Equals(args[1],Path.GetDirectoryName(exe),StringComparison.OrdinalIgnoreCase)));
    }
    internal static string PlayFromRoot(string exe,out bool canOfferAssistant){
        canOfferAssistant=false;
        try{
            var app=new Installer(Path.GetDirectoryName(exe),exe,null);
            Need(app.OwnedEntry(app.P(PlayFile),ProgramReceipt),"启动入口已变化，请重新打开安装器更新入口。");
            app.Run("play");
            canOfferAssistant=app.CanOfferAssistant;
            return app.Started && !app.LanguageNotice ? null : app.Result;
        }catch(Exception e){return e.Message;}
    }
}
