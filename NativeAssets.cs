#if DUAL_LOCALE || (TEST && OFFLINE_LAB)
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
internal sealed partial class Installer {
    sealed class StockLink {
        internal byte[] CK,EK,Blob;
        internal int DonorIndex,Size,Stored,Recipe;
    }
    // Stock content is valid only under its existing original zhCN path.
    // Never promote a donor-only ID into the English branch.
    // The seven prod20 flag-1 resources are silent, single-video-stream
    // AVI files. Keep the audio branches separate. Validate the exact header
    // layout before accepting the already content-checked payload.
    static bool SilentVideo(byte[] raw){
        if(raw==null || raw.Length<212 || Encoding.ASCII.GetString(raw,0,4)!="RIFF")return false;
        long size=8L+BitConverter.ToUInt32(raw,4);
        return size>=212 && size<=raw.Length && raw.Length-size<512 &&
            Encoding.ASCII.GetString(raw,8,8)=="AVI LIST" && BitConverter.ToUInt32(raw,16)==192 &&
            Encoding.ASCII.GetString(raw,20,8)=="hdrlavih" && BitConverter.ToUInt32(raw,28)==56 &&
            BitConverter.ToUInt32(raw,56)==1 && Encoding.ASCII.GetString(raw,88,4)=="LIST" &&
            BitConverter.ToUInt32(raw,92)==116 && Encoding.ASCII.GetString(raw,96,8)=="strlstrh" &&
            BitConverter.ToUInt32(raw,104)==56 && Encoding.ASCII.GetString(raw,108,4)=="vids" &&
            Encoding.ASCII.GetString(raw,164,4)=="strf" && BitConverter.ToUInt32(raw,168)==40 &&
            Encoding.ASCII.GetString(raw,188,4)=="VP90";
    }
    static string StockKind(int id,byte[] raw){
        if(IsTexture(raw))return "texture";
        if(raw.Length<4)return null;
        var type=Encoding.ASCII.GetString(raw,0,4);
        if(type=="MD21" || type=="SKIN")return "model";
        if(type=="RIFF" && SilentVideo(raw))return "video";
        if(type=="MD20" && id==236122 && raw.Length==311264 &&
           CascHash.Sha256Hex(raw)=="86c713725dbff0bbd76b18395cdd86775fa7e03ea16e64307d89f2455bf0bc3d")return "model";
        if(raw.Length<1024*1024 && !raw.Contains((byte)0)){
            var text=new UTF8Encoding(false,true).GetString(raw).TrimStart('\ufeff',' ','\r','\n','\t');
            // These stock subtitles use frame timecodes, not SRT arrows.
            if((id==2175019 || id==2175024 || id==481154) &&
                System.Text.RegularExpressions.Regex.IsMatch(text,@"\A[0-9]{2}:[0-5][0-9]:[0-5][0-9]:[0-9]{2} - [0-9]{2}:[0-5][0-9]:[0-5][0-9]:[0-9]{2}\r?\n[\u3400-\u9fff]")){
                string hash=CascHash.Sha256Hex(raw);
                if(id==2175019 && hash=="243d1251de8a8a9a69838d763e8d5b9357d0358d570a19bf85c3ccf8f18749ce" ||
                   id==2175024 && hash=="2cf058f9dcfb27945e983ef6e8cbb9e3d2711dfc32ad92378f11a0f5c761baf5" ||
                   id==481154 && hash=="3130b0e7bc6848c7dd58b5b7966d3a55b374f6a35da27c3afc85639da6d51760")return "caption";
            }
            if(text.StartsWith("<html",StringComparison.OrdinalIgnoreCase) ||
                text.StartsWith("<!doctype html",StringComparison.OrdinalIgnoreCase) ||
                text.Substring(0,Math.Min(120,text.Length)).Contains("-->") ||
                text.StartsWith("[",StringComparison.Ordinal) && text.Contains("]"))return "caption";
        }
        return null;
    }
    int StockResources(CascStoreReader store,NativePayloadData data,DynamicMergePlan mp,DonorProbeSummary donor,
                       HashSet<int> included,TextureQuota quota,HashSet<int> reserved){
        var pool=new Dictionary<string,StockLink>(StringComparer.Ordinal);
        foreach(var emb in data.EmbeddedAssets)foreach(int id in emb.Fids){
            if(reserved.Contains(id))continue;
            pool[RootBuilder.VName(id,emb.ZhCKey)]=new StockLink{CK=emb.ZhCKey,EK=emb.EKey,Blob=emb.Blte,
                DonorIndex=-1,Size=emb.RawSize,Stored=emb.Blte.Length};
        }
        foreach(int i in donor.ExactLocsByAssetIdx.Keys){
            var a=data.DonorAssets[i];
            foreach(var f in a.Fids){
                if(reserved.Contains(f.Fid))continue;
                pool[RootBuilder.VName(f.Fid,a.OrigZhCKey)]=new StockLink{CK=a.OrigZhCKey,EK=a.PreferredEKey,DonorIndex=i,
                    Size=a.ZhRawSize,Stored=a.BlteSize};
            }
        }
        var table=mp.OrigLanguage;
        var specs=data.Specs.ToList();
        var zh=RootBuilder.Slots(mp.OrigRoot,LanguageBranch.Chinese);
        var found=new Dictionary<int,StockLink>();
        TvfsBuilder.WalkTvfsAny(table,(n,p,c,x,y)=>{
            StockLink a;
            if(!pool.TryGetValue(n,out a))return;
            int id=Convert.ToInt32(n.Substring(0,8),16);
            RootBuilder.Slot z;
            if(!zh.TryGetValue(id,out z) || !CascHash.BytesEqual(z.Key(mp.OrigRoot),a.CK) || Sound(z.Flag(mp.OrigRoot)))return;
            if(store.HasPrefix(CascHash.Slice(table,c,9)))return;
            if(CascHash.CompareBytes(table,c,a.EK,0,9)!=0 || CascHash.CompareBytes(table,c+19,a.CK,0,16)!=0 ||
                CascHash.ReadBE32(table,c+9)!=a.Stored || CascHash.ReadBE32(table,c+15)!=a.Size ||
                CascHash.ReadBE32(table,p+5)!=a.Size)return;
            var spec=Encoding.ASCII.GetBytes(TvfsBuilder.SpecAt(table,c,2)+"\0");
            int index=specs.FindIndex(s=>CascHash.BytesEqual(s,spec));
            if(index<0){index=specs.Count;specs.Add(spec);}
            a.Recipe=index;found.Add(id,a);
        });
        data.Specs=specs.ToArray();
        int copies=0;
        using(var reader=donor.HasDonor?new CascStoreReader(Path.GetFullPath(Donor),true):null){
            foreach(var link in found.OrderBy(k=>k.Value.DonorIndex)){
                int id=link.Key;
                var a=link.Value;
                byte[] b=a.Blob;
                if(a.DonorIndex>=0){
                    int i=a.DonorIndex;
                    var asset=data.DonorAssets[i];
                    b=ExactTexture(i,asset,()=>reader.ReadBlob(donor.ExactLocsByAssetIdx[i],a.Stored));
                }
                byte[] raw=BlteCodec.Decode(b,a.EK,a.CK);
                Need(raw.Length==a.Size,"原始简中资源长度不符 "+id);
                string kind=StockKind(id,raw);
                Need((zh[id].Flag(mp.OrigRoot)==1)==(kind=="video"),"原版影片或音轨布局变化 "+id);
                if(kind==null){mp.Notes.Add("保留未识别原件 "+id);continue;}
                if(!quota.Allow(a.EK))continue;
                if(a.DonorIndex>=0){included.Add(a.DonorIndex);copies++;}
                mp.Stock.Add(id,kind);
                mp.ChangedDb2AndAssets.Add(id,new CascRecord{OldCKey=a.CK,CKey=a.CK,EKey=a.EK,RawSize=a.Size,
                    Blob=a.Blob,cachedBlobSize=a.Stored,SpecIndex=a.Recipe});
            }
        }
        mp.Notes.Add("补齐原始 zhCN 目录缺失项 "+mp.Stock.Count+"，从已核验可选资源复制 "+copies+" 项。");
        foreach(var group in mp.Stock.GroupBy(e=>e.Value))mp.Notes.Add("原版中文 "+group.Key+" "+group.Count());
        return copies;
    }
}
#endif
