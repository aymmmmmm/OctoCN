using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

internal sealed partial class Installer {
    // These observations describe files, not what a running launcher enforces.
    const string EnvironmentFile="environment.txt";
    string componentSnapshot, riskNote, checkedBuildHash;
    static string Component(string path) {
        try {
            CheckTree(path);
            if(!File.Exists(path)) return "unknown";
            using(var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,131072,FileOptions.SequentialScan)){
                string version="-";
                if(path.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)){
                    try {
                        var v=FileVersionInfo.GetVersionInfo(path);
                        version=String.Join(".",v.FileMajorPart,v.FileMinorPart,v.FileBuildPart,v.FilePrivatePart);
                    } catch(IOException){} catch(System.ComponentModel.Win32Exception){} catch(ArgumentException){}
                }
                return version+" "+Digest(f);
            }
        } catch(IOException){return "unreadable";}
          catch(UnauthorizedAccessException){return "unreadable";}
          catch(InvalidOperationException){return "unreadable";}
    }
    string Components(){
        string folder=Root;
#if !TEST
        if(!File.Exists(Path.Combine(folder,"OctoLauncher.exe"))){
            var local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if(Path.IsPathRooted(local))folder=Path.Combine(local,"Programs","OctoLauncher");
        }
#endif
        return "OctoLauncher="+Component(Path.Combine(folder,"OctoLauncher.exe"))+
            "\napp.asar="+Component(Path.Combine(folder,"resources","app.asar"))+
            "\nsvptr="+Component(Path.Combine(Root,"_piece","svptr-install.exe"))+"\n";
    }
    // Only auxiliary files qualify. Path validation, disk and integrity errors must propagate.
    static bool HistoryAccessError(Exception ex){
        return ex is UnauthorizedAccessException || (ex is IOException &&
               (ex.HResult==unchecked((int)0x80070020) || ex.HResult==unchecked((int)0x80070021)));
    }
    string ReadHistoryText(string path){
        if(!File.Exists(path))return "";
        try{return File.ReadAllText(path);}
        catch(Exception ex){
            if(!HistoryAccessError(ex) && !(ex is FileNotFoundException) && !(ex is DirectoryNotFoundException))throw;
            CheckTree(path);
            riskNote+="上次环境记录暂不可读，已跳过历史对比。\r\n";
            return "";
        }
    }
    bool WriteHistory(string rel,byte[] data){
        string path=P(rel);
        try{Atomic(rel,data,false);return true;}
        catch(Exception ex){
            if(!HistoryAccessError(ex))throw;
            CheckTree(path);
            if(File.Exists(path) || Directory.Exists(path))throw;
            return false;
        }
    }
    string LastEnvironment(){
        var id=ReadHistoryText(P(Store+"/last.txt")).Trim();
        if(!Regex.IsMatch(id,@"^[a-f0-9]{32}\z"))return "";
        return ReadHistoryText(P(Store+"/backups/"+id+"/"+EnvironmentFile));
    }
    void ObserveComponents(){
        componentSnapshot=Components();
        var previous=LastEnvironment();
        var changed=new List<string>();
        var missing=new List<string>();
        var old=previous.Split('\n');
        foreach(string line in componentSnapshot.Split(new[]{'\n'},StringSplitOptions.RemoveEmptyEntries)){
            var name=line.Split('=')[0];
            if(line.EndsWith("=unknown") || line.EndsWith("=unreadable"))missing.Add(name);
            if(previous!="" && !old.Contains(line))changed.Add(name);
        }
        if(changed.Count>0)riskNote+="组件指纹变化（"+String.Join("、",changed)+"），启动器校验策略待确认。\r\n";
        if(missing.Count>0)riskNote+="未能核对 "+String.Join("、",missing)+"，启动器兼容性未知。\r\n";
    }
    void StableComponents(){
        Need(componentSnapshot==Components(),"准备期间启动器组件发生变化，已停止。请完成官方更新再检查。");
    }
    void SaveEnvironment(CascStoreReader store,DynamicMergePlan mp,List<string> lines){
        var entries=lines.Where(l=>l.StartsWith("VOLUME|")).ToArray();
        string snapshot=componentSnapshot+"locale="+Scope(official,target)+"\n"+"build="+store.BuildKey+"\nversion="+store.Version.Replace("\n","").Replace("\r","")+
            "\nroot="+Encoding.ASCII.GetString(mp.OrigRoot,0,4)+"/"+BitConverter.ToInt32(mp.OrigRoot,8)+
            "\ntvfs="+CascHash.Hex(mp.OrigVfsRoot.Take(8).ToArray())+"/"+CascHash.Hex(mp.OrigLanguage.Take(8).ToArray())+
            "\nencoding="+CascHash.Hex(mp.OrigEncoding.Take(5).ToArray())+
            "\nvolumes="+entries.Length+"\nmaxVolume="+store.MaxArchiveNumber+"\n";
        for(int b=0;b<16;b++)
            snapshot+="idx"+b+"="+store.ActiveIdxGenerations[b]+" "+CascHash.Hex(store.ActiveIdxBytes[b].Skip(12).Take(4).ToArray())+" "+CascHash.Sha256Hex(store.ActiveIdxBytes[b])+"\n";
        if(!WriteHistory(BackupDir+EnvironmentFile,Encoding.UTF8.GetBytes(snapshot)))
            riskNote+="本次环境摘要未保存，下次可能无法比较组件变化。\r\n";
    }

    // One receipt per lost installation. Never count a check, a failed attempt,
    // an ordinary user restore, or a migration to a different build key.
    string ResetDir(string key){
        Need(key!=null && Regex.IsMatch(key,@"^[a-f0-9]{32}\z"),"原版构建标识缺失，无法判定重装风险。");
        return Store+"/resets/"+key+"/";
    }
    int ResetCount(string key){
        var dirs=new[]{ResetDir(key),V5511+"/resets/"+key+"/",V5510+"/resets/"+key+"/",V559+"/resets/"+key+"/",V558+"/resets/"+key+"/",V557+"/resets/"+key+"/"}.Select(P).ToArray();
        int count=0;
        foreach(string dir in dirs){
            try{
                count+=Directory.GetFiles(dir,"*.txt").Count(f=>Regex.IsMatch(Path.GetFileName(f),@"^[a-f0-9]{32}\.txt\z"));
            }catch(DirectoryNotFoundException){continue;}
             catch(Exception ex){
                if(!HistoryAccessError(ex))throw;
                return -1; // Unknown must not bypass the retry prompt.
            }
        }
        return count;
    }
    internal Func<string,bool> ConfirmRetry;
    const string RetryAdvice="同一构建的中文曾多次失效。检查通过后可手动确认重装，启动器可能再次下载原版文件。";
    const string UnknownLosses="无法核实历史失效次数，启动器可能再次下载原版文件。";
    void NoteHistory(string key){
        int n=ResetCount(key);
        if(n<0)riskNote+=UnknownLosses+"\r\n";
        else if(n>0)riskNote+=(n>=2?RetryAdvice:"同一构建的中文曾失效一次，可继续安装。")+"\r\n";
    }
    string approvedBuild;
    int approvedLosses;
    void ConfirmHistory(string key){
        int n=ResetCount(key);
        if(approvedBuild==key && approvedLosses==n){
            approvedBuild=null;return;
        }
        AskRetry(n);
    }
    void AskRetry(int n){
        if(n>=0 && n<2)return;
        string question=(n<0?UnknownLosses:"当前构建有 "+n+" 次中文失效记录。启动器可能再次下载原版文件，导致中文失效。")+"\n\n"+
            "是否继续本次安装？选「否」将保留当前文件。若反复下载，请暂停重装并保留报告。";
        if(ConfirmRetry==null || !ConfirmRetry(question))
            throw new OperationCanceledException("本次重装未确认，未写入汉化文件。");
    }
    void ConfirmBeforeRetiring(TransactionPlan plan,bool losing){
        int count=ResetCount(plan.BaseKey);
        if(count>=0 && losing && !File.Exists(P(ResetDir(plan.BaseKey)+transaction+".txt")))count++;
        if(count>=0 && count<2)return;
        AskRetry(count);
        approvedBuild=plan.BaseKey;
        approvedLosses=count;
    }
    string LostFiles(TransactionPlan plan){
        if((storeDir!=Store && storeDir!=V5511 && storeDir!=V5510 && storeDir!=V559 && storeDir!=V558) || HasPending || !plan.SameIndex || plan.BaseKey==null || MetadataOnlyTest)return "";
        var lost=new List<string>();
        foreach(var item in plan.NewFiles){
            var path=P(item.Key);
            if(!File.Exists(path)){lost.Add("missing "+item.Key);continue;}
            if(item.Key==Build){
                if(LiveOwner(plan)==BuildOwner.Original)lost.Add("original "+Build);
                continue;
            }
            if(damaged.ContainsKey(item.Key)){lost.Add("damaged "+item.Key);continue;}
            string original;
            if(plan.OrigFiles.TryGetValue(item.Key,out original) && original!=item.Value &&
                CascHash.Sha256File(path)==original)lost.Add("original "+item.Key);
        }
        return String.Join("\n",lost);
    }
    string RecordLoss(TransactionPlan plan,string evidence){
        if(evidence=="" || (storeDir!=Store && storeDir!=V5511 && storeDir!=V5510 && storeDir!=V559 && storeDir!=V558) || HasPending || MetadataOnlyTest)return "";
        var rel=ResetDir(plan.BaseKey)+transaction+".txt";
        if(!File.Exists(P(rel)) && !WriteHistory(rel,Encoding.UTF8.GetBytes(DateTime.UtcNow.ToString("o")+"\n"+evidence+"\n"+Components())))
            return "\r\n未能记录本次中文失效，重装前请留意官方更新。";
        int count=ResetCount(plan.BaseKey);
        return "\r\n"+(count<1?UnknownLosses:count>=2?RetryAdvice:"同构建首次失效，可重新安装中文。");
    }
    void CheckLoss(bool changed){
        if(!Installed || ReadState()!="installed")return;
        var plan=LoadPlan();
        // A newer build can reuse every file name. Leave it to InspectUpdatedBase.
        if(changed && LiveOwner(plan)!=BuildOwner.Original)return;
        string reason=LostFiles(plan);
        if(reason=="")return;
        int n=ResetCount(plan.BaseKey);
        if(n>=0 && !File.Exists(P(ResetDir(plan.BaseKey)+transaction+".txt")))n++;
        RequireRestore("检测到同构建中文失效（"+reason.Split('\n')[0]+"）。请通过「修复中文」核对并重新合入。"+
            (n<0?UnknownLosses:n>=2?RetryAdvice:"核对通过后可重新安装中文。"));
    }
    // Fast active check of rollback inputs. Restore still verifies every volume digest.
    void CheckRecoveryInputs(TransactionPlan plan){
        if(MetadataOnlyTest || !plan.SameIndex || plan.BaseKey==null)return;
        string path=P(ConfigPath(plan.BaseKey));
        Need(File.Exists(path) && CascHash.Hex(CascHash.Md5(File.ReadAllBytes(path)))==plan.BaseKey,
            "原版构建配置缺失或已变化，暂不能安全还原。请先完成官方校验。");
        var ends=new Dictionary<int,long>();
        foreach(string rel in plan.OrigFiles.Keys.Where(IsIndex)){
            var bytes=File.ReadAllBytes(P(BackupDir+rel));
            IndexV7.Validate(bytes,Convert.ToInt32(Path.GetFileName(rel).Substring(0,2),16),rel,false);
            Inventory(bytes,ends);
        }
        Need(ends.Count>0 && ends.Count==plan.Volumes.Count && ends.Keys.All(v=>plan.Volumes.ContainsKey(VolPath(v))),
            "原版分卷记录与备份索引不一致。请保留当前记录。");
        ValidateVolumes(ends);
    }
    void CheckGenerations(TransactionPlan plan){
        var current=plan.OrigFiles.Keys.Where(IsIndex).ToDictionary(k=>Path.GetFileName(k).Substring(0,2),
            k=>Convert.ToUInt32(Path.GetFileName(k).Substring(2,8),16),StringComparer.OrdinalIgnoreCase);
        Need(current.Count==16,"原始分桶不完整。");
        foreach(string path in Directory.GetFiles(P("Data/data"),"*.idx")){
            string name=Path.GetFileName(path);
            uint gen;
            Need(IsIndex("Data/data/"+name) && current.TryGetValue(name.Substring(0,2),out gen)
                && Convert.ToUInt32(name.Substring(2,8),16)<=gen,"发现新的索引代号或未知索引，停止切换："+name);
        }
    }
    void CheckStage(TransactionPlan plan){
        foreach(var item in plan.NewFiles)
            Need(CascHash.Sha256File(P(StageDir+item.Key))==item.Value,"暂存文件已变化："+item.Key);
        var ends=new Dictionary<int,long>();
        var delta=new IndexDelta(plan.NewFiles.Keys.Where(IsVolume).Select(k=>int.Parse(Path.GetExtension(k).Substring(1))));
        foreach(string rel in plan.NewFiles.Keys.Where(IsIndex)){
            Need(plan.OrigFiles.ContainsKey(rel),"暂存索引代号与原始版本不一致。");
            var old=File.ReadAllBytes(P(BackupDir+rel));
            var next=File.ReadAllBytes(P(StageDir+rel));
            delta.Compare(Convert.ToInt32(Path.GetFileName(rel).Substring(0,2),16),old,next,rel);
            Inventory(next,ends);
        }
        delta.CheckVolumes(n=>P(StageDir+VolPath(n)));
        // The exact new volumes are known. Check rollback before retiring a working install.
        GuardRestoreIndexes(plan,true);
        foreach(var entry in ends){
            string rel=VolPath(entry.Key);
            bool added=plan.NewFiles.ContainsKey(rel);
            Need(added || plan.Volumes.ContainsKey(rel),"暂存索引引用未验证的分卷："+rel);
            Need(new FileInfo(P((added?StageDir:"")+rel)).Length>=entry.Value,"暂存分卷长度异常："+rel);
        }
    }
}

