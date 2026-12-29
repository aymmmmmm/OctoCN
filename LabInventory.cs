using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text;
internal sealed partial class Installer {
    sealed class View {
        internal int Id;
        internal string Group,Path="-",Type="?";
        internal byte[] Key,Ek;
        internal IdxLocation Loc;
        internal bool Has;
        internal string Tag;
        internal int Width,Matches;
        internal string Spec;
    }
    static Dictionary<int,View> Views(byte[] r,uint flag){
        var views=new Dictionary<int,View>();
        for(int p=BitConverter.ToInt32(r,4);p<r.Length;){
            int n=BitConverter.ToInt32(r,p),fid=-1;
            uint mask=BitConverter.ToUInt32(r,p+4),a=BitConverter.ToUInt32(r,p+8),b=BitConverter.ToUInt32(r,p+12);
            string g=String.Format("{0:x}-{1:x}-{2:x}-{3}",mask,a,b,r[p+16]);
            if((mask&flag)!=0)for(int i=0;i<n;i++){
                fid+=1+BitConverter.ToInt32(r,p+17+4*i);
                if(mask==flag || !views.ContainsKey(fid))views[fid]=new View{Id=fid,Group=g,Key=CascHash.Slice(r,p+17+4*n+16*i,16)};
            }
            p+=17+n*(((a|b)&0x10000000u)==0?28:20);
        }
        return views;
    }
    static void Catalog(CascStoreReader s,byte[] top,string route,Dictionary<int,View> map){
        TvfsBuilder.WalkTvfsAny(top,(name,p,c,eo,el)=>{
            if(name!=route)return;
            IdxLocation l;
            Need(s.TryGetLocation(CascHash.Slice(top,c,9),out l),"route");
            var t=BlteCodec.Decode(s.ReadBlob(l),null,CascHash.Slice(top,c+17+TvfsBuilder.SpecWidth(top),16));
            int w=TvfsBuilder.SpecWidth(t);
            int unmatched=0;
            TvfsBuilder.WalkTvfsAny(t,(n,x,y,a,b)=>{
                View v;
                if(n.Length!=40 || !map.TryGetValue(Convert.ToInt32(n.Substring(0,8),16),out v) || RootBuilder.VName(v.Id,v.Key)!=n){unmatched++;return;}
                v.Matches++;
                v.Path=s.HasPrefix(CascHash.Slice(t,y,9))?"yes":"no";
                v.Spec=TvfsBuilder.SpecAt(t,y,w);v.Width=w;
                if(!CascHash.BytesEqual(v.Key,CascHash.Slice(t,y+17+w,16)))v.Path="bad";
            });
            Console.WriteLine(route+" width="+w+" unmatched="+unmatched+" total="+map.Count+" duplicates="+map.Values.Count(v=>v.Matches>1));
        });
    }
    static string Classify(byte[] b){
        if(b.Length<4)return "short";
        string s=Encoding.ASCII.GetString(b,0,4);
        if(s=="WDC5")return "WDC5_"+BitConverter.ToUInt32(b,168);
        if(new[]{"BLP2","OggS","MD21","MD20","REVM","MVER","RIFF","WMOH","SKIN","AFM2","SKL1","FSB5","DDS "}.Contains(s))return s;
        if(!b.Take(128).Contains((byte)0))return "text?";
        return "other_"+CascHash.Hex(CascHash.Slice(b,0,4));
    }
    public static void Main(string[] args){
        Console.OutputEncoding=new UTF8Encoding(false);
        Need(File.Exists(".owner") && File.ReadAllText(Path.Combine(args[0],"_forever_/Wow.exe"))=="fixture","isolated");
        var d=NativePayloadData.Parse(File.ReadAllBytes("payload.bin"));
        var known=new HashSet<int>(d.Db2Tables.Select(t=>t.Fid).Concat(d.UiScripts.Select(u=>u.Fid)).Concat(FontIds).Concat(new[]{LoginFile}));
        var donor=new HashSet<int>(d.DonorAssets.SelectMany(a=>a.Fids).Select(f=>f.Fid));
        using(var s=new CascStoreReader(Path.Combine(Directory.GetParent(args[0]).FullName,"reference"),false,args[0],true)){
            byte[] r=s.ReadManifest("root"),top=s.ReadManifest("vfs-root");
            var en=Views(r,2);var zh=Views(r,64);
            Catalog(s,top,"0000000200000000",en);Catalog(s,top,"0000004000000000",zh);
            foreach(var v in en.Values){
                View z;bool found=zh.TryGetValue(v.Id,out z);
                if(!found)v.Tag="en-only";
                else if(z.Path=="no" || z.Path=="bad")v.Tag="zh-missing";
                else if(z.Path=="yes")v.Tag="zh-ready";
                else if(known.Contains(v.Id))v.Tag="target";
            }
            var tasks=en.Values.Where(v=>v.Tag!=null).Concat(zh.Values.Where(v=>v.Path=="yes" || !en.ContainsKey(v.Id))).ToList();
            var enc=CascStoreReader.ParseEncodingCKeys(s.ReadManifest("encoding"),new HashSet<string>(tasks.Select(v=>CascHash.Hex(v.Key))));
            foreach(var v in tasks){
                List<byte[]> opts;
                if(enc.TryGetValue(CascHash.Hex(v.Key),out opts))foreach(var ek in opts){
                    if(s.TryGetLocation(CascHash.Slice(ek,0,9),out v.Loc)){v.Ek=ek;v.Has=true;break;}
                }
            }
            long total=0;int count=0;
            foreach(var v in tasks.Where(t=>t.Has).OrderBy(t=>t.Loc.Volume).ThenBy(t=>t.Loc.Offset)){
                try{
                    var blob=s.ReadBlob(v.Loc);
                    total+=blob.Length;
                    var b=BlteCodec.Decode(blob,v.Ek,v.Key);
                    v.Type=Classify(b);
                }catch(InvalidDataException){v.Type="unsupported";}
                if(++count%50000==0)Console.WriteLine(count+" read");
            }
            Console.WriteLine("examined="+tasks.Count+" bytes="+total);
            using(var fp=new StreamWriter("inventory.csv",false,new UTF8Encoding(false))){
                fp.WriteLine("id,category,group,ref,local,kind,zhGroup,zhRef,known,donor,sourceSpec");
                foreach(var v in tasks){
                    View z;zh.TryGetValue(v.Id,out z);
                    fp.WriteLine(String.Join(",",v.Id,v.Tag??"zh-original",v.Group,v.Path,v.Has?1:0,v.Type,z==null?"-":z.Group,z==null?"-":z.Path,known.Contains(v.Id)?1:0,donor.Contains(v.Id)?1:0,(v.Spec??"-").Replace(","," ")));
                }
            }
            foreach(var t in d.Db2Tables.Where(t=>t.Mode==2)){
                byte[] b=t.DonorBlob;
                try{BlteCodec.Decode(b,t.DonorZhEKey,t.DonorZhCKey);}
                catch(InvalidDataException){
                    Console.WriteLine("opaque "+t.Fid+" "+CascHash.Hex(t.DonorZhCKey)+" "+CascHash.Hex(t.DonorZhEKey)+" "+CascHash.Sha256Hex(b)+" "+t.DonorRawSize+" "+b.Length+" "+zh[t.Fid].Path+" "+CascHash.BytesEqual(t.DonorZhCKey,zh[t.Fid].Key));
                }
            }
        }
    }
}
