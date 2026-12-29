using System;
using System.IO;
using System.Reflection;
using System.Linq;
using System.Text;
using System.Security.Cryptography;
using System.IO.Compression;
internal static class LabAssembly {
    static void Verify(bool condition,string reason){if(!condition)throw new InvalidDataException(reason);}
    static void Main(string[] args){
        var file=args[0];bool lab=args[1]=="offline";
        var asm=Assembly.Load(File.ReadAllBytes(file));
        var flags=BindingFlags.Static|BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
        var install=asm.GetType("Installer",true);
        Verify(asm.GetName().Version.ToString()=="5.6.0.0","version");
        Verify(asm.GetName().ProcessorArchitecture==ProcessorArchitecture.Amd64,"x64");
        string[] gated={"EnableNativeLab","AssertLabFixture","OfflineOnly","CopyLabDonor","Trial","ResolveProjection","VerifyAliases","NativeExtras","StockResources"};
        foreach(string key in gated)Verify((install.GetMethod(key,flags)!=null)==lab,key);
        Verify((asm.GetType("Test")!=null)==lab,"test harness");
        Verify((asm.EntryPoint.DeclaringType.Name=="LabRelease")==lab,"entry");
        Verify((asm.GetManifestResourceNames().Contains("base.sha256"))==lab,"input lock");
        var fields=asm.GetType("Map",true);
        Verify((string)fields.GetField("CodeHash").GetRawConstantValue()==args[2],"code");
        Verify((string)fields.GetField("RulesHash").GetRawConstantValue()==args[3],"rules");
        using(var gzip=new GZipStream(asm.GetManifestResourceStream("Tooltip556.gz"),CompressionMode.Decompress))
        using(var hash=SHA256.Create())
            Verify(BitConverter.ToString(hash.ComputeHash(gzip)).Replace("-","").ToLowerInvariant()==args[3],"embedded rule bytes");
        var deps=asm.GetReferencedAssemblies().Select(x=>x.Name).OrderBy(s=>s).ToArray();
        Verify(deps.All(n=>n=="mscorlib" || n=="System" || n.StartsWith("System.")),"unexpected dependency");
        Console.WriteLine(args[1]+" "+asm.EntryPoint.DeclaringType.Name+" "+asm.GetName().Version+" amd64 ["+String.Join(",",deps)+"] gated="+lab);
    }
}
