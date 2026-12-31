using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

internal static class CascHash {
    static readonly uint[] PosXor = {
        76781240u, 1923623579u, 3999427786u, 2568451407u,
        366887089u, 4121471414u, 1109306494u, 2849332378u,
        830460940u, 83556365u, 1030482289u, 1385381117u,
        670452605u, 3337994523u, 3581247034u, 1815643973u
    };

    static uint Rot(uint n, int k) { return (n << k) | (n >> (32 - k)); }

    static readonly int[] r1 = { 4, 6, 8, 16, 19, 4 };
    static readonly int[] r2 = { 14, 11, 25, 16, 4, 14, 24 };
    public static void Lookup3(byte[] data, int offset, int length, ref uint high, ref uint low) {
        if (length <= 12 || length > 24) throw new InvalidDataException("Invalid lookup3 input length.");
        uint seed = unchecked(0xdeadbeefu + (uint)length + high);
        uint x = BitConverter.ToUInt32(data, offset);
        uint y = BitConverter.ToUInt32(data, offset + 4);
        uint z = BitConverter.ToUInt32(data, offset + 8);
        uint a = unchecked(seed + x), b = unchecked(seed + y), c = unchecked(seed + low + z);

        for (int i = 0; i < r1.Length; i++) {
            a = unchecked(a - c) ^ Rot(c, r1[i]);
            uint oa = a, ob = b, oc = c;
            a = ob; b = unchecked(oc + ob); c = oa;
        }
        x=y=z=0;
        for(int i=12;i<length;i++){
            uint v=(uint)data[offset+i]<<((i&3)*8);
            if(i<16)x|=v;else if(i<20)y|=v;else z|=v;
        }
        a = unchecked(a + x); b = unchecked(b + y); c = unchecked(c + z);

        for (int i = 0; i < r2.Length; i++) {
            c = unchecked((c ^ b) - Rot(b, r2[i]));
            uint oa = a, ob = b, oc = c;
            a = ob; b = oc; c = oa;
        }
        high = b; low = a;
    }

    public static uint Lookup3Single(byte[] data, uint initHigh = 0) {
        uint h = initHigh, l = 0;
        Lookup3(data, 0, data.Length, ref h, ref l);
        return h;
    }

    public static int Bucket(byte[] key9) {
        int val = 0;
        for (int i = 0; i < 9; i++) val ^= key9[i];
        return (val ^ (val >> 4)) & 15;
    }

    public static byte[] ArchiveHeader(byte[] key16, int blteSize, long address, ushort flags = 0) {
        byte[] first = new byte[22];
        for (int i = 0; i < 16; i++) first[i] = key16[15 - i];
        Buffer.BlockCopy(BitConverter.GetBytes((uint)(30 + blteSize)), 0, first, 16, 4);
        Buffer.BlockCopy(BitConverter.GetBytes(flags), 0, first, 20, 2);
        uint csum = Lookup3Single(first, 1030482289u);
        byte[] data = new byte[26];
        Buffer.BlockCopy(first, 0, data, 0, 22);
        Buffer.BlockCopy(BitConverter.GetBytes(csum), 0, data, 22, 4);

        uint off32 = unchecked((uint)(address + 30));
        byte[] words = BitConverter.GetBytes(PosXor[off32 % 16] ^ off32);
        byte[] outHdr = new byte[30];
        Buffer.BlockCopy(data, 0, outHdr, 0, 26);
        int[] order = { 2, 3, 0, 1 };
        for (int idx = 0; idx < 4; idx++) {
            int col = order[idx];
            byte x = 0;
            for (int p = col; p < 26; p += 4) x ^= data[p];
            x ^= words[(col + (int)(address & 3)) & 3];
            outHdr[26 + idx] = x;
        }
        return outHdr;
    }

    public static byte[] Md5(byte[] data, int offset, int count) {
        using (var md5 = MD5.Create()) return md5.ComputeHash(data, offset, count);
    }

    public static byte[] Md5(byte[] data) { return Md5(data, 0, data.Length); }

    public static byte[] Sha256Bytes(byte[] data, int offset, int count) {
        using (var sha = new SHA256Cng()) return sha.ComputeHash(data, offset, count);
    }

    public static string Sha256Hex(byte[] data) {
        using (var sha = new SHA256Cng())
            return BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "").ToLowerInvariant();
    }

    public static string Sha256File(string path) {
        using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        using (var sha = new SHA256Cng())
            return BitConverter.ToString(sha.ComputeHash(fs)).Replace("-", "").ToLowerInvariant();
    }

    public static string Hex(byte[] b) {
        return BitConverter.ToString(b).Replace("-", "").ToLowerInvariant();
    }

    public static string HexUpper(byte[] b) {
        return BitConverter.ToString(b).Replace("-", "").ToUpperInvariant();
    }

    public static byte[] FromHex(string hex) {
        byte[] r = new byte[hex.Length / 2];
        for (int i = 0; i < r.Length; i++) r[i] = Convert.ToByte(hex.Substring(i * 2, 2), 16);
        return r;
    }

    public static uint Adler32(byte[] data, int offset, int count) {
        const uint MOD = 65521u;
        uint a = 1, b = 0;
        int end = offset + count;
        while (offset < end) {
            int n = Math.Min(end - offset, 5552);
            for (int i = 0; i < n; i++) {
                a += data[offset++];
                b += a;
            }
            a %= MOD;
            b %= MOD;
        }
        return (b << 16) | a;
    }

    public static uint ReadBE32(byte[] b, int o) {
        return ((uint)b[o] << 24) | ((uint)b[o + 1] << 16) | ((uint)b[o + 2] << 8) | b[o + 3];
    }

    public static int ReadBE24(byte[] b, int o) {
        return (b[o] << 16) | (b[o + 1] << 8) | b[o + 2];
    }

    public static ushort ReadBE16(byte[] b, int o) {
        return (ushort)((b[o] << 8) | b[o + 1]);
    }

    public static void WriteBE32(byte[] b, int o, uint v) {
        b[o] = (byte)(v >> 24); b[o + 1] = (byte)(v >> 16); b[o + 2] = (byte)(v >> 8); b[o + 3] = (byte)v;
    }

    public static void WriteBE16(byte[] b, int o, ushort v) {
        b[o] = (byte)(v >> 8); b[o + 1] = (byte)v;
    }

    public static void WriteBE24(byte[] b, int o, int v) {
        b[o] = (byte)(v >> 16); b[o + 1] = (byte)(v >> 8); b[o + 2] = (byte)v;
    }

    public static bool BytesEqual(byte[] a, byte[] b) {
        if (ReferenceEquals(a, b)) return true;
        if (a == null || b == null || a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
        return true;
    }

    public static int CompareBytes(byte[] a, int ao, byte[] b, int bo, int len) {
        for (int i = 0; i < len; i++) {
            int d = a[ao + i] - b[bo + i];
            if (d != 0) return d;
        }
        return 0;
    }

    public static byte[] Slice(byte[] src, int offset, int count) {
        byte[] r = new byte[count];
        Buffer.BlockCopy(src, offset, r, 0, count);
        return r;
    }
}

