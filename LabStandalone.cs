using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Diagnostics;

internal sealed partial class Installer {
    sealed class FakeEntryHost : PlayHost {
        internal string Folder;
        public bool Fail;
        internal int Writes;
        internal override string Desktop(){return Folder;}
        internal override void Link(string file,string program,string root){
            Need(Directory.GetParent(file).FullName==Folder && program==Path.Combine(root,PlayFile),"redirected link");
            if(Fail)throw new UnauthorizedAccessException();
            Writes++;
            File.WriteAllText(file,program+"\n--play \""+root+"\"\n");
        }
        internal override bool Trusted(string path,string hash,PinnedFiles pins){throw new Exception("unexpected binary");}
        internal override void Open(string path,string work){throw new Exception("unexpected launch");}
    }
    static int count;
    static void Assert565(bool ok,string text){Need(ok,text);count++;Console.WriteLine("PASS "+text);}
    public static int Main(){
        try{
            Console.OutputEncoding=new UTF8Encoding(false);
            string cwd=Environment.CurrentDirectory;
            Need(new DirectoryInfo(cwd).Name=="Octo56-audit-"+File.ReadAllText(".owner"),"scratch");
            string root=Directory.CreateDirectory("OctoWoW Forever 测试").FullName;
            string file=Path.Combine(cwd,"candidate.pkg");
            var a=new Installer(root,file,null);
            string desktop=Directory.CreateDirectory("fake desktop").FullName;
            var host=new FakeEntryHost{Folder=desktop};
            string prog=a.P(PlayFile),link=Path.Combine(desktop,LaunchLink);
            string old=a.P(PriorLink),profile=a.P("_forever_/WTF/OctoCN_Community564/zhCN.wtf"),defaultFile=a.P(Wtf);
            Directory.CreateDirectory(Path.GetDirectoryName(defaultFile));
            var prior=a.P("_forever_/WTF/OctoCN_Community563/zhCN.wtf");
            Directory.CreateDirectory(Path.GetDirectoryName(prior));
            File.WriteAllText(prior,"SET gxWindow \"1\"\r\nSET textLocale \"enUS\"\r\n");
            File.WriteAllText(defaultFile,"SET gxWindow \"0\"\nSET textLocale \"enUS\"\n");
            var config=CascHash.Sha256File(defaultFile);
            var legacy=CascHash.Sha256File(prior);
            Directory.CreateDirectory(Path.GetDirectoryName(profile));
            File.WriteAllText(profile,"user settings");
            var stable=CascHash.Sha256File(profile);
            File.WriteAllText(prog,"foreign");
            bool safe=false;
            try{a.ManageLink(host,false);}catch(InvalidOperationException){safe=true;}
            Assert565(safe && File.ReadAllText(prog)=="foreign" && host.Writes==0,"foreign program kept");
            File.Delete(prog);
            File.WriteAllText(prog,"previous 5.6.4");
            a.SaveEntryReceipt(ProgramReceipt,CascHash.Sha256File(prog));
            File.WriteAllText(old,"old entry");
            a.SaveEntryReceipt(PriorReceipt,CascHash.Sha256File(old));
            Assert565(a.MissingEntry(),"old 5.6.4 stub needs replacement");
            host.Fail=true;
            try{a.ManageLink(host,false);}catch(UnauthorizedAccessException){}
            Assert565(!File.Exists(old) && !File.Exists(a.P(PriorReceipt)),"retired receipt-owned 5.6.3 shortcut");
            Assert565(File.Exists(prog) && !a.MissingEntry() && Directory.GetFiles(desktop).Length==0,"desktop failure leaves standalone usable");
            Assert565(File.ReadAllText(profile)=="user settings" && CascHash.Sha256File(defaultFile)==config &&
                legacy==CascHash.Sha256File(prior),"all previous configurations preserved");
            Assert565(!a.MissingEntry(),"old stub updated before optional link");
            host.Fail=false;
            File.WriteAllText(old,"edited shortcut");
            File.WriteAllText(link,"existing desktop icon");
            a.ManageLink(host,false);
            Assert565(host.Writes==0 && File.ReadAllText(link)=="existing desktop icon","foreign desktop entry kept");
            File.Delete(link);
            a.ManageLink(host,false);
            Assert565(host.Writes==1 && a.OwnedEntry(link,LinkReceipt) && a.OwnedEntry(prog,ProgramReceipt),"both receipts match");
            var bytes=File.ReadAllBytes(file);
            Assert565(File.ReadAllBytes(prog).SequenceEqual(bytes.Take((int)(bytes.Length-Map.PayloadSize))),"exact current player stub");
            Assert565(IsPlayer(prog,new string[0]) && IsPlayer(prog,new[]{"--play",root}),"double click and link");
            Assert565(!IsPlayer(prog,new[]{"--play",cwd}) && !IsPlayer(prog,new[]{"--restore"}) && !IsPlayer(file,new string[0]),"reject redirected root and other commands");
            File.Move(file,file+".moved");
            Assert565(!new Installer(root,null,null).MissingEntry() && File.ReadAllText(link).Contains(prog),"independent after moving installer");
            File.WriteAllText(link,"custom icon");
            a.ManageLink(host,true);
            Assert565(!File.Exists(prog) && !File.Exists(a.P(ProgramReceipt)) && File.ReadAllText(link)=="custom icon" &&
                File.ReadAllText(old)=="edited shortcut" && stable==CascHash.Sha256File(profile),"restore preserves edited links and preferences");
            File.Move(file+".moved",file);
            File.Delete(link);
            a.ManageLink(host,false);
            File.AppendAllText(prog,"modified");
            a.ManageLink(host,true);
            Assert565(File.Exists(prog) && !File.Exists(link) && !File.Exists(a.P(LinkReceipt)),"modified program preserved");
            Assert565(Directory.GetFiles(desktop).Length==0 && !Directory.EnumerateFiles(root,"*.tmp",SearchOption.AllDirectories).Any(),"no temporary entry files");
            Console.WriteLine("TOTAL "+count);return 0;
        }catch(Exception e){Console.WriteLine(e);return 1;}
    }
}
