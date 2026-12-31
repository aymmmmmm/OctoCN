using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

internal sealed class FallbackSpec {
    public int Fid;
    public byte Mode; // 0 = strip zh dead link, 1 = strip zh override (already covered by shared 64 group), 2 = strip zh + add 64 en fallback
    public byte[] OrigZhCKey;
    public byte[] EnCKey;
    public byte[] EnEKey9;
    public int EnBlobLen;
    public int EnRawSize;
    public byte EnSpecIdx;
    public uint EnGroupA;
    public uint EnGroupB;
    public byte EnGroupFlag;
    public bool EnHasName;
    public byte[] EnNameHash;
}

internal static partial class RootBuilder {
    internal static void Groups(byte[] r,Action<int,int,int> visit){
        if(r.Length<24 || Encoding.ASCII.GetString(r,0,4)!="TSFM" || BitConverter.ToInt32(r,8)!=2)
            throw new InvalidDataException("ROOT 版本异常。");
        int p=BitConverter.ToInt32(r,4);
        if(p<24 || p>r.Length)throw new InvalidDataException("ROOT 表头越界。");
        int count=0,named=0;
        while(p<r.Length){
            if(p>r.Length-17)throw new InvalidDataException("ROOT 分组头不完整。");
            int n=BitConverter.ToInt32(r,p);
            int width=((BitConverter.ToUInt32(r,p+8)|BitConverter.ToUInt32(r,p+12))&0x10000000)==0?28:20;
            if(n<0 || n>(r.Length-p-17)/width)throw new InvalidDataException("ROOT 分组损坏。");
            visit(p,n,width);
            count=checked(count+n);if(width==28)named+=n;
            p+=17+n*width;
        }
        if(count!=BitConverter.ToInt32(r,12) || named!=BitConverter.ToInt32(r,16))
            throw new InvalidDataException("ROOT 总数不一致。");
    }
    sealed class Entry {
        public int Fid;
        public byte[] CKey;
        public byte[] NameHash; // null or 8 bytes
    }

    public static string VName(int fid, byte[] ck) {
        return fid.ToString("X8") + CascHash.HexUpper(ck);
    }

    public static byte[] Build(
        byte[] origRoot,
        Dictionary<int, CascRecord> changedDb2AndAssets, // dynamic DB2 + cross-version donor assets
        Dictionary<int, CascRecord> sharedUi,            // patched UI scripts
        Dictionary<int, FallbackSpec> missingFallbacks,  // optional donor assets missing in player's BNet
        out Dictionary<int, byte[]> customEnRefs)        // custom English refs copied to zhCN
    {
        if (origRoot.Length < 24 || origRoot[0] != 'T' || origRoot[1] != 'S' || origRoot[2] != 'F' || origRoot[3] != 'M')
            throw new InvalidDataException("原版 ROOT 格式头无效。");
        int hdrSize = BitConverter.ToInt32(origRoot, 4);
        int ver = BitConverter.ToInt32(origRoot, 8);
        if (ver != 2 || hdrSize < 24) throw new InvalidDataException("原版 ROOT 版本不受支持。");

        customEnRefs = new Dictionary<int, byte[]>();
        var fallbackGroups = new Dictionary<string, Tuple<uint, uint, byte, bool, List<Entry>>>(StringComparer.Ordinal);
        var handledChanged = new HashSet<int>();
        var handledUi = new HashSet<int>();

        int totalRecords = 0;
        int namedRecords = 0;

        using (var outMs = new MemoryStream(origRoot.Length + 2500000)) {
            outMs.Write(origRoot, 0, hdrSize);
            int p = hdrSize;
            while (p < origRoot.Length) {
                int n = BitConverter.ToInt32(origRoot, p);
                uint mask = BitConverter.ToUInt32(origRoot, p + 4);
                uint a = BitConverter.ToUInt32(origRoot, p + 8);
                uint b = BitConverter.ToUInt32(origRoot, p + 12);
                byte flag = origRoot[p + 16];
                bool hasNames = ((a | b) & 0x10000000u) == 0;
                int bodyLen = n * (hasNames ? 28 : 20);

                int idsStart = p + 17;
                int cksStart = idsStart + 4 * n;
                int namesStart = cksStart + 16 * n;

                if (n < 0 || (long)p + 17 + (long)n * (hasNames ? 28 : 20) > origRoot.Length)
                    throw new InvalidDataException("ROOT 分组截断。");
                if ((mask & 2u) == 0) {
                    outMs.Write(origRoot, p, 17 + bodyLen);
                    totalRecords += n;
                    if (hasNames) namedRecords += n;
                    p += 17 + bodyLen;
                    continue;
                }

                WriteEnglishGroup(outMs, mask, a, b, flag, hasNames, origRoot, n, idsStart, cksStart, namesStart,
                            changedDb2AndAssets, sharedUi, missingFallbacks, handledChanged, handledUi, fallbackGroups, ref totalRecords, ref namedRecords);
                p += 17 + bodyLen;
            }
            if (handledUi.Count != sharedUi.Count || handledChanged.Count != changedDb2AndAssets.Count)
                throw new InvalidDataException("英文资源分组与预检不一致，已停止写入。");
            byte[] finalRoot = outMs.ToArray();
            Buffer.BlockCopy(BitConverter.GetBytes(totalRecords), 0, finalRoot, 12, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(namedRecords), 0, finalRoot, 16, 4);
            return finalRoot;
        }
    }

    static void AddToFallbackGroup(
        Dictionary<string, Tuple<uint, uint, byte, bool, List<Entry>>> fallbackGroups,
        uint a, uint b, byte flag, bool hasName, int fid, byte[] ckey, byte[] nameHash)
    {
        string gkey = a.ToString("X8") + ":" + b.ToString("X8") + ":" + flag.ToString("X2") + ":" + (hasName ? "1" : "0");
        Tuple<uint, uint, byte, bool, List<Entry>> grp;
        if (!fallbackGroups.TryGetValue(gkey, out grp)) {
            grp = Tuple.Create(a, b, flag, hasName, new List<Entry>());
            fallbackGroups[gkey] = grp;
        }
        if (!grp.Item5.Any(x => x.Fid == fid)) {
            grp.Item5.Add(new Entry {
                Fid = fid,
                CKey = ckey,
                NameHash = hasName ? (nameHash ?? new byte[8]) : null
            });
        }
    }

