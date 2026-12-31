using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Reflection;
using System.Collections.Generic;
internal static class SyntheticPhase {
    internal static void Assert(bool ok,string message) { if(!ok) throw new Exception(message); }
    internal static string Make(string mock,int phase,bool sparse=false) {
        int crossFid=982459; byte[] customTextureRaw=new byte[244];
        Encoding.ASCII.GetBytes("WDC5").CopyTo(customTextureRaw,0);
        customTextureRaw[168]=1;customTextureRaw[200]=1;customTextureRaw[132]=(byte)phase;
        Directory.CreateDirectory(Path.Combine(mock,"_forever_"));
        File.WriteAllText(Path.Combine(mock,".octo-forever"),"fixture");
        File.WriteAllText(Path.Combine(mock,"_forever_/Wow.exe"),"fixture");

        Directory.CreateDirectory(Path.Combine(mock,"Data","data"));
        int last=sparse?89:90+phase*4;
        var seed=CascHash.FromHex("d33c856b2c49ce1d9579879ed1000005");
        var store = new OverlayArchiveWriter(mock,new VolumeLayout(seed,last));
        byte[] crossCk, crossEk;
        byte[] crossBlte = BlteCodec.Encode(customTextureRaw, out crossCk, out crossEk);
        store.Add(crossEk, crossBlte);

        byte[] mockRoot;
        using (var ms = new MemoryStream()) {
            ms.Write(Encoding.ASCII.GetBytes("TSFM"), 0, 4);
            ms.Write(BitConverter.GetBytes(24), 0, 4);
            ms.Write(BitConverter.GetBytes(2), 0, 4);
            ms.Write(BitConverter.GetBytes(1), 0, 4);
            ms.Write(BitConverter.GetBytes(1), 0, 4);
            ms.Write(BitConverter.GetBytes(0), 0, 4);
            ms.Write(BitConverter.GetBytes(1), 0, 4);
            ms.Write(BitConverter.GetBytes(2u), 0, 4);
            ms.Write(BitConverter.GetBytes(0u), 0, 4);
            ms.Write(BitConverter.GetBytes(0x02000000u), 0, 4);
            ms.WriteByte(4);
            ms.Write(BitConverter.GetBytes(crossFid), 0, 4);
            ms.Write(crossCk, 0, 16);
            ms.Write(new byte[8], 0, 8);
            mockRoot = ms.ToArray();
        }
        byte[] rootCk, rootEk;
        byte[] rootBlte = BlteCodec.Encode(mockRoot, out rootCk, out rootEk);
        store.Add(rootEk, rootBlte);

        byte[] specBytes = Encoding.ASCII.GetBytes("b:{16K*=z}\0b:{256K*=z}\0");
        byte[] cPage = new byte[4096];
        cPage[0] = 1;
        CascHash.WriteBE32(cPage,2,(uint)customTextureRaw.Length);
        Buffer.BlockCopy(crossCk, 0, cPage, 6, 16);
        Buffer.BlockCopy(crossEk, 0, cPage, 22, 16);
        byte[] ePage = new byte[4096];
        Buffer.BlockCopy(crossEk, 0, ePage, 0, 16);
        ePage[19]=1;CascHash.WriteBE32(ePage,21,(uint)crossBlte.Length);

        byte[] mockEnc;
        using (var ms = new MemoryStream()) {
            ms.Write(new byte[] { (byte)'E', (byte)'N', 1, 16, 16, 0, 4, 0, 4, 0, 0, 0, 1, 0, 0, 0, 1, 0 }, 0, 18);
            byte[] spLen = new byte[4]; CascHash.WriteBE32(spLen, 0, (uint)specBytes.Length);
            ms.Write(spLen, 0, 4);
            ms.Write(specBytes, 0, specBytes.Length);
            ms.Write(crossCk, 0, 16); ms.Write(CascHash.Md5(cPage), 0, 16);
            ms.Write(cPage, 0, 4096);
            ms.Write(crossEk, 0, 16); ms.Write(CascHash.Md5(ePage), 0, 16);
            ms.Write(ePage, 0, 4096);
            mockEnc = ms.ToArray();
        }
        byte[] encCk, encEk;
        byte[] encBlte = BlteCodec.Encode(mockEnc, out encCk, out encEk);
        store.Add(encEk, encBlte);
        byte[] lc,le,tc,te;
        var lang=Tree(new[]{"other"},new[]{crossCk},new[]{crossEk},new[]{244},new[]{crossBlte.Length});
        var lb=BlteCodec.Encode(lang,out lc,out le);store.Add(le,lb);
        var top=Tree(new[]{".root","0000000200000000"},new[]{rootCk,lc},new[]{rootEk,le},new[]{mockRoot.Length,lang.Length},new[]{rootBlte.Length,lb.Length});
        var tb=BlteCodec.Encode(top,out tc,out te);store.Add(te,tb);
        store.Finish();

        var rowsByB = new List<byte[]>[16];
        for (int i = 0; i < 16; i++) rowsByB[i] = new List<byte[]>();
        // Independent dense base geometry. Even a marker-only volume is referenced.
        for(int v=0;v<=last;v++){
            var block=new byte[480];
            for(int slot=0;slot<16;slot++){
                var key=CascHash.FromHex("d33c856b2c49ce1d9579879ed1000005");
                key[14]=(byte)v;key[15]=(byte)((v>>4)^(v&15)^((slot-1)&15)^10);
                Array.Reverse(key);
                long addr=((long)v<<30)+slot*30;
                CascHash.ArchiveHeader(key,0,addr,1).CopyTo(block,slot*30);
                byte[] row=new byte[18];Buffer.BlockCopy(key,0,row,0,9);
                for(int t=13;t>=9;t--){row[t]=(byte)addr;addr>>=8;}
                row[14]=30;rowsByB[slot].Add(row);
            }
            string vp=Path.Combine(mock,"Data/data/data."+v.ToString("D3"));
            if(!File.Exists(vp) || !File.ReadAllBytes(vp).Take(480).SequenceEqual(block) || v%4==0 && new FileInfo(vp).Length>480)
                File.WriteAllBytes(vp,block);
        }
        // Six generations stop at the old boundary. The older copies reach
        // the physical end. Every partially indexed file has a real BLTE row.
        var missing=new[]{4,5,6,11,12,15};
        if(sparse)for(int v=91;v<=102;v++){
            using(var next=new OverlayArchiveWriter(mock,v-1)){
                byte[] blob,ck,ek;int salt=0;
                do{blob=BlteCodec.Encode(Encoding.UTF8.GetBytes("测试卷 "+v+" "+salt++),out ck,out ek);}
                while(missing.Contains(CascHash.Bucket(ek)));
                next.Add(ek,blob);next.Finish();
                foreach(var e in next.Entries)store.Entries.Add(e.Key,e.Value);
            }
        }
        foreach (var item in store.Entries.Values) {
            int b = item.Item3 == 30 ? (int)((item.Item2 & 0x3fffffffL) / 30L) : CascHash.Bucket(item.Item1);
            byte[] r = new byte[18];
            Buffer.BlockCopy(item.Item1, 0, r, 0, 9);
            long a = item.Item2;
            for (int k = 4; k >= 0; k--) { r[9 + k] = (byte)(a & 0xFF); a >>= 8; }
            Buffer.BlockCopy(BitConverter.GetBytes(item.Item3), 0, r, 14, 4);
            rowsByB[b].Add(r);
        }
        for (int b = 0; b < 16; b++) {
            rowsByB[b].Sort((x, y) => CascHash.CompareBytes(x, 0, y, 0, 18));
            byte[] idx = new byte[65536];
            idx[0] = 16; idx[8] = 7; idx[10] = (byte)b; idx[12] = 4; idx[13] = 5; idx[14] = 9; idx[15] = 30;
            Buffer.BlockCopy(BitConverter.GetBytes(0xffc0000000UL),0,idx,16,8);
            Buffer.BlockCopy(BitConverter.GetBytes(CascHash.Lookup3Single(CascHash.Slice(idx,8,16))),0,idx,4,4);
            uint h = 0, l = 0;
            int pos = 40;
            foreach (var r in rowsByB[b]) {
                CascHash.Lookup3(r, 0, 18, ref h, ref l);
                Buffer.BlockCopy(r, 0, idx, pos, 18); pos += 18;
            }
            Buffer.BlockCopy(BitConverter.GetBytes(rowsByB[b].Count * 18), 0, idx, 32, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(h), 0, idx, 36, 4);
            string stem=Path.Combine(mock,"Data","data",b.ToString("x2"));
            if(sparse && missing.Contains(b)){
                File.WriteAllBytes(stem+"00000000.idx",idx);
                Array.Clear(idx,40,idx.Length-40);pos=40;
                foreach(var row in rowsByB[b]){
                    long address=0;
                    for(int j=9;j<14;j++)address=(address<<8)|row[j];
                    if((address>>30)>90)continue;
                    row.CopyTo(idx,pos);pos+=18;
                }
                BitConverter.GetBytes(pos-40).CopyTo(idx,32);
                BitConverter.GetBytes(IndexV7.Rows(idx,pos-40,false)).CopyTo(idx,36);
            }
            File.WriteAllBytes(stem+(sparse?1:phase*4).ToString("x8")+".idx",idx);
        }

        string cfgContent = "# Build Configuration\nroot = " + CascHash.Hex(rootCk) + " " + CascHash.Hex(rootEk) + "\n" +
                            "vfs-root = "+CascHash.Hex(tc)+" "+CascHash.Hex(te)+"\nencoding = " + CascHash.Hex(encCk) + " " + CascHash.Hex(encEk) + "\n";
        byte[] cfgBytes = Encoding.ASCII.GetBytes(cfgContent);
        string bkey = CascHash.Hex(CascHash.Md5(cfgBytes));
        string cfgFile = Path.Combine(mock, "Data", "config", bkey.Substring(0, 2), bkey.Substring(2, 2), bkey);
        Directory.CreateDirectory(Path.GetDirectoryName(cfgFile));
        File.WriteAllBytes(cfgFile, cfgBytes);
        File.WriteAllText(Path.Combine(mock, ".build.info"),
            "Product!STRING:0|Active!DEC:1|Build Key!HEX:16|Tags!STRING:0|Version!STRING:0\n" +
            "wow|1|" + bkey + "|Windows x86_64 CN? enUS text?|11.0.7.99999\n", new UTF8Encoding(phase%2==1));
        return mock;
    }

