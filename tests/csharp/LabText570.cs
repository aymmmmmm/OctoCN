using System;
using System.IO;
using System.Text;
using System.Linq;

internal sealed partial class Installer {
    // Exercise the packaged provider and rule injector without any live game file.
    // The surrounding Blizzard loader and the four carrier scripts are synthetic.
    public static int Main(){
        try{ Exercise(); return 0; }
        catch(Exception e){ Console.WriteLine(e);return 1; }
    }
    static void Exercise(){
        Console.OutputEncoding=new UTF8Encoding(false);
        Need(new DirectoryInfo(Environment.CurrentDirectory).Name=="Octo56-audit-"+File.ReadAllText(".owner"),"isolation");
        var p=NativePayloadData.Parse(File.ReadAllBytes("payload.bin"));
        var u=p.UiScripts.Single(t=>t.IsHost && t.Fid==5613055);
        Console.WriteLine("tables "+p.Db2Tables.Count+" rows "+p.Db2Tables.Sum(t=>t.RowsByKey==null?0:t.RowsByKey.Count)+" scripts "+p.UiScripts.Count+" embedded "+p.EmbeddedAssets.Count);
        Need(p.UiScripts.Count==45 && p.Db2Tables.Count==252 && p.Db2Tables.Sum(t=>t.RowsByKey==null?0:t.RowsByKey.Count)==227193 && p.UiScripts.All(t=>t.Hunks.Length>0),"payload counts");
        var utf=new UTF8Encoding(false,true);
        string prefix=u.Hunks[0].CoreNew;
        Console.WriteLine("provider "+prefix.Length+" context "+u.Hunks[0].CtxNew.Length+" prefix "+u.HostProviderPrefixBytes);
        Need(prefix.StartsWith("local cn52data={}") && prefix.Contains("local function cn51Tip("),"missing provider");
        string dummy=@"TooltipDataHandlerMixin={}
function TooltipDataHandlerMixin:AddLineDataText(lineData)
    "+StockLine+@"
    GameTooltip_AddColoredLine(self,leftText)
end
function AddTooltipDataAccessor(getter)
    return function(self,...)
        return self:ProcessInfo({getterName=getter,getterArgs={...}})
    end
end";
        File.WriteAllText("host-stock.lua",dummy,utf);
        var input=utf.GetBytes(prefix+"\n"+dummy.Replace(StockLine,PatchedLine));
        var carriers=new byte[][]{new byte[0],new byte[0],new byte[0],new byte[0]};
        foreach(var on in new[]{true,false}){
            var expanded=LuaPatcher.Tooltip556(input,on);
            var parts=TipParts(utf.GetBytes(dummy),expanded,carriers);
            Need(parts!=null && parts.Length==5 && utf.GetString(parts[4]).Contains("OctoCN565Tip"),"split");
            for(int i=0;i<4;i++)File.WriteAllBytes((on?"part":"off")+i+".lua",parts[i]);
            if(on){
                File.WriteAllBytes("host.lua",parts[4]);
                const string end="return cn8Tip(frame,line,x)\nend";
                var original=utf.GetString(expanded);
                int last=original.IndexOf(end,StringComparison.Ordinal);
                Need(last>=0,"dictionary reference");
                File.WriteAllText("previous.lua",original.Substring(0,last+end.Length),utf);
            }
            var text=String.Concat(parts.Take(4).Select(b=>utf.GetString(b)));
            Need(text.Contains("local pluginCompatibility="+(on?"true":"false")+" -- OctoCN5512"),"plugin option");
            File.WriteAllText(on?"test-host.lua":"off.lua",text+"\nreturn OctoCN565Tip",utf);
        }
    }
}