    static void WriteEnglishGroup(
        MemoryStream outMs, uint mask, uint a, uint b, byte flag, bool hasNames,
        byte[] origRoot, int n, int idsStart, int cksStart, int namesStart,
        Dictionary<int, CascRecord> changed, Dictionary<int, CascRecord> sharedUi,
        Dictionary<int, FallbackSpec> fallbacks,
        HashSet<int> handledChanged, HashSet<int> handledUi,
        Dictionary<string, Tuple<uint, uint, byte, bool, List<Entry>>> fallbackGroups,
        ref int totalRecords, ref int namedRecords)
    {
        bool touched = false;
        int tfid = -1;
        for (int i = 0; i < n; i++) {
            tfid += BitConverter.ToInt32(origRoot, idsStart + 4 * i) + 1;
            if ((changed != null && changed.ContainsKey(tfid)) ||
                (sharedUi != null && sharedUi.ContainsKey(tfid)) ||
                (fallbacks != null && fallbacks.ContainsKey(tfid))) {
                touched = true;
                break;
            }
        }
        if (!touched) {
            int bodyLen = n * (hasNames ? 28 : 20);
            outMs.Write(origRoot, idsStart - 17, 17 + bodyLen);
            totalRecords += n;
            if (hasNames) namedRecords += n;
            return;
        }

        var entries = new List<Entry>(n);
        int fid = -1;
        for (int i = 0; i < n; i++) {
            fid += BitConverter.ToInt32(origRoot, idsStart + 4 * i) + 1;
            byte[] ck = CascHash.Slice(origRoot, cksStart + 16 * i, 16);
            byte[] nh = hasNames ? CascHash.Slice(origRoot, namesStart + 8 * i, 8) : null;
            entries.Add(new Entry { Fid = fid, CKey = ck, NameHash = nh });
        }
        WriteFilteredEntries(outMs, mask, a, b, flag, hasNames, entries,
            changed, sharedUi, fallbacks, handledChanged, handledUi, fallbackGroups, ref totalRecords, ref namedRecords);
    }

    static void WriteFilteredEntries(
        MemoryStream outMs, uint mask, uint a, uint b, byte flag, bool hasNames, List<Entry> entries,
        Dictionary<int, CascRecord> changed, Dictionary<int, CascRecord> sharedUi,
        Dictionary<int, FallbackSpec> fallbacks,
        HashSet<int> handledChanged, HashSet<int> handledUi,
        Dictionary<string, Tuple<uint, uint, byte, bool, List<Entry>>> fallbackGroups,
        ref int totalRecords, ref int namedRecords)
    {
        var sameMask = new List<Entry>(entries.Count);
        var strippedNonZh = new List<Entry>();
        var splitZh = new List<Entry>();

        foreach (var e in entries) {
            CascRecord ch;
            if (changed != null && changed.TryGetValue(e.Fid, out ch) &&
                (ch.OldCKey == null || CascHash.BytesEqual(e.CKey, ch.OldCKey))) {
                handledChanged.Add(e.Fid);
                if (mask == 2u) {
                    sameMask.Add(new Entry { Fid = e.Fid, CKey = ch.CKey, NameHash = e.NameHash });
                } else {
                    strippedNonZh.Add(e);
                    splitZh.Add(new Entry { Fid = e.Fid, CKey = ch.CKey, NameHash = e.NameHash });
                }
                continue;
            }

            CascRecord uiRec;
            if (sharedUi != null && !handledUi.Contains(e.Fid) && sharedUi.TryGetValue(e.Fid, out uiRec) &&
                (uiRec.OldCKey == null || CascHash.BytesEqual(e.CKey, uiRec.OldCKey))) {
                handledUi.Add(e.Fid);
                if (mask == 2u) {
                    sameMask.Add(new Entry { Fid = e.Fid, CKey = uiRec.CKey, NameHash = e.NameHash });
                } else {
                    strippedNonZh.Add(e);
                    splitZh.Add(new Entry { Fid = e.Fid, CKey = uiRec.CKey, NameHash = e.NameHash });
                }
                continue;
            }

            FallbackSpec fb;
            if (fallbacks != null && fallbacks.TryGetValue(e.Fid, out fb) &&
                (fb.OrigZhCKey == null || CascHash.BytesEqual(e.CKey, fb.OrigZhCKey))) {
                if ((mask & ~2u) != 0) strippedNonZh.Add(e);
                if (fb.Mode == 2) {
                    AddToFallbackGroup(fallbackGroups, fb.EnGroupA, fb.EnGroupB, fb.EnGroupFlag, fb.EnHasName,
                        e.Fid, fb.EnCKey, fb.EnNameHash);
                }
                continue;
            }

            sameMask.Add(e);
        }

        if (sameMask.Count > 0) EmitGroup(outMs, mask, a, b, flag, hasNames, sameMask, ref totalRecords, ref namedRecords);
        if (strippedNonZh.Count > 0) EmitGroup(outMs, mask & ~2u, a, b, flag, hasNames, strippedNonZh, ref totalRecords, ref namedRecords);
        if (splitZh.Count > 0) EmitGroup(outMs, 2u, a, b, flag, hasNames, splitZh, ref totalRecords, ref namedRecords);
    }

    static void EmitGroup(MemoryStream outMs, uint mask, uint a, uint b, byte flag, bool hasNames, List<Entry> list, ref int totalRecords, ref int namedRecords) {
        if (list.Count == 0) return;
        outMs.Write(BitConverter.GetBytes(list.Count), 0, 4);
        outMs.Write(BitConverter.GetBytes(mask), 0, 4);
        outMs.Write(BitConverter.GetBytes(a), 0, 4);
        outMs.Write(BitConverter.GetBytes(b), 0, 4);
        outMs.WriteByte(flag);
        int prev = -1;
        for (int i = 0; i < list.Count; i++) {
            int delta = list[i].Fid - prev - 1;
            if (delta < 0) throw new InvalidDataException("ROOT 分组 ID 未严格递增。");
            outMs.Write(BitConverter.GetBytes(delta), 0, 4);
            prev = list[i].Fid;
        }
        for (int i = 0; i < list.Count; i++) outMs.Write(list[i].CKey, 0, 16);
        if (hasNames) {
            for (int i = 0; i < list.Count; i++) outMs.Write(list[i].NameHash ?? new byte[8], 0, 8);
            namedRecords += list.Count;
        }
        totalRecords += list.Count;
    }
}

internal static partial class TvfsBuilder {
    static int WidthFor(int limit) {
        for (int w = 1; w <= 4; w++) if (limit < (1L << (8 * w))) return w;
        throw new InvalidDataException("TVFS 偏移位宽超限。");
    }

    static int ReadVarBE(byte[] v, int pos, int w) {
        int val = 0;
        for (int i = 0; i < w; i++) val = (val << 8) | v[pos + i];
        return val;
    }

