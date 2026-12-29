using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Text;
using System.Collections.Generic;

internal static partial class SmartCases {
    static string root,active,data,info,package;
    static Installer App(){return new Installer(root,package,null){TextOnly=true,AllowNoDonor=true};}
    static void Block(Action call,string reason){
        try{call();}catch(Exception ex){
            Console.WriteLine("guard "+reason+" "+ex.GetType().Name);return;
        }
        throw new Exception("accepted "+reason);
    }
    static Installer Run(EntryMode state,string action="smart"){
        var a=App();var clock=System.Diagnostics.Stopwatch.StartNew();
        var actual=a.EntryForWindow(true);
        Assert(actual==state,"bad state "+state+" vs "+actual);
        long ms=clock.ElapsedMilliseconds;
        a.Requested=state;
        a.Run(action);
        Console.WriteLine(state+" "+action+" detect="+ms+"ms total="+clock.ElapsedMilliseconds+
            "ms rehashed="+a.ReadVolumes+" reused="+a.ReusedVolumes+" assets="+a.ReusedAssets);
        return a;
    }
    static string Plan(){return Path.GetDirectoryName(active)+"/backups/"+File.ReadAllLines(active)[0]+"/plan.txt";}
    static Dictionary<string,string> Snapshot(int n){
        var all=Directory.GetFiles(data,"*"+(4*n).ToString("x8")+".idx");
        Assert(all.Length==16,"fixture inventory");
        return all.Concat(new[]{info}).ToDictionary(x=>x,x=>CascHash.Sha256File(x));
    }
    static bool Intact(Dictionary<string,string> all){return all.All(p=>File.Exists(p.Key) && CascHash.Sha256File(p.Key)==p.Value);}
    static void Exercise(string folder){
        Assert(File.Exists(".owner") && !Directory.Exists(folder) &&
            Path.GetFullPath(folder).StartsWith(Path.GetFullPath(".")+"\\",StringComparison.OrdinalIgnoreCase),"fixture isolation");
        root=Make(folder,1);package=Path.GetFullPath("fixture.pkg");
        info=root+"/.build.info";data=root+"/Data/data/";
        string home=root+"/"+Installer.Store+"/";
        active=home+"active.txt";
        string settings=root+"/_forever_/WTF/Account/user.txt";
        Directory.CreateDirectory(Path.GetDirectoryName(settings));
        File.WriteAllText(settings,"preserve");
        string font=root+"/_forever_/Fonts/FRIZQT__.TTF";
        Directory.CreateDirectory(Path.GetDirectoryName(font));
        File.WriteAllText(font,"custom");
        // An unindexed tail byte leaves the archive markers valid. Only a
        // digest or a valid change record can distinguish the subsequent edit.
        string vol=data+"data.000";
        using(var append=new FileStream(vol,FileMode.Append))append.WriteByte(1);
        var orig=Snapshot(1);
        byte[] b=File.ReadAllBytes(info);
        Test.LowSpace=true;
        Block(()=>App().Run("smart"),"no space");Test.LowSpace=false;
        Test.ForceBusy=true;
        Block(()=>App().Run("smart"),"busy");Test.ForceBusy=false;
        Block(()=>App().Run("compat"),"no plugin mode");
        Assert(Intact(orig) && !File.Exists(active),"failed preflight touched files");
        var first=Run(EntryMode.Fresh);
        Assert(first.ReadVolumes>0 && !Directory.Exists(root+"/"+Installer.Addon),"first scan / addon");
        var installed=Snapshot(1);string marker=File.ReadAllText(active);
        Run(EntryMode.Active);
        Assert(Intact(installed) && File.ReadAllText(active)==marker,"check wrote to overlay");
        var lines=File.ReadAllLines(Plan());
        File.WriteAllLines(Plan(),lines.Where(x=>!x.StartsWith("RELEASE|") && !x.StartsWith("LOCALE|")));
        Test.LowSpace=true;Block(()=>App().Run("smart"),"upgrade space");Test.LowSpace=false;
        Assert(Intact(installed) && File.ReadAllText(active)==marker,"failed upgrade touched overlay");
        var upgraded=Run(EntryMode.Upgrade);upgraded.VerifyLive();
        Assert(upgraded.ReusedAssets>0,"no asset reuse");
        Assert(!File.Exists(home+"pending.txt"),"pending upgrade");
        string cache=home+"incremental/";
        bool ntfs=File.Exists(cache+"volumes.dat");
        if(ntfs)Assert(upgraded.ReusedVolumes>0,"no authenticated hit");
        Console.WriteLine("NTFS sequence available="+ntfs);
        byte[] original=File.ReadAllBytes(vol);
        byte[] altered=(byte[])original.Clone();
        var stamp=File.GetLastWriteTimeUtc(vol);
        altered[altered.Length-1]^=3;File.WriteAllBytes(vol,altered);File.SetLastWriteTimeUtc(vol,stamp);
        var old=Snapshot(1);
        Block(()=>App().Run("inspect"),"same size changed data in active check");
        Block(()=>App().Run("restore"),"same length same timestamp changed data");
        Assert(Intact(old)&&File.Exists(active),"false success");
        File.WriteAllBytes(vol,original);
        File.WriteAllBytes(info,b);
        File.WriteAllBytes(cache+"5.6/enUS-enUS-enUS/assets.bin",new byte[]{5});
        File.WriteAllBytes(cache+"volumes.dat",new byte[]{0});
        var repair=Run(EntryMode.Lost);
        Assert(repair.ReadVolumes>0 && repair.ReusedAssets==0,"corrupt memo reused");
        repair.VerifyLive();
        string changed=orig.Keys.Where(x=>x!=info).First(x=>CascHash.Sha256File(x)!=orig[x]);
        var backup=Path.GetDirectoryName(Plan())+"/Data/data/"+Path.GetFileName(changed);
        File.Copy(backup,changed,true);
        var broken=Snapshot(1);var pendingText=File.ReadAllText(active);
        var decline=App();decline.ConfirmRetry=q=>false;
        Block(()=>decline.Run("smart"),"cancel before changing lost transaction");
        Assert(Intact(broken)&&File.ReadAllText(active)==pendingText,"cancel changed files");
        var retry=App();int confirmed=0;
        retry.ConfirmRetry=q=>{confirmed++;return true;};
        Assert(retry.EntryForWindow(true)==EntryMode.Lost,"index-only reset");
        retry.Run("smart");retry.VerifyLive();
        Assert(confirmed==1,"second repair requires consent");
        Console.WriteLine("smart reset pointer / index only; consent OK");
        string live=File.ReadAllText(active);
        File.WriteAllText(active,live.Replace("installed","installing"));
        var resume=App();resume.ConfirmRetry=q=>true;resume.Run("smart");resume.VerifyLive();
        File.WriteAllText(active,File.ReadAllText(active).Replace("installed","restoring"));
        Run(EntryMode.Interrupted);
        Assert(!File.Exists(active)&&Intact(orig),"interrupted restore reinstalled");
        var again=App();again.ConfirmRetry=q=>true;again.Run("smart");
        for(int k=2;k<=3;k++){
            Make(root,k);var phase=Snapshot(k);
            File.WriteAllText(data+"update.part","pending");
            Block(()=>App().Run("smart"),"unfinished download");
            File.Delete(data+"update.part");
            Assert(Intact(phase),"pending overwritten");
            var update=Run(EntryMode.Update);
            update.VerifyLive();
            Run(EntryMode.Active,"restore");
            Assert(!File.Exists(active) && Intact(phase),"restored older version");
            Run(EntryMode.Fresh).VerifyLive();
        }
        Make(root,4);
        var latest=Snapshot(4);
        Run(EntryMode.Update,"restore");
        Assert(Intact(latest)&&!File.Exists(active),"detach replaced new phase");
        // Same volume count, refreshed build config and indexes, prior Chinese
        // archive left behind. Updating must not silently allocate past it.
        var reset=latest.Keys.ToDictionary(x=>x,File.ReadAllBytes);
        Run(EntryMode.Fresh);
        foreach(var x in reset)File.WriteAllBytes(x.Key,x.Value);
        string key=CascStoreReader.ActiveBuildKey(root);
        Func<string,string> cfg=x=>root+"/Data/config/"+x.Substring(0,2)+"/"+x.Substring(2,2)+"/"+x;
        byte[] bytes=File.ReadAllBytes(cfg(key)).Concat(Encoding.ASCII.GetBytes("# phase 4 hotfix\n")).ToArray();
        string next=CascHash.Hex(CascHash.Md5(bytes));
        Directory.CreateDirectory(Path.GetDirectoryName(cfg(next)));
        File.WriteAllBytes(cfg(next),bytes);
        File.WriteAllText(info,File.ReadAllText(info).Replace(key,next),new UTF8Encoding(false));
        var hotfix=Snapshot(4);
        Run(EntryMode.Update).VerifyLive();
        Run(EntryMode.Active,"restore");
        Assert(Intact(hotfix),"hotfix downgrade");
        Console.WriteLine("same-count hotfix with detached archive OK");
        Assert(File.ReadAllText(font)=="custom" && File.ReadAllText(settings)=="preserve" &&
            !Directory.Exists(root+"/"+Installer.Addon),"user files changed");
        Assert(!Directory.GetFiles(root,"*.exe").Any() && !Directory.GetFiles(root,"*.cmd").Any(),"wrote helper");
        Console.WriteLine("smart update 2/3, rollback, reapply, detach 4, no helper or settings changes OK");
    }
    public static void Main(string[] args){
        Console.OutputEncoding=new UTF8Encoding(false);
        try{Exercise(args[0]);}catch(Exception e){Console.WriteLine(e);Environment.ExitCode=1;}
    }
}
