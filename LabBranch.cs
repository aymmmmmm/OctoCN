// Console audit of both installed trees, invoked only by LabInstall.
using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Collections.Generic;
using System.Text;
internal sealed partial class Installer {
    const int District=8208798;
    static void Say(string s){ Log(s); }
    sealed class Probe {
        public int Id;
        public byte[] CK,EK,Pref;
        public int Packed,Raw;
        public IdxLocation Loc;
        public string Route="no-route",Result="missing",Table="",Layout="",Locale="",Sha="",Other="",Stored="",Error="";
        public uint Mask;
    }
    static string Key(byte[] b){return b==null?"":CascHash.Hex(b);}
    static string H(byte[] b,int p){return BitConverter.ToUInt32(b,p).ToString("X8");}
    static bool Accept(byte[] b,int id,LanguageBranch l){
        try{VerifyTable(b,id,l);return true;}catch(InvalidOperationException){return false;}
    }
    static void DistrictProbe(Probe row,byte[] raw){
        Need(row.Table=="45952E6E" && row.Layout=="87BD1F4D" && BitConverter.ToUInt32(raw,136)==6,"district identity");
        string mode=Accept(raw,District,LanguageBranch.English)?"enUS":"zhCN";
        string digest=Key(row.CK);
        Need(digest==(mode=="enUS"?"8e17cfb08379688c4616db4fd3f0def5":"8325f8a6fbeed1e7e198fac4310451f2"),"district content");
        int start=BitConverter.ToInt32(raw,212);
        var text=new List<string>();
        for(int i=0;i<6;i++){
            int ptr=start+i*20,rel=BitConverter.ToInt32(raw,ptr);
            if(rel==0){text.Add("-");continue;}
            int end=Array.IndexOf(raw,(byte)0,ptr+rel);
            Need(end>ptr+rel,"district label");
            text.Add(new UTF8Encoding(false,true).GetString(raw,ptr+rel,end-ptr-rel));
        }
        string label=String.Join("/",text);
        Say("district "+mode+" "+digest+" "+row.Locale+" "+label);
        var log=new List<string>();
        foreach(uint val in new uint[]{0,1,16,2,64,17,UInt32.MaxValue}){
            var copy=(byte[])raw.Clone();
            BitConverter.GetBytes(val).CopyTo(copy,168);
            foreach(var b in new[]{LanguageBranch.English,LanguageBranch.Chinese}){
                bool ok=Accept(copy,District,b);
                Need(ok==(b.Table==val),"locale mismatch gate");log.Add(mode+","+val+","+b.Code+","+(ok?"accept":"reject"));
            }
        }
        foreach(var bytes in new[]{new byte[0],raw.Take(203).ToArray(),raw.Take(204).ToArray()}){
            Need(!Accept(bytes,District,LanguageBranch.English) && !Accept(bytes,District,LanguageBranch.Chinese),"truncated table");
        }
        File.WriteAllLines(phase+"-"+mode+"-gate.csv",new[]{"source,fixture_marker,requested,result"}.Concat(log));
        File.WriteAllText(phase+"-"+mode+"-district.txt",label,new UTF8Encoding(false));
    }
    static void ReadBranch(CascStoreReader live,byte[] data,byte[] top,byte[] enc,LanguageBranch branch){
        byte[] key;
        byte[] tree=TvfsBuilder.Branch(live,top,branch,out key);
        var slots=RootBuilder.Slots(data,branch);
        var targets=new Dictionary<int,Probe>();
        var paths=new Dictionary<string,Probe>(StringComparer.Ordinal);
        foreach(var item in slots){
            int id=item.Key;
            var slot=item.Value;
            if(slot.Flag(data)!=16 && id!=5612369 && id!=5612756 && id!=5613055 && id!=13200621 && id!=ComponentFile)continue;
            var t=new Probe{Id=id,Mask=slot.Mask(data),CK=slot.Key(data)};
            targets.Add(id,t);paths.Add(RootBuilder.VName(id,t.CK),t);
        }
        int width=TvfsBuilder.SpecWidth(tree);
        TvfsBuilder.WalkTvfsAny(tree,(path,p,c,x,y)=>{
            Probe t;
            if(!paths.TryGetValue(path,out t))return;
            Need(t.Pref==null && CascHash.BytesEqual(CascHash.Slice(tree,c+17+width,16),t.CK),"route conflict "+t.Id);
            t.Pref=CascHash.Slice(tree,c,9); t.Packed=checked((int)CascHash.ReadBE32(tree,c+9));
            t.Raw=checked((int)CascHash.ReadBE32(tree,c+15));
            t.Route="not-local";
        });
        var all=CascStoreReader.ParseEncodingCKeys(enc,new HashSet<string>(targets.Values.Select(t=>Key(t.CK))));
        foreach(var t in targets.Values){
            List<byte[]> choices;
            if(!all.TryGetValue(Key(t.CK),out choices))continue;
            foreach(var ek in choices){
                byte[] p=CascHash.Slice(ek,0,9);
                if(t.Pref!=null && !CascHash.BytesEqual(t.Pref,p))continue;
                IdxLocation loc;
                if(!live.TryGetLocation(p,out loc))continue;
                t.EK=ek;t.Loc=loc;t.Route=t.Pref==null?"encoding-only":"direct";break;
            }
        }
        foreach(var t in targets.Values.Where(t=>t.EK!=null).OrderBy(t=>t.Loc.Volume).ThenBy(t=>t.Loc.Offset)){
            byte[] stored=live.ReadBlob(t.Loc,t.Pref==null?-1:t.Packed);
            t.Stored=CascHash.Sha256Hex(stored);
            byte[] raw;
            try{raw=BlteCodec.Decode(stored,t.EK,t.CK);}
            catch(InvalidDataException ex){
                t.Result="unreadable";t.Error=ex.Message.Replace(","," ").Replace("\r"," ").Replace("\n"," ");continue;
            }
            t.Sha=CascHash.Sha256Hex(raw);
            if(t.Pref!=null)Need(raw.Length==t.Raw,"span length "+t.Id);
            if(t.Id==5612369 || t.Id==5612756 || t.Id==5613055 || t.Id==13200621 || t.Id==ComponentFile){
                t.Result="ui";
                var body=Encoding.UTF8.GetString(raw);
                if(t.Id==5612369)t.Result=body.Contains("UI_LOCALE = \"enUS\";")?"enUS-ui":(body.Contains("UI_LOCALE = \"zhCN\";")?"zhCN-ui":"unknown-ui");
                if(t.Id==5612756)t.Result=body.Contains("SetText(\"账号\")")?"login-cn":"login-other";
                if(t.Id==5613055)t.Result=body.Contains("local pluginCompatibility=")?"host-cn":"host-other";
                if(t.Id==13200621)t.Result=body.Any(c=>c>='\u4e00' && c<='\u9fff')?"appearance-cn":"appearance-other";
                continue;
            }
            Need(raw.Length>=204 && Encoding.ASCII.GetString(raw,0,4)=="WDC5","table format "+t.Id);
            t.Table=H(raw,152);t.Layout=H(raw,156);
            uint u=BitConverter.ToUInt32(raw,168);
            t.Locale=u.ToString();
            t.Result=u==UInt32.MaxValue?"neutral":u==branch.Table?"localized":"foreign";
            if(t.Result!="neutral"){
                bool accepted=Accept(raw,t.Id,branch);
                var other=branch==LanguageBranch.English?LanguageBranch.Chinese:LanguageBranch.English;
                t.Other=Accept(raw,t.Id,other)?"accept":"reject";
                Need(accepted==(t.Result=="localized"),"schema check "+t.Id);
            }
            if(t.Id==District)DistrictProbe(t,raw);
        }
        Need(targets.ContainsKey(District),"missing district ID");
        File.WriteAllLines(phase+"-"+branch.Code+".csv",new[]{"fid,mask,route,status,locale,table,layout,opposite,ck,ek,sha256,stored_sha256,error"}.Concat(
            targets.Values.OrderBy(t=>t.Id).Select(t=>String.Join(",",t.Id,t.Mask,t.Route,t.Result,t.Locale,t.Table,t.Layout,t.Other,Key(t.CK),Key(t.EK),t.Sha,t.Stored,t.Error))));
        Say("scan "+branch.Code+" "+String.Join(" ",targets.Values.GroupBy(v=>v.Result).Select(g=>g.Key+"="+g.Count()))+" tree="+Key(key));
    }
    static void Scan(string root,string label){
        phase=label;
        using(var live=new CascStoreReader(root,false)){
            Say("tags="+live.Tags+" build="+live.BuildKey);
            var data=live.ReadManifest("root");var top=live.ReadManifest("vfs-root");var enc=live.ReadManifest("encoding");
            ReadBranch(live,data,top,enc,LanguageBranch.English);
            ReadBranch(live,data,top,enc,LanguageBranch.Chinese);
        }
    }
}
