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
    string LastEnvironment(){
        string last=P(Store+"/last.txt");
        if(!File.Exists(last))return "";
        var id=File.ReadAllText(last).Trim();
        if(!Regex.IsMatch(id,@"^[a-f0-9]{32}\z"))return "";
        var file=P(Store+"/backups/"+id+"/"+EnvironmentFile);
        return File.Exists(file)?File.ReadAllText(file):"";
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
        string snapshot=componentSnapshot+"build="+store.BuildKey+"\nversion="+store.Version.Replace("\n","").Replace("\r","")+
            "\nroot="+Encoding.ASCII.GetString(mp.OrigRoot,0,4)+"/"+BitConverter.ToInt32(mp.OrigRoot,8)+
            "\ntvfs="+CascHash.Hex(mp.OrigVfsRoot.Take(8).ToArray())+"/"+CascHash.Hex(mp.OrigVfs9.Take(8).ToArray())+
            "\nencoding="+CascHash.Hex(mp.OrigEncoding.Take(5).ToArray())+
            "\nvolumes="+entries.Length+"\nmaxVolume="+store.MaxArchiveNumber+"\n";
        for(int b=0;b<16;b++)
            snapshot+="idx"+b+"="+store.ActiveIdxGenerations[b]+" "+CascHash.Hex(store.ActiveIdxBytes[b].Skip(12).Take(4).ToArray())+" "+CascHash.Sha256Hex(store.ActiveIdxBytes[b])+"\n";
        Atomic(BackupDir+EnvironmentFile,Encoding.UTF8.GetBytes(snapshot),false);
    }

    // One receipt per lost installation. Never count a check, a failed attempt,
    // an ordinary user restore, or a migration to a different build key.
    string ResetDir(string key){
        Need(key!=null && Regex.IsMatch(key,@"^[a-f0-9]{32}\z"),"原版构建标识缺失，无法判定重装风险。");
        return Store+"/resets/"+key+"/";
    }
    int ResetCount(string key){
        try {
            var files=new[]{ResetDir(key),V5510+"/resets/"+key+"/",V559+"/resets/"+key+"/",V558+"/resets/"+key+"/",V557+"/resets/"+key+"/"}.Where(d=>Directory.Exists(P(d))).SelectMany(d=>Directory.GetFiles(P(d),"*.txt"));
            return files.Count(f=>Regex.IsMatch(Path.GetFileName(f),@"^[a-f0-9]{32}\.txt\z"));
        }catch(DirectoryNotFoundException){return 0;}
    }
    public bool RetryPaused(){
        return (Directory.Exists(P(Store+"/resets")) || Directory.Exists(P(V5510+"/resets")) || Directory.Exists(P(V559+"/resets")) || Directory.Exists(P(V558+"/resets")) || Directory.Exists(P(V557+"/resets"))) && File.Exists(P(Build)) && ResetCount(CascStoreReader.ActiveBuildKey(Root))>=2;
    }
    const string Paused="同一构建已两次失去中文，暂停原生重装，避免反复下载。请使用「仅装提示」或等待新的官方资源构建。";
    void AllowNative(string key){
        int n=ResetCount(key);
        Need(n<2,Paused);
        if(n==1)riskNote+="同构建已失效一次，本次为最后一次原生重试。\r\n";
    }
    string LostFiles(TransactionPlan plan){
        if((storeDir!=Store && storeDir!=V5510 && storeDir!=V559 && storeDir!=V558) || HasPending || !plan.SameIndex || plan.BaseKey==null || MetadataOnlyTest)return "";
        var lost=new List<string>();
        foreach(var item in plan.NewFiles){
            var path=P(item.Key);
            if(!File.Exists(path)){lost.Add("missing "+item.Key);continue;}
            string original;
            if(plan.OrigFiles.TryGetValue(item.Key,out original) && original!=item.Value &&
                CascHash.Sha256File(path)==original)lost.Add("original "+item.Key);
        }
        return String.Join("\n",lost);
    }
    string RecordLoss(TransactionPlan plan,string evidence){
        if(evidence=="" || (storeDir!=Store && storeDir!=V5510 && storeDir!=V559 && storeDir!=V558) || HasPending || MetadataOnlyTest)return "";
        var rel=ResetDir(plan.BaseKey)+transaction+".txt";
        if(!File.Exists(P(rel)))Atomic(rel,Encoding.UTF8.GetBytes(DateTime.UtcNow.ToString("o")+"\n"+evidence+"\n"+Components()),false);
        return ResetCount(plan.BaseKey)>=2 ? "\r\n"+Paused : "\r\n同构建首次失效，可再尝试一次原生安装。";
    }
    void CheckLoss(bool changed){
        if(!Installed || ReadState()!="installed")return;
        var plan=LoadPlan();
        // A newer build can reuse every file name. Leave it to InspectUpdatedBase.
        if(changed && CascHash.Sha256File(P(Build))!=plan.OrigFiles[Build])return;
        string reason=LostFiles(plan);
        if(reason=="")return;
        int n=ResetCount(plan.BaseKey)+(File.Exists(P(ResetDir(plan.BaseKey)+transaction+".txt"))?0:1);
        throw new InvalidOperationException("检测到同构建中文失效（"+reason.Split('\n')[0]+"）。请先点「还原英文」清理本次记录。"+
            (n>=2?Paused:"首次失效，可再重装一次。"));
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
            IndexV7.Validate(bytes,Convert.ToInt32(Path.GetFileName(rel).Substring(0,2),16),rel);
            Inventory(bytes,ends);
        }
        Need(ends.Count>0 && ends.Count==plan.Volumes.Count && ends.Keys.All(v=>plan.Volumes.ContainsKey(VolPath(v))),
            "原版分卷记录与备份索引不一致。请保留当前记录。");
        ValidateVolumes(ends);
    }
    void CheckStage(TransactionPlan plan){
        foreach(var item in plan.NewFiles)
            Need(CascHash.Sha256File(P(StageDir+item.Key))==item.Value,"暂存文件已变化："+item.Key);
        var ends=new Dictionary<int,long>();
        foreach(string rel in plan.NewFiles.Keys.Where(IsIndex))Inventory(File.ReadAllBytes(P(StageDir+rel)),ends);
        foreach(var entry in ends){
            string rel=VolPath(entry.Key);
            bool added=plan.NewFiles.ContainsKey(rel);
            Need(added || plan.Volumes.ContainsKey(rel),"暂存索引引用未验证的分卷："+rel);
            Need(new FileInfo(P((added?StageDir:"")+rel)).Length>=entry.Value,"暂存分卷长度异常："+rel);
        }
    }
}
