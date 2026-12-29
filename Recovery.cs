// Synthetic power-interruption states for Hotfix-Resilient Native 5.4 transaction journal.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

internal class Recovery {
    static string root;
    static string P(string n) { return Path.Combine(root, n.Replace('/', '\\')); }
    static void Verify(bool ok, string msg = "recovery postcondition") { if (!ok) throw new Exception(msg); }
    static byte[] Bytes(string t) { return Encoding.UTF8.GetBytes(t); }
    static void Write(string n, byte[] data) {
        Directory.CreateDirectory(Path.GetDirectoryName(P(n)));
        File.WriteAllBytes(P(n), data);
    }

    static readonly string[] SyntheticOrig = {
        ".build.info",
        "Data/data/000000008a.idx", "Data/data/010000008b.idx", "Data/data/020000008c.idx", "Data/data/030000008d.idx",
        "Data/data/040000008e.idx", "Data/data/050000008f.idx", "Data/data/0600000090.idx", "Data/data/0700000091.idx",
        "Data/data/0800000092.idx", "Data/data/0900000093.idx", "Data/data/0a00000094.idx", "Data/data/0b00000095.idx",
        "Data/data/0c00000096.idx", "Data/data/0d00000097.idx", "Data/data/0e00000098.idx", "Data/data/0f00000099.idx"
    };

    static readonly string[] SyntheticNew = {
        "Data/data/data.103",
        "Data/data/data.104",
        "Data/config/ab/cd/abcdef0123456789abcdef0123456789",
        "Data/data/000000008b.idx", "Data/data/010000008c.idx", "Data/data/020000008d.idx", "Data/data/030000008e.idx",
        "Data/data/040000008f.idx", "Data/data/0500000090.idx", "Data/data/0600000091.idx", "Data/data/0700000092.idx",
        "Data/data/0800000093.idx", "Data/data/0900000094.idx", "Data/data/0a00000095.idx", "Data/data/0b00000096.idx",
        "Data/data/0c00000097.idx", "Data/data/0d00000098.idx", "Data/data/0e00000099.idx", "Data/data/0f0000009a.idx",
        ".build.info"
    };

    static void Seed(string name, string tag, string phase, int moved, bool newPointer, bool changedCache, bool foreign) {
        Test.SyntheticRecoveryMode = true;
        string build = ".build.info", mem = "Data/data/shmem";
        string backup = Installer.Store + "/backups/" + tag + "/";
        string stage = Installer.Store + "/staging/" + tag + "/";
        string active = Installer.Store + "/active.txt";

        Write(".octo-forever", Bytes("fixture"));
        Write("_forever_/Wow.exe", Bytes("wow-stub"));
        for (int i = 0; i < 6; i++) Write("Data/data/data." + i.ToString("D3"), new byte[23]);

        var planLines = new List<string>();
        var origHashes = new Dictionary<string, string>();
        foreach (string n in SyntheticOrig) {
            byte[] v = Bytes("en/" + n);
            string h = CascHash.Sha256Hex(v);
            origHashes[n] = h;
            Write(n, v);
            Write(backup + n, v);
            planLines.Add("ORIG|" + n + "|" + h);
        }

        byte[] beforeCache = Bytes("original cache");
        string cacheSig = CascHash.Sha256Hex(beforeCache);
        Write(backup + mem, beforeCache);
        Write(mem, changedCache ? Bytes("stage cache") : beforeCache);
        planLines.Add("CACHE|" + cacheSig);

        int j = 0;
        foreach (string n in SyntheticNew) {
            byte[] v = Bytes("zh/" + n);
            string h = CascHash.Sha256Hex(v);
            planLines.Add("NEW|" + n + "|" + h);
            if (n == build) {
                Write(stage + n, v);
                if (newPointer) Write(n, v);
                continue;
            }
            if (j++ < moved) Write(n, v);
            else if (phase != "restoring") Write(stage + n, v);
        }

        Write(backup + "plan.txt", Encoding.UTF8.GetBytes(string.Join("\n", planLines) + "\n"));
        Write(active, Bytes(tag + "\n" + phase + "\n"));

        byte[] custom = Bytes("external content");
        if (foreign) Write(SyntheticNew[0], custom);

        var app = new Installer(root, "unused", (a, b) => { });
        if(foreign) {
            bool blocked=false;
            try{app.Run("restore");}catch(InvalidOperationException){blocked=true;}
            Verify(blocked && File.Exists(P(active)) && File.ReadAllBytes(P(SyntheticNew[0])).SequenceEqual(custom),"external file moved");
            Console.WriteLine(name);
            return;
        }
        app.Run("restore");

        Verify(!File.Exists(P(active)), "active.txt not cleared");
        foreach (var kv in origHashes) Verify(CascHash.Sha256File(P(kv.Key)) == kv.Value, "orig mismatch: " + kv.Key);
        foreach (string n in SyntheticNew) if (n != build) Verify(!File.Exists(P(n)), "new file residual: " + n);
        Verify(!Directory.Exists(P(stage)), "stage dir residual");
        Verify(File.ReadAllBytes(P(mem)).SequenceEqual(beforeCache), "shmem mismatch");
        app.Run("restore");
        Console.WriteLine(name);
    }

    public static int Main(string[] args) {
        try {
            var sandbox = Path.GetFullPath(args[0]);
            Verify(Path.GetFileName(sandbox) == "cases" && !Directory.Exists(sandbox));
            int count = 0;
            Action<string, string, int, bool, bool, bool> run = (name, phase, n, p, c, f) => {
                root = Path.Combine(sandbox, (++count).ToString("D2"));
                Directory.CreateDirectory(root);
                Seed(name, Guid.NewGuid().ToString("N"), phase, n, p, c, f);
            };
            run("extracting", "extracting", 0, false, false, false);
            for (int n = 0; n < SyntheticNew.Length; n++)
                run("after " + n + " moves", "installing", n, false, false, false);
            run("new cache", "installing", 19, false, true, false);
            run("pointer switched", "installing", 19, true, true, false);
            run("installed", "installed", 19, true, true, false);
            run("before pointer restore", "restoring", 19, true, true, false);
            run("before cache restore", "restoring", 19, false, true, false);
            for (int n = 19; n >= 0; n--)
                run("restore remaining " + n, "restoring", n, false, false, false);
            run("externally changed file retained", "installed", 19, true, true, true);
            return count == 47 ? 0 : 2;
        } catch (Exception e) {
            Console.Error.WriteLine(e);
            return 1;
        }
    }
}
