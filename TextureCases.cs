using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Reflection;
using System.Collections.Generic;
internal static class TextureCases {
    static void Assert(bool ok,string message) { if(!ok) throw new Exception(message); }
    static string Make(string mock,int crossFid,byte[] customTextureRaw) {
        Directory.CreateDirectory(Path.Combine(mock,"Data","data"));
        var store = new OverlayArchiveWriter(mock,-1);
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
            ms.Write(BitConverter.GetBytes(64u), 0, 4);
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

        byte[] specBytes = Encoding.ASCII.GetBytes("b:256K*=z\0");
        byte[] cPage = new byte[4096];
        cPage[0] = 1;
        CascHash.WriteBE32(cPage,2,(uint)customTextureRaw.Length);
        Buffer.BlockCopy(crossCk, 0, cPage, 6, 16);
        Buffer.BlockCopy(crossEk, 0, cPage, 22, 16);
        byte[] ePage = new byte[4096];
        Buffer.BlockCopy(crossEk, 0, ePage, 0, 16);
        CascHash.WriteBE32(ePage,21,(uint)crossBlte.Length);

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
        store.Finish();

        var rowsByB = new List<byte[]>[16];
        for (int i = 0; i < 16; i++) rowsByB[i] = new List<byte[]>();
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
            uint h = 0, l = 0;
            int pos = 40;
            foreach (var r in rowsByB[b]) {
                CascHash.Lookup3(r, 0, 18, ref h, ref l);
                Buffer.BlockCopy(r, 0, idx, pos, 18); pos += 18;
            }
            Buffer.BlockCopy(BitConverter.GetBytes(rowsByB[b].Count * 18), 0, idx, 32, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(h), 0, idx, 36, 4);
            File.WriteAllBytes(Path.Combine(mock, "Data", "data", b.ToString("x2") + "00000001.idx"), idx);
        }

