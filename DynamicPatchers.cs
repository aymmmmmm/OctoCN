using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

internal sealed class Db2RowTranslation {
    public uint RowId;
    public byte ColOrd;
    public ulong OrigEnMd5;
    public ulong TrimEnMd5;
    public string ZhText;
}

internal sealed class Db2TableSpec {
    public int Fid;
    public string TableName;
    public Db2TableSpec WithColumns(uint layout, ushort count, ushort[] cols) {
        var t=(Db2TableSpec)MemberwiseClone();
        t.LayoutHash=layout;t.FieldCount=count;t.TextCols=cols;return t;
    }
    public uint LayoutHash;
    public ushort FieldCount;
    public bool HasIdCol;
    public ushort ExpectedIdCol;
    public ushort[] TextCols;
    public byte Mode; // 1 = dynamic row merge, 2 = donor-backed with hotfix guard
    public bool IsFixed2;
    public byte[] Base70938EnCKey;
    public byte[] TargetB2ZhCKey;
    public byte[] DonorZhEKey;
    public byte[] DonorZhCKey;
    public int DonorRawSize;
    public byte[] DonorBlob;
    public Dictionary<ulong, Db2RowTranslation> RowsByKey; // ((ulong)RowId << 8) | ColOrd
}

internal enum Db2MergeOutcome {
    DynamicMerged = 0,
    UsedUnchangedDonor = 1,
    PassthroughLiveEnglish = 2
}

internal sealed class Db2MergeResult {
    public Db2MergeOutcome Outcome;
    public byte[] RawBytes;     // non-null when Outcome != UsedUnchangedDonor and not EZ-aliased
    public int AppliedFields;
    public int SkippedHotfixedFields;
    public string Note;
}

internal static partial class Wdc5Merger {
    static ushort U16(byte[] d, int p) { return BitConverter.ToUInt16(d, p); }
    static uint U32(byte[] d, int p) { return BitConverter.ToUInt32(d, p); }
    static ulong U64(byte[] d, int p) { return BitConverter.ToUInt64(d, p); }
    static void Put32(byte[] d, int p, int v) { Buffer.BlockCopy(BitConverter.GetBytes(v), 0, d, p, 4); }
    static void PutU32(byte[] d, int p, uint v) { Buffer.BlockCopy(BitConverter.GetBytes(v), 0, d, p, 4); }

    static void Append32(List<byte> list, int v) { list.AddRange(BitConverter.GetBytes(v)); }
    static void AppendU16(List<byte> list, ushort v) { list.AddRange(BitConverter.GetBytes(v)); }
    static void WriteList32(List<byte> list, int p, int v) {
        byte[] b = BitConverter.GetBytes(v);
        list[p] = b[0]; list[p + 1] = b[1]; list[p + 2] = b[2]; list[p + 3] = b[3];
    }

    public static ulong Md5U64(MD5 md5, string s) {
        byte[] b = Encoding.UTF8.GetBytes(s);
        byte[] h = md5.ComputeHash(b);
        return BitConverter.ToUInt64(h, 0);
    }

    static uint ReadBitpackedId(byte[] d, int rowStart, int stride, ushort bitOffset, ushort bitWidth) {
        int bytePos = rowStart + (bitOffset >> 3);
        int bitShift = bitOffset & 7;
        ulong acc = 0;
        int maxBytes = Math.Min(8, rowStart + stride - bytePos);
        for (int b = 0; b < maxBytes; b++) acc |= ((ulong)d[bytePos + b]) << (8 * b);
        ulong mask = bitWidth >= 32 ? 0xFFFFFFFFUL : ((1UL << bitWidth) - 1UL);
        return (uint)((acc >> bitShift) & mask);
    }

    static byte[] PassthroughLocaleHeader(byte[] rawEn) {
        byte[] copy = (byte[])rawEn.Clone();
        if (copy.Length >= 172 && copy[0] == 'W' && copy[1] == 'D' && copy[2] == 'C' && copy[3] == '5') {
            PutU32(copy, 168, 16u);
        }
        return copy;
    }

