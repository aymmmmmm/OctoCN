using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Reflection;
using System.Collections.Generic;
internal static class R3Cases {
    static string root,home,pkg,active,pending,journal;
    static Installer App(Action<int,string> tick=null){
        return new Installer(root,pkg,tick){TextOnly=true,AllowNoDonor=true,ConfirmRetry=s=>true};
    }
    static string[] Snapshot(){
        return Directory.GetFiles(root+"/Data/data").Concat(new[]{root+"/.build.info",active})
            .OrderBy(p=>p).Select(p=>p+" "+(File.Exists(p)?CascHash.Sha256File(p):"-")).ToArray();
    }
    static void Upgrade(Action<int,string> cb){
        var a=App(cb);a.ChangeSource=true;a.Run("smart");
    }
    static void Rejected(Action f){
        try{f();}catch(InvalidOperationException){return;}catch(IOException){return;}
        throw new Exception("fault was ignored");
    }
    static void Check(string[] expected,EntryMode mode){
        SyntheticPhase.Assert(App().EntryForWindow(true)==mode && expected.SequenceEqual(Snapshot()) &&
            !File.Exists(journal) && !File.Exists(pending),"wrong state or data "+mode);
    }
    static string Id(string marker){return File.ReadAllLines(marker)[0];}
    static string PlanHash(string id){return CascHash.Sha256File(home+"backups/"+id+"/plan.txt");}
    static string LegacyReceipt(string old,string next,string info,bool english){
        string payload=String.Join("|","R2",old,next,PlanHash(old),PlanHash(next),info,english?"english":"rollback");
        return payload+"|"+CascHash.Sha256Hex(Encoding.ASCII.GetBytes(payload));
    }
    static void Exercise(){
        SyntheticPhase.Make(root,1);string[] en=Snapshot();
        App().Run("smart");var cn=Snapshot();
        string old=Id(active),next=null,swaps=home+"swap",hold=null;
        Rejected(()=>Upgrade((n,s)=>{
            if(n!=86 || next!=null)return;
            next=Id(pending);hold=swaps+"/"+next+"/";
            File.WriteAllText(swaps,"owned by someone else");
        }));
        SyntheticPhase.Assert(File.ReadAllText(swaps)=="owned by someone else","obstruction overwritten");
        Check(cn,EntryMode.Active);
        File.Move(swaps,home+"preserved.fixture");App().Run("inspect");
        Console.WriteLine("OK blocked swap root before publication, no journal, active Chinese unchanged");
        bool stopped=false;
        Rejected(()=>Upgrade((n,s)=>{
            if(n!=86 || !s.Contains("中文快照"))return;
            stopped=true;
            SyntheticPhase.Assert(!File.Exists(journal) && File.Exists(swaps+"/"+Id(pending)+"/prepare.txt"),"premature publication");
            throw new UnauthorizedAccessException("TEST readback denied");
        }));
        SyntheticPhase.Assert(stopped && Directory.GetFiles(swaps,"*.idx",SearchOption.AllDirectories).Length==0,"draft cleanup");
        Check(cn,EntryMode.Active);
        Console.WriteLine("OK denied snapshot readback before publication, draft reclaimed");
        string oldInfo=CascHash.Sha256File(root+"/.build.info");
        string record=LegacyReceipt(old,next,oldInfo,false);
        File.WriteAllText(journal,record,Encoding.ASCII);
        SyntheticPhase.Assert(App().EntryForWindow(true)==EntryMode.Interrupted && !Directory.Exists(hold),"R2 fixture");
        string idx=Directory.GetFiles(root+"/Data/data","*.idx")[0];
        var bytes=File.ReadAllBytes(idx);byte[] bad=(byte[])bytes.Clone();bad[9]^=1;File.WriteAllBytes(idx,bad);
        Rejected(()=>App().Run("smart"));
        SyntheticPhase.Assert(File.ReadAllText(journal)==record && File.ReadAllBytes(idx).SequenceEqual(bad),"foreign index changed");
        File.WriteAllBytes(idx,bytes);
        Console.WriteLine("OK unknown index blocks closure without modification");
        using(var locked=File.Open(journal,FileMode.Open,FileAccess.Read,FileShare.Read)){
            Rejected(()=>App().Run("smart"));
            SyntheticPhase.Assert(cn.SequenceEqual(Snapshot()) && File.Exists(journal),"premature completion");
        }
        App().Run("smart");Check(cn,EntryMode.Active);
        SyntheticPhase.Assert(!Directory.Exists(hold),"missing hold should not be recreated");
        App().Run("smart");Check(cn,EntryMode.Active);
        Console.WriteLine("OK R2 missing directory, busy receipt retained, next two checks active");
        Directory.CreateDirectory(hold);
        File.WriteAllText(hold+"done.txt","unknown");
        File.WriteAllText(journal,record,Encoding.ASCII);
        App().Run("smart");Check(cn,EntryMode.Active);
        SyntheticPhase.Assert(File.ReadAllText(hold+"done.txt")=="unknown","unknown done overwritten");
        Directory.Move(hold.TrimEnd('/'),home+"unowned.fixture");
        Console.WriteLine("OK unknown done file preserved");
        File.WriteAllText(journal,record,Encoding.ASCII);
        App().Run("restore");Check(en,EntryMode.Fresh);
        File.WriteAllText(journal,LegacyReceipt(old,next,oldInfo,true),Encoding.ASCII);
        SyntheticPhase.Assert(App().RestoringNow(),"English intent");
        App().Run("smart");Check(en,EntryMode.Fresh);
        Console.WriteLine("OK R2 explicit English and completed English with missing directory");
        App().Run("smart");
        string self=Assembly.GetExecutingAssembly().Location;
        var psi=new System.Diagnostics.ProcessStartInfo(self,"\""+root+"\" draft"){UseShellExecute=false,CreateNoWindow=true};
        using(var child=System.Diagnostics.Process.Start(psi)){child.WaitForExit();SyntheticPhase.Assert(child.ExitCode==71,"missed exit");}
        SyntheticPhase.Assert(!File.Exists(journal) && File.Exists(pending) && Directory.GetFiles(swaps,"prepare.txt",SearchOption.AllDirectories).Length==1,"unexpected journal at exit");
        // This candidate was never published. The prior live image still matches.
        File.Move(home+"backups/"+Id(pending)+"/.build.info",home+"fixture-draft.missing");
        App().Run("smart");App().Run("inspect");
        SyntheticPhase.Assert(App().EntryForWindow(true)==EntryMode.Active && !File.Exists(pending) &&
            Directory.GetFiles(swaps,"prepare.txt",SearchOption.AllDirectories).Length==0 &&
            Directory.GetFiles(swaps,"*.idx",SearchOption.AllDirectories).Length==0,"partial draft leaked");
        Console.WriteLine("OK process exit before journal publication, old Chinese recovered");
        old=Id(active);oldInfo=CascHash.Sha256File(root+"/.build.info");
        Upgrade(null);App().Run("inspect");
        next=Id(active);
        var live=Snapshot();
        File.WriteAllText(journal,LegacyReceipt(old,next,oldInfo,false),Encoding.ASCII);
        string previous=home+"backups/"+old+"/.build.info",current=home+"backups/"+next+"/.build.info";
        File.Move(previous,previous+".missing");
        File.Move(current,current+".missing");
        Rejected(()=>App().Run("smart"));
        SyntheticPhase.Assert(File.Exists(journal) && live.SequenceEqual(Snapshot()),"missing current backup");
        File.Move(current+".missing",current);
        File.WriteAllText(active,next+"\ninstalling\n",Encoding.ASCII);
        Rejected(()=>App().Run("smart"));
        SyntheticPhase.Assert(File.Exists(journal) && File.ReadAllLines(active)[1]=="installing","partial release needs prior");
        File.WriteAllText(active,next+"\ninstalled\n",Encoding.ASCII);
        App().Run("smart");Check(live,EntryMode.Active);
        SyntheticPhase.Assert(File.Exists(previous+".missing") && !File.Exists(previous),"previous evidence changed");
        Console.WriteLine("OK independently verified installation closes without obsolete backup, missing current and partial refused");
        App().Run("restore");Check(en,EntryMode.Fresh);
        Console.WriteLine("OK replace, verify and restore after recovery");
    }
    public static void Main(string[] args){
        Console.OutputEncoding=new UTF8Encoding(false);
        try{
            root=Path.GetFullPath(args[0]);pkg=Path.GetFullPath("fixture.pkg");
            SyntheticPhase.Assert(File.Exists(".owner") && root.StartsWith(Path.GetFullPath(".")+"\\",StringComparison.OrdinalIgnoreCase),"isolation");
            home=root+"/"+Installer.Store+"/";active=home+"active.txt";pending=home+"pending.txt";journal=home+"switch-r2.txt";
            if(args.Length==2 && args[1]=="draft"){
                Upgrade((n,s)=>{if(n==86 && s.Contains("中文快照"))Environment.Exit(71);});
                throw new Exception("did not exit");
            }
            SyntheticPhase.Assert(!Directory.Exists(root),"existing root");Exercise();
        }catch(Exception e){Console.WriteLine(e);Environment.ExitCode=1;}
    }
}
