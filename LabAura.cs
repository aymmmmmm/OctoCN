using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
internal sealed partial class Installer {
    public static int Main(string[] args){
        try{
            Console.OutputEncoding=new UTF8Encoding(false);
            var app=new Installer(args[0],null,null);
            app.AssertLabFixture();
            var wanted=new Dictionary<ulong,List<string>>();
            foreach(string line in File.ReadAllLines("requests.txt")){
                var row=line.Split('|');
                ulong key=UInt64.Parse(row[0]);
                if(!wanted.ContainsKey(key))wanted[key]=new List<string>();
                wanted[key].Add(row[1]);
            }
            using(var store=new CascStoreReader(Path.Combine(Directory.GetParent(args[0]).FullName,"reference"),false,args[0],true)){
                var root=store.ReadManifest("root");
                var found=new Dictionary<int,byte[]>();
                foreach(var x in RootBuilder.Slots(root,LanguageBranch.English)){
                    List<string> candidates;
                    if(!wanted.TryGetValue(BitConverter.ToUInt64(root,x.Value.Ck),out candidates))continue;
                    var ck=x.Value.Key(root);
                    if(candidates.Contains(CascHash.Hex(ck)))found.Add(x.Key,ck);
                }
                var enc=CascStoreReader.ParseEncodingCKeys(store.ReadManifest("encoding"),new HashSet<string>(found.Values.Select(CascHash.Hex)));
                foreach(var x in found){
                    var id=CascHash.Hex(x.Value);
                    string digest="-";
                    List<byte[]> keys;
                    if(enc.TryGetValue(id,out keys)){
                        foreach(var key in keys){
                            IdxLocation loc;
                            if(!store.TryGetLocation(CascHash.Slice(key,0,9),out loc))continue;
                            var raw=BlteCodec.Decode(store.ReadBlob(loc),key,x.Value);
                            digest=CascHash.Sha256Hex(raw);
                            break;
                        }
                    }
                    Console.WriteLine(x.Key+"|"+id+"|"+digest);
                }
            }
            return 0;
        }catch(Exception ex){Console.WriteLine(ex);return 1;}
    }
}
