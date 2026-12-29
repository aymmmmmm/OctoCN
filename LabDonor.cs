using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
internal sealed partial class Installer {
#if !SEALED_LAB
    public static void Main(string[] args){
        CopyLabDonor(args,NativePayloadData.Parse(File.ReadAllBytes("payload.bin")));
    }
#endif
    static void CopyLabDonor(string[] args,NativePayloadData native){
        Console.OutputEncoding=new UTF8Encoding(false);
        var dest=Path.GetFullPath(args[0]);
        var mock=Path.Combine(Directory.GetParent(dest).FullName,"donor");
        Need(File.Exists(".owner") && File.ReadAllText(Path.Combine(dest,"_forever_/Wow.exe"))=="fixture" &&
          !Directory.Exists(mock) && Path.GetDirectoryName(mock).StartsWith(Path.GetTempPath(),StringComparison.OrdinalIgnoreCase),"isolated");
        CheckTree(dest);CheckTree(mock);CheckTree(Path.GetFullPath(args[1]));
        var tasks=new List<Tuple<IdxLocation,NativePayloadData.DonorAssetItem>>();
        using(var donor=new CascStoreReader(args[1],true))
        using(var store=new OverlayArchiveWriter(mock,90)){
            foreach(var a in native.DonorAssets){
                IdxLocation loc;
                if(!donor.TryGetLocation(CascHash.Slice(a.PreferredEKey,0,9),out loc))continue;
                tasks.Add(Tuple.Create(loc,a));
            }
            foreach(var t in tasks.OrderBy(t=>t.Item1.Volume).ThenBy(t=>t.Item1.Offset)){
                var a=t.Item2;
                var blob=donor.ReadBlob(t.Item1,a.BlteSize);
                Need(CascHash.BytesEqual(a.BlteSha256,CascHash.Sha256Bytes(blob,0,blob.Length)),"source size/hash");
                store.Add(a.PreferredEKey,blob);
            }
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


            File.WriteAllText(Path.Combine(mock,".build.info"),
             "Product!STRING:0|Active!DEC:1|Build Key!HEX:16|Tags!STRING:0|Version!STRING:0\n"+
             "wow|1|"+donor.BuildKey+"|Windows x86_64 CN? zhCN text?|"+donor.Version+"\n");
            Console.WriteLine(donor.Version+" hash-verified="+tasks.Count+" total="+native.DonorAssets.Count+" archive="+tasks.Sum(t=>(long)t.Item2.BlteSize));
            using(var replica=new CascStoreReader(mock,true)){
                foreach(var task in tasks){
                    IdxLocation l;
                    var a=task.Item2;
                    Need(replica.TryGetLocation(CascHash.Slice(a.PreferredEKey,0,9),out l),"missing");
                    var blob=replica.ReadBlob(l,a.BlteSize);
                    Need(CascHash.BytesEqual(a.BlteSha256,CascHash.Sha256Bytes(blob,0,blob.Length)),"copy");
                }
            }
        }
    }
}