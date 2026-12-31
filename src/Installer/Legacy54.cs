using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;

internal sealed partial class Installer {
    const string V54="OctoCN-Community540", V557="OctoCN-Community557", V558="OctoCN-Community558", V559="OctoCN-Community559",V5510="OctoCN-Community5510",V5511="OctoCN-Community5511";
    bool Legacy54 {get{return storeDir==V54;}}
    internal bool ResidualOnly;
    const string LegacyProfile="_forever_/WTF/OctoCN_Community50/zhCN.wtf";
    // A prior finish marker cannot prove the files are still gone after an
    // updater or a manual backup restore. Select only a unique matching transaction.
    string OrphanIn(string store){
        string folder=P(store+"/backups");
        if(!Directory.Exists(folder) || File.Exists(P(store+"/active.txt")) || !File.Exists(P(Build)))return null;
        string chosen=null;
        string oldStore=storeDir, saved=transaction;
        try{
            storeDir=store;
            var current=CascHash.Sha256File(P(Build));
            foreach(string dir in Directory.GetDirectories(folder)){
                transaction=Path.GetFileName(dir);
                if(!Regex.IsMatch(transaction,@"^[0-9a-f]{32}\z"))continue;
                CheckTree(dir);
                if(!File.Exists(P(PlanRel)))continue;
                var rows=File.ReadAllLines(P(PlanRel)).Select(s=>s.Split('|')).Where(r=>r.Length==3).ToArray();
                var build=rows.FirstOrDefault(r=>r[0]=="NEW" && r[1]==Build);
                if(build==null)continue;
                bool finished=Directory.GetFiles(dir,"finished-*.txt").Length>0;
                bool direct=build[2]==current;
                // Ignore unchanged same-generation buckets and unreferenced identical
                // archives from completed transactions. Those are not proof of ownership.
                // A launcher repair may remove every old index but leave the
                // 5.4 cache pointing exactly at that missing generation vector.
                bool cached=false;
                if(Legacy54 && !direct && rows.Any(r=>r[0]=="ORIG" && r[1]==Build && r[2]==current) &&
                   File.Exists(P(Mem)) && rows.Count(r=>r[0]=="NEWGEN")==16){
                    var sm=File.ReadAllBytes(P(Mem));
                    cached=sm.Length>=336 && BitConverter.ToUInt32(sm,0)==5 &&
                        Enumerable.Range(0,16).All(i=>rows.Any(r=>r[0]=="NEWGEN" && r[1]==i.ToString() &&
                        r[2]==BitConverter.ToUInt32(sm,272+4*i).ToString()));
                }
                if(!direct && !cached && !rows.Any(r=>r[0]=="NEW" && (IsIndex(r[1]) || (!finished && Legacy54 && IsVolume(r[1]))) &&
                   !rows.Any(o=>o[0]=="ORIG" && o[1]==r[1] && o[2]==r[2]) &&
                   File.Exists(P(r[1])) && CascHash.Sha256File(P(r[1]))==r[2]))continue;
                var plan=LoadPlan();
                Need(plan.NewFiles.ContainsKey(Build) && (!Legacy54 || plan.PatchKey!=null),"旧记录不完整，已停止。");
                Need(chosen==null,"多份旧版事务与现有文件相符，无法唯一确认归属，已停止。");
                VerifyBackupFiles(plan);
                chosen=transaction;
            }
            return chosen;
        }finally{storeDir=oldStore;transaction=saved;}
    }
    void ReattachLegacy(){
        if(Installed){Need(!ResidualOnly,"活动记录已变化，请重新检查。");return;}
        string selected=null,id=null;
        foreach(var v in new[]{V54,V558,V559,V5510,V5511,Store}){
            var candidate=OrphanIn(v);
            if(candidate==null)continue;
            Need(selected==null,"多个版本残留交叉，无法确认恢复顺序。已停止写入。");
            selected=v;id=candidate;
        }
        if(selected==null)return;
        CheckNoDownloads();Idle();
        storeDir=selected;transaction=id;
        Need(!File.Exists(P(Pending)) && !File.Exists(P(State)),"旧版恢复记录冲突。");
        var plan=LoadPlan();
        var current=CascHash.Sha256File(P(Build));
        using(var now=CascStoreReader.Header(Root))Need(now.UniqueBuildRow,"活动构建不唯一，保留旧记录。");
        var owner=Owner(plan,P(Build),current);
        Need(owner!=BuildOwner.Conflict,Foreign(Build));
        if(owner==BuildOwner.Original || owner==BuildOwner.Chinese){
            using(var pins=new PinnedFiles())PreflightEnglish(plan,pins);
            if(Legacy54)Cache54(plan);
            CheckTargetFiles(plan);
        }else InspectUpdatedBase(plan,true);
        Need(!File.Exists(P(Pending)) && current==CascHash.Sha256File(P(Build)),"恢复准备期间构建已变化。");
        Atomic(State,Encoding.ASCII.GetBytes(transaction+"\ninstalled\n"),false);
    }
    void CheckLegacy54(){
        if(!Installed){
            if(OrphanIn(V54)!=null)RequireRestore("发现可核对的 5.4 残留分卷或索引，请先点「核对残留」清理旧事务。");
            if(OrphanIn(V5511)!=null)RequireRestore("发现 5.5.11 残留，请先点「核对残留」核对旧记录。");
            if(OrphanIn(V5510)!=null)RequireRestore("发现 5.5.10 残留，请先点「核对残留」核对旧记录。");
            if(OrphanIn(V559)!=null)RequireRestore("发现 5.5.9 残留，请先点「核对残留」核对并清理旧事务。");
            if(OrphanIn(Store)!=null)RequireRestore("发现可核对的历史汉化残留，请先点「核对残留」检查旧事务。");
            if(OrphanIn(V558)!=null)RequireRestore("发现 5.5.8 残留，请先点「核对残留」核对并清理旧事务。");
        }
        if(File.Exists(P(LegacyProfile)) || File.Exists(P("启动中文5.4.cmd")))
            riskNote+="发现旧版独立语言配置或启动入口，已保留。请使用新版「启动无限」。\r\n";
    }
    // Do not treat a renamed 5.4 bucket as a clean original, even when
    // the old marker is gone. Never claim ownership of the new path.
    void RejectReused54(CascStoreReader store){
        var dir=P(V54+"/backups");
        if(!Directory.Exists(dir))return;
        var digests=new HashSet<string>(store.ActiveIdxBytes.Select(CascHash.Sha256Hex));
        foreach(string path in Directory.GetDirectories(dir)){
            string id=Path.GetFileName(path);
            if(!Regex.IsMatch(id,@"^[0-9a-f]{32}\z"))continue;
            string file=P(V54+"/backups/"+id+"/plan.txt");
            if(!File.Exists(file))continue;
            foreach(string line in File.ReadLines(file)){
                if(!line.StartsWith("NEW|Data/data/",StringComparison.Ordinal))continue;
                var r=line.Split('|');
                if(r.Length==3 && IsIndex(r[1]) && digests.Contains(r[2]))
                    throw new InvalidOperationException("当前索引仍含 5.4 派生文件（可能已改名），请保留备份并完成官方校验。");
            }
        }
    }
    // Only an explicit restore can move detached files. Never infer ownership from
    // a volume number, a timestamp or a 480-byte marker block.
    bool QuarantineDetached(){
        if(Installed || MetadataOnlyTest || !File.Exists(P(Build)))return false;
        CheckNoDownloads();Idle();
        CacheGuard.CheckLocks(P("Data/data"));
        string sig=CascHash.Sha256File(P(Build));
        using(var store=new CascStoreReader(Root,false))
        using(var pins=new PinnedFiles()){
            string mem=P(Mem);
            bool foreign=File.Exists(mem) && CacheGuard.Binding(File.ReadAllBytes(mem),Root)=="跨目录";
            var layout=Layout(store);
            var extra=VolumeLayout.Extra(P("Data/data"),layout.Last);
            if(!foreign && extra.Count==0)return false;
            Need(store.UniqueBuildRow,"活动构建不唯一，保留现有文件。");
            Need(store.Tags.IndexOf("zhCN text",StringComparison.OrdinalIgnoreCase)<0,"当前构建仍有中文标签，请先完成官方校验。");
            RejectReused54(store);
            VerifyEnglishCore(store);
            pins.Read(P(Build));pins.Read(P(ConfigPath(store.BuildKey)));
            var referenced=new Dictionary<int,long>();
            var all=Directory.GetFiles(P("Data/data"),"*.idx");
            foreach(var file in all){
                string name=Path.GetFileName(file),rel="Data/data/"+name;
                if(extra.Count==0 && !IsIndex(rel))continue;
                Need(IsIndex(rel),"未知索引，无法确认分卷归属。");
                int bucket=Convert.ToInt32(name.Substring(0,2),16);
                Need(bucket<16 && Convert.ToUInt32(name.Substring(2,8),16)<=store.ActiveIdxGenerations[bucket],
                    "磁盘有更高代索引，请先完成官方更新。");
                bool selected=store.ActiveIdxRelPaths[bucket].Equals(rel,StringComparison.OrdinalIgnoreCase);
                if(!selected && extra.Count==0)continue; // cache only, no archives leave
                pins.Read(P(rel));
                var bytes=extra.Count==0?File.ReadAllBytes(P(rel)):ReadReferences(rel,referenced);
                if(selected)Need(CascHash.BytesEqual(bytes,store.ActiveIdxBytes[bucket]),"活动索引发生变化。");
            }
            // Only the active original must still be readable. Older generations
            // can reference obsolete files, but may never reference a moving volume.
            var active=new Dictionary<int,long>();
            foreach(var bytes in store.ActiveIdxBytes)Inventory(bytes,active);
            ValidateVolumes(active);
            var moving=new Dictionary<string,string>();
            if(File.Exists(mem)){
                byte[] data=File.ReadAllBytes(mem);
                if(!foreign)CheckCache(store.ActiveIdxGenerations);
                else{
                    Need(CacheGuard.Binding(data,Root)=="跨目录","缓存已变化。");
                    for(int i=0;i<16;i++)Need(BitConverter.ToUInt32(data,272+4*i)==store.ActiveIdxGenerations[i],"跨目录缓存代号混合，请先完成官方校验。");
                    moving.Add(Mem,CascHash.Sha256Hex(data));
                }
            }
            foreach(int n in extra){
                string rel=VolPath(n);
                Need(!referenced.ContainsKey(n),"其它索引仍引用 "+rel+"，已保留。");
                string hash=CascHash.Sha256File(P(rel));
                var owners=new List<string>();
                foreach(string version in Recoverable){
                    string folder=P(version+"/backups");
                    if(!Directory.Exists(folder))continue;
                    foreach(string dir in Directory.GetDirectories(folder)){
                        string id=Path.GetFileName(dir);
                        if(!Regex.IsMatch(id,@"^[0-9a-f]{32}\z"))continue;
                        string owner=version+"/backups/"+id+"/";
                        string path=P(owner+"plan.txt");
                        if(!File.Exists(path))continue;
                        var lines=File.ReadAllLines(path);
                        if(!lines.Contains("NEW|"+rel+"|"+hash))continue;
                        Need(!lines.Contains("NEW|"+Build+"|"+sig),"仍在使用旧汉化构建，已保留。");
                        string[] orig=lines.Where(x=>x.StartsWith("ORIG|",StringComparison.Ordinal)).ToArray();
                        Need(orig.Length==17 && orig.All(x=>{
                            var f=x.Split('|');return f.Length==3 && (f[1]==Build||IsIndex(f[1])) &&
                                File.Exists(P(owner+f[1])) && CascHash.Sha256File(P(owner+f[1]))==f[2];
                        }),"旧备份不完整，不能隔离 "+rel);
                        owners.Add(owner);
                    }
                }
                Need(owners.Count==1,rel+" 无唯一备份证明，已保留。请导出诊断报告，勿手删。");
                moving.Add(rel,hash);
            }
            string target=Store+"/quarantine/"+Guid.NewGuid().ToString("N")+"/";
            Idle();CheckNoDownloads();CacheGuard.CheckLocks(P("Data/data"));
            Need(sig==CascHash.Sha256File(P(Build)) && Directory.GetFiles(P("Data/data"),"*.idx").Length==all.Length,"核对期间版本变化。");
            Atomic(target+"files.txt",Encoding.UTF8.GetBytes(String.Join("\n",moving.Select(k=>k.Key+"|"+k.Value))),false);
            var moved=new List<string>();
            try{
                foreach(var kv in moving){
                    string dest=P(target+kv.Key);
                    Directory.CreateDirectory(Path.GetDirectoryName(dest));
                    Need(CascHash.Sha256File(P(kv.Key))==kv.Value,"待隔离文件变化。");
                    if(IsVolume(kv.Key))CheckRetainedSet(null,pins);
                    File.Move(P(kv.Key),dest);moved.Add(kv.Key);
                    Need(CascHash.Sha256File(dest)==kv.Value,"隔离期间文件变化。");
                }
                Idle();CheckNoDownloads();
                using(var after=new CascStoreReader(Root,false)){
                    Need(after.BuildKey==store.BuildKey,"隔离时构建变化。");
                    CheckBaseIndexes(after);
                    Need(store.ActiveIdxGenerations.SequenceEqual(after.ActiveIdxGenerations) &&
                        Enumerable.Range(0,16).All(i=>CascHash.BytesEqual(store.ActiveIdxBytes[i],after.ActiveIdxBytes[i])),
                        "隔离前后选用索引不一致。");
                    VerifyEnglishCore(after);
                }
            }catch{
                foreach(var rel in moved)if(!File.Exists(P(rel)) && File.Exists(P(target+rel)))File.Move(P(target+rel),P(rel));
                throw;
            }
            Result="已隔离 "+extra.Count+" 个旧分卷"+(foreign?"和跨目录 shmem":"")+"。原文件保留在 "+target+"，请重新检查文件。";
            return true;
        }
    }
    void Read54(TransactionPlan plan){
        Need(!plan.SameIndex && !HasPending && plan.OrigFiles.Keys.Count(IsIndex)==16 &&
            (plan.CacheSig=="absent"||Regex.IsMatch(plan.CacheSig,@"^[a-f0-9]{64}\z")),"5.4 备份格式不匹配。");
        plan.BaseKey=CascStoreReader.ActiveBuildKey(P(BackupDir));
        if(plan.NewFiles.Count==0)return;
        var cfg=plan.NewFiles.Keys.Where(k=>k.StartsWith("Data/config/")).ToList();
        Need(plan.NewFiles.ContainsKey(Build) && plan.NewFiles.Keys.Count(IsIndex)==16 &&
            plan.NewFiles.Keys.Any(IsVolume) && cfg.Count==1,"5.4 派生文件清单不完整，请保留备份。");
        plan.PatchKey=Path.GetFileName(cfg[0]);
        Need(cfg[0]==ConfigPath(plan.PatchKey) && plan.PatchKey!=plan.BaseKey,"5.4 配置归属不明。");
        for(int i=0;i<16;i++){
            string prefix="Data/data/"+i.ToString("x2");
            string original=plan.OrigFiles.Keys.SingleOrDefault(k=>IsIndex(k)&&k.StartsWith(prefix,StringComparison.OrdinalIgnoreCase));
            uint gen=plan.NewGens[i];
            Need(original!=null && gen>Convert.ToUInt32(Path.GetFileNameWithoutExtension(original).Substring(2),16)
                && plan.NewFiles.ContainsKey(prefix+gen.ToString("x8")+".idx"),"5.4 索引代数与清单不符。");
        }
    }
    // Restore only the generation vector written by 5.4. Preserve runtime cache fields.
    byte[] Cache54(TransactionPlan plan){
        if(!File.Exists(P(Mem)))return null;
        var data=File.ReadAllBytes(P(Mem));
        CacheGuard.Validate(data,Root);
        Need(data.Length>=336 && BitConverter.ToUInt32(data,0)==5,"无法识别 5.4 索引缓存。");
        bool wasBase=true,wasPatch=true;
        foreach(string rel in plan.OrigFiles.Keys.Where(IsIndex)){
            string stem=Path.GetFileNameWithoutExtension(rel);
            int b=Convert.ToInt32(stem.Substring(0,2),16);
            uint old=Convert.ToUInt32(stem.Substring(2),16);
            uint now=BitConverter.ToUInt32(data,272+4*b);
            wasBase&=now==old;wasPatch&=now==plan.NewGens[b];
            Buffer.BlockCopy(BitConverter.GetBytes(old),0,data,272+4*b,4);
        }
        Need(wasBase||wasPatch,"5.4 缓存指向未知索引或混合版本，已保留。请先完成官方校验。");
        return wasBase?null:data;
    }
    void RestoreCache54(TransactionPlan plan){
        byte[] corrected=Cache54(plan);
        if(corrected==null)return;
        string held=P(BackupDir+"cache-"+Guid.NewGuid().ToString("N")+".bin");
        string live=P(Mem);
        byte[] expected=(byte[])corrected.Clone();
        for(int b=0;b<16;b++)Buffer.BlockCopy(BitConverter.GetBytes(plan.NewGens[b]),0,expected,272+4*b,4);
        File.Move(live,held);
        try{
            Need(File.ReadAllBytes(held).SequenceEqual(expected),"5.4 缓存被并发替换，已停止。");
            Atomic(Mem,corrected,false);
        }catch{if(!File.Exists(live))File.Move(held,live);throw;}
    }
}
