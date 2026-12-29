using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;

internal sealed partial class Installer {
    sealed class Replacement {
        internal TransactionPlan Prior;
        internal string Id,Directory,Marker,Info,PlanHash,Hold;
        internal bool Healthy,Released,English;
        internal string Next,NextHash,Receipt;
        internal readonly Dictionary<string,byte[]> Saved=new Dictionary<string,byte[]>(StringComparer.OrdinalIgnoreCase);
    }
    Replacement replacement;
    bool retiringPrevious;
    bool Replaces(string path){
        return replacement!=null && replacement.Prior.NewFiles.ContainsKey(path);
    }
    CascStoreReader OpenBase(){
        return replacement==null ? new CascStoreReader(Root,false) :
            new CascStoreReader(P(replacement.Directory),false,Root,true);
    }
    void PrepareReplacement(EntryMode mode,bool inspect){
        RootCheck();
        Need(ReadState()=="installed" && !HasPending,"活动事务已变化，请重新检查。");
        var plan=LoadPlan();
        Need(plan.SameIndex && storeDir==Store && plan.Volumes.Count>0,"旧记录需要先核对原版，请选择还原英文。");
        var owner=LiveOwner(plan);
        Need(owner==BuildOwner.Chinese || owner==BuildOwner.Original,Foreign(Build));
        VerifyBackupFiles(plan);
        CheckTargetFiles(plan);
        using(var pins=new PinnedFiles())PreflightEnglish(plan,pins);
        CheckMigration();
        replacement=new Replacement{Id=transaction,Directory=BackupDir,Prior=plan,Marker=CascHash.Sha256File(P(State)),
            Info=CascHash.Sha256File(P(Build)),PlanHash=CascHash.Sha256File(P(PlanRel)),
            Healthy=mode==EntryMode.Upgrade};
        if(!inspect)ConfirmBeforeRetiring(plan,LostFiles(plan)!="");
    }
    void AssertPrevious(){
        var r=replacement;
        Idle();CheckNoDownloads();
        Need(File.Exists(P(State)) && CascHash.Sha256File(P(State))==r.Marker &&
            CascHash.Sha256File(P(r.Directory+"plan.txt"))==r.PlanHash &&
            CascHash.Sha256File(P(Build))==r.Info,"预演期间游戏或安装记录发生变化，未切换。请重新检查。");
    }
    void SwitchReplacement(){
        var r=replacement;
        AssertPrevious();
        string next=transaction;
        var candidate=LoadPlan();
        VerifyBackupFiles(candidate);CheckStage(candidate);
        StableComponents();CheckSpaceForSwitch();
        string pendingHash=CascHash.Sha256File(P(Pending));
        Need(ReadState()=="extracting" && transaction==next,"候选事务不匹配。");
        if(r.Healthy){
            foreach(string path in r.Prior.NewFiles.Keys.Where(x=>x==Build || IsIndex(x))){
                byte[] bytes=File.ReadAllBytes(P(path));
                Need(CascHash.Sha256Hex(bytes)==(path==Build?r.Info:r.Prior.NewFiles[path]),Foreign(path));
                r.Saved.Add(path,bytes);
            }
        }
        // Commit durable intent before the first change to a working installation.
        if(r.Healthy)BeginSwitch(r,next);
        try{
            retiringPrevious=true;transaction=r.Id;
            AssertPrevious();
            Restore();
            Need(!File.Exists(P(State)),"旧记录仍在，未提交新版。");
            r.Released=true;
            damaged.Clear();
        }finally{retiringPrevious=false;transaction=next;}
        Need(CascHash.Sha256File(P(Pending))==pendingHash,"暂存记录发生变化。");
        File.Move(P(Pending),P(State));
        CheckSpaceForSwitch();
    }
    void CheckSpaceForSwitch(){
        long free=new DriveInfo(Path.GetPathRoot(Root)).AvailableFreeSpace;
#if TEST
        if(Test.LowSpace)free=0;
#endif
        Need(free>=64L*1024*1024,"暂存后剩余空间不足，请释放磁盘空间后再试。");
    }
    // Recovery after a failed commit is permitted only on the very same clean
    // original. Never replay a previous overlay onto a newly published build.
    void ReplayPrevious(){
        var r=replacement;
        Need(r!=null && r.Released && r.Healthy && !Installed,"当前事务状态不允许回放旧中文。");
        transaction=r.Id;
        var plan=r.Prior;
        Need(CascHash.Sha256File(P(PlanRel))==r.PlanHash,"原安装记录已改变。");
        VerifyBackupFiles(plan);CheckRestored(plan);GuardRestoreIndexes(plan);
        using(var pins=new PinnedFiles()){
            PreflightEnglish(plan,pins);
            foreach(var pair in plan.NewFiles.Where(k=>!r.Saved.ContainsKey(k.Key))){
                Need(!File.Exists(P(pair.Key)) && CascHash.Sha256File(P(r.Hold+pair.Key))==pair.Value,Foreign(pair.Key));
            }
            Idle();CheckNoDownloads();StableComponents();
            SaveState("extracting");
            SaveState("installing");
            foreach(var pair in plan.NewFiles.Where(k=>!r.Saved.ContainsKey(k.Key)))
                File.Move(P(r.Hold+pair.Key),P(pair.Key));
            foreach(var pair in r.Saved.OrderBy(x=>x.Key==Build?1:0)){
                Idle();CheckNoDownloads();CheckGenerations(plan);
                Need(CascHash.Sha256File(P(pair.Key))==plan.OrigFiles[pair.Key],Foreign(pair.Key));
                Need(CascHash.Sha256File(P(Build))==plan.OrigFiles[Build],Foreign(Build));
                string hold=r.Hold+"base/"+pair.Key;
                // Never overwrite an official replacement published during replay.
                DiscardHeld(hold,plan.OrigFiles[pair.Key]);
                Directory.CreateDirectory(Path.GetDirectoryName(P(hold)));
                File.Move(P(pair.Key),P(hold));
                try{
                    Need(CascHash.Sha256File(P(hold))==plan.OrigFiles[pair.Key],Foreign(pair.Key));
                    if(pair.Key==Build)progress(97,"正在恢复升级前的中文构建…");
                    Atomic(pair.Key,pair.Value,false);
                    Need(CascHash.Sha256File(P(pair.Key))==CascHash.Sha256Hex(pair.Value),Foreign(pair.Key));
                }catch{
                    if(!File.Exists(P(pair.Key)))File.Move(P(hold),P(pair.Key));
                    throw;
                }
            }
            VerifyInstalledCascReadback();
            SaveState("installed");
            VerifyLive();
        }
    }
}
