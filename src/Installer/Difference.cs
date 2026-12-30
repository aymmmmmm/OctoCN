using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Text.RegularExpressions;

internal sealed partial class Installer {
    const string Snapshot="english-ids.bin";
    string PreviousSnapshot() {
        if(upgrade!=null && File.Exists(P(upgrade.OldDir+Snapshot))) return P(upgrade.OldDir+Snapshot);
        if(!File.Exists(P(Store+"/last.txt")))return null;
        var tag=File.ReadAllText(P(Store+"/last.txt")).Trim();
        if(!Regex.IsMatch(tag,"^[0-9a-f]{32}$"))return null;
        string file=P(Store+"/backups/"+tag+"/"+Snapshot);
        return File.Exists(file)?file:null;
    }
    string WriteDifferenceReport(CascStoreReader store,DynamicMergePlan mp,NativePayloadData data,int mapped,int quotaSkipped){
        var report=new StringBuilder();
        report.AppendLine("OctoCN 5.7.0 实验版资源差异");
        report.AppendLine("原版 "+official.Code+"，翻译参考 "+Reference.Code+"，目标 "+target.Code);
        report.AppendLine("当前版本 "+store.Version+"  "+store.BuildKey);
        report.AppendLine("基准为安装包参考数据。若有上次成功安装记录，另列英文分支文件变化。");
        report.AppendLine(TextOnly?"模式  文字和字体，原版贴图":"模式  文字和字体，匹配的可选贴图");
        report.AppendLine("字体模式 "+FontMode+"，插件简中兼容 "+(mp.PluginChinese?"已加入":"未加入"));
        report.AppendLine(FormatMergeSummary(store,mp));
        report.AppendLine("战网贴图实际挂载 "+mapped+" 个文件 ID。KMT 容量限制保留原图 "+quotaSkipped+" 个候选。");
        report.AppendLine("合入文本字段 "+mp.AppliedDb2Fields+"，因热更保留 "+mp.SkippedHotfixedDb2Fields+" 个字段。");
        report.AppendLine("资源缓存复用 "+ReusedAssets+" 项。数量按合入文件计算，不等同游戏内译文命中率。");
        var all=EnglishKeys(mp.OrigRoot,null);
        string path=P(BackupDir+Snapshot);
        FileStream snapshot=null;
        try{snapshot=new FileStream(path,FileMode.CreateNew,FileAccess.Write);}
        catch(Exception ex){
            if(!HistoryAccessError(ex))throw;
            CheckTree(path);
            if(File.Exists(path) || Directory.Exists(path))throw;
            riskNote+="未能创建英文对照快照，下次可能无法比较资源变化。\r\n";
        }
        if(snapshot!=null)using(var writer=new BinaryWriter(snapshot)){
            writer.Write(store.BuildKey);
            writer.Write(all.Count);
            foreach(var pair in all){writer.Write(pair.Key);writer.Write(pair.Value);}
        }
        foreach(var t in data.Db2Tables){
            byte[] ck;
            string status=!all.TryGetValue(t.Fid,out ck)?"缺失或已移除":
                CascHash.BytesEqual(ck,t.Base70938EnCKey)?"与基准相同":"内容已变";
            report.AppendLine("DB2\t"+t.Fid+"\t"+t.TableName+"\t"+status+"\t"+
                (mp.Opaque.Contains(t.Fid)?"原样中文封装，内部待验":mp.ChangedDb2AndAssets.ContainsKey(t.Fid)?"已合入":"保留原版"));
        }
        foreach(var u in data.UiScripts) {
            byte[] ck;
            report.AppendLine("Lua\t"+u.Fid+"\t"+(!all.TryGetValue(u.Fid,out ck)?"缺失":
                CascHash.BytesEqual(ck,u.Base70938CKey)?"与基准相同":"内容已变")+"\t"+
                (u.IsHost && mp.ProviderOnly?"仅基础词库":mp.SharedUi.ContainsKey(u.Fid)?"完整合入":"保留原版"));
        }
        report.AppendLine("保留原文的热更字段 "+mp.SkippedHotfixedDb2Fields);
        foreach(var note in mp.Notes)report.AppendLine(note);
        int start=report.Length;
        try{
        string prior=PreviousSnapshot();
        if(prior==null)report.AppendLine(snapshot==null?"未保存本次英文文件清单。":"首次建立英文文件清单，后续可比较新增和删除。");
        else {
            int removed=0,changed=0;
            using(var reader=new BinaryReader(File.OpenRead(prior))){
                report.AppendLine("上次构建 "+reader.ReadString());
                int count=reader.ReadInt32();
                Need(count>=0 && reader.BaseStream.Length-reader.BaseStream.Position==20L*count,"旧文件清单不完整。");
                for(int i=0;i<count;i++){
                    int id=reader.ReadInt32();byte[] key=reader.ReadBytes(16),now;
                    if(!all.TryGetValue(id,out now)){report.AppendLine("移除\t"+id);removed++;}
                    else if(!CascHash.BytesEqual(key,now)){report.AppendLine("变化\t"+id);changed++;}
                    all.Remove(id);
                }
            }
            report.AppendLine("英文分支新增 "+all.Count+"，移除 "+removed+"，变化 "+changed);
            // Classify new content only where the whole record is cheaply readable.
            // Larger/unknown assets are left intact and identified by ID.
            int identified=0;
            var keys=new HashSet<string>(all.Values.Select(CascHash.Hex));
            var enc=CascStoreReader.ParseEncodingCKeys(mp.OrigEncoding,keys);
            long budget=128*1024*1024;
            foreach(var pair in all.OrderBy(x=>x.Key)){
                string label="新增文件";
                List<byte[]> options;
                if(budget>0 && enc.TryGetValue(CascHash.Hex(pair.Value),out options)){
                    foreach(var ek in options){
                        IdxLocation loc;
                        if(!store.TryGetLocation(CascHash.Slice(ek,0,9),out loc)||loc.Size>Math.Min(budget,8*1024*1024))continue;
                        budget-=loc.Size;
                        try{
                            byte[] blob=store.ReadBlob(loc);
                            if(EstimateBlteRawSize(blob)>16*1024*1024)continue;
                            var bytes=BlteCodec.Decode(blob,ek,pair.Value);
                            if(bytes.Length>=4 && Encoding.ASCII.GetString(bytes,0,3)=="WDC"){
                                label="新增数据表 "+Encoding.ASCII.GetString(bytes,0,4);identified++;
                            }
                            break;
                        }catch(InvalidDataException){}catch(IOException){}
                    }
                }
                report.AppendLine(label+"\t"+pair.Key+"\t保留原版");
            }
            report.AppendLine("确认新增数据表 "+identified+"。未识别、加密、大文件和超出扫描预算的内容仅列文件 ID。");
        }
        }catch(Exception ex){
            if(!OptionalFailure(ex))throw;
            report.Length=start;
            report.AppendLine("历史对照不可用，已跳过本次增删比较。");
        }
        const string name="changes.txt";
        if(WriteHistory(BackupDir+name,new UTF8Encoding(false).GetBytes(report.ToString())))return P(BackupDir+name);
        riskNote+="差异报告暂时无法写入，已跳过报告输出。\r\n";
        return "";
    }
}
