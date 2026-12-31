using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Collections.Generic;

internal sealed partial class Installer {
    // Capture only stage names, IDs and counters here. The disk survey is export-only.
    string phase="入口与事务",firstAttempt="",resources="";
    internal string Observation="";
    void Phase(string name){phase=name;}
    internal string FailureInfo(string kind,Exception error){
        var cause=error.GetBaseException();
        string category=ErrorCategory(cause.Message);
        var line=DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")+" "+kind+" | "+phase+" | "+
            cause.GetType().Name+" 0x"+cause.HResult.ToString("X8");
        var slots=cause.Data["missingSlots"] as int[];
        if(slots!=null && cause.Data["volume"] is int){
            int n=(int)cause.Data["volume"];
            line+=" | data."+n.ToString("D3")+" 索引分段头引用 "+(16-slots.Length)+"/16，缺少槽位 "+String.Join(",",slots)+
                  (n==0?"，已读取首卷头":"，该卷实体头未查");
        }else if(category!="")line+=" | "+category;
        return line;
    }
    internal string DiagnosticSnapshot(string kind,Exception error){
        string current=error==null?Observation:FailureInfo(kind,error);
        if(error!=null && inspecting && Observation!="")current+="\r\n"+Observation;
        if(error==null && current=="" && resources!="")
            current=DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")+" "+kind+" 完成";
        if(firstAttempt!="" && firstAttempt!=current)current="原生尝试 "+firstAttempt+"\r\n"+(error==null?"兼容安装完成":current);
        return current+(resources==""?"":"\r\n候选统计 "+resources);
    }
    void RecordCandidate(DynamicMergePlan mp){
        resources=target.Code+" 数据表 "+(mp.ExactBaselineDb2Tables+mp.HotfixMergedDb2Tables+mp.UnchangedDonorDb2Tables)+
            "，保留封装 "+mp.Opaque.Count+"，附表 "+mp.Extra.Count+"，脚本 "+(mp.ExactBaselineUiScripts+mp.HotfixPatchedUiScripts)+
            "，跳过脚本 "+mp.SkippedUiScripts+"，提示规则 "+mp.DynamicTooltip+"，登录标签 "+mp.Login+
            "，字体抽样 "+mp.CoveredFonts+"/4，插件兼容 "+mp.PluginChinese;
#if DUAL_LOCALE || (TEST && OFFLINE_LAB)
        if(mp.RetiredTables.Count>0)resources+="，本期无引用表 ID "+String.Join(",",mp.RetiredTables.OrderBy(i=>i));
#endif
    }
    static void Section(StringBuilder log,string name,Action read){
        try{read();}
        catch(FileNotFoundException){log.AppendLine(name+" 文件不存在");}
        catch(UnauthorizedAccessException){log.AppendLine(name+" 没有读取权限");}
        catch(Exception ex){log.AppendLine(name+" 未完成 "+ex.GetType().Name+" 0x"+ex.HResult.ToString("X8")+" "+ErrorCategory(ex.Message));}
    }
    void SurveyClient(StringBuilder log){
        Section(log,"构建",()=>{
            log.AppendLine(".build.info SHA256 "+CascHash.Sha256File(P(Build)));
            using(var header=CascStoreReader.Header(Root)){
                string version=Regex.IsMatch(header.Version,@"\A[0-9.]{1,32}\z")?header.Version:"未识别";
                log.AppendLine("版本 "+version+"，构建键 "+header.BuildKey);
                log.AppendLine("构建文本语言 "+LanguageBranch.Read(header.Tags).Code);
            }
        });
        Section(log,"磁盘",()=>log.AppendLine("可用空间 "+(new DriveInfo(Path.GetPathRoot(Root)).AvailableFreeSpace>>20)+" MiB"));
        Section(log,"占用",()=>{Idle();CacheGuard.CheckLocks(P("Data/data"));log.AppendLine("未检测到客户端或 shmem 占用");});
        Section(log,"下载",()=>log.AppendLine(DownloadPending()?downloadReason:"未发现进行中的下载"));
        Section(log,"索引与分卷",()=>SurveyStorage(log));
    }
    // Keep full per-volume evidence even if the short summary is bounded.
    static string GapSummary(Dictionary<int,int> missing){
        var runs=new List<string>();
        var volumes=missing.Keys.OrderBy(n=>n).ToArray();
        for(int p=0;p<volumes.Length;p++){
            int first=volumes[p],mask=missing[first];
            while(p+1<volumes.Length && volumes[p+1]==volumes[p]+1 && missing[volumes[p+1]]==mask)p++;
            var slots=Enumerable.Range(0,16).Where(i=>(mask&(1<<i))!=0).ToArray();
            runs.Add("data."+first.ToString("D3")+(first==volumes[p]?"":"–"+volumes[p].ToString("D3"))+
                " 索引 "+(16-slots.Length)+"/16，缺槽 "+String.Join(",",slots));
        }
        return String.Join("。",runs.Take(4))+(runs.Count>4?"，另有 "+(runs.Count-4)+" 组":"");
    }
    // Duplicate/wrong-slot records never count toward the number of distinct slots.
    sealed class IndexEvidence {
        internal int[] Slots=new int[1024],Rows=new int[1024],Invalid=new int[1024];
        internal long[] End=new long[1024];
        internal int Last=-1,Buckets;
        internal void Add(byte[] b,int bucket,VolumeLayout layout){
            int size=BitConverter.ToInt32(b,32);
            Buckets++;
            for(int p=40;p<40+size;p+=18){
                long address=0;
                for(int k=p+9;k<p+14;k++)address=(address<<8)|b[k];
                int n=(int)(address>>30),pos=(int)(address&0x3fffffffL),len=BitConverter.ToInt32(b,p+14);
                Last=Math.Max(Last,n);
                End[n]=Math.Max(End[n],pos+(long)len);
                if(len!=30){
                    Rows[n]++;
                    if(pos<480 || pos+(long)len>0x40000000L)Invalid[n]++;
                }else if(pos!=30*bucket || (Slots[n]&(1<<bucket))!=0)Invalid[n]++;
                else{
                    Slots[n]|=1<<bucket;
                    if(layout!=null){
                        var key=layout.Key(n,bucket);
                        if((CascHash.Bucket(key)+1)%16!=bucket || CascHash.CompareBytes(b,p,key,0,9)!=0)Invalid[n]++;
                    }
                }
            }
        }
        internal string Summary(int n){
            var missing=Enumerable.Range(0,16).Where(i=>(Slots[n]&(1<<i))==0).ToArray();
            return (16-missing.Length)+"/16"+(missing.Length==0?"":(Buckets==16?" 缺槽 ":" 未见槽 ")+String.Join(",",missing))+
                (Invalid[n]==0?"":" 异常记录 "+Invalid[n]);
        }
    }
    static byte[] ReadPrefix(string file,int length,out long size){
        using(var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read))
        using(var reader=new BinaryReader(stream)){size=stream.Length;return reader.ReadBytes(length);}
    }
    void SurveyStorage(StringBuilder log){
        string dir=P("Data/data");
        var files=Directory.GetFiles(dir,"*.idx").Select(Path.GetFileName).ToList();
        int unknown=files.RemoveAll(f=>!IsIndex("Data/data/"+f) || Convert.ToInt32(f.Substring(0,2),16)>15);
        log.AppendLine("索引 "+files.Count+"，非标准文件 "+unknown+"。按 shmem 命中优先，否则选桶内最高代。");
        uint[] mem=null;
        Section(log,"shmem",()=>{
            string file=P("Data/data/shmem");
            if(!File.Exists(file)){log.AppendLine("未发现 shmem");return;}
            long size;
            var bytes=ReadPrefix(file,336,out size);
            log.AppendLine("shmem "+CacheGuard.Binding(bytes,Root)+"，字节 "+size);
            if(bytes.Length==336 && BitConverter.ToUInt32(bytes,0)==5)
                mem=Enumerable.Range(0,16).Select(i=>BitConverter.ToUInt32(bytes,272+i*4)).ToArray();
        });
        VolumeLayout layout=null;
        Section(log,"首卷头",()=>{
            long size;
            var first=ReadPrefix(P(VolPath(0)),480,out size);
            if(first.Length==480)layout=new VolumeLayout(first,0);
        });
        if(layout==null)log.AppendLine("无法推导分段键。仅统计槽位，未比对索引键及实体头。");
        int summaryAt=log.Length;
        var chosen=new IndexEvidence();
        var highest=new IndexEvidence();
        var available=new Dictionary<int,int>();
        var different=new List<string>();
        for(int b=0;b<16;b++){
            string id=b.ToString("x2");
            var candidates=files.Where(f=>f.StartsWith(id,StringComparison.OrdinalIgnoreCase)).OrderBy(f=>f,StringComparer.OrdinalIgnoreCase).ToArray();
            if(candidates.Length==0){log.AppendLine("桶 "+id+" 无索引");continue;}
            string wanted=mem==null?"-":mem[b].ToString("x8");
            string last=candidates.Last(),pick=candidates.FirstOrDefault(f=>String.Equals(f.Substring(2,8),wanted,StringComparison.OrdinalIgnoreCase))??last;
            if(pick!=last)different.Add(id);
            log.AppendLine("桶 "+id+" shmem "+wanted+" 选用 "+pick+" 最高 "+last);
            foreach(string item in candidates)Section(log,item,()=>{
                string path=P("Data/data/"+item);
                if(new FileInfo(path).Length>64L*1024*1024){log.AppendLine(item+" 超过诊断读取上限，未查");return;}
                byte[] bytes=File.ReadAllBytes(path);
                IndexV7.Validate(bytes,b,item,false);
                if(item==pick)chosen.Add(bytes,b,layout);
                if(item==last)highest.Add(bytes,b,layout);
                int body=BitConverter.ToInt32(bytes,32);
                var ends=new Dictionary<int,long>();Inventory(bytes,ends);
                int slots=Kmt.Slots(bytes.Length,body);
                bool dynamic=Kmt.HasUpdates(bytes,body);
                if(item==pick)available.Add(b,slots);
                log.AppendLine(item+" 最高引用卷 "+ends.Keys.Max()+"，KMT 余槽 "+slots+
                    (dynamic?"，更新区非零，引用范围待核实":"，更新区全零")+
                    (Kmt.Tail(bytes.Length,body)<Kmt.Reserve?"，结构可读，写入预留不足":slots==0?"，无新增标记空间":""));
            });
        }
        log.AppendLine("可解析桶 选用 "+chosen.Buckets+"/16，最高代 "+highest.Buckets+"/16。桶不齐时统计仅为下限。");
        int top=Math.Max(chosen.Last,highest.Last),odd=0,issues=0;
        var volumes=new SortedSet<int>(Enumerable.Range(0,top+1));
        foreach(var file in Directory.GetFiles(dir,"data.*")){
            string name=Path.GetFileName(file);
            int number;
            if(!IsVolume("Data/data/"+name) || !Int32.TryParse(name.Substring(5),out number) ||
               number>1023 || number.ToString("D3")!=name.Substring(5)){odd++;continue;}
            volumes.Add(number);
        }
        if(odd!=0)log.AppendLine("非标准分卷文件数 "+odd);
        log.AppendLine("分段统计按槽位计数，键异常单列。实体头按首卷推导，仅核对前 480 字节。");
        var findings=new StringBuilder();
        if(different.Count>0)findings.AppendLine("选用与最高代不同的桶 "+String.Join(",",different)+"。未切换索引。");
        if(available.Count==16)
            findings.AppendLine("按静态索引计算，余槽最少的两桶 "+String.Join("、",available.OrderBy(x=>x.Value)
                .ThenBy(x=>x.Key).Take(2).Select(x=>x.Key.ToString("x2")+" 余 "+x.Value))+
                "。每新增一卷各桶占一槽，导出未计算实际需求。");
        var gaps=new Dictionary<int,int>();
        foreach(int n in volumes){
            string name="data."+n.ToString("D3");
            log.Append(name+" 选用 "+chosen.Summary(n)+"，最高代 "+highest.Summary(n)+"，普通记录 "+chosen.Rows[n]+"，");
            string physical="实体不可读";
            bool complete=false;
            Section(log,"实体",()=>{
                long size;
                byte[] bytes;
                try{bytes=ReadPrefix(P(VolPath(n)),480,out size);}
                catch(FileNotFoundException){physical="实体文件不存在";log.AppendLine(physical);return;}
                catch(UnauthorizedAccessException){physical="无权读取实体";log.AppendLine(physical);return;}
                if(bytes.Length<480){physical="实体头不足 480 字节";log.AppendLine(physical+"，实测 "+size);return;}
                int matched=0;
                if(layout!=null)for(int i=0;i<16;i++){
                    var header=CascHash.ArchiveHeader(layout.Key(n,i),0,((long)n<<30)+30*i,1);
                    if(CascHash.CompareBytes(bytes,i*30,header,0,30)==0)matched++;
                }
                complete=matched==16 && size>=chosen.End[n];
                physical="实体头 "+(layout==null?"首卷不可用，未比对":matched+"/16")+
                    (size<chosen.End[n]?"，短于选用索引引用范围":"");
                log.AppendLine("实体 "+size+" 字节，"+physical);
            });
            if(complete && chosen.Invalid[n]==0 && chosen.Buckets==16 && chosen.Rows[n]>0 &&
               chosen.Slots[n]!=0 && chosen.Slots[n]!=65535)gaps.Add(n,65535^chosen.Slots[n]);
            if(complete && chosen.Slots[n]==65535 && chosen.Invalid[n]==0)continue;
            if(++issues>5)continue;
            string where=n>chosen.Last?"选用索引未引用":"选用索引 "+chosen.Summary(n);
            findings.AppendLine(name+" "+where+"，"+physical);
            if(chosen.Buckets==16 && chosen.Slots[n]!=65535 && highest.Slots[n]==65535 && highest.Invalid[n]==0)
                findings.AppendLine("最高代槽位齐全，选用代不齐。请核对 shmem 与索引代号，勿自行换代。");
        }
        if(gaps.Count>0)findings.Insert(0,GapSummary(gaps)+"。对应实体头匹配，普通记录范围未越界，正文及写入兼容性未验证。\r\n");
        if(issues>5)findings.AppendLine("另有 "+(issues-5)+" 个分卷需核对，见下方明细。");
        if(chosen.Buckets!=16)findings.Insert(0,"选用索引未全部读通，不能据此断定缺槽。\r\n");
        if(findings.Length!=0)log.Insert(summaryAt,"【导出时索引摘要】\r\n"+findings+"【索引与分卷明细】\r\n");
    }
}