// The candidate and its digest are produced together. Independently prove
// that it is an additive merge, then account for every byte of each new volume.
internal sealed class IndexDelta {
    readonly Dictionary<int,SortedDictionary<int,byte[]>> added=new Dictionary<int,SortedDictionary<int,byte[]>>();
    int seen;
    internal IndexDelta(IEnumerable<int> volumes){
        foreach(int v in volumes)added.Add(v,new SortedDictionary<int,byte[]>());
        if(added.Count==0)throw new InvalidDataException("暂存分卷为空。");
    }
    internal void Compare(int b,byte[] src,byte[] dst,string name){
        string err=Path.GetFileName(name)+" 暂存索引不符合只增不改要求：";
        if(b<0 || b>=16 || (seen & (1<<b))!=0) throw new InvalidDataException(err+"分桶重复或越界。");
        bool mode=IndexV7.Validate(src,b,name);
        int n=BitConverter.ToInt32(src,32);
        if(IndexV7.Validate(dst,b,name)!=mode || dst.Length!=src.Length || CascHash.CompareBytes(src,0,dst,0,32)!=0)
            throw new InvalidDataException(err+"头部、长度或校验模式变化。");
        int m=BitConverter.ToInt32(dst,32);
        if(Kmt.HasUpdates(src,n) || Kmt.HasUpdates(dst,m))throw new InvalidDataException(err+"KMT 尾区非空。");
        int p=40;
        for(int q=40;q<40+m;q+=18){
            int cmp=p<40+n ? CascHash.CompareBytes(src,p,dst,q,9) : 1;
            if(cmp==0 && CascHash.CompareBytes(src,p,dst,q,18)==0){p+=18;continue;}
            if(cmp<=0 || (q>40 && CascHash.CompareBytes(dst,q-18,dst,q,9)==0))
                throw new InvalidDataException(err+"原始记录丢失、改变或新增键冲突。");
            long address=0;
            for(int k=9;k<14;k++)address=(address<<8)|dst[q+k];
            int vol=(int)(address>>30),pos=(int)(address&0x3fffffff),len=BitConverter.ToInt32(dst,q+14);
            SortedDictionary<int,byte[]> entries;
            if(!added.TryGetValue(vol,out entries) || entries.ContainsKey(pos) ||
                (len==30 ? pos!=30*b : pos<480) || (long)pos+len>(1L<<30))
                throw new InvalidDataException(err+"新增指向错误或重叠的分卷位置。");
            entries.Add(pos,CascHash.Slice(dst,q,18));
        }
        if(p!=40+n)throw new InvalidDataException(err+"缺失原始记录。");
        seen|=1<<b;
    }
    internal int Count(){
        if(seen!=65535)throw new InvalidDataException("缺少索引桶。");
        int count=0;
        foreach(var v in added){
            long end=0;
            foreach(var item in v.Value){
                if(end!=item.Key)throw new InvalidDataException("新增分卷索引有断档或重叠：data."+v.Key);
                end+=BitConverter.ToInt32(item.Value,14);
                count++;
            }
            if(end<=480)throw new InvalidDataException("新增分卷缺少分段头或正文。");
        }
        return count;
    }
    internal void CheckVolumes(Func<int,string> path,int diagnosticVolume=-1){
        Count();
        foreach(var v in added){
            if(diagnosticVolume>=0 && v.Key!=diagnosticVolume)continue;
            using(var f=new BinaryReader(new FileStream(path(v.Key),FileMode.Open,FileAccess.Read,FileShare.Read))){
                long end=0;
                foreach(var item in v.Value){
                    int len=BitConverter.ToInt32(item.Value,14);
                    end=(long)item.Key+len;
                    f.BaseStream.Position=item.Key;
                    byte[] header=f.ReadBytes(30);
                    string error="暂存 data."+v.Key+" 偏移 "+item.Key+" 记录与索引不一致。";
                    if(header.Length!=30 || end>f.BaseStream.Length)throw new InvalidDataException(error);
                    byte[] key=CascHash.Slice(header,0,16);
                    Array.Reverse(key);
                    byte[] expected=CascHash.ArchiveHeader(key,len-30,((long)v.Key<<30)+item.Key,(ushort)(len==30?1:0));
                    if(CascHash.CompareBytes(item.Value,0,key,0,9)!=0 || !CascHash.BytesEqual(header,expected) ||
                        (len!=30 && (len<38 || f.ReadUInt32()!=0x45544c42)))throw new InvalidDataException(error);
                }
                if(diagnosticVolume<0 && end!=f.BaseStream.Length)throw new InvalidDataException("新增分卷存在未索引的数据：data."+v.Key);
            }
        }
    }
}
