using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;

internal sealed partial class Installer {
    // All five sites are in Blizzard_SharedXMLGame. Only append after audited
    // stock code. No new TOC, dependency, loadstring, hook or registration.
    static readonly int[] TipSites={5613856,5612373,5614103,5613209,5612503};
    static readonly string[] TipKeys={
        "200bf5ee81082df6fa34aafd6b6523da","5ef103fc2c1be4796779f0b4b151ad9d",
        "5995c15891f0fb8b8e284b2a2c8f429c","655cdcb94e0a95fe6d38b21f360de680",
        "787aad3ede13ce0164c25c38740b5559"
    };
    static readonly string[] TipValues={"cn52data",
        "cn52names,cn52setIndex,cn52sets,cn52goals,cn52multi,cn52prior,cn52progress","cn52story"};
    const string StockLine="local leftText = lineData.leftText;";
    const string PatchedLine="local leftText = cn51Tip(self,lineData,lineData.leftText);";
    const string TipGuard=StockLine+@"
    local translate = octo565Scope.OctoCN565Tip
    if type(translate)=='function' then
        local ok,value=pcall(translate,self,lineData,leftText)
        if ok and type(value)=='string' then leftText=value end
    end";
    // WoW supplies the same private namespace to scripts in one addon.
    // A missing provider leaves even the original line value intact.
    const string Scope565="local _,octo565Scope=...\nif type(octo565Scope)~='table' then octo565Scope=_G end\n";
    static byte[][] TipParts(byte[] stock,byte[] translated,byte[][] carriers){
        if(translated==null || carriers.Length!=4)return null;
        var utf=new UTF8Encoding(false,true);
        var live=utf.GetString(stock);
        var text=utf.GetString(translated);
        var suffix=live.Replace(StockLine,PatchedLine);
        int line=live.IndexOf(StockLine,StringComparison.Ordinal);
        if(line<0 || line!=live.LastIndexOf(StockLine,StringComparison.Ordinal) ||
            !text.EndsWith(suffix,StringComparison.Ordinal) || !text.StartsWith("local cn52data={}",StringComparison.Ordinal))return null;
        int stop=text.Length-suffix.Length;
        int[] pos={0,text.IndexOf("\nlocal cn52names={}",StringComparison.Ordinal)+1,
            text.IndexOf("\nlocal cn52story={",StringComparison.Ordinal)+1,
            text.IndexOf("\nlocal function cn8Public(x)",StringComparison.Ordinal)+1,stop};
        var result=new byte[5][];
        for(int i=0;i<4;i++){
            if(pos[i+1]<=pos[i])return null;
            string part=text.Substring(pos[i],pos[i+1]-pos[i]);
            var block=new StringBuilder("\ndo\n"+Scope565+"pcall(function()\n");
            if(i==3){
                for(int j=0;j<3;j++){
                    string field="octo565Scope.OctoCN565Data"+j;
                    block.Append("local data"+j+"="+field+"\n"+field+"=nil\n");
                }
                block.Append("if not (data0 and data1 and data2) then return end\n");
                for(int j=0;j<3;j++)
                    block.Append("local "+TipValues[j]+"="+String.Join(",",TipValues[j].Split(',').Select((n,k)=>"data"+j+"["+(k+1)+"]"))+"\n");
            }
            block.Append(part);
            block.Append(i==3?"\nocto565Scope.OctoCN565Tip=cn51Tip\n":
                "\nocto565Scope.OctoCN565Data"+i+"={"+TipValues[i]+"}\n");
            block.Append("end)\nend\n");
            result[i]=carriers[i].Concat(utf.GetBytes(block.ToString())).ToArray();
            if(result[i].Length>7*1024*1024)return null;
        }
        result[4]=utf.GetBytes(Scope565+live.Replace(StockLine,TipGuard));
        return result;
    }
    static byte[] IsolateTooltip(CascStoreReader store,DynamicMergePlan mp,Dictionary<string,List<byte[]>> enc,
                                  byte[] stock,byte[] translated,bool emit){
        if(translated==null)return null;
        var ids=new List<int>();
        var carriers=new List<byte[]>();
        for(int i=0;i<TipSites.Length && ids.Count<4;i++){
            int id=TipSites[i];
            byte[] ck;
            List<byte[]> keys;
            if(!mp.LiveEnCKeyByFid.TryGetValue(id,out ck) || CascHash.Hex(ck)!=TipKeys[i] ||
               !enc.TryGetValue(TipKeys[i],out keys))continue;
            foreach(var key in keys){
                IdxLocation loc;
                if(!store.TryGetLocation(CascHash.Slice(key,0,9),out loc) || loc.Size>256*1024)continue;
                try{
                    var raw=BlteCodec.Decode(store.ReadBlob(loc),key,ck);
                    carriers.Add(raw);ids.Add(id);break;
                }catch(InvalidDataException){}
            }
        }
        var parts=TipParts(stock,translated,carriers.ToArray());
        if(parts==null)return null;
        if(emit)for(int i=0;i<4;i++){
            byte[] ck,ek;
            var blob=BlteCodec.Encode(parts[i],out ck,out ek);
            mp.SharedUi.Add(ids[i],new CascRecord{OldCKey=mp.LiveEnCKeyByFid[ids[i]],CKey=ck,EKey=ek,
                Blob=blob,RawSize=parts[i].Length});
        }
        mp.Notes.Add("提示框词库分离至 4 个已核对脚本，保留原始初始化顺序。");
        return parts[4];
    }
}
