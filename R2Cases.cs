internal static partial class R2Cases {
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
            proc.WaitForExit();Assert(proc.ExitCode==77,"did not stop at "+point);
        }
        Assert(App().EntryForWindow(true)==EntryMode.Interrupted && !App().RestoringNow(),"intent "+point);
    }
    static void Ui(EntryMode expected){
        using(var w=new Window(pkg,"")){
            var flags=BindingFlags.Instance|BindingFlags.NonPublic;
            Func<string,object> field=k=>typeof(Window).GetField(k,flags).GetValue(w);
            var input=(System.Windows.Forms.TextBox)field("path");
            var button=(System.Windows.Forms.Button)field("install");
            input.Text=root+"-missing";input.Text=root;
            Assert(!button.Enabled,"button enabled while scanning");
            w.WaitScan();
            Assert(w.ScanCount==1 && (EntryMode)field("mode")==expected && button.Enabled,"stale detection "+expected);
            if(expected==EntryMode.Fresh){
                var choice=(System.Windows.Forms.ComboBox)field("fontMode");
                var locale=(System.Windows.Forms.CheckBox)field("locale");
                for(int t=0;t<8;t++){choice.SelectedIndex=t%4;locale.Checked=!locale.Checked;}
                w.WaitScan();
                Assert(w.ScanCount==1,"option reread");
            }
            if(expected==EntryMode.Interrupted)Assert(button.Text=="恢复安装" && !((System.Windows.Forms.CheckBox)field("art")).Enabled,"recovery UI");
            Assert(w.Text.Contains("5.6.0 实验版"),"revision identification");
            Console.WriteLine("OK queued detection "+expected);
        }
    }
    static void Exercise(){
        Make(root,1);
        string[] clean=Snapshot();
        Ui(EntryMode.Fresh);
        App().Run("smart");
        var good=Snapshot();
        string memo=home+"incremental/volumes.dat";
        if(File.Exists(memo)){
            File.Move(memo,memo+".aside");
            var cold=App();var warm=App();
            Assert(cold.EntryForWindow(true)==EntryMode.Active && warm.EntryForWindow(true)==EntryMode.Active,"cache state");
            Assert(cold.ReadVolumes>0 && warm.ReusedVolumes>0 && warm.ReadVolumes==0 && !File.Exists(memo),"preview cache");
            Console.WriteLine("OK cold reads="+cold.ReadVolumes+" repeat reads="+warm.ReadVolumes+" reused="+warm.ReusedVolumes);
            File.Move(memo+".aside",memo);
        }
        Ui(EntryMode.Active);
        foreach(int point in new[]{55,95}){
            bool hit=false;
            try{Replace((n,s)=>{if(!hit && n==point && s.Contains("英文")){hit=true;throw new IOException("direct "+n);}});}
            catch(InvalidOperationException ex){Console.WriteLine(ex.Message);}
            Assert(hit && good.SequenceEqual(Snapshot()) && Held()==0 && App().EntryForWindow(true)==EntryMode.Active,"direct "+point);
            App().Run("inspect");
            Console.WriteLine("OK direct IO fault "+point+" original Chinese");
        }
        foreach(int point in new[]{95,55,88}){
            Crash(point);
            if(point==55){
                Ui(EntryMode.Interrupted);
                Crash(97);
                Assert(!File.Exists(root+"/.build.info"),"interrupted pointer claim");
                Console.WriteLine("OK second termination during rollback at 97");
            }
            if(point==95){
                Console.WriteLine("held="+Held()+App().HistorySummary());
                Assert(Held()==1 && App().HistorySummary().Contains("1 个"),"usage");
                string idx=Directory.GetFiles(root+"/Data/data","*.idx")[0];
                byte[] keep=File.ReadAllBytes(idx),foreign=(byte[])keep.Clone();foreign[15]^=1;
                File.WriteAllBytes(idx,foreign);
                bool rejected=false;
                try{App().Run("smart");}catch(InvalidOperationException){rejected=true;}
                Assert(rejected && File.ReadAllBytes(idx).SequenceEqual(foreign) && Held()==1 && File.Exists(home+"switch-r2.txt"),"foreign during resume");
                File.WriteAllBytes(idx,keep);
                Console.WriteLine("OK foreign index stops replay and preserves rollback");
            }
            App().Run("smart");
            Assert(good.SequenceEqual(Snapshot()) && Held()==0 && App().EntryForWindow(true)==EntryMode.Active,"restart "+point);
            App().Run("inspect");
            Console.WriteLine("OK terminated test process at "+point+" recovered");
        }
        Crash(95);App().Run("restore");
        Assert(clean.SequenceEqual(Snapshot()) && Held()==0,"explicit English");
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
            Assert(Held()==1 && File.Exists(held+"data.097") && !File.Exists(held+"data.096") && File.Exists(quarantine) &&
                CascHash.Sha256File(dir+".build.info")==prev && !File.Exists(home+"switch-r2.txt"),"GC "+i);
            Console.WriteLine("OK upgrade "+(i+1)+" no owned stale volumes; unknown and quarantine preserved");
        }
        App().Run("restore");Assert(clean.SequenceEqual(Snapshot()) && Held()==1,"clean after GC");
        App().Run("smart");Crash(55);
        Make(root,2);
        var official=File.ReadAllBytes(root+"/.build.info");
        var buckets=Directory.GetFiles(root+"/Data/data","*00000008.idx").ToDictionary(x=>x,File.ReadAllBytes);
        Assert(buckets.Count==16,"stage 2 buckets");
        App().Run("smart");
        Assert(official.SequenceEqual(File.ReadAllBytes(root+"/.build.info")) && buckets.All(x=>File.ReadAllBytes(x.Key).SequenceEqual(x.Value)) &&
            App().EntryForWindow(true)==EntryMode.Fresh,"new build overwritten");
        Console.WriteLine("OK stage 2 landed during interrupted switch; no downgrade");
    }
    [STAThread] public static void Main(string[] args){
        Console.OutputEncoding=new UTF8Encoding(false);
        try{
            root=Path.GetFullPath(args[0]);pkg=Path.GetFullPath("fixture.pkg");
            Assert(File.Exists(".owner") && root.StartsWith(Path.GetFullPath(".")+"\\",StringComparison.OrdinalIgnoreCase),"isolation");
            home=root+"/"+Installer.Store+"/";active=home+"active.txt";vol=root+"/Data/data/data.096";
            if(args.Length==2){
                int point=int.Parse(args[1]);
                if(point==97)App((n,s)=>{if(n==97 && s.Contains("中文构建"))Environment.Exit(77);}).Run("smart");
                else Replace((n,s)=>{if(n==point && (point==88 || s.Contains("英文")))Environment.Exit(77);});
                throw new Exception("missed crash");
            }
            Assert(!Directory.Exists(root),"isolated start");
            Exercise();
        }catch(Exception ex){Console.WriteLine(ex);Environment.ExitCode=1;}
    }
}