    public static void WalkTvfsAny(byte[] v, Action<string, int, int, int, int> onEntry) {
        if (v.Length < 38 || v[0] != 'T' || v[1] != 'V' || v[2] != 'F' || v[3] != 'S' || v[4] != 1)
            throw new InvalidDataException("TVFS 格式头不受支持。");
        int po = (int)CascHash.ReadBE32(v, 12);
        int pl = (int)CascHash.ReadBE32(v, 16);
        int vo = (int)CascHash.ReadBE32(v, 20);
        int vl = (int)CascHash.ReadBE32(v, 24);
        int co = (int)CascHash.ReadBE32(v, 28);
        int cl = (int)CascHash.ReadBE32(v, 32);
        if(po<38 || pl<0 || po>v.Length-pl || vo<0 || vl<0 || vo>v.Length-vl ||
           co<0 || cl<0 || co>v.Length-cl)throw new InvalidDataException("TVFS 表范围越界。");
        int eo = po >= 46 ? (int)CascHash.ReadBE32(v, 38) : -1;
        int el = po >= 46 ? (int)CascHash.ReadBE32(v, 42) : 0;
        if(po>=46 && (eo<0 || el<0 || eo>v.Length-el))throw new InvalidDataException("TVFS 规格表越界。");
        int minRecord=33+(el>0?WidthFor(el):0);
        int cw = WidthFor(cl);

        Action<int, int, string> walk = null;
        walk = (int i, int end, string prefix) => {
            System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
            while (i < end) {
                if (v[i] == 0) { prefix += "/"; i++; continue; }
                int n = v[i];
                if(n+6>end-i)throw new InvalidDataException("TVFS 节点超出父目录。");
                string name = prefix + Encoding.ASCII.GetString(v, i + 1, n);
                i += 1 + n;
                if (v[i] != 255) throw new InvalidDataException("TVFS 节点标记异常。");
                uint val = CascHash.ReadBE32(v, i + 1);
                i += 5;
                if ((val & 0x80000000u) != 0) {
                    int subLen = (int)(val & 0x7fffffffu) - 4;
                    if(subLen<0 || subLen>end-i)throw new InvalidDataException("TVFS 子目录边界异常。");
                    walk(i, i + subLen, name);
                    i += subLen;
                } else {
                    if((long)val+9+cw>vl)throw new InvalidDataException("TVFS 文件偏移越界。");
                    int p = vo + (int)val;
                    if (v[p] != 1) throw new InvalidDataException("不支持多段 TVFS 文件记录。");
                    int offset=ReadVarBE(v,p+9,cw);
                    if(offset<0 || offset>cl-minRecord)throw new InvalidDataException("TVFS 内容偏移越界。");
                    int c = co+offset;
                    onEntry(name, p, c, eo, el);
                }
            }
        };

        int rootStart = po, rootEnd = po + pl;
        if (pl>0 && v[rootStart] == 255) {
            if(pl<5)throw new InvalidDataException("TVFS 根目录记录截断。");
            int size=(int)(CascHash.ReadBE32(v,rootStart+1)&0x7fffffffu);
            if(size<4 || size>pl-1)throw new InvalidDataException("TVFS 根目录边界异常。");
            rootEnd = rootStart+1+size;
            rootStart += 5;
        }
        walk(rootStart, rootEnd, "");
    }

    static byte[] MakeRow36(byte[] ek9, int blteSize, ushort specOff, int rawSize, byte[] ck16) {
        byte[] r = new byte[36];
        Buffer.BlockCopy(ek9, 0, r, 0, 9);
        CascHash.WriteBE32(r, 9, (uint)blteSize);
        CascHash.WriteBE16(r, 13, specOff);
        CascHash.WriteBE32(r, 15, (uint)rawSize);
        Buffer.BlockCopy(ck16, 0, r, 19, 16);
        return r;
    }

    static byte[] MakeSpan9(int rawSize) {
        byte[] s = new byte[9];
        s[0] = 1;
        CascHash.WriteBE32(s, 5, (uint)rawSize);
        return s;
    }

    static int EstimateBlteRawSize(byte[] blte) {
        if (blte == null || blte.Length < 8) return 0;
        int hdrLen = (int)CascHash.ReadBE32(blte, 4);
        if (hdrLen == 0) return Math.Max(0, blte.Length - 9);
        if (hdrLen < 12 || blte[8] != 15) return 0;
        int nBlocks = (blte[9] << 16) | (blte[10] << 8) | blte[11];
        long total = 0;
        for (int i = 0; i < nBlocks && 12 + i * 24 + 8 <= blte.Length; i++) {
            total += CascHash.ReadBE32(blte, 12 + i * 24 + 4);
        }
        return (int)Math.Min(int.MaxValue, total);
    }

