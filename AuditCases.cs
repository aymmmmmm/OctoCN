internal static partial class AuditCases {
    static string root,pkg,info,data,active,vol;
    static Installer App(Action<int,string> cb=null){
        return new Installer(root,pkg,cb){TextOnly=true,AllowNoDonor=true,ConfirmRetry=s=>true};
    }
    static void Deny(Action f,string reason){
        try{f();}catch(InvalidOperationException){return;}catch(IOException){return;}
        throw new Exception("unexpected success "+reason);
    }
    static void Mode(EntryMode expected){
        var a=App();var actual=a.EntryForWindow(true);
        Assert(actual==expected,expected+" got "+actual+" "+a.Finding);
    }
    static string Plan(){return Path.GetDirectoryName(active)+"/backups/"+File.ReadAllLines(active)[0]+"/plan.txt";}
    static string Snapshot(){
        return String.Join("|",Directory.GetFiles(data).Concat(new[]{info,active}).OrderBy(p=>p).Select(p=>p+" "+(File.Exists(p)?CascHash.Sha256File(p):"-")));
    }
    static void Preflight(EntryMode expected){
        Mode(expected);WindowCases.Check(pkg,root,expected,true,true,true,true);
        bool ran=false;
        var a=App((n,s)=>{if(n==10 && s.Contains("预演"))ran=true;});
        string before=Snapshot();
        a.Run("inspect");
        Assert(ran && a.Result.Contains("资源兼容性") && !a.Unsupported && Snapshot()==before,"inspect "+expected);
        Console.WriteLine("OK real preflight "+expected);
    }
    static void Damage(string op){
        using(var f=new FileStream(vol,FileMode.Append))f.WriteByte(0x66);
        string broken=CascHash.Sha256File(vol),dir=Path.GetDirectoryName(Plan());
        Preflight(EntryMode.Lost);
        var a=App();a.Run(op);
        var held=Directory.GetFiles(dir+"/quarantine","data.096",SearchOption.AllDirectories);
        Assert(held.Length==1 && CascHash.Sha256File(held[0])==broken && a.Result.Contains("隔离"),"preserve damaged "+op);
        if(op=="smart"){Mode(EntryMode.Active);App().Run("inspect");}
        else Mode(EntryMode.Fresh);
        Console.WriteLine("OK data.096 appended byte "+op+" + quarantine");
    }
    static void Exercise(string folder){
        Assert(File.Exists(".owner") && !Directory.Exists(folder) && Path.GetFullPath(folder).StartsWith(Path.GetFullPath(".")+"\\",StringComparison.OrdinalIgnoreCase),"isolated root");
        root=Make(folder,1);pkg=Path.GetFullPath("fixture.pkg");
        info=root+"/.build.info";data=root+"/Data/data/";vol=data+"data.096";active=root+"/"+Installer.Store+"/active.txt";
        var a=App();
        Assert(a.RelevantProcess("Wow",root+"/_forever_/Wow.exe") && !a.RelevantProcess("Wow",folder+"2/Wow.exe") &&
            a.RelevantProcess("aria2c",root+"/_piece/aria2c.exe") && !a.RelevantProcess("aria2c",folder+"2/aria2c.exe") &&
            a.RelevantProcess("Wow",null) && a.RelevantProcess("OctoLauncher",folder+"2/OctoLauncher.exe"),"process paths");
        string temp=data+"notes.part";File.WriteAllText(temp,"ignore");Mode(EntryMode.Fresh);
        using(var held=File.Open(temp,FileMode.Open,FileAccess.Write,FileShare.None))Mode(EntryMode.Download);
        File.Delete(temp);
        File.WriteAllText(data+"data.111.part","block");Mode(EntryMode.Download);File.Delete(data+"data.111.part");
        Console.WriteLine("OK process path, unknown process, locked part, data part and unrelated part");
        byte[] english=File.ReadAllBytes(info);
        App().Run("smart");Mode(EntryMode.Active);
        WindowCases.Check(pkg,root,EntryMode.Active,true,true,false,false);
        using(var w=new Window(pkg,"")){
            var field=typeof(Window).GetField("path",BindingFlags.Instance|BindingFlags.NonPublic);
            ((System.Windows.Forms.TextBox)field.GetValue(w)).Text=root;
            w.WaitScan();
            Deny(()=>w.SetDonor(root),"reject target");
            foreach(var name in new[]{"art1","art2"}){
                string dir=Path.GetFullPath(name);Directory.CreateDirectory(dir+"/Data/data");File.WriteAllText(dir+"/.build.info","fixture");
                w.SetDonor(dir);
                Assert((string)typeof(Window).GetField("lastDonor",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(w)==dir &&
                    (EntryMode)typeof(Window).GetField("mode",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(w)==EntryMode.Upgrade,"switch donor");
            }
        }
        Console.WriteLine("OK explicit donor switch and target protection");
        Assert(english[0]==239 && File.ReadAllBytes(info)[0]==239,"BOM fixture");
        File.WriteAllText(info,File.ReadAllText(info),new UTF8Encoding(false));Mode(EntryMode.Active);
        App().Run("inspect");
        File.WriteAllText(info,File.ReadAllText(info).Replace("\n","\r\n"),new UTF8Encoding(false));
        string stable=Snapshot();Mode(EntryMode.Active);App().Run("smart");Assert(stable==Snapshot(),"smart rewrote metadata");
        App().Run("restore");Assert(File.ReadAllBytes(info).SequenceEqual(english),"original bytes");
        App().Run("smart");File.WriteAllBytes(info,english.Skip(3).ToArray());
        Preflight(EntryMode.Lost);App().Run("smart");Mode(EntryMode.Active);
        Console.WriteLine("OK BOM/CRLF patched and base pointer repair");
        Damage("smart");Damage("restore");
        Assert(File.ReadAllBytes(info).SequenceEqual(english),"damage restore baseline");
        App().Run("smart");
        foreach(string file in new[]{vol,Directory.GetFiles(data,"*.idx")[0],info,Path.GetDirectoryName(Plan())+"/.build.info"}){
            byte[] orig=File.ReadAllBytes(file);
            var altered=(byte[])orig.Clone();
            altered[file==info?altered.Length-3:0]^=1;File.WriteAllBytes(file,altered);
            Mode(EntryMode.Mixed);
            string before=Snapshot();
            Deny(()=>App().Run("smart"),"foreign smart");Deny(()=>App().Run("restore"),"foreign restore");
            Assert(Snapshot()==before && File.ReadAllBytes(file).SequenceEqual(altered),"modified unknown");
            if(file==vol){
                WindowCases.Check(pkg,root,EntryMode.Mixed,false,false,false,true);
                string dest=Path.GetFullPath("audit.txt");
                App().ExportDiagnostic(dest,"");
                string report=File.ReadAllText(dest);
                Assert(report.Contains("Mixed") && report.Contains("data.096") && !report.Contains(root) && !report.Contains(Path.GetFullPath(".")),"redaction");
                Deny(()=>App().ExportDiagnostic(dest,""),"overwrite report");
                Deny(()=>App().ExportDiagnostic(root+"/bad.txt",""),"report in game");
            }
            File.WriteAllBytes(file,orig);
        }
        Console.WriteLine("OK foreign archive/index/build/backup denied unchanged, diagnostic redaction + no overwrite");
        string plan=Plan();
        File.WriteAllLines(plan,File.ReadAllLines(plan).Where(x=>!x.StartsWith("RELEASE|") && !x.StartsWith("LOCALE|")));
        Preflight(EntryMode.Upgrade);
        foreach(int fail in new[]{83,86,95,88,93}){
            string before=Snapshot();bool hit=false;
            var attempt=App((n,s)=>{
                if(n!=fail || hit)return;
                hit=true;
                if(fail==95){Test.LowSpace=true;return;}
                throw new InvalidOperationException("injected "+fail);
            });
            try{Deny(()=>attempt.Run("smart"),"fault "+fail);}
            finally{Test.LowSpace=false;}
            Assert(hit && Snapshot()==before,"failed rollback "+fail);
            Mode(EntryMode.Upgrade);App().VerifyLive();
            Console.WriteLine("OK preserved working Chinese on failure "+fail);
        }
        App().Run("smart");Mode(EntryMode.Active);
        Make(root,2);
        Mode(EntryMode.Update);WindowCases.Check(pkg,root,EntryMode.Update,true,true,true,true);
        App().Run("inspect");App().Run("smart");Mode(EntryMode.Active);
        App().Run("restore");Mode(EntryMode.Fresh);
        Console.WriteLine("OK next build preflight, update and restore");
        root=Path.GetFullPath("prior/cases");info=root+"/.build.info";data=root+"/Data/data/";active=root+"/"+Installer.Store+"/active.txt";
        Preflight(EntryMode.Upgrade);
        byte[] priorBase=File.ReadAllBytes(Path.GetDirectoryName(Plan())+"/.build.info");
        App().Run("smart");Mode(EntryMode.Active);App().Run("inspect");
        App().Run("restore");Mode(EntryMode.Fresh);
        Assert(File.ReadAllBytes(info).SequenceEqual(priorBase),"restore old install base");
        Console.WriteLine("OK real 5.5.12.2 journal upgrade and restore");
    }
    [STAThread] public static void Main(string[] args){
        try{Console.OutputEncoding=new UTF8Encoding(false);System.Windows.Forms.Application.EnableVisualStyles();Exercise(args[0]);}
        catch(Exception ex){Console.WriteLine(ex);Environment.ExitCode=1;}
    }
}
