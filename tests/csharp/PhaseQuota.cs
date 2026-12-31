using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;

internal static class PhaseQuota {
    static CascRecord Row(int bucket,int id,int size=128){
        var key=new byte[16];
        key[0]=(byte)bucket;key[1]=key[2]=(byte)id;
        SyntheticPhase.Assert(CascHash.Bucket(key)==bucket,"fixture bucket");
        return new CascRecord{EKey=key,cachedBlobSize=size};
    }

    // Alter only the in-memory size hint. The official on-disk fixtures stay intact.
    static void Slots(CascStoreReader store,int bucket,int count){
        var b=store.ActiveIdxBytes[bucket];
        int n=18*(Kmt.Slots(b.Length,0)-count);
        SyntheticPhase.Assert(n>=0 && Kmt.Slots(b.Length,n)==count,"fixture slots");
        BitConverter.GetBytes(n).CopyTo(b,32);
    }

    public static void Run(string root){
        var path=SyntheticPhase.Make(Path.Combine(root,"base"),1);
        var layout=new VolumeLayout(File.ReadAllBytes(Path.Combine(path,"Data/data/data.000")),95);
        using(var store=new CascStoreReader(path,false)){
            var empty=new CascRecord[0];
            var large=Row(4,17,620<<20);
            var a=Row(5,1);var b=Row(5,2);
            var other=Row(7,1);
            var keep=new HashSet<int>{100};
            string detail;
            var live=new CascRecord{EKey=CascHash.FromHex(store.BuildConfig["root"].Split(' ')[1]),cachedBlobSize=1};
            Slots(store,5,1);
            var q=new Installer.TextureQuota(store,empty,0,5,keep);
            SyntheticPhase.Assert(!q.Allow(a.EKey,1) && q.Allow(other.EKey,2),"optional budget isolated by bucket");
            SyntheticPhase.Assert(q.Allow(b.EKey,100) && q.Allow(a.EKey,3,false),"required art passes estimates");
            SyntheticPhase.Assert(q.Fits(new[]{other,other,live},out detail),"one tag, original reused");
            SyntheticPhase.Assert(!q.Fits(new[]{other,b},out detail) && detail.Contains("05") && detail.Contains("2"),"tight bucket overflow");
            SyntheticPhase.Assert(!q.Fits(new[]{large,Row(6,2,480<<20)},out detail),"second volume needs a tag in every bucket");
            Slots(store,5,2);
            SyntheticPhase.Assert(q.Fits(new[]{large,Row(6,2,480<<20)},out detail),"exact two-tag budget");
            SyntheticPhase.Assert(q.Fits(new[]{b,b,live},out detail),"same key charged once");
            SyntheticPhase.Assert(!q.Fits(new[]{a,b},out detail),"two manifest keys land together");

            // Replay only the candidate decision. Both passes see the same pinned base.
            var trimmed=new Installer.TextureQuota(store,empty,0,5,keep,true);
            SyntheticPhase.Assert(q.CanTrim && !trimmed.Allow(other.EKey,2) && !trimmed.CanTrim,"only one trim pass");
            SyntheticPhase.Assert(trimmed.Allow(a.EKey,100) && trimmed.Allow(b.EKey,3,false),"protected and required survive retry");
            SyntheticPhase.Assert(trimmed.Fits(new[]{a},out detail) && !trimmed.Fits(new[]{a,b},out detail),"overfull core still stops");
            Slots(store,5,45);Slots(store,12,48);
            var tight=Enumerable.Range(1,44).Select(i=>Row(5,i)).Concat(Enumerable.Range(1,47).Select(i=>Row(12,i))).ToArray();
            SyntheticPhase.Assert(q.Fits(tight,out detail) && q.Counts.Contains("05 45/45") &&
                q.Counts.Contains("0c 48/48"),"player profile exact fit");
            SyntheticPhase.Assert(!q.Fits(tight.Concat(new[]{Row(12,48)}),out detail) && detail.Contains("0c"),"player profile 0c overflow");
            SyntheticPhase.Assert(!q.Fits(tight.Concat(new[]{Row(5,45)}),out detail) && detail.Contains("05"),"player profile 05 overflow");
        }

        bool stopped=false;
        try{OverlayArchiveWriter.StartsVolume(0,(1<<30)-509);}catch(InvalidDataException){stopped=true;}
        SyntheticPhase.Assert(stopped && OverlayArchiveWriter.StartsVolume(0,(1<<30)-510),"max record after 480+30 bytes");
        using(var writer=new OverlayArchiveWriter(Path.Combine(root,"conflict"),layout)){
            stopped=false;
            try{writer.Add(layout.Key(96,3),new byte[]{1});}catch(InvalidDataException){stopped=true;}
            SyntheticPhase.Assert(stopped && writer.Entries.Count==16 && writer.Entries.Values.All(x=>x.Item3==30),"new tag collision");
        }
        Installer.TestPhaseArt(path);
        Console.WriteLine("PhaseQuota PASS");
    }
}

internal sealed partial class Installer {
    internal static void TestPhaseArt(string root){
        var app=new Installer(root,null,null);
        var plan=new TransactionPlan();
        string zh="RESOURCE|texture|201|zh",en="RESOURCE|texture|202|en";
        plan.Checks.Add(zh);plan.EnglishChecks.Add(en);
        app.replacement=new Replacement{Healthy=true,Prior=plan};
        app.PreserveArt(plan.Checks,true);
        app.PreserveArt(plan.EnglishChecks);
        bool blocked=false;
        try{app.PreserveArt(plan.EnglishChecks,true);}catch(InvalidOperationException){blocked=true;}
        SyntheticPhase.Assert(blocked,"prior zhCN art cannot be lost");
        app.TextOnly=true;
        app.PreserveArt(new List<string>(),true);
        app.artUnavailable=true;
        blocked=false;
        try{app.PreserveArt(new List<string>());}catch(InvalidOperationException){blocked=true;}
        SyntheticPhase.Assert(blocked,"unavailable source is not consent");
    }
}