    public static byte[] BuildLangTvfs(
        CascStoreReader baseStore,
        byte[] origEnc,
        byte[] topTvfs,
        byte[] origZhTvfs,
        Dictionary<int, byte[]> customEnRefs,
        Dictionary<int, CascRecord> changedDb2AndAssets,
        Dictionary<int, CascRecord> sharedUi,
        Dictionary<int, FallbackSpec> missingFallbacks,
        byte[][] payloadSpecs
#if DUAL_LOCALE || (TEST && OFFLINE_LAB)
        ,Dictionary<int,NativeAlias> aliases=null,HashSet<string> redirects=null
#endif
        )
    {
        int po = (int)CascHash.ReadBE32(origZhTvfs, 12);
        ushort depth = CascHash.ReadBE16(origZhTvfs, 36);
        int eo = (int)CascHash.ReadBE32(origZhTvfs, 38);
        int co = (int)CascHash.ReadBE32(origZhTvfs, 28);

        var specsBuf = new List<byte>(origZhTvfs.Skip(eo).Take(co - eo));
        var specOffsets = new Dictionary<string, ushort>(StringComparer.Ordinal);
        for(int off=0;off<specsBuf.Count;) {
            int end=specsBuf.IndexOf(0,off);
            if(end<0 || off>ushort.MaxValue) break;
            specOffsets[Encoding.ASCII.GetString(origZhTvfs,eo+off,end-off+1)]=(ushort)off;
            off=end+1;
        }
        Func<byte[], ushort> ensureSpec = (byte[] sp) => {
            string key = Encoding.ASCII.GetString(sp);
            ushort off;
            if (!specOffsets.TryGetValue(key, out off)) {
                if (specsBuf.Count + sp.Length >= 65536) throw new InvalidDataException("TVFS 编码规格表溢出。");
                off = (ushort)specsBuf.Count;
                specsBuf.AddRange(sp);
                specOffsets[key] = off;
            }
            return off;
        };

        // Preserve all original CFT entries, including secondary representations not
        // directly referenced by this directory. Only append new spans and records.
        int vo=(int)CascHash.ReadBE32(origZhTvfs,20), vl=(int)CascHash.ReadBE32(origZhTvfs,24);
        int cl=(int)CascHash.ReadBE32(origZhTvfs,32);
        if (WidthFor(cl)!=3 || co<eo || vo<co+cl || (long)vo+vl>origZhTvfs.Length)
            throw new InvalidDataException("英文 TVFS 目录结构不兼容。");
        var spans = new MemoryStream(origZhTvfs.Length);
        var catalog = new MemoryStream(origZhTvfs.Length);
        var names = new Dictionary<string, int>(StringComparer.Ordinal);

        Action<string, byte[], byte[]> attach = (string name, byte[] row36, byte[] span9) => {
            if (names.ContainsKey(name)) {
#if DUAL_LOCALE || (TEST && OFFLINE_LAB)
                if(redirects==null)return;
                int old=names[name];
                int original=co+ReadVarBE(origZhTvfs,vo+old+9,3);
                if(CascHash.CompareBytes(origZhTvfs,original,row36,0,13)==0 &&
                   CascHash.CompareBytes(origZhTvfs,original+15,row36,15,20)==0 &&
                   CascHash.CompareBytes(origZhTvfs,vo+old,span9,0,9)==0 &&
                   TvfsBuilder.SpecAt(origZhTvfs,original,2)==
                       Encoding.ASCII.GetString(specsBuf.ToArray(),CascHash.ReadBE16(row36,13),
                       specsBuf.IndexOf(0,CascHash.ReadBE16(row36,13))-CascHash.ReadBE16(row36,13)))return;
                // Keep the old CFT entry and span byte-for-byte. A new span
                // may supersede the path only for this exact same content.
                if(CascHash.CompareBytes(origZhTvfs,original+19,row36,19,16)!=0 ||
                   CascHash.CompareBytes(origZhTvfs,original+15,row36,15,4)!=0 ||
                   !redirects.Add(name))throw new InvalidDataException("拒绝跨内容重定向 "+name);
                names.Remove(name);
#else
                return;
#endif
            }
            int spanOffset = (int)spans.Length;
            names[name] = spanOffset;
            spans.Write(span9, 0, 9);
            byte[] catOff3 = new byte[3];
            CascHash.WriteBE24(catOff3, 0, (int)catalog.Length);
            spans.Write(catOff3, 0, 3);
            catalog.Write(row36, 0, 36);
        };

        catalog.Write(origZhTvfs,co,cl);
        spans.Write(origZhTvfs,vo,vl);
        WalkTvfsAny(origZhTvfs,(name,p,c,_eo,_el)=>{ names.Add(name,p-vo); });

        if (!CascHash.BytesEqual(payloadSpecs[0],GeneratedSpec))throw new InvalidDataException("安装包编码规格与写入器不匹配。");
        ushort standard = ensureSpec(GeneratedSpec);
        // Attach changed DB2 / cross-version donor assets & patched UI scripts
        var allNew = new SortedDictionary<int, CascRecord>();
        foreach (var kv in changedDb2AndAssets) allNew[kv.Key] = kv.Value;
        foreach (var kv in sharedUi) allNew[kv.Key] = kv.Value;
        foreach (var kv in allNew) {
            var rec = kv.Value;
            attach(
                RootBuilder.VName(kv.Key, rec.CKey),
                MakeRow36(CascHash.Slice(rec.EKey, 0, 9), rec.BlobSize, rec.SpecIndex == 0 ? standard : ensureSpec(payloadSpecs[rec.SpecIndex]), rec.RawSize, rec.CKey),
                MakeSpan9(rec.RawSize));
        }

#if DUAL_LOCALE || (TEST && OFFLINE_LAB)
        if(aliases!=null)foreach(var item in aliases.OrderBy(x=>x.Key)){
            var a=item.Value;
            ushort off=ensureSpec(Encoding.ASCII.GetBytes(a.Spec+"\0"));
            attach(RootBuilder.VName(item.Key,a.Key),MakeRow36(CascHash.Slice(a.EKey,0,9),a.Stored,off,a.Raw,a.Key),MakeSpan9(a.Raw));
        }
#endif
        // Attach English fallbacks for missing optional BNet assets (Mode 1 or Mode 2)
        foreach (var kv in missingFallbacks.OrderBy(x => x.Key)) {
            var fb = kv.Value;
            if (fb.Mode == 1 || fb.Mode == 2) {
                ushort spOff = ensureSpec(payloadSpecs[fb.EnSpecIdx]);
                attach(
                    RootBuilder.VName(fb.Fid, fb.EnCKey),
                    MakeRow36(fb.EnEKey9, fb.EnBlobLen, spOff, fb.EnRawSize, fb.EnCKey),
                    MakeSpan9(fb.EnRawSize));
            }
        }

        if(WidthFor(specsBuf.Count)!=2 || WidthFor(co-eo)!=2 || cl%36!=0)throw new InvalidDataException("语言目录规格偏移宽度不受支持。");
        if (catalog.Length >= 0x1000000) throw new InvalidDataException("TVFS catalog 超出 24 位寻址上限。");

        var sortedNames = names.OrderBy(kv => kv.Key, StringComparer.Ordinal).ToList();
        byte[] tree = BuildDirectoryTrie(sortedNames, 0, sortedNames.Count, 0, 0);

        int ne = po + tree.Length;
        int nc = ne + specsBuf.Count;
        int nv = nc + (int)catalog.Length;
        byte[] outTvfs = new byte[nv + (int)spans.Length];
        Buffer.BlockCopy(origZhTvfs, 0, outTvfs, 0, po);
        Buffer.BlockCopy(tree, 0, outTvfs, po, tree.Length);
        Buffer.BlockCopy(specsBuf.ToArray(), 0, outTvfs, ne, specsBuf.Count);
        Buffer.BlockCopy(catalog.ToArray(), 0, outTvfs, nc, (int)catalog.Length);
        Buffer.BlockCopy(spans.ToArray(), 0, outTvfs, nv, (int)spans.Length);

        CascHash.WriteBE32(outTvfs, 12, (uint)po);
        CascHash.WriteBE32(outTvfs, 16, (uint)tree.Length);
        CascHash.WriteBE32(outTvfs, 20, (uint)nv);
        CascHash.WriteBE32(outTvfs, 24, (uint)spans.Length);
        CascHash.WriteBE32(outTvfs, 28, (uint)nc);
        CascHash.WriteBE32(outTvfs, 32, (uint)catalog.Length);
        CascHash.WriteBE16(outTvfs, 36, depth);
        CascHash.WriteBE32(outTvfs, 38, (uint)ne);
        CascHash.WriteBE32(outTvfs, 42, (uint)specsBuf.Count);
        return outTvfs;
    }

