using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Reflection;
using System.Collections.Generic;
internal static class Phases {
    static void Assert(bool ok,string message) { if(!ok) throw new Exception(message); }
    static string Make(string mock,int phase,bool dual=false) {
        int crossFid=982459; byte[] customTextureRaw=new byte[244];
        Encoding.ASCII.GetBytes("WDC5").CopyTo(customTextureRaw,0);
        customTextureRaw[168]=1;customTextureRaw[200]=1;customTextureRaw[132]=(byte)phase;
        Directory.CreateDirectory(Path.Combine(mock,"_forever_"));
        File.WriteAllText(Path.Combine(mock,".octo-forever"),"fixture");
        File.WriteAllText(Path.Combine(mock,"_forever_/Wow.exe"),"fixture");

        Directory.CreateDirectory(Path.Combine(mock,"Data","data"));
        var store = new OverlayArchiveWriter(mock,90+phase*4);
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
        string localeConfig="";
        if(dual){
            var zh=Tree(new[]{"other-zh"},new[]{crossCk},new[]{crossEk},new[]{244},new[]{crossBlte.Length});
            byte[] zc,ze;
            var zb=BlteCodec.Encode(zh,out zc,out ze);store.Add(ze,zb);
            top=Tree(new[]{".root","0000000200000000","0000004000000000"},new[]{rootCk,lc,zc},new[]{rootEk,le,ze},
                new[]{mockRoot.Length,lang.Length,zh.Length},new[]{rootBlte.Length,lb.Length,zb.Length});
            localeConfig="vfs-73 = "+CascHash.Hex(zc)+" "+CascHash.Hex(ze)+"\n";
        }
        var tb=BlteCodec.Encode(top,out tc,out te);store.Add(te,tb);
        store.Finish();

        var rowsByB = new List<byte[]>[16];
        for (int i = 0; i < 16; i++) rowsByB[i] = new List<byte[]>();
        // Independent dense base geometry. Even a marker-only volume is referenced.
        for(int v=0;v<91+phase*4;v++){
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
            File.WriteAllBytes(Path.Combine(mock, "Data", "data", b.ToString("x2") + (phase*4).ToString("x8")+".idx"), idx);
        }

        string cfgContent = "# Build Configuration\nroot = " + CascHash.Hex(rootCk) + " " + CascHash.Hex(rootEk) + "\n" +
                            "vfs-root = "+CascHash.Hex(tc)+" "+CascHash.Hex(te)+"\nencoding = " + CascHash.Hex(encCk) + " " + CascHash.Hex(encEk) + "\n";
        byte[] cfgBytes = Encoding.ASCII.GetBytes(cfgContent+localeConfig);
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
    static void Reject(Action op){
        try {op();}catch(Exception e){Console.WriteLine("blocked "+e.Message);return;}
        throw new Exception("unexpected success");
    }
    public static void Main(string[] args){try{Check(args);}catch(Exception e){Console.WriteLine(e.Message);Console.WriteLine(e.StackTrace);Environment.ExitCode=1;}}
    static void Columns(){
        var spec=new Db2TableSpec{Mode=1,Fid=999,FieldCount=2,TextCols=new ushort[]{1},RowsByKey=new Dictionary<ulong,Db2RowTranslation>()};
        int start=328,pool=start+48;
        byte[] d=new byte[pool+28];
        Encoding.ASCII.GetBytes("WDC5").CopyTo(d,0);
        Action<int,int> set=(p,v)=>BitConverter.GetBytes(v).CopyTo(d,p);
        set(136,4);set(144,12);set(148,12);set(156,17);set(168,1);set(172,4);set(176,3);set(200,1);
        set(212,start);set(216,4);set(220,12);set(228,16);
        for(int i=0;i<3;i++)set(256+i*24,(32<<16)+32*i);
        using(var md=System.Security.Cryptography.MD5.Create()){
            for(int i=0;i<4;i++){
                int row=start+i*12;
                set(row,4242+i);set(row+8,pool+i*3-row-8);set(pool+12+i*4,i+1);
                string s="A"+i;Encoding.ASCII.GetBytes(s).CopyTo(d,pool+i*3);
                spec.RowsByKey[(ulong)(i+1)<<8]=new Db2RowTranslation{OrigEnMd5=Wdc5Merger.Md5U64(md,s),ZhText="汉"+i};
            }
            var good=Wdc5Merger.ProcessTable(spec,null,d,md);
            Assert(good.AppliedFields==4 && spec.TextCols[0]==1,"relocation "+good.Note);
            for(int i=0;i<4;i++){
                int row=start+i*12,p=row+8;
                Assert(BitConverter.ToInt32(good.RawBytes,row)==4242+i && Encoding.UTF8.GetString(good.RawBytes,p+BitConverter.ToInt32(good.RawBytes,p),4)=="汉"+i,"text or numeric");
                set(row+4,pool+i*3-row-4);
            }
            Assert(Wdc5Merger.ProcessTable(spec,null,d,md).Outcome==Db2MergeOutcome.PassthroughLiveEnglish,"ambiguous");
            var tr=new Db2RowTranslation();
            Assert(!Wdc5Merger.SelectTranslation(1261604,171,0,md,"Other",ref tr)&&Wdc5Merger.SelectTranslation(1261604,171,0,md,"Fish Bag",ref tr)&&tr.ZhText=="鱼袋","delta");
            Console.WriteLine("shifted columns, numeric preservation, ambiguous columns, delta OK");
        }
    }
    static void Check(string[] args){
        Console.OutputEncoding=new UTF8Encoding(false);
        Columns();
        var legacyRoot=Path.GetFullPath("control/cases");
        var legacyApp=new Installer(legacyRoot,Path.GetFullPath("fixture.pkg"),null);
        Assert(legacyApp.EntryForWindow(true)==EntryMode.Legacy,"older transaction");
        legacyApp.Run("restore");
        Assert(!File.Exists(legacyRoot+"/OctoCN-Community553/active.txt") &&
               Directory.GetFiles(legacyRoot+"/Data/data","*.idx").Length==16 &&
               File.ReadAllBytes(legacyRoot+"/Data/data/shmem")[272]==4,"legacy migration");
        Console.WriteLine("5513 restored 553 control after simulated re-download");
        var host=NativePayloadData.Parse(File.ReadAllBytes("payload.bin")).UiScripts.Single(u=>u.IsHost);
        var patched=LuaPatcher.Tooltip556(Encoding.UTF8.GetBytes(host.Hunks[0].CtxNew));
        Assert(patched!=null,"host route");
        string lua=Encoding.UTF8.GetString(patched);
        int end=lua.IndexOf("return cn8Tip(frame,line,x)\nend",StringComparison.Ordinal);
        Assert(end>0,"host end");
        File.WriteAllText("test-host.lua",lua.Substring(0,end)+"return cn8Tip(frame,line,x)\nend\nreturn cn51Tip",new UTF8Encoding(false));
        string root=Make(args[0],1),info=root+"/.build.info",active=root+"/OctoCN-Community5512/active.txt",pending=active.Replace("active.txt","pending.txt");
        int fail=-1;
        var a=new Installer(root,Path.GetFullPath("fixture.pkg"),(n,s)=>{if(fail==n){fail=-1;throw new Exception("interrupt");}}){TextOnly=true,AllowNoDonor=true};
        var original=File.ReadAllBytes(info);
        string idxdir=root+"/Data/data/";
        var first=Directory.GetFiles(idxdir,"*.idx").ToDictionary(f=>f,File.ReadAllBytes);
        byte[] mem=new byte[336];mem[0]=5;
        for(int i=0;i<16;i++)mem[272+i*4]=4;
        File.WriteAllBytes(idxdir+"shmem",mem);
        File.WriteAllText(root+"/_forever_/user-settings","sentinel");
        var before=first.First();
        var noRoom=before.Value.Take(40+BitConverter.ToInt32(before.Value,32)).ToArray();
        File.WriteAllBytes(before.Key,noRoom);
        Reject(()=>a.Run("auto"));
        Assert(!File.Exists(active) && File.ReadAllBytes(before.Key).SequenceEqual(noRoom) && File.ReadAllBytes(info).SequenceEqual(original),"capacity guard");
        File.WriteAllBytes(before.Key,before.Value);
        a.Run("auto");Console.WriteLine(a.Result);
        a.VerifyLive();
        Assert(Directory.GetFiles(root+"/Data/data","*.idx").Length==16 && new FileInfo(root+"/Data/data/0000000004.idx").Length==65536,"stable generations");
        string marker=File.ReadAllText(active);

        for(int cycle=0;cycle<3;cycle++){
            // Model dropping all but the current generation, then checking the official file tree.
            foreach(string path in Directory.GetFiles(idxdir,"*.idx"))
                if(!first.ContainsKey(path))File.Delete(path);
            Assert(first.All(pair=>File.Exists(pair.Key)&&new FileInfo(pair.Key).Length==pair.Value.Length),"launcher requests download");
            Assert(new FileInfo(info).Length==original.Length,"build size");
            mem[100]++;File.WriteAllBytes(idxdir+"shmem",mem);
            a.VerifyLive();
        }
        Console.WriteLine("3 exit / refresh cycles: 0 missing or resized official indexes");
        mem[272]=7;File.WriteAllBytes(idxdir+"shmem",mem);
        Reject(()=>a.VerifyLive());
        mem[272]=4;File.WriteAllBytes(idxdir+"shmem",mem);
        File.WriteAllBytes(before.Key,before.Value);
        Reject(()=>a.VerifyLive());
        var unknown=(byte[])before.Value.Clone();unknown[20]^=1;
        File.WriteAllBytes(before.Key,unknown);
        Reject(()=>a.Run("restore"));
        Assert(File.ReadAllBytes(before.Key).SequenceEqual(unknown)&&File.ReadAllText(active)==marker,"foreign same path");
        foreach(var entry in first)File.WriteAllBytes(entry.Key,entry.Value);
        File.WriteAllBytes(info,original);
        a.Run("restore");
        Assert(!File.Exists(active)&&File.ReadAllBytes(idxdir+"shmem").SequenceEqual(mem)&&first.All(e=>File.ReadAllBytes(e.Key).SequenceEqual(e.Value)),"same-version official reset");
        Assert(a.EntryForWindow(true)==EntryMode.Fresh,"successful restore unlocks installation");
        int prompts=0;
        bool accept=false;
        a.ConfirmRetry=question=>{prompts++; return accept;};
        a.Run("auto");
        Assert(prompts==0,"first loss must not block");
        foreach(var entry in first)File.WriteAllBytes(entry.Key,entry.Value);
        File.WriteAllBytes(info,original);
        Reject(()=>a.Run("auto"));
        Assert(a.EntryForWindow(true)==EntryMode.Lost,"same build rollback is not a new release");
        Assert(File.Exists(active)&&prompts==0,"unresolved reset must require restore");
        a.Run("restore");
        string history=root+"/OctoCN-Community5512/resets/";
        var evidence=Directory.GetFiles(history,"*.txt",SearchOption.AllDirectories).ToDictionary(f=>f,File.ReadAllBytes);
        Assert(a.EntryForWindow(true)==EntryMode.Fresh,"two receipts should not block");
        Assert(evidence.Count==2,"two loss receipts");
        Func<bool> intact=()=>!File.Exists(active)&&!File.Exists(pending)&&File.ReadAllBytes(info).SequenceEqual(original)
            &&first.All(e=>File.ReadAllBytes(e.Key).SequenceEqual(e.Value))&&File.ReadAllBytes(idxdir+"shmem").SequenceEqual(mem)
            &&evidence.All(e=>File.ReadAllBytes(e.Key).SequenceEqual(e.Value));
        a.Run("inspect");
        Assert(intact() && prompts==0 && a.Result.Contains("手动确认"),"inspection after two losses");
        Reject(()=>new Installer(root,Path.GetFullPath("fixture.pkg"),null){TextOnly=true}.Run("auto"));
        Assert(intact(),"unattended write");
        try {a.Run("auto"); throw new Exception("unexpected automatic retry");} catch(OperationCanceledException){}
        Assert(prompts==1 && intact(),"cancel must not alter originals");
        accept=true;
        File.WriteAllBytes(before.Key,noRoom);
        Reject(()=>a.Run("auto"));
        Assert(!File.Exists(active)&&File.ReadAllBytes(before.Key).SequenceEqual(noRoom),"retry must preserve capacity guard");
        File.WriteAllBytes(before.Key,before.Value);
        int issued=prompts;
        a.Run("auto");a.VerifyLive();
        a.Run("restore");
        Assert(prompts==issued+1 && intact() && Directory.GetFiles(history,"*.txt",SearchOption.AllDirectories).Length==2,"confirmed retry and restore");
        a.Run("auto");marker=File.ReadAllText(active);
        Assert(prompts==issued+2,"approval must not carry over");
        a.ConfirmRetry=q=>{throw new Exception("approval leaked to new build");};
        Console.WriteLine("two losses: inspect, cancel, no unattended writes, guarded retry, restore, fresh consent OK");
        // A restart with no cache must choose the same sixteen files.
        File.Delete(idxdir+"shmem");a.VerifyLive();
        Console.WriteLine("same-version repair, foreign file and cache reset OK");
        string data=root+"/Data/data/",extra=data+"0000000007.idx";
        File.Copy(data+"0000000004.idx",extra);
        Reject(()=>a.Run("restore"));Assert(File.Exists(extra)&&File.ReadAllText(active)==marker,"new generation");
        File.Delete(extra);
        File.WriteAllBytes(info,original);
        Reject(()=>a.Run("auto"));Assert(File.ReadAllText(active)==marker,"metadata reset");
        for(int k=2;k<=3;k++){
            Make(root,k); original=File.ReadAllBytes(info);
            Assert(a.EntryForWindow(true)==EntryMode.Update,"new phase must be upgradeable");
            var official=Directory.GetFiles(root+"/Data/data","*"+(k*4).ToString("x8")+".idx").ToDictionary(f=>f,File.ReadAllBytes);
            Func<bool> clean=()=>File.ReadAllBytes(info).SequenceEqual(original)&&official.All(e=>File.ReadAllBytes(e.Key).SequenceEqual(e.Value));
            if(k==2){
                File.WriteAllText(root+"/bad.pkg","incomplete");
                Reject(()=>new Installer(root,root+"/bad.pkg",null).Run("auto"));
                Assert(clean() && File.ReadAllText(active)==marker,"bad package");
                var cache=new byte[336];cache[0]=5;
                for(int i=0;i<16;i++)cache[272+4*i]=4;
                File.WriteAllBytes(data+"shmem",cache);
                Reject(()=>a.Run("restore")); File.Delete(data+"shmem");
                string vol=Directory.GetFiles(data,"data.???").OrderBy(x=>x).First(x=>!x.EndsWith("095")&&!x.EndsWith("099"));
                int number=int.Parse(Path.GetExtension(vol).Substring(1));
                var item=official.First(pair=>BitConverter.ToInt32(pair.Value,32)>0);
                byte[] wrong=(byte[])item.Value.Clone();
                long addr=(long)number<<30;
                for(int j=53;j>=49;j--){wrong[j]=(byte)addr;addr>>=8;}
                BitConverter.GetBytes(31).CopyTo(wrong,54);
                File.WriteAllBytes(item.Key,wrong);
                Reject(()=>a.Run("restore"));File.WriteAllBytes(item.Key,item.Value);
                Assert(File.ReadAllText(active)==marker&&clean(),"mixed");
                foreach(int n in new[]{86,88,91,93}){
                    fail=n; Reject(()=>a.Run("auto"));
                    Assert(fail==-1&&clean()&&!File.Exists(pending)&&File.ReadAllText(active)==marker,"rollback "+n);
                }
            }
            a.Run("inspect"); Assert(clean() && File.ReadAllText(active)==marker,"read-only inspection");
            a.Run("auto");Assert(File.ReadAllText(active)!=marker&&!File.Exists(pending),"commit");
            Assert(a.EntryForWindow(true)==EntryMode.Active,"new phase active");
            marker=File.ReadAllText(active);
            Assert(File.ReadAllText(Path.GetDirectoryName(active)+"/backups/"+marker.Split('\n')[0].Trim()+"/changes.txt").Contains("变化\t982459"),"delta report");
            Console.WriteLine("phase "+k+" installed");
            if(k==3){
                fail=55;Reject(()=>a.Run("restore"));
                Assert(fail==-1 && File.Exists(active) && clean(),"partial restore");
                new Installer(root,Path.GetFullPath("fixture.pkg"),null).Run("restore");
                Assert(clean()&&!File.Exists(active),"phase3 restore");
                Console.WriteLine("phase 3 English restored");
                a.Run("auto");
                string prior=Path.GetDirectoryName(active);
                Make(root,4);original=File.ReadAllBytes(info);
                official=Directory.GetFiles(data,"*00000010.idx").ToDictionary(f=>f,File.ReadAllBytes);
                Assert(official.Count==16,"phase4 inventory");
                a.Run("restore");Assert(clean()&&!File.Exists(active),"detach");
                Assert(Directory.GetFiles(prior+"/backups","*0000000c.idx",SearchOption.AllDirectories).Length>=32,"retained backups and retired indexes");
                Assert(File.ReadAllText(root+"/_forever_/user-settings")=="sentinel","user file changed");
                Console.WriteLine("phase 4 detached");
            }
        }
    }
}
