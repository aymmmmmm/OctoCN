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
        return IsSetup(file) && new FileInfo(source).Length==new FileInfo(file).Length &&
            CascHash.Sha256File(file)==CascHash.Sha256File(source);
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
        using(var input=File.OpenRead(source)){
            ReadStubAndVerifyPayload(input);
            input.Position=0;
            using(var reader=new BinaryReader(input))stub=reader.ReadBytes(checked((int)input.Length));
        }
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
                Result+="\r\n桌面「启动无限」已就绪。可从同一入口管理汉化和登录。";
            }finally{if(File.Exists(tmp)){CheckTree(tmp);File.Delete(tmp);}}
        }finally{
            if(remove)ForgetEntry(P(PlayFile),ProgramReceipt);
            if(remove || OwnedEntry(P(PlayFile),ProgramReceipt))ForgetEntry(P(PriorLink),PriorReceipt);
        }
    }
    internal void RefreshLink(bool restoring){
#if !TEST
        try{
            if(restoring){if(!Installed && !HasPending && !HasSwitch){
                if(String.Equals(source,P(PlayFile),StringComparison.OrdinalIgnoreCase))
                    Result+="\r\n已保留正在运行的一体化入口，以便重新安装。";
                else ManageLink(new DesktopPlay(),true);
            }}
            else if(Installed && !HasPending && !HasSwitch && ReadState()=="installed" && IsSetup(source))
                ManageLink(new DesktopPlay(),false);
        }catch(Exception ex){
            if(!PlayError(ex))throw;
            Result+="\r\n"+(restoring?"部分启动入口未清理，已保留有变化的文件。":
                MissingEntry()?"启动入口未更新，请勿使用旧入口。请直接从官方启动器点击 Play。":"桌面快捷方式不可用。请从游戏目录运行「启动无限.exe」。");
        }
#endif
    }
    internal static bool IsPlayer(string exe,string[] args){
        return String.Equals(Path.GetFileName(exe),PlayFile,StringComparison.OrdinalIgnoreCase) && IsSetup(exe) &&
            (args.Length==0 || (args.Length==2 && args[0]=="--play" &&
             String.Equals(args[1],Path.GetDirectoryName(exe),StringComparison.OrdinalIgnoreCase)));
    }
}