internal static class BlteCodec {
    public static byte[] Decode(byte[] blte, byte[] expectedEKey = null, byte[] expectedCKey = null) {
        if (blte == null || blte.Length < 9 || blte[0] != 'B' || blte[1] != 'L' || blte[2] != 'T' || blte[3] != 'E')
            throw new InvalidDataException("BLTE 格式头无效。");
        int hlen = (int)CascHash.ReadBE32(blte, 4);
        if(hlen<0 || hlen>blte.Length)throw new InvalidDataException("BLTE 头长度越界。");
        if (expectedEKey != null) {
            byte[] actualEk = CascHash.Md5(blte, 0, hlen > 0 ? hlen : blte.Length);
            if (!CascHash.BytesEqual(actualEk, expectedEKey))
                throw new InvalidDataException("BLTE 编码校验不匹配。");
        }
        byte[] raw;
        if (hlen == 0) {
            raw = DecodeChunk(blte, 8, blte.Length - 8, -1);
        } else {
            if (hlen < 36 || hlen>blte.Length || blte.Length<36 || blte[8] != 0x0F) throw new InvalidDataException("BLTE 分块头不受支持。");
            int nchunks = CascHash.ReadBE24(blte, 9);
            if (12 + 24 * nchunks != hlen || hlen > blte.Length)
                throw new InvalidDataException("BLTE 分块表越界。");
            long totalRaw = 0;
            for (int i = 0; i < nchunks; i++) totalRaw += CascHash.ReadBE32(blte, 16 + 24 * i);
            if (totalRaw < 0 || totalRaw > 700000000L) throw new InvalidDataException("BLTE 解码大小越界。");
            raw = new byte[(int)totalRaw];
            int pos = hlen, outPos = 0;
            for (int i = 0; i < nchunks; i++) {
                int cSize = (int)CascHash.ReadBE32(blte, 12 + 24 * i);
                int uSize = (int)CascHash.ReadBE32(blte, 16 + 24 * i);
                if (cSize <= 0 || cSize > blte.Length-pos) throw new InvalidDataException("BLTE 数据块截断。");
                byte[] md5 = CascHash.Md5(blte, pos, cSize);
                if (CascHash.CompareBytes(md5, 0, blte, 20 + 24 * i, 16) != 0)
                    throw new InvalidDataException("BLTE 分块 MD5 校验失败。");
                byte[] part = DecodeChunk(blte, pos, cSize, uSize);
                Buffer.BlockCopy(part, 0, raw, outPos, uSize);
                pos += cSize;
                outPos += uSize;
            }
            if (pos != blte.Length || outPos != raw.Length)
                throw new InvalidDataException("BLTE 尾部长度不一致。");
        }
        if (expectedCKey != null) {
            byte[] ck = CascHash.Md5(raw);
            if (!CascHash.BytesEqual(ck, expectedCKey))
                throw new InvalidDataException("BLTE 内容 CKey 校验不匹配。");
        }
        return raw;
    }

    public static bool TryDecodeUnencrypted(byte[] blte, byte[] expectedCKey, out byte[] actualEKey, out int rawSize) {
        actualEKey = null; rawSize = 0;
        try {
            if (blte == null || blte.Length < 9 || blte[0] != 'B' || blte[1] != 'L' || blte[2] != 'T' || blte[3] != 'E')
                return false;
            int hlen = (int)CascHash.ReadBE32(blte, 4);
            if(hlen<0 || hlen>blte.Length)return false;
            actualEKey = CascHash.Md5(blte, 0, hlen > 0 ? hlen : blte.Length);
            byte[] raw = Decode(blte, actualEKey, expectedCKey);
            rawSize = raw.Length;
            return true;
        } catch {
            return false;
        }
    }

