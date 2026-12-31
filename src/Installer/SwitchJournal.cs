using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Collections.Generic;

internal sealed partial class Installer {
    const string SwitchFile=Store+"/switch-r2.txt";
    bool HasSwitch {get{return File.Exists(P(SwitchFile));}}
    static bool TxId(string id){return Regex.IsMatch(id,@"^[a-f0-9]{32}\z");}
    static string HoldDir(string next){return Store+"/swap/"+next+"/";}
    static string ReceiptText(Replacement r){
        string body=String.Join("|","R2",r.Id,r.Next,r.PlanHash,r.NextHash,r.Info,r.English?"english":"rollback");
        return body+"|"+CascHash.Sha256Hex(Encoding.ASCII.GetBytes(body));
    }
    Replacement ReadReceipt(string path){
        Need(new FileInfo(P(path)).Length<512,"升级记录过长，请导出诊断。");
        string text=File.ReadAllText(P(path),Encoding.ASCII);
        var a=text.Split('|');
        Need(a.Length==8 && TxId(a[1]) && TxId(a[2]) && a[1]!=a[2] &&
             a.Skip(3).Take(3).All(x=>Regex.IsMatch(x,@"^[a-f0-9]{64}\z")),"升级记录不完整，请保留备份。");
        var r=new Replacement{Id=a[1],Next=a[2],PlanHash=a[3],NextHash=a[4],Info=a[5],English=a[6]=="english",
            Hold=HoldDir(a[2]),Healthy=true,Receipt=text,Directory=Store+"/backups/"+a[1]+"/"};
        Need(text==ReceiptText(r),"升级记录校验失败，请保留备份并导出诊断。");
        return r;
    }
    bool SwitchToEnglish(){return ReadReceipt(SwitchFile).English;}
    void BeginSwitch(Replacement r,string next){
        r.Next=next;r.NextHash=CascHash.Sha256File(P(PlanRel));r.Hold=HoldDir(next);
        Need(!Directory.Exists(P(r.Hold)) && !HasSwitch,"存在未处理的升级记录。");
        r.Receipt=ReceiptText(r);
        string draft=r.Hold+"prepare.txt";
        bool created=false;
        try{
            Directory.CreateDirectory(P(r.Hold+"Data/data"));
            Need(!Directory.EnumerateFileSystemEntries(P(r.Hold+"Data/data")).Any(),"暂存目录已被占用。");
            // Exercise the same write, flush and rename path used by the real snapshots.
            Atomic(draft,Encoding.ASCII.GetBytes(r.Receipt),false);
            created=true;
            foreach(var item in r.Saved)Atomic(r.Hold+item.Key,item.Value,false);
            progress(86,"正在回读升级前的中文快照…");
            using(var pins=new PinnedFiles()){
                pins.Read(P(draft));
                Need(ReadReceipt(draft).Receipt==r.Receipt,"升级准备记录回读失败。");
                foreach(var item in r.Saved){
                    string path=P(r.Hold+item.Key);
                    pins.Read(path);
                    Need(CascHash.Sha256File(path)==CascHash.Sha256Hex(item.Value),"旧中文索引备份校验失败。");
                }
                AssertPrevious();
                Need(ReadState()=="extracting" && transaction==next && CascHash.Sha256File(P(PlanRel))==r.NextHash,
                    "候选清单已改变，请重新检查。");
                CheckSpaceForSwitch();
                Atomic(SwitchFile,Encoding.ASCII.GetBytes(r.Receipt),false);
            }
        }catch(Exception ex){
            if(created && !HasSwitch){
                try{ClearDraft(r);}catch(Exception){recoveryNote+="\r\n未确认的暂存文件保留原位。";}
            }
            throw new InvalidOperationException("升级准备未完成，尚未撤回原中文。请检查汉化备份目录的写入权限、空间及文件占用后再试。\n"+ex.Message,ex);
        }
        // Once published, the switch journal alone controls recovery.
        try{DiscardHeld(draft,CascHash.Sha256Hex(Encoding.ASCII.GetBytes(r.Receipt)));}catch(Exception){}
    }
    void ClearDraft(Replacement r){
        string draft=r.Hold+"prepare.txt";
        Need(!HasSwitch && ReadReceipt(draft).Receipt==r.Receipt,"未能确认暂存记录。");
        foreach(string key in r.Prior.OrigFiles.Keys)
            DiscardHeld(r.Hold+key,key==Build?r.Info:r.Prior.NewFiles[key]);
        DiscardHeld(draft,CascHash.Sha256Hex(Encoding.ASCII.GetBytes(r.Receipt)));
    }
    void HoldPrevious(string rel,string digest){
        string file=P(rel),hold=P(replacement.Hold+rel);
        if(File.Exists(hold)){
            Need(!File.Exists(file) && CascHash.Sha256File(hold)==digest,Foreign(rel));
            return;
        }
        Directory.CreateDirectory(Path.GetDirectoryName(hold));
        Need(File.Exists(file) && CascHash.Sha256File(file)==digest,Foreign(rel));
        File.Move(file,hold);
        if(CascHash.Sha256File(hold)!=digest){
            if(!File.Exists(file))File.Move(hold,file);
            throw new InvalidOperationException(Foreign(rel));
        }
    }
    TransactionPlan BoundPlan(string id,string expected){
        transaction=id;
        using(var file=new FileStream(P(PlanRel),FileMode.Open,FileAccess.Read,FileShare.Read)){
            Need(CascHash.Sha256File(P(PlanRel))==expected,"升级期间记录发生变化，已停止写入。");
            var plan=LoadPlan();
            Need(plan.SameIndex && plan.Volumes.Count>0 && plan.NewFiles.ContainsKey(Build),"升级记录缺少原版或中文清单。");
            return plan;
        }
    }
    // Re-enter either half of the switch. Never interpret a player's explicit
    // request to restore English as a failed upgrade.
    void RecoverSwitch(bool english){
        Idle();CheckNoDownloads();
        var r=ReadReceipt(SwitchFile);
        var next=BoundPlan(r.Next,r.NextHash);
        r.Prior=BoundPlan(r.Id,r.PlanHash);
        Need(next.BaseKey==r.Prior.BaseKey && next.OrigFiles.All(x=>r.Prior.OrigFiles[x.Key]==x.Value),
            "升级前后原版记录不一致，已停止。");
        if(!english && !r.English && !HasPending && Installed && ReadState()=="installed" &&
           transaction==r.Next && LiveOwner(next)==BuildOwner.Chinese){
            // No replay: prove the active install and its own restore path independently.
            using(var pins=new PinnedFiles()){
                pins.Read(P(State));pins.Read(P(PlanRel));
                Need(ReadState()=="installed" && transaction==r.Next && CascHash.Sha256File(P(PlanRel))==r.NextHash,
                    "新版记录已改变，保留升级现场。");
                VerifyLive();
                PreflightEnglish(next,pins);
                GuardRestoreIndexes(next);
                Result="已核对新版中文及其原版备份，旧备份保留原位。";
                FinishSwitch(r);
                return;
            }
        }
        transaction=r.Id;
        VerifyBackupFiles(r.Prior);
        replacement=r;
        if(english && !r.English){
            r.English=true;r.Receipt=ReceiptText(r);
            Atomic(SwitchFile,Encoding.ASCII.GetBytes(r.Receipt),true);
        }
        if(File.Exists(P(State))){
            string[] active=File.ReadAllLines(P(State));
            Need(active.Length==2 && (active[0]==r.Id || (!HasPending && active[0]==r.Next)),"升级记录与活动记录冲突。");
        }
        if(HasPending){
            Need(ReadState()=="extracting" && transaction==r.Next,"升级候选事务不匹配。");
            Restore(); // only the uncommitted staging tree
        }
        if(Installed){
            string phase=ReadState();
            bool old=transaction==r.Id;
            Need(old || transaction==r.Next,"活动事务已改变。");
            var plan=old?r.Prior:next;
            // A replay may have stopped after claiming the exact English pointer.
            if(old && phase=="installing" && !File.Exists(P(Build))){
                string claimed=P(r.Hold+"base/"+Build);
                Need(File.Exists(claimed) && CascHash.Sha256File(claimed)==plan.OrigFiles[Build],Foreign(Build));
                CheckGenerations(plan);Idle();CheckNoDownloads();
                File.Move(claimed,P(Build));
            }
            if(File.Exists(P(Build)) && LiveOwner(plan)==BuildOwner.Updated){
                Restore(); // existing cross-phase validation and detach
                Need(!Installed,"新版核对尚未完成。");
                FinishSwitch(r);return;
            }
            if(!r.English && phase=="installed"){
                VerifyLive();
                Result=old?"升级已撤回，原中文回读通过。":"已确认新版中文安装完整。";
                FinishSwitch(r);return;
            }
            // Do not unwind a partial switch if the rollback inputs cannot be verified.
            if(!r.English)LoadRollbackSnapshot(r);
            try{
                retiringPrevious=old && !r.English;
                Restore();
            }finally{retiringPrevious=false;}
        }
        Need(!Installed,"仍有活动记录，未回放旧中文。");
        transaction=r.Id;
        if(LiveOwner(r.Prior)==BuildOwner.Updated){
            InspectUpdatedBase(r.Prior,true);
            Result="官方资源已更新，已保留新版。请重新检查后安装中文。";
        }else if(r.English){
            CheckRestored(r.Prior);
            using(var pins=new PinnedFiles())PreflightEnglish(r.Prior,pins);
            Result="已按选择还原英文，原版资源回读通过。";
        }else{
            if(r.Saved.Count==0)LoadRollbackSnapshot(r);
            r.Released=true;
            ReplayPrevious();
            Result="已恢复升级前的中文，索引与资源回读通过。";
        }
        FinishSwitch(r);
    }
    void LoadRollbackSnapshot(Replacement r){
        foreach(string key in r.Prior.OrigFiles.Keys){
            string path=P(r.Hold+key);
            Need(File.Exists(path),"回滚快照缺少 "+key+"，已保留现场。请导出诊断，勿删除备份。");
            byte[] b=File.ReadAllBytes(path);
            Need(CascHash.Sha256Hex(b)==(key==Build?r.Info:r.Prior.NewFiles[key]),Foreign(key));
            if(key==Build)Need(Owner(r.Prior,path,r.Info)==BuildOwner.Chinese,Foreign(key));
            r.Saved.Add(key,b);
        }
    }
    void FinishSwitch(Replacement r){
        Need(!HasPending && ReadReceipt(SwitchFile).Receipt==r.Receipt,"升级记录已变化。");
        // Commit completion next to the journal. R2 can be missing its entire
        // swap tree even after the active Chinese or restored English verified.
        string done=Store+"/closed-r3-"+r.Next+"-"+Guid.NewGuid().ToString("N")+".txt";
        try{File.Move(P(SwitchFile),P(done));}
        catch(IOException ex){throw new InvalidOperationException("资源已核验，但升级记录被占用。关闭占用程序后重新打开工具继续。",ex);}
        catch(UnauthorizedAccessException ex){throw new InvalidOperationException("资源已核验，升级记录无法写入。请恢复备份目录写入权限后重试。",ex);}
        try{CollectSwitch(r,done);}catch(Exception){recoveryNote+="\r\n旧中文暂存保留，稍后将重试回收。";}
    }
    static bool RecoveryId(string path){return TxId(Path.GetFileName(path));}
    // Delete only individual, digest-matched files under completed holds.
    // Quarantine, original backups, and unknown files never enter this set.
    void DiscardHeld(string rel,string expected){
        string path=P(rel);
        string temp=P(rel+".gc");
        if(!File.Exists(path)){
            if(File.Exists(temp) && CascHash.Sha256File(temp)==expected)File.Delete(temp);
            return;
        }
        Need(CascHash.Sha256File(path)==expected,Foreign(rel));
        File.Move(path,temp);
        try{
            Need(CascHash.Sha256File(temp)==expected,Foreign(rel));
            File.Delete(temp);
        }catch{
            if(!File.Exists(path) && File.Exists(temp))File.Move(temp,path);
            throw;
        }
    }
    void CollectSwitch(Replacement r,string done){
        Need(!HasSwitch && !HasPending && ReadReceipt(done).Receipt==r.Receipt,"回收记录不匹配。");
        if(Installed)Need(ReadState()=="installed","存在未完成事务。");
        foreach(var pair in r.Prior.NewFiles)
            DiscardHeld(r.Hold+pair.Key,pair.Key==Build?r.Info:pair.Value);
        foreach(var pair in r.Prior.OrigFiles)
            DiscardHeld(r.Hold+"base/"+pair.Key,pair.Value);
        DiscardHeld(done,CascHash.Sha256Hex(Encoding.ASCII.GetBytes(r.Receipt)));
    }
    bool FinishedBackup(string dir,string id){
        foreach(string f in Directory.GetFiles(P(dir),"finished-*.txt")){
            CheckTree(f);
            if(!Regex.IsMatch(Path.GetFileName(f),@"^finished-[0-9a-f]{32}\.txt\z") || new FileInfo(f).Length>80)continue;
            if(File.ReadAllLines(f).SequenceEqual(new[]{id,"restoring"}))return true;
        }
        return false;
    }
    IEnumerable<string> SubHolds(string rel){
        if(!Directory.Exists(P(rel)))yield break;
        foreach(string dir in Directory.GetDirectories(P(rel)).Where(RecoveryId)){
            CheckTree(dir);yield return rel+Path.GetFileName(dir)+"/";
        }
    }
    IEnumerable<string> ArchivePaths(string hold){
        string dir=hold+"Data/data/";
        if(!Directory.Exists(P(dir)))yield break;
        foreach(string path in Directory.GetFiles(P(dir),"data.*")){
            CheckTree(path);
            string name=Path.GetFileName(path);
            if(IsVolume("Data/data/"+(name.EndsWith(".gc")?name.Substring(0,name.Length-3):name)))yield return path;
        }
    }
    internal string HistorySummary(){
        try{
            long total=0;int count=0;
            var previous=SubHolds(Store+"/backups/").SelectMany(d=>SubHolds(d+"previous-cn/"));
            foreach(string path in previous.Concat(SubHolds(Store+"/swap/")).SelectMany(ArchivePaths)){
                total+=new FileInfo(path).Length;count++;
            }
            return count==0?"":"\r\n历史中文暂存分卷 "+count+" 个，占用 "+(total<1048576?total+" 字节":(total/1048576.0).ToString("F1")+" MiB")+"。未完成事务及归属不明文件会保留。";
        }catch(Exception ex){
#if TEST
            Console.WriteLine(ex);
#endif
            return "\r\n无法统计历史暂存，已保留原文件。"+ex.GetType().Name;
        }
    }
    void SweepCompleted(){
        if(storeDir!=Store || HasSwitch || HasPending)return;
        string prev=transaction;
        try{
            if(Installed && ReadState()!="installed")return;
            string active=Installed?transaction:null;
            if(!Directory.Exists(P(Store)))return;
            foreach(var file in Directory.GetFiles(P(Store),"closed-r3-*.txt")){
                try{
                    string name=Path.GetFileName(file);
                    if(!Regex.IsMatch(name,@"^closed-r3-[0-9a-f]{32}-[0-9a-f]{32}\.txt\z"))continue;
                    string done=Store+"/"+name;
                    var r=ReadReceipt(done);
                    Need(name.StartsWith("closed-r3-"+r.Next+"-",StringComparison.Ordinal),"回收记录不匹配。");
                    r.Prior=BoundPlan(r.Id,r.PlanHash);
                    CollectSwitch(r,done);
                }catch(Exception){recoveryNote+="\r\n不能确认的旧暂存记录已保留。";}
            }
            foreach(string hold in SubHolds(Store+"/swap/")){
                foreach(string file in new[]{"done.txt","prepare.txt"}){
                    string path=hold+file;
                    if(!File.Exists(P(path)))continue;
                    try{
                        var r=ReadReceipt(path);
                        Need(r.Hold==hold,"回收路径不匹配。");
                        r.Prior=BoundPlan(r.Id,r.PlanHash);
                        if(file=="prepare.txt")ClearDraft(r);else CollectSwitch(r,path);
                    }catch(Exception){recoveryNote+="\r\n已保留无法确认的历史暂存文件。";}
                }
            }
            string backups=Store+"/backups/";
            if(!Directory.Exists(P(backups)))return;
            foreach(string path in Directory.GetDirectories(P(backups)).Where(RecoveryId)){
                string id=Path.GetFileName(path),dir=backups+id+"/",old=dir+"previous-cn/";
                if(id==active || !SubHolds(old).SelectMany(ArchivePaths).Any() || !FinishedBackup(dir,id))continue;
                try{
                    transaction=id;
                    var plan=LoadPlan();
                    if(!plan.SameIndex || plan.Volumes.Count==0)continue;
                    VerifyBackupFiles(plan);
                    foreach(string run in Directory.GetDirectories(P(old)).Where(RecoveryId)){
                        string held=old+Path.GetFileName(run)+"/";
                        foreach(var x in plan.NewFiles.Where(x=>IsVolume(x.Key) && !plan.Volumes.ContainsKey(x.Key))){
                            Need(!HasPending && !HasSwitch && (!Installed || (ReadState()=="installed" && transaction==active && transaction!=id)),"活动记录已变化。");
                            DiscardHeld(held+x.Key,x.Value);
                        }
                    }
                }catch(Exception){recoveryNote+="\r\n旧版暂存未通过归属核对，已保留。";}
            }
        }catch(Exception){recoveryNote+="\r\n历史暂存暂不可用，未清理。";}
        finally{transaction=prev;}
    }
}
