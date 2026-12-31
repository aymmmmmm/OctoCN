using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

internal sealed class NativePayloadData {
    public byte[][] Specs;
    public readonly List<EmbeddedAssetItem> EmbeddedAssets = new List<EmbeddedAssetItem>();
    public readonly List<Db2TableSpec> Db2Tables = new List<Db2TableSpec>();
    public readonly List<LuaScriptSpec> UiScripts = new List<LuaScriptSpec>();
    public readonly List<DonorAssetItem> DonorAssets = new List<DonorAssetItem>();

    public sealed class EmbeddedAssetItem {
        public byte[] EKey;
        public byte[] ZhCKey;
        public int RawSize;
        public int[] Fids;
        public byte[] Blte;
    }

    public sealed class DonorAssetItem {
        public byte[] PreferredEKey;
        public byte[] OrigZhCKey;
        public int BlteSize;
        public int ZhRawSize;
        public byte ZhSpecIdx;
        public byte[] BlteSha256;
        public FallbackSpec[] Fids;
    }

    public static NativePayloadData Parse(byte[] raw) {
        var d = new NativePayloadData();
        using (var ms = new MemoryStream(raw, false))
        using (var r = new BinaryReader(ms, Encoding.UTF8)) {
            int specCount = r.ReadUInt16();
            d.Specs = new byte[specCount][];
            for (int i = 0; i < specCount; i++) {
                int len = r.ReadUInt16();
                d.Specs[i] = r.ReadBytes(len);
            }

            int embCount = r.ReadInt32();
            for (int i = 0; i < embCount; i++) {
                var e = new EmbeddedAssetItem();
                e.EKey = r.ReadBytes(16);
                e.ZhCKey = r.ReadBytes(16);
                e.RawSize = r.ReadInt32();
                int fc = r.ReadByte();
                e.Fids = new int[fc];
                for (int k = 0; k < fc; k++) e.Fids[k] = r.ReadInt32();
                int blen = r.ReadInt32();
                e.Blte = r.ReadBytes(blen);
                d.EmbeddedAssets.Add(e);
            }

            int db2Count = r.ReadInt32();
            for (int i = 0; i < db2Count; i++) {
                var t = new Db2TableSpec();
                t.Fid = r.ReadInt32();
                t.LayoutHash = r.ReadUInt32();
                t.FieldCount = r.ReadUInt16();
                t.HasIdCol = r.ReadByte() != 0;
                t.ExpectedIdCol = r.ReadUInt16();
                int tcLen = r.ReadByte();
                t.TextCols = new ushort[tcLen];
                for (int k = 0; k < tcLen; k++) t.TextCols[k] = r.ReadUInt16();
                t.Mode = r.ReadByte();
                t.IsFixed2 = r.ReadByte() != 0;
                int nameLen = r.ReadUInt16();
                t.TableName = Encoding.UTF8.GetString(r.ReadBytes(nameLen));
                t.Base70938EnCKey = r.ReadBytes(16);
                t.TargetB2ZhCKey = r.ReadBytes(16);
                if (t.Mode == 2) {
                    t.DonorZhEKey = r.ReadBytes(16);
                    t.DonorZhCKey = r.ReadBytes(16);
                    t.DonorRawSize = r.ReadInt32();
                    int dBlobLen = r.ReadInt32();
                    t.DonorBlob = r.ReadBytes(dBlobLen);
                }
                int rowOpsCount = r.ReadInt32();
                if (rowOpsCount > 0) {
                    t.RowsByKey = new Dictionary<ulong, Db2RowTranslation>(rowOpsCount);
                    for (int k = 0; k < rowOpsCount; k++) {
                        var tr = new Db2RowTranslation();
                        tr.RowId = r.ReadUInt32();
                        tr.ColOrd = r.ReadByte();
                        tr.OrigEnMd5 = r.ReadUInt64();
                        tr.TrimEnMd5 = r.ReadUInt64();
                        int zLen = r.ReadInt32();
                        tr.ZhText = Encoding.UTF8.GetString(r.ReadBytes(zLen));
                        t.RowsByKey[((ulong)tr.RowId << 8) | tr.ColOrd] = tr;
                    }
                }
                d.Db2Tables.Add(t);
            }

            int uiCount = r.ReadInt32();
            for (int i = 0; i < uiCount; i++) {
                var u = new LuaScriptSpec();
                u.Fid = r.ReadInt32();
                u.Base70938CKey = r.ReadBytes(16);
                u.TargetB2CKey = r.ReadBytes(16);
                u.IsHost = r.ReadByte() != 0;
                u.HostProviderPrefixBytes = r.ReadInt32();
                int hCount = r.ReadUInt16();
                u.Hunks = new LuaHunkSpec[hCount];
                for (int k = 0; k < hCount; k++) {
                    var h = new LuaHunkSpec();
                    h.Flags = r.ReadByte();
                    int coLen = r.ReadInt32();
                    int cnLen = r.ReadInt32();
                    int roLen = r.ReadInt32();
                    int rnLen = r.ReadInt32();
                    h.CtxOld = Encoding.UTF8.GetString(r.ReadBytes(coLen));
                    h.CtxNew = Encoding.UTF8.GetString(r.ReadBytes(cnLen));
                    h.CoreOld = Encoding.UTF8.GetString(r.ReadBytes(roLen));
                    h.CoreNew = Encoding.UTF8.GetString(r.ReadBytes(rnLen));
                    u.Hunks[k] = h;
                }
                d.UiScripts.Add(u);
            }

            int donorCount = r.ReadInt32();
            for (int i = 0; i < donorCount; i++) {
                var da = new DonorAssetItem();
                da.PreferredEKey = r.ReadBytes(16);
                da.OrigZhCKey = r.ReadBytes(16);
                da.BlteSize = r.ReadInt32();
                da.ZhRawSize = r.ReadInt32();
                da.ZhSpecIdx = r.ReadByte();
                da.BlteSha256 = r.ReadBytes(32);
                int fc = r.ReadByte();
                da.Fids = new FallbackSpec[fc];
                for (int k = 0; k < fc; k++) {
                    var fb = new FallbackSpec();
                    fb.OrigZhCKey = da.OrigZhCKey;
                    fb.Fid = r.ReadInt32();
                    fb.Mode = r.ReadByte();
                    if (fb.Mode == 1 || fb.Mode == 2) {
                        fb.EnCKey = r.ReadBytes(16);
                        fb.EnEKey9 = r.ReadBytes(9);
                        fb.EnBlobLen = r.ReadInt32();
                        fb.EnRawSize = r.ReadInt32();
                        fb.EnSpecIdx = r.ReadByte();
                        fb.EnGroupA = r.ReadUInt32();
                        fb.EnGroupB = r.ReadUInt32();
                        fb.EnGroupFlag = r.ReadByte();
                        fb.EnHasName = r.ReadByte() != 0;
                        fb.EnNameHash = r.ReadBytes(8);
                    }
                    da.Fids[k] = fb;
                }
                d.DonorAssets.Add(da);
            }

            if (ms.Position != ms.Length)
                throw new InvalidDataException("安装包原生载荷长度不对齐。");
        }
        return d;
    }
}

internal sealed partial class Installer {
    public const string Store = "OctoCN-Community5512";
    public const string Addon = "_forever_/Interface/AddOns/OctoCN53";
    const string Toc = "OctoCN53.toc", Lua = "Names.lua";
    const string Build = ".build.info", Mem = "Data/data/shmem", Wtf = "_forever_/WTF/Config.wtf";
    string storeDir=Store;
    string State {get{return storeDir+"/active.txt";}}
    string Pending {get{return storeDir+"/pending.txt";}}
    bool HasPending {get{return !retiringPrevious && File.Exists(P(Pending));}}
    string Journal {get{return HasPending?Pending:State;}}
    static readonly string[] LegacyStores = {
        "OctoCN-Community41", "OctoCN-Community50", "OctoCN-Community501", "OctoCN-Community502",
        "OctoCN-Community503", "OctoCN-Community504", "OctoCN-Community505", "OctoCN-Community506",
        "OctoCN-Community507", "OctoCN-Community508", "OctoCN-Community509", "OctoCN-Community510",
        "OctoCN-Community5100", "OctoCN-Community511", "OctoCN-Community512", "OctoCN-Community513",
        "OctoCN-Community514", "OctoCN-Community515", "OctoCN-Community516", "OctoCN-Community520",
        "OctoCN-Community520B2", "OctoCN-Community530", "OctoCN-Community531", "OctoCN-Community540", "OctoCN-Community550", "OctoCN-Community551", "OctoCN-Community552", "OctoCN-Community553", "OctoCN-Community554", "OctoCN-Community555", "OctoCN-Community556", V557, V558, V559, V5510, V5511
    };

    static readonly Encoding Latin = Encoding.GetEncoding(28591);
    public readonly string Root;
    readonly string source;
    readonly Action<int, string> progress;
    public string Donor;
    public bool AllowNoDonor;
    public bool TextOnly;
    public int FontMode=0;
    public bool PluginLocale=true;
    public string Result = "";
    internal bool NeedsRestore, Unsupported, LimitedCheck;
    void RequireRestore(string reason) {
        NeedsRestore=true;
        throw new InvalidOperationException(reason);
    }
    string transaction;

    string BackupDir { get { return storeDir + "/backups/" + transaction + "/"; } }
    string StageDir { get { return storeDir + "/staging/" + transaction + "/"; } }
    string PlanRel { get { return BackupDir + "plan.txt"; } }

    public bool Installed { get { return File.Exists(P(State)) || HasPending; } }
    public bool Partial { get { return Directory.Exists(P(Addon)); } }

    public bool IsSupersededByLauncherUpdate() {
        if(!Installed || HasPending || !File.Exists(P(Build)) || ReadState()!="installed")return false;
        var owner=LiveOwner(LoadPlan());
        Need(owner!=BuildOwner.Conflict,Foreign(Build));
        return owner!=BuildOwner.Chinese;
    }

    static void Need(bool ok, string msg) { if (!ok) throw new InvalidOperationException(msg); }

    public Installer(string path, string package, Action<int, string> cb) {
        Need(!string.IsNullOrWhiteSpace(path) && Path.IsPathRooted(path), "请选择游戏目录。");
        Root = Path.GetFullPath(path).TrimEnd('\\');
        Need(Root.Length > 3 && Root.Length <= 112 && Regex.IsMatch(Root, @"^[a-zA-Z]:\\") && Directory.Exists(Root),
            "请选择本地游戏目录，路径不能超过 112 个字符。");
        source = package;
        progress = cb ?? ((a, b) => { });
        CheckTree(Root);
    }

