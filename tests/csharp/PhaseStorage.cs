using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;

// Only operate on a new synthetic client. No sparse write switch in the product.
internal static class PhaseStorage {
    public static void Run(string root){
        SyntheticPhase.Assert(!Directory.EnumerateFileSystemEntries(root).Any(),"empty fixture");
        Installer.SparseCycle(SyntheticPhase.Make(root,0,true));
    }
}

internal sealed partial class Installer {
    static void MustReject(Action run,string reason){
        try{run();}catch(InvalidDataException){return;}catch(InvalidOperationException){return;}
        throw new Exception("accepted "+reason);
    }
    void SparseFaults(byte[][] idx){
        Func<int,string> path=n=>P(VolPath(n));
        int last;
        Action read=()=>VolumeLayout.ProbeOriginal(idx,path,out last);
        var full=File.ReadAllBytes(path(98));
        File.Move(path(98),path(98)+".missing");
        MustReject(read,"missing physical volume");
        File.Move(path(98)+".missing",path(98));
        foreach(int size in new[]{479,full.Length-1}){
            File.WriteAllBytes(path(98),full.Take(size).ToArray());MustReject(read,"truncated");
        }
        var damaged=(byte[])full.Clone();damaged[4*30]^=1;
        File.WriteAllBytes(path(98),damaged);MustReject(read,"broken physical marker in absent slot");
        File.WriteAllBytes(path(98),full);
        var saved=(byte[][])idx.Clone();
        foreach(int vol in new[]{0,44,90}){
            int slot=7;
            var block=idx[slot]=(byte[])saved[slot].Clone();
            int length=BitConverter.ToInt32(block,32);
            int at=Enumerable.Range(0,length/18).Select(x=>40+x*18).Single(p=>{
                long addr=0;
                for(int j=p+9;j<p+14;j++)addr=(addr<<8)|block[j];
                return addr==((long)vol<<30)+slot*30;
            });
            block[at+13]^=1;MustReject(read,"misplaced marker");block[at+13]^=1;
            Array.Copy(block,at+18,block,at,40+length-at-18);
            BitConverter.GetBytes(length-18).CopyTo(block,32);
            if(vol!=90)MustReject(read,"first or marker-only volume");
            else{
                int end;
                Need(VolumeLayout.ProbeOriginal(idx,path,out end)[vol]==(1<<slot),"independent 15/16 mask");
                MustReject(()=>VolumeLayout.Inspect(idx,path),"write with a missing slot");
            }
            idx[slot]=saved[slot];
        }
        for(int b=0;b<16;b++){
            var bytes=idx[b]=(byte[])saved[b].Clone();
            int length=BitConverter.ToInt32(bytes,32);
            for(int p=40;p<40+length;p+=18){
                long address=0;
                for(int j=p+9;j<p+14;j++)address=(address<<8)|bytes[j];
                if(address!=((98L<<30)+30*b))continue;
                if(b==0){
                    bytes[p+3]^=1;MustReject(read,"wrong marker key");bytes[p+3]^=1;
                    Array.Copy(bytes,p,bytes,40+length,18);
                    BitConverter.GetBytes(length+18).CopyTo(bytes,32);
                    MustReject(read,"duplicate marker");
                }
                Array.Copy(bytes,p+18,bytes,p,40+length-p-18);
                BitConverter.GetBytes(length-18).CopyTo(bytes,32);
                break;
            }
        }
        MustReject(read,"no markers");Array.Copy(saved,idx,16);
        var tiny=idx[5].Take(4096).ToArray();
        IndexV7.Validate(tiny,5,"read",false);
        MustReject(()=>IndexV7.Validate(tiny,5,"publish"),"write without reserve");
        tiny[36]^=1;MustReject(()=>IndexV7.Validate(tiny,5,"read",false),"invalid body");
    }

