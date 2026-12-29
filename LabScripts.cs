using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
internal sealed partial class Installer {
    static byte[] Utf(string x){return new UTF8Encoding(false).GetBytes(x);}
    public static void Main(string[] args){
        Console.OutputEncoding=new UTF8Encoding(false);
        Need(File.Exists(".owner") && File.ReadAllText(Path.Combine(args[0],"_forever_/Wow.exe"))=="fixture","isolated");
        var native=NativePayloadData.Parse(File.ReadAllBytes("payload.bin"));
        using(var s=new CascStoreReader(Path.Combine(Directory.GetParent(args[0]).FullName,"reference"),false,args[0],true)){
            var keys=EnglishKeys(s.ReadManifest("root"),new HashSet<int>(native.UiScripts.Select(u=>u.Fid)));
            var enc=CascStoreReader.ParseEncodingCKeys(s.ReadManifest("encoding"),new HashSet<string>(keys.Values.Select(CascHash.Hex)));
            foreach(var u in native.UiScripts){
                var ck=keys[u.Fid];
                byte[] raw=null;
                foreach(var ek in enc[CascHash.Hex(ck)]){
                    IdxLocation loc;
                    if(!s.TryGetLocation(CascHash.Slice(ek,0,9),out loc))continue;
                    raw=BlteCodec.Decode(s.ReadBlob(loc),ek,ck);break;
                }
                Need(raw!=null,"missing");
                string body=Encoding.UTF8.GetString(raw),edited;
                var digest=LuaPatcher.ScopeDigest(u,body,out edited);
                var patched=LuaPatcher.Apply(u,raw);
                Need(patched.Outcome==LuaPatchOutcome.FullPatched,"patch "+u.Fid);
                string next=Encoding.UTF8.GetString(patched.PatchedUtf8);
                Need(digest==null || next==edited,"reference "+u.Fid);
                if(u.Fid==13200621){
                    for(int i=0;i<LuaPatcher.PanelLabels.GetLength(0);i++)
                        next=next.Replace("\""+LuaPatcher.PanelLabels[i,1]+"\"","\""+LuaPatcher.PanelLabels[i,0]+"\"");
                    Need(body==next,"panel changed code");
                }
                var first=u.Hunks[0].CtxOld;
                var tests=new[]{body+body,"--[===[\n"+first+"\n]===]\n"+body,"local text=[===[\n"+first+"\n]===]\n"+body,
                    "--[===[\n"+body+"\n]===]\n","local t=[===[\n"+body+"\n]===]\n","function Foreign560()\n"+body+"\nend\n",body+"\n--[===[\n",
                    Encoding.UTF8.GetString(patched.PatchedUtf8)};
                foreach(var t in tests)
                    Need(LuaPatcher.Apply(u,Utf(t)).Outcome!=LuaPatchOutcome.FullPatched,"unexpected full "+u.Fid+" "+Array.IndexOf(tests,t));
                foreach(var h in u.Hunks)foreach(var prefix in new[]{"--[====[","local dummy=[====["}){
                    var added=body+"\n"+prefix+"\n"+h.CtxOld+"\n]====]\n";
                    Need(LuaPatcher.Apply(u,Utf(added)).Outcome!=LuaPatchOutcome.FullPatched,"duplicate context "+u.Fid);
                }
                bool shifted=LuaPatcher.Apply(u,Utf("-- harmless\n"+body)).Outcome==LuaPatchOutcome.FullPatched;
                if(u.IsHost){
                    var fallback=LuaPatcher.Apply(u,Utf("-- changed\n"));
                    Need(fallback.Outcome==LuaPatchOutcome.HostProviderOnly && fallback.Note.Contains("未安装辅助插件"),"provider");
                    Need(LuaPatcher.Apply(u,fallback.PatchedUtf8).Outcome==LuaPatchOutcome.SkippedKeepOriginal,"double");
                    const string marker="local function cn51Tip(frame,line,x)";
                    const string route="    local localized=cn511Line(data,line,x)";
                    foreach(var t in new[]{next.Replace(route,"--"+route),next.Replace(marker,"--"+marker),
                        "--"+route+"\n"+next,"function BadHost()\n"+next+"\nend\n"})
                        Need(LuaPatcher.Tooltip556(Utf(t))==null,"disabled hook position");
                    var disabled=Encoding.UTF8.GetString(LuaPatcher.Tooltip556(patched.PatchedUtf8,false));
                    int off=disabled.IndexOf("return cn8Tip(frame,line,x)\nend",StringComparison.Ordinal);
                    Need(off>0 && disabled.Contains("local pluginCompatibility=false -- OctoCN5512"),"off");
                    File.WriteAllBytes("off.lua",Utf(disabled.Substring(0,off)+"return cn8Tip(frame,line,x)\nend\nreturn cn51Tip"));
                    var improved=LuaPatcher.Tooltip556(patched.PatchedUtf8);
                    string lua=Encoding.UTF8.GetString(improved);
                    int end=lua.IndexOf("return cn8Tip(frame,line,x)\nend",StringComparison.Ordinal);
                    File.WriteAllBytes("test-host.lua",Utf(lua.Substring(0,end)+"return cn8Tip(frame,line,x)\nend\nreturn cn51Tip"));
                    patched.PatchedUtf8=improved;
                }
                File.WriteAllBytes("before-"+u.Fid+".lua",raw);
                File.WriteAllBytes("after-"+u.Fid+".lua",patched.PatchedUtf8);
                Console.WriteLine(u.Fid+" "+(digest??"-")+" "+shifted+" "+CascHash.Sha256Hex(patched.PatchedUtf8)+" "+u.Hunks.Length);
            }
        }
    }
}
