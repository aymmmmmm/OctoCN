using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

internal sealed partial class Installer {
    // Keep verified inputs open without write/delete sharing until the journal commits.
    internal sealed class PinnedFiles : IDisposable {
        readonly Dictionary<string,FileStream> held=new Dictionary<string,FileStream>(StringComparer.OrdinalIgnoreCase);
        public FileStream Read(string path) {
            FileStream f;
            if(!held.TryGetValue(path,out f)){
                f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,131072,FileOptions.SequentialScan);
                held.Add(path,f);
            }
            return f;
        }
        internal bool Holds(string path){
            FileStream stream;
            return held.TryGetValue(path,out stream) && stream.CanRead;
        }
        public void Dispose(){foreach(var f in held.Values)f.Dispose();held.Clear();}
    }
    static string Digest(FileStream stream) {
        stream.Position=0;
        using(var h=new SHA256Cng()){
            var buf=new byte[(int)Math.Min(1024*1024,Math.Max(4096,stream.Length))];int got;
            while((got=stream.Read(buf,0,buf.Length))!=0)h.TransformBlock(buf,0,got,null,0);
            h.TransformFinalBlock(buf,0,0);
            return CascHash.Hex(h.Hash);
        }
    }
    static string ConfigPath(string key){
        return "Data/config/"+key.Substring(0,2)+"/"+key.Substring(2,2)+"/"+key;
    }
    void PinOriginal(CascStoreReader store,PinnedFiles pins,List<string> output,TransactionPlan plan) {
        pins.Read(P(ConfigPath(store.BuildKey)));
        var ends=new Dictionary<int,long>();
        foreach(var idx in store.ActiveIdxBytes)Inventory(idx,ends);
        ValidateVolumes(ends);
        if(plan!=null)foreach(var v in ends.Keys)
            Need(!plan.NewFiles.ContainsKey(VolPath(v)),"原索引仍引用准备移除的汉化分卷，已停止还原。");
        Need(ends.Count>0,"没有可验证的原版分卷。");
        bool installing=output!=null;
        bool full=installing || plan.Volumes.Count!=0;
        bool includesMarkers=storeDir==Store || storeDir==V5511;
        if(!installing && (includesMarkers || full)){
            // Up through 5.5.10 only ordinary resource rows produced digest entries.
            // Omitted marker-only volumes still require full physical marker checks.
            var required=ends.Where(x=>includesMarkers||x.Value>480).Select(x=>VolPath(x.Key)).ToArray();
            Need(plan.Volumes.Count==required.Length && required.All(plan.Volumes.ContainsKey),"原版分卷摘要清单缺失或不完整，已保留记录。");
        }
        int n=0;
        foreach(int v in ends.Keys.OrderBy(k=>k)){
            string rel=VolPath(v);
            var f=pins.Read(P(rel));
            Need(f.Length>=ends[v],"原分卷长度异常："+rel);
            if(!full || (!installing && !plan.Volumes.ContainsKey(rel)))continue;
            int start=installing?34:9;
            progress(start+(installing?5:14)*n/ends.Count,"正在核对原版分卷 "+(n+1)+"/"+ends.Count+"  "+rel);
            n++;
            string hash=VolumeHash(rel,f);
            if(installing) output.Add("VOLUME|"+rel+"|"+hash);
            else Need(hash==plan.Volumes[rel],"原分卷内容与安装时不一致："+rel+"。已停止还原，请先完成官方校验。");
        }
        VerifyBranchCore(store,plan==null?Baseline(store):plan.BaseLanguage);
    }
    bool MetadataOnlyTest {
        get {
#if TEST
            return Test.SyntheticRecoveryMode;
#else
            return false;
#endif
        }
    }
    void PreflightEnglish(TransactionPlan plan,PinnedFiles pins) {
        if(MetadataOnlyTest)return;
        // Only use backed-up indexes/metadata. Resolve configs and archives in the live base.
        using(var baseline=new CascStoreReader(P(BackupDir),false,Root,true)){
            Need(plan.BaseKey==null || baseline.BuildKey==plan.BaseKey,"备份构建与记录不匹配。");
            RejectReused54(baseline);
            Layout(baseline);
            if(plan.SameIndex)foreach(var idx in baseline.ActiveIdxBytes)
                Need(!Kmt.HasUpdates(idx,BitConverter.ToInt32(idx,32)),"备份索引含动态数据，无法排除对中文分卷的引用。");
            if(plan.SameIndex)CheckCache(baseline.ActiveIdxGenerations);
            foreach(string rel in baseline.ActiveIdxRelPaths)Need(plan.OrigFiles.ContainsKey(rel),"备份索引与清单不匹配。");
            PinOriginal(baseline,pins,null,plan);
        }
    }
    void CheckRestored(TransactionPlan plan,PinnedFiles guard=null) {
        Idle();CheckNoDownloads();
        foreach(var kv in plan.OrigFiles)
            Need(File.Exists(P(kv.Key)) && CascHash.Sha256File(P(kv.Key))==kv.Value,"原版文件回读失败："+kv.Key);
        if(MetadataOnlyTest)return;
        using(var live=new CascStoreReader(Root,false)){
            Need(plan.BaseKey==null || live.BuildKey==plan.BaseKey,"当前版本已变化，保留记录。");
            Need(live.ActiveIdxRelPaths.All(plan.OrigFiles.ContainsKey),"活动索引不属于本期原版。");
            CheckBaseIndexes(live);
            // PreflightEnglish already decoded this branch using the original metadata.
            // Only reuse that proof before removal while all inputs are still read-locked.
            // Keep the independent post-removal readback (guard == null).
            bool pinned=guard!=null && plan.SameIndex && plan.BaseKey!=null && plan.Volumes.Count>0 &&
                guard.Holds(P(ConfigPath(plan.BaseKey))) && plan.Volumes.Keys.All(n=>guard.Holds(P(n))) &&
                plan.OrigFiles.Keys.All(n=>guard.Holds(P(n)) && guard.Holds(P(BackupDir+n)));
            if(!pinned)VerifyBranchCore(live,plan.BaseLanguage);
        }
    }
    string ClaimPath(string rel){return BackupDir+"claimed/"+rel;}
    // Move the exact previous file aside, verify what we actually took, and
    // publish with a no-replace rename. A competing file always wins.
    void PublishOriginal(string rel,TransactionPlan plan,PinnedFiles pins) {
        string path=P(rel),target=plan.OrigFiles[rel];
        if(File.Exists(path) && CascHash.Sha256File(path)==target){
            pins.Read(path);
            Need(CascHash.Sha256File(path)==target,"文件被并发更新："+rel);
            return;
        }
        byte[] original=File.ReadAllBytes(P(BackupDir+rel));
        Need(CascHash.Sha256Hex(original)==target,"原件备份发生变化："+rel);
        string claimed=P(ClaimPath(rel));
        bool moved=false;
        try{
            if(File.Exists(path)){
                string expected;
                if(rel==Build){
                    expected=CascHash.Sha256File(path);
                    var owner=Owner(plan,path,expected);
                    Need(owner==BuildOwner.Original || owner==BuildOwner.Chinese,Foreign(rel));
                }else Need(plan.NewFiles.TryGetValue(rel,out expected) && CascHash.Sha256File(path)==expected,Foreign(rel));
                Directory.CreateDirectory(Path.GetDirectoryName(claimed));
                if(File.Exists(claimed))claimed+="."+Guid.NewGuid().ToString("N");
                File.Move(path,claimed);moved=true;
                Need(CascHash.Sha256File(claimed)==expected,"还原期间检测到并发更新："+rel);
            }
            // No overwrite if the launcher published another file in the meantime.
            Atomic(rel,original,false);
            pins.Read(path);
            Need(CascHash.Sha256File(path)==target,"还原目标被替换："+rel);
        }catch{
            if(moved && !File.Exists(path)) File.Move(claimed,path);
            throw;
        }
    }
    string CurrentOrInterruptedBuild(TransactionPlan plan,string phase){
        if(File.Exists(P(Build)))return CascHash.Sha256File(P(Build));
        string saved=P(ClaimPath(Build));
        Need(phase=="restoring" && File.Exists(saved),"构建指针缺失，请完成官方校验。");
        string hash=CascHash.Sha256File(saved);
        var owner=Owner(plan,saved,hash);
        Need(owner==BuildOwner.Original || owner==BuildOwner.Chinese,Foreign(Build));
        return hash;
    }
    void CheckRestoreOwnership(TransactionPlan plan,string expected,string marker) {
        Idle();CheckNoDownloads();
        Need(CascHash.Sha256File(P(Journal))==marker,"还原记录发生变化。");
        Need(CurrentOrInterruptedBuild(plan,"restoring")==expected,"还原期间发现新构建，已停止。");
        CheckTargetFiles(plan);
    }
    void CheckTargetFiles(TransactionPlan plan){
        GuardRestoreIndexes(plan);
        foreach(var item in plan.NewFiles.Concat(plan.OrigFiles.Where(pair=>!plan.NewFiles.ContainsKey(pair.Key)))) {
            if(item.Key==Build || !File.Exists(P(item.Key)))continue;
            string actual=CheckedHash(item.Key);
            if(IsVolume(item.Key) && actual!=item.Value){ProveOverlay(plan,item.Key,actual);continue;}
            Need(actual==item.Value || (plan.SameIndex && IsIndex(item.Key) &&
                (actual==plan.OrigFiles[item.Key] || actual==plan.NewFiles[item.Key])),
                Foreign(item.Key));
        }
    }
    void RemoveOwned(string rel,string expected) {
        string path=P(rel);
        if(!File.Exists(path))return;
        Need(CascHash.Sha256File(path)==expected,"文件已变化，已停止清理："+rel);
        string held=P(BackupDir+"retiring/"+Guid.NewGuid().ToString("N")+"/"+rel);
        Directory.CreateDirectory(Path.GetDirectoryName(held));
        File.Move(path,held);
        try{
            Need(CascHash.Sha256File(held)==expected,"文件归属发生变化，已停止："+rel);
            File.Delete(held);
        }catch{
            if(File.Exists(held) && !File.Exists(path)) File.Move(held,path);
            throw;
        }
    }
}
