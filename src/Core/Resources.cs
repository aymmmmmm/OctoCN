using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;

internal sealed partial class Installer {
    // Entries without an English source key never participate in texture binding.
    static Dictionary<int,byte[]> KnownTextures(NativePayloadData data) {
        var result=new Dictionary<int,byte[]>();
        foreach(var asset in data.DonorAssets)foreach(var slot in asset.Fids){
            if(slot.Mode==0 || slot.EnCKey==null)continue;
            byte[] prior;
            if(result.TryGetValue(slot.Fid,out prior) && (prior==null || !CascHash.BytesEqual(prior,slot.EnCKey)))
                result[slot.Fid]=null;
            else result[slot.Fid]=slot.EnCKey;
        }
        return result;
    }
    static bool OriginalMatches(Dictionary<int,byte[]> known,int id,byte[] key) {
        byte[] baseline;
        return known.TryGetValue(id,out baseline) && baseline!=null && key!=null && CascHash.BytesEqual(baseline,key);
    }
    static Dictionary<int,byte[]> EnglishKeys(byte[] root,HashSet<int> filter) {
        return BranchKeys(root,filter,LanguageBranch.English);
    }
    static Dictionary<int,byte[]> BranchKeys(byte[] root,HashSet<int> filter,LanguageBranch branch,HashSet<int> privateIds=null) {
        var map=new Dictionary<int,byte[]>();
        RootBuilder.Groups(root,(p,n,width)=>{
            uint mask=BitConverter.ToUInt32(root,p+4);
            if((mask&branch.RootBit)==0)return;
            int fid=-1;
            for(int j=0;j<n;j++){
                int delta=BitConverter.ToInt32(root,p+17+4*j);
                if(delta<0 || (long)fid+delta+1>Int32.MaxValue)
                    throw new InvalidDataException("ROOT 文件编号顺序异常。");
                fid=(int)((long)fid+1+delta);
                if(privateIds!=null && root[p+16]==16 && filter!=null && !filter.Contains(fid))privateIds.Add(fid);
                if((filter==null || filter.Contains(fid) || privateIds!=null && privateIds.Contains(fid)) &&
                    (mask==branch.RootBit || !map.ContainsKey(fid)))
                    map[fid]=CascHash.Slice(root,p+17+4*n+16*j,16);
            }
        });
        return map;
    }
    static void ListResources(List<string> plan,DynamicMergePlan mp,NativePayloadData native) {
#if DUAL_LOCALE || (TEST && OFFLINE_LAB)
        plan.AddRange(mp.PreservedTables);
#endif
        var ids=new HashSet<int>(native.Db2Tables.Select(t=>t.Fid));
        foreach(var pair in mp.ChangedDb2AndAssets.Concat(mp.SharedUi)) {
            var r=pair.Value;
            string kind=ids.Contains(pair.Key)?"table":r.ExistingFont?"font":mp.SharedUi.ContainsKey(pair.Key)?"lua":"texture";
#if DUAL_LOCALE || (TEST && OFFLINE_LAB)
            if(mp.Stock.ContainsKey(pair.Key))kind=mp.Stock[pair.Key];
            if(mp.Opaque.Contains(pair.Key))kind="opaque";
            if(mp.Extra.Contains(pair.Key))kind="table";
            if(pair.Key==ComponentFile && mp.Extra.Count>0)kind="component";
#endif
            Need(r.RawSize>0 && r.BlobSize>0 && r.OldCKey!=null,"资源缺少原始引用或长度。");
            plan.Add(String.Join("|","RESOURCE",kind,pair.Key.ToString(),CascHash.Hex(r.CKey),CascHash.Hex(r.EKey),
                r.RawSize.ToString(),r.BlobSize.ToString(),CascHash.Hex(r.OldCKey)));
        }
    }
    static void VerifyResourceData(string kind,int fid,byte[] raw,LanguageBranch branch=null) {
        if(kind=="table") VerifyTable(raw,fid,branch);
#if DUAL_LOCALE || (TEST && OFFLINE_LAB)
        else if(kind=="model" || kind=="caption" || kind=="video")Need(branch==LanguageBranch.Chinese && StockKind(fid,raw)==kind,"原版语言资源格式变化 "+fid);
        else if(kind=="component")Need(branch==LanguageBranch.Chinese && fid==ComponentFile &&
            CascHash.Hex(CascHash.Md5(raw))=="1dc0c887499800ea69ffaa186808bcb8","组件说明不一致。");
#endif
        else if(kind=="texture") Need(IsTexture(raw),"贴图类型或长度错误 "+fid);
        else if(kind=="font") Need(FontProbe.Classify(raw)==1,"字体中文抽样失败 "+fid);
        else if(kind=="lua") {
            Need(raw.Length>0 && Array.IndexOf(raw,(byte)0)<0,"脚本为空或包含无效内容 "+fid);
            new UTF8Encoding(false,true).GetCharCount(raw);
        } else throw new InvalidDataException("未知资源类型");
    }
    static void VerifyBindings(CascStoreReader store, byte[] root, byte[] en, List<string> checks,LanguageBranch branch,List<string> nativeChecks=null,HashSet<string> verifiedBlobs=null) {
        var rows=new Dictionary<int,string[]>();
        var names=new Dictionary<string,int>(StringComparer.Ordinal);
        var wanted=new HashSet<string>();
        foreach(string line in checks){
            var f=line.Split('|');
            Need(f.Length==8 && f[3].Length==32 && f[4].Length==32,"资源回读清单异常。");
            int id=int.Parse(f[2]);
            rows.Add(id,f); names.Add(RootBuilder.VName(id,CascHash.FromHex(f[3])),id);wanted.Add(f[3]);
        }
        Need(rows.Count!=0,"资源回读清单为空。");
        var ids=new HashSet<int>(rows.Keys);
        var originalTables=new Dictionary<int,string>();
#if DUAL_LOCALE || (TEST && OFFLINE_LAB)
        // The 70938 enUS originals of both extra tables resolve through
        // Encoding without a language-tree entry. Follow the actual route.
        if(nativeChecks!=null){
            foreach(string line in nativeChecks){
                if(!line.StartsWith("RESOURCE|table|",StringComparison.Ordinal))continue;
                var f=line.Split('|');
                int id=int.Parse(f[2]);
                if(!ExtraTables.Contains(id))continue;
                originalTables.Add(id,f[7]);ids.Add(id);wanted.Add(f[7]);
            }
            Need(originalTables.Count==ExtraTables.Length,"兼容分支附表记录不完整。");
        }
#endif
        var keys=BranchKeys(root,ids,branch);
        var manifest=store.ReadManifest("encoding");
        var enc=CascStoreReader.ParseEncodingCKeys(manifest,wanted);
#if DUAL_LOCALE || (TEST && OFFLINE_LAB)
        foreach(var original in originalTables){
            byte[] key;
            Need(keys.TryGetValue(original.Key,out key) && CascHash.Hex(key)==original.Value,
                 "英文附表引用变化 "+original.Key);
            VerifyTable(ReferenceBytes(store,enc,key),original.Key,Reference);
        }
#endif
        var verify=new Dictionary<string,int>();
        foreach(var row in rows.Values)if(row[1]=="font")verify[row[4]]=int.Parse(row[6]);
        EncodingBuilder.VerifyEncoded(manifest,verify);
        Need(TvfsBuilder.SpecWidth(en)==2,"目标语言目录宽度不受支持。");
        var jobs=new List<Tuple<IdxLocation,int>>();
        TvfsBuilder.WalkTvfsAny(en,(name,p,c,a,b)=>{
            int id;
            if(!names.TryGetValue(name,out id))return;
            string[] f=rows[id]; byte[] actual;
            List<byte[]> choices;
            Need(keys.TryGetValue(id,out actual) && CascHash.Hex(actual)==f[3],"目标 ROOT 引用不一致 "+id);
            Need(enc.TryGetValue(f[3],out choices) && choices.Any(x=>CascHash.Hex(x)==f[4]),"编码引用不一致 "+id);
            if(f[1]=="font"){
                Need(choices.Count>0 && CascHash.Hex(choices[0])==f[4],"首选字体编码与目录不一致 "+id);
                Need(TvfsBuilder.SpecAt(en,c,2)=="b:{256K*=z}","字体压缩规格错误 "+id);
            }
            int raw=int.Parse(f[5]),packed=int.Parse(f[6]);
            Need(CascHash.ReadBE32(en,p+5)==raw && CascHash.ReadBE32(en,c+15)==raw && CascHash.ReadBE32(en,c+9)==packed &&
                CascHash.Hex(CascHash.Slice(en,c+19,16))==f[3] && CascHash.Hex(CascHash.Slice(en,c,9))==f[4].Substring(0,18),
                "虚拟路径长度或内容引用不一致 "+id);
            IdxLocation loc;
            Need(store.TryGetLocation(CascHash.Slice(en,c,9),out loc),"缺少索引 "+id);
            jobs.Add(Tuple.Create(loc,id));names.Remove(name);
        });
        Need(names.Count==0,"虚拟目录缺少 "+names.Count+" 项中文资源。");
        foreach(var job in jobs.OrderBy(x=>x.Item1.Volume).ThenBy(x=>x.Item1.Offset)){
            string[] f=rows[job.Item2];
            string reuse=null;
            if(verifiedBlobs!=null && (f[1]=="texture" || f[1]=="lua" || f[1]=="font")){
                var loc=job.Item1;
                reuse=String.Join("|",f[1],f[2],f[3],f[4],f[5],f[6],loc.Volume,loc.Offset,loc.Size);
                if(verifiedBlobs.Contains(reuse))continue;
            }
            byte[] blob=store.ReadBlob(job.Item1,int.Parse(f[6]));
#if DUAL_LOCALE || (TEST && OFFLINE_LAB)
            if(f[1]=="opaque"){
                Need(branch==LanguageBranch.Chinese,"非中文分支不得接受未解码表。");
                VerifyOpaque(job.Item2,f[3],f[4],int.Parse(f[5]),blob);
                continue;
            }
#endif
            var raw=BlteCodec.Decode(blob,CascHash.FromHex(f[4]),CascHash.FromHex(f[3]));
            if(f[1]=="font"){
                int count=(raw.Length+262143)/262144;
                Need(CascHash.ReadBE32(blob,4)==12+count*24 && blob[8]==15,"字体 BLTE 头异常。");
                int pos=12+count*24;
                for(int part=0;part<count;part++){
                    int entry=12+24*part;
                    Need(pos<blob.Length && blob[pos]=='Z' && CascHash.ReadBE32(blob,entry+4)==Math.Min(262144,raw.Length-part*262144),"字体 BLTE 分块与规格不符。");
                    pos=checked(pos+(int)CascHash.ReadBE32(blob,entry));
                }
                Need(pos==blob.Length,"字体 BLTE 边界不一致。");
            }
            Need(raw.Length==int.Parse(f[5]),"资源解码长度错误 "+job.Item2);
            VerifyResourceData(f[1],job.Item2,raw,branch);
            if(reuse!=null)verifiedBlobs.Add(reuse);
        }
    }