    static byte[] DecodeChunk(byte[] src, int offset, int count, int expectedSize) {
        byte mode = src[offset];
        if (mode == (byte)'N') {
            int len = count - 1;
            if (expectedSize >= 0 && len != expectedSize) throw new InvalidDataException("BLTE 明文块大小不符。");
            return CascHash.Slice(src, offset + 1, len);
        }
        if (mode == (byte)'Z') {
            if (count < 7) throw new InvalidDataException("BLTE Z 块过短。");
            byte cmf = src[offset + 1], flg = src[offset + 2];
            if ((cmf & 0x0F) != 8 || ((cmf * 256 + flg) % 31) != 0 || (flg & 0x20) != 0)
                throw new InvalidDataException("Zlib 头部无效。");
            uint expectedAdler = CascHash.ReadBE32(src, offset + count - 4);
            byte[] result;
            using (var ms = new MemoryStream(src, offset + 3, count - 7))
            using (var ds = new DeflateStream(ms, CompressionMode.Decompress)) {
                if (expectedSize >= 0) {
                    result = new byte[expectedSize];
                    int read = 0;
                    while (read < expectedSize) {
                        int got = ds.Read(result, read, expectedSize - read);
                        if (got <= 0) throw new InvalidDataException("BLTE Z 块解压长度不足。");
                        read += got;
                    }
                    if (ds.ReadByte() != -1) throw new InvalidDataException("BLTE Z 块存在多余数据。");
                } else {
                    using (var outMs = new MemoryStream()) {
                        ds.CopyTo(outMs);
                        result = outMs.ToArray();
                    }
                }
            }
            if (CascHash.Adler32(result, 0, result.Length) != expectedAdler)
                throw new InvalidDataException("BLTE Z 块 Adler32 校验不匹配。");
            return result;
        }
        throw new InvalidDataException("不支持的 BLTE 块模式: " + (char)mode);
    }

    public static byte[] Encode(byte[] raw, out byte[] ckey, out byte[] ekey) {
        ckey = CascHash.Md5(raw);
        const int CHUNK = 262144;
        int nchunks = Math.Max(1, (raw.Length + CHUNK - 1) / CHUNK);
        byte[][] chunks = new byte[nchunks][];
        int[] uSizes = new int[nchunks];
        int totalChunksLen = 0;
        for (int i = 0; i < nchunks; i++) {
            int off = i * CHUNK;
            int len = Math.Min(CHUNK, raw.Length - off);
            uSizes[i] = len;
            uint adler = CascHash.Adler32(raw, off, len);
            using (var ms = new MemoryStream()) {
                ms.WriteByte((byte)'Z');
                ms.WriteByte(0x78);
                ms.WriteByte(0x9C);
                if (len > 0) {
                    using (var ds = new DeflateStream(ms, CompressionLevel.Optimal, true))
                        ds.Write(raw, off, len);
                } else {
                    using (var ds = new DeflateStream(ms, CompressionLevel.Optimal, true)) { }
                }
                byte[] ab = new byte[4];
                CascHash.WriteBE32(ab, 0, adler);
                ms.Write(ab, 0, 4);
                chunks[i] = ms.ToArray();
            }
            totalChunksLen += chunks[i].Length;
        }
        int hlen = 12 + 24 * nchunks;
        byte[] outBlob = new byte[hlen + totalChunksLen];
        outBlob[0] = (byte)'B'; outBlob[1] = (byte)'L'; outBlob[2] = (byte)'T'; outBlob[3] = (byte)'E';
        CascHash.WriteBE32(outBlob, 4, (uint)hlen);
        outBlob[8] = 0x0F;
        CascHash.WriteBE24(outBlob, 9, nchunks);
        int writePos = hlen;
        for (int i = 0; i < nchunks; i++) {
            byte[] c = chunks[i];
            CascHash.WriteBE32(outBlob, 12 + 24 * i, (uint)c.Length);
            CascHash.WriteBE32(outBlob, 16 + 24 * i, (uint)uSizes[i]);
            byte[] cmd5 = CascHash.Md5(c);
            Buffer.BlockCopy(cmd5, 0, outBlob, 20 + 24 * i, 16);
            Buffer.BlockCopy(c, 0, outBlob, writePos, c.Length);
            writePos += c.Length;
        }
        ekey = CascHash.Md5(outBlob, 0, hlen);
        return outBlob;
    }
}

// CASC v7. The 16-byte header and 18-byte rows have distinct checksums.
// Never use a fresh checksum to make an invalid input look like a good backup.
// Conservative local writable-index budget. Treat the update pages as a
// separate region, not as spare static rows, even when filled with zeros.
internal static class Kmt {
    public const int Page=4096, Reserve=0x7800;
    public static long Start(int body){return (40L+body+Page-1)&~(Page-1L);}
    public static long Tail(int fileLength,int body){return fileLength-Start(body);}
    public static int Slots(int length,int body){
        long end=((long)length-Reserve)&~(Page-1L);
        return (int)Math.Max(0,(end-40-body)/18);
    }
    public static void Check(int length,int body,string name){
        long tail=Tail(length,body);
        if(body<0 || body%18!=0 || tail<Reserve)
            throw new InvalidDataException(Path.GetFileName(name)+" KMT 更新区不足，页对齐后剩余 "+tail+" 字节，安全预留 "+Reserve+" 字节。请保留备份，勿叠装。");
    }
    public static bool HasUpdates(byte[] b,int n){
        for(int i=40+n;i<b.Length;i++)if(b[i]!=0)return true;
        return false;
    }
}
internal static class IndexV7 {
    internal static uint Rows(byte[] data,int n,bool single){
        uint h=0,l=0;
        for(int i=40;i<40+n;i+=18){
            if(single)l=0;
            CascHash.Lookup3(data,i,18,ref h,ref l);
        }
        return h;
    }
    // Geometry and integrity are needed for reads. Spare update pages are
    // required for generated indexes and for the write-side comparison only.
    internal static bool Validate(byte[] data,int bucket,string file,bool requireReserve=true){
        string error="索引 "+Path.GetFileName(file)+" ";
        if(data.Length<40 || BitConverter.ToUInt32(data,0)!=16 || BitConverter.ToUInt16(data,8)!=7 ||
           data[10]!=bucket || data[11]!=0 || data[12]!=4 || data[13]!=5 || data[14]!=9 || data[15]!=30)
            throw new InvalidDataException(error+"版本、分桶或格式不支持。");
        uint h=0,l=0;
        CascHash.Lookup3(data,8,16,ref h,ref l);
        if(h!=BitConverter.ToUInt32(data,4))throw new InvalidDataException(error+"头部校验失败。请保留现场并完成官方校验。");
        int n=BitConverter.ToInt32(data,32);
        if(n<=0 || n%18!=0 || n>data.Length-40)throw new InvalidDataException(error+"记录区长度异常。");
        if(requireReserve)Kmt.Check(data.Length,n,file);
        uint expected=BitConverter.ToUInt32(data,36);
        bool single=Rows(data,n,false)!=expected;
        if(single && Rows(data,n,true)!=expected)throw new InvalidDataException(error+"记录区校验失败。请保留现场并完成官方校验。");
        for(int p=40;p<40+n;p+=18){
            if(p>40 && CascHash.CompareBytes(data,p-18,data,p,9)>0)throw new InvalidDataException(error+"记录顺序异常。");
            int length=BitConverter.ToInt32(data,p+14);
            if(length<30)throw new InvalidDataException(error+"记录长度异常。");
            if(length==30)continue; // volume tags do not use the file key bucket rule
            int v=0;
            for(int k=p;k<p+9;k++)v^=data[k];
            if(((v^(v>>4))&15)!=bucket)throw new InvalidDataException(error+"存在错桶资源。");
        }
        return single;
    }
}


