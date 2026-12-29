using System;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Collections;
using System.Text;
internal static class LabBinary {
    const BindingFlags Flags=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    static string Hex(byte[] value){return BitConverter.ToString(value).Replace("-","").ToLowerInvariant();}
    static object Field(object o,string name){return o.GetType().GetField(name,Flags).GetValue(o);}
    public static int Main(string[] args){
        Console.OutputEncoding=new UTF8Encoding(false);
        try{
            var root=Path.GetFullPath(args[0]);var local=Path.GetFullPath(args[1]);
            if(!File.Exists(".owner") || Path.GetDirectoryName(local)!=Environment.CurrentDirectory ||
               File.ReadAllText(Path.Combine(root,"_forever_/Wow.exe"))!="fixture" ||
               File.ReadAllText(Path.Combine(root,".octo-forever"))!="fixture")throw new Exception("isolation");
            var asm=Assembly.LoadFrom(local);
            var inst=asm.GetType("Installer",true);
            var db=asm.GetType("CascStoreReader",true);
            var decoder=asm.GetType("BlteCodec",true).GetMethod("Decode",BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static,
                null,new[]{typeof(byte[]),typeof(byte[]),typeof(byte[])},null);
            if(asm.GetType("Test")!=null || decoder==null)throw new Exception("not a compatibility release");
            object app=Activator.CreateInstance(inst,new object[]{root,local,null});
            inst.GetField("TextOnly",Flags).SetValue(app,true);
            inst.GetField("AllowNoDonor",Flags).SetValue(app,true);
            var payload=inst.GetMethod("ReadNative",Flags).Invoke(app,null);
            string baseline=Path.Combine(Directory.GetParent(root).FullName,"reference");
            using(var reader=(IDisposable)Activator.CreateInstance(db,new object[]{baseline,false,root,true}))
            using(var sha=SHA256.Create()){
                var plan=inst.GetMethod("BuildDynamicMergePlan",Flags).Invoke(app,new object[]{reader,payload,true});
                if(!(bool)Field(plan,"ContainerSupported"))throw new Exception((string)Field(plan,"IncompatReason"));
                foreach(string name in new[]{"ChangedDb2AndAssets","SharedUi"}){
                    foreach(DictionaryEntry row in (IDictionary)Field(plan,name)){
                        var rec=row.Value;
                        var ck=(byte[])Field(rec,"CKey");var ek=(byte[])Field(rec,"EKey");
                        var blob=(byte[])rec.GetType().GetProperty("Blob").GetValue(rec,null);
                        var bytes=(byte[])decoder.Invoke(null,new object[]{blob,ek,ck});
                        Console.WriteLine(row.Key+" "+Hex(sha.ComputeHash(bytes))+" "+Hex(ck)+" "+Hex(ek));
                    }
                }
            }
            return 0;
        }catch(Exception ex){Console.WriteLine(ex.GetBaseException().Message+" "+ex.GetBaseException().StackTrace);return 1;}
    }
}
