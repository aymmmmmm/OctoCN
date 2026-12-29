#if DUAL_LOCALE || (TEST && OFFLINE_LAB)
using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Collections.Generic;

internal sealed class NativeAlias {
    internal byte[] Key,EKey,Digest;
    internal int Raw,Stored,Id;
    internal string Spec,Kind;
    internal IdxLocation Location;
    internal bool Custom;
    internal byte Flag;
}

internal sealed partial class Installer {
    const string AliasFile="zhCN-references.bin";
    sealed class Projection {
        internal Dictionary<int,RootBuilder.Slot> En,Zh;
        internal readonly Dictionary<int,NativeAlias> Files=new Dictionary<int,NativeAlias>();
        internal readonly HashSet<string> Redirects=new HashSet<string>(StringComparer.Ordinal);
        internal int Audio,Absent,Isolated,Custom,EnArt;
        internal byte[] Build(DynamicMergePlan mp){
            var edits=mp.ChangedDb2AndAssets.Concat(mp.SharedUi).ToDictionary(pair=>pair.Key,pair=>pair.Value.CKey);
            foreach(var row in Files.Values)edits.Add(row.Id,row.Key);
            var root=RootBuilder.Native(mp.OrigRoot,En,Zh,edits);
            En=null;Zh=null;
            return root;
        }
    }
    static void RecipesFor(byte[] enc,IEnumerable<NativeAlias> aliases){
        var recipes=EncodingBuilder.Recipes(enc);
        int count=checked((int)CascHash.ReadBE32(enc,13));
        int first=checked(22+(int)CascHash.ReadBE32(enc,18)+(int)CascHash.ReadBE32(enc,9)*4128);
        int data=checked(first+32*count);
        Need(data+4096L*count<=enc.Length && CascHash.ReadBE16(enc,7)==4,"编码信息页越界。");
        var verified=new HashSet<int>();
        foreach(var row in aliases){
            int left=0,right=count;
            while(left<right){
                int i=(left+right)/2;
                if(CascHash.CompareBytes(enc,first+i*32,row.EKey,0,16)<=0)left=i+1;else right=i;
            }
            int idx=left-1;
            Need(idx>=0,"缺少本地资源的编码信息 "+row.Id);
            int p=data+idx*4096;
            if(verified.Add(idx))Need(CascHash.CompareBytes(enc,first+idx*32+16,CascHash.Md5(enc,p,4096),0,16)==0,
                "资源编码页摘要不一致。");
            bool hit=false;
            for(int i=p;i+25<=p+4096;i+=25){
                if(CascHash.CompareBytes(enc,i,row.EKey,0,16)!=0)continue;
                int spec=checked((int)CascHash.ReadBE32(enc,i+16));
                Need(spec<recipes.Count && !String.IsNullOrEmpty(recipes[spec]) && enc[i+20]==0,"本地资源压缩规格异常 "+row.Id);
                int size=checked((int)CascHash.ReadBE32(enc,i+21));
                Need(size>0 && (row.Spec==null || row.Spec==recipes[spec] && row.Stored==size),"编码规格或大小不符 "+row.Id);
                row.Spec=recipes[spec];row.Stored=size;hit=true;break;
            }
            Need(hit,"缺少原版压缩规格 "+row.Id);
        }
    }
    static string ResourceKind(NativeAlias a,byte[] b){
        Need(b.Length>=4,"本地定制资源截断 "+a.Id);
        var magic=Encoding.ASCII.GetString(b,0,4);
        if(a.Flag==1 && SilentVideo(b))return "AVI-VP9";
        if(magic=="BLP2" || magic=="SKIN" || magic=="MD21" || magic=="MD20" ||
           magic=="REVM" || magic=="AFM2" || magic=="RVXT")return magic;
        if(a.Custom && a.Flag==6 && b.Take(4).All(x=>x==0))return "custom-zero-header";
        if(!a.Custom && (a.Flag==7 || a.Flag==118 || a.Flag==23) && b.Length<1024*1024 && !b.Contains((byte)0)){
            new UTF8Encoding(false,true).GetCharCount(b);
            return "fallback-text";
        }
        throw new InvalidDataException("未识别的资源格式，保留原版并停止实验 "+a.Id+" "+CascHash.Hex(CascHash.Slice(b,0,4)));
    }
    static bool Sound(byte f){return f==2 || f==11;}
    static Projection ResolveProjection(CascStoreReader store,DynamicMergePlan mp){
        var p=new Projection();
        var r=mp.OrigRoot;
        p.En=RootBuilder.Slots(r,LanguageBranch.English);
        p.Zh=RootBuilder.Slots(r,LanguageBranch.Chinese);
        var targets=new HashSet<int>(mp.SharedUi.Keys.Concat(mp.ChangedDb2AndAssets.Keys));
        var missing=new HashSet<int>();
        TvfsBuilder.WalkTvfsAny(mp.OrigLanguage,(name,at,c,x,y)=>{
            if(name.Length!=40 || store.HasPrefix(CascHash.Slice(mp.OrigLanguage,c,9)))return;
            int fid;
            RootBuilder.Slot z;
            if(Int32.TryParse(name.Substring(0,8),System.Globalization.NumberStyles.HexNumber,
                        System.Globalization.CultureInfo.InvariantCulture,out fid) && p.Zh.TryGetValue(fid,out z) &&
                        RootBuilder.VName(fid,z.Key(r))==name)missing.Add(fid);
        });
        // An untranslated private DB2 must never inherit an English table header.
        foreach(var kv in p.Zh){
            if(kv.Value.Flag(r)!=16 || targets.Contains(kv.Key))continue;
            RootBuilder.Slot en;
            Need(p.En.TryGetValue(kv.Key,out en) && CascHash.CompareBytes(r,en.Ck,r,kv.Value.Ck,16)==0,
                "出现新的中文语言专用数据表 "+kv.Key+"，需核对表定义。");
        }
        foreach(var id in missing)if(!p.En.ContainsKey(id) && !targets.Contains(id)){
            if(Sound(p.Zh[id].Flag(r)))p.Audio++;else p.Isolated++;
        }
        var candidates=new List<NativeAlias>();
        foreach(var kv in p.En){
            int id=kv.Key;
            if(targets.Contains(id))continue;
            var e=kv.Value;
            bool present=p.Zh.ContainsKey(id);
            if(present && !missing.Contains(id))continue;
            byte flag=e.Flag(r);
            if(Sound(flag)){p.Audio++;continue;}
            Need(flag!=16,"新增英文数据表需中文定义 "+id);
            if(!present && flag==20)continue; // locale-specific component name
            if(e.A(r)!=0 && !e.Custom(r)){p.Absent++;continue;}
            bool custom=e.Custom(r) && !present;
            candidates.Add(new NativeAlias{Key=e.Key(r),Id=id,Custom=custom,Flag=flag});
        }
        var enc=CascStoreReader.ParseEncodingCKeys(mp.OrigEncoding,new HashSet<string>(candidates.Select(a=>CascHash.Hex(a.Key))));
        foreach(var row in candidates){
            List<byte[]> choices;
            if(enc.TryGetValue(CascHash.Hex(row.Key),out choices))foreach(var ek in choices){
                if(store.TryGetLocation(CascHash.Slice(ek,0,9),out row.Location)){row.EKey=ek;break;}
            }
            Need(row.EKey!=null,"定制或回退资源缺少可信的本地编码 "+row.Id);
        }
        RecipesFor(mp.OrigEncoding,candidates);
        foreach(var row in candidates.OrderBy(x=>x.Location.Volume).ThenBy(x=>x.Location.Offset)){
            byte[] blob=store.ReadBlob(row.Location,row.Stored);
            var raw=BlteCodec.Decode(blob,row.EKey,row.Key);
            row.Kind=ResourceKind(row,raw);
            row.Raw=raw.Length;row.Digest=CascHash.Sha256Bytes(blob,0,blob.Length);
            if(row.Custom)p.Custom++;
            else if(!p.Zh.ContainsKey(row.Id))p.EnArt++;
            p.Files.Add(row.Id,row);
        }
        mp.Notes.Add("中文目录复用 "+p.Files.Count+" 项，含定制资源 "+p.Custom+" 项和额外英文美术 "+p.EnArt+" 项。");
        mp.Notes.Add("保留语音引用 "+p.Audio+" 项，原版特殊标志 "+p.Absent+" 项，缺少英文对照的中文路径 "+p.Isolated+" 项。");
        foreach(var g in p.Files.Values.GroupBy(x=>x.Kind).OrderBy(x=>x.Key))
            mp.Notes.Add("引用类型 "+g.Key+" "+g.Count());
        return p;
    }
}
#endif