// Verify the physical volume prologues independently of ordinary resource reads.
// A marker belongs in the bucket for its slot, not the bucket for an ordinary EKey.
internal sealed class VolumeLayout {
    readonly byte[] prefix;
    readonly byte mask;
    public readonly int Last;
    internal VolumeLayout(byte[] first,int last){
        prefix=CascHash.Slice(first,0,14);
        mask=(byte)(first[15]^15);
        Last=last;
    }
    internal byte[] Key(int n,int slot){
        byte[] tag=new byte[16];
        Buffer.BlockCopy(prefix,0,tag,0,14);
        tag[13]^=(byte)(n>>8);
        tag[14]=(byte)n;
        tag[15]=(byte)(mask ^ (n>>8) ^ ((n>>4)&15) ^ (n&15) ^ ((slot-1)&15));
        Array.Reverse(tag);
        return tag;
    }
    static string Name(int n){return "data."+n.ToString("D3");}
    static byte[] Start(string path,int n,long end=0){
        if(!File.Exists(path))throw new InvalidDataException(Name(n)+" 缺失。");
        if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException(Name(n)+" 是链接。");
        using(var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read)){
            if(f.Length<end)throw new InvalidDataException(Name(n)+" 普通记录超出实体长度。");
            var b=new byte[480];int p=0;
            while(p<b.Length){
                int got=f.Read(b,p,b.Length-p);
                if(got<=0)throw new InvalidDataException(Name(n)+" 的分段头不足 480 字节。");
                p+=got;
            }
            return b;
        }
    }
    public static VolumeLayout Inspect(byte[][] idx,Func<int,string> file){
        return Inspect(idx,file,null);
    }
    // A read-only probe may inspect partial original markers. Its result cannot
    // be used to open a writer. It never infers rows or substitutes another index.
    internal static Dictionary<int,int> ProbeOriginal(byte[][] idx,Func<int,string> file,out int last){
        var missing=new Dictionary<int,int>();
        last=Inspect(idx,file,missing).Last;
        return missing;
    }
    static VolumeLayout Inspect(byte[][] idx,Func<int,string> file,Dictionary<int,int> missing){
        var refs=new byte[1024,16][];
        var ends=new long[1024];
        int last=-1;
        for(int bucket=0;bucket<16;bucket++){
            byte[] buf=idx[bucket];
            if(buf==null || buf.Length<40)throw new InvalidDataException("分段头索引不完整。");
            int size=BitConverter.ToInt32(buf,32);
            if(size<=0||size%18!=0||size>buf.Length-40)throw new InvalidDataException("分段头索引长度无效。");
            for(int p=40;p<40+size;p+=18){
                long addr=0;
                for(int j=p+9;j<p+14;j++)addr=(addr<<8)|buf[j];
                int n=(int)(addr>>30), pos=(int)(addr&0x3fffffffL);
                last=Math.Max(n,last);
                int len=BitConverter.ToInt32(buf,p+14);
                if(len!=30){
                    if(len<30||pos<480||pos+(long)len>0x40000000L)
                        throw new InvalidDataException(Name(n)+" 普通资源起点或长度异常。");
                    ends[n]=Math.Max(ends[n],pos+(long)len);
                    continue;
                }
                if(pos!=bucket*30)throw new InvalidDataException(Name(n)+" 分段头错桶或偏移异常，桶 "+bucket+"，偏移 "+pos+"。");
                if(refs[n,bucket]!=null)throw new InvalidDataException(Name(n)+" 分段头重复，槽位 "+bucket+"。");
                refs[n,bucket]=CascHash.Slice(buf,p,9);
            }
        }
        if(last<0)throw new InvalidDataException("没有活动分卷。");
        var first=Start(file(0),0,missing==null?0:ends[0]);
        var layout=new VolumeLayout(first,last);
        for(int n=0;n<=last;n++){
            int count=0;
            for(int i=0;i<16;i++)if(refs[n,i]!=null)count++;
            if(missing!=null && n>0 && count>0 && count<16 && ends[n]>480){
                int absent=0;
                for(int i=0;i<16;i++)if(refs[n,i]==null)absent|=1<<i;
                missing.Add(n,absent);
            }else if(count!=16){
                var slots=new List<int>();
                for(int i=0;i<16;i++)if(refs[n,i]==null)slots.Add(i);
                var error=new InvalidDataException(Name(n)+" 分段头索引引用仅 "+count+"/16，缺少槽位 "+String.Join(",",slots)+"。"+
                    (n==0?"":"尚未读取该卷实体头。"));
                error.Data["volume"]=n;
                error.Data["missingSlots"]=slots.ToArray();
                throw error;
            }
            var block=n==0?first:Start(file(n),n,missing==null?0:ends[n]);
            for(int i=0;i<16;i++){
                var key=layout.Key(n,i);
                if((CascHash.Bucket(key)+1)%16!=i ||
                   (refs[n,i]!=null && CascHash.CompareBytes(key,0,refs[n,i],0,9)!=0))
                    throw new InvalidDataException(Name(n)+" 分段头键与索引或分桶规则不符，槽位 "+i+"。");
                var expected=CascHash.ArchiveHeader(key,0,((long)n<<30)+30*i,1);
                if(CascHash.CompareBytes(block,30*i,expected,0,30)!=0)
                    throw new InvalidDataException(Name(n)+" 分段头前缀、长度、标志或校验值异常，槽位 "+i+"。");
            }
        }
        return layout;
    }
    public static List<int> Extra(string folder,int last){
        var extra=new List<int>();
        foreach(var f in Directory.GetFiles(folder,"data.*")){
            string name=Path.GetFileName(f);
            if(!Regex.IsMatch(name,@"^data\.[0-9]+\z",RegexOptions.IgnoreCase))continue;
            int n;
            if(!int.TryParse(name.Substring(5),out n)||n>1023||!String.Equals(Name(n),name,StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("发现编号格式异常的分卷。");
            if(n>last)extra.Add(n);
        }
        extra.Sort();return extra;
    }
}

// Never infer lock ownership from the existence of a lock file.
internal static class CacheGuard {
    public static void CheckLocks(string folder){
        foreach(var file in new[]{"shmem.lock","shmem"}){
            string path=Path.Combine(folder,file);
            if(!File.Exists(path))continue;
            if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException(file+" 是链接。");
            try{using(var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.None)){}}
            catch(IOException){throw new InvalidOperationException(file+" 正在使用或被锁定，已停止。请完全退出游戏和启动器。");}
        }
    }
    // Recognize only explicit absolute paths. A named object is not always a pathname.
    public static string Binding(byte[] b,string root){
        if(b.Length<336 || BitConverter.ToUInt32(b,0)!=5)return "格式未知";
        bool unicode=b[8]!=0 && b[9]==0 && b[10]!=0 && b[11]==0;
        int end=8;
        if(unicode){while(end<264&&(b[end]!=0||b[end+1]!=0))end+=2;}
        else while(end<264 && b[end]!=0)end++;
        if(end==8)return "无路径";
        string path;
        try{path=(unicode?Encoding.Unicode:new UTF8Encoding(false,true)).GetString(b,8,end-8);}
        catch(DecoderFallbackException){return "路径编码未知";}
        if(path.StartsWith(@"Global\",StringComparison.OrdinalIgnoreCase))path=path.Substring(7);
        if(!Regex.IsMatch(path,@"^[a-zA-Z]:[\\/]"))return "未识别名称";
        try{
            path=Path.GetFullPath(path).TrimEnd('\\');
            foreach(string sub in new[]{"","Data",@"Data\data"})
                if(string.Equals(path,Path.GetFullPath(Path.Combine(root,sub)).TrimEnd('\\'),StringComparison.OrdinalIgnoreCase))return "目录一致";
        }catch(ArgumentException){return "路径异常";}catch(NotSupportedException){return "路径异常";}
        return "跨目录";
    }
    public static void Validate(byte[] bytes,string root){
        string s=Binding(bytes,root);
        if(s=="跨目录" || s=="格式未知" || s=="路径异常" || s=="路径编码未知")
            throw new InvalidOperationException("shmem "+s+"，请先关闭游戏和启动器，用「还原英文」检查或完成官方校验。");
    }
}

internal sealed class CascRecord {
    public byte[] OldCKey;
    public byte[] CKey;
    public byte[] EKey;
    public int RawSize;
    public bool ExistingFont;
    public int SpecIndex;
    public int cachedBlobSize;
    byte[] blob;
    public byte[] Blob {
        get { return blob; }
        set {
            blob = value;
            if (value != null) cachedBlobSize = value.Length;
        }
    }
    public int BlobSize { get { return blob != null ? blob.Length : cachedBlobSize; } }
}

internal struct IdxLocation {
    public int Volume;
    public long Offset;
    public int Size;
}

internal sealed class CascStoreReader : IDisposable {
    public readonly string RootDir;
    public readonly string BuildInfoText;
    public readonly string BuildKey;
    public readonly string Version;
    public readonly string Product;
    public readonly string Tags;
    public readonly int ActiveLineIndex;
    // Header/backup readers can replay legacy decisions. Only fresh writes and
    // adoption of an updated client require an unambiguous active row.
    internal readonly bool UniqueBuildRow;
    // One char per byte preserves comments, BOM and non-ASCII extension fields.
    internal static readonly Encoding ConfigCodec=Encoding.GetEncoding(28591);
    internal static readonly Regex ConfigLine=new Regex(
        @"(?m)^(?:\xEF\xBB\xBF)?[ \t]*(?<name>[a-zA-Z0-9_-]+)[ \t]*=(?<value>[^#\r\n]*)");
    internal readonly HashSet<string> RepeatedConfig=new HashSet<string>();
    public readonly Dictionary<string, string> BuildConfig = new Dictionary<string, string>();
    public readonly byte[] BuildConfigBytes;
    internal void CheckWriteTarget(){
        if(!UniqueBuildRow)throw new InvalidOperationException(".build.info 无法唯一确认活动构建，已保留原件。");
        foreach(string name in RepeatedConfig)
            if(Regex.IsMatch(name,@"^(?:root|encoding|vfs-root)(?:-size)?$"))
                throw new InvalidDataException("构建配置字段重复 "+name);
        foreach(string name in new[]{"root","encoding","vfs-root"}){
            string fields;
            if(!BuildConfig.TryGetValue(name,out fields) || !Regex.IsMatch(fields,@"^[0-9A-Fa-f]{32} [0-9A-Fa-f]{32}$"))
                throw new InvalidDataException("构建配置缺少唯一有效的清单键对 "+name);
        }
    }
    public readonly string[] ActiveIdxRelPaths = new string[16];
    public readonly byte[][] ActiveIdxBytes = new byte[16][];
    public readonly bool[] SingleSeed=new bool[16];
    public readonly uint[] ActiveIdxGenerations = new uint[16];
    internal void CheckLanguageLinks(byte[] top, LanguageBranch branch,byte[] key){
        // Numbered VFS records are optional. A record for this CKey must
        // describe the same object as the selected top-level directory.
        string ck=CascHash.Hex(key);
        foreach(Match line in ConfigLine.Matches(ConfigCodec.GetString(BuildConfigBytes))){
            string name=line.Groups["name"].Value.ToLowerInvariant();
            if(!Regex.IsMatch(name,@"^vfs-[0-9]+$"))continue;
            var fields=line.Groups["value"].Value.Split(new[]{' ','\t'},StringSplitOptions.RemoveEmptyEntries);
            if(fields.Length==0 || !String.Equals(fields[0],ck,StringComparison.OrdinalIgnoreCase))continue;
            if(fields.Length!=2 || !Regex.IsMatch(fields[1],@"^[0-9a-fA-F]{32}$") ||
                RepeatedConfig.Contains(name) || RepeatedConfig.Contains(name+"-size"))
                throw new InvalidDataException("语言清单字段缺失或重复 "+name);
            TvfsBuilder.WalkTvfsAny(top,(path,p,c,e,l)=>{
                if(path==branch.Path && CascHash.CompareBytes(top,c,CascHash.FromHex(fields[1]),0,9)!=0)
                    throw new InvalidDataException("语言目录与构建配置的编码键不一致 "+name);
            });
        }
    }
    public readonly int MaxArchiveNumber;

    readonly Dictionary<string, IdxLocation> indexMap = new Dictionary<string, IdxLocation>(StringComparer.Ordinal);
    readonly Dictionary<int, FileStream> openVolumes = new Dictionary<int, FileStream>();

    readonly string sourceArchives;
    public CascStoreReader(string rootDir, bool preferZhDonor = false,string fallback=null,bool backupView=false) : this(rootDir,preferZhDonor,fallback,backupView,false) {}
    public static CascStoreReader Header(string rootDir){
        return new CascStoreReader(rootDir,false,null,false,true);
    }
    public static string ActiveBuildKey(string rootDir) {
        using(var metadata=new CascStoreReader(rootDir,false,null,false,true))return metadata.BuildKey;
    }
    private CascStoreReader(string rootDir,bool preferZhDonor,string fallback,bool backupView,bool headerOnly) {
        sourceArchives=fallback;
        RootDir = Path.GetFullPath(rootDir).TrimEnd('\\');
        string infoPath = Path.Combine(RootDir, ".build.info");
        if (!File.Exists(infoPath)) throw new InvalidOperationException("缺少 .build.info 版本信息文件。");
        BuildInfoText = File.ReadAllText(infoPath, Encoding.UTF8);
        string[] lines = BuildInfoText.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);
        if (lines.Length < 2) throw new InvalidOperationException(".build.info 内容不完整。");

        var cols = lines[0].Split('|').Select(s => s.Split('!')[0]).ToList();
        int iActive = cols.IndexOf("Active"), iBuild = cols.IndexOf("Build Key"),
            iVer = cols.IndexOf("Version"), iTags = cols.IndexOf("Tags"), iProd = cols.IndexOf("Product");
        if (iBuild < 0) throw new InvalidOperationException(".build.info 缺少 Build Key 字段。");

        int chosen = -1, activeRows=0;
        bool ambiguous=new[]{"Build Key","Active","Product","Tags"}.Any(name=>cols.Count(c=>c==name)>1);
        for (int i = 1; i < lines.Length; i++) {
            if (string.IsNullOrWhiteSpace(lines[i])) continue;
            var f = lines[i].Split('|');
            if (f.Length != cols.Count) {
                if(iActive<0 || iActive>=f.Length || f[iActive]!="0")ambiguous=true;
                continue;
            }
            bool isActive = iActive < 0 || f[iActive] == "1";
            if(isActive)activeRows++;
            else if(f[iActive]!="0")ambiguous=true;
            string tags = iTags >= 0 ? f[iTags] : "";
            if (preferZhDonor) {
                if (tags.IndexOf("zhCN", StringComparison.OrdinalIgnoreCase) >= 0 && (chosen < 0 || isActive)) {
                    chosen = i;
                    if (isActive) break;
                }
            } else if (isActive && chosen<0) chosen=i;
        }
        if (chosen < 0) {
            for (int i = 1; i < lines.Length; i++) {
                var f = lines[i].Split('|');
                if (f.Length == cols.Count && Regex.IsMatch(f[iBuild], "^[0-9a-fA-F]{32}$")) { chosen = i; break; }
            }
        }
        if (chosen < 0) throw new InvalidOperationException(".build.info 中未找到有效构建行。");

        UniqueBuildRow=!preferZhDonor && !ambiguous && activeRows==1;
        ActiveLineIndex = chosen;
        var row = lines[chosen].Split('|');
        BuildKey = row[iBuild].Trim().ToLowerInvariant();
        Version = iVer >= 0 ? row[iVer].Trim() : "未知版本";
        Tags = iTags >= 0 ? row[iTags] : "";
        Product = iProd >= 0 ? row[iProd].Trim() : "";

        if (!Regex.IsMatch(BuildKey, "^[0-9a-f]{32}$"))
            throw new InvalidOperationException("Build Key 格式无效。");
        if(headerOnly)return;
        string cfgPath = Path.Combine(RootDir, "Data", "config", BuildKey.Substring(0, 2), BuildKey.Substring(2, 2), BuildKey);
        if(backupView) cfgPath=Path.Combine(fallback,"Data","config",BuildKey.Substring(0,2),BuildKey.Substring(2,2),BuildKey);
        if (File.Exists(cfgPath)) {
            BuildConfigBytes = File.ReadAllBytes(cfgPath);
            if (CascHash.Hex(CascHash.Md5(BuildConfigBytes)) != BuildKey)
                throw new InvalidOperationException("构建配置文件校验不匹配。");
            foreach(Match line in ConfigLine.Matches(ConfigCodec.GetString(BuildConfigBytes))){
                string name=line.Groups["name"].Value.ToLowerInvariant();
                if(BuildConfig.ContainsKey(name))RepeatedConfig.Add(name);
                BuildConfig[name]=Regex.Replace(line.Groups["value"].Value.Trim(),@"[ \t]+"," ");
            }
        } else if (!preferZhDonor) {
            throw new InvalidOperationException("缺少构建配置文件: " + cfgPath);
        }

        string dataDir = Path.Combine(RootDir, "Data", "data");
        if (!Directory.Exists(dataDir)) throw new InvalidOperationException("未找到 Data/data 目录。");

        int maxVol = -1;
        foreach (string f in Directory.GetFiles(dataDir, "data.*")) {
            string ext = Path.GetExtension(f).TrimStart('.');
            int v;
            if (ext.Length >= 3 && int.TryParse(ext, out v) && v > maxVol) maxVol = v;
        }
        if(backupView){
            maxVol=-1;
            foreach(string f in Directory.GetFiles(Path.Combine(fallback,"Data","data"),"data.*")){
                int n;
                if(int.TryParse(Path.GetExtension(f).TrimStart('.'),out n))maxVol=Math.Max(maxVol,n);
            }
        }
        MaxArchiveNumber = maxVol;

        var allIdx = Directory.GetFiles(dataDir, "*.idx")
            .Where(p => Regex.IsMatch(Path.GetFileName(p), "^(?i)[0-9a-f]{10}\\.idx$"))
            .ToList();

        uint[] shmemGens = null;
        string shmemPath = Path.Combine(dataDir, "shmem");
        // A sole index per bucket needs no cache. Never change live selection.
        if (!preferZhDonor && !(backupView && allIdx.Count==16) && File.Exists(shmemPath)) {
            byte[] sm = File.ReadAllBytes(shmemPath);
            if (sm.Length >= 336 && BitConverter.ToUInt32(sm, 0) == 5) {
                shmemGens = new uint[16];
                for (int b = 0; b < 16; b++) shmemGens[b] = BitConverter.ToUInt32(sm, 272 + b * 4);
            }
        }

        for (int b = 0; b < 16; b++) {
            string prefix = b.ToString("x2");
            var candidates = allIdx
                .Where(p => Path.GetFileName(p).StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                .Select(p => new {
                    Path = p,
                    Gen = Convert.ToUInt32(Path.GetFileNameWithoutExtension(p).Substring(2), 16)
                })
                .OrderBy(x => x.Gen)
                .ToList();
            if (candidates.Count == 0) throw new InvalidOperationException("缺少资源索引分桶 " + prefix + "。");

            var pick = candidates.Last();
            if (shmemGens != null) {
                var byMem = candidates.FirstOrDefault(x => x.Gen == shmemGens[b]);
                if (byMem != null) pick = byMem;
            }
            byte[] buf = File.ReadAllBytes(pick.Path);
            if (buf.Length < 40 || buf[12] != 4 || buf[13] != 5 || buf[14] != 9 || buf[15] != 30)
                throw new InvalidOperationException("资源索引格式不受支持: " + Path.GetFileName(pick.Path));
            int tableLen = BitConverter.ToInt32(buf, 32);
            if (tableLen < 0 || tableLen % 18 != 0 || tableLen > buf.Length - 40)
                throw new InvalidOperationException("资源索引损坏: " + Path.GetFileName(pick.Path));

            if(!preferZhDonor) SingleSeed[b]=IndexV7.Validate(buf,b,pick.Path,false);
            ActiveIdxRelPaths[b] = "Data/data/" + Path.GetFileName(pick.Path);
            ActiveIdxBytes[b] = buf;
            ActiveIdxGenerations[b] = pick.Gen;

            for (int pos = 40; pos < 40 + tableLen; pos += 18) {
                int sz = BitConverter.ToInt32(buf, pos + 14);
                if (sz <= 30) continue;
                string k9 = CascHash.Hex(CascHash.Slice(buf, pos, 9));
                long addr = 0;
                for (int k = 9; k < 14; k++) addr = (addr << 8) | buf[pos + k];
                var loc = new IdxLocation {
                    Volume = (int)(addr >> 30),
                    Offset = addr & 0x3fffffffL,
                    Size = sz
                };
                if (!indexMap.ContainsKey(k9)) indexMap[k9] = loc;
            }
        }
    }

    public bool HasPrefix(byte[] ek9) {
        return indexMap.ContainsKey(CascHash.Hex(ek9));
    }

    public bool TryGetLocation(byte[] ek9, out IdxLocation loc) {
        return indexMap.TryGetValue(CascHash.Hex(ek9), out loc);
    }

    FileStream OpenVolume(int vol) {
        FileStream fs;
        if (!openVolumes.TryGetValue(vol, out fs)) {
            string p = Path.Combine(RootDir, "Data", "data", "data." + vol.ToString("D3"));
#if TEST
            if ((!File.Exists(p) || new FileInfo(p).Length <= 64) && !string.IsNullOrEmpty(Test.ReadOnlyBaseDataDir)) {
                string fallbackP = Path.Combine(Test.ReadOnlyBaseDataDir, "Data", "data", "data." + vol.ToString("D3"));
                if (File.Exists(fallbackP)) p = fallbackP;
            }
#endif
            if (!File.Exists(p) && sourceArchives!=null) p=Path.Combine(sourceArchives,"Data","data","data."+vol.ToString("D3"));
            if (!File.Exists(p)) throw new FileNotFoundException("缺少数据分卷 data." + vol.ToString("D3"), p);
            fs = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            openVolumes[vol] = fs;
        }
        return fs;
    }

    internal string ArchivePath(int volume){return OpenVolume(volume).Name;}
    public byte[] ReadBlob(IdxLocation loc, int expectedBlteLen = -1) {
        FileStream fs = OpenVolume(loc.Volume);
        if (loc.Offset < 0 || loc.Offset + loc.Size > fs.Length)
            throw new InvalidDataException("数据分卷偏移越界: data." + loc.Volume.ToString("D3"));
        fs.Position = loc.Offset;
        byte[] buf = new byte[loc.Size];
        int read = 0;
        while (read < loc.Size) {
            int got = fs.Read(buf, read, loc.Size - read);
            if (got <= 0) throw new InvalidDataException("读取数据分卷中断。");
            read += got;
        }
        byte[] blte;
        if (buf.Length >= 4 && buf[0] == 'B' && buf[1] == 'L' && buf[2] == 'T' && buf[3] == 'E') {
            blte = buf;
        } else if (buf.Length > 34 && buf[30] == 'B' && buf[31] == 'L' && buf[32] == 'T' && buf[33] == 'E') {
            blte = CascHash.Slice(buf, 30, buf.Length - 30);
        } else {
            throw new InvalidDataException("分卷偏移处未找到 BLTE 标记。");
        }
        if (expectedBlteLen >= 0 && blte.Length != expectedBlteLen)
            throw new InvalidDataException("BLTE 长度与预期不符。");
        return blte;
    }

    public byte[] ReadManifest(string field) {
        string val;
        if (!BuildConfig.TryGetValue(field, out val))
            throw new InvalidOperationException("构建配置缺少字段 " + field);
        string[] parts = val.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        byte[] ck = CascHash.FromHex(parts[0]);
        byte[] ek = CascHash.FromHex(parts[1]);
        IdxLocation loc;
        if (!TryGetLocation(CascHash.Slice(ek, 0, 9), out loc))
            throw new InvalidOperationException("本地索引中未找到清单 " + field);
        byte[] blte = ReadBlob(loc);
        return BlteCodec.Decode(blte, ek, ck);
    }

    public static Dictionary<string, List<byte[]>> ParseEncodingCKeys(byte[] enc, HashSet<string> wantedCKeysHex) {
        if (enc.Length < 22 || enc[0] != 'E' || enc[1] != 'N' || enc[2] != 1 || enc[3] != 16 || enc[4] != 16)
            throw new InvalidDataException("Encoding 表格式无效。");
        int pageSize = CascHash.ReadBE16(enc, 5) * 1024;
        int nc = (int)CascHash.ReadBE32(enc, 9);
        int specSize = (int)CascHash.ReadBE32(enc, 18);
        int headerStart = 22 + specSize;
        int pagesStart = headerStart + nc * 32;
        if (pageSize <= 0 || pagesStart + (long)nc * pageSize > enc.Length)
            throw new InvalidDataException("Encoding 分页尺寸异常。");

        var result = new Dictionary<string, List<byte[]>>(StringComparer.Ordinal);
        if (wantedCKeysHex != null && wantedCKeysHex.Count == 0) return result;

        // If wantedCKeysHex is small/medium, use binary search on page first-keys; otherwise linear scan
        if (wantedCKeysHex != null && wantedCKeysHex.Count <= 2048) {
            byte[][] firstKeys = new byte[nc][];
            for (int p = 0; p < nc; p++) firstKeys[p] = CascHash.Slice(enc, headerStart + p * 32, 16);
            var pagesToRead = new HashSet<int>();
            foreach (string hex in wantedCKeysHex) {
                byte[] target = CascHash.FromHex(hex);
                int lo = 0, hi = nc;
                while (lo < hi) {
                    int mid = (lo + hi) / 2;
                    if (CascHash.CompareBytes(firstKeys[mid], 0, target, 0, 16) <= 0) lo = mid + 1;
                    else hi = mid;
                }
                pagesToRead.Add(Math.Max(0, lo - 1));
            }
            foreach (int p in pagesToRead) ScanEncodingPage(enc, pagesStart + p * pageSize, pageSize, wantedCKeysHex, result);
        } else {
            for (int p = 0; p < nc; p++) ScanEncodingPage(enc, pagesStart + p * pageSize, pageSize, wantedCKeysHex, result);
        }
        return result;
    }

    static void ScanEncodingPage(byte[] enc, int pageStart, int pageSize, HashSet<string> wanted, Dictionary<string, List<byte[]>> result) {
        int i = pageStart, endPage = pageStart + pageSize;
        while (i + 38 <= endPage && enc[i] != 0) {
            int n = enc[i];
            int rowEnd = i + 22 + 16 * n;
            if (rowEnd > endPage) throw new InvalidDataException("Encoding 页条目越界。");
            string ckHex = CascHash.Hex(CascHash.Slice(enc, i + 6, 16));
            if (wanted == null || wanted.Contains(ckHex)) {
                var list = new List<byte[]>(n);
                for (int j = i + 22; j < rowEnd; j += 16) list.Add(CascHash.Slice(enc, j, 16));
                result[ckHex] = list;
            }
            i = rowEnd;
        }
    }

    public void Dispose() {
        foreach (var fs in openVolumes.Values) fs.Dispose();
        openVolumes.Clear();
    }
}