    static byte[] BuildDirectoryTrie(List<KeyValuePair<string, int>> items, int start, int end, int charPos, int depth) {
        if (depth >= 32) throw new InvalidDataException("TVFS 前缀树深度超限。");
        using (var ms = new MemoryStream()) {
            int i = start;
            while (i < end) {
                char firstChar = items[i].Key[charPos];
                int j = i + 1;
                while (j < end && items[j].Key[charPos] == firstChar) j++;

                if (j - i == 1) {
                    string rem = items[i].Key.Substring(charPos);
                    byte[] remBytes = Encoding.ASCII.GetBytes(rem);
                    ms.WriteByte((byte)remBytes.Length);
                    ms.Write(remBytes, 0, remBytes.Length);
                    ms.WriteByte(255);
                    byte[] off4 = new byte[4];
                    CascHash.WriteBE32(off4, 0, (uint)items[i].Value);
                    ms.Write(off4, 0, 4);
                } else {
                    string a = items[i].Key, b = items[j - 1].Key;
                    int maxCommon = Math.Min(a.Length, b.Length) - charPos;
                    int commonLen = 0;
                    while (commonLen < maxCommon && a[charPos + commonLen] == b[charPos + commonLen]) commonLen++;
                    string common = a.Substring(charPos, commonLen);
                    byte[] comBytes = Encoding.ASCII.GetBytes(common);
                    byte[] sub = BuildDirectoryTrie(items, i, j, charPos + commonLen, depth + 1);
                    ms.WriteByte((byte)comBytes.Length);
                    ms.Write(comBytes, 0, comBytes.Length);
                    ms.WriteByte(255);
                    byte[] val4 = new byte[4];
                    CascHash.WriteBE32(val4, 0, 0x80000000u + 4u + (uint)sub.Length);
                    ms.Write(val4, 0, 4);
                    ms.Write(sub, 0, sub.Length);
                }
                i = j;
            }
            return ms.ToArray();
        }
    }

    public static byte[] EnglishBranch(CascStoreReader store,byte[] top,out byte[] originalKey){
        return Branch(store,top,LanguageBranch.English,out originalKey);
    }
    public static byte[] Branch(CascStoreReader store, byte[] top, LanguageBranch branch,out byte[] originalKey,bool allowAbsent=false) {
        byte[] prefix = null, key = null;
        WalkTvfsAny(top, (path,p,c,eo,el) => {
            if (path != branch.Path) return;
            if (key != null) throw new InvalidDataException(branch.Code+" 资源分支重复。");
            prefix = CascHash.Slice(top,c,9);
            key = CascHash.Slice(top,c+17+SpecWidth(top),16);
        });
        IdxLocation loc;
        if (allowAbsent && key==null){originalKey=null;return null;}
        if (key == null || !store.TryGetLocation(prefix,out loc))
            throw new InvalidDataException(branch.Code+" 资源分支不可用。");
        originalKey = key;
        return BlteCodec.Decode(store.ReadBlob(loc),null,key);
    }

    internal static readonly byte[] GeneratedSpec=Encoding.ASCII.GetBytes("b:{256K*=z}\0");
    // The offset into EST is not a constant, and differs from the Encoding ordinal.
    internal static int SpecWidth(byte[] tree) {
        int po=checked((int)CascHash.ReadBE32(tree,12));
        if(po==38)return 0;
        if(po!=46)throw new InvalidDataException("资源目录头长度不受支持。");
        int eo=checked((int)CascHash.ReadBE32(tree,38)),el=checked((int)CascHash.ReadBE32(tree,42));
        int co=checked((int)CascHash.ReadBE32(tree,28)),cl=checked((int)CascHash.ReadBE32(tree,32));
        int w=el==0?0:WidthFor(el);
        if(eo<po || eo+(long)el!=co || co+(long)cl>tree.Length || w>2 || cl%(34+w)!=0)
            throw new InvalidDataException("目录编码表边界或记录宽度异常。");
        return w;
    }
    internal static string SpecAt(byte[] tree,int c,int width) {
        if(width==0)return "b:{256K*=z}";
        int eo=(int)CascHash.ReadBE32(tree,38),len=(int)CascHash.ReadBE32(tree,42);
        int off=ReadVarBE(tree,c+13,width);
        if(off>=len || (off>0 && tree[eo+off-1]!=0))throw new InvalidDataException("编码偏移不在规格起点。");
        int end=Array.IndexOf(tree,(byte)0,eo+off,len-off);
        if(end<=eo+off)throw new InvalidDataException("目录编码规格缺失。");
        return Encoding.ASCII.GetString(tree,eo+off,end-eo-off);
    }
    static byte[] WithStandard(byte[] original,int w,out int offset){
        offset=0;
        if(w==0)return (byte[])original.Clone();
        int eo=(int)CascHash.ReadBE32(original,38),el=(int)CascHash.ReadBE32(original,42);
        for(int p=0;p<el;){
            int end=Array.IndexOf(original,(byte)0,eo+p,el-p);
            if(end<0)throw new InvalidDataException("顶层编码表缺少结束符。");
            if(end-eo-p+1==GeneratedSpec.Length && CascHash.CompareBytes(original,eo+p,GeneratedSpec,0,GeneratedSpec.Length)==0){
                offset=p;return (byte[])original.Clone();
            }
            p=end-eo+1;
        }
        int n=GeneratedSpec.Length,co=eo+el,vo=checked((int)CascHash.ReadBE32(original,20));
        if(WidthFor(el+n)!=w || vo<co || vo>original.Length)throw new InvalidDataException("顶层编码表扩展会改变原目录结构。");
        byte[] extended=new byte[checked(original.Length+n)];
        Buffer.BlockCopy(original,0,extended,0,co);
        Buffer.BlockCopy(GeneratedSpec,0,extended,co,n);
        Buffer.BlockCopy(original,co,extended,co+n,original.Length-co);
        CascHash.WriteBE32(extended,42,(uint)(el+n));
        CascHash.WriteBE32(extended,28,(uint)(co+n));
        CascHash.WriteBE32(extended,20,(uint)(vo+n));
        offset=el;return extended;
    }
    public static byte[] UpdateTopTvfs(byte[] topTvfs, CascRecord rootRec, CascRecord langRec,LanguageBranch branch=null) {
        branch=branch??LanguageBranch.English;
        int width=SpecWidth(topTvfs),offset;
        byte[] result=WithStandard(topTvfs,width,out offset);
        var found=new HashSet<string>();
        WalkTvfsAny(result,(path,p,ix,eo,el)=>{
            if(path!=".root" && path!=branch.Path)return;
            if(!found.Add(path))throw new InvalidDataException("顶层清单路径重复。");
            CascRecord rec=path==".root"?rootRec:langRec;
            if(CascHash.ReadBE32(result,ix+13+width)!=CascHash.ReadBE32(result,p+5))
                throw new InvalidDataException("顶层资源原始长度不一致。");
            Buffer.BlockCopy(rec.EKey,0,result,ix,9);
            CascHash.WriteBE32(result,ix+9,(uint)rec.BlobSize);
            if(width==1)result[ix+13]=(byte)offset;
            if(width==2)CascHash.WriteBE16(result,ix+13,(ushort)offset);
            CascHash.WriteBE32(result,ix+13+width,(uint)rec.RawSize);
            Buffer.BlockCopy(rec.CKey,0,result,ix+17+width,16);
            CascHash.WriteBE32(result,p+5,(uint)rec.RawSize);
        });
        if(found.Count!=2)throw new InvalidDataException("顶层资源入口不完整。");
        return result;
    }
}

