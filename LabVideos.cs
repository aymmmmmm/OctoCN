using System;using System.IO;using System.Text;using System.Linq;
internal sealed partial class Installer{
static void Info(int id,byte[] b){
    Need(SilentVideo(b) && StockKind(id,b)=="video","silent video "+id);
    foreach(int off in new[]{0,8,16,20,28,56,88,92,96,104,108,164,168,188}){
        b[off]^=1; Need(!SilentVideo(b),"mutated "+id+" "+off);b[off]^=1;
    }
    Console.WriteLine("verified "+id+" "+b.Length+" 14 rejects");
}
public static void Main(string[] args){
    Need(File.Exists(".owner"),"isolation");
    new Installer(args[0],Path.GetFullPath("fixture.pkg"),null).AssertLabFixture();
    Console.OutputEncoding=new UTF8Encoding(false);
    int[] ids={21,1005721,1014206,8505232,8505233,8505234,2125610};
    var native=NativePayloadData.Parse(File.ReadAllBytes("payload.bin"));
    foreach(var a in native.EmbeddedAssets)foreach(int id in a.Fids)if(ids.Contains(id))Info(id,BlteCodec.Decode(a.Blte,a.EKey,a.ZhCKey));
    using(var s=new CascStoreReader(Path.Combine(Directory.GetParent(args[0]).FullName,"reference"),false,args[0],true)){
        var r=s.ReadManifest("root");var en=RootBuilder.Slots(r,LanguageBranch.English).Where(p=>ids.Contains(p.Key)).ToDictionary(p=>p.Key,p=>p.Value.Key(r));
        var enc=CascStoreReader.ParseEncodingCKeys(s.ReadManifest("encoding"),new System.Collections.Generic.HashSet<string>(en.Values.Select(CascHash.Hex)));
        foreach(var kv in en)foreach(var ek in enc[CascHash.Hex(kv.Value)]){IdxLocation loc;if(!s.TryGetLocation(CascHash.Slice(ek,0,9),out loc))continue;Info(kv.Key,BlteCodec.Decode(s.ReadBlob(loc),ek,kv.Value));break;}
    }
    using(var s=new CascStoreReader(args[1],true)){
        foreach(var a in native.DonorAssets)foreach(var f in a.Fids)if(ids.Contains(f.Fid)){
            IdxLocation loc;
            if(s.TryGetLocation(CascHash.Slice(a.PreferredEKey,0,9),out loc))Info(f.Fid,BlteCodec.Decode(s.ReadBlob(loc,a.BlteSize),a.PreferredEKey,a.OrigZhCKey));
        }
    }
}}