    public static Db2MergeResult ProcessTable(Db2TableSpec spec, byte[] liveEnCKey, byte[] liveEnRawOrNull, MD5 md5) {
        bool enUnchangedFrom70938 = liveEnCKey != null && spec.Base70938EnCKey != null && CascHash.BytesEqual(liveEnCKey, spec.Base70938EnCKey);

        // Mode 2 (141 donor-backed static/empty/encrypted tables):
        // If Octo hasn't modified the English table since 70938, use the exact verified donor BLTE record!
        if (spec.Mode == 2 && enUnchangedFrom70938 && spec.DonorBlob != null) {
            return new Db2MergeResult {
                Outcome = Db2MergeOutcome.UsedUnchangedDonor,
                RawBytes = null,
                AppliedFields = 0
            };
        }

        // If live English DB2 is EZ-encrypted (cannot be decoded without TACT key), alias to live English record safely
        if (liveEnRawOrNull == null) {
            return new Db2MergeResult {
                Outcome = Db2MergeOutcome.PassthroughLiveEnglish,
                RawBytes = null,
                Note = spec.TableName + "(" + spec.Fid + "): 加密表已更新，保留新版原表"
            };
        }

        byte[] d = liveEnRawOrNull;
        if (d.Length < 244 || d[0] != 'W' || d[1] != 'D' || d[2] != 'C' || d[3] != '5') {
            return new Db2MergeResult {
                Outcome = Db2MergeOutcome.PassthroughLiveEnglish,
                RawBytes = PassthroughLocaleHeader(d),
                Note = spec.TableName + "(" + spec.Fid + "): 非 WDC5 表头，保留新版原表"
            };
        }

        uint total = U32(d, 136);
        int stride = (int)U32(d, 144);
        uint layout = U32(d, 156);
        ushort fl = U16(d, 172);
        ushort idc = U16(d, 174);
        uint fs = U32(d, 176);
        uint sec = U32(d, 200);

        // Empty table (0 rows) or pure numeric / zero-locstring table (e.g. 982459 TextureFileData!):
        // Locale 16 is only for the historical payload digest. The enUS encoder emits 1.
        if (total == 0 || spec.TextCols.Length == 0) {
            return new Db2MergeResult {
                Outcome = Db2MergeOutcome.DynamicMerged,
                RawBytes = PassthroughLocaleHeader(d),
                AppliedFields = 0
            };
        }

        // Only attempt unique, plaintext, single-section column matches.
        if (layout!=spec.LayoutHash || fs!=spec.FieldCount) {
            ushort[] cols=Relocate(spec,d,md5);
            if(cols!=null) {
                var merged=ProcessTable(spec.WithColumns(layout,(ushort)fs,cols),liveEnCKey,d,md5);
                if(merged.Outcome==Db2MergeOutcome.DynamicMerged)
                    merged.Note=spec.TableName+"("+spec.Fid+"): 已重定位文本列 "+String.Join(",",cols);
                return merged;
            }
        }
        if (layout != spec.LayoutHash || fs != spec.FieldCount) {
            return new Db2MergeResult {
                Outcome = Db2MergeOutcome.PassthroughLiveEnglish,
                RawBytes = PassthroughLocaleHeader(d),
                Note = spec.TableName + "(" + spec.Fid + "): 表列结构已升级，保留新版英文原表"
            };
        }

        if (sec == 0 || 204L + 40L * sec + 4L * fs + 24L * fs > d.Length) {
            return new Db2MergeResult {
                Outcome = Db2MergeOutcome.PassthroughLiveEnglish,
                RawBytes = PassthroughLocaleHeader(d),
                Note = spec.TableName + "(" + spec.Fid + "): 分段头越界，保留新版英文原表"
            };
        }

        // Check section 0 encryption key
        if (U64(d, 204) != 0UL) {
            return new Db2MergeResult {
                Outcome = Db2MergeOutcome.PassthroughLiveEnglish,
                RawBytes = PassthroughLocaleHeader(d),
                Note = spec.TableName + "(" + spec.Fid + "): 首段加密，保留新版原表"
            };
        }

        try {
            int off = (int)U32(d, 212);
            int n = (int)U32(d, 216);
            int sz = (int)U32(d, 220);
            int end = (int)U32(d, 224);
            int il = (int)U32(d, 228);
            int rel = (int)U32(d, 232);
            int od = (int)U32(d, 236);
            int copies = (int)U32(d, 240);

            int strbase = off + n * stride;
            int strend = strbase + sz;
            int footer = end != 0 ? end : strend;
            int cp = footer + il;
            int offsets = cp + 8 * copies;
            int limit = offsets + rel + od * 10;

            if (n < 0 || stride <= 0 || off < 204 || limit > d.Length || (sec == 1 && limit != d.Length)) {
                return new Db2MergeResult {
                    Outcome = Db2MergeOutcome.PassthroughLiveEnglish,
                    RawBytes = PassthroughLocaleHeader(d),
                    Note = spec.TableName + "(" + spec.Fid + "): 分段长度变化，保留新版原表"
                };
            }

            int metaBase = 204 + 40 * (int)sec + 4 * (int)fs;
            ushort[] metaBit = new ushort[fs];
            ushort[] metaWidth = new ushort[fs];
            uint[] metaExtra = new uint[fs];
            uint[] metaStorage = new uint[fs];
            for (int i = 0; i < fs; i++) {
                int mp = metaBase + i * 24;
                metaBit[i] = U16(d, mp);
                metaWidth[i] = U16(d, mp + 2);
                metaExtra[i] = U32(d, mp + 4);
                metaStorage[i] = U32(d, mp + 8);
            }
            foreach (ushort tc in spec.TextCols) {
                if (tc >= fs || metaWidth[tc] != 32 || metaExtra[tc] != 0 || metaStorage[tc] != 0) {
                    return new Db2MergeResult {
                        Outcome = Db2MergeOutcome.PassthroughLiveEnglish,
                        RawBytes = PassthroughLocaleHeader(d),
                        Note = spec.TableName + "(" + spec.Fid + "): 文本列存储格式变化，保留新版原表"
                    };
                }
            }

            // Extract section 0 row IDs
            uint[] ids = new uint[n];
            if ((fl & 4) != 0) {
                if (il != n * 4 || footer + il > d.Length) throw new InvalidDataException("ID 列表长度不匹配");
                for (int j = 0; j < n; j++) ids[j] = U32(d, footer + 4 * j);
            } else {
                if (il != 0 || idc >= fs || (metaStorage[idc] != 0 && metaStorage[idc] != 1 && metaStorage[idc] != 5))
                    throw new InvalidDataException("内联 ID 列元数据变化");
                for (int j = 0; j < n; j++) ids[j] = ReadBitpackedId(d, off + j * stride, stride, metaBit[idc], metaWidth[idc]);
            }

            int kCount = spec.TextCols.Length;
            int applied = 0;
            int skippedHotfix = 0;

            // Sparse offset-map single-section table (e.g. Spell 1140089, QuestV2 1572924)
            if (end != 0) {
                if (sec != 1 || n != od || rel != 0) {
                    return new Db2MergeResult {
                        Outcome = Db2MergeOutcome.PassthroughLiveEnglish,
                        RawBytes = PassthroughLocaleHeader(d),
                        Note = spec.TableName + "(" + spec.Fid + "): 稀疏表多段化，保留新版原表"
                    };
                }

                string[][] origStrings = new string[n][];
                byte[][] rawRows = new byte[n][];
                byte[][] rawTails = new byte[n][];
                int minTailLen = int.MaxValue;

                for (int j = 0; j < n; j++) {
                    int rAt = (int)U32(d, offsets + 6 * j);
                    int rLen = U16(d, offsets + 6 * j + 4);
                    byte[] row = CascHash.Slice(d, rAt, rLen);
                    rawRows[j] = row;
                    string[] sArr = new string[kCount];
                    int cur = 0;
                    for (int k = 0; k < kCount; k++) {
                        int nul = Array.IndexOf(row, (byte)0, cur);
                        if (nul < 0) throw new InvalidDataException("稀疏行字符串缺少结尾 NUL");
                        sArr[k] = Encoding.UTF8.GetString(row, cur, nul - cur);
                        cur = nul + 1;
                    }
                    origStrings[j] = sArr;
                    byte[] tailWithPad = CascHash.Slice(row, cur, row.Length - cur);
                    rawTails[j] = tailWithPad;
                    if (tailWithPad.Length < minTailLen) minTailLen = tailWithPad.Length;
                }

                int tailSize = spec.Fid == 1572924 ? 302 : (spec.Fid == 1140089 ? 0 : (minTailLen == int.MaxValue ? 0 : minTailLen));

                var outBytes = new List<byte>(d.Length + 524288);
                for (int i = 0; i < off; i++) outBytes.Add(d[i]);
                WriteList32(outBytes, 168, 16);

                var offMap = new List<byte>(n * 6);
                for (int j = 0; j < n; j++) {
                    uint rowId = ids[j];
                    string[] orig = origStrings[j];
                    string[] target = null;
                    for (byte k = 0; k < kCount; k++) {
                        Db2RowTranslation tr;
                        if (spec.RowsByKey != null && spec.RowsByKey.TryGetValue(((ulong)rowId << 8) | k, out tr)) {
                            if (SelectTranslation(spec.Fid,rowId,k,md5,orig[k],ref tr)) {
                                if (target == null) target = (string[])orig.Clone();
                                target[k] = tr.ZhText;
                                applied++;
                            } else {
                                skippedHotfix++;
                            }
                        }
                    }

                    byte[] finalRow;
                    if (target == null) {
                        finalRow = rawRows[j];
                    } else {
                        using (var rms = new MemoryStream()) {
                            for (int k = 0; k < kCount; k++) {
                                byte[] sb = Encoding.UTF8.GetBytes(target[k]);
                                rms.Write(sb, 0, sb.Length);
                                rms.WriteByte(0);
                            }
                            if (tailSize > 0) {
                                if (rawTails[j].Length < tailSize) throw new InvalidDataException("稀疏行尾部长度不足");
                                rms.Write(rawTails[j], 0, tailSize);
                            }
                            int pad = (4 - ((int)rms.Length & 3)) & 3;
                            for (int p = 0; p < pad; p++) rms.WriteByte(0);
                            finalRow = rms.ToArray();
                        }
                    }

                    Append32(offMap, outBytes.Count);
                    AppendU16(offMap, checked((ushort)finalRow.Length));
                    outBytes.AddRange(finalRow);
                }

                WriteList32(outBytes, 224, outBytes.Count);
                for (int i = end; i < offsets; i++) outBytes.Add(d[i]);
                outBytes.AddRange(offMap);
                for (int i = offsets + offMap.Count; i < d.Length; i++) outBytes.Add(d[i]);

                return new Db2MergeResult {
                    Outcome = Db2MergeOutcome.DynamicMerged,
                    RawBytes = outBytes.ToArray(),
                    AppliedFields = applied,
                    SkippedHotfixedFields = skippedHotfix
                };
            }

            // Dense string-pool table (end == 0)
            int rowBias = ((int)total - n) * stride;
            string[][] denseOrig = new string[n][];
            for (int j = 0; j < n; j++) {
                string[] sArr = new string[kCount];
                for (int k = 0; k < kCount; k++) {
                    int p = off + j * stride + (metaBit[spec.TextCols[k]] >> 3);
                    int relOff = BitConverter.ToInt32(d, p);
                    if (relOff == 0) {
                        sArr[k] = "";
                    } else {
                        int sStart = p + relOff - rowBias;
                        if (sStart < strbase || sStart >= strend) throw new InvalidDataException("字符串池偏移越界");
                        int nul = Array.IndexOf(d, (byte)0, sStart, strend - sStart);
                        if (nul < 0) throw new InvalidDataException("字符串池缺少结尾 NUL");
                        sArr[k] = Encoding.UTF8.GetString(d, sStart, nul - sStart);
                    }
                }
                denseOrig[j] = sArr;
            }

            if (sec == 1) {
                var outBytes = new List<byte>(d.Length + 262144);
                for (int i = 0; i < strend; i++) outBytes.Add(d[i]);
                WriteList32(outBytes, 168, 16);
                var pool = new Dictionary<string, int>(StringComparer.Ordinal);

                for (int j = 0; j < n; j++) {
                    uint rowId = ids[j];
                    string[] orig = denseOrig[j];
                    for (byte k = 0; k < kCount; k++) {
                        Db2RowTranslation tr;
                        if (spec.RowsByKey == null || !spec.RowsByKey.TryGetValue(((ulong)rowId << 8) | k, out tr))
                            continue;
                        if (!SelectTranslation(spec.Fid,rowId,k,md5,orig[k],ref tr)) {
                            skippedHotfix++;
                            continue;
                        }
                        string zhStr = tr.ZhText;
                        if (zhStr == orig[k] || string.IsNullOrEmpty(zhStr)) continue;

                        int p = off + j * stride + (metaBit[spec.TextCols[k]] >> 3);
                        int poolPos;
                        if (!pool.TryGetValue(zhStr, out poolPos)) {
                            poolPos = outBytes.Count;
                            pool[zhStr] = poolPos;
                            outBytes.AddRange(Encoding.UTF8.GetBytes(zhStr));
                            outBytes.Add(0);
                        }
                        WriteList32(outBytes, p, poolPos - p);
                        applied++;
                    }
                }

                int newPoolSize = outBytes.Count - strbase;
                WriteList32(outBytes, 148, newPoolSize);
                WriteList32(outBytes, 220, newPoolSize);
                for (int i = strend; i < d.Length; i++) outBytes.Add(d[i]);

                return new Db2MergeResult {
                    Outcome = Db2MergeOutcome.DynamicMerged,
                    RawBytes = outBytes.ToArray(),
                    AppliedFields = applied,
                    SkippedHotfixedFields = skippedHotfix
                };
            }

            // Multi-section dense table (e.g. FIXED 1260179 & 1280620, or hotfixed multi-section table):
            // Rebuild section 0 string pool in-place within sz bytes so subsequent sections (even encrypted ones) never shift!
            byte[] fixedOut = (byte[])d.Clone();
            PutU32(fixedOut, 168, 16u);
            var fixedPool = new List<byte>(sz);
            var fixedOffsets = new Dictionary<string, int>(StringComparer.Ordinal);

            // First calculate space needed by unchanged strings if we have to budget-cap in extreme hotfixes
            string[][] chosen = new string[n][];
            for (int j = 0; j < n; j++) {
                uint rowId = ids[j];
                string[] orig = denseOrig[j];
                string[] rowChosen = (string[])orig.Clone();
                for (byte k = 0; k < kCount; k++) {
                    Db2RowTranslation tr;
                    if (spec.RowsByKey != null && spec.RowsByKey.TryGetValue(((ulong)rowId << 8) | k, out tr)) {
                        if (SelectTranslation(spec.Fid,rowId,k,md5,orig[k],ref tr)) {
                            rowChosen[k] = tr.ZhText;
                            applied++;
                        } else {
                            skippedHotfix++;
                        }
                    }
                }
                chosen[j] = rowChosen;
            }

            for (int j = 0; j < n; j++) {
                for (int k = 0; k < kCount; k++) {
                    int p = off + j * stride + (metaBit[spec.TextCols[k]] >> 3);
                    string txt = chosen[j][k];
                    if (txt.Length == 0 && U32(d, p) == 0u) continue;
                    int absOff;
                    if (!fixedOffsets.TryGetValue(txt, out absOff)) {
                        byte[] tb = Encoding.UTF8.GetBytes(txt);
                        if (fixedPool.Count + tb.Length + 1 > sz) {
                            // Pool budget exceeded after an Octo hotfix expanded section 0 -> safe English passthrough for this 1 table
                            return new Db2MergeResult {
                                Outcome = Db2MergeOutcome.PassthroughLiveEnglish,
                                RawBytes = PassthroughLocaleHeader(d),
                                Note = spec.TableName + "(" + spec.Fid + "): 多段固定池空间不足，保留新版原表"
                            };
                        }
                        absOff = strbase + fixedPool.Count;
                        fixedOffsets[txt] = absOff;
                        fixedPool.AddRange(tb);
                        fixedPool.Add(0);
                    }
                    Put32(fixedOut, p, absOff - p + rowBias);
                }
            }

            Array.Clear(fixedOut, strbase, sz);
            Buffer.BlockCopy(fixedPool.ToArray(), 0, fixedOut, strbase, fixedPool.Count);
            return new Db2MergeResult {
                Outcome = Db2MergeOutcome.DynamicMerged,
                RawBytes = fixedOut,
                AppliedFields = applied,
                SkippedHotfixedFields = skippedHotfix
            };
        } catch (Exception ex) {
            return new Db2MergeResult {
                Outcome = Db2MergeOutcome.PassthroughLiveEnglish,
                RawBytes = PassthroughLocaleHeader(d),
                Note = spec.TableName + "(" + spec.Fid + "): " + ex.Message + "，已自动保留新版原表"
            };
        }
    }