internal static class EncodingBuilder {
    static byte[] ToBE40(long val) {
        byte[] b = new byte[5];
        for (int i = 4; i >= 0; i--) { b[i] = (byte)(val & 0xFF); val >>= 8; }
        return b;
    }

    internal static List<string> Recipes(byte[] enc){
        int n=checked((int)CascHash.ReadBE32(enc,18));
        if(n>enc.Length-22)throw new InvalidDataException("Encoding 规格表越界。");
        var result=new List<string>();
        for(int p=22;p<22+n;){
            int end=Array.IndexOf(enc,(byte)0,p,22+n-p);
            if(end<0)throw new InvalidDataException("Encoding 规格表损坏。");
            result.Add(Encoding.ASCII.GetString(enc,p,end-p));p=end+1;
        }
        return result;
    }
    internal static void VerifyEncoded(byte[] enc,Dictionary<string,int> sizes){
        if(sizes.Count==0)return;
        var recipes=Recipes(enc);
        int nc=checked((int)CascHash.ReadBE32(enc,9)),ne=checked((int)CascHash.ReadBE32(enc,13));
        int first=checked(22+(int)CascHash.ReadBE32(enc,18)+nc*(32+4096));
        int pages=checked(first+32*ne);
        if(pages+4096L*ne>enc.Length)throw new InvalidDataException("编码页超出范围。");
        foreach(var wanted in sizes){
            var key=CascHash.FromHex(wanted.Key);
            int lo=0,hi=ne;
            while(lo<hi){
                int mid=(lo+hi)/2;
                if(CascHash.CompareBytes(enc,first+32*mid,key,0,16)<=0)lo=mid+1;else hi=mid;
            }
            int j=lo-1;
            if(j<0)throw new InvalidDataException("编码键缺失。");
            int start=pages+4096*j;
            if(CascHash.CompareBytes(enc,first+j*32+16,CascHash.Md5(CascHash.Slice(enc,start,4096)),0,16)!=0)
                throw new InvalidDataException("编码页摘要不匹配。");
            bool found=false;
            for(int pos=start;pos+25<=start+4096;pos+=25){
                if(CascHash.CompareBytes(enc,pos,key,0,16)!=0)continue;
                uint spec=CascHash.ReadBE32(enc,pos+16);
                if(spec>=recipes.Count || recipes[(int)spec]!="b:{256K*=z}" || enc[pos+20]!=0 || CascHash.ReadBE32(enc,pos+21)!=wanted.Value)
                    throw new InvalidDataException("编码表与资源压缩规格或长度不符。");
                found=true;break;
            }
            if(!found)throw new InvalidDataException("编码页缺少目标记录。");
        }
    }
    public static byte[] Extend(byte[] enc, IEnumerable<CascRecord> recordsList,byte[][] sourceSpecs) {
        var records = recordsList.ToList();
        var fontKeys=new Dictionary<string,byte[]>();
        foreach(var rec in records.Where(r=>r.ExistingFont)){
            string key=CascHash.Hex(rec.CKey);
            byte[] previous;
            if(fontKeys.TryGetValue(key,out previous) && !CascHash.BytesEqual(previous,rec.EKey))
                throw new InvalidDataException("同一字体生成了不同的编码。");
            fontKeys[key]=rec.EKey;
        }
        if (enc.Length < 22 || enc[0] != 'E' || enc[1] != 'N')
            throw new InvalidDataException("Encoding 格式头无效。");
        ushort cs = CascHash.ReadBE16(enc, 5);
        ushort es = CascHash.ReadBE16(enc, 7);
        int nc = (int)CascHash.ReadBE32(enc, 9);
        int ne = (int)CascHash.ReadBE32(enc, 13);
        int specSize = (int)CascHash.ReadBE32(enc, 18);
        if (cs != 4 || es != 4) throw new InvalidDataException("Encoding 页尺寸不是 4096 字节。");

        var recipes=Recipes(enc);
        var additions=new List<byte>();
        var ordinals=new Dictionary<int,uint>();
        foreach(var index in records.Select(r=>r.SpecIndex).Distinct()){
            byte[] bytes=sourceSpecs[index];
            if(bytes.Length<2 || Array.IndexOf(bytes,(byte)0)!=bytes.Length-1)
                throw new InvalidDataException("资源编码规格无法识别。");
            string name=Encoding.ASCII.GetString(bytes,0,bytes.Length-1);
            int ord=recipes.IndexOf(name);
            if(ord<0){ord=recipes.Count;recipes.Add(name);additions.AddRange(bytes);}
            ordinals.Add(index,(uint)ord);
        }
        int pos = 22 + specSize;
        using (var outMs = new MemoryStream(enc.Length + 65536)) {
            outMs.Write(enc, 0, pos);
            outMs.Write(additions.ToArray(),0,additions.Count);
            int[] newCounts = new int[2];

            for (int pass = 0; pass < 2; pass++) {
                bool isCk = pass == 0;
                int count = isCk ? nc : ne;
                int firstPageOff = pos + 32 * count;
                byte[][] pageFirstKeys = new byte[count][];
                for (int i = 0; i < count; i++) pageFirstKeys[i] = CascHash.Slice(enc, pos + 32 * i, 16);

                var inserts = new Dictionary<int, List<byte[]>>();
                foreach (var rec in records) {
                    byte[] key = isCk ? rec.CKey : rec.EKey;
                    int lo = 0, hi = count;
                    while (lo < hi) {
                        int mid = (lo + hi) / 2;
                        if (CascHash.CompareBytes(pageFirstKeys[mid], 0, key, 0, 16) <= 0) lo = mid + 1;
                        else hi = mid;
                    }
                    int pageIdx = Math.Max(0, lo - 1);
                    byte[] row;
                    if (isCk) {
                        row = new byte[38];
                        row[0] = 1;
                        Buffer.BlockCopy(ToBE40(rec.RawSize), 0, row, 1, 5);
                        Buffer.BlockCopy(rec.CKey, 0, row, 6, 16);
                        Buffer.BlockCopy(rec.EKey, 0, row, 22, 16);
                    } else {
                        row = new byte[25];
                        Buffer.BlockCopy(rec.EKey, 0, row, 0, 16);
                        CascHash.WriteBE32(row,16,ordinals[rec.SpecIndex]);
                        Buffer.BlockCopy(ToBE40(rec.BlobSize), 0, row, 20, 5);
                    }
                    List<byte[]> list;
                    if (!inserts.TryGetValue(pageIdx, out list)) {
                        list = new List<byte[]>();
                        inserts[pageIdx] = list;
                    }
                    list.Add(row);
                }

                var changedPages = new Dictionary<int, List<byte[]>>();
                int keyOffset = isCk ? 6 : 0;

                foreach (var kv in inserts) {
                    int idx = kv.Key;
                    int pageOff = firstPageOff + idx * 4096;
                    byte[] page = CascHash.Slice(enc, pageOff, 4096);
                    byte[] expectedMd5 = CascHash.Slice(enc, pos + idx * 32 + 16, 16);
                    if (!CascHash.BytesEqual(CascHash.Md5(page), expectedMd5))
                        throw new InvalidDataException("原版 Encoding 分页 MD5 校验失败。");

                    var pageRows = new List<byte[]>();
                    int k = 0;
                    int minRow = isCk ? 38 : 25;
                    while (k + minRow <= 4096) {
                        if (isCk) {
                            if (page[k] == 0) break;
                        } else {
                            bool anyNonZero = false;
                            for (int b = 0; b < 16; b++) if (page[k + b] != 0) { anyNonZero = true; break; }
                            if (!anyNonZero) break;
                        }
                        int rSize = isCk ? (22 + 16 * page[k]) : 25;
                        if(k+rSize>4096)throw new InvalidDataException("编码记录跨页。");
                        pageRows.Add(CascHash.Slice(page, k, rSize));
                        k += rSize;
                    }

                    if (isCk) {
                        var byKey = new Dictionary<string, byte[]>(StringComparer.Ordinal);
                        foreach (var r in pageRows) byKey[CascHash.Hex(CascHash.Slice(r, 6, 16))] = r;
                        foreach (var extra in kv.Value) {
                            string kh = CascHash.Hex(CascHash.Slice(extra, 6, 16));
                            byte[] oldRow;
                            if (byKey.TryGetValue(kh, out oldRow)) {
                                if(CascHash.CompareBytes(extra,1,oldRow,1,5)!=0)
                                    throw new InvalidDataException("同一内容键的原始长度不一致。");
                                bool dupEk = false;
                                for (int j = 22; j < oldRow.Length; j += 16) {
                                    if (CascHash.CompareBytes(oldRow, j, extra, 22, 16) == 0) { dupEk = true; break; }
                                }
                                if (!dupEk) {
                                    if(oldRow.Length+16>4096)throw new InvalidDataException("增加编码后超出单页容量。");
                                    byte[] merged = new byte[oldRow.Length + 16];
                                    merged[0] = (byte)(oldRow[0] + 1);
                                    Buffer.BlockCopy(extra, 1, merged, 1, 37);
                                    Buffer.BlockCopy(oldRow, 22, merged, 38, oldRow.Length - 22);
                                    byKey[kh] = merged;
                                }
                            } else {
                                byKey[kh] = extra;
                            }
                        }
                        foreach(var item in fontKeys){
                            byte[] row;
                            if(!byKey.TryGetValue(item.Key,out row))continue;
                            int at=22;
                            while(at<row.Length && CascHash.CompareBytes(row,at,item.Value,0,16)!=0)at+=16;
                            if(at==row.Length)throw new InvalidDataException("缺少字体首选编码。");
                            if(at>22){
                                Buffer.BlockCopy(row,22,row,38,at-22);
                                Buffer.BlockCopy(item.Value,0,row,22,16);
                            }
                        }
                        pageRows = byKey.Values.ToList();
                    } else {
                        var byEk = new Dictionary<string, byte[]>(StringComparer.Ordinal);
                        foreach (var r in pageRows) byEk[CascHash.Hex(CascHash.Slice(r, 0, 16))] = r;
                        foreach (var extra in kv.Value) byEk[CascHash.Hex(CascHash.Slice(extra, 0, 16))] = extra;
                        pageRows = byEk.Values.ToList();
                    }

                    pageRows.Sort((a, b) => CascHash.CompareBytes(a, keyOffset, b, keyOffset, 16));
                    var blocks = new List<byte[]>();
                    var cur = new MemoryStream(4096);
                    foreach (var r in pageRows) {
                        if (cur.Length + r.Length > 4096) {
                            byte[] full = new byte[4096];
                            Buffer.BlockCopy(cur.ToArray(), 0, full, 0, (int)cur.Length);
                            blocks.Add(full);
                            cur.SetLength(0);
                        }
                        cur.Write(r, 0, r.Length);
                    }
                    {
                        byte[] last = new byte[4096];
                        Buffer.BlockCopy(cur.ToArray(), 0, last, 0, (int)cur.Length);
                        blocks.Add(last);
                    }
                    changedPages[idx] = blocks;
                }

                int addedPages = changedPages.Values.Sum(v => v.Count - 1);
                newCounts[pass] = count + addedPages;

                for (int idx = 0; idx < count; idx++) {
                    List<byte[]> repl;
                    if (changedPages.TryGetValue(idx, out repl)) {
                        foreach (var blk in repl) {
                            outMs.Write(blk, keyOffset, 16);
                            byte[] md5 = CascHash.Md5(blk);
                            outMs.Write(md5, 0, 16);
                        }
                    } else {
                        outMs.Write(enc, pos + 32 * idx, 32);
                    }
                }
                for (int idx = 0; idx < count; idx++) {
                    List<byte[]> repl;
                    if (changedPages.TryGetValue(idx, out repl)) {
                        foreach (var blk in repl) outMs.Write(blk, 0, 4096);
                    } else {
                        outMs.Write(enc, firstPageOff + 4096 * idx, 4096);
                    }
                }
                pos = firstPageOff + 4096 * count;
            }

            if (pos < enc.Length) outMs.Write(enc, pos, enc.Length - pos);
            byte[] result = outMs.ToArray();
            CascHash.WriteBE32(result,18,(uint)(specSize+additions.Count));
            CascHash.WriteBE32(result, 9, (uint)newCounts[0]);
            CascHash.WriteBE32(result, 13, (uint)newCounts[1]);
            return result;
        }
    }
}

