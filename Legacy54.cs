using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;

internal sealed partial class Installer {
    const string V54="OctoCN-Community540", V557="OctoCN-Community557", V558="OctoCN-Community558", V559="OctoCN-Community559";
    bool Legacy54 {get{return storeDir==V54;}}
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
        if(Installed)return;
        string selected=null,id=null;
        foreach(var v in new[]{V54,V558,V559,Store}){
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
        if(current==plan.OrigFiles[Build] || current==plan.NewFiles[Build]){
            using(var pins=new PinnedFiles())PreflightEnglish(plan,pins);
            if(Legacy54)Cache54(plan);
            CheckTargetFiles(plan);
        }else InspectUpdatedBase(plan,true);
        Need(!File.Exists(P(Pending)) && current==CascHash.Sha256File(P(Build)),"恢复准备期间构建已变化。");
        Atomic(State,Encoding.ASCII.GetBytes(transaction+"\ninstalled\n"),false);
    }
    void CheckLegacy54(){
        if(!Installed){
            Need(OrphanIn(V54)==null,"发现可核对的 5.4 残留分卷或索引，请先点「还原英文」清理旧事务。");
            Need(OrphanIn(V559)==null,"发现 5.5.9 残留，请先点「还原英文」核对并清理旧事务。");
            Need(OrphanIn(Store)==null,"发现 5.5.10 残留，请先点「还原英文」核对并清理旧事务。");
            Need(OrphanIn(V558)==null,"发现 5.5.8 残留，请先点「还原英文」核对并清理旧事务。");
        }
        if(File.Exists(P(LegacyProfile)) || File.Exists(P("启动中文5.4.cmd")))
            riskNote+="发现旧版独立语言配置或启动入口，已保留。请使用官方启动器。\r\n";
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
