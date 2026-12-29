using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Text.RegularExpressions;
internal sealed partial class Installer {
    internal static void Main(string[] args){
        Console.OutputEncoding=new UTF8Encoding(false);
        try{
            string path=Path.GetFullPath(args[0]);
            string owner=Directory.GetParent(path).FullName;
            CheckTree(path);
            Need(Path.GetDirectoryName(owner).Equals(Path.GetFullPath(Path.GetTempPath()).TrimEnd('\\'),StringComparison.OrdinalIgnoreCase)
                && Regex.IsMatch(Path.GetFileName(owner),@"^Octo56-[0-9a-f]{16}$")
                && Path.GetFileName(owner)=="Octo56-"+File.ReadAllText(Path.Combine(owner,".owner")) &&
                Path.GetFileName(path)=="original" && File.Exists(".owner") &&
                File.ReadAllText(Path.Combine(path,"_forever_/Wow.exe"))=="fixture" &&
                File.ReadAllText(Path.Combine(path,".octo-forever"))=="fixture" &&
                !Directory.Exists(Path.Combine(path,"_forever_/WTF")),"isolated copy only");
            string pkg=Path.GetFullPath("fixture.pkg");
            var probe=new Installer(path,pkg,null);
            Need(probe.EntryForWindow(true)==EntryMode.Legacy,"expected legacy");
            probe.SelectRecoveryStore();
            Need(probe.storeDir=="OctoCN-Community556" && probe.ReadState()=="installed","store");
            var plan=probe.LoadPlan();
            Need(plan.NewFiles.Count==19 && plan.OrigFiles.Count==17 && !plan.ExplicitLocale &&
                plan.OutputLanguage==LanguageBranch.English && plan.SameIndex && plan.Volumes.Count==103,"plan");
            probe.VerifyBackupFiles(plan);
            Need(plan.NewFiles.All(kv=>CascHash.Sha256File(probe.P(kv.Key))==kv.Value),"live files");
            Console.WriteLine("5.5.6 legacy, 19 files + 17 backups and cache hash confirmed");
            var restore=new Installer(path,pkg,(n,text)=>{if(n==8 || n==25 || n==95)Console.WriteLine(text);});
            restore.Run("restore");Console.WriteLine(restore.Result);
            Need(plan.OrigFiles.All(kv=>CascHash.Sha256File(probe.P(kv.Key))==kv.Value),"restored originals");
            Need(new Installer(path,pkg,null).EntryForWindow(true)==EntryMode.Fresh,"not ready");
            Console.WriteLine("restored 5.5.6 baseline, fresh 5.6.0 entry");
        }catch(Exception ex){Console.WriteLine(ex.Message+" "+ex.StackTrace);Environment.ExitCode=1;}
    }
}