    internal static void SparseCycle(string root){
        var a=new Installer(root,null,null){transaction=Guid.NewGuid().ToString("N")};
        var plan=new TransactionPlan{SameIndex=true};
        var survey=new StringBuilder();
        a.SurveyStorage(survey);
        Need(survey.ToString().Contains("data.091–102 索引 10/16，缺槽 4,5,6,11,12,15") &&
            survey.ToString().Contains("选用 16/16，最高代 16/16") &&
            survey.ToString().Contains("未计算实际需求"),"diagnostic grouping");
        Func<int,string> original=n=>a.P(VolPath(n));
        int last;
        Dictionary<int,int> gaps;
        byte[] ck,ek;
        var raw=Encoding.UTF8.GetBytes("隔离测试的中文数据");
        var blob=BlteCodec.Encode(raw,out ck,out ek);
        using(var src=new CascStoreReader(root,false)){
            var limits=new List<string>();
            a.inspecting=true;
            Need(a.CheckBaseIndexes(src,null,true,false,limits)==null && limits.Count==1,"read only");
            a.VerifyBaseline(src);
            a.inspecting=false;
            MustReject(()=>a.CheckBaseIndexes(src,null,true),"unverified deployment");
            gaps=VolumeLayout.ProbeOriginal(src.ActiveIdxBytes,original,out last);
            Need(last==102 && gaps.Count==12 && gaps.All(g=>g.Value==0x9870),"old mask");
            a.SparseFaults(src.ActiveIdxBytes);
            foreach(string rel in src.ActiveIdxRelPaths.Concat(new[]{Build})){
                a.Atomic(a.BackupDir+rel,File.ReadAllBytes(a.P(rel)),false);
                plan.OrigFiles.Add(rel,CascHash.Sha256File(a.P(rel)));
            }
            for(int n=0;n<=last;n++)plan.Volumes.Add(VolPath(n),CascHash.Sha256File(original(n)));
            plan.BaseKey=src.BuildKey;
            // Test-only construction from the independent, known fixture template.
            var fixture=new VolumeLayout(CascHash.FromHex("d33c856b2c49ce1d9579879ed1000005"),102);
            using(var writer=new OverlayArchiveWriter(a.P(a.StageDir),fixture,src)){
                writer.Add(ek,blob);writer.Finish();
                uint[] gens;
                var indexes=OverlayArchiveWriter.BuildIndices(writer.Entries,src,a.P(a.StageDir),out gens);
                Need(indexes.Count==16 && writer.CreatedVolumeRelPaths.Single()==VolPath(103),"one new archive");
                foreach(string rel in indexes.Concat(writer.CreatedVolumeRelPaths))
                    plan.NewFiles.Add(rel,CascHash.Sha256File(a.P(a.StageDir+rel)));
            }
            foreach(string rel in new[]{Build,ConfigPath(src.BuildKey)})
                a.Atomic(a.StageDir+rel,File.ReadAllBytes(a.P(rel)),false);
            a.CheckStage(plan);
        }
        using(var saved=new CascStoreReader(a.P(a.BackupDir),false,root,true)){
            var old=VolumeLayout.ProbeOriginal(saved.ActiveIdxBytes,original,out last);
            Need(last==102 && old.OrderBy(x=>x.Key).SequenceEqual(gaps.OrderBy(x=>x.Key)),"backup profile");
            a.VerifyBaseline(saved);
        }
        using(var stage=new CascStoreReader(a.P(a.StageDir),false,root)){
            var profile=VolumeLayout.ProbeOriginal(stage.ActiveIdxBytes,
                n=>n==103?a.P(a.StageDir+VolPath(n)):original(n),out last);
            Need(last==103 && profile.OrderBy(x=>x.Key).SequenceEqual(gaps.OrderBy(x=>x.Key)),"new dense, old exact");
            a.VerifyBaseline(stage);
            IdxLocation loc;
            Need(stage.TryGetLocation(CascHash.Slice(ek,0,9),out loc) && loc.Volume==103 &&
                BlteCodec.Decode(stage.ReadBlob(loc),ek,ck).SequenceEqual(raw),"staged BLTE");
        }
        var indexesToSwitch=plan.OrigFiles.Keys.Where(IsIndex).ToArray();
        // Interruption at each bucket boundary, including a second restore.
        File.Copy(a.P(a.StageDir+VolPath(103)),original(103));
        for(int count=0;count<=16;count++){
            foreach(string rel in indexesToSwitch.Take(count))
                File.Copy(a.P(a.StageDir+rel),a.P(rel),true);
            if(count==16)using(var current=new CascStoreReader(root,false)){
                IdxLocation loc;
                Need(current.TryGetLocation(CascHash.Slice(ek,0,9),out loc) &&
                    BlteCodec.Decode(current.ReadBlob(loc),ek,ck).SequenceEqual(raw),"installed BLTE");
            }
            using(var pins=new PinnedFiles()){
                a.GuardRestoreIndexes(plan,false,pins);
                foreach(string rel in indexesToSwitch)a.PublishOriginal(rel,plan,pins);
                foreach(string rel in indexesToSwitch)a.PublishOriginal(rel,plan,pins);
                a.CheckRetainedSet(plan,pins);
            }
            Need(plan.OrigFiles.All(kv=>CascHash.Sha256File(a.P(kv.Key))==kv.Value),"rollback indexes");
        }
        a.GuardRestoreIndexes(plan);
        Need(CascHash.Sha256File(original(103))==plan.NewFiles[VolPath(103)],"owned");
        File.Delete(original(103));
        using(var restored=new CascStoreReader(root,false)){
            var old=VolumeLayout.ProbeOriginal(restored.ActiveIdxBytes,original,out last);
            Need(last==102 && old.OrderBy(x=>x.Key).SequenceEqual(gaps.OrderBy(x=>x.Key)),"restored layout");
            a.VerifyBaseline(restored);
            Need(!restored.HasPrefix(CascHash.Slice(ek,0,9)),"no residual route");
        }
        Need(plan.Volumes.All(kv=>CascHash.Sha256File(a.P(kv.Key))==kv.Value),"original archives");
        Console.WriteLine("PASS sparse 103 files, 22 indexes, 12 matching gaps, new 16/16, BLTE readback, 0..16 rollback twice");
    }
}