    static bool MatchesSourceString(MD5 md5, string currentEn, Db2RowTranslation tr) {
        ulong hFull = Md5U64(md5, currentEn);
        if (hFull == tr.OrigEnMd5) return true;
        ulong hTrim = Md5U64(md5, currentEn.Trim());
        return hTrim == tr.TrimEnMd5;
    }
}

internal sealed class LuaHunkSpec {
    public byte Flags; // bit 0 = at_bof, bit 1 = at_eof
    public string CtxOld;
    public string CtxNew;
    public string CoreOld;
    public string CoreNew;
}

internal sealed class LuaScriptSpec {
    public int Fid;
    public byte[] Base70938CKey;
    public byte[] TargetB2CKey;
    public bool IsHost;
    public int HostProviderPrefixBytes;
    public LuaHunkSpec[] Hunks;
}

internal enum LuaPatchOutcome {
    FullPatched = 0,
    HostProviderOnly = 1,
    SkippedKeepOriginal = 2
}

internal sealed class LuaPatchResult {
    public LuaPatchOutcome Outcome;
    public byte[] PatchedUtf8;
    public string Note;
}

internal static partial class LuaPatcher {
    static readonly Encoding Utf8NoBom = new UTF8Encoding(false, true);

    internal static byte[] Tooltip556(byte[] patched,bool pluginLocale=true) {
        string text=Utf8NoBom.GetString(patched);
        const string marker="local function cn51Tip(frame,line,x)";
        const string route="    local localized=cn511Line(data,line,x)";
        int pos=text.IndexOf(marker,StringComparison.Ordinal);
        if(pos<0 || pos!=text.LastIndexOf(marker,StringComparison.Ordinal))return null;
        int call=text.IndexOf(route,pos,StringComparison.Ordinal);
        if(call<0 || call!=text.IndexOf(route,StringComparison.Ordinal) || call!=text.LastIndexOf(route,StringComparison.Ordinal))return null;
        var code=new Lexed(text);
        if(!code.Valid || code.Fingerprint(text,pos,marker.Length)!="chunk|chunk/cn51Tip" ||
            code.Fingerprint(text,call,route.Length)!="chunk/cn51Tip|chunk/cn51Tip")return null;
        using(var input=typeof(LuaPatcher).Assembly.GetManifestResourceStream("Tooltip556.gz"))
        using(var uncompressed=new System.IO.Compression.GZipStream(input,System.IO.Compression.CompressionMode.Decompress))
        using(var reader=new StreamReader(uncompressed,Utf8NoBom,true)){
            text=text.Insert(call,"    local translated=cn556Line(data,line,x,frame)\n    if translated~=x then return translated end\n");
            var rules=reader.ReadToEnd();
            const string flag="local pluginCompatibility=true -- OctoCN5512";
            if(!pluginLocale)rules=rules.Replace(flag,"local pluginCompatibility=false -- OctoCN5512");
            return Utf8NoBom.GetBytes(text.Insert(pos,rules+"\n"));
        }
    }
    public static LuaPatchResult Apply(LuaScriptSpec spec, byte[] liveUtf8) {
        string live;
        try {
            live = Utf8NoBom.GetString(liveUtf8);
        } catch {
            return new LuaPatchResult {
                Outcome = LuaPatchOutcome.SkippedKeepOriginal,
                Note = "界面脚本 (" + spec.Fid + ") 编码异常，已保留原脚本"
            };
        }

        var sha=CascHash.Sha256Hex(liveUtf8);
        bool baseline=spec.Base70938CKey!=null && CascHash.BytesEqual(CascHash.Md5(liveUtf8),spec.Base70938CKey);
        string cur=null;
        if(spec.Fid==13200621 && sha=="761f1ba0d85caf5bf10843484533aa77c97ce86ec22a46c3f62d21a0359a7e6f"){
            cur=Panel(live);
        }else if(baseline || Known70938(spec.Fid,sha)){
            // Reconstruct the immutable, reviewed script and verify the pinned output.
            cur=live;
            int pos=0;
            foreach(var h in spec.Hunks){
                if(h.CtxOld.Length==0){cur=null;break;}
                int at=cur.IndexOf(h.CtxOld,pos,StringComparison.Ordinal);
                string old=h.CtxOld,value=h.CtxNew;
                if(at<0 && h.CoreOld.Length>=12){
                    at=Unique(cur,h.CoreOld);old=h.CoreOld;value=h.CoreNew;
                }
                if(at<pos){cur=null;break;}
                cur=cur.Substring(0,at)+value+cur.Substring(at+old.Length);
                pos=at+value.Length;
            }
            if(baseline && (cur==null || !CascHash.BytesEqual(CascHash.Md5(Utf8NoBom.GetBytes(cur)),spec.TargetB2CKey)))
                throw new InvalidDataException("脚本基线输出不匹配 "+spec.Fid);
        }else if(!ApplyReviewedHotfix(spec,live,out cur))cur=null;

        if(cur!=null && cur!=live){
            return new LuaPatchResult {Outcome=LuaPatchOutcome.FullPatched,PatchedUtf8=Utf8NoBom.GetBytes(cur)};
        }

        // Special resilience for HOST (5613055): even if Octo rewrites tooltip hooks inside 5613055,
        // still prepend the standalone OctoCN52Lookup global dictionary provider so all other 26 UI scripts work!
        if (spec.IsHost && spec.HostProviderPrefixBytes > 0 && spec.Hunks.Length > 0) {
            byte[] h0NewBytes = Utf8NoBom.GetBytes(spec.Hunks[0].CtxNew);
            if (spec.HostProviderPrefixBytes <= h0NewBytes.Length) {
                string providerPrefix = Utf8NoBom.GetString(h0NewBytes, 0, spec.HostProviderPrefixBytes);
                if (!live.Contains("OctoCN52Lookup") && !live.Contains("cn52dispatch") && new Lexed(live).Valid) {
                    return new LuaPatchResult {
                        Outcome = LuaPatchOutcome.HostProviderOnly,
                        PatchedUtf8 = Utf8NoBom.GetBytes(providerPrefix + "\n" + live.TrimStart((char)0xfeff)),
                        Note = "主词库宿主脚本 (5613055) 挂钩点已热更，仅提供共享词库。动态提示和插件简中兼容未启用，未安装辅助插件。"
                    };
                }
            }
        }

        return new LuaPatchResult {
            Outcome = LuaPatchOutcome.SkippedKeepOriginal,
            Note = "界面脚本 (" + spec.Fid + ") 目标函数已热更，已自动跳过并保留新版脚本"
        };
    }
}
