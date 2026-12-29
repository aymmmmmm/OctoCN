using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

internal sealed partial class Installer {
    // Read sfnt tables without loading a font into the OS. A probe is not a coverage guarantee.
    internal static class FontProbe {
        const string Sample="中文简体汉字体强化拳击技能天赋等级伤害冷却时间概率";
        static int U16(byte[] b,int p){return (b[p]<<8)|b[p+1];}
        static int U32(byte[] b,int p){return checked((int)CascHash.ReadBE32(b,p));}
        static bool Glyph(byte[] b,int p,int end,int code,int count){
            if(p<0 || p>end-8)return false;
            int fmt=U16(b,p), glyph=0;
            if(fmt==4){
                int len=U16(b,p+2),n=U16(b,p+6)/2;
                if(n==0 || len<16+8*n || len>end-p)return false;
                int i=0;
                while(i<n && U16(b,p+14+2*i)<code)i++;
                if(i==n)return false;
                int start=U16(b,p+16+2*n+2*i);
                if(code<start)return false;
                int delta=U16(b,p+16+4*n+2*i);
                int q=p+16+6*n+2*i,off=U16(b,q);
                if(off==0)glyph=(delta+code)&65535;
                else {
                    int a=q+off+2*(code-start);
                    if(a>p+len-2 || a<p+16+8*n)return false;
                    int v=U16(b,a);if(v==0)return false;
                    glyph=(v+delta)&65535;
                }
            }else if(fmt==12 && end-p>=16){
                int len=U32(b,p+4),n=U32(b,p+12);
                if(len<16 || len>end-p || n>(len-16)/12)return false;
                int lo=0,hi=n;
                while(lo<hi){
                    int mid=(lo+hi)/2,q=p+16+12*mid;
                    int a=U32(b,q),z=U32(b,q+4);
                    if(a>code)hi=mid;
                    else if(z<code)lo=mid+1;
                    else{glyph=checked(U32(b,q+8)+(code-a));break;}
                }
            }
            return glyph>0 && glyph<count;
        }
        // -1 unsupported, 0 Latin without Chinese, 1 verified samples, 2 partial.
        internal static int Classify(byte[] b){
            try{
                if(b==null || b.Length<12 || b.Length>67108864 || U32(b,0)!=65536)return -1;
                int n=U16(b,4),c=0,end=0,count=0;
                if(n>256 || 12+16*n>b.Length)return -1;
                for(int i=0;i<n;i++){
                    int h=12+16*i,pos=U32(b,h+8),size=U32(b,h+12);
                    if(pos>b.Length || size>b.Length-pos)return -1;
                    var tag=Encoding.ASCII.GetString(b,h,4);
                    if(tag=="cmap" && size>=4){c=pos;end=c+size;}
                    if(tag=="maxp" && size>=6)count=U16(b,pos+4);
                }
                if(c==0 || count<2 || U16(b,c)!=0)return -1;
                int maps=U16(b,c+2),best=-1;
                if(maps>128 || c+4+maps*8>end)return -1;
                for(int j=0;j<maps;j++){
                    int m=c+4+j*8,platform=U16(b,m),encoding=U16(b,m+2);
                    if(platform!=0 && !(platform==3 && (encoding==1 || encoding==10)))continue;
                    int pos=checked(c+U32(b,m+4));
                    if(!Glyph(b,pos,end,'A',count) || !Glyph(b,pos,end,'0',count))continue;
                    int covered=Sample.Count(ch=>Glyph(b,pos,end,ch,count));
                    if(covered==Sample.Length)return 1;
                    best=Math.Max(best,covered==0?0:2);
                }
                return best;
            }catch(OverflowException){return -1;}
        }
        internal static string External(string path){
            try{
                CheckTree(path);
                var f=new FileInfo(path);
                if(!f.Exists)return null;
                if(f.Length>67108864)return "自定义字体过大，保留未检测";
                int state=Classify(File.ReadAllBytes(path));
                return state==1?"自定义字体，中文抽样通过，已保留":
                    state==0?"自定义字体，未检出样本汉字，已保留":
                    state==2?"自定义字体，仅覆盖部分样本，已保留":"自定义字体，格式未识别，已保留";
            }catch(IOException){return "外部字体读取失败，已保留";}
             catch(UnauthorizedAccessException){return "外部字体访问受限，已保留";}
             catch(InvalidOperationException){return "外部字体路径为链接，已保留";}
        }
    }
    CascRecord ReadFont(CascStoreReader store,Dictionary<string,List<byte[]>> enc,byte[] key,bool normalize,out int state){
        state=-1;
        List<byte[]> keys;
        if(!enc.TryGetValue(CascHash.Hex(key),out keys))return null;
        foreach(byte[] ek in keys){
            IdxLocation loc;
            if(!store.TryGetLocation(CascHash.Slice(ek,0,9),out loc) || loc.Size>67108864)continue;
            try{
                byte[] blob=store.ReadBlob(loc);
                byte[] raw=BlteCodec.Decode(blob,ek,key);
                state=FontProbe.Classify(raw);
                if(normalize && state==1){
                    string memo=AssetKey("font",0,key);
                    Asset cached;
                    if(Reuse(memo,out cached)){
                        var ready=cached.Record(null);ready.ExistingFont=true;return ready;
                    }
                    // Give generated fonts the same verified encoder as generated DB2/UI.
                    byte[] ck,rebuiltKey;
                    var rebuilt=BlteCodec.Encode(raw,out ck,out rebuiltKey);
                    Need(CascHash.BytesEqual(ck,key) && CascHash.BytesEqual(raw,BlteCodec.Decode(rebuilt,rebuiltKey,key)),
                        "字体重新编码后内容发生变化。");
                    var record=new CascRecord{CKey=ck,EKey=rebuiltKey,RawSize=raw.Length,Blob=rebuilt,ExistingFont=true};
                    Remember(memo,record);return record;
                }
                return new CascRecord{CKey=key,EKey=ek,RawSize=raw.Length,cachedBlobSize=blob.Length,ExistingFont=true};
            }catch(InvalidDataException){}catch(IOException){}
        }
        return null;
    }
    // Read a real external TrueType font only for the user's own missing slots.
    // Never write a loose font, load one in the OS, or follow a link.
    CascRecord PlayerFont(string path,bool emit){
        try {
            CheckTree(path);
            var fi=new FileInfo(path);
            if(!fi.Exists || fi.Length<512 || fi.Length>33554432)return null;
            var raw=File.ReadAllBytes(path);
            if(CascHash.ReadBE32(raw,0)!=65536 || FontProbe.Classify(raw)!=1)return null;
            int count=CascHash.ReadBE16(raw,4);
            if(count<8 || count>256 || 12+count*16>raw.Length)return null;
            var tags=new HashSet<string>();
            for(int i=12;i<12+16*count;i+=16){
                var tag=Encoding.ASCII.GetString(raw,i,4);
                long start=CascHash.ReadBE32(raw,i+8),len=CascHash.ReadBE32(raw,i+12);
                if(!tags.Add(tag)||start<12+16*count||start+len>raw.Length||len<=0)return null;
                if(tag=="head" && (len<54 || CascHash.ReadBE32(raw,(int)start+12)!=0x5f0f3cf5))return null;
            }
            if(!new[]{"cmap","head","loca","glyf","hhea","hmtx","maxp","name"}.All(tags.Contains))return null;
            if(!emit)return new CascRecord{CKey=CascHash.Md5(raw),RawSize=raw.Length,ExistingFont=true};
            string memo=AssetKey("user",0,CascHash.Sha256Bytes(raw,0,raw.Length));
            Asset cached;
            if(Reuse(memo,out cached)){var ready=cached.Record(null);ready.ExistingFont=true;return ready;}
            byte[] ck,ek;
            byte[] blob=BlteCodec.Encode(raw,out ck,out ek);
            if(!CascHash.BytesEqual(raw,BlteCodec.Decode(blob,ek,ck)))return null;
            var record=new CascRecord{CKey=ck,EKey=ek,RawSize=raw.Length,Blob=blob,ExistingFont=true};
            Remember(memo,record);return record;
        }catch(IOException){return null;}catch(UnauthorizedAccessException){return null;}
        catch(InvalidOperationException){return null;}catch(InvalidDataException){return null;}
    }
    void MapFonts(CascStoreReader store, DynamicMergePlan mp,Dictionary<string,List<byte[]>> enc,bool emit,int mode=0){
        Need(mode>=0 && mode<=3,"未知字体策略。");
        string folder=Path.Combine(Root,"_forever_","Fonts");
        string playerName=null; CascRecord player=null;
        if(mode==0){
            foreach(string file in new[]{"FRIZQT__.TTF","ARIALN.TTF","MORPHEUS.TTF","SKURRI.TTF"}){
                player=PlayerFont(Path.Combine(folder,file),emit);
                if(player!=null){playerName=file;break;}
            }
        }
        int[] chinese={615974,615964,615970};
        var sources=new Dictionary<int,CascRecord>();
        if(mode!=3 && player==null)foreach(int source in chinese){
            byte[] key;int status;
            if(!mp.LiveEnCKeyByFid.TryGetValue(source,out key))continue;
            var record=ReadFont(store,enc,key,emit,out status);
            if(record!=null && status==1)sources[source]=record;
        }
        Action<int,string,string,int> bind=(id,file,expected,preferred)=>{
            var external=FontProbe.External(Path.Combine(folder,file));
            string label=file+"  ";
            if(external!=null){
                mp.FontReport.Add(label+external);
                if(external.Contains("抽样通过"))mp.CoveredFonts++;
                return;
            }
            byte[] prior;
            if(!mp.LiveEnCKeyByFid.TryGetValue(id,out prior)){
                mp.FontReport.Add(label+"英文分支缺少对应 ID，保留原版");return;
            }
            bool changed=CascHash.Hex(prior)!=expected;
            if(changed || mode==1 || mode==3){
                int status;
                var target=ReadFont(store,enc,prior,false,out status);
                if(target==null || status<0){mp.FontReport.Add(label+"内容变化且无法验证，保留原版");return;}
                if(status==1){mp.CoveredFonts++;mp.FontReport.Add(label+"内置字体已含中文样本，直接沿用");return;}
                if(status==2){mp.FontReport.Add(label+"内置字体仅覆盖部分样本，保留原版");return;}
            }
            if(mode==3){mp.FontReport.Add(label+"按选择保留原字体");return;}
            if(player!=null){
                mp.FontReport.Add(label+"空缺槽位使用玩家字体 "+playerName+" 的本地副本");
                mp.Fonts++;mp.CoveredFonts++;
                if(emit)mp.ChangedDb2AndAssets.Add(id,new CascRecord{OldCKey=prior,CKey=player.CKey,EKey=player.EKey,RawSize=player.RawSize,Blob=player.Blob,ExistingFont=true});
                return;
            }
            int selected=sources.ContainsKey(preferred)?preferred:chinese.FirstOrDefault(k=>sources.ContainsKey(k));
            if(selected==0){mp.FontReport.Add(label+"未找到通过字形及资源校验的中文字体，保留原版");return;}
            var r=sources[selected];
            if(emit)mp.ChangedDb2AndAssets.Add(id,new CascRecord{OldCKey=prior,CKey=r.CKey,EKey=r.EKey,RawSize=r.RawSize,Blob=r.Blob,ExistingFont=true});
            mp.Fonts++;mp.CoveredFonts++;
            mp.FontReport.Add(label+(changed?"已适配变更的内置西文字体，":"")+(selected==preferred?"映射":"备用映射")+"至中文字体 "+selected);
        };
        bind(615958,"ARIALN.TTF","1cff9f0f000906d82ff543eb55dfbad0",615964);
        bind(615960,"FRIZQT__.TTF","87cd491cd119e8c7aa48b562d7482ed8",615974);
        bind(615961,"SKURRI.TTF","9b04112f0c7b542b871af9c9dbad0527",615970);
        bind(615962,"MORPHEUS.TTF","80adc70be5cf295215e9d0c7dcee3798",615974);
    }
}
