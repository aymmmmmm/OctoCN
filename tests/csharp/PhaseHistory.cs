using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

internal static class PhaseHistory {
    public static void Run(string root) {
        SyntheticPhase.Assert(Directory.Exists(root) && !Directory.EnumerateFileSystemEntries(root).Any(),"empty history fixture");
        Installer.PhaseHistoryCases(root);
    }
}

internal sealed partial class Installer {
    static void HistoryReject(Action action,string name) {
        try{action();}
        catch(InvalidOperationException){return;}
        catch(InvalidDataException){return;}
        throw new Exception("expected rejection: "+name);
    }
    internal static void PhaseHistoryCases(string root){
        var a=new Installer(SyntheticPhase.Make(Path.Combine(root,"history"),1),null,null){
            transaction=Guid.NewGuid().ToString("N")
        };
        string active="Data/data/0400000004.idx",prior="Data/data/0400000003.idx",later="Data/data/0400000002.idx";
        string live=a.P(active),old=a.P(prior),more=a.P(later);
        byte[] rows=File.ReadAllBytes(live);
        var small=rows.Take(4096).ToArray();
        SyntheticPhase.Assert(Kmt.Slots(small.Length,BitConverter.ToInt32(small,32))==0,"fixture slots");
        File.WriteAllBytes(old,small);
        var plan=new TransactionPlan{SameIndex=true,PatchKey=new string('a',32)};
        using(var baseStore=new CascStoreReader(a.Root,false)){
            plan.BaseKey=baseStore.BuildKey;
            foreach(string rel in baseStore.ActiveIdxRelPaths.Concat(new[]{Build})){
                a.Atomic(a.BackupDir+rel,File.ReadAllBytes(a.P(rel)),false);
                plan.OrigFiles.Add(rel,CascHash.Sha256File(a.P(rel)));
            }
            for(int i=0;i<=a.Layout(baseStore).Last;i++)plan.Volumes.Add(VolPath(i),CascHash.Sha256File(a.P(VolPath(i))));
        }
        string extra=VolPath(96),extraFile=a.P(extra);
        byte[] detached=Enumerable.Repeat((byte)51,702).ToArray();
        File.WriteAllBytes(extraFile,detached);
        plan.NewFiles.Add(extra,CascHash.Sha256Hex(detached));
        var lines=plan.OrigFiles.Select(k=>"ORIG|"+k.Key+"|"+k.Value).Concat(new[]{"NEW|"+extra+"|"+plan.NewFiles[extra]});
        File.WriteAllLines(a.P(a.PlanRel),lines);

        a.GuardRestoreIndexes(plan,true);
        using(var pins=new PinnedFiles()){
            a.GuardRestoreIndexes(plan,false,pins);
            a.CheckRetainedSet(plan,pins);
            File.WriteAllBytes(more,small);
            HistoryReject(()=>a.CheckRetainedSet(plan,pins),"new generation between moves");
            File.Delete(more);
        }
        var u=new UpgradeState{OldDir=a.BackupDir};
        u.Retired.Add(extra,plan.NewFiles[extra]);
        var pending=new List<int>{96};
        a.RequireRetirable(pending,u);
        byte[] changed=(byte[])small.Clone();
        changed[36]^=1;
        File.WriteAllBytes(old,changed);
        HistoryReject(()=>a.GuardRestoreIndexes(plan,true),"bad body checksum");
        HistoryReject(()=>a.QuarantineDetached(),"bad body checksum during quarantine");
        changed=(byte[])small.Clone();
        changed[changed.Length-1]=1;
        File.WriteAllBytes(old,changed);
        HistoryReject(()=>a.RequireRetirable(pending,u),"unseen dynamic row");
        HistoryReject(()=>a.QuarantineDetached(),"low tail during residual cleanup");
        HistoryReject(()=>a.Retire(u),"low tail during retirement");
        SyntheticPhase.Assert(File.ReadAllBytes(extraFile).SequenceEqual(detached),"quarantine moved unknown data");
        File.WriteAllBytes(old,small);
        File.WriteAllBytes(live,small);
        using(var current=new CascStoreReader(a.Root,false)){
            HistoryReject(()=>a.CheckBaseIndexes(current,null,true),"no append space");
        }
        File.WriteAllBytes(live,rows);
        using(var current=new CascStoreReader(a.Root,false)){
            HistoryReject(()=>a.CheckBaseIndexes(current,null,true),"extra volume");
            SyntheticPhase.Assert(a.NeedsRestore,"residual recovery available");
        }
        File.WriteAllBytes(live,small);
        SyntheticPhase.Assert(a.QuarantineDetached() && !File.Exists(extraFile),"cleanup without append reserve");
        a.inspecting=true;
        using(var current=new CascStoreReader(a.Root,false)){
            var limits=new List<string>();
            SyntheticPhase.Assert(a.CheckBaseIndexes(current,null,true,false,limits)==null &&
                limits.Any(x=>x.Contains("04")),"inspect non-writable index without authorizing writes");
        }
        a.inspecting=false;
        File.WriteAllBytes(live,rows);
        Console.WriteLine("OK inactive checksums, tails, set change, retained image, recovery without append reserve");

        // Cache-only reconciliation never moves archives or requires writable older indexes.
        byte[] mem=new byte[336];
        mem[0]=5;
        Encoding.ASCII.GetBytes(@"Z:\OctoCN-foreign-fixture").CopyTo(mem,8);
        for(int i=0;i<16;i++)mem[272+4*i]=4;
        File.WriteAllBytes(a.P(Mem),mem);
        File.WriteAllBytes(old,changed);
        string newer=a.P("Data/data/0400000005.idx");
        File.WriteAllBytes(newer,rows);
        HistoryReject(()=>a.QuarantineDetached(),"removing cache would select later bucket");
        SyntheticPhase.Assert(File.ReadAllBytes(a.P(Mem)).SequenceEqual(mem),"premature cache movement");
        File.Delete(newer);
        SyntheticPhase.Assert(a.QuarantineDetached() && !File.Exists(a.P(Mem)) &&
            File.ReadAllBytes(old).SequenceEqual(changed),"cache-only cleanup leaves unrelated tail untouched");
        File.WriteAllBytes(old,small);
        Console.WriteLine("OK cache-only cleanup, higher generation refusal and preserved low tail");

        string info=a.P(Build);
        string original=File.ReadAllText(info),official=original.Replace("11.0.7.99999","11.0.8.99999");
        File.WriteAllText(info,original.Replace("\n","\r\n"));
        SyntheticPhase.Assert(a.LiveOwner(plan)==BuildOwner.Original,"equivalent header");
        File.WriteAllText(info,official.Replace(plan.BaseKey,plan.PatchKey));
        SyntheticPhase.Assert(a.LiveOwner(plan)==BuildOwner.Conflict,"patched key with foreign metadata");
        File.WriteAllText(info,official+official.Split('\n')[1]+"\n");
        SyntheticPhase.Assert(a.LiveOwner(plan)==BuildOwner.Conflict,"multiple active lines");
        File.WriteAllText(info,official);
        SyntheticPhase.Assert(a.LiveOwner(plan)==BuildOwner.Updated,"same key maintenance");
        a.InspectUpdatedBase(plan,true);
        File.WriteAllBytes(live,small);
        SyntheticPhase.Assert(a.LiveOwner(plan)==BuildOwner.Conflict,"same key with repacked index");
        HistoryReject(()=>a.InspectUpdatedBase(plan,true),"repacked index");
        File.WriteAllBytes(live,rows);
        File.WriteAllText(info,official.Replace("wow|","other|"));
        HistoryReject(()=>a.InspectUpdatedBase(plan,true),"wrong product");
        File.WriteAllText(info,official);
        string v0=a.P(VolPath(0));
        var v0bytes=File.ReadAllBytes(v0);
        using(var f=File.Open(v0,FileMode.Append))f.WriteByte(1);
        HistoryReject(()=>a.InspectUpdatedBase(plan,true),"original volume modified");
        File.WriteAllBytes(v0,v0bytes);
        a.SaveState("extracting");a.SaveState("installed");
        a.DetachFromUpdatedBuild(plan);
        SyntheticPhase.Assert(!a.Installed && File.ReadAllText(info)==official &&
            plan.Volumes.All(kv=>CascHash.Sha256File(a.P(kv.Key))==kv.Value),"metadata or original volume was overwritten");
        Console.WriteLine("OK same-key maintenance, format, product, stale index, volume, patch ownership");

        File.WriteAllText(info,official.Replace("enUS text","zhCN text"));
        using(var missing=new CascStoreReader(a.Root,false))
            HistoryReject(()=>a.VerifyUpdatedBranch(missing),"missing Chinese TVFS");
        // Build a new official zhCN branch, keeping the installer's default enUS target.
        string next;
        using(var current=new CascStoreReader(a.Root,false)){
            byte[] top=current.ReadManifest("vfs-root");
            int pos=Encoding.ASCII.GetString(top).IndexOf(LanguageBranch.English.Path,StringComparison.Ordinal);
            SyntheticPhase.Assert(pos>0,"english fixture branch");
            Encoding.ASCII.GetBytes(LanguageBranch.Chinese.Path).CopyTo(top,pos);
            byte[] ck,ek;
            var blte=BlteCodec.Encode(top,out ck,out ek);
            var manifest=new Dictionary<string,CascRecord>{{"vfs-root",new CascRecord{
                OldCKey=CascHash.FromHex(current.BuildConfig["vfs-root"].Split(' ')[0]),
                CKey=ck,EKey=ek,RawSize=top.Length,Blob=blte}}};
            var cfg=BuildUpdatedBuildConfig(current,manifest,out next);
            a.Atomic(ConfigPath(next),cfg,false);
            using(var output=new OverlayArchiveWriter(a.Root,a.Layout(current),current)){
                output.Add(ek,blte);
                output.Finish();
                uint[] gens;
                OverlayArchiveWriter.BuildIndices(output.Entries,current,a.Root,out gens);
            }
        }
        File.WriteAllText(info,File.ReadAllText(info).Replace(plan.BaseKey,next));
        var installed=File.ReadAllBytes(info);
        a.InspectUpdatedBase(plan,true);
        using(var current=new CascStoreReader(a.Root,false)){
            a.VerifyUpdatedBranch(current);
            a.storeDir=V54;
            HistoryReject(()=>a.VerifyUpdatedBranch(current),"legacy language guard");
            a.storeDir=Store;
        }
        File.WriteAllText(info,File.ReadAllText(info).Replace("zhCN text","zhCN text zhCN speech"));
        HistoryReject(()=>a.InspectUpdatedBase(plan,true),"unknown voice");
        File.WriteAllBytes(info,installed);
        SyntheticPhase.Assert(a.LiveOwner(plan)==BuildOwner.Updated,"new official branch ownership");
        string reused=CascHash.Sha256File(extraFile);
        a.SaveState("extracting");a.SaveState("installed");
        a.DetachFromUpdatedBuild(plan);
        SyntheticPhase.Assert(!a.Installed && File.ReadAllBytes(info).SequenceEqual(installed) &&
            CascHash.Sha256File(extraFile)==reused,"official Chinese pointer or reused archive changed");
        Console.WriteLine("OK original zhCN exit independent of installation target, missing route and legacy rejection");
    }
}
