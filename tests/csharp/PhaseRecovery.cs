using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;

internal static class PhaseRecovery {
    internal static void Run(string root){
        Installer.TestRecoveryScope(SyntheticPhase.Make(root,1));
    }
}

internal sealed partial class Installer {
    internal static void TestRecoveryScope(string root){
        var a=new Installer(root,null,null){transaction=Guid.NewGuid().ToString("N")};
        string patch=new string('a',32),rel="Data/data/0400000004.idx";
        var lines=new List<string>{"SAMEINDEX|1","RELEASE|5.7.0/enUS/enUS/enUS/"+new string('c',64),
            "LOCALE|enUS|enUS|enUS","CACHE|"+new string('d',64)};
        var add=new List<string>{"PATCHKEY|"+patch};
        using(var src=new CascStoreReader(root)){
            lines.Add("BASEKEY|"+src.BuildKey);
            foreach(string path in src.ActiveIdxRelPaths.Concat(new[]{Build})){
                byte[] bytes=File.ReadAllBytes(a.P(path));
                a.Atomic(a.BackupDir+path,bytes,false);
                lines.Add("ORIG|"+path+"|"+CascHash.Sha256Hex(bytes));
                if(path==Build)bytes=BuildUpdatedBuildInfo(src,patch,Reference,Reference);
                add.Add("NEW|"+path+"|"+CascHash.Sha256Hex(bytes));
            }
            for(int i=0;i<=a.Layout(src).Last;i++)
                lines.Add("VOLUME|"+VolPath(i)+"|"+CascHash.Sha256File(a.P(VolPath(i))));
            for(int i=0;i<16;i++)add.Add("NEWGEN|"+i+"|"+src.ActiveIdxGenerations[i]);
        }
        var complete=lines.Concat(add).ToArray();
        Action<IEnumerable<string>> write=rows=>File.WriteAllLines(a.P(a.PlanRel),rows,Encoding.UTF8);
        write(complete);
        var plan=a.LoadPlan(); // reused config does not require a NEW row
        foreach(var more in new[]{add.Last(),add.First(),lines.First(),"CACHE|absent",
                "NEW|"+ConfigPath(new string('b',32))+"|"+new string('a',64)}){
            write(complete.Concat(new[]{more}));MustReject(()=>a.LoadPlan(),"extra "+more);
        }
        write(complete.Take(complete.Length-1));MustReject(()=>a.LoadPlan(),"missing bucket");
        write(complete.Take(complete.Length-1).Concat(new[]{"NEWGEN|15|99"}));
        MustReject(()=>a.LoadPlan(),"generation mismatch");
        write(complete);
        a.VerifyBackupFiles(plan);
        Need(a.recoveryNote.Contains("shmem"),"missing cache note");
        a.Atomic(a.BackupDir+Mem,new byte[4],false);
        a.VerifyBackupFiles(plan);
        using(var b=new CascStoreReader(a.P(a.BackupDir),false,root,true))
            Need(b.ActiveIdxRelPaths.All(plan.OrigFiles.ContainsKey),"backup selection");
        plan.SameIndex=false;MustReject(()=>a.VerifyBackupFiles(plan),"legacy cache");
        plan.SameIndex=true;
        string other=a.P(a.BackupDir+"Data/data/0400000001.idx");
        File.Copy(a.P(rel),other);MustReject(()=>a.VerifyBackupFiles(plan),"mixed generations");
        File.Delete(other);
        a.Atomic(Mem,new byte[4],false);
        MustReject(()=>a.CheckCache(plan.NewGens),"invalid live cache");
        File.Delete(a.P(Mem));
        Console.WriteLine("OK short/full plan, duplicate keys, missing/wrong generation, config ownership and shmem scope");

        a.ReserveStage();
        a.Atomic(a.StageDir+rel,new byte[9],false);
        string foreign=a.P(a.StageDir+VolPath(81));
        File.WriteAllText(foreign,"foreign");
        string owned="Data/data/0100000004.idx";
        a.Atomic(a.StageDir+owned,File.ReadAllBytes(a.P(owned)),false);
        a.ClearStage(plan.NewFiles);
        Need(File.ReadAllText(foreign)=="foreign" && File.Exists(a.P(a.StageDir+rel)) &&
            !File.Exists(a.P(a.StageDir+owned)),"unowned staged file");
        write(lines);
        File.Delete(a.P(a.BackupDir+rel));
        a.SaveState("extracting");
        byte[] original=File.ReadAllBytes(a.P(rel));
        File.WriteAllBytes(a.P(rel),new byte[5]);
        MustReject(a.Restore,"changed live index");Need(a.Installed,"journal lost");
        File.WriteAllBytes(a.P(rel),original);
        a.SaveState("installing");MustReject(a.Restore,"missing rollback input");
        File.WriteAllText(a.P(a.Journal),a.transaction+"\nextracting\n",Encoding.ASCII);
        a.Restore();
        Need(!a.Installed && File.ReadAllText(foreign)=="foreign" && File.Exists(a.P(a.StageDir+rel)) &&
            File.ReadAllBytes(a.P(rel)).SequenceEqual(original),"draft withdrawal");
        Console.WriteLine("OK staged digest match only, preserve unknown and changed files, uncommitted withdrawal only");
    }
}