    // Many historical marker paths do not exist. Avoid throwing exceptions
    // for ordinary misses, but never swallow access errors or skip a parent.
    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet=System.Runtime.InteropServices.CharSet.Unicode, ExactSpelling=true, SetLastError=true)]
    static extern uint GetFileAttributesW(string name);
    public static void CheckTree(string p) {
        for(var q=p;!string.IsNullOrEmpty(q);q=Path.GetDirectoryName(q)){
            uint flags=GetFileAttributesW(q);
            if(flags==UInt32.MaxValue){
                int error=System.Runtime.InteropServices.Marshal.GetLastWin32Error();
                if(error==2 || error==3)continue;
                throw new IOException("无法确认路径安全："+q,new System.ComponentModel.Win32Exception(error));
            }
            Need((flags & (uint)FileAttributes.ReparsePoint)==0,"不支持链接目录或重定向文件: "+q);
        }
    }

    public string P(string rel) {
        string p = Path.GetFullPath(Path.Combine(Root, rel.Replace('/', '\\')));
        Need(p.StartsWith(Root + "\\", StringComparison.OrdinalIgnoreCase), "路径不在游戏目录中。");
        CheckTree(p);
        return p;
    }

    void Atomic(string rel, byte[] bytes, bool replace) {
        string p = P(rel);
        Directory.CreateDirectory(Path.GetDirectoryName(p));
        string tmp = Path.Combine(Path.GetDirectoryName(p), Guid.NewGuid().ToString("N").Substring(0, 16) + ".tmp");
        bool created = false;
        try {
            using (var f = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None)) {
                created = true;
                f.Write(bytes, 0, bytes.Length);
                f.Flush(true);
            }
            P(rel);
            if (replace && File.Exists(p)) File.Replace(tmp, p, null);
            else File.Move(tmp, p);
        } finally {
            if (created && File.Exists(tmp)) File.Delete(tmp);
        }
    }

    static readonly string[] BusyProcs = { "Wow", "OctoLauncher", "svptr-install", "aria2c" };
    internal bool RelevantProcess(string name,string path){
        if(String.IsNullOrEmpty(path))return true;
        string file=Path.GetFullPath(path);
        if(file.StartsWith(Root+"\\",StringComparison.OrdinalIgnoreCase))return true;
        if(name=="Wow")return false; // another installation
        // The shared launcher can update clients outside its installation tree.
        if(name=="OctoLauncher")return true;
        string central=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","OctoLauncher");
        return file.StartsWith(central+"\\",StringComparison.OrdinalIgnoreCase) ||
            file.IndexOf("\\OctoLauncher\\",StringComparison.OrdinalIgnoreCase)>=0;
    }
    internal void Idle(){
#if TEST
        if (Test.ForceBusy) throw new InvalidOperationException("游戏运行中");
#else
        foreach(string name in BusyProcs){
            var processes=Process.GetProcessesByName(name);
            try{
                foreach(var proc in processes){
                    string file=null;
                    try{
                        if(proc.HasExited)continue;
                        file=proc.MainModule.FileName;
                    }catch(InvalidOperationException){continue;}
                     catch(System.ComponentModel.Win32Exception){}
                    Need(!RelevantProcess(name,file),"检测到 "+name+".exe（PID "+proc.Id+"）"+
                        (file==null?"，路径不可确认":"，可能正在使用所选目录")+"。请退出相关程序并等待更新结束再试。");
                }
            }finally{foreach(var proc in processes)proc.Dispose();}
        }
#endif
    }

    public static bool IsSetup(string path) {
        try { return File.Exists(path) && new FileInfo(path).Length > Map.PayloadSize; }
        catch { return false; }
    }

    byte[] ReadStubAndVerifyPayload(FileStream fs) {
        long stubLen = fs.Length - Map.PayloadSize;
        Need(stubLen > 0 && stubLen < 3145728, "请使用完整的 5.7.1 安装包运行此操作。");
        fs.Position = 0;
        byte[] stub = new byte[(int)stubLen];
        Need(fs.Read(stub, 0, stub.Length) == stub.Length, "无法读取安装器主体。");
        using (var sha = new SHA256Cng()) {
            string actual = BitConverter.ToString(sha.ComputeHash(fs)).Replace("-", "").ToLowerInvariant();
            Need(actual == Map.PayloadSha256, "安装包数据校验未通过，请重新解压或获取。");
        }
        fs.Position = stubLen;
        return stub;
    }

    static byte[] ReadExact(BinaryReader r, int count) {
        byte[] b = r.ReadBytes(count);
        Need(b.Length == count, "安装包载荷读取不完整。");
        return b;
    }

    static byte[] InflateRaw(byte[] packed, int expectedLen) {
        byte[] result = new byte[expectedLen];
        using (var ms = new MemoryStream(packed, false))
        using (var ds = new DeflateStream(ms, CompressionMode.Decompress)) {
            int read = 0;
            while (read < expectedLen) {
                int got = ds.Read(result, read, expectedLen - read);
                Need(got > 0, "载荷解压长度不足。");
                read += got;
            }
            Need(ds.ReadByte() == -1, "载荷解压存在多余尾部。");
        }
        return result;
    }

    void ReadPayloadSections(FileStream fs, bool needNative, out byte[] compatNames, out NativePayloadData nativeData) {
        compatNames = null; nativeData = null;
        var r = new BinaryReader(fs, Encoding.ASCII, true);
        byte[] magic = ReadExact(r, 8);
        Need(Encoding.ASCII.GetString(magic, 0, 6) == "OCN540" && magic[6] == 1 && magic[7] == 0, "安装包格式标记不匹配。");

        int rawNamesLen = r.ReadInt32();
        int packedNamesLen = r.ReadInt32();
        byte[] namesSha = ReadExact(r, 32);
        // The entire payload has already been authenticated. Skip the legacy
        // addon section without unpacking or deploying it.
        Need(rawNamesLen>0 && packedNamesLen>0 && CascHash.Hex(namesSha)==Map.CompatNamesSha256,"旧版词表标记异常。");
        fs.Seek(packedNamesLen,SeekOrigin.Current);

        if (!needNative) return;
        int unpLen = r.ReadInt32();
        int compLen = r.ReadInt32();
        byte[] unpSha = ReadExact(r, 32);
        byte[] compBytes = ReadExact(r, compLen);
        byte[] unpBytes = InflateRaw(compBytes, unpLen);
        Need(CascHash.BytesEqual(CascHash.Sha256Bytes(unpBytes, 0, unpBytes.Length), unpSha), "原生构建载荷校验失败。");
        nativeData = NativePayloadData.Parse(unpBytes);
    }

    void RootCheck() {
        Need(File.Exists(P(".octo-forever")) && Directory.Exists(P("Data/data")) && File.Exists(P("_forever_/Wow.exe")),
            "请选择含 Data 和 _forever_ 的 OctoWoW Forever 游戏根目录。");
        CheckNoDownloads();
        if (!File.Exists(P(Build))) {
            throw new InvalidOperationException("未找到 .build.info，请先完成启动器校验。");
        }
        Need(!File.Exists(P("OctoCN_70938/active.json")), "检测到旧开发版汉化记录，请先用原来的还原入口恢复英文。");
        CheckLegacy54();
        foreach (string s in LegacyStores) {
            if (File.Exists(P(s + "/active.txt")) || File.Exists(P(s + "/pending.txt"))) {
                string label = s.Replace("OctoCN-Community", "");
                throw new InvalidOperationException("检测到旧版 (" + label + ") 汉化安装记录，请先还原英文后再安装 5.7.1。");
            }
        }
    }

    static byte[] MenuBytes(int id) {
        return Encoding.ASCII.GetBytes("## Interface: " + id.ToString(System.Globalization.CultureInfo.InvariantCulture) + "\r\n## Title: OctoCN53\r\n## Notes: Simplified Chinese display names\r\nNames.lua\r\n");
    }

    void CheckAddonIntact() {
        string dir = P(Addon);
        Need(Directory.GetFileSystemEntries(dir).Length == 2, "兼容插件目录包含其他文件，已保留不自动修改。");
        Need(File.Exists(P(Addon + "/" + Lua)) && CascHash.Sha256File(P(Addon + "/" + Lua)) == Map.CompatNamesSha256,
            "兼容插件词表内容已被外部更改，已保留。");
        byte[] toc = File.ReadAllBytes(P(Addon + "/" + Toc));
        var m = Regex.Match(Encoding.ASCII.GetString(toc), @"^## Interface: ([1-9][0-9]{4,5})\r\n");
        Need(m.Success && CascHash.BytesEqual(toc, MenuBytes(int.Parse(m.Groups[1].Value))), "兼容插件配置已改变，已保留。");
    }

    void RemoveAddon() {
        CheckAddonIntact();
        Idle();
        string tmp = P(Addon + "-" + Guid.NewGuid().ToString("N"));
        Directory.Move(P(Addon), tmp);
        File.Delete(Path.Combine(tmp, Lua));
        File.Delete(Path.Combine(tmp, Toc));
        Directory.Delete(tmp);
        Result = "已移除兼容中文提示插件。原版游戏文件未改动。";
    }

    internal static bool IsTexture(byte[] raw) {
        if (raw==null || raw.Length<148 || raw[0]!=66 || raw[1]!=76 || raw[2]!=80 || raw[3]!=50) return false;
        uint w=BitConverter.ToUInt32(raw,12), h=BitConverter.ToUInt32(raw,16);
        if (w==0 || h==0 || w>32768 || h>32768) return false;
        for(int n=0;n<16;n++) {
            uint off=BitConverter.ToUInt32(raw,20+n*4), size=BitConverter.ToUInt32(raw,84+n*4);
            if(n!=0 && off==0 && size==0) continue;
            if(off<148 || size==0 || (long)off+size>raw.Length) return false;
        }
        return true;
    }

    internal static bool AcceptTexture(byte[] blob,byte[] ek,byte[] ck,out int size) {
        size=0;
        try {
            byte[] raw=BlteCodec.Decode(blob,ek,ck);
            if (!IsTexture(raw)) return false;
            size=raw.Length;
            return true;
        } catch (InvalidDataException) {return false;}
          catch (IOException) {return false;}
    }

    internal static bool CanBindTexture(FallbackSpec fb,byte[] liveKey) {
        return (fb.Mode==1 || fb.Mode==2) && liveKey!=null && fb.EnCKey!=null &&
            CascHash.BytesEqual(liveKey,fb.EnCKey);
    }

    internal static void VerifyTable(byte[] raw,int id,LanguageBranch branch=null) {
        Need(raw!=null && raw.Length>=204 && Encoding.ASCII.GetString(raw,0,4)=="WDC5" &&
            204L+40L*BitConverter.ToUInt32(raw,200)<=raw.Length &&
            BitConverter.ToUInt32(raw,168)==(branch??Reference).Table,"拒绝写入语言或格式不匹配的表 "+id);
    }

    sealed class DonorProbeSummary {
        public bool HasDonor;
        public string ProbeBuild;
        public uint[] ProbeGenerations;
        public string DonorVersion = "未选择";
        public int ExactMatches;
        public int CrossVersionFidMatches;
        public int EnFallbacks;
        public int StrippedOverlays;
        public readonly Dictionary<int, IdxLocation> ExactLocsByAssetIdx = new Dictionary<int, IdxLocation>();
        public readonly Dictionary<int, CascRecord> CrossVersionRecordsByFid = new Dictionary<int, CascRecord>();
    }

    DonorProbeSummary ProbeDonor(NativePayloadData native, Action<int, string> prog) {
        var sum = new DonorProbeSummary();
        if (TextOnly || string.IsNullOrWhiteSpace(Donor)) {
            Need(TextOnly || AllowNoDonor, "请选择战网客户端目录，或在提示时确认跳过战网贴图提取。");
            foreach (var da in native.DonorAssets) {
                foreach (var fb in da.Fids) {
                    if (fb.Mode == 1 || fb.Mode == 2) sum.EnFallbacks++;
                    else sum.StrippedOverlays++;
                }
            }
            return sum;
        }

        string dRoot = Path.GetFullPath(Donor).TrimEnd('\\');
        CheckTree(dRoot);
        Need(!string.Equals(dRoot, Root, StringComparison.OrdinalIgnoreCase) && !File.Exists(Path.Combine(dRoot, ".octo-forever")),
            "不能将当前 Octo 客户端自身选作战网资源目录。");
        Need(File.Exists(Path.Combine(dRoot, Build)) && Directory.Exists(Path.Combine(dRoot, "Data", "data")),
            "所选目录不是有效的战网魔兽世界目录（缺少 .build.info 或 Data\\data）。");

        prog(12, "正在扫描战网客户端资源索引…");
        CascStoreReader reader;
        try { reader = new CascStoreReader(dRoot,true); }
        catch (Exception ex) {
            if (!(ex is InvalidDataException || ex is IOException || ex is InvalidOperationException || ex is FormatException)) throw;
            prog(13,"战网索引不兼容，继续使用内置中文词库。");
            return new DonorProbeSummary { DonorVersion="战网索引不兼容" };
        }
        using (var dStore = reader) {
            sum.HasDonor = true;
            sum.DonorVersion = dStore.Product + " " + dStore.Version;

            var exactCandidates = new List<Tuple<int, IdxLocation>>();
            var unmatchedAssets = new List<int>();
            for (int i = 0; i < native.DonorAssets.Count; i++) {
                var da = native.DonorAssets[i];
                if (!NativeLab && !da.Fids.Any(f=>f.Mode==1 || f.Mode==2)) continue;
                byte[] ek9 = CascHash.Slice(da.PreferredEKey, 0, 9);
                IdxLocation loc;
                if (dStore.TryGetLocation(ek9, out loc) && (loc.Size == da.BlteSize + 30 || loc.Size == da.BlteSize)) {
                    exactCandidates.Add(Tuple.Create(i, loc));
                } else {
                    unmatchedAssets.Add(i);
                }
            }

#if DUAL_LOCALE || (TEST && OFFLINE_LAB)
            if(NativeLab){
                sum.ProbeBuild=dStore.BuildKey;
                sum.ProbeGenerations=(uint[])dStore.ActiveIdxGenerations.Clone();
                foreach(var slot in exactCandidates)sum.ExactLocsByAssetIdx.Add(slot.Item1,slot.Item2);
                sum.ExactMatches=exactCandidates.Count;
                return sum;
            }
#endif
            exactCandidates.Sort((x, y) => {
                int c = x.Item2.Volume.CompareTo(y.Item2.Volume);
                return c != 0 ? c : x.Item2.Offset.CompareTo(y.Item2.Offset);
            });

            int checkedCnt = 0;
            foreach (var cand in exactCandidates) {
                int i = cand.Item1;
                var da = native.DonorAssets[i];
                try {
                    string memo=AssetKey("art",i,da.BlteSha256);
                    Asset saved;
                    if(Reuse(memo,out saved,false) && saved.Blob.Length==da.BlteSize &&
                       CascHash.BytesEqual(CascHash.Sha256Bytes(saved.Blob,0,saved.Blob.Length),da.BlteSha256)){
                        da.ZhRawSize=saved.Size;
                        KeepTexture(memo,da,saved.Blob);ReusedAssets++;
                        sum.ExactLocsByAssetIdx[i]=cand.Item2;sum.ExactMatches++;continue;
                    }
                    byte[] blte = dStore.ReadBlob(cand.Item2, da.BlteSize);
                    if (CascHash.BytesEqual(CascHash.Sha256Bytes(blte, 0, blte.Length), da.BlteSha256)) {
                        int decodedSize;
                        if (!AcceptTexture(blte,da.PreferredEKey,da.OrigZhCKey,out decodedSize)) continue;
                        da.ZhRawSize=decodedSize;
                        // Streaming writer rechecks the full payload SHA-256 before adding.
                        KeepTexture(memo,da,blte);
                        sum.ExactLocsByAssetIdx[i] = cand.Item2;
                        sum.ExactMatches++;
                    } else {
                        unmatchedAssets.Add(i);
                    }
                } catch {
                    unmatchedAssets.Add(i);
                }
                checkedCnt++;
                if (checkedCnt % 2000 == 0)
                    prog(12 + (checkedCnt * 14 / Math.Max(1, exactCandidates.Count)), "正在校验战网中文贴图 (" + checkedCnt + "/" + exactCandidates.Count + ")…");
            }

            if (unmatchedAssets.Count > 0) {
                try {
                    prog(27, "正在尝试跨版本提取战网 zhCN 同 ID 资源…");
                    byte[] dRootManifest = dStore.ReadManifest("root");
                    if (dRootManifest.Length >= 24 && dRootManifest[0] == 'T' && dRootManifest[1] == 'S' && dRootManifest[2] == 'F' && dRootManifest[3] == 'M' &&
                        BitConverter.ToInt32(dRootManifest, 8) == 2) {
                        var wantedFids = new HashSet<int>();
                        foreach (int idx in unmatchedAssets) foreach (var fb in native.DonorAssets[idx].Fids) wantedFids.Add(fb.Fid);

                        var fidToDonorZhCk = new Dictionary<int, byte[]>();
                        int p = BitConverter.ToInt32(dRootManifest, 4);
                        while (p + 17 <= dRootManifest.Length) {
                            int n = BitConverter.ToInt32(dRootManifest, p);
                            uint mask = BitConverter.ToUInt32(dRootManifest, p + 4);
                            uint a = BitConverter.ToUInt32(dRootManifest, p + 8);
                            uint b = BitConverter.ToUInt32(dRootManifest, p + 12);
                            bool hasNames = ((a | b) & 0x10000000u) == 0;
                            int body = n * (hasNames ? 28 : 20);
                            if (n < 0 || p + 17 + body > dRootManifest.Length) break;
                            if ((mask & 64u) != 0) {
                                int fid = -1;
                                for (int k = 0; k < n; k++) {
                                    fid += BitConverter.ToInt32(dRootManifest, p + 17 + 4 * k) + 1;
                                    if (wantedFids.Contains(fid) && (mask == 64u || !fidToDonorZhCk.ContainsKey(fid))) {
                                        fidToDonorZhCk[fid] = CascHash.Slice(dRootManifest, p + 17 + 4 * n + 16 * k, 16);
                                    }
                                }
                            }
                            p += 17 + body;
                        }

                        if (fidToDonorZhCk.Count > 0) {
                            var ckHexSet = new HashSet<string>(fidToDonorZhCk.Values.Select(CascHash.Hex), StringComparer.Ordinal);
                            byte[] dEnc = dStore.ReadManifest("encoding");
                            var dEncMap = CascStoreReader.ParseEncodingCKeys(dEnc, ckHexSet);

                            var stillUnmatched = new List<int>();
                            foreach (int idx in unmatchedAssets) {
                                var da = native.DonorAssets[idx];
                                bool allResolved = true;
                                var resolvedForDa = new List<Tuple<int, CascRecord>>();
                                foreach (var fb in da.Fids) {
                                    byte[] dCk;
                                    List<byte[]> dEks;
                                    if (!fidToDonorZhCk.TryGetValue(fb.Fid, out dCk) || !dEncMap.TryGetValue(CascHash.Hex(dCk), out dEks)) {
                                        allResolved = false; break;
                                    }
                                    IdxLocation dLoc = default(IdxLocation);
                                    byte[] chosenEk = null;
                                    foreach (var candEk in dEks) {
                                        if (dStore.TryGetLocation(CascHash.Slice(candEk, 0, 9), out dLoc)) { chosenEk = candEk; break; }
                                    }
                                    if (chosenEk == null) { allResolved = false; break; }
                                    try {
                                        if(fb.Mode==0 || fb.EnCKey==null){allResolved=false;break;}
                                        string memo=AssetKey("cross",fb.Fid,dCk);
                                        Asset saved;
                                        if(Reuse(memo,out saved)){
                                            resolvedForDa.Add(Tuple.Create(fb.Fid,saved.Record(fb.EnCKey)));continue;
                                        }
                                        byte[] rawDecoded = BlteCodec.Decode(dStore.ReadBlob(dLoc), chosenEk, dCk);
                                        if (!IsTexture(rawDecoded) || fb.Mode==0 || fb.EnCKey==null) { allResolved=false; break; }
                                        byte[] newCk, newEk;
                                        byte[] reEncoded = BlteCodec.Encode(rawDecoded, out newCk, out newEk);
                                        resolvedForDa.Add(Tuple.Create(fb.Fid, new CascRecord {
                                            OldCKey = fb.EnCKey,
                                            CKey = newCk,
                                            EKey = newEk,
                                            RawSize = rawDecoded.Length,
                                            Blob = reEncoded
                                        }));
                                        Remember(memo,resolvedForDa.Last().Item2);
                                    } catch {
                                        allResolved = false; break;
                                    }
                                }
                                if (allResolved && resolvedForDa.Count > 0) {
                                    foreach (var pair in resolvedForDa) sum.CrossVersionRecordsByFid[pair.Item1] = pair.Item2;
                                    sum.CrossVersionFidMatches++;
                                } else {
                                    stillUnmatched.Add(idx);
                                }
                            }
                            unmatchedAssets = stillUnmatched;
                        }
                    }
                } catch {
                }
            }

            foreach (int idx in unmatchedAssets) {
                foreach (var fb in native.DonorAssets[idx].Fids) {
                    if (fb.Mode == 1 || fb.Mode == 2) sum.EnFallbacks++;
                    else sum.StrippedOverlays++;
                }
            }
        }
        return sum;
    }

    sealed class DynamicMergePlan {
        public bool ContainerSupported;
        public string IncompatReason = "";
        public Exception Cause;
        public byte[] OrigRoot;
        public byte[] OrigVfsRoot;
        public byte[] OrigLanguage, LanguageKey;
        public byte[] OrigEncoding;

        public readonly Dictionary<int, CascRecord> ChangedDb2AndAssets = new Dictionary<int, CascRecord>();
        public readonly Dictionary<int, CascRecord> SharedUi = new Dictionary<int, CascRecord>();
        public readonly Dictionary<int, byte[]> LiveEnCKeyByFid = new Dictionary<int, byte[]>();

        public int Fonts,CoveredFonts;
        public readonly List<string> FontReport=new List<string>();
        public bool DynamicTooltip,Login,PluginChinese;
        public bool FreshDual;
        public byte[] OriginalLoginKey;
        public int ExactBaselineDb2Tables;
        public int HotfixMergedDb2Tables;
        public int UnchangedDonorDb2Tables;
        public int PassthroughEnglishDb2Tables;
        public int TableCount;
        public readonly HashSet<int> RetiredTables=new HashSet<int>();
#if DUAL_LOCALE || (TEST && OFFLINE_LAB)
        public readonly Dictionary<int,byte[]> PrivateTables=new Dictionary<int,byte[]>();
        public readonly List<string> PreservedTables=new List<string>();
#endif
        public int AppliedDb2Fields;
        public int SkippedHotfixedDb2Fields;

        public int ExactBaselineUiScripts;
        public int HotfixPatchedUiScripts;
        public int SkippedUiScripts;
        public bool HostIncomplete,ProviderOnly;
#if DUAL_LOCALE || (TEST && OFFLINE_LAB)
        public readonly Dictionary<int,string> Stock=new Dictionary<int,string>();
#endif
        public readonly HashSet<int> Opaque=new HashSet<int>(),Extra=new HashSet<int>();
        public readonly List<string> Notes = new List<string>();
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

    const int LoginFile=5612756;
    internal static byte[] TranslateLogin(byte[] raw){
        bool changed;
        return TranslateLogin(raw,out changed);
    }
    static byte[] TranslateLogin(byte[] raw,out bool changed){
        changed=false;
        if(raw==null || raw.Length>2097152 || Array.IndexOf(raw,(byte)0)>=0)return null;
        var utf8=new UTF8Encoding(false,true);
        string text=utf8.GetString(raw);
        // Patch a single stock Octo label. No edits to input, events or navigation.
        const string call="self.UI.AccountEditBox.Label:SetText(";
        const string stock=call+"\"Account\")";
        // Retain the original stock anchor rules. Only the unmodified fallback needs a unique call.
        string anchor=text.Contains(stock)?stock:call;
        int at=text.IndexOf(anchor,StringComparison.Ordinal);
        if(at<0 || at!=text.LastIndexOf(anchor,StringComparison.Ordinal))return null;
        var caption=Regex.Match(text.Substring(at+call.Length),"^\"[A-Za-z][A-Za-z0-9 .:_-]{0,62}\"\\)");
        if(!caption.Success)return null;
        string label=call+caption.Value;
        if(!LuaPatcher.Statement(text,at,label.Length))return null;
        int line=text.LastIndexOf('\n',at)+1;
        string prefix=text.Substring(line,at-line).Trim();
        if(prefix!="" && prefix!="self.UI.AccountEditBox:SetText(\"\");")return null;
        int end=text.IndexOf('\n',at);if(end<0)end=text.Length;
        string tail=text.Substring(at+label.Length,end-at-label.Length).Trim();
        if(tail.StartsWith(";",StringComparison.Ordinal))tail=tail.Substring(1).Trim();
        if(tail!="" && !tail.StartsWith("--",StringComparison.Ordinal))return null;
        if(label!=stock){changed=true;return null;}
        const string replacement=@"self.UI.AccountEditBox.Label:SetText(""账号"");
        do
            local captions={Database=""数据库"",Community=""社区"",Menu=""菜单"",Support=""支持"",Website=""官网"",News=""新闻"",Forums=""论坛""}
            local function labels()
                local left=120
                local function visit(f,depth)
                    if not f or left<1 or depth>4 then return end
                    left=left-1
                    if f.IsForbidden and f:IsForbidden() then return end
                    if f.IsObjectType and f:IsObjectType(""Button"") and f.GetText and f.SetText then
                        local v=captions[f:GetText()]
                        if v then f:SetText(v) end
                    end
                    if f.GetChildren then
                        for _,ch in ipairs({f:GetChildren()}) do visit(ch,depth+1) end
                    end
                end
                visit(self,0)
            end
            pcall(labels)
            if C_Timer and C_Timer.After then pcall(C_Timer.After,0,function() pcall(labels) end) end
        end";
        return utf8.GetBytes(text.Substring(0,at)+replacement+text.Substring(at+label.Length));
    }
    static bool OriginalLoginRoute(byte[] tree,byte[] ck,byte[] ek,int raw,int packed,bool firstEncoding){
        string path=RootBuilder.VName(LoginFile,ck);
        int hits=0;
        bool valid=false;
        TvfsBuilder.WalkTvfsAny(tree,(name,p,c,x,y)=>{
            if(name!=path)return;
            hits++;
            valid=CascHash.ReadBE32(tree,p+5)==raw && CascHash.ReadBE32(tree,c+15)==raw &&
                CascHash.ReadBE32(tree,c+9)==packed && CascHash.CompareBytes(tree,c+19,ck,0,16)==0 &&
                CascHash.CompareBytes(tree,c,ek,0,9)==0;
        });
        // Without a TVFS entry the unmodified ROOT must resolve via Encoding.
        return hits==0?firstEncoding:hits==1 && valid;
    }
    void AddLogin(CascStoreReader store,DynamicMergePlan mp,Dictionary<string,List<byte[]>> enc,bool emit,byte[] tree){
        byte[] before;
        List<byte[]> keys;
        if(!mp.LiveEnCKeyByFid.TryGetValue(LoginFile,out before) || !enc.TryGetValue(CascHash.Hex(before),out keys))return;
        Exception unreadable=null;
        foreach(byte[] key in keys){
            IdxLocation loc;
            if(!store.TryGetLocation(CascHash.Slice(key,0,9),out loc) || loc.Size>4*1024*1024)continue;
            try{
                var sourceBlob=store.ReadBlob(loc);
                var raw=BlteCodec.Decode(sourceBlob,key,before);
                bool changed;
                var next=TranslateLogin(raw,out changed);
                if(next==null){
                    if(changed && (mp.FreshDual || pairedReader) &&
                       OriginalLoginRoute(tree,before,key,raw.Length,sourceBlob.Length,key==keys[0]))
                        mp.OriginalLoginKey=key;
                    return;
                }
                if(emit){
                    byte[] ck,ek;
                    var blob=BlteCodec.Encode(next,out ck,out ek);
                    mp.SharedUi.Add(LoginFile,new CascRecord{OldCKey=before,CKey=ck,EKey=ek,Blob=blob,RawSize=next.Length});
                }
                mp.Login=true;return;
            }catch(InvalidDataException ex){unreadable=ex;}
             catch(DecoderFallbackException ex){unreadable=ex;}
             catch(IOException ex){unreadable=ex;}
        }
        if(unreadable!=null && (NativeLab || pairedReader))
            throw new InvalidOperationException("登录脚本原件无法验证。"+unreadable.Message,unreadable);
    }
    static readonly int[] FontIds = {615958,615960,615961,615962,615964,615970,615974};
    DynamicMergePlan BuildDynamicMergePlan(CascStoreReader baseStore, NativePayloadData native, bool encodeOutputs) {
        Phase("语言清单");
        var mp = new DynamicMergePlan{TableCount=native.Db2Tables.Count};
        try {
            Need(Baseline(baseStore)==official,"预检后原版语言发生变化。");
            baseStore.CheckWriteTarget();

            byte[] origRoot = baseStore.ReadManifest("root");
            if (origRoot.Length < 24 || origRoot[0] != 'T' || origRoot[1] != 'S' || origRoot[2] != 'F' || origRoot[3] != 'M' ||
                BitConverter.ToInt32(origRoot, 8) != 2) {
                mp.IncompatReason = "ROOT 清单格式非 TSFM v2";
                return mp;
            }
            byte[] origVfsRoot = baseStore.ReadManifest("vfs-root");
            byte[] originalLanguage = TvfsBuilder.Branch(baseStore, origVfsRoot, target,out mp.LanguageKey,NativeLab);
            if(originalLanguage==null)throw new LocaleUnavailable("TVFS 缺少 zhCN 语言分支。");
            if (origVfsRoot.Length < 38 || originalLanguage.Length < 46 || origVfsRoot[0] != 'T' || originalLanguage[0] != 'T' ||
                TvfsBuilder.SpecWidth(originalLanguage)!=2) {
                mp.IncompatReason = "TVFS 虚拟文件系统版本变化";
                return mp;
            }
            baseStore.CheckLanguageLinks(origVfsRoot,target,mp.LanguageKey);
            byte[] origEnc = baseStore.ReadManifest("encoding");

            if (encodeOutputs) {
                mp.OrigRoot = origRoot;
                mp.OrigVfsRoot = origVfsRoot;
                mp.OrigLanguage = originalLanguage;
                mp.OrigEncoding = origEnc;
            }

            var uiTargetSet = new HashSet<int>(native.UiScripts.Select(u => u.Fid));
            var targets = new HashSet<int>(uiTargetSet);
            targets.UnionWith(TipSites);
            targets.Add(LoginFile);
            targets.UnionWith(FontIds);
            foreach (var item in native.Db2Tables) targets.Add(item.Fid);
            foreach (var item in native.EmbeddedAssets) targets.UnionWith(item.Fids);
            foreach (var item in native.DonorAssets) foreach (var f in item.Fids) targets.Add(f.Fid);
#if DUAL_LOCALE || (TEST && OFFLINE_LAB)
            Dictionary<int,byte[]> zh=null;
            Dictionary<int,int> recipes=null;
            if(NativeLab){
                targets.UnionWith(ExtraTables);
                targets.Add(LoadLocaleFile);targets.Add(ComponentFile);
                var privateIds=new HashSet<int>();
                zh=BranchKeys(origRoot,targets,target,privateIds);
                foreach(int id in privateIds)mp.PrivateTables.Add(id,zh[id]);
                targets.UnionWith(privateIds);
                recipes=OriginalSpecs(native,originalLanguage,zh);
            }
#endif
            var liveUiCKeyByFid = mp.LiveEnCKeyByFid;

            foreach(var row in BranchKeys(origRoot,targets,Reference))
                mp.LiveEnCKeyByFid.Add(row.Key,row.Value);

#if DUAL_LOCALE || (TEST && OFFLINE_LAB)
            if(NativeLab){
                foreach(int id in mp.PrivateTables.Keys.ToArray())
                    if(OriginalMatches(mp.LiveEnCKeyByFid,id,mp.PrivateTables[id]))mp.PrivateTables.Remove(id);
                var absent=native.Db2Tables.Where(t=>!mp.LiveEnCKeyByFid.ContainsKey(t.Fid)).ToArray();
                if(absent.Length>0){
                    Need(baseStore.BuildKey!=Build70938 && (replacement==null || !replacement.Healthy) &&
                        mp.PrivateTables.Count==0 && absent.Length<native.Db2Tables.Count,
                        "表清单存在未确认的缺项或改号，保留现有版本。");
                    byte[] ignored;
                    CheckRetiredTables(absent,origRoot,originalLanguage,TvfsBuilder.EnglishBranch(baseStore,origVfsRoot,out ignored));
                    mp.RetiredTables.UnionWith(absent.Select(t=>t.Fid));
                }
            }
#endif
            // Collect all CKeys we need to look up in Encoding
            var wantedCKeys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var t in native.Db2Tables) {
                byte[] eck;
                if (mp.LiveEnCKeyByFid.TryGetValue(t.Fid, out eck)) {
                    wantedCKeys.Add(CascHash.Hex(eck));
                }
            }
            foreach (var u in native.UiScripts) {
                byte[] uck;
                if (liveUiCKeyByFid.TryGetValue(u.Fid, out uck)) wantedCKeys.Add(CascHash.Hex(uck));
            }
            foreach(int id in FontIds.Concat(new int[]{LoginFile}).Concat(TipSites)) {
                byte[] key;
                if (mp.LiveEnCKeyByFid.TryGetValue(id,out key)) wantedCKeys.Add(CascHash.Hex(key));
            }
#if DUAL_LOCALE || (TEST && OFFLINE_LAB)
            if(NativeLab)foreach(var id in ExtraTables.Concat(new[]{LoadLocaleFile}))
                wantedCKeys.Add(CascHash.Hex(mp.LiveEnCKeyByFid[id]));
#endif
            var encMap = CascStoreReader.ParseEncodingCKeys(origEnc, wantedCKeys);
#if DUAL_LOCALE || (TEST && OFFLINE_LAB)
            if(NativeLab){Phase("zhCN 附表与组件");NativeExtras(baseStore,native,mp,zh,encMap,encodeOutputs);}
#endif
            mp.FreshDual=NativeLab && Requested==EntryMode.Fresh && replacement==null && upgrade==null &&
                         !Installed && !HasSwitch && !Partial;
            Phase("登录脚本");
            AddLogin(baseStore,mp,encMap,encodeOutputs,originalLanguage);
#if DUAL_LOCALE || (TEST && OFFLINE_LAB)
            if(mp.FreshDual && mp.OriginalLoginKey!=null &&
               !OriginalMatches(zh,LoginFile,mp.LiveEnCKeyByFid[LoginFile]))mp.OriginalLoginKey=null;
#endif
            mp.Notes.Add(mp.Login?"登录脚本已适配":"登录脚本未找到可信锚点，保留原版");
            Phase("字体映射");
            MapFonts(baseStore,mp,encMap,encodeOutputs,FontMode);

            using (var md5 = MD5.Create()) {
                // 1. Dynamically merge all 252 DB2 tables!
                foreach (var t in native.Db2Tables) {
                    Phase("数据表 "+t.Fid);
                    byte[] liveEnCk;

                    if (!mp.LiveEnCKeyByFid.TryGetValue(t.Fid, out liveEnCk)) {
                        if(!mp.RetiredTables.Contains(t.Fid))mp.PassthroughEnglishDb2Tables++;
                        mp.Notes.Add(t.TableName+"("+t.Fid+") "+(mp.RetiredTables.Contains(t.Fid)?
                            "两支均无原表与路径，已从本期目标排除":"未找到英文表引用，未合入"));
                        continue;
                    }

                    bool unchangedFrom70938 = CascHash.BytesEqual(liveEnCk, t.Base70938EnCKey);

                    string memo=AssetKey("db",t.Fid,liveEnCk);
                    Asset saved;
                    if (t.Mode == 2 && unchangedFrom70938 && t.DonorBlob != null) {
#if DUAL_LOCALE || (TEST && OFFLINE_LAB)
                        if(NativeLab){
                            OriginalChineseTable(mp,t,liveEnCk,recipes,encodeOutputs);
                            continue;
                        }
#endif
                        if (t.Fid == 1045411) { mp.PassthroughEnglishDb2Tables++; continue; }
                        if(Reuse(memo,out saved,encodeOutputs)){
                            if(encodeOutputs)mp.ChangedDb2AndAssets[t.Fid]=saved.Record(liveEnCk);
                            mp.UnchangedDonorDb2Tables++;continue;
                        }
                        // Encrypted or unrecognized donor tables stay on the local English record.
                        {
                            byte[] d = null;
                            try { d = BlteCodec.Decode(t.DonorBlob, t.DonorZhEKey, t.DonorZhCKey); }
                            catch (InvalidDataException) { }
                            if (d == null || d.Length < 204 || Encoding.ASCII.GetString(d,0,4) != "WDC5" || 204L+40L*BitConverter.ToUInt32(d,200)>d.Length) {
                                mp.PassthroughEnglishDb2Tables++;
                                continue;
                            }
                            if(!encodeOutputs){mp.UnchangedDonorDb2Tables++;continue;}
                            Buffer.BlockCopy(BitConverter.GetBytes(target.Table),0,d,168,4);
                            VerifyTable(d,t.Fid,target);
                            byte[] ck,ek;
                            byte[] blte = BlteCodec.Encode(d,out ck,out ek);
                            mp.ChangedDb2AndAssets[t.Fid] = new CascRecord { OldCKey=liveEnCk, CKey=ck, EKey=ek, Blob=blte, RawSize=d.Length };
                            Remember(memo,mp.ChangedDb2AndAssets[t.Fid]);
                        }
                        mp.UnchangedDonorDb2Tables++;
                        continue;
                    }

                    // Read live English DB2 blob from player's Octo archives
                    List<byte[]> eks;
                    IdxLocation loc = default(IdxLocation);
                    byte[] chosenEk = null;
                    if (encMap.TryGetValue(CascHash.Hex(liveEnCk), out eks)) {
                        foreach (var cand in eks) {
                            if (baseStore.TryGetLocation(CascHash.Slice(cand, 0, 9), out loc)) { chosenEk = cand; break; }
                        }
                    }
                    if (chosenEk == null) {
                        mp.PassthroughEnglishDb2Tables++;
                        mp.Notes.Add(t.TableName + "(" + t.Fid + "): 本地分卷未下载该表，自动保留原引用");
                        continue;
                    }

                    if(Reuse(memo,out saved,encodeOutputs)){
                        if(unchangedFrom70938)mp.ExactBaselineDb2Tables++;else mp.HotfixMergedDb2Tables++;
                        mp.AppliedDb2Fields+=saved.A;mp.SkippedHotfixedDb2Fields+=saved.B;
                        if(saved.Note!="")mp.Notes.Add(saved.Note);
                        if(encodeOutputs)mp.ChangedDb2AndAssets[t.Fid]=saved.Record(liveEnCk);
                        continue;
                    }
                    byte[] liveEnBlte = baseStore.ReadBlob(loc);
                    byte[] liveEnRaw = null;
                    try {
                        liveEnRaw = BlteCodec.Decode(liveEnBlte, null, liveEnCk);
                    } catch {
                        // EZ-encrypted DB2 (such as a hotfixed PlayerCondition)
                        liveEnRaw = null;
                    }

                    if(liveEnRaw!=null && liveEnRaw.Length>=204 && Encoding.ASCII.GetString(liveEnRaw,0,4)=="WDC5" &&
                        BitConverter.ToUInt32(liveEnRaw,168)==16u)throw new InvalidDataException("原版英文分支已有中文标记表 "+t.Fid+"，请先校验。");
                    var res = Wdc5Merger.ProcessTable(t, liveEnCk, liveEnRaw, md5);
                    mp.AppliedDb2Fields += res.AppliedFields;
                    mp.SkippedHotfixedDb2Fields += res.SkippedHotfixedFields;
                    if (!string.IsNullOrEmpty(res.Note)) mp.Notes.Add(res.Note);

                    if (res.Outcome == Db2MergeOutcome.PassthroughLiveEnglish) {
                        mp.PassthroughEnglishDb2Tables++;
                    } else {
                        if (unchangedFrom70938) mp.ExactBaselineDb2Tables++;
                        else mp.HotfixMergedDb2Tables++;

                        if (encodeOutputs || unchangedFrom70938) {
                            byte[] mCk = CascHash.Md5(res.RawBytes);
                            if (t.Mode == 1 && unchangedFrom70938) {
                                Need(CascHash.BytesEqual(mCk, Wdc5Merger.ExpectedTarget(t)), "数据表基线重建一致性校验未通过: " + t.Fid);
                            }
                            if (encodeOutputs) {
                                Buffer.BlockCopy(BitConverter.GetBytes(target.Table),0,res.RawBytes,168,4);
                                VerifyTable(res.RawBytes,t.Fid,target);
                                byte[] outCk, outEk;
                                byte[] outBlte = BlteCodec.Encode(res.RawBytes, out outCk, out outEk);
                                mp.ChangedDb2AndAssets[t.Fid] = new CascRecord {
                                    OldCKey = liveEnCk, CKey = outCk, EKey = outEk, RawSize = res.RawBytes.Length, Blob = outBlte
                                };
                                Remember(memo,mp.ChangedDb2AndAssets[t.Fid],res.AppliedFields,res.SkippedHotfixedFields,res.Note);
                            }
                        }
                    }
                }

                // 2. Dynamically patch all 45 built-in UI Lua scripts!
                foreach (var u in native.UiScripts) {
                    Phase("界面脚本 "+u.Fid);
                    byte[] liveUiCk;
                    if (!liveUiCKeyByFid.TryGetValue(u.Fid, out liveUiCk)) {
                        mp.SkippedUiScripts++;
                        if (u.IsHost) mp.HostIncomplete = true;
                        mp.Notes.Add("界面脚本(" + u.Fid + "): ROOT 中未找到该脚本，自动跳过");
                        continue;
                    }

                    List<byte[]> eks;
                    IdxLocation loc = default(IdxLocation);
                    byte[] chosenEk = null;
                    if (encMap.TryGetValue(CascHash.Hex(liveUiCk), out eks)) {
                        foreach (var cand in eks) {
                            if (baseStore.TryGetLocation(CascHash.Slice(cand, 0, 9), out loc)) { chosenEk = cand; break; }
                        }
                    }
                    if (chosenEk == null) {
                        mp.SkippedUiScripts++;
                        if (u.IsHost) mp.HostIncomplete = true;
                        mp.Notes.Add("界面脚本(" + u.Fid + "): 本地分卷未下载该脚本，自动跳过");
                        continue;
                    }

                    string memo=AssetKey("ui",u.Fid,liveUiCk);
                    Asset saved;
                    if(!u.IsHost && Reuse(memo,out saved,encodeOutputs,u.IsHost,CascHash.BytesEqual(liveUiCk,u.Base70938CKey))){
                        if(saved.A!=0)mp.ExactBaselineUiScripts++;else mp.HotfixPatchedUiScripts++;
                        if(saved.B!=0){mp.DynamicTooltip=true;mp.PluginChinese=PluginLocale;}
                        if(saved.Note!="")mp.Notes.Add(saved.Note);
                        if(encodeOutputs)mp.SharedUi[u.Fid]=saved.Record(liveUiCk);
                        continue;
                    }
                    byte[] liveUiRaw;
                    try {
                        liveUiRaw = BlteCodec.Decode(baseStore.ReadBlob(loc), null, liveUiCk);
                    } catch {
                        mp.SkippedUiScripts++;
                        if (u.IsHost) mp.HostIncomplete = true;
                        mp.Notes.Add("界面脚本(" + u.Fid + "): 解码失败，保留原脚本");
                        continue;
                    }

                    bool uiUnchanged = CascHash.BytesEqual(liveUiCk, u.Base70938CKey);
                    var lres = LuaPatcher.Apply(u, liveUiRaw);
                    if (lres.Outcome!=LuaPatchOutcome.HostProviderOnly && !string.IsNullOrEmpty(lres.Note)) mp.Notes.Add(lres.Note);

                    if (lres.Outcome == LuaPatchOutcome.SkippedKeepOriginal) {
                        mp.SkippedUiScripts++;
                        if (u.IsHost) mp.HostIncomplete = true;
                        continue;
                    }

                    if (lres.Outcome == LuaPatchOutcome.HostProviderOnly) {
                        mp.HostIncomplete = mp.ProviderOnly = true;
                    } else if (uiUnchanged) {
                        byte[] pCk = CascHash.Md5(lres.PatchedUtf8);
                        Need(CascHash.BytesEqual(pCk, u.TargetB2CKey), "界面脚本基线重建一致性校验未通过: " + u.Fid);
                        mp.ExactBaselineUiScripts++;
                    } else {
                        mp.HotfixPatchedUiScripts++;
                    }

                    if(u.IsHost){
                        var improved=lres.Outcome==LuaPatchOutcome.FullPatched ?
                            IsolateTooltip(baseStore,mp,encMap,liveUiRaw,LuaPatcher.Tooltip556(lres.PatchedUtf8,PluginLocale),encodeOutputs):null;
                        if(improved==null){
                            mp.HostIncomplete=true;mp.ProviderOnly=false;mp.SkippedUiScripts++;
                            if(lres.Outcome==LuaPatchOutcome.FullPatched){
                                if(uiUnchanged)mp.ExactBaselineUiScripts--;else mp.HotfixPatchedUiScripts--;
                            }
                            mp.Notes.Add("提示框或词库分片位置未匹配，保留原始脚本。");
                            continue;
                        }
                        lres.PatchedUtf8=improved;mp.DynamicTooltip=true;mp.PluginChinese=PluginLocale;
                        mp.Notes.Add("已合入装备后缀、天赋、技能与光环描述规则");
                    }
                    if (encodeOutputs) {
                        byte[] outCk, outEk;
                        byte[] outBlte = BlteCodec.Encode(lres.PatchedUtf8, out outCk, out outEk);
                        mp.SharedUi[u.Fid] = new CascRecord {
                            OldCKey = liveUiCk, CKey = outCk, EKey = outEk,
                            RawSize = lres.PatchedUtf8.Length, Blob = outBlte
                        };
                        if(!u.IsHost)
                            Remember(memo,mp.SharedUi[u.Fid],uiUnchanged?1:0,u.IsHost?1:0,lres.Note);
                    }
                }
            }

            Phase("核对候选完整性");
            if (mp.ExactBaselineDb2Tables + mp.HotfixMergedDb2Tables + mp.UnchangedDonorDb2Tables + mp.ExactBaselineUiScripts + mp.HotfixPatchedUiScripts == 0) {
                mp.IncompatReason="未找到可合入的本地数据表或界面脚本";
                return mp;
            }
            if(NativeLab){
                Need(mp.ExactBaselineDb2Tables+mp.HotfixMergedDb2Tables+mp.UnchangedDonorDb2Tables+mp.Opaque.Count+mp.RetiredTables.Count==native.Db2Tables.Count &&
                    mp.PassthroughEnglishDb2Tables==0 && mp.Extra.Count==2,"中文表清单不完整，保留现有版本。");
                Need(mp.DynamicTooltip &&
                    !mp.HostIncomplete && (mp.Login || mp.OriginalLoginKey!=null) && (mp.CoveredFonts==4 || FontMode==3),"简中脚本、登录或字体不完整，保留现有版本。");
            }
            if(replacement!=null && replacement.Healthy && mp.HostIncomplete &&
               replacement.Prior.Checks.Any(x=>x.StartsWith("RESOURCE|lua|5613055|",StringComparison.Ordinal)))
                throw new InvalidOperationException("候选提示脚本不完整，保留当前汉化。");
            mp.ContainerSupported = true;
            return mp;
        } catch (Exception ex) {
            mp.ContainerSupported = false;
            mp.Cause=ex;
            mp.IncompatReason = ex.Message;
            return mp;
        } finally {RecordCandidate(mp);}
    }

    static byte[] BuildUpdatedBuildConfig(CascStoreReader baseStore, Dictionary<string, CascRecord> manifests, out string newBuildKey) {
        baseStore.CheckWriteTarget();
        var pending=new HashSet<string>(manifests.Keys);
        string text=CascStoreReader.ConfigCodec.GetString(baseStore.BuildConfigBytes);
        text=CascStoreReader.ConfigLine.Replace(text,line=>{
            string name=line.Groups["name"].Value.ToLowerInvariant();
            bool size=name.EndsWith("-size",StringComparison.Ordinal);
            string key=size?name.Substring(0,name.Length-5):name;
            CascRecord rec;
            if(!manifests.TryGetValue(key,out rec))return line.Value;
            var field=line.Groups["value"];
            string format=size?@"[0-9]+":@"[0-9a-fA-F]{32}";
            var pair=Regex.Match(field.Value,@"^([ \t]*)("+format+@")([ \t]+)("+format+@")([ \t]*)$");
            Need(pair.Success,"构建配置字段格式异常 "+name);
            if(!size)Need(pending.Remove(key) && String.Equals(pair.Groups[2].Value,CascHash.Hex(rec.OldCKey),
                StringComparison.OrdinalIgnoreCase),"构建配置引用不一致 "+name);
            string first=size?rec.RawSize.ToString():CascHash.Hex(rec.CKey);
            string second=size?rec.BlobSize.ToString():CascHash.Hex(rec.EKey);
            return line.Value.Substring(0,field.Index-line.Index)+pair.Groups[1].Value+first+
                pair.Groups[3].Value+second+pair.Groups[5].Value;
        });
        Need(pending.Count==0,"构建配置缺少目标字段。");
        byte[] outBytes=CascStoreReader.ConfigCodec.GetBytes(text);
        newBuildKey = CascHash.Hex(CascHash.Md5(outBytes));
        return outBytes;
    }

    static byte[] BuildUpdatedBuildInfo(CascStoreReader baseStore, string newBuildKey,LanguageBranch starting,LanguageBranch output) {
        // Only replace equal-width ASCII fields on the active row. Keep the BOM,
        // other products, speech, newlines and the entire rest of the row.
        var bytes=File.ReadAllBytes(Path.Combine(baseStore.RootDir,Build));
        var columns=baseStore.BuildInfoText.Split('\n')[0].TrimEnd('\r').Split('|');
        int col=Array.FindIndex(columns,x=>x.Split('!')[0]=="Build Key");
        int pos=0;
        for(int i=0;i<baseStore.ActiveLineIndex;i++){
            pos=Array.IndexOf(bytes,(byte)10,pos)+1;
            Need(pos>0,"无法定位当前构建。");
        }
        int start=pos;
        for(int i=0;i<col;i++){
            pos=Array.IndexOf(bytes,(byte)'|',pos)+1;
            Need(pos>0,"无法定位构建字段。");
        }
        Need(col>=0 && pos+32<=bytes.Length && newBuildKey.Length==32 &&
            String.Equals(Encoding.ASCII.GetString(bytes,pos,32),baseStore.BuildKey,StringComparison.OrdinalIgnoreCase)
            && (pos+32==bytes.Length || "|\r\n".IndexOf((char)bytes[pos+32])>=0),"构建字段发生变化。");
        Encoding.ASCII.GetBytes(newBuildKey).CopyTo(bytes,pos);
        int tag=Array.FindIndex(columns,x=>x.Split('!')[0]=="Tags");
        Need(tag>=0,"缺少语言字段。");
        int end=Array.IndexOf(bytes,(byte)10,start);
        if(end<0)end=bytes.Length;
        if(end>start && bytes[end-1]==13)end--;
        for(int i=0;i<tag;i++){
            start=Array.IndexOf(bytes,(byte)'|',start,end-start)+1;
            Need(start>0,"无法定位构建标签。");
        }
        int sep=Array.IndexOf(bytes,(byte)'|',start,end-start);
        LanguageBranch.EditTags(bytes,start,sep<0?end:sep,starting,output);
        return bytes;
    }

    string FormatMergeSummary(CascStoreReader baseStore, DynamicMergePlan mp) {
        int db2Ready = mp.ExactBaselineDb2Tables + mp.HotfixMergedDb2Tables + mp.UnchangedDonorDb2Tables;
        int uiReady = mp.ExactBaselineUiScripts + mp.HotfixPatchedUiScripts;
        string hotfixTag = (mp.HotfixMergedDb2Tables > 0 || mp.HotfixPatchedUiScripts > 0 || mp.SkippedHotfixedDb2Fields > 0 || mp.SkippedUiScripts > 0)
            ? ("（已自适应热更表 " + mp.HotfixMergedDb2Tables + " 张" +
               (mp.HotfixPatchedUiScripts > 0 ? "、热更脚本 " + mp.HotfixPatchedUiScripts + " 份" : "") +
               (mp.SkippedHotfixedDb2Fields > 0 ? "，保留热更改动词条 " + mp.SkippedHotfixedDb2Fields + " 条" : "") +
               (mp.PassthroughEnglishDb2Tables > 0 ? "，保留原表 " + mp.PassthroughEnglishDb2Tables + " 张" : "") +
               (mp.SkippedUiScripts > 0 ? "，跳过重写脚本 " + mp.SkippedUiScripts + " 份" : "") + "）")
            : "（保留原表 " + mp.PassthroughEnglishDb2Tables + " 张）";
        return "Octo " + baseStore.Version + " (分卷 000.." + (replacement==null?baseStore.MaxArchiveNumber:replacement.Prior.Volumes.Keys.Max(f=>int.Parse(Path.GetExtension(f).Substring(1)))).ToString("D3") + ")：" +
            "合入数据表 " + db2Ready + "/"+(mp.TableCount-mp.RetiredTables.Count)+" 张"+(mp.RetiredTables.Count==0?"":"，本期已撤表 "+mp.RetiredTables.Count+" 张")+(mp.Opaque.Count==0?"":"，另保留 "+mp.Opaque.Count+" 张中文封装（内部待验），附表 "+mp.Extra.Count+" 张")+"、界面脚本 " + uiReady + "/45 份"+(mp.ProviderOnly?"，另有 1 份仅提供基础词库":"")+"，中文字体映射 " + mp.Fonts + "/4，中文抽样可用 " + mp.CoveredFonts + "/4 " + hotfixTag + (mp.DynamicTooltip?"，已合入动态提示及天赋面板规则":"，提示框脚本未匹配，未合入动态规则")+"\r\n"+(mp.Login?"登录标签已适配":"登录标签未匹配，保留原版")+"，"+(mp.PluginChinese?"已加入插件简中兼容，实际效果取决于插件与加载顺序":"未启用插件简中兼容")+"\r\n"+String.Join("\r\n",mp.FontReport);
    }

    bool inspecting;
    void InspectOnly() {
        inspecting=true;
        RootCheck();
        if(Installed && ReadState()=="installed" && !HasPending){
            EntryMode state=InstalledMode(true);
            Need(state!=EntryMode.Mixed,Finding);
            if(state==EntryMode.Upgrade || state==EntryMode.Lost)PrepareReplacement(state,true);
        }
        bool superseded = replacement==null && IsSupersededByLauncherUpdate();
        if(replacement==null)CheckLoss(superseded);
        if(superseded) PrepareUpgrade();
        if (Installed && !superseded && replacement==null) {
            VerifyLive();
            Result = "简体中文已安装，核心文件与索引回读校验通过。\r\n可使用「启动无限」进入游戏。";
            return;
        }
        {
            progress(6, "正在解析安装包中文词库与热更规则…");
            Phase("读取内置词库");
            var native=ReadNative();
            Phase("读取构建与索引");
            using (var baseStore = OpenBase()) {
                if(superseded) VerifySnapshot(baseStore,upgrade);
                Phase("基础索引与分卷");
                var limitations=new List<string>();
                CheckBaseIndexes(baseStore,null,true,false,limitations);
                if(limitations.Count!=0)Observation="只读核对，不能发布。"+String.Join(" ",limitations);
                NoteHistory(baseStore.BuildKey);
                SelectBaseline(baseStore);
                VerifyBaseline(baseStore);
                progress(10, "正在预演本机 252 张数据表与 45 份界面脚本动态合入…");
                var mp = BuildDynamicMergePlan(baseStore, native, false);
                if(!mp.ContainerSupported)Observation+=(Observation==""?"":"\r\n")+FailureInfo("check",mp.Cause??new InvalidDataException(mp.IncompatReason));
                Phase("检查可选贴图");
                CheckOptionalArt();
                var donorSum = ProbeDonor(native, progress);
                int totalOpt = native.DonorAssets.Count;
                int zhHits = donorSum.ExactMatches + donorSum.CrossVersionFidMatches;

                string octoLine = mp.ContainerSupported
                    ? "主分支 "+target.Code+"。"+FormatMergeSummary(baseStore, mp)
                    : ("Octo " + baseStore.Version + " "+target.Code+" 候选未通过，" + mp.IncompatReason);
                string donorLine = "战网资源 (" + donorSum.DonorVersion + ")：" +
                    (donorSum.HasDonor
                        ? ("中文贴图候选 " + zhHits + " / " + totalOpt +
                           (donorSum.CrossVersionFidMatches > 0 ? "（含跨版本提取 " + donorSum.CrossVersionFidMatches + " 项）" : "") +
                           "，实际挂载数在安装后显示")
                        : "未选战网目录（将使用内置中文数据表与界面词库，贴图保留英文原图）");

                Unsupported=!mp.ContainerSupported || limitations.Count!=0;
                if(mp.ContainerSupported && (mp.PassthroughEnglishDb2Tables>0 || mp.SkippedUiScripts>0 || mp.CoveredFonts<4 || !mp.DynamicTooltip))riskNote+="部分兼容，未匹配内容保留原文。\r\n";
                if(limitations.Count!=0){
                    LimitedCheck=true;
                    Result="只读核对，不能发布。"+String.Join(" ",limitations)+"未生成完整候选，也未验证还原。请导出诊断，保留现有文件。\r\n"+octoLine+"\r\n"+donorLine;
                }else if(replacement!=null && mp.ContainerSupported){
                    Result="已核对原版分卷、索引、备份和资源兼容性。实际容量将在切换前完整暂存验证。\r\n"+octoLine+"\r\n"+donorLine;
                    if(damaged.Count!=0)Result+="\r\n已确认异常中文分卷归属，修复时会保留隔离副本。";
                }else if (superseded && !mp.ContainerSupported) {
                    Result="检测到新构建，当前资源不支持重装，已保留原记录。\r\n"+octoLine;
                } else if (superseded) {
                    Result = "检测到新构建，主分支初检通过。兼容分支、实际容量和写后回读尚未验证。\r\n" + octoLine + "\r\n" + donorLine;
                } else if (!mp.ContainerSupported) {
                    Result=octoLine+(mp.Cause is LocaleUnavailable && official==Reference &&
                        (Requested==EntryMode.Fresh || Requested==EntryMode.Addon)
                        ?" 安装时将核对原版后尝试兼容分支，本次未验证该分支。":" 本次检查未写入资源。");
                } else if (Partial) {
                    CheckAddonIntact();
                    Result = "已有兼容提示插件，主分支初检通过。实际容量和写后回读尚未验证。\r\n" + octoLine + "\r\n" + donorLine;
                } else {
                    Result = "主分支初检通过。暂存时核对兼容分支并逐桶预留 KMT 更新区。贴图超额保留原图，核心资源放不下时停止。" +
                        "\r\n" + octoLine + "\r\n" + donorLine;
                }
            }
        }
    }

    NativePayloadData prepared;
    NativePayloadData ReadNative(){
        if(prepared!=null)return prepared;
        using(var fs=File.OpenRead(source)){
            ReadStubAndVerifyPayload(fs);
            byte[] names;
            ReadPayloadSections(fs,true,out names,out prepared);
            return prepared;
        }
    }

    void AutoInstall() {
        RootCheck();
        bool updating=replacement==null && IsSupersededByLauncherUpdate();
        if(replacement==null)CheckLoss(updating);
        if (!updating && Installed && replacement==null) {
            VerifyLive();
            Result = "简体中文已安装，校验通过。";
            return;
        }

        {
            progress(5, "正在加载安装包核心中文词库…");
            Phase("读取内置词库");
            var native=ReadNative();
            if(updating) PrepareUpgrade();
            checkedBuildHash=replacement==null?CascHash.Sha256File(P(Build)):replacement.Prior.OrigFiles[Build];
            CascStoreReader probe;
            Phase("读取构建与索引");
            try { probe = OpenBase(); }
            catch (InvalidDataException ex) { throw new InvalidOperationException("读取客户端构建或索引失败。"+ex.Message,ex); }
            using (var probeBase = probe) {
                // The real checks run on the same pinned base used for the merge.
                // Do not decode all the same manifests here and a second time in PinOriginal.
                SelectBaseline(probeBase);
                if(replacement==null)ConfirmHistory(probeBase.BuildKey);
            }

            if (Partial) CheckAddonIntact();

            InstallNativeDynamic(native);
        }
    }

    void CheckSpace(){
        Idle();
        long free = new DriveInfo(Path.GetPathRoot(Root)).AvailableFreeSpace;
#if TEST
        if (Test.LowSpace) free = 0;
#endif
        long coreBytes=(NativeLab?768L:384L)<<20;
        long artBytes=(NativeLab?2048L:1536L)<<20;
        if(!TextOnly && !string.IsNullOrWhiteSpace(Donor) && free<=artBytes && free>coreBytes)
            WithoutArt("剩余空间只够安装核心资源");
        long minFree=TextOnly || string.IsNullOrWhiteSpace(Donor)?coreBytes:artBytes;
        Need(free > minFree, "游戏盘剩余空间不足，请至少预留 " + (minFree / (1024 * 1024)) + " MB 空间。");

    }
    void InstallNativeDynamic(NativePayloadData native) {
        CheckOptionalArt();
        Phase("磁盘空间");
        CheckSpace();
        using(var inputs=new PinnedFiles()){
            InstallWithPinnedBase(native,inputs);
        }
    }

    // Reserve all text, scripts and fonts first. The final manifest keys
    // depend on the chosen textures and may all land in the same bucket.
    internal sealed class TextureQuota {
        readonly int[] left=new int[16];
        readonly HashSet<string> seen=new HashSet<string>(StringComparer.Ordinal);
        readonly CascStoreReader store;
        readonly HashSet<int> required;
        readonly bool trim;
        public int Skipped;
        public bool CanTrim {get;private set;}
        internal string Counts {get;private set;}
        public TextureQuota(CascStoreReader source,IEnumerable<CascRecord> core,long optionalBytes,
                            int manifests=4,HashSet<int> required=null,bool trim=false){
            store=source;
            this.required=required;
            this.trim=trim;
            long bytes=optionalBytes;
            foreach(var r in core)bytes+=30L+r.BlobSize;
            // Budget for extra volume prologues as well as manifest growth.
            // BuildIndices verifies actual counts again before any publication.
            int tags=1+(int)((bytes+(128L<<20))/(896L<<20));
            for(int i=0;i<16;i++){
                var b=store.ActiveIdxBytes[i];
                int len=BitConverter.ToInt32(b,32);
                left[i]=Kmt.Slots(b.Length,len);
            }
            foreach(var r in core)if(r.EKey!=null)Take(r.EKey,true);
            for(int i=0;i<16;i++)left[i]-=manifests+tags;
        }
        bool Take(byte[] key,bool core){
            var prefix=CascHash.Slice(key,0,9);
            string id=CascHash.Hex(prefix);
            if(seen.Contains(id) || store.HasPrefix(prefix))return true;
            int b=CascHash.Bucket(prefix);
            if(!core && left[b]<=0){Skipped++;return false;}
            seen.Add(id);left[b]--;return true;
        }
        public bool Allow(byte[] key,int id,bool optional=true){
            if(!optional || (required!=null && required.Contains(id)))return Take(key,true);
            if(trim){Skipped++;return false;}
            if(!Take(key,false))return false;
            CanTrim=true;
            return true;
        }

        // Match the writer's order, prefix reuse and split rule. Only the final
        // generated manifest keys tell us which buckets they actually consume.
        internal bool Fits(IEnumerable<CascRecord> files,out string detail){
            var added=new int[16];
            seen.Clear();
            int volumes=0;
            long pos=0;
            foreach(var r in files){
                var prefix=CascHash.Slice(r.EKey,0,9);
                if(!seen.Add(CascHash.Hex(prefix)) || store.HasPrefix(prefix))continue;
                if(OverlayArchiveWriter.StartsVolume(pos,r.BlobSize)){volumes++;pos=480;}
                pos+=30L+r.BlobSize;
                added[CascHash.Bucket(prefix)]++;
            }
            int min=int.MaxValue;
            detail="";
            var counts=new string[16];
            for(int b=0;b<16;b++){
                var idx=store.ActiveIdxBytes[b];
                int available=Kmt.Slots(idx.Length,BitConverter.ToInt32(idx,32));
                int need=added[b]+volumes;
                counts[b]=b.ToString("x2")+" "+need+"/"+available;
                if(available-need>=min)continue;
                min=available-need;
                detail="KMT 桶 "+b.ToString("x2")+" 需新增 "+need+" 行（含 "+volumes+" 个卷头），可用 "+available+" 行";
            }
            Counts=String.Join("，",counts);
            return min>=0;
        }
    }

    void InstallWithPinnedBase(NativePayloadData native,PinnedFiles inputs){
        bool priorAddonPresent=Partial;
        CheckOptionalArt();
                var donorSum = ProbeDonor(native, progress);

        transaction = Guid.NewGuid().ToString("N");
        var planLines = new List<string>();
        uint[] oldGens, newGens;
        string origBuildHash;
        string origShmemSig = "absent";
        var newFilesHashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        DynamicMergePlan mp;
        string summaryLine,differencePath;
        int mappedTextures=0,quotaSkipped=0;
#if DUAL_LOCALE || (TEST && OFFLINE_LAB)
        AliasPass aliasPass=null;
#endif
        var includedExact=new HashSet<int>();

        Phase("读取构建与索引");
        using (var baseStore = OpenBase()) {
            if(upgrade!=null) VerifySnapshot(baseStore,upgrade);
            Need(Baseline(baseStore)==official,"预检后原版语言已改变，请重新检查。");
            Phase("基础索引与分卷");
            var verifiedLayout=CheckBaseIndexes(baseStore,null,true);
            oldGens = (uint[])baseStore.ActiveIdxGenerations.Clone();
            if(replacement!=null)AssertPrevious();
            string sourceInfo=P((replacement==null?"":replacement.Directory)+Build);
            origBuildHash = CascHash.Sha256File(sourceInfo);
            Need(checkedBuildHash==origBuildHash && CascStoreReader.ActiveBuildKey(baseStore.RootDir)==baseStore.BuildKey,"预检后构建已改变，请重新检查。");

            Phase("锁定与核对原件");
            PinOriginal(baseStore,inputs,planLines,null);
            if(replacement!=null){
                foreach(var line in planLines.Where(l=>l.StartsWith("VOLUME|"))){
                    var v=line.Split('|');
                    Need(replacement.Prior.Volumes.ContainsKey(v[1]) && replacement.Prior.Volumes[v[1]]==v[2],Foreign(v[1]));
                }
            }
            Idle();CheckNoDownloads();
            // Produce the actual merge once, after pinning and before publishing
            // a backup or a pending journal. InspectOnly remains a dry run.
            progress(39,"正在核对并合入数据表、界面脚本和字体…");
            mp=BuildDynamicMergePlan(baseStore,native,true);
            if(!mp.ContainerSupported){
                Unsupported=true;
                if(mp.Cause is LocaleUnavailable)throw mp.Cause;
                throw new InvalidOperationException("未生成可用的"+target.Code+"候选。"+mp.IncompatReason,mp.Cause);
            }
            Idle();CheckNoDownloads();
            Phase("备份原件");
            progress(40, "正在备份本机当前构建配置与索引…");
            Atomic(BackupDir + Build, File.ReadAllBytes(sourceInfo), false);
            Need(CascHash.Sha256File(P(BackupDir + Build)) == origBuildHash, "备份 .build.info 校验失败。");
            planLines.Add("ORIG|" + Build + "|" + origBuildHash);

            for (int b = 0; b < 16; b++) {
                string rel = baseStore.ActiveIdxRelPaths[b];
                byte[] idxBytes = baseStore.ActiveIdxBytes[b];
                string h = CascHash.Sha256Hex(idxBytes);
                Atomic(BackupDir + rel, idxBytes, false);
                Need(CascHash.Sha256File(P(BackupDir + rel)) == h, "备份索引校验失败: " + rel);
                planLines.Add("ORIG|" + rel + "|" + h);
            }

            if (File.Exists(P(Mem))) {
                byte[] sm = File.ReadAllBytes(P(Mem));
                origShmemSig = CascHash.Sha256Hex(sm);
                Atomic(BackupDir + Mem, sm, false);
                Need(CascHash.Sha256File(P(BackupDir + Mem)) == origShmemSig, "备份 shmem 校验失败。");
            }
            planLines.Add("CACHE|" + origShmemSig);
            planLines.Add("BASEKEY|"+baseStore.BuildKey);
            planLines.Add("SAMEINDEX|1");
            planLines.Add("RELEASE|"+ReleaseId);
            planLines.Add(LocaleRow);
            if(priorAddonPresent) planLines.Add("PRIORADDON|1");
            for (int b = 0; b < 16; b++) planLines.Add("OLDGEN|" + b + "|" + oldGens[b]);

            Atomic(PlanRel, Encoding.UTF8.GetBytes(string.Join("\n", planLines) + "\n"), false);
            string stageFull=ReserveStage();
            SaveState("extracting");

            try {
                SaveEnvironment(baseStore,mp,planLines);
                summaryLine = FormatMergeSummary(baseStore, mp);

                var changedDb2AndAssets = mp.ChangedDb2AndAssets;
                var sharedUi = mp.SharedUi;

                var reserved=new HashSet<int>(native.Db2Tables.Select(t=>t.Fid));
                reserved.UnionWith(native.UiScripts.Select(u=>u.Fid));
                reserved.Add(LoginFile); reserved.UnionWith(FontIds);
                reserved.UnionWith(changedDb2AndAssets.Keys);reserved.UnionWith(sharedUi.Keys);
                // Only validated BLP2 content can enter the texture branch.
                long optionalBytes=donorSum.ExactLocsByAssetIdx.Keys.Sum(i=>(long)native.DonorAssets[i].BlteSize+30)
                    +donorSum.CrossVersionRecordsByFid.Values.Sum(r=>(long)r.BlobSize+30)
                    +native.EmbeddedAssets.Sum(r=>(long)r.Blte.Length+30);
                var protectedArt=new HashSet<int>();
                if(ProtectArt)foreach(var row in replacement.Prior.Checks.Concat(replacement.Prior.EnglishChecks))
                    if(row.StartsWith("RESOURCE|texture|",StringComparison.Ordinal))protectedArt.Add(int.Parse(row.Split('|')[2]));
                int coreLines=planLines.Count,coreNotes=mp.Notes.Count;
                bool trimOptional=false;
            RebuildCandidate:
                var core=changedDb2AndAssets.Values.Concat(sharedUi.Values);
                DynamicMergePlan pair=null;
                CascRecord pairRec=null;
#if DUAL_LOCALE || (TEST && OFFLINE_LAB)
                if(NativeLab){
                    Phase("enUS 兼容分支");
                    progress(46,"独立合入 enUS 兼容分支…");
                    pair=EnglishPair(baseStore,native,mp);
                    core=core.Concat(pair.ChangedDb2AndAssets.Values).Concat(pair.SharedUi.Values);
                }
#endif
                Phase("索引容量与可选贴图");
                var quota=new TextureQuota(baseStore,core,optionalBytes,pair==null?4:5,protectedArt,trimOptional);
                var known=KnownTextures(native);
#if DUAL_LOCALE || (TEST && OFFLINE_LAB)
                if(NativeLab){
                    mappedTextures=StockResources(baseStore,native,mp,donorSum,includedExact,quota,reserved);
                    mappedTextures+=PairArt(native,mp,pair,donorSum,includedExact,quota,reserved);
                    var rows=new List<string>();
                    ListResources(rows,pair,native);
                    PreserveArt(rows);
                    planLines.AddRange(rows.Select(row=>"EN|"+row));
                    planLines.Add("PAIR|"+rows.Count+"|"+CascHash.Hex(HashText(String.Join("\n",rows))));
                }
#endif
                if(!NativeLab && !TextOnly) foreach (var emb in native.EmbeddedAssets) {
                    int actual;
                    if(!AcceptTexture(emb.Blte,emb.EKey,emb.ZhCKey,out actual)) continue;
                    foreach (int id in emb.Fids) {
                        if(reserved.Contains(id)) continue;
                        byte[] old;
                        if (mp.LiveEnCKeyByFid.TryGetValue(id,out old) && OriginalMatches(known,id,old) && !changedDb2AndAssets.ContainsKey(id) && quota.Allow(emb.EKey,id))
                            changedDb2AndAssets[id] = new CascRecord { OldCKey=old, CKey=emb.ZhCKey, EKey=emb.EKey, RawSize=actual, Blob=emb.Blte };
                    }
                }
                foreach (var kv in donorSum.CrossVersionRecordsByFid) {
                    byte[] old;
                    if (!mp.LiveEnCKeyByFid.TryGetValue(kv.Key,out old) || changedDb2AndAssets.ContainsKey(kv.Key)) continue;
                    if(reserved.Contains(kv.Key) || !OriginalMatches(known,kv.Key,old) || !CascHash.BytesEqual(old,kv.Value.OldCKey)) continue;
                    if(!quota.Allow(kv.Value.EKey,kv.Key))continue;
                    mappedTextures++;
                    kv.Value.OldCKey=old;
                    changedDb2AndAssets[kv.Key]=kv.Value;
                }
                if(!NativeLab)foreach (int i in donorSum.ExactLocsByAssetIdx.Keys) {
                    var asset=native.DonorAssets[i];
                    foreach (var fb in asset.Fids) {
                        byte[] old;
                        if (!mp.LiveEnCKeyByFid.TryGetValue(fb.Fid,out old) || changedDb2AndAssets.ContainsKey(fb.Fid) ||
                            reserved.Contains(fb.Fid) || !OriginalMatches(known,fb.Fid,old) || !CanBindTexture(fb,old)) continue;
                        if(!quota.Allow(asset.PreferredEKey,fb.Fid))continue;
                        includedExact.Add(i);
                        mappedTextures++;
                        changedDb2AndAssets[fb.Fid]=new CascRecord { OldCKey=old, CKey=asset.OrigZhCKey,
                            EKey=asset.PreferredEKey, RawSize=asset.ZhRawSize, cachedBlobSize=asset.BlteSize, SpecIndex=asset.ZhSpecIdx };
                    }
                }
                quotaSkipped=quota.Skipped;
                ListResources(planLines,mp,native);
                PreserveArt(planLines,pair!=null);
#if DUAL_LOCALE || (TEST && OFFLINE_LAB)
                Projection projection=null;
                if(NativeLab){
                    Phase("原版资源与路由");
                    progress(49,"核对原版分支、模型、贴图和地图数据…");
                    aliasPass=new AliasPass{Pins=inputs};
                    projection=ResolveProjection(baseStore,mp,aliasPass);
                    aliasPass.Rows=projection.Files;
                }
#endif
                var missingFallbacks = new Dictionary<int,FallbackSpec>();

                // 2. Build ROOT, vfs-9, vfs-root, and Encoding in memory!
                Phase("生成清单");
                progress(52, "正在构建 "+target.Code+" 中文资源索引 与 TVFS 虚拟文件系统…");
                Dictionary<int, byte[]> customEnRefs=null;
                byte[] newRootRaw;
#if DUAL_LOCALE || (TEST && OFFLINE_LAB)
                if(NativeLab)newRootRaw=ApplyEnglish(projection.Build(mp),pair);
                else
#endif
                newRootRaw = RootBuilder.Build(mp.OrigRoot, changedDb2AndAssets, sharedUi, missingFallbacks, out customEnRefs);
                byte[] rootCk, rootEk;
                byte[] newRootBlob = BlteCodec.Encode(newRootRaw, out rootCk, out rootEk);
                var rootRec = new CascRecord {
                    OldCKey = CascHash.FromHex(baseStore.BuildConfig["root"].Split(' ')[0]),
                    CKey = rootCk, EKey = rootEk, RawSize = newRootRaw.Length, Blob = newRootBlob
                };

                byte[] newVfs9Raw = TvfsBuilder.BuildLangTvfs(
                    baseStore, mp.OrigEncoding, mp.OrigVfsRoot, mp.OrigLanguage, customEnRefs,
                    changedDb2AndAssets, sharedUi, missingFallbacks, native.Specs
#if DUAL_LOCALE || (TEST && OFFLINE_LAB)
                    ,NativeLab?projection.Files:null,NativeLab?projection.Redirects:null
#endif
                    );
#if DUAL_LOCALE || (TEST && OFFLINE_LAB)
                if(NativeLab){
                    progress(57,"回读重定向路径 "+projection.Redirects.Count+" 条，检查原件…");
                    CheckOriginalPaths(mp.OrigLanguage,newVfs9Raw,projection.Redirects);
                }else
#endif
                CheckOriginalPaths(mp.OrigLanguage,newVfs9Raw);
                byte[] vfs9Ck, vfs9Ek;
                byte[] newVfs9Blob = BlteCodec.Encode(newVfs9Raw, out vfs9Ck, out vfs9Ek);
                var vfs9Rec = new CascRecord {
                    OldCKey = mp.LanguageKey,
                    CKey = vfs9Ck, EKey = vfs9Ek, RawSize = newVfs9Raw.Length, Blob = newVfs9Blob
                };

                byte[] newVfsRootRaw = TvfsBuilder.UpdateTopTvfs(mp.OrigVfsRoot,rootRec,vfs9Rec,target);
                #if DUAL_LOCALE || (TEST && OFFLINE_LAB)
                if(pair!=null){
                    pairRec=PairDirectory(baseStore,native,mp,pair);
                    newVfsRootRaw=TvfsBuilder.UpdateTopTvfs(newVfsRootRaw,rootRec,pairRec,Reference);
                }
#endif
                byte[] vfsRootCk, vfsRootEk;
                byte[] newVfsRootBlob = BlteCodec.Encode(newVfsRootRaw, out vfsRootCk, out vfsRootEk);
                var vfsRootRec = new CascRecord {
                    OldCKey = CascHash.FromHex(baseStore.BuildConfig["vfs-root"].Split(' ')[0]),
                    CKey = vfsRootCk, EKey = vfsRootEk, RawSize = newVfsRootRaw.Length, Blob = newVfsRootBlob
                };

                progress(60, "正在扩展本机 Encoding 编码索引分页…");
                var encodingAdditions = new List<CascRecord>();
                encodingAdditions.AddRange(changedDb2AndAssets.Values);
                encodingAdditions.AddRange(sharedUi.Values);
                if(pair!=null){
                    encodingAdditions.AddRange(pair.ChangedDb2AndAssets.Values);
                    encodingAdditions.AddRange(pair.SharedUi.Values);
                    encodingAdditions.Add(pairRec);
                }
                encodingAdditions.Add(rootRec);
                encodingAdditions.Add(vfs9Rec);
                encodingAdditions.Add(vfsRootRec);

                byte[] newEncRaw = EncodingBuilder.Extend(mp.OrigEncoding, encodingAdditions,native.Specs);
                byte[] encCk, encEk;
                byte[] newEncBlob = BlteCodec.Encode(newEncRaw, out encCk, out encEk);
                newEncRaw = null;
                var encRec = new CascRecord {
                    OldCKey = CascHash.FromHex(baseStore.BuildConfig["encoding"].Split(' ')[0]),
                    CKey = encCk, EKey = encEk, RawSize = EstimateBlteRawSize(newEncBlob), Blob = newEncBlob
                };

                Phase("复核各桶实际容量");
                var orderedDonor=donorSum.ExactLocsByAssetIdx.Where(kv=>includedExact.Contains(kv.Key))
                    .OrderBy(kv=>kv.Value.Volume).ThenBy(kv=>kv.Value.Offset).ToList();
                var exact=orderedDonor.Select(kv=>native.DonorAssets[kv.Key])
                    .Select(a=>new CascRecord{EKey=a.PreferredEKey,cachedBlobSize=a.BlteSize});
                string capacity;
                bool fits=quota.Fits(exact.Concat(encodingAdditions.Where(r=>r.Blob!=null)).Concat(new[]{encRec}),out capacity);
                resources+="\r\n"+(trimOptional?"撤下可选贴图后重算":"候选逐桶新增/可用")+"（含卷头） "+quota.Counts;
                if(!fits && quota.CanTrim && !trimOptional){
                    // No volume, alias sidecar or difference report has been written.
                    // Discard only this draft's additions and rebuild exactly once.
                    Idle();CheckNoDownloads();
                    trimOptional=true;
                    mappedTextures=0;
                    includedExact.Clear();
                    planLines.RemoveRange(coreLines,planLines.Count-coreLines);
                    mp.Notes.RemoveRange(coreNotes,mp.Notes.Count-coreNotes);
                    foreach(int id in changedDb2AndAssets.Keys.Where(id=>!reserved.Contains(id)).ToArray())
                        changedDb2AndAssets.Remove(id);
#if DUAL_LOCALE || (TEST && OFFLINE_LAB)
                    mp.Stock.Clear();
                    FastReferences=DecodedReferences=0;
                    aliasPass=null;
#endif
                    mp.Notes.Add(capacity+"，已撤下未承诺的可选贴图重算。");
                    goto RebuildCandidate;
                }
                resources+="\r\n贴图 "+mappedTextures+"，容量跳过 "+quotaSkipped+"，"+capacity;
                Need(fits,capacity+"，无法安全写入。");
#if DUAL_LOCALE || (TEST && OFFLINE_LAB)
                if(NativeLab)aliasPass.Hash=SaveAliases(projection,planLines);
#endif
                Phase("输出差异报告");
                differencePath=WriteDifferenceReport(baseStore,mp,native,mappedTextures,quotaSkipped);
                mp.OrigRoot=mp.OrigLanguage=mp.OrigVfsRoot=mp.OrigEncoding=null;

                // 3. Write new overlay data volumes after the last fully indexed volume.
                Phase("写入暂存分卷");
                progress(66, "正在写入中文数据分卷…");
                List<string> createdVolumes;
                List<string> createdIndices;
                using (var writer = new OverlayArchiveWriter(stageFull,verifiedLayout,baseStore)) {
                    // Embedded textures already travel through encodingAdditions.

                    if (includedExact.Count > 0) {
                        using (var streamDonor = new CascStoreReader(Path.GetFullPath(Donor).TrimEnd('\\'), true)) {
                            int writtenDonor = 0;
                            foreach (var kv in orderedDonor) {
                                var da = native.DonorAssets[kv.Key];
                                byte[] dBlob = ExactTexture(kv.Key,da,()=>streamDonor.ReadBlob(kv.Value, da.BlteSize));
                                writer.Add(da.PreferredEKey, dBlob);
                                writtenDonor++;
                                if (writtenDonor % 1500 == 0)
                                    progress(66 + (writtenDonor * 12 / Math.Max(1, orderedDonor.Count)), "正在流式写入中文贴图分卷 (" + writtenDonor + "/" + orderedDonor.Count + ")…");
                            }
                        }
                    }

                    foreach (var rec in encodingAdditions) { if (rec.Blob == null) continue; writer.Add(rec.EKey, rec.Blob); rec.Blob = null; }
                    writer.Add(encRec.EKey, encRec.Blob);
                    encRec.Blob = null;
                    writer.Finish();
                    createdVolumes = new List<string>(writer.CreatedVolumeRelPaths);
                    Phase("生成同代索引");
                    progress(80, "正在生成同代索引与构建配置…");
                    createdIndices = OverlayArchiveWriter.BuildIndices(writer.Entries, baseStore, stageFull, out newGens);
                }

                var manifestsMap = new Dictionary<string, CascRecord> {
                    { "root", rootRec },

                    { "vfs-root", vfsRootRec },
                    { "encoding", encRec }
                };
                foreach (var cfg in baseStore.BuildConfig) {
                    if (Regex.IsMatch(cfg.Key, @"^vfs-[0-9]+$") && cfg.Value.StartsWith(CascHash.Hex(mp.LanguageKey)+" ",StringComparison.OrdinalIgnoreCase))
                        manifestsMap[cfg.Key] = vfs9Rec;
                    if(pairRec!=null && Regex.IsMatch(cfg.Key,@"^vfs-[0-9]+$") && cfg.Value.StartsWith(CascHash.Hex(pairRec.OldCKey)+" ",StringComparison.OrdinalIgnoreCase))
                        manifestsMap[cfg.Key]=pairRec;
                }
                string newBuildKey;
                byte[] newCfgBytes = BuildUpdatedBuildConfig(baseStore, manifestsMap, out newBuildKey);
                string newCfgRel = "Data/config/" + newBuildKey.Substring(0, 2) + "/" + newBuildKey.Substring(2, 2) + "/" + newBuildKey;
                bool reuseCfg = !Replaces(newCfgRel) && File.Exists(P(newCfgRel));
                if (reuseCfg) {
                    inputs.Read(P(newCfgRel));
                    Need(CascHash.BytesEqual(File.ReadAllBytes(P(newCfgRel)),newCfgBytes),
                         "目标构建配置文件内容冲突，已保留现有文件。");
                } else {
                    string cfgStageFull = Path.Combine(stageFull, newCfgRel.Replace('/', '\\'));
                    Directory.CreateDirectory(Path.GetDirectoryName(cfgStageFull));
                    File.WriteAllBytes(cfgStageFull, newCfgBytes);
                }

                byte[] newBuildInfoBytes = BuildUpdatedBuildInfo(baseStore,newBuildKey,official,target);
                File.WriteAllBytes(Path.Combine(stageFull, Build), newBuildInfoBytes);

                var managedRelPaths = new List<string>();
                managedRelPaths.AddRange(createdVolumes);
                managedRelPaths.AddRange(createdIndices);
                if (!reuseCfg) managedRelPaths.Add(newCfgRel);
                managedRelPaths.Add(Build);

                planLines.Add("PATCHKEY|"+newBuildKey);
                foreach (string rel in managedRelPaths) {
                    if (rel != Build && !IsIndex(rel)) Need((Replaces(rel) || !File.Exists(P(rel))) && !Directory.Exists(P(rel)), "目标文件冲突，已停止: " + rel);
                    string h = CascHash.Sha256File(Path.Combine(stageFull, rel.Replace('/', '\\')));
                    newFilesHashes[rel] = h;
                    planLines.Add("NEW|" + rel + "|" + h);
                }
                for (int b = 0; b < 16; b++) planLines.Add("NEWGEN|" + b + "|" + newGens[b]);

                Atomic(PlanRel, Encoding.UTF8.GetBytes(string.Join("\n", planLines) + "\n"), true);
                if(reuseCfg) Atomic(StageDir+newCfgRel,newCfgBytes,false);
                Phase("暂存回读");
                progress(83,"正在逐项验证暂存表、脚本、字体和贴图…");
                CheckStage(LoadPlan());
                VerifyInstalledCascReadback(stageFull
#if DUAL_LOCALE || (TEST && OFFLINE_LAB)
                    ,aliasPass
#endif
                );
                if(reuseCfg) File.Delete(P(StageDir+newCfgRel));
            } catch(Exception err) {
                string failedPhase=phase;
                baseStore.Dispose();
                try { Restore(); }
                catch (Exception recErr) { throw new InvalidOperationException("安装中断。请关闭游戏后重新运行并点击还原英文。\n" + err.Message + "\n" + recErr.Message,err); }
                finally{phase=failedPhase;}
                throw;
            }
        }

        // 4. Commit staged files into live directory under transaction journal!
        try {
            Phase("发布前复核");
            progress(86, "暂存完成，正在复核文件归属并准备切换…");
            if(replacement!=null){SwitchReplacement();Phase("发布前复核");}
            Idle();
            Need(CascHash.Sha256File(P(Build)) == origBuildHash, "安装期间 .build.info 被外部修改，已中止。");
            if (origShmemSig != "absent") Need(File.Exists(P(Mem)) && CascHash.Sha256File(P(Mem)) == origShmemSig, "安装期间 shmem 缓存被修改，已中止。");
            else Need(!File.Exists(P(Mem)), "安装期间新增了 shmem 缓存，请退出游戏重试。");

            CheckNoDownloads();
            ValidateBeforeSwitch(LoadPlan(),origBuildHash,origShmemSig);
            CheckStage(LoadPlan());
            StableComponents();
            SaveState("installing");

            var commit=LoadPlan();
            foreach (var kv in newFilesHashes) {
                if (kv.Key == Build || IsIndex(kv.Key)) continue;
                string dst=P(kv.Key);
                Directory.CreateDirectory(Path.GetDirectoryName(dst));
                File.Move(P(StageDir+kv.Key),dst);
            }
            Idle();
            CheckNoDownloads();
            Phase("提交同代索引");
            using(var retained=new PinnedFiles()){
            ValidateBeforeSwitch(commit,origBuildHash,origShmemSig,retained);
            int switched=0;
            foreach(var k in commit.OrigFiles.Keys.Where(IsIndex)){
                Need(CascHash.Sha256File(P(k))==commit.OrigFiles[k] && CascHash.Sha256File(P(StageDir+k))==commit.NewFiles[k],
                    "索引切换前内容已变化："+k);
                File.Replace(P(StageDir+k),P(k),null);
                switched++;
                progress(87+switched/4,"正在提交同代索引 "+switched+"/16");
            }
            Idle(); CheckNoDownloads();
            foreach(var k in commit.OrigFiles.Keys.Where(IsIndex))
                Need(CascHash.Sha256File(P(k))==commit.NewFiles[k],"提交后索引已变化："+k);
            Need(File.Exists(P(Mem)) ? CascHash.Sha256File(P(Mem))==origShmemSig : origShmemSig=="absent","索引缓存已变化。");
            Need(CascHash.Sha256File(P(Build)) == origBuildHash, "切换前 .build.info 发生变化。");
            CheckGenerations(commit);
            CheckRetainedSet(commit,retained);
            Need(CascHash.Sha256File(P(StageDir+Build))==commit.NewFiles[Build],"暂存构建指针已改变。");
            Atomic(Build, File.ReadAllBytes(P(StageDir + Build)), true);
            }

            Phase("安装后回读");
            progress(93, "正在从游戏目录独立回读验证新索引与中文资源…");
            foreach (var kv in newFilesHashes) {
                Need(File.Exists(P(kv.Key)) && CheckedHash(kv.Key) == kv.Value, "部署后文件校验不匹配: " + kv.Key);
            }
            VerifyInstalledCascReadback(null
#if DUAL_LOCALE || (TEST && OFFLINE_LAB)
                ,aliasPass
#endif
            );

            ClearStage(newFilesHashes);
            StableComponents();
            SaveState("installed");
            string post=FinishUpgrade();
            if(HasSwitch){
                try{FinishSwitch(replacement);}
                catch(Exception){post+=" 已验证新中文，回收记录待下次打开时复核。";}
            }
            try { Atomic(Store+"/last.txt",Encoding.ASCII.GetBytes(transaction),true); }
            catch {post+=" 无法更新上次对照记录。";}
            if (priorAddonPresent && Partial) {
                try {RemoveAddon();}catch {post+=" 已保留现有提示插件。";}
            }

            Result = "中文已安装。请用新版「启动无限」进入游戏。若打开了官方启动器，请在 Forever 点击 Play。\r\n" +
                "• " + summaryLine + "\r\n" +
                (NativeLab?"• 可选原版资源：":"• 美术贴图：") + (donorSum.HasDonor
                    ? ((NativeLab?"从战网原件补齐 ":"战网贴图挂载 ") + mappedTextures + " 个文件 ID，未匹配资源沿用原版")
                    : (NativeLab?"未选战网目录，保留原版贴图":"未选战网目录，地图与载入贴图保留英文原图"))+(quotaSkipped==0?"":"\r\n• KMT 容量保护，"+quotaSkipped+" 个贴图候选保留原图。")+(differencePath==""?"":"\r\n差异报告："+differencePath)+post+
                "\r\n复用资源 "+ReusedAssets+" 项。"+(mp.HostIncomplete?"提示脚本不完整，未安装辅助插件。":"");
            SaveAssets();
        } catch (Exception err) {
            string failedPhase=phase;
            bool journal=HasSwitch;
            try {
                if(journal)RecoverSwitch(false);
                else Restore();
            }
            catch (Exception recErr) {
                if(HasSwitch)throw new InvalidOperationException("升级中断，已保留恢复记录。请关闭游戏后重新打开工具，选择「恢复安装」。\n"+recErr.Message,err);
                throw new InvalidOperationException("安装未完成。请关闭游戏后重新打开本工具选择还原英文。\n" + err.Message + "\n" + recErr.Message,err);
            }
            finally{phase=failedPhase;}
            if(journal)throw new InvalidOperationException("本次升级已停止。"+Result+"\n"+err.Message,err);
            if(replacement!=null){
                string outcome=replacement.Released ? (replacement.Healthy?"已回读并恢复升级前的中文。":"已撤回本次安装，请检查原版文件。"):"已撤回候选文件，请核对当前安装记录。";
                throw new InvalidOperationException("安装未完成。"+outcome+"\n"+err.Message,err);
            }
            throw new InvalidOperationException("安装未完成，已自动撤回全部更改。\n" + err.Message,err);
        }
    }

    sealed class TransactionPlan {
        public readonly Dictionary<string, string> OrigFiles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, string> NewFiles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public string BaseKey, PatchKey, Release;
#if DUAL_LOCALE || (TEST && OFFLINE_LAB)
        public string AliasHash;
        public int AliasCount;
#endif
        public bool PriorAddon, SameIndex,ExplicitLocale;
        public LanguageBranch BaseLanguage=LanguageBranch.English, OutputLanguage=LanguageBranch.English;
        public readonly Dictionary<string,string> Volumes=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        public readonly List<string> Checks=new List<string>(),EnglishChecks=new List<string>();
        public string PairSeal;
        public string CacheSig = "absent";
        public readonly uint[] NewGens = new uint[16];
    }

    TransactionPlan LoadPlan() {
        Need(File.Exists(P(PlanRel)), "缺少安装事务清单 plan.txt，已停止操作以保护现场。");
        var plan = new TransactionPlan();
        var fields=new HashSet<string>();
        var gens=new HashSet<int>();
        foreach (string line in File.ReadAllLines(P(PlanRel), Encoding.UTF8)) {
            if (string.IsNullOrWhiteSpace(line)) continue;
            string[] f = line.Split('|');
            if(f[0]=="BASEKEY" || f[0]=="PATCHKEY" || f[0]=="CACHE" || f[0]=="SAMEINDEX" || f[0]=="PRIORADDON")
                Need(f.Length==2 && fields.Add(f[0]) && (f[0]!="SAMEINDEX" || f[1]=="1"),"事务字段重复或损坏："+f[0]);
            if (f[0] == "ORIG" && f.Length == 3) plan.OrigFiles.Add(f[1],f[2]);
            else if (f[0] == "NEW" && f.Length == 3) plan.NewFiles.Add(f[1],f[2]);
            else if (f[0] == "BASEKEY" && f.Length==2) plan.BaseKey=f[1];
            else if(f[0]=="PATCHKEY" && f.Length==2) plan.PatchKey=f[1];
            else if(f[0]=="VOLUME"){
                Need(f.Length==3 && IsVolume(f[1]) && Regex.IsMatch(f[2],@"^[0-9a-f]{64}\z"),"原分卷记录格式异常。");
                plan.Volumes.Add(f[1],f[2]);
            }
            else if(f[0]=="RELEASE"){Need(f.Length==2 && plan.Release==null,"发布记录重复或损坏。");plan.Release=f[1];}
            else if(f[0]=="LOCALE"){
                Need(f.Length==4 && !plan.ExplicitLocale && f[2]==Reference.Code,"事务语言重复或翻译参考未知。");
                plan.ExplicitLocale=true;
                plan.BaseLanguage=LanguageBranch.Parse(f[1]);
                plan.OutputLanguage=LanguageBranch.Parse(f[3]);
            }
#if DUAL_LOCALE || (TEST && OFFLINE_LAB)
            else if(f[0]=="ALIAS"){
                Need(f.Length==3 && plan.AliasHash==null && int.TryParse(f[1],out plan.AliasCount) && plan.AliasCount>=0 &&
                    plan.AliasCount<=650000 && Regex.IsMatch(f[2],@"^[0-9a-f]{64}\z"),"附加引用记录无效。");
                plan.AliasHash=f[2];
            }
#endif
            else if(line=="SAMEINDEX|1") plan.SameIndex=true;
            else if(f[0]=="PRIORADDON") plan.PriorAddon=true;
            else if(f[0]=="RESOURCE") plan.Checks.Add(line);
            else if(f[0]=="EN"){Need(f.Length==9 && f[1]=="RESOURCE","兼容资源记录损坏。");plan.EnglishChecks.Add(line.Substring(3));}
            else if(f[0]=="PAIR"){Need(plan.PairSeal==null,"兼容清单重复。");plan.PairSeal=line;}
            else if (f[0] == "CACHE" && f.Length == 2) plan.CacheSig = f[1];
            else if (f[0] == "NEWGEN"){
                int b;
                Need(f.Length==3 && int.TryParse(f[1],out b) && b>=0 && b<16 && gens.Add(b) &&
                    uint.TryParse(f[2],out plan.NewGens[b]),"目标索引代号重复或损坏。");
            }
        }
        ValidateLanguages(plan);
        Need(plan.OrigFiles.ContainsKey(Build) && plan.OrigFiles.Count == 17, "安装备份记录不完整。");
        foreach(var item in plan.OrigFiles.Concat(plan.NewFiles)){
            Need((item.Key==Build || IsIndex(item.Key) || IsVolume(item.Key) ||
                Regex.IsMatch(item.Key,@"^Data/config/[0-9a-f]{2}/[0-9a-f]{2}/[0-9a-f]{32}\z")) &&
                Regex.IsMatch(item.Value,@"^[0-9a-f]{64}\z"),"事务路径或摘要异常，已停止。");
        }
        Need(!plan.NewFiles.Keys.Any(k=>k!=Build && !(plan.SameIndex && IsIndex(k)) && plan.OrigFiles.ContainsKey(k)),"还原路径冲突。");
        if(plan.SameIndex && plan.NewFiles.Count>0)
            Need(plan.NewFiles.ContainsKey(Build) && plan.OrigFiles.Keys.Count(IsIndex)==16 &&
                plan.NewFiles.Keys.Count(IsIndex)==16 && plan.OrigFiles.Keys.All(plan.NewFiles.ContainsKey),
                "同代索引还原记录不完整。");
        if(Legacy54)Read54(plan);
        if(plan.SameIndex && plan.NewFiles.Count>0 && !MetadataOnlyTest){
            Need(plan.BaseKey!=null && plan.PatchKey!=null && plan.BaseKey!=plan.PatchKey &&
                Regex.IsMatch(plan.BaseKey,"^[a-f0-9]{32}$") && Regex.IsMatch(plan.PatchKey,"^[a-f0-9]{32}$"),
                "活动构建标识不完整，保留备份。");
            Need(plan.NewFiles.Keys.All(k=>k==Build || IsVolume(k) || IsIndex(k) || k==ConfigPath(plan.PatchKey)),
                "目标配置与补丁键不符，保留原件。");
            if(CurrentPlan(plan)){
                Need(gens.Count==16 && UniqueBuckets(plan),"目标索引分桶不完整。");
                foreach(string rel in plan.OrigFiles.Keys.Where(IsIndex)){
                    string name=Path.GetFileName(rel);
                    Need(plan.NewGens[Convert.ToInt32(name.Substring(0,2),16)]==Convert.ToUInt32(name.Substring(2,8),16),
                        "清单代号与同代索引文件不匹配。");
                }
            }
        }
        return plan;
    }

    static bool CurrentPlan(TransactionPlan p){
        return p.SameIndex && p.Release!=null &&
            (p.Release.StartsWith("5.7.0/",StringComparison.Ordinal) || p.Release.StartsWith("5.7.1/",StringComparison.Ordinal));
    }
    static bool UniqueBuckets(TransactionPlan p){
        var buckets=p.OrigFiles.Keys.Where(IsIndex).Select(k=>Convert.ToInt32(Path.GetFileName(k).Substring(0,2),16));
        return buckets.OrderBy(x=>x).SequenceEqual(Enumerable.Range(0,16));
    }

    string ReadState() {
        string[] info = File.ReadAllLines(P(Journal));
        Need(info.Length == 2 && Regex.IsMatch(info[0], "^[a-f0-9]{32}$") &&
             new[] { "extracting", "installing", "installed", "restoring" }.Contains(info[1]),
             "安装状态记录损坏，已停止。");
        transaction = info[0];
        return info[1];
    }

    void SaveState(string phase) {
        string dest=(upgrade!=null || HasPending || (phase=="extracting" && replacement!=null && !replacement.Released))?Pending:State;
        Atomic(dest, Encoding.ASCII.GetBytes(transaction + "\n" + phase + "\n"), phase != "extracting");
        if(phase=="installed" && dest==Pending) {
            Need(upgrade!=null && CascHash.Sha256File(P(State))==upgrade.Marker,"旧安装记录已改变。");
            File.Replace(P(Pending),P(State),P(BackupDir+"previous.txt"));
        }
    }

    void EndTransaction() {
        File.Move(P(Journal), P(BackupDir + "finished-" + Guid.NewGuid().ToString("N") + ".txt"));
    }

    string ReserveStage(){
        // Claim an empty staging directory before any journal can trigger cleanup.
        // Move never adopts an existing destination, even if it appears after the check.
        string stage=P(StageDir).TrimEnd(Path.DirectorySeparatorChar);
        string draft=P(BackupDir+"empty-stage");
        Need(!Directory.Exists(stage) && !File.Exists(stage) && !Directory.Exists(draft),"暂存目录冲突，已保留原件。");
        Directory.CreateDirectory(Path.GetDirectoryName(stage));
        Directory.CreateDirectory(draft);
        CheckTree(draft);
        Need(!Directory.EnumerateFileSystemEntries(draft).Any(),"暂存目录冲突，已保留原件。");
        Directory.Move(draft,stage);
        return stage;
    }

    // A staging directory name does not prove ownership of its contents.
    void ClearStage(IDictionary<string,string> known) {
        try{
            string root=P(StageDir).TrimEnd(Path.DirectorySeparatorChar);
            if(!Directory.Exists(root))return;
            var dirs=new HashSet<string>(StringComparer.OrdinalIgnoreCase){root};
            foreach(var kv in known){
                string path=P(StageDir+kv.Key);
                for(string d=Path.GetDirectoryName(path);d.Length>root.Length;d=Path.GetDirectoryName(d))dirs.Add(d);
                if(File.Exists(path) && CascHash.Sha256File(path)==kv.Value)
                    DiscardHeld(StageDir+kv.Key,kv.Value);
            }
            foreach(string d in dirs.OrderByDescending(x=>x.Length)){
                CheckTree(d);
                if(Directory.Exists(d) && !Directory.EnumerateFileSystemEntries(d).Any())Directory.Delete(d,false);
            }
            if(!Directory.Exists(root))return;
        }catch(Exception e){
            if(!(e is IOException || e is UnauthorizedAccessException || e is InvalidOperationException))throw;
        }
        recoveryNote+="\r\n暂存内有未确认或占用的文件，已保留："+StageDir;
    }

    bool IndependentBackup(TransactionPlan plan){
        return plan.SameIndex && !Legacy54 && UniqueBuckets(plan) &&
            Directory.GetFiles(P(BackupDir+"Data/data"),"*.idx").Length==16;
    }

    void VerifyBackupFiles(TransactionPlan plan) {
        foreach (var kv in plan.OrigFiles) {
            string bp = P(BackupDir + kv.Key);
            Need(File.Exists(bp) && CascHash.Sha256File(bp) == kv.Value, "备份文件损坏或缺失: " + kv.Key);
        }
        if (plan.CacheSig != "absent") {
            string cp = P(BackupDir + Mem);
            if(!File.Exists(cp) || CascHash.Sha256File(cp)!=plan.CacheSig){
                Need(IndependentBackup(plan),"备份 shmem 缓存校验不匹配。");
                const string note="\r\n旧 shmem 副本缺失或不匹配，按清单中唯一的 16 份原索引核对。";
                if(!recoveryNote.Contains(note))recoveryNote+=note;
            }
        }
    }

    void VerifyInstalledCascReadback(string staged=null
#if DUAL_LOCALE || (TEST && OFFLINE_LAB)
        ,AliasPass proof=null
#endif
    ) {
#if TEST
        if (Test.SyntheticRecoveryMode) return;
#endif
        var plan=LoadPlan();
        using (var live = new CascStoreReader(staged??Root,false,staged==null?null:Root)) {
            if(plan.SameIndex && staged==null)CheckBaseIndexes(live,plan);
            if(staged!=null)VolumeLayout.Inspect(live.ActiveIdxBytes,n=>P((plan.NewFiles.ContainsKey(VolPath(n))?StageDir:"")+VolPath(n)));
            if(plan.PatchKey!=null) {
                Need(live.BuildKey==plan.PatchKey,"中文构建指针不一致。");
                for(int b=0;b<16;b++)Need(live.ActiveIdxGenerations[b]==plan.NewGens[b],"活动索引已变化，请检查官方更新。");
            }
            Need(LanguageBranch.Read(live.Tags)==plan.OutputLanguage,"回读构建语言不符。");
            if(plan.OutputLanguage==LanguageBranch.Chinese)LanguageBranch.CheckSpeech(live.Tags);
            byte[] root = live.ReadManifest("root");
            byte[] vfsRoot = live.ReadManifest("vfs-root");
            byte[] branchKey; byte[] vfs9 = TvfsBuilder.Branch(live,vfsRoot,plan.OutputLanguage,out branchKey);
            Need(root.Length > 24 && vfsRoot.Length > 46 && vfs9.Length > 46, "回读核心清单长度异常。");
            byte[] paired=plan.EnglishChecks.Count==0?null:TvfsBuilder.Branch(live,vfsRoot,Reference,out branchKey);
            int topLinks = 0;
            TvfsBuilder.WalkTvfsAny(vfsRoot, (path, p, ix, _eo, _el) => {
                if (path == ".root" || path == plan.OutputLanguage.Path || (paired!=null && path==Reference.Path)) {
                    int width=TvfsBuilder.SpecWidth(vfsRoot);
                    Need(TvfsBuilder.SpecAt(vfsRoot,ix,width)=="b:{256K*=z}","顶层编码规格不匹配。");
                    byte[] data=path==".root"?root:(path==Reference.Path && paired!=null?paired:vfs9);
                    Need(CascHash.ReadBE32(vfsRoot,p+5)==data.Length && CascHash.ReadBE32(vfsRoot,ix+13+width)==data.Length &&
                        CascHash.Hex(CascHash.Slice(vfsRoot,ix+17+width,16))==CascHash.Hex(CascHash.Md5(data)), "顶层清单引用错误: "+path);
                    IdxLocation location;
                    Need(live.TryGetLocation(CascHash.Slice(vfsRoot,ix,9),out location),"顶层虚拟清单索引不可达: "+path);
                    byte[] encoded=live.ReadBlob(location,checked((int)CascHash.ReadBE32(vfsRoot,ix+9)));
                    BlteCodec.Decode(encoded,null,CascHash.Md5(data));
                    topLinks++;
                }
            });
            Need(topLinks == (paired==null?2:3), "顶层虚拟文件系统入口不完整。");
            int checkedPaths = 0;
            TvfsBuilder.WalkTvfsAny(vfs9, (path, p, ix, _eo, _el) => { checkedPaths++; });
            Need(checkedPaths > 0, "回读语言虚拟路径数量异常: " + checkedPaths);
            // Revalidate paths on both branches, decode identical shared bytes
            // once per readback. Staged and live reads never share results.
            var shared=paired==null?null:new HashSet<string>(StringComparer.Ordinal);
            if(plan.PatchKey!=null)VerifyBindings(live,root,vfs9,plan.Checks,plan.OutputLanguage,null,shared);
            if(paired!=null)VerifyBindings(live,root,paired,plan.EnglishChecks,Reference,plan.Checks,shared);
#if DUAL_LOCALE || (TEST && OFFLINE_LAB)
            if(plan.OutputLanguage==LanguageBranch.Chinese)VerifyAliases(live,root,vfs9,plan,proof);
#endif
        }
    }

    public void VerifyLive() {
        Need(Installed && ReadState() == "installed", "当前尚未完成汉化安装，请先安装或执行还原。");
        var plan = LoadPlan();
        VerifyBackupFiles(plan);
        CheckRecoveryInputs(plan);
        CheckOriginalDigests(plan);
        progress(35, "正在核对已安装的中文分卷与索引…");
        Need(LiveOwner(plan)==BuildOwner.Chinese,"当前构建已变化，请重新检查。");
        foreach(var kv in plan.NewFiles){
            if(kv.Key==Build)continue;
            Need(File.Exists(P(kv.Key)),kv.Key+" 缺失，请重新检查并选择修复中文。");
            string actual=CheckedHash(kv.Key);
            if(actual==kv.Value)continue;
            if(IsVolume(kv.Key))ProveOverlay(plan,kv.Key,actual);
            else Need(IsIndex(kv.Key) && plan.OrigFiles[kv.Key]==actual,Foreign(kv.Key));
            throw new InvalidOperationException(kv.Key+" 已变化，请重新检查并选择修复中文。");
        }
        VerifyInstalledCascReadback();

    }

    // A draft may be withdrawn without its own copies only while the exact
    // previous build and indexes are still live. Never use this for a rollback.
    bool Unpublished(TransactionPlan draft,PinnedFiles pins){
        if(storeDir!=Store || !CurrentPlan(draft) || !UniqueBuckets(draft) || draft.Volumes.Count==0)return false;
        var expected=draft.OrigFiles;
        if(HasPending){
            pins.Read(P(State));
            var active=File.ReadAllLines(P(State));
            if(active.Length!=2 || !TxId(active[0]) || active[0]==transaction || active[1]!="installed")return false;
            string candidate=transaction;
            try{
                transaction=active[0];
                pins.Read(P(PlanRel));
                var prior=LoadPlan();
                if(!prior.SameIndex || !expected.Keys.All(prior.NewFiles.ContainsKey))return false;
                VerifyBackupFiles(prior);
                expected=prior.NewFiles;
            }finally{transaction=candidate;}
        }
        return draft.OrigFiles.Keys.All(k=>Digest(pins.Read(P(k)))==expected[k]) &&
            draft.NewFiles.Keys.Where(k=>!draft.OrigFiles.ContainsKey(k)).All(k=>!File.Exists(P(k)) || expected.ContainsKey(k));
    }

    void Restore() {
        Phase("还原前复核");
        progress(8, "正在核对安装事务记录与原始备份…");
        if (!Installed) {
            Need(File.Exists(P(Build)), "未找到 .build.info。");
            Result="没有可核对的活动事务，未更改游戏文件。";
            return;
        }
        string phase = ReadState();
        var plan = LoadPlan();
        if (phase == "extracting") {
            using(var pins=new PinnedFiles()){
                string draft=transaction;
                pins.Read(P(PlanRel));
                try{VerifyBackupFiles(plan);}
                catch(InvalidOperationException){
                    if(!Unpublished(plan,pins))throw;
                    recoveryNote+="\r\n候选备份不完整，已核对原有活动文件，仅撤回未发布的候选。";
                }
                Need(ReadState()=="extracting" && transaction==draft,"暂存事务已改变。");
                ClearStage(plan.NewFiles);
                EndTransaction();
            }
            Result = "已撤回未完成的暂存记录，未改写游戏文件。";
            return;
        }
        VerifyBackupFiles(plan);
        if(Legacy54)Need(plan.NewFiles.ContainsKey(Build),"5.4 清单缺少构建记录，已停止。");

        CheckNoDownloads();
        string curBuildHash = CurrentOrInterruptedBuild(plan,phase);
        var owner=Owner(plan,File.Exists(P(Build))?P(Build):P(ClaimPath(Build)),curBuildHash);
        Need(owner!=BuildOwner.Conflict,Foreign(Build));
        if(owner==BuildOwner.Updated) {
            DetachFromUpdatedBuild(plan);
            return;
        }
        string marker=CascHash.Sha256File(P(Journal));
        CheckRestoreOwnership(plan,curBuildHash,marker);
        using(var pins=new PinnedFiles()){
            pins.Read(P(PlanRel));
            foreach(var rel in plan.OrigFiles.Keys)pins.Read(P(BackupDir+rel));
            if(plan.CacheSig!="absent" && !IndependentBackup(plan))pins.Read(P(BackupDir+Mem));
            VerifyBackupFiles(plan);
            PreflightEnglish(plan,pins);
            string primary=plan.BaseLanguage==LanguageBranch.Chinese?"原版简体中文":"英文";
            Phase("还原构建指针");
            progress(25,"正在复核当前构建并切回"+primary+"…");
            CheckRestoreOwnership(plan,curBuildHash,marker);
            if(plan.SameIndex && File.Exists(P(Mem))){
                pins.Read(P(Mem));
                CheckCache(plan.NewGens);
            }
            if(Legacy54)Cache54(plan);
            string lossNotice=phase=="installed" ? RecordLoss(plan,LostFiles(plan)) : "";
            SaveState("restoring");
            string restoringMarker=CascHash.Sha256File(P(Journal));
            PublishOriginal(Build,plan,pins);
            foreach(string rel in plan.OrigFiles.Keys.Where(IsIndex))PublishOriginal(rel,plan,pins);
            string savedDir=BackupDir+"keep-"+Guid.NewGuid().ToString("N")+"/";
            if(Legacy54)RestoreCache54(plan);
            if (!Legacy54 && !plan.SameIndex && File.Exists(P(Mem))) {
                string curMem = CascHash.Sha256File(P(Mem));
                if (curMem != plan.CacheSig) {
                    Atomic(savedDir + Mem, File.ReadAllBytes(P(Mem)), false);
                    if (plan.CacheSig == "absent") File.Delete(P(Mem));
                }
            }
            if (!Legacy54 && !plan.SameIndex && plan.CacheSig != "absent") {
                Atomic(Mem, File.ReadAllBytes(P(BackupDir + Mem)), true);
                Need(CascHash.Sha256File(P(Mem)) == plan.CacheSig, "恢复 shmem 校验失败。");
            }
    
            Phase("还原索引与分卷");
            progress(55,"正在回读"+primary+"构建并核对分卷引用…");
            Idle();CheckNoDownloads();
            GuardRestoreIndexes(plan,false,pins);
            Need(CascHash.Sha256File(P(Journal))==restoringMarker,"还原期间事务记录已变化。");
            if(plan.SameIndex)CheckRestored(plan,pins);
            foreach(var kv in plan.NewFiles) {
                if(kv.Key==Build || (plan.SameIndex && IsIndex(kv.Key)))continue;
                if(IsVolume(kv.Key) && File.Exists(P(kv.Key)))CheckRetainedSet(plan,pins);
                string changed;
                if(damaged.TryGetValue(kv.Key,out changed)){
                    GuardRestoreIndexes(plan);
                    CheckRestored(plan);
                    QuarantineVolume(kv.Key,changed);
                }else if(retiringPrevious && replacement.Healthy){
                    HoldPrevious(kv.Key,kv.Value);
                }else RemoveOwned(kv.Key,kv.Value);
            }
            string warning="";
            if(!ResidualOnly && !Legacy54 && Partial && (!plan.PriorAddon || phase=="installed" && !HasPending)){
                try{RemoveAddon();}catch(Exception e){warning=" 已保留提示插件。"+e.Message;}
            }
            ClearStage(plan.NewFiles);
            Phase("还原后回读");
            progress(95,"正在独立回读"+primary+"索引、配置与核心资源…");
            CheckRestored(plan);
            Need(CascHash.Sha256File(P(Journal))==restoringMarker,"还原期间事务记录已变化。");
            EndTransaction();
            Result=(HasPending || Installed ? "已撤回本次操作，请继续核对上一阶段记录。" :
                (plan.Volumes.Count>0?"已还原"+primary+"，构建、索引及原分卷摘要核对通过。":"已还原旧版英文构建并核对核心资源。旧记录没有原分卷摘要。"))+warning+lossNotice;
        }
    }

    public void Run(string action) {
#if TEST
        using (var gate = new Mutex(false, "OctoCN55Test_" + Process.GetCurrentProcess().Id)) {
#else
        using (var gate = new Mutex(false, @"Local\OctoCN_Community41_70938")) {
#endif
            bool locked = false;
            try {
                try { locked = gate.WaitOne(0); } catch (AbandonedMutexException) { locked = true; }
                Need(locked, "另一项安装或还原操作正在进行中。");
            LimitedCheck=false;artUnavailable=false;artChecked=false;
            if(action=="entry"){
                    Idle();
                    Need(ManageShortcut && IsSetup(source) && EntryForWindow(true)==EntryMode.Active,"安装状态已变化，请重新检查。");
                    Result="已沿用现有汉化资源。";
                    RefreshLink(false);
                    return;
                }
                if(action=="play"){
                    StartSelected();
                    return;
                }
                if(action=="check" || action=="inspect"){
                try{Idle();CacheGuard.CheckLocks(P("Data/data"));}
                catch(InvalidOperationException){
                    Result="目录正在使用或占用状态不明确。仅显示当前文件记录，退出相关程序后可进行完整校验。状态 "+EntryForWindow(IsSetup(source));
                    LimitedCheck=true;
                    return;
                }
            }
                Idle();
                storeDir=Store; inspecting=false; replacement=null;retiringPrevious=false;approvedBuild=null; prepared=null; upgrade=null; NeedsRestore=Unsupported=false;
                if(!MetadataOnlyTest)CacheGuard.CheckLocks(P("Data/data"));
                if(action!="check" && action!="inspect"){
                    downloadFence=new DownloadFence();
                    CheckNoDownloads();
                }
                if(ResidualOnly)Need(action=="restore" && !HasSwitch && !Installed,"活动记录已变化，请重新检查。");
                if(HasSwitch){
                    Need(action=="restore" || action=="smart","有未完成的升级，请使用「恢复安装」或「还原英文」。");
                    Need(!Recoverable.Any(x=>x!=Store && (File.Exists(P(x+"/active.txt")) || File.Exists(P(x+"/pending.txt")))),"检测到其它版本活动记录，已停止。");
                    BeginMemo();damaged.Clear();ObserveComponents();
                    RecoverSwitch(action=="restore");SaveVolumes();progress(100,"恢复完成");return;
                }
                if(action=="restore") {
                    SelectRecoveryStore();
                    if(ResidualOnly)Need(!Installed,"发现新的活动记录，请重新检查。");
                    ReattachLegacy();
                }
                if(HasPending && action!="restore" && action!="smart") throw new InvalidOperationException("检测到中断的重装，请先点击还原英文，撤回本次未完成的操作。");
                riskNote="";Result="";recoveryNote="";damaged.Clear();BeginMemo();
                if(action=="restore" && !Installed && QuarantineDetached()){progress(100,"隔离完成");return;}
                if(ResidualOnly && !Installed){Result="未发现可核对的残留，已保留现有文件。";return;}
                if(action=="inspect" || action=="check" || action=="auto" || action=="install" || action=="smart")ObserveComponents();
                if (action == "inspect" || action == "check") InspectOnly();
                else if(action=="smart"){if(InstallSelected()){if(ManageShortcut)RefreshLink(false);return;}}
                else if (action == "auto" || action == "install") AutoInstall();
                else if (action == "restore" && Partial && !Installed) RemoveAddon();
                else if (action == "restore") Restore();

                else throw new ArgumentException("未知操作: " + action);
                SaveVolumes();
                if(ManageShortcut && (action=="smart" || action=="restore"))RefreshLink(action=="restore" || !Installed);
                if(ReadVolumes+ReusedVolumes>0)Result+="\r\n分卷校验　重新计算 "+ReadVolumes+" 次，复用 "+ReusedVolumes+" 次。";
                if(action=="smart" || action=="restore" || action=="auto")SweepCompleted();
                Result=riskNote+Result+recoveryNote;
                if(downloadFence!=null && downloadFence.Held.Count>0)
                    Result+="\r\n已保留 "+downloadFence.Held.Count+" 个未被写入的下载残留文件。";
                progress(100, "操作完成");
            } catch(InvalidOperationException e) {
                if(String.IsNullOrEmpty(riskNote))throw;
                throw new InvalidOperationException(e.Message+"\r\n"+riskNote,e);
            } finally {
                prepared=null;assetIndex.Clear();nextAssets.Clear();
                if(downloadFence!=null){downloadFence.Dispose();downloadFence=null;}
                if (locked) gate.ReleaseMutex();
            }
        }
    }
}
