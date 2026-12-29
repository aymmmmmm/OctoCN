using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Diagnostics;
using System.Collections.Generic;
internal sealed partial class Installer {
    static string phase;
    static bool injected,fallbackInjected;
    static string TrialPackage {
        get{
#if SEALED_LAB
            return typeof(Installer).Assembly.Location;
#else
            return Path.GetFullPath("fixture.pkg");
#endif
        }
    }
    static Stopwatch timer=Stopwatch.StartNew();
    static void Log(string message){Console.WriteLine(timer.Elapsed.TotalSeconds.ToString("F1")+"s "+phase+" "+message);}
    static Installer Pack(string root,string mode){
        int last=-1;
        var app=new Installer(root,TrialPackage,(n,m)=>{
            if(File.Exists("exercise") && !fallbackInjected && n==46){
                fallbackInjected=true;Log("inject native core failure");throw new IOException("test first candidate failure");
            }
            if(n==86 && mode=="zhCN" && File.Exists("exercise") && !injected && !File.Exists("staged-core.txt")){
                var before=new Installer(root,TrialPackage,null);
                before.ReadState();
                File.Copy(before.P(before.PlanRel),"staged-core.txt");
                Log("verified staged core prior to index commit");
            }
            if(mode=="zhCN" && File.Exists("fault") && !injected && n==88){
                injected=true;Log("injected after index 4");throw new IOException("test index commit failure");
            }
            if(n==last || n>34 && n<39 || n>9 && n<23 || n>86 && n<91)return;
            last=n;Log(n+" "+m);
        }) {TextOnly=true,AllowNoDonor=true};
        app.AssertLabFixture();
        if(File.Exists("use-donor") && (mode=="zhCN" || File.Exists("donor-compat"))){
            app.Donor=Path.Combine(Directory.GetParent(root).FullName,"donor");
            app.TextOnly=false;
        }
        if(mode=="zhCN")app.SelectDual(true);
        return app;
    }
    static void RequireBase(string root,Dictionary<string,string> before){
        Need(before.All(p=>File.Exists(p.Key) && CascHash.Sha256File(p.Key)==p.Value),"original metadata changed");
        Need(Directory.GetFiles(Path.Combine(root,"Data/data"),"*.idx").Length==16,"index count");
        Need(!File.Exists(Path.Combine(root,Store,"active.txt")) && !File.Exists(Path.Combine(root,Store,"pending.txt")),"active journal");
    }
    static void Coverage(CascStoreReader live,LanguageBranch branch){
        byte[] root=live.ReadManifest("root"),top=live.ReadManifest("vfs-root"),key;
        var slots=RootBuilder.Slots(root,branch);
        var tree=TvfsBuilder.Branch(live,top,branch,out key);
        var missing=new Dictionary<int,byte>();
        int selected=0,ignored=0,referenced=0;
        var seen=new HashSet<int>();
        TvfsBuilder.WalkTvfsAny(tree,(name,p,c,x,y)=>{
            int fid;
            RootBuilder.Slot slot;
            if(name.Length!=40 || !Int32.TryParse(name.Substring(0,8),System.Globalization.NumberStyles.HexNumber,
               System.Globalization.CultureInfo.InvariantCulture,out fid) || !slots.TryGetValue(fid,out slot) ||
               RootBuilder.VName(fid,slot.Key(root))!=name){ignored++;return;}
            selected++;
            Need(seen.Add(fid),"duplicate selected virtual path "+fid);
            if(live.HasPrefix(CascHash.Slice(tree,c,9)))referenced++;
            else missing.Add(fid,slot.Flag(root));
        });
        Log("coverage "+branch.Code+" root="+slots.Count+" selected="+selected+" other-paths="+ignored+
            " local-prefix="+referenced+" missing-nonvoice="+missing.Count(x=>!Sound(x.Value))+" missing-voice="+missing.Count(x=>Sound(x.Value)));
        foreach(var group in missing.GroupBy(x=>x.Value).OrderBy(x=>x.Key))
            Log("unavailable flag "+group.Key+" count="+group.Count()+" example="+group.First().Key);
        File.WriteAllLines(phase+"-missing.txt",missing.Where(x=>!Sound(x.Value)).OrderBy(x=>x.Key).Select(x=>x.Key+"|"+x.Value));
        Log("ROOT without language-specific path "+(slots.Count-seen.Count)+", flag16 "+slots.Count(x=>x.Value.Flag(root)==16 && !seen.Contains(x.Key)));
    }
    static void VerifyFailure(string root,Installer candidate,string prior){
        var old=Pack(root,prior);
        Need(old.EntryForWindow(true)==EntryMode.Active,"prior mode");
        var oldPlan=old.LoadPlan();
        var owned=oldPlan.NewFiles.Keys.Select(old.P).Concat(new[]{old.P(old.State),old.P(old.PlanRel)})
            .ToDictionary(p=>p,CascHash.Sha256File);
        bool stopped=false;
        try{candidate.Run("smart");}
        catch(InvalidOperationException ex){Log(ex.Message);stopped=true;}
        Log("candidate verified="+candidate.FastReferences+" decoded="+candidate.DecodedReferences+" pinned="+candidate.PinnedChecks);
        Need(stopped && injected,"fault was not reached");
        var restored=Pack(root,prior);
        Need(restored.EntryForWindow(true)==EntryMode.Active && !restored.HasPending && !restored.HasSwitch,"previous state");
        Need(owned.All(p=>File.Exists(p.Key) && CascHash.Sha256File(p.Key)==p.Value),"old overlay differs");
        restored.VerifyLive();
        Need(restored.LoadPlan().Release==oldPlan.Release,"wrong release");
        Log("verified prior "+prior+" after failure "+owned.Count+" files");
    }
    #if !SEALED_LAB
    public static void Main(string[] args){
        try{Trial(args);}
        catch(Exception ex){Console.WriteLine(ex);Environment.ExitCode=1;}
    }
    #endif
    internal static void Trial(string[] args){
        Console.OutputEncoding=new UTF8Encoding(false);
        Need(args.Length>1,"driver arguments");
        string root=Path.GetFullPath(args[0]);
        var scratch=new DirectoryInfo(Environment.CurrentDirectory);
        Need(scratch.FullName.StartsWith(Path.GetFullPath(Path.GetTempPath()),StringComparison.OrdinalIgnoreCase) &&
             scratch.Name=="Octo56-audit-"+File.ReadAllText(".owner"),"driver workspace");
        Pack(root,args[1]).AssertLabFixture();
        Need(File.Exists(".owner") && args.Length>1 && args.Skip(1).All(k=>k=="enUS" || k=="zhCN"),"driver args");
        var original=Directory.GetFiles(Path.Combine(root,"Data/data"),"*.idx").Concat(new[]{Path.Combine(root,Build)}).ToDictionary(x=>x,CascHash.Sha256File);
        var inventory=Directory.GetFiles(Path.Combine(root,"Data/data")).OrderBy(p=>p).ToArray();
        var initial=Pack(root,args[1]);
        Need(!initial.Installed && original.Count==17,"start clean");
        try{
            for(int i=1;i<args.Length;i++){
                string mode=args[i];
                phase=i+"-"+mode;
                var app=Pack(root,mode);
                if(mode=="zhCN" && i==1){
                    app.SelectDual(false);
                    app.ChooseAutomatically(EntryMode.Fresh,true);
                    Need(app.DualSelected && app.Requested==EntryMode.Fresh,"one-click fresh");
                    Log("automatic dual install");
                }
                var state=app.EntryForWindow(true);
                Log("initial "+state);
                var detected=Pack(root,"enUS");
                detected.FollowInstalled=true;
                var detectedMode=detected.EntryForWindow(true);
                Need(detectedMode==(i==1?EntryMode.Fresh:EntryMode.Active) && detected.DualSelected==(i>1 && args[i-1]=="zhCN"),"remember installed mode");
                Need(state==(i==1?EntryMode.Fresh:EntryMode.Upgrade),"unexpected state");
                if(i==2 && File.Exists("fault")){
                    if(File.Exists("exercise")){app.TextOnly=true;app.Donor=null;}
                    VerifyFailure(root,app,args[1]);
                    if(!File.Exists("exercise"))continue;
                    app=Pack(root,mode);
                }
                if(i==1 && File.Exists("exercise")){
                    app=Pack(root,"enUS");app.ChooseAutomatically(EntryMode.Fresh,true);
                    app.Requested=EntryMode.Fresh;
                    app.TextOnly=false;app.Donor=Path.Combine(root,"bad-source");
                    string fake=Guid.NewGuid().ToString("N");
                    string file=app.P(Store+"/backups/"+fake+"/"+Snapshot);
                    Need(!Directory.Exists(Path.GetDirectoryName(file)),"existing fixture");
                    Directory.CreateDirectory(Path.GetDirectoryName(file));
                    File.WriteAllBytes(file,new byte[]{1,66,23,0,0,0});
                    app.Atomic(Store+"/last.txt",Encoding.ASCII.GetBytes(fake),true);
                }
                if(i>1 && File.Exists("exercise"))app.ChooseAutomatically(EntryMode.Upgrade,true);
                app.Run("smart");
                if(i==1 && File.Exists("exercise")){
                    Need(fallbackInjected && !app.DualSelected && app.Result.Contains("已切换兼容汉化"),"automatic fallback");
                    Need(app.Result.Split(new[]{"个未被写入的下载残留文件"},StringSplitOptions.None).Length==2,"one retention notice");
                    Log("verified automatic compatibility");
                }
                Log("alias verified="+app.FastReferences+" decoded="+app.DecodedReferences+" pinned="+app.PinnedChecks);
                Log("read="+app.ReadVolumes+" reused="+app.ReusedVolumes+" assets="+app.ReusedAssets);
                Log(app.Result.Replace("中文资源已安装，请关闭工具，从 Octo 启动器点击 Play。","已在隔离副本构建兼容汉化，仅用于离线回读。"));
                var check=Pack(root,mode);
                Need(check.EntryForWindow(true)==EntryMode.Active,"new state");
                check.VerifyLive();
                var plan=check.LoadPlan();
                Need(plan.OutputLanguage.Code==mode && plan.BaseLanguage.Code==(File.Exists("zh-origin")?"zhCN":"enUS"),"lang");
                if(i>1 && args.Skip(1).Take(i-1).Contains(mode))Need(app.ReusedAssets>0,"no same-language reuse");
                Need(plan.Checks.Count(x=>x.StartsWith("RESOURCE|lua|"))==(mode=="zhCN"?47:46),"UI");
                Need(plan.Checks.Count(x=>x.StartsWith("RESOURCE|font|"))==4,"fonts");
                if(i==1 && File.Exists("exercise")){
                    Need(File.ReadAllText(check.P(check.BackupDir+"changes.txt")).Contains("历史对照不可用"),"stale difference snapshot");
                    Log("recovered comparison");
                }
                File.Copy(check.P(check.PlanRel),phase+".txt");
                File.Copy(check.P(check.BackupDir+"changes.txt"),phase+"-changes.txt");
                using(var r=new CascStoreReader(root,false)){
                    Log("tags="+r.Tags+" active="+r.BuildKey);
                    Need(LanguageBranch.Read(r.Tags)==plan.OutputLanguage,"active locale");
                    if(mode=="zhCN"){
                        var profile=File.ReadAllBytes(check.P(check.BackupDir+"zhCN.wtf"));
                        Need(profile.SequenceEqual(ProfileData(new byte[0])),"independent locale profile");
                        File.WriteAllBytes(phase+"-profile.txt",profile);
                        string saved=phase;
                        phase=saved+"-paired";
                        Coverage(r,Reference);
                        phase=saved;
                    }
                    Coverage(r,plan.OutputLanguage);
                }
                if(mode=="zhCN"){
                    Need(plan.AliasCount>=86312 && plan.Checks.Count(a=>a.StartsWith("RESOURCE|table|"))==246 &&
                        plan.Checks.Count(a=>a.StartsWith("RESOURCE|opaque|"))==8,"native coverage");
                    Need(plan.EnglishChecks.Count(a=>a.StartsWith("RESOURCE|table|"))==244 &&
                     plan.EnglishChecks.Count(a=>a.StartsWith("RESOURCE|lua|"))==46 &&
                     plan.EnglishChecks.Count(a=>a.StartsWith("RESOURCE|font|"))==4,"fallback coverage");
                Log("verified enUS fallback="+plan.EnglishChecks.Count);
                Scan(root,phase);
                Log("verified aliases="+plan.AliasCount+" silent-videos="+plan.Checks.Count(x=>x.StartsWith("RESOURCE|video|")));
                }
                Log("verified "+plan.Checks.Count+" entries");
                Log("mock launch begin");
                LaunchAudit(root,mode=="zhCN");
                Log("mock launch end");
            }
        }finally{
            phase="restore";
            var rollback=Pack(root,args[args.Length-1]);
            if(rollback.Installed){rollback.Run("restore");Log(rollback.Result);}
            Need(inventory.SequenceEqual(Directory.GetFiles(Path.Combine(root,"Data/data")).OrderBy(p=>p)),"file set");
            RequireBase(root,original);
            Log("exact baseline");
        }
    }
}
