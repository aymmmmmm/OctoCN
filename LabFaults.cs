using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Collections.Generic;
internal sealed partial class Installer {
    static int done;
    static void CheckOne(bool ok,string tag){Need(ok,tag);done++;}
    static void DenyOne(Action a,string tag){
        try{a();}
        catch(InvalidDataException){done++;return;}
        catch(InvalidOperationException){done++;return;}
        throw new Exception("expected failure "+tag);
    }
    static void SealedRecords(){
        var data=NativePayloadData.Parse(File.ReadAllBytes("payload.bin"));
        var opaque=data.Db2Tables.Where(t=>OpaqueRecords.ContainsKey(t.Fid)).ToList();
        CheckOne(opaque.Count==8,"opaque count");
        foreach(var t in opaque){
            var bytes=(byte[])t.DonorBlob.Clone();
            var ck=CascHash.Hex(t.DonorZhCKey);
            var ek=CascHash.Hex(t.DonorZhEKey);
            int id=t.Fid,n=t.DonorRawSize;
            VerifyOpaque(id,ck,ek,n,bytes);
            DenyOne(()=>VerifyOpaque(id,new string('a',32),ek,n,bytes),"content");
            DenyOne(()=>VerifyOpaque(id,ck,new string('a',32),n,bytes),"encoding");
            DenyOne(()=>VerifyOpaque(id,ck,ek,n+1,bytes),"raw length");
            DenyOne(()=>VerifyOpaque(0,ck,ek,n,bytes),"unknown id");
            bytes[bytes.Length/2]^=1;
            DenyOne(()=>VerifyOpaque(id,ck,ek,n,bytes),"stored bytes");
            DenyOne(()=>OriginalChineseTable(new DynamicMergePlan(),t,t.DonorZhCKey,
                    new Dictionary<int,int>(),true),"missing recipe");
        }
        Console.WriteLine("8 original records accepted, 48 mismatches rejected");
    }
    static void Sidecars(string root){
        Directory.CreateDirectory(Path.Combine(root,"_forever_"));
        File.WriteAllText(Path.Combine(root,".octo-forever"),"fixture");
        File.WriteAllText(Path.Combine(root,"_forever_/Wow.exe"),"fixture");
        var app=new Installer(root,Path.GetFullPath("fixture.pkg"),null){transaction=Guid.NewGuid().ToString("N")};
        app.EnableNativeLab();
        Directory.CreateDirectory(app.P(app.BackupDir));
        var plan=new TransactionPlan{AliasCount=1,AliasHash=new string('0',64)};
        string file=app.P(app.BackupDir+AliasFile);
        var projection=new Projection();
        projection.Files.Add(12,new NativeAlias{Id=12,Key=new byte[16],EKey=new byte[16],Digest=new byte[32],
            Spec="b:{*=z}",Kind="SKIN",Raw=100,Stored=150,Custom=true});
        var lines=new List<string>();
        var blank=new byte[0];
        Action verify=()=>app.VerifyAliases(null,blank,blank,plan);
        DenyOne(verify,"missing");
        app.SaveAliases(projection,lines);
        var original=File.ReadAllBytes(file);
        var proof=lines.Single().Split('|');
        CheckOne(proof[0]=="ALIAS" && proof[1]=="1" && proof[2]==CascHash.Sha256Hex(original),"recorded digest");
        DenyOne(verify,"wrong proof");
        plan.AliasHash=proof[2];
        File.WriteAllBytes(file,original.Take(original.Length-1).ToArray());
        DenyOne(verify,"truncated");
        File.WriteAllBytes(file,original);
        plan.AliasCount=2;
        DenyOne(verify,"count");
        plan.AliasCount=1;
        foreach(int offset in new[]{0,4,8,76,80}){
            var bytes=(byte[])original.Clone();
            BitConverter.GetBytes(0).CopyTo(bytes,offset);
            File.WriteAllBytes(file,bytes);
            plan.AliasHash=CascHash.Sha256Hex(bytes);
            DenyOne(verify,"format "+offset);
        }
        var more=original.Concat(new byte[2]).ToArray();
        File.WriteAllBytes(file,more);
        plan.AliasHash=CascHash.Sha256Hex(more);
        DenyOne(verify,"extra");
        Console.WriteLine("10 damaged or absent alias cases rejected");
    }
    static byte[] Key(int id){return Enumerable.Range(0,16).Select(i=>(byte)(i*3+id)).ToArray();}
    static byte[] Fake(int stage){
        using(var stream=new MemoryStream())
        using(var w=new BinaryWriter(stream)){
            w.Write(Encoding.ASCII.GetBytes("TSFM"));w.Write(24);w.Write(2);w.Write(7);w.Write(5);w.Write(0);
            Action<uint,uint,byte,int[]> group=(mask,flag,kind,ids)=>{
                w.Write(ids.Length);w.Write(mask);w.Write(0u);w.Write(flag);w.Write(kind);
                int prev=-1;
                foreach(int id in ids){w.Write(id-prev-1);prev=id;}
                foreach(int id in ids)w.Write(Key(id));
                if((flag&0x10000000u)==0)foreach(int id in ids)w.Write((long)id*1783);
            };
            group(2,0x12000000,9,new[]{11000000+stage,14000003+stage});
            group(0x42,0x2000000,16,new[]{7,9,16});
            group(0x40,0x4000000,3,new[]{29,999+stage});
            return stream.ToArray();
        }
    }
    static void Phased(){
        foreach(int k in new[]{0,101,202}){
            byte[] raw=Fake(k);
            var e=RootBuilder.Slots(raw,LanguageBranch.English);var z=RootBuilder.Slots(raw,LanguageBranch.Chinese);
            var changes=new Dictionary<int,byte[]>{{7,Key(100)},{16,Key(112)},{29,Key(231)},
                {11000000+k,Key(11000000+k)},{14000003+k,Key(14000003+k)}};
            byte[] b=RootBuilder.Native(raw,e,z,changes);
            var next=BranchKeys(b,null,LanguageBranch.Chinese);
            var en=EnglishKeys(b,null);
            CheckOne(e.Count==5 && z.Count==5 && next.Count==7 && en.Count==5,"mapping");
            CheckOne(en.All(kv=>kv.Value.SequenceEqual(Key(kv.Key))),"preserve enUS");
            CheckOne(changes.All(kv=>kv.Value.SequenceEqual(next[kv.Key])),"target");
            CheckOne(next[9].SequenceEqual(Key(9)) && next[999+k].SequenceEqual(Key(999+k)),"other ids");
            var s=RootBuilder.Slots(b,LanguageBranch.Chinese);
            CheckOne(s[9].Mask(b)==0x42 && s[16].Mask(b)==0x40 && s[11000000+k].Flag(b)==9,"flags");
            CheckOne(s[7].Hash(b).SequenceEqual(z[7].Hash(raw)) && s[14000003+k].Name==0,"name hashes");
            CheckOne(!s.ContainsKey(11000000+(k==0?101:0)),"no stale mapping");
        }
        Console.WriteLine("3 synthetic phases, shared records split, names and model references preserved");
    }
    public static void Main(string[] args){
        try{
            Console.OutputEncoding=new UTF8Encoding(false);
            Need(File.Exists(".owner") && Path.GetFileName(Environment.CurrentDirectory)=="Octo56-audit-"+File.ReadAllText(".owner"),"isolation");
            SealedRecords();Sidecars(Path.GetFullPath("alias"));Phased();Console.WriteLine("PASS "+done);
        }catch(Exception e){Console.WriteLine(e.Message+" "+e.StackTrace);Environment.ExitCode=1;}
    }
}