        string cfgContent = "# Build Configuration\nroot = " + CascHash.Hex(rootCk) + " " + CascHash.Hex(rootEk) + "\n" +
                            "encoding = " + CascHash.Hex(encCk) + " " + CascHash.Hex(encEk) + "\n";
        byte[] cfgBytes = Encoding.ASCII.GetBytes(cfgContent);
        string bkey = CascHash.Hex(CascHash.Md5(cfgBytes));
        string cfgFile = Path.Combine(mock, "Data", "config", bkey.Substring(0, 2), bkey.Substring(2, 2), bkey);
        Directory.CreateDirectory(Path.GetDirectoryName(cfgFile));
        File.WriteAllBytes(cfgFile, cfgBytes);
        File.WriteAllText(Path.Combine(mock, ".build.info"),
            "Product!STRING:0|Active!DEC:1|Build Key!HEX:16|Tags!STRING:0|Version!STRING:0\n" +
            "wow|1|" + bkey + "|Windows x86_64 CN? zhCN text?|11.0.7.99999\n", Encoding.UTF8);
        return mock;
    }
    static void Probe(string root,byte[] raw,int id,bool cross,bool wanted) {
        string donor=Make(Path.Combine(root,"donor"),id,raw);
        byte[] ck,ek;
        byte[] blob=BlteCodec.Encode(raw,out ck,out ek);
        var app=new Installer(root,"unused",null){ Donor=donor };
        var data=new NativePayloadData();
        var entry=new NativePayloadData.DonorAssetItem{
            PreferredEKey=cross?new byte[16]:ek,OrigZhCKey=ck,BlteSize=blob.Length,
            BlteSha256=CascHash.Sha256Bytes(blob,0,blob.Length),ZhRawSize=0,
            Fids=new[]{new FallbackSpec{Fid=id,Mode=2,EnCKey=new byte[16]}}};
        data.DonorAssets.Add(entry);
        var m=typeof(Installer).GetMethod("ProbeDonor",BindingFlags.NonPublic|BindingFlags.Instance);
        var res=m.Invoke(app,new object[]{data,new Action<int,string>((a,b)=>{})});
        int exact=(int)res.GetType().GetField("ExactMatches").GetValue(res);
        int other=(int)res.GetType().GetField("CrossVersionFidMatches").GetValue(res);
        string label="fid="+id+" cross="+cross+" exactHits="+exact+" crossHits="+other;
        Console.WriteLine(label);
        Assert(exact==(wanted&&!cross?1:0) && other==(wanted&&cross?1:0),label);
        if(wanted&&!cross){
            Assert(entry.ZhRawSize==raw.Length,"missing decoded size");
            Func<byte[]> noRead=()=>{throw new Exception("unexpected donor reread");};
            Assert(app.ExactTexture(0,entry,noRead).SequenceEqual(blob),"validated art memo");
            typeof(Installer).GetMethod("SaveAssets",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(app,null);
            app=new Installer(root,"unused",null){Donor=donor};
            typeof(Installer).GetMethod("LoadAssets",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(app,null);
            m.Invoke(app,new object[]{data,new Action<int,string>((a,b)=>{})});
            Assert(app.ReusedAssets==1 && app.ExactTexture(0,entry,noRead).SequenceEqual(blob),"cached exact source");
            app.ExactTexture(0,entry,noRead)[0]^=1;
            bool fallback=false;
            Assert(app.ExactTexture(0,entry,()=>{fallback=true;return blob;}).SequenceEqual(blob) && fallback,"cache mismatch fallback");
            Console.WriteLine("OK exact texture cache + fallback");
        }
    }
    public static void Main(string[] args) {
        var root=args[0];
        int n=0;
        foreach(int size in new[]{450,1577}) {
            int id=size==450?7928017:8208798;
            var db=new byte[size];
            Encoding.ASCII.GetBytes("WDC5").CopyTo(db,0);
            db[168]=16;
            bool stopped=false;
            try{Installer.VerifyTable(db,id);}catch(InvalidOperationException){stopped=true;}
            Assert(stopped,"foreign locale");
            foreach(bool cross in new[]{false,true})Probe(Path.Combine(root,(++n).ToString()),db,id,cross,false);
            db[168]=1;
            Installer.VerifyTable(db,id);
            Assert(!Installer.IsTexture(db),"English WDC5 mistaken for image");
        }
        byte[] image=new byte[152];
        Encoding.ASCII.GetBytes("BLP2").CopyTo(image,0);
        image[4]=1; image[8]=3; image[12]=1;image[16]=1;image[20]=148;image[84]=4;
        foreach(bool cross in new[]{false,true})Probe(Path.Combine(root,(++n).ToString()),image,615001,cross,true);
        image[84]=5;
        Assert(!Installer.IsTexture(image),"out of bounds mip accepted");
        var fb=new FallbackSpec{ Mode=2,EnCKey=new byte[16] };
        Assert(Installer.CanBindTexture(fb,new byte[16]),"identical key skipped");
        byte[] diff=new byte[16];diff[0]=1;
        Assert(!Installer.CanBindTexture(fb,diff),"hotfixed asset overwritten");
        fb.Mode=0; Assert(!Installer.CanBindTexture(fb,new byte[16]),"missing reference");
        var native=NativePayloadData.Parse(File.ReadAllBytes("payload.bin"));
        int textures=0;
        foreach(var a in native.EmbeddedAssets) {
            int len;
            if(Installer.AcceptTexture(a.Blte,a.EKey,a.ZhCKey,out len))textures++;
        }
        Console.WriteLine("validated embedded textures: "+textures);
        Assert(textures==43,"embedded BLP2 count");
        int tables=0;
        foreach(var t in native.Db2Tables) {
            if(t.Mode!=2||t.Fid==1045411)continue;
            byte[] raw;
            try{raw=BlteCodec.Decode(t.DonorBlob,t.DonorZhEKey,t.DonorZhCKey);}catch(InvalidDataException){continue;}
            Assert(!Installer.IsTexture(raw),"table accepted as image");
            BitConverter.GetBytes(1u).CopyTo(raw,168);
            if(raw.Length<244)Assert(BitConverter.ToUInt32(raw,200)==0,"truncated sections");
            Installer.VerifyTable(raw,t.Fid);
            tables++;
        }
        Console.WriteLine("validated static tables: "+tables);
        Assert(tables==133,"static DB2 count");
    }
}
