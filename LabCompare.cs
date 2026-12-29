using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text;
internal sealed partial class Installer {
    public static int Main(string[] args){
        Console.OutputEncoding=new UTF8Encoding(false);
        try{
            Need(File.Exists(".owner") && File.ReadAllText(Path.Combine(args[0],"_forever_/Wow.exe"))=="fixture","isolated");
            var native=NativePayloadData.Parse(File.ReadAllBytes("payload.bin"));
            using(var s=new CascStoreReader(Path.Combine(Directory.GetParent(args[0]).FullName,"reference"),false,args[0],true)){
                var app=new Installer(args[0],Path.GetFullPath("fixture.pkg"),null){TextOnly=true,AllowNoDonor=true};
                var mp=app.BuildDynamicMergePlan(s,native,true);
                Need(mp.ContainerSupported && mp.Login && mp.DynamicTooltip && mp.PluginChinese && mp.Fonts==4,"core");
                var db=new HashSet<int>(native.Db2Tables.Select(t=>t.Fid));
                foreach(var item in mp.ChangedDb2AndAssets.Concat(mp.SharedUi).OrderBy(k=>k.Key)){
                    var record=item.Value;
                    byte[] b=BlteCodec.Decode(record.Blob,record.EKey,record.CKey);
                    string kind=mp.SharedUi.ContainsKey(item.Key)?"script":db.Contains(item.Key)?"table":"font";
                    Console.WriteLine(item.Key+" "+kind+" "+CascHash.Sha256Hex(b)+" "+CascHash.Hex(record.CKey)+" "+CascHash.Hex(record.EKey));
                    if(item.Key==5613055){
                        string lua=Encoding.UTF8.GetString(b);
                        int end=lua.IndexOf("return cn8Tip(frame,line,x)\nend",StringComparison.Ordinal);
                        Need(end>0,"host");
                        File.WriteAllText("test-host.lua",lua.Substring(0,end)+"return cn8Tip(frame,line,x)\nend\nreturn cn51Tip",new UTF8Encoding(false));
                    }
                }
            }
            return 0;
        }catch(Exception ex){Console.WriteLine(ex.Message+" "+ex.StackTrace);return 1;}
    }
}