    static byte[] Tree(string[] names,byte[][] ck,byte[][] ek,int[] raw,int[] packed){
        int eo=46+names.Sum(s=>s.Length+6),co=eo+300,vo=co+65556;
        byte[] t=new byte[vo+12*names.Length];
        Encoding.ASCII.GetBytes("TVFS").CopyTo(t,0);
        t[4]=1;t[5]=46;t[6]=9;t[7]=9;t[11]=7;t[37]=8;
        int i=12;
        foreach(int x in new[]{46,eo-46,vo,t.Length-vo,co,vo-co,0,eo,300}){
            if(i==36){i=38;continue;}CascHash.WriteBE32(t,i,(uint)x);i+=4;
        }
        Encoding.ASCII.GetBytes("b:{16K*=z}\0b:{256K*=z}\0").CopyTo(t,eo);
        int j=46;
        for(i=0;i<names.Length;i++){
            t[j++]=(byte)names[i].Length; Encoding.ASCII.GetBytes(names[i]).CopyTo(t,j);
            j+=names[i].Length;t[j++]=255;CascHash.WriteBE32(t,j,(uint)(i*12));j+=4;
            int p=vo+i*12,c=co+i*36;t[p]=1;
            CascHash.WriteBE32(t,p+5,(uint)raw[i]);t[p+11]=(byte)(36*i);
            Array.Copy(ek[i],0,t,c,9); CascHash.WriteBE32(t,c+9,(uint)packed[i]);
            t[c+14]=11;CascHash.WriteBE32(t,c+15,(uint)raw[i]);ck[i].CopyTo(t,c+19);
        }
        return t;
    }
}
