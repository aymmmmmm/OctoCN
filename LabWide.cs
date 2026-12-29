using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
internal sealed partial class Installer {
    public static void Main(string[] args){
        try{Read(args);}
        catch(Exception ex){Console.WriteLine(ex.GetType().Name+" "+ex.Message+" "+ex.StackTrace);Environment.ExitCode=1;}
    }
    static void Read(string[] args){
        Console.OutputEncoding=new UTF8Encoding(false);
        var app=new Installer(args[0],Path.GetFullPath("fixture.pkg"),null);app.AssertLabFixture();
        var data=NativePayloadData.Parse(File.ReadAllBytes("payload.bin"));
        var known=new HashSet<int>(data.Db2Tables.Select(t=>t.Fid));
        using(var store=new CascStoreReader(Path.Combine(Directory.GetParent(args[0]).FullName,"reference"),false,args[0],true)){
            byte[] raw=store.ReadManifest("root");
            var en=RootBuilder.Slots(raw,LanguageBranch.English);
            var zh=RootBuilder.Slots(raw,LanguageBranch.Chinese);
            var files=new HashSet<int>{LoadLocaleFile,ComponentFile,841632};
            var riff=new HashSet<int>();
            foreach(var slots in new[]{en,zh})
                foreach(var kv in slots){
                    if(kv.Value.Flag(raw)==16)files.Add(kv.Key);
                    if(kv.Value.Flag(raw)==1 && (kv.Value.Mask(raw)==2 || kv.Value.Mask(raw)==64))riff.Add(kv.Key);
                }
            var all=new HashSet<string>();
            foreach(int id in files.Concat(riff))foreach(var slots in new[]{en,zh})
                if(slots.ContainsKey(id))all.Add(CascHash.Hex(slots[id].Key(raw)));
            var enc=CascStoreReader.ParseEncodingCKeys(store.ReadManifest("encoding"),all);
            var shared=new HashSet<int>();
            var sharedOpaque=new HashSet<int>();
            var misplaced=new HashSet<int>();
            var audio=new HashSet<string>();
            using(var fp=new StreamWriter("wide.csv",false,new UTF8Encoding(false))){
                fp.WriteLine("id,branch,shared,known,type,locale");
                foreach(var map in new[]{en,zh})foreach(int id in files.Concat(riff).OrderBy(x=>x)){
                    if(!map.ContainsKey(id))continue;
                    bool same=en.ContainsKey(id) && zh.ContainsKey(id) && CascHash.BytesEqual(en[id].Key(raw),zh[id].Key(raw));
                    var ck=map[id].Key(raw);
                    List<byte[]> options;
                    string type="no-encoding",locale="-";
                    if(enc.TryGetValue(CascHash.Hex(ck),out options)){
                        type="not-local";
                        foreach(var ek in options){
                            IdxLocation loc;
                            if(!store.TryGetLocation(CascHash.Slice(ek,0,9),out loc))continue;
                            try{
                                var bytes=BlteCodec.Decode(store.ReadBlob(loc),ek,ck);
                                type=Encoding.ASCII.GetString(bytes,0,4);
                                if(type=="WDC5")locale=BitConverter.ToUInt32(bytes,168).ToString();
                                if(riff.Contains(id)){
                                    Need(type=="RIFF" && bytes.Length>12,"flag 1 "+id);
                                    var sub=Encoding.ASCII.GetString(bytes,8,4);
                                    audio.Add(id+" "+sub);Console.WriteLine(id+" format "+sub);
                                    Need(SilentVideo(bytes),"RIFF type "+id+" "+sub);
                                }
                            }catch(InvalidDataException){type="opaque";}
                            break;
                        }
                    }
                    if(riff.Contains(id))continue;
                    if(same && !known.Contains(id)){
                        if(type=="opaque")sharedOpaque.Add(id);
                        else{
                            Need(type=="WDC5" && locale==UInt32.MaxValue.ToString(),"new shared record "+id);
                            shared.Add(id);
                        }
                    }
                    if(same && known.Contains(id) && locale=="1")misplaced.Add(id);
                    fp.WriteLine(String.Join(",",id,map==zh?"zh":"en",same?1:0,known.Contains(id)?1:0,type,locale));
                }
            }
            Console.WriteLine("common locale-independent "+shared.Count+" unreadable "+sharedOpaque.Count+
                " original shared enUS "+String.Join(",",misplaced.OrderBy(x=>x))+" RIFF "+String.Join(",",audio));
            Need(shared.Count==885 && sharedOpaque.Count==22 && misplaced.Count==3,"wide coverage");
        }
    }
}
