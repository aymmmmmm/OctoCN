using System;
using System.Text;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.IO;

internal static partial class Wdc5Merger {
    // Supplement, never replace, the previous dictionary. Exact ID, column and text required.
    internal static bool SelectTranslation(int fid,uint id,byte col,MD5 md5,string text,ref Db2RowTranslation tr) {
        if(MatchesSourceString(md5,text,tr))return true;
        if(fid!=1261604)return false;
        string zh=null;
        if(id==171 && col==0 && text=="Fish Bag")zh="鱼袋";
        if(id==179 && col<=1 && text=="Meat Bag")zh="肉袋";
        if(zh==null)return false;
        tr=new Db2RowTranslation{RowId=id,ColOrd=col,ZhText=zh};
        return true;
    }
    internal static ushort[] Relocate(Db2TableSpec spec,byte[] d,MD5 md5){
        if(spec.Mode!=1 || spec.RowsByKey==null || spec.TextCols.Length==0 || spec.TextCols.Length>32 ||
            d.Length<244 || U32(d,200)!=1 || U64(d,204)!=0 || U32(d,224)!=0 || U32(d,236)!=0 ||
            U32(d,168)!=1 || (U16(d,172)&1)!=0)return null;
        int count=(int)U32(d,176),off=(int)U32(d,212),n=(int)U32(d,216),stride=(int)U32(d,144);
        int idCol=U16(d,174), textSize=(int)U32(d,220);
        bool external=(U16(d,172)&4)!=0;
        if(count<1 || count>512 || n<4 || n>2000000 || stride<4 || off<244+28*count ||
           n!=U32(d,136) || textSize<1 || off+(long)n*stride+textSize+(external?4L*n:0)>d.Length ||
           U32(d,228)!=(external?n*4:0) || (!external && (idCol>=count || idCol!=spec.ExpectedIdCol)))return null;
        int pool=off+n*stride, end=pool+textSize, meta=244+count*4;
        var ids=new uint[n];
        var distinct=new HashSet<uint>();
        if(!external && (U32(d,meta+idCol*24+8)!=0 || U16(d,meta+idCol*24+2)!=32 ||
            U16(d,meta+idCol*24)%8!=0 || U16(d,meta+idCol*24)/8+4>stride))return null;
        for(int j=0;j<n;j++){
            ids[j]=external?U32(d,end+4*j):U32(d,off+j*stride+U16(d,meta+idCol*24)/8);
            if(!distinct.Add(ids[j]))return null;
        }
        var cols=new ushort[spec.TextCols.Length];
        var used=new HashSet<int>();
        var utf=new UTF8Encoding(false,true);
        long budget=4000000;
        for(byte k=0;k<cols.Length;k++){
            int found=-1,bit=-1;
            for(int c=0;c<count;c++){
                int pos=meta+24*c,start=U16(d,pos);
                if((!external && c==idCol) || start%8!=0 || start/8+4>stride || U16(d,pos+2)!=32 ||
                    U32(d,pos+4)!=0 || U32(d,pos+8)!=0)continue;
                bool overlap=false;
                for(int u=0;u<count;u++){
                    int other=U16(d,meta+24*u),width=U16(d,meta+24*u+2);
                    if(u!=c && width!=0 && other<start+32 && other+width>start){overlap=true;break;}
                }
                if(overlap)continue;
                bool valid=true;
                var matches=new HashSet<string>(StringComparer.Ordinal);
                for(int j=0;j<n;j++){
                    if(--budget<0)return null;
                    int at=off+stride*j+start/8;
                    long rel=BitConverter.ToInt32(d,at);
                    if(rel==0)continue;
                    long loc=at+rel;
                    if(loc<pool||loc>=end){valid=false;break;}
                    int nul=Array.IndexOf(d,(byte)0,(int)loc,Math.Min(65536,end-(int)loc));
                    if(nul<0){valid=false;break;}
                    Db2RowTranslation tr;
                    if(!spec.RowsByKey.TryGetValue(((ulong)ids[j]<<8)|k,out tr))continue;
                    string text;
                    try{text=utf.GetString(d,(int)loc,nul-(int)loc);}catch(DecoderFallbackException){valid=false;break;}
                    if(text.Trim().Length!=0 && Md5U64(md5,text)==tr.OrigEnMd5) matches.Add(text);
                }
                if(!valid || matches.Count<4)continue;
                if(found!=-1)return null;
                found=c;bit=start;
            }
            if(found<0 || !used.Add(bit))return null;
            cols[k]=(ushort)found;
        }
        return cols;
    }
}
