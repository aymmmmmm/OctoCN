using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
internal sealed partial class Installer {
    public static void Main(string[] args){
        Console.OutputEncoding=new UTF8Encoding(false);
        Need(File.Exists(".owner"),"isolated");
        var native=NativePayloadData.Parse(File.ReadAllBytes("payload.bin"));
        using(var s=new CascStoreReader(Path.Combine(Directory.GetParent(args[0]).FullName,"reference"),false,args[0],true)){
            var app=new Installer(args[0],Path.GetFullPath("fixture.pkg"),null){TextOnly=true,AllowNoDonor=true};
            app.AssertLabFixture();
            if(args[1]=="zhCN")app.EnableNativeLab();
            app.official=app.Baseline(s);
            var m=app.BuildDynamicMergePlan(s,native,true);
            Console.WriteLine(app.FormatMergeSummary(s,m));
            Need(m.ContainerSupported,m.IncompatReason);
            var paths=new HashSet<string>();
            int same=0,diff=0;
            var table=m.ChangedDb2AndAssets.Concat(m.SharedUi).ToDictionary(a=>RootBuilder.VName(a.Key,a.Value.CKey),a=>a.Value);
            TvfsBuilder.WalkTvfsAny(m.OrigLanguage,(n,p,c,x,y)=>{
                CascRecord a;
                if(!table.TryGetValue(n,out a))return;
                if(CascHash.CompareBytes(m.OrigLanguage,c,a.EKey,0,9)==0)same++;
                else diff++;
            });
            Console.WriteLine("directory matches="+same+" redirects="+diff+" records="+table.Count+" fields="+m.AppliedDb2Fields);
            var enkeys=EnglishKeys(m.OrigRoot,new HashSet<int>(native.Db2Tables.Select(t=>t.Fid)));
            var enc=CascStoreReader.ParseEncodingCKeys(m.OrigEncoding,new HashSet<string>(enkeys.Values.Select(CascHash.Hex)));
            using(var csv=new StreamWriter("tables.csv",false,new UTF8Encoding(true))){
                csv.WriteLine("FID,Table,Mode,State,CKey,Header,OppositeRejected");
                foreach(int id in native.Db2Tables.Select(t=>t.Fid).Concat(m.Extra)){
                    var t=native.Db2Tables.FirstOrDefault(z=>z.Fid==id);
                    CascRecord a;
                    string name=t==null?"extra":t.TableName;
                    int mode=t==null?3:t.Mode;
                    if(!m.ChangedDb2AndAssets.TryGetValue(id,out a)){csv.WriteLine(id+","+name+","+mode+",kept,,,");continue;}
                    if(m.Opaque.Contains(id)){csv.WriteLine(id+","+name+","+mode+",opaque,"+CascHash.Hex(a.CKey)+",,");continue;}
                    var b=BlteCodec.Decode(a.Blob,a.EKey,a.CKey);
                    VerifyTable(b,id,app.target);
                    bool rejected=false;
                    try{VerifyTable(b,id,app.NativeLab?LanguageBranch.English:LanguageBranch.Chinese);}
                    catch(InvalidOperationException){rejected=true;}
                    Need(rejected,"wrong branch accepted");
                    if(mode==1){
                        File.WriteAllBytes(id+"-orig.db2",ReferenceBytes(s,enc,enkeys[id]));
                        File.WriteAllBytes(id+"-translated.db2",b);
                    }
                    csv.WriteLine(String.Join(",",id,name,mode,"verified",CascHash.Hex(a.CKey),BitConverter.ToUInt32(b,168),rejected));
                }
            }
            foreach(var entry in m.SharedUi){
                var rec=entry.Value;
                var b=BlteCodec.Decode(rec.Blob,rec.EKey,rec.CKey);
                File.WriteAllBytes("candidate-"+entry.Key+".lua",b);
                if(entry.Key==5613055){
                    string lua=Encoding.UTF8.GetString(b);
                    int end=lua.IndexOf("return cn8Tip(frame,line,x)\nend",StringComparison.Ordinal);
                    Need(end>0,"host");
                    File.WriteAllText("test-host.lua",lua.Substring(0,end)+"return cn8Tip(frame,line,x)\nend\nreturn cn51Tip",new UTF8Encoding(false));
                }
            }
        }
    }
}