internal sealed class OverlayArchiveWriter : IDisposable {
    readonly string stageDir;
    int currentVol;
    FileStream currentStream;
    public readonly List<string> CreatedVolumeRelPaths = new List<string>();
    public readonly Dictionary<string, Tuple<byte[], long, int>> Entries = new Dictionary<string, Tuple<byte[], long, int>>(StringComparer.Ordinal);

    readonly VolumeLayout layout;
#if TEST
    public OverlayArchiveWriter(string stageDir,int previous) : this(stageDir,
        new VolumeLayout(CascHash.FromHex("d33c856b2c49ce1d9579879ed1000005"),Math.Max(90,previous))) {}
#endif
    readonly CascStoreReader original;
    readonly Dictionary<string,byte[]> written=new Dictionary<string,byte[]>(StringComparer.Ordinal);
    public OverlayArchiveWriter(string stageDir,VolumeLayout verified,CascStoreReader source=null) {
        original=source;
        this.stageDir=stageDir;
        layout=verified;
        this.currentVol=verified.Last;
    }

    void StartNextVolume() {
        if (currentStream != null) {
            currentStream.Flush(true);
            currentStream.Dispose();
            currentStream = null;
        }
        currentVol++;
        if (currentVol >= 1024) throw new InvalidOperationException("数据分卷编号超过 CASC 10 位上限。");
        string rel = "Data/data/data." + currentVol.ToString("D3");
        string full = Path.Combine(stageDir, rel.Replace('/', '\\'));
        Directory.CreateDirectory(Path.GetDirectoryName(full));
        currentStream = new FileStream(full, FileMode.CreateNew, FileAccess.Write, FileShare.None, 262144);
        CreatedVolumeRelPaths.Add(rel);

        for (int i = 0; i < 16; i++) {
            byte[] rev = layout.Key(currentVol,i);
            long addr = ((long)currentVol << 30) + 30L * i;
            byte[] hdr = CascHash.ArchiveHeader(rev, 0, addr, 1);
            byte[] rev9 = CascHash.Slice(rev, 0, 9);
            if(Entries.ContainsKey(CascHash.Hex(rev9)) || (original!=null && original.HasPrefix(rev9)))
                throw new InvalidDataException("新增分段头索引冲突，已停止。");
            Entries[CascHash.Hex(rev9)] = Tuple.Create(rev9, addr, 30);
            currentStream.Write(hdr, 0, 30);
        }
    }

