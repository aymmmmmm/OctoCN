using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

internal sealed partial class Installer {
    public static readonly string[] Recoverable={Store,V54,V5511,V5510,V559,V558,V557,"OctoCN-Community556","OctoCN-Community555","OctoCN-Community554","OctoCN-Community553","OctoCN-Community552","OctoCN-Community551","OctoCN-Community550"};
    void SelectRecoveryStore(){
        var dirs=Recoverable.Where(d=>File.Exists(P(d+"/active.txt")) || File.Exists(P(d+"/pending.txt"))).ToArray();
        Need(dirs.Length<=1,"检测到多个版本的活动记录。为防止交叉还原，已停止写入。");
        if(dirs.Length==1)storeDir=dirs[0];
    }
    // A leftover marker is not permission to edit the download. Hold only
    // the marker read-only through the operation. Never rename or delete it.
    const int QuietSeconds=15;
    static readonly Regex DownloadName=new Regex(
        @"^(?:data\.\d+|[0-9a-f]{10}\.idx|\.build\.info|shmem|download|update|octo.*|forever.*|wow\.exe|[0-9a-f]{32}|.*\.torrent)\.(part|aria2)$",
        RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    sealed class DownloadFence:IDisposable {
        internal readonly Dictionary<string,FileStream> Held=new Dictionary<string,FileStream>(StringComparer.OrdinalIgnoreCase);
        internal bool Ready;
        public void Dispose(){foreach(var h in Held.Values)h.Dispose();Held.Clear();}
    }
    DownloadFence downloadFence;
    string downloadReason;
    bool QuietMarker(string path,string name){
        CheckTree(path);
        bool known=DownloadName.IsMatch(name);
        if(!known){
            using(var other=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.None))return true;
        }
        bool held=downloadFence!=null && downloadFence.Held.ContainsKey(path);
        if(downloadFence!=null && downloadFence.Ready && !held){
            downloadReason="操作期间出现新的下载文件，请退出启动器后重新检查。";
            return false;
        }
        FileStream f=held?downloadFence.Held[path]:File.Open(path,FileMode.Open,FileAccess.Read,FileShare.Read);
        bool keep=held;
        try{
            var age=DateTime.UtcNow-File.GetLastWriteTimeUtc(path);
            if(age.TotalSeconds<QuietSeconds){
                downloadReason=age.TotalSeconds<0?"下载文件时间晚于系统时间，请核对系统时钟。":
                    "下载文件刚有变化，停止写入 "+QuietSeconds+" 秒后可重新检查。";
                return false;
            }
            // A paused downloader can have closed its marker while keeping
            // the corresponding archive open for writes.
            string payload=Path.ChangeExtension(path,null);
            CheckTree(payload);
            if(File.Exists(payload)){
                using(var probe=File.Open(payload,FileMode.Open,FileAccess.Read,FileShare.Read)){}
            }
            if(!held && downloadFence!=null){
                downloadFence.Held.Add(path,f);keep=true;
            }
            return true;
        }finally{if(!keep)f.Dispose();}
    }
    string PendingDownload(){
        downloadReason="下载文件正在写入、被占用或无法安全核对，请退出游戏和启动器后再检查。";
        int known=0;
        foreach(string rel in new[]{"","Data/data/"}){
            string folder=rel==""?Root:P(rel);
            if(!Directory.Exists(folder))continue;
            foreach(var path in Directory.GetFiles(folder,"*.part").Concat(Directory.GetFiles(folder,"*.aria2"))){
                string name=Path.GetFileName(path);
                try{
                    if(!QuietMarker(path,name))return rel+name;
                    if(DownloadName.IsMatch(name))known++;
                }catch(IOException){return rel+name;}
                 catch(UnauthorizedAccessException){return rel+name;}
                 catch(InvalidOperationException){return rel+name;}
            }
        }
        if(downloadFence!=null){
            if(known!=downloadFence.Held.Count)return "下载文件列表已变化";
            downloadFence.Ready=true;
        }
        return null;
    }
    bool DownloadPending(){
        string path=PendingDownload();
        if(path==null)return false;
        Finding=path+"。"+downloadReason+" 请保留原文件。";
        return true;
    }
    void CheckNoDownloads(){
        if(DownloadPending())throw new InvalidOperationException(Finding);
    }
    sealed class UpgradeState {
        public string Marker, Info,Key, OldDir;
        public readonly Dictionary<string,string> Indexes=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string,string> Retired=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
    }
    UpgradeState upgrade;
    static bool IsIndex(string path){return Regex.IsMatch(path,@"^Data/data/[0-9a-f]{10}\.idx$",RegexOptions.IgnoreCase);}
    static bool IsVolume(string path){return Regex.IsMatch(path,@"^Data/data/data\.[0-9]{3,4}$",RegexOptions.IgnoreCase);}
    // Read the physical entries, including duplicate prefixes. A dictionary of unique
    // prefixes cannot prove that a volume is unreferenced.
    static void Inventory(byte[] idx,Dictionary<int,long> ends) {
        Need(idx.Length>=40 && idx[12]==4 && idx[13]==5 && idx[14]==9 && idx[15]==30,"索引头格式不受支持。");
        int size=BitConverter.ToInt32(idx,32);
        Need(size>=0 && size<=idx.Length-40 && size%18==0,"索引长度异常。");
        for(int p=40;p<40+size;p+=18) {
            int len=BitConverter.ToInt32(idx,p+14);
            Need(len>=30,"索引记录长度异常。");
            long address=0;
            for(int j=p+9;j<p+14;j++) address=(address<<8)|idx[j];
            int vol=(int)(address>>30);
            long end=(address&0x3fffffffL)+len;
            long last;
            if(!ends.TryGetValue(vol,out last)||end>last) ends[vol]=end;
        }
    }
    static string VolPath(int vol){return "Data/data/data."+vol.ToString("D3");}
    void ValidateVolumes(Dictionary<int,long> ends) {
        foreach(var entry in ends){
            var file=new FileInfo(P(VolPath(entry.Key)));
            Need(file.Exists && file.Length>=entry.Value,"索引引用缺失或不完整的分卷 "+file.Name+"。请先完成官方校验。");
        }
    }
    void ValidateBeforeSwitch(TransactionPlan plan,string info,string cache){
        CheckGenerations(plan);
        GuardRestoreIndexes(plan,true);
        CacheGuard.CheckLocks(P("Data/data"));
        Need(CascHash.Sha256File(P(Build))==info,"构建指针已改变。");
        Need(File.Exists(P(Mem)) ? cache==CascHash.Sha256File(P(Mem)) : cache=="absent","索引缓存已改变。");
        foreach(var kv in plan.OrigFiles)
            Need(File.Exists(P(kv.Key)) && CascHash.Sha256File(P(kv.Key))==kv.Value,"安装期间原始文件改变："+kv.Key);
        if(upgrade!=null)Need(CascHash.Sha256File(P(State))==upgrade.Marker,"旧事务记录已改变。");
    }
    UpgradeState InspectUpdatedBase(TransactionPlan plan,bool orphan=false) {
        CheckNoDownloads();
        var u=new UpgradeState{Marker=orphan?null:CascHash.Sha256File(P(Journal)),Info=CascHash.Sha256File(P(Build)),OldDir=BackupDir};
        Need(u.Info!=plan.OrigFiles[Build],"启动器恢复了原始构建指针。请先点击还原英文清理残留，再安装。");
        var activeVolumes=new Dictionary<int,long>();
        using(var current=new CascStoreReader(Root,false)){
            u.Key=current.BuildKey;
            if(Legacy54)Need(current.Tags.IndexOf("zhCN text",StringComparison.OrdinalIgnoreCase)<0,"仍在引用旧中文资源，已保留 5.4 记录。");
            Need(current.BuildKey!=plan.PatchKey && !plan.NewFiles.Keys.Any(p=>p.EndsWith("/"+current.BuildKey,StringComparison.OrdinalIgnoreCase)),
                "元数据改变但仍在引用汉化构建。请先完成官方更新或校验，避免回退新版本。");
            for(int i=0;i<16;i++) {
                string rel=current.ActiveIdxRelPaths[i];
                string hash=CascHash.Sha256Hex(current.ActiveIdxBytes[i]);

                // A changed name alone is not evidence that a bucket was replaced.
                foreach(var prior in plan.NewFiles.Where(k=>IsIndex(k.Key) &&
                    Path.GetFileName(k.Key).StartsWith(i.ToString("x2"),StringComparison.OrdinalIgnoreCase))){
                    string original;
                    if(plan.OrigFiles.TryGetValue(prior.Key,out original) && original==prior.Value)continue;
                    Need(hash!=prior.Value,"发现改名后仍在使用旧汉化内容的索引 "+rel+"。请完成官方校验。");
                }
                u.Indexes.Add(rel,hash);
                Inventory(current.ActiveIdxBytes[i],activeVolumes);
            }
            RejectReused54(current);
            Layout(current);
            CheckCache(current.ActiveIdxGenerations);
            ValidateVolumes(activeVolumes);
            foreach(var item in plan.NewFiles){
                if(!IsIndex(item.Key) && !IsVolume(item.Key)) continue;
                string original;
                if(plan.OrigFiles.TryGetValue(item.Key,out original) && original==item.Value)continue;
                if(!File.Exists(P(item.Key)) || CascHash.Sha256File(P(item.Key))!=item.Value)continue;
                if(IsVolume(item.Key)) {
                    int v=int.Parse(Path.GetExtension(item.Key).Substring(1));
                    Need(!activeVolumes.ContainsKey(v),"新索引正在引用旧汉化分卷 "+item.Key+"。请先完成官方校验。");
                }
                u.Retired.Add(item.Key,item.Value);
            }
            // Do not detach an old transaction on the strength of metadata alone.
            VerifyBaseline(current);
        }
        return u;
    }
    void CheckCache(uint[] gen){
        if(!File.Exists(P(Mem)))return;
        byte[] bytes=File.ReadAllBytes(P(Mem));
        CacheGuard.Validate(bytes,Root);
        Need(bytes.Length>=336 && BitConverter.ToUInt32(bytes,0)==5,"无法识别索引缓存，保留原文件。");
        for(int i=0;i<16;i++)Need(BitConverter.ToUInt32(bytes,272+i*4)==gen[i],
            "缓存与活动索引不一致，请先完成官方校验。");
    }
    VolumeLayout Layout(CascStoreReader store){
        return VolumeLayout.Inspect(store.ActiveIdxBytes,n=>P(VolPath(n)));
    }
    VolumeLayout CheckBaseIndexes(CascStoreReader store,TransactionPlan generated=null,bool preparing=false){
        if(generated==null)RejectReused54(store);
        else {
            // Marker-only buckets can be identical across releases. For a new
            // overlay compare each file to the exact journal and path just committed.
            for(int i=0;i<16;i++){
                string expected;
                Need(generated.NewFiles.TryGetValue(store.ActiveIdxRelPaths[i],out expected) &&
                    CascHash.Sha256Hex(store.ActiveIdxBytes[i])==expected,"活动索引与本次安装记录不符。");
            }
        }
        var verified=Layout(store);
        if(preparing)for(int b=0;b<16;b++){
            var data=store.ActiveIdxBytes[b];
            int len=BitConverter.ToInt32(data,32);
            Need(!Kmt.HasUpdates(data,len),store.ActiveIdxRelPaths[b]+" KMT 尾区含动态数据，已停止安装。");
            Need(Kmt.Slots(data.Length,len)>0,store.ActiveIdxRelPaths[b]+" KMT 无新增分段头空间，不能安装中文。");
        }
        if(preparing || generated!=null){
            var extras=VolumeLayout.Extra(P("Data/data"),verified.Last);
            if(preparing && replacement!=null)extras.RemoveAll(n=>Replaces(VolPath(n)));
            if(preparing && inspecting && upgrade!=null)extras.RemoveAll(n=>upgrade.Retired.ContainsKey(VolPath(n)));
            Need(extras.Count==0,"存在未纳入活动索引的分卷 "+String.Join("、",extras.Select(VolPath))+"。请完成官方校验后重查，仍异常请导出诊断，不要自行删除分卷。");
        }
        CheckCache(store.ActiveIdxGenerations);
        var ends=new Dictionary<int,long>();
        foreach(var buf in store.ActiveIdxBytes) Inventory(buf,ends);
        ValidateVolumes(ends);
        foreach(var file in Directory.GetFiles(P("Data/data"),"*.idx")){
            string rel="Data/data/"+Path.GetFileName(file);
            if(!IsIndex(rel)){
                Need(!preparing,"发现无法识别的索引文件，已保留原件并停止安装。");
                continue;
            }
            string stem=Path.GetFileNameWithoutExtension(file);
            int b=Convert.ToInt32(stem.Substring(0,2),16);
            Need(b<16 && Convert.ToUInt32(stem.Substring(2),16)<=store.ActiveIdxGenerations[b],
                "缓存与磁盘索引代数不一致，已停止安装，请先完成官方更新及校验。");
        }
        return verified;
    }
    // Only a new installation needs to qualify for publication. Keep the
    // original recovery rules for existing transactions.
    void GuardRestoreIndexes(TransactionPlan plan,bool preparing=false){
        var ends=new Dictionary<int,long>();
        var generations=new Dictionary<string,uint>(StringComparer.OrdinalIgnoreCase);
        foreach(string rel in plan.OrigFiles.Keys.Where(IsIndex)){
            string stem=Path.GetFileNameWithoutExtension(rel);
            generations.Add(stem.Substring(0,2),Convert.ToUInt32(stem.Substring(2),16));
        }
        Need(generations.Count==16,"原始索引分桶记录不完整。");
        foreach(string file in Directory.GetFiles(P("Data/data"),"*.idx")){
            string rel="Data/data/"+Path.GetFileName(file);
            if(plan.NewFiles.ContainsKey(rel)||plan.OrigFiles.ContainsKey(rel))continue;
            if(!IsIndex(rel)){
                Need(!preparing,"发现无法识别的索引文件，已保留原件并停止安装。");
                continue;
            }
            string stem=Path.GetFileNameWithoutExtension(rel);
            uint gen;
            Need(generations.TryGetValue(stem.Substring(0,2),out gen) && Convert.ToUInt32(stem.Substring(2),16)<gen,
                "发现额外的新版索引 "+stem+"，请先完成启动器更新及校验。");
            var bytes=File.ReadAllBytes(P(rel));
            Inventory(bytes,ends);
            Need(!Kmt.HasUpdates(bytes,BitConverter.ToInt32(bytes,32)),"其它索引含有动态数据，无法排除引用，已停止"+(preparing?"安装":"还原")+"。");
        }
        foreach(string path in plan.NewFiles.Keys.Where(IsVolume))
            Need(!ends.ContainsKey(int.Parse(Path.GetExtension(path).Substring(1))),"其它索引仍引用本次分卷，已停止"+(preparing?"安装":"还原")+"。");
    }
    void PrepareUpgrade() {
        Need(ReadState()=="installed" && !HasPending,"请先恢复上次中断的安装。");
        var plan=LoadPlan();
        VerifyBackupFiles(plan);
        upgrade=InspectUpdatedBase(plan);
        if(upgrade.Key==plan.BaseKey)RequireRestore("同一构建的元数据已变化，请先点「还原英文」清理旧记录。");
    }
    void VerifySnapshot(CascStoreReader live,UpgradeState u) {
        Need(CascHash.Sha256File(P(Build))==u.Info && live.BuildKey==u.Key,"准备期间版本已改变。");
        for(int i=0;i<16;i++){
            string expected;
            Need(u.Indexes.TryGetValue(live.ActiveIdxRelPaths[i],out expected) &&
                CascHash.Sha256Hex(live.ActiveIdxBytes[i])==expected,"准备期间活动索引发生变化。");
        }
    }
    // Never delete an old archive or index. Quarantine only files we still own,
    // after checking all other index generations, including inactive ones.
    int Retire(UpgradeState u) {
        if(u.Retired.Count==0)return 0;
        Idle(); CheckNoDownloads();
        var referenced=new Dictionary<int,long>();
        var active=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using(var store=new CascStoreReader(Root,false)){
            foreach(string path in store.ActiveIdxRelPaths)active.Add(path);
        }
        bool rescanned=false;
        int count=0;
        foreach(var kv in u.Retired.OrderBy(e=>IsIndex(e.Key)?0:1)){
            if(active.Contains(kv.Key))continue;
            if(IsVolume(kv.Key)){
                if(!rescanned){
                    // Scan what actually remains after index retirement. A failed
                    // move or existing quarantine file must retain its references.
                    Idle();CheckNoDownloads();
                    foreach(string f in Directory.GetFiles(P("Data/data"),"*.idx")){
                        string rel="Data/data/"+Path.GetFileName(f);
                        Need(IsIndex(rel),"发现无法识别的索引，保留旧分卷。");
                        var bytes=File.ReadAllBytes(P(rel));
                        Inventory(bytes,referenced);
                        Need(!Kmt.HasUpdates(bytes,BitConverter.ToInt32(bytes,32)),"索引存在动态更新，保留旧分卷。");
                    }
                    rescanned=true;
                }
                if(referenced.ContainsKey(int.Parse(Path.GetExtension(kv.Key).Substring(1))))continue;
            }
            string from=P(kv.Key),to=P(u.OldDir+"retired/"+kv.Key);
            if(!File.Exists(from)||File.Exists(to)||CascHash.Sha256File(from)!=kv.Value)continue;
            Directory.CreateDirectory(Path.GetDirectoryName(to));
            File.Move(from,to);
            try{
                Need(CascHash.Sha256File(to)==kv.Value,"隔离旧文件期间被外部更新："+kv.Key);
            } catch {
                if(!File.Exists(from) && File.Exists(to)) File.Move(to,from);
                throw;
            }
            count++;
        }
        return count;
    }
    string FinishUpgrade(){
        var u=upgrade;
        upgrade=null;
        if(u==null)return "";
        try {return "\r\n已保留上一阶段记录，隔离旧文件 "+Retire(u)+"/"+u.Retired.Count+" 个。";}
        catch(Exception e){return "\r\n旧文件清理未完成，已保留备份。"+e.Message;}
    }
    void DetachFromUpdatedBuild(TransactionPlan plan){
        var u=InspectUpdatedBase(plan);
        Idle();CheckNoDownloads();
        using(var store=new CascStoreReader(Root,false)) VerifySnapshot(store,u);
        Need(CascHash.Sha256File(P(Journal))==u.Marker,"事务记录已变化。");
        int count;string warning="";
        using(var pins=new PinnedFiles()){
        pins.Read(P(Build));
        foreach(string rel in u.Indexes.Keys)pins.Read(P(rel));
        if(File.Exists(P(Mem)))pins.Read(P(Mem));
        using(var live=new CascStoreReader(Root,false)){
            VerifySnapshot(live,u);
            CheckBaseIndexes(live);
            VerifyBaseline(live);
        }
        count=Retire(u);
        if(!Legacy54 && Partial && !HasPending){
            try{RemoveAddon();}catch(Exception e){warning=" 已保留提示插件。"+e.Message;}
        }
        ClearStage(plan.NewFiles.Keys);
        Idle();CheckNoDownloads();
        using(var live=new CascStoreReader(Root,false)){
            VerifySnapshot(live,u);
            CheckBaseIndexes(live);
            VerifyBaseline(live);
        }
        Need(CascHash.Sha256File(P(Journal))==u.Marker,"活动记录发生变化。");
        if(u.Key==plan.BaseKey && ReadState()=="installed")warning+=RecordLoss(plan,"same key, metadata and indexes replaced");
        EndTransaction();
        }
        Result="已保留当前官方构建及索引，未写回旧版本。隔离旧文件 "+count+"/"+u.Retired.Count+" 个。"+warning;
    }
}
