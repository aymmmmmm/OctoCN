using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Reflection;
using System.Collections.Generic;
internal static class R2Cases {
    static string root,pkg,home,active,vol;
    static Installer App(Action<int,string> cb=null){return new Installer(root,pkg,cb){TextOnly=true,AllowNoDonor=true,ConfirmRetry=q=>true};}
    static string[] Snapshot(){
        return Directory.GetFiles(root+"/Data/data").Concat(new[]{root+"/.build.info",active})
            .OrderBy(x=>x).Select(x=>x+" "+(File.Exists(x)?CascHash.Sha256File(x):"-")).ToArray();
    }
    static void Replace(Action<int,string> cb=null){var a=App(cb);a.ChangeSource=true;a.Run("smart");}
    static int Held(){
        return Directory.GetFiles(home,"data.???",SearchOption.AllDirectories).Select(Path.GetFullPath).Count(x=>x.Contains("\\swap\\")||x.Contains("\\previous-cn\\"));
    }
    static void Crash(int point){
        string self=Assembly.GetExecutingAssembly().Location;
        var psi=new System.Diagnostics.ProcessStartInfo(self,"\""+root+"\" "+point){UseShellExecute=false,CreateNoWindow=true};
        using(var proc=System.Diagnostics.Process.Start(psi)){
            proc.WaitForExit();SyntheticPhase.Assert(proc.ExitCode==77,"did not stop at "+point);
        }
        SyntheticPhase.Assert(App().EntryForWindow(true)==EntryMode.Interrupted && !App().RestoringNow(),"intent "+point);
    }
    static void Ui(EntryMode expected){
        var mode=App().EntryForWindow(true);
        SyntheticPhase.Assert(mode==expected,"state "+expected);
        // The unified frontend uses Hub instead of the old WinForms controls.
        var view=new Hub(Profiles.Load(Path.GetFullPath("profiles")),pkg){Mode=mode,Ready=true};
        SyntheticPhase.Assert(view.CanApply,"install operation unavailable");
        if(expected==EntryMode.Fresh){
            SyntheticPhase.Assert(view.PatchAction=="安装中文","fresh install");
            var scan=new TaskRunner(view,"scan");
            for(int t=0;t<8;t++){view.FontChoice=t%3;view.Addons=!view.Addons;}
            SyntheticPhase.Assert(view.Mode==mode && scan.Mode==mode && view.Changed,"options or stale scan");
        }
        if(expected==EntryMode.Interrupted){
            SyntheticPhase.Assert(view.PatchAction=="恢复安装","recovery action");
            view.Continuing=true;
            SyntheticPhase.Assert(view.PatchAction=="继续还原","restore intent");
        }
        SyntheticPhase.Assert(typeof(Hub).Assembly.GetName().Version.ToString()=="5.7.0.0","version");
        Console.WriteLine("OK unified state "+expected);
    }
    static void NextPeriod(string label){
        // Make() is the synthetic updater. It reuses the old overlay number
        // for an official volume and leaves lower index generations on disk.
        SyntheticPhase.Make(root,3);
        var current=Directory.GetFiles(root+"/Data/data","*0000000c.idx");
        SyntheticPhase.Assert(current.Length==16 && App().EntryForWindow(true)==EntryMode.Update,"expected update "+label);
        var original=current.Concat(Directory.GetFiles(root+"/Data/data","data.*"))
            .Concat(new[]{root+"/.build.info"}).ToDictionary(x=>x,CascHash.Sha256File);
        App().Run("smart");
        SyntheticPhase.Assert(App().EntryForWindow(true)==EntryMode.Active,"C install "+label);
        App().Run("inspect");
        App().Run("restore");
        App().Run("restore");
        SyntheticPhase.Assert(App().EntryForWindow(true)==EntryMode.Fresh &&
            original.All(kv=>File.Exists(kv.Key) && CascHash.Sha256File(kv.Key)==kv.Value) &&
            !File.Exists(root+"/Data/data/data.104"),"C restore "+label);
        Console.WriteLine("OK "+label+" with volume reuse, restored latest pointer, 16 indexes and all official archives twice");
    }
    static void Exercise(){
        SyntheticPhase.Make(root,1);
        string[] clean=Snapshot();
        Ui(EntryMode.Fresh);
        App().Run("smart");
        var good=Snapshot();
        string memo=home+"incremental/volumes.dat";
        if(File.Exists(memo)){
            File.Move(memo,memo+".aside");
            var cold=App();var warm=App();
            SyntheticPhase.Assert(cold.EntryForWindow(true)==EntryMode.Active && warm.EntryForWindow(true)==EntryMode.Active,"cache state");
            SyntheticPhase.Assert(cold.ReadVolumes>0 && warm.ReusedVolumes>0 && warm.ReadVolumes==0 && !File.Exists(memo),"preview cache");
            Console.WriteLine("OK cold reads="+cold.ReadVolumes+" repeat reads="+warm.ReadVolumes+" reused="+warm.ReusedVolumes);
            File.Move(memo+".aside",memo);
        }
        Ui(EntryMode.Active);
        foreach(int point in new[]{55,95}){
            bool hit=false;
            try{Replace((n,s)=>{if(!hit && n==point && s.Contains("英文")){hit=true;throw new IOException("direct "+n);}});}
            catch(InvalidOperationException ex){Console.WriteLine(ex.Message);}
            SyntheticPhase.Assert(hit && good.SequenceEqual(Snapshot()) && Held()==0 && App().EntryForWindow(true)==EntryMode.Active,"direct "+point);
            App().Run("inspect");
            Console.WriteLine("OK direct IO fault "+point+" original Chinese");
        }
        foreach(int point in new[]{95,55,88}){
            Crash(point);
            if(point==55){
                Ui(EntryMode.Interrupted);
                Crash(97);
                SyntheticPhase.Assert(!File.Exists(root+"/.build.info"),"interrupted pointer claim");
                Console.WriteLine("OK second termination during rollback at 97");
            }
            if(point==95){
                Console.WriteLine("held="+Held()+App().HistorySummary());
                SyntheticPhase.Assert(Held()==1 && App().HistorySummary().Contains("1 个"),"usage");
                string idx=Directory.GetFiles(root+"/Data/data","*.idx")[0];
                byte[] keep=File.ReadAllBytes(idx),foreign=(byte[])keep.Clone();foreign[15]^=1;
                File.WriteAllBytes(idx,foreign);
                bool rejected=false;
                try{App().Run("smart");}catch(InvalidOperationException){rejected=true;}
                SyntheticPhase.Assert(rejected && File.ReadAllBytes(idx).SequenceEqual(foreign) && Held()==1 && File.Exists(home+"switch-r2.txt"),"foreign during resume");
                File.WriteAllBytes(idx,keep);
                Console.WriteLine("OK foreign index stops replay and preserves rollback");
            }
            App().Run("smart");
            SyntheticPhase.Assert(good.SequenceEqual(Snapshot()) && Held()==0 && App().EntryForWindow(true)==EntryMode.Active,"restart "+point);
            App().Run("inspect");
            Console.WriteLine("OK terminated test process at "+point+" recovered");
        }
        Crash(95);App().Run("restore");
        SyntheticPhase.Assert(clean.SequenceEqual(Snapshot()) && Held()==0,"explicit English");
        Console.WriteLine("OK explicit English wins");
        App().Run("smart");
        string dir=home+"backups/"+File.ReadAllLines(active)[0]+"/";
        string held=dir+"previous-cn/"+Guid.NewGuid().ToString("N")+"/Data/data/";
        Directory.CreateDirectory(held);
        File.Copy(vol,held+"data.096");
        File.WriteAllText(held+"data.097","unowned");
        string quarantine=dir+"quarantine/data.096";
        Directory.CreateDirectory(Path.GetDirectoryName(quarantine));File.Copy(vol,quarantine);
        string prev=CascHash.Sha256File(dir+".build.info");
        for(int i=0;i<3;i++){
            Replace();App().Run("inspect");
            SyntheticPhase.Assert(Held()==1 && File.Exists(held+"data.097") && !File.Exists(held+"data.096") && File.Exists(quarantine) &&
                CascHash.Sha256File(dir+".build.info")==prev && !File.Exists(home+"switch-r2.txt"),"GC "+i);
            Console.WriteLine("OK upgrade "+(i+1)+" no owned stale volumes; unknown and quarantine preserved");
        }
        App().Run("restore");SyntheticPhase.Assert(clean.SequenceEqual(Snapshot()) && Held()==1,"clean after GC");
        App().Run("smart");Crash(55);
        SyntheticPhase.Make(root,2);
        var official=File.ReadAllBytes(root+"/.build.info");
        var buckets=Directory.GetFiles(root+"/Data/data","*00000008.idx").ToDictionary(x=>x,File.ReadAllBytes);
        SyntheticPhase.Assert(buckets.Count==16,"stage 2 buckets");
        App().Run("smart");
        SyntheticPhase.Assert(official.SequenceEqual(File.ReadAllBytes(root+"/.build.info")) && buckets.All(x=>File.ReadAllBytes(x.Key).SequenceEqual(x.Value)) &&
            App().EntryForWindow(true)==EntryMode.Fresh,"new build overwritten");
        Console.WriteLine("OK stage 2 landed during interrupted switch; no downgrade");
        App().Run("smart");NextPeriod("A-B-C");
        root+="-skip";home=root+"/"+Installer.Store+"/";active=home+"active.txt";
        SyntheticPhase.Assert(!Directory.Exists(root),"existing skip fixture");
        SyntheticPhase.Make(root,1);App().Run("smart");NextPeriod("A-C");
    }
    [STAThread] public static void Main(string[] args){
        Console.OutputEncoding=new UTF8Encoding(false);
        try{
            root=Path.GetFullPath(args[0]);pkg=Path.GetFullPath("fixture.pkg");
            SyntheticPhase.Assert(File.Exists(".owner") && root.StartsWith(Path.GetFullPath(".")+"\\",StringComparison.OrdinalIgnoreCase),"isolation");
            home=root+"/"+Installer.Store+"/";active=home+"active.txt";vol=root+"/Data/data/data.096";
            if(args.Length==2){
                int point=int.Parse(args[1]);
                if(point==97)App((n,s)=>{if(n==97 && s.Contains("中文构建"))Environment.Exit(77);}).Run("smart");
                else Replace((n,s)=>{if(n==point && (point==88 || s.Contains("英文")))Environment.Exit(77);});
                throw new Exception("missed crash");
            }
            SyntheticPhase.Assert(!Directory.Exists(root),"isolated start");
            Exercise();
        }catch(Exception ex){Console.WriteLine(ex);Environment.ExitCode=1;}
    }
}