    // Quota planning and archive output must split at exactly the same position.
    internal static bool StartsVolume(long position,int size){
        if(size<=0 || 480L+30+size>(1L<<30))
            throw new InvalidDataException("单条资源长度无效或超过分卷容量。");
        return position==0 || position+30L+size>=0x3ff00000L;
    }

    public void Add(byte[] ekey16, byte[] blte) {
        string k9Hex = CascHash.Hex(CascHash.Slice(ekey16, 0, 9));
        if(Entries.ContainsKey(k9Hex)){
            byte[] prior;
            if(!written.TryGetValue(k9Hex,out prior) || !CascHash.BytesEqual(ekey16,prior))
                throw new InvalidDataException("汉化资源索引前缀冲突，已停止。");
            return;
        }
        IdxLocation old;
        if(original!=null && original.TryGetLocation(CascHash.Slice(ekey16,0,9),out old)){
            if(!CascHash.BytesEqual(original.ReadBlob(old,blte.Length),blte))
                throw new InvalidDataException("新资源与原版同前缀但内容不同，已停止。");
            return;
        }
        if (StartsVolume(currentStream==null?0:currentStream.Position,blte.Length)) {
            StartNextVolume();
            if(Entries.ContainsKey(k9Hex))
                throw new InvalidDataException("新资源与新增分段头索引冲突，已停止。");
        }
        written.Add(k9Hex,(byte[])ekey16.Clone());
        long addr = ((long)currentVol << 30) + currentStream.Position;
        byte[] hdr = CascHash.ArchiveHeader(ekey16, blte.Length, addr, 0);
        currentStream.Write(hdr, 0, 30);
        currentStream.Write(blte, 0, blte.Length);
        byte[] k9 = CascHash.Slice(ekey16, 0, 9);
        Entries[k9Hex] = Tuple.Create(k9, addr, blte.Length + 30);
    }

    public void Finish() {
        if (currentStream != null) {
            currentStream.Flush(true);
            currentStream.Dispose();
            currentStream = null;
        }
    }

    public void Dispose() { Finish(); }

    public static List<string> BuildIndices(
        Dictionary<string, Tuple<byte[], long, int>> newEntries,
        CascStoreReader baseStore,
        string stageDir,
        out uint[] nextGenerations)
    {
        var byBucket = new List<byte[]>[16];
        for (int i = 0; i < 16; i++) byBucket[i] = new List<byte[]>();

        foreach (var item in newEntries.Values) {
            byte[] k9 = item.Item1;
            long addr = item.Item2;
            int size = item.Item3;
            int part = CascHash.Bucket(k9);
            if (size == 30) {
                long offset = addr & 0x3fffffffL;
                part = (int)(offset / 30L);
            }
            byte[] row = new byte[18];
            Buffer.BlockCopy(k9, 0, row, 0, 9);
            for (int b = 4; b >= 0; b--) { row[9 + b] = (byte)(addr & 0xFF); addr >>= 8; }
            Buffer.BlockCopy(BitConverter.GetBytes(size), 0, row, 14, 4);
            byBucket[part].Add(row);
        }

        var outRelPaths = new List<string>(16);
        nextGenerations = new uint[16];

        for (int b = 0; b < 16; b++) {
            byte[] before = baseStore.ActiveIdxBytes[b];
            int origSize = BitConverter.ToInt32(before, 32);
            // Keep the official bucket generation. No second generation for the
            // store to garbage collect at logout. Never discard existing rows.
            var finalRows=new List<byte[]>(origSize/18+byBucket[b].Count);
            var existing=new HashSet<string>(StringComparer.Ordinal);
            for(int pos=40;pos<40+origSize;pos+=18){
                var row=CascHash.Slice(before,pos,18);
                finalRows.Add(row);
                existing.Add(CascHash.Hex(CascHash.Slice(row,0,9)));
            }
            foreach(var row in byBucket[b])
                if(existing.Add(CascHash.Hex(CascHash.Slice(row,0,9))))finalRows.Add(row);
            // Preserve the original precedence when two pre-existing keys share a prefix.
            finalRows=finalRows.OrderBy(x=>x,Comparer<byte[]>.Create((x,y)=>CascHash.CompareBytes(x,0,y,0,9))).ToList();
            uint high=0, low=0;
            int bodyLen=checked(finalRows.Count*18);
            // Authoritative limit after all deduplicated keys, manifests and volume tags.
            Kmt.Check(before.Length,bodyLen,baseStore.ActiveIdxRelPaths[b]);
            if(bodyLen!=origSize && Kmt.HasUpdates(before,origSize))
                throw new InvalidDataException(baseStore.ActiveIdxRelPaths[b]+" KMT 尾区已有数据，不移动或覆盖动态记录。");
            byte[] packed=(byte[])before.Clone();
            int writePos = 40;
            foreach (var r in finalRows) {
                uint h = high, l = baseStore.SingleSeed[b]?0:low;
                CascHash.Lookup3(r, 0, 18, ref h, ref l);
                high = h; low = l;
                Buffer.BlockCopy(r, 0, packed, writePos, 18);
                writePos += 18;
            }
            Buffer.BlockCopy(BitConverter.GetBytes(bodyLen), 0, packed, 32, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(high), 0, packed, 36, 4);

            nextGenerations[b]=baseStore.ActiveIdxGenerations[b];
            string rel=baseStore.ActiveIdxRelPaths[b];
            string full = Path.Combine(stageDir, rel.Replace('/', '\\'));
            Directory.CreateDirectory(Path.GetDirectoryName(full));
            IndexV7.Validate(packed,b,rel);
            File.WriteAllBytes(full, packed);
            outRelPaths.Add(rel);
        }
        return outRelPaths;
    }
}