    static void CheckOriginalPaths(byte[] original,byte[] updated,HashSet<string> redirects=null) {
        var old=new Dictionary<string,int>(StringComparer.Ordinal);
        int a=(int)CascHash.ReadBE32(original,20),b=(int)CascHash.ReadBE32(updated,20);
        foreach(int header in new[]{20,28,38}){
            int start=(int)CascHash.ReadBE32(original,header),len=(int)CascHash.ReadBE32(original,header+4);
            int dest=(int)CascHash.ReadBE32(updated,header);
            Need(CascHash.ReadBE32(updated,header+4)>=len && CascHash.CompareBytes(original,start,updated,dest,len)==0,"原版贴图目录被改变。");
        }
        TvfsBuilder.WalkTvfsAny(original,(n,p,c,e,l)=>old.Add(n,p-a));
        TvfsBuilder.WalkTvfsAny(updated,(n,p,c,e,l)=>{
            int offset;
            if(old.TryGetValue(n,out offset)){
                if(offset!=p-b)Need(redirects!=null && redirects.Remove(n) &&
                    p-b>=CascHash.ReadBE32(original,24),"原版资源指向发生变化。");
                old.Remove(n);
            }
        });
        Need(old.Count==0 && (redirects==null || redirects.Count==0),"原版路径丢失或重定向清单有误。");
    }
}
