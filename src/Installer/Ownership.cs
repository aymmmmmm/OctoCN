using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Collections.Generic;

internal sealed partial class Installer {
    enum BuildOwner { Original, Chinese, Updated, Conflict }
    internal string Finding="";
    static string ComparableInfo(byte[] bytes){
        int offset=bytes.Length>=3 && bytes[0]==239 && bytes[1]==187 && bytes[2]==191?3:0;
        return new UTF8Encoding(false,true).GetString(bytes,offset,bytes.Length-offset).Replace("\r\n","\n");
    }
    // Hash the exact snapshot for concurrency. Format equivalence is only
    // permitted against an authenticated original or its exact derived key edit.
    BuildOwner Owner(TransactionPlan plan,string path,string hash){
        string patched;
        if(hash==plan.OrigFiles[Build])return BuildOwner.Original;
        if(plan.NewFiles.TryGetValue(Build,out patched) && hash==patched)return BuildOwner.Chinese;
        if(!plan.SameIndex || MetadataOnlyTest || plan.BaseKey==null || plan.PatchKey==null)return BuildOwner.Updated;
        byte[] bytes=File.ReadAllBytes(path);
        Need(CascHash.Sha256Hex(bytes)==hash,".build.info 在检查时发生变化，请重新检查。");
        var original=File.ReadAllBytes(P(BackupDir+Build));
        Need(CascHash.Sha256Hex(original)==plan.OrigFiles[Build],"原始 .build.info 备份损坏，请保留备份并导出诊断。");
        string text=ComparableInfo(bytes);
        if(text==ComparableInfo(original))return BuildOwner.Original;
        using(var baseline=CascStoreReader.Header(P(BackupDir))){
            Need(baseline.BuildKey==plan.BaseKey,"备份构建与安装记录不一致。");
            var derived=BuildUpdatedBuildInfo(baseline,plan.PatchKey,plan.BaseLanguage,plan.OutputLanguage);
            if(CascHash.Sha256Hex(derived)==patched && text==ComparableInfo(derived))return BuildOwner.Chinese;
        }
        if(path!=P(Build))return BuildOwner.Conflict;
        using(var now=CascStoreReader.Header(Root)){
            if(!now.UniqueBuildRow || now.BuildKey==plan.PatchKey)return BuildOwner.Conflict;
            // Same-key maintenance is a possible detach, never permission to put back A.
            // InspectUpdatedBase must still prove the selected original indexes and branch.
            if(now.BuildKey==plan.BaseKey && !plan.OrigFiles.Keys.Where(IsIndex).All(k=>
                File.Exists(P(k)) && CascHash.Sha256File(P(k))==plan.OrigFiles[k]))return BuildOwner.Conflict;
            return BuildOwner.Updated;
        }
    }
    BuildOwner LiveOwner(TransactionPlan plan){
        var path=P(Build);
        return Owner(plan,path,CascHash.Sha256File(path));
    }
    static string Foreign(string rel){
        return rel+" 的内容与备份及中文记录均不符。已保留原位，请完成官方更新或校验后重新检查。仍异常请导出诊断。";
    }
    string CheckedHash(string rel){
        string path=P(rel);
        if(!IsVolume(rel))return CascHash.Sha256File(path);
        using(var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))return VolumeHash(rel,f);
    }
    readonly Dictionary<string,string> damaged=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
    string recoveryNote="";
    // Accept a damaged overlay only if every structural entry can still be
    // attributed to this transaction. File name or volume number alone is insufficient.
    void ProveOverlay(TransactionPlan plan,string rel,string actual){
        string error=Foreign(rel);
        Need(!MetadataOnlyTest && plan.SameIndex && storeDir==Store && plan.Volumes.Count!=0 &&
             !plan.Volumes.ContainsKey(rel) && plan.NewFiles.ContainsKey(rel),error);
        string seen;
        if(damaged.TryGetValue(rel,out seen)){Need(actual==seen,error);return;}
        try{
            var delta=new IndexDelta(plan.NewFiles.Keys.Where(IsVolume).Select(k=>int.Parse(Path.GetExtension(k).Substring(1))));
            foreach(var idx in plan.OrigFiles.Keys.Where(IsIndex)){
                string path=P(idx);
                if(!File.Exists(path) || CascHash.Sha256File(path)!=plan.NewFiles[idx])path=P(ClaimPath(idx));
                Need(File.Exists(path),error);
                var old=File.ReadAllBytes(P(BackupDir+idx));
                var patched=File.ReadAllBytes(path);
                Need(CascHash.Sha256Hex(old)==plan.OrigFiles[idx] && CascHash.Sha256Hex(patched)==plan.NewFiles[idx],error);
                delta.Compare(Convert.ToInt32(Path.GetFileName(idx).Substring(0,2),16),old,patched,idx);
            }
            delta.CheckVolumes(n=>P(VolPath(n)),int.Parse(Path.GetExtension(rel).Substring(1)));
        }catch(Exception ex){throw new InvalidOperationException(error,ex);}
        damaged.Add(rel,actual);
    }
    void QuarantineVolume(string rel,string actual){
        Idle();CheckNoDownloads();
        string from=P(rel),dest=P(BackupDir+"quarantine/"+Guid.NewGuid().ToString("N")+"/"+rel);
        Need(File.Exists(from) && CascHash.Sha256File(from)==actual,Foreign(rel));
        Directory.CreateDirectory(Path.GetDirectoryName(dest));
        File.Move(from,dest);
        try{
            Need(CascHash.Sha256File(dest)==actual && !File.Exists(from),Foreign(rel));
        }catch{
            if(!File.Exists(from) && File.Exists(dest))File.Move(dest,from);
            throw;
        }
        recoveryNote+="\r\n已隔离并保留异常中文分卷："+dest;
    }

    internal static string ErrorCategory(string message){
        var words=new[]{"KMT","shmem","备份","构建","索引","分卷","空间","下载","占用","游戏运行","权限","插件","贴图","事务","归属","暂存","回读","损坏","还原","缺失","校验","更新","隔离","分段头","槽位","重复","偏移","锁定","简中","语言","登录","脚本","字体","数据表","ROOT","TVFS","zhCN","enUS","目录","不完整","冲突","范围","活动记录"};
        var hits=System.Text.RegularExpressions.Regex.Matches(message??"", @"(?i)\.build\.info|data\.[0-9]{3,4}\b|[a-f0-9]{10}\.idx\b");
        return String.Join(" ",words.Where(x=>(message??"").Contains(x)).Concat(hits.Cast<System.Text.RegularExpressions.Match>().Select(x=>x.Value)).Distinct().Take(12));
    }
    internal void ExportDiagnostic(string destination,string failure){
        string path=Path.GetFullPath(destination);
        Need(path.EndsWith(".txt",StringComparison.OrdinalIgnoreCase) &&
             path.Length>3 && path[1]==':' && path.IndexOf(':',2)<0 &&
             new DriveInfo(path.Substring(0,3)).DriveType==DriveType.Fixed &&
             !path.StartsWith(Root+"\\",StringComparison.OrdinalIgnoreCase),"请另存为游戏目录以外的本地文本文件。");
        CheckTree(path);
        FollowInstalled=true;
        var log=new StringBuilder("OctoCN 5.7.1 "+Map.CodeHash.Substring(0,12)+" | 本地诊断 "+DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")+"\r\n");
        log.AppendLine("不读取聊天、账号、游戏日志或存档。此报告仅供排查，不替代完整校验。");
        log.AppendLine("【本次会话记录】");
        log.AppendLine(String.IsNullOrEmpty(failure)?"未留存操作记录":failure);
        log.AppendLine("【导出时重新检查】");
        Section(log,"状态",()=>log.AppendLine("状态 "+EntryForWindow(true)+" "+ErrorCategory(Finding)));
        SurveyClient(log);
        Section(log,"事务",()=>{
            if(HasSwitch)log.AppendLine(SwitchToEnglish()?"升级中断，继续英文还原":"升级中断，待恢复中文");
            string history=HistorySummary();
            if(history!="")log.AppendLine(history);
            foreach(var dir in Recoverable){
                foreach(string marker in new[]{"active.txt","pending.txt"})
                    if(File.Exists(P(dir+"/"+marker)))log.AppendLine(dir+"/"+marker);
            }
        });
        Section(log,"补丁与备份",()=>{
            if(Installed && !HasPending && ReadState()=="installed"){
                var plan=LoadPlan();
                log.AppendLine("官方分卷记录 "+plan.Volumes.Count+"  同代索引 "+plan.SameIndex+
                    "，主分支记录 "+plan.Checks.Count+"，兼容分支记录 "+plan.EnglishChecks.Count);
                foreach(var kv in plan.OrigFiles){
                    string f=P(BackupDir+kv.Key);
                    if(!File.Exists(f) || CascHash.Sha256File(f)!=kv.Value)log.AppendLine("备份缺失或变化 "+ErrorCategory(kv.Key));
                }
                log.AppendLine("构建 "+LiveOwner(plan));
                foreach(var kv in plan.NewFiles){
                    string digest=File.Exists(P(kv.Key))?CheckedHash(kv.Key):"missing";
                    string old;
                    string state=digest==kv.Value?"中文匹配":digest=="missing"?"缺失":
                        plan.OrigFiles.TryGetValue(kv.Key,out old)&&old==digest?"原版匹配":
                        damaged.ContainsKey(kv.Key)?"可隔离":kv.Key==Build?"见构建判断":"变化";
                    log.AppendLine((ErrorCategory(kv.Key)==""?"配置":ErrorCategory(kv.Key))+" "+state);
                }
            }
        });
        log.AppendLine("【建议】");
        if((failure??"").Contains("索引分段头引用"))
            log.AppendLine("故障时索引引用不全。请对照同卷实体头和各代索引，不能据此判定分卷文件丢失。");
        log.AppendLine("如正在下载或有占用，请等更新结束并退出游戏和启动器后复查。若索引或实体仍异常，请保留备份和报告，勿手动删除或拼接分卷。");
        using(var stream=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))
        using(var writer=new StreamWriter(stream,new UTF8Encoding(true)))writer.Write(log.ToString());
    }
}
