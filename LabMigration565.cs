using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Diagnostics;

internal sealed partial class Installer {
    // A test entry point shared between the historical and current source trees.
    // Its input package is data only. The desktop and process backend is absent.
    public static int Main(string[] args){
        try{
            Console.OutputEncoding=new UTF8Encoding(false);
            var timer=Stopwatch.StartNew();
            var root=args[0];
            var op=args[1];
            string pkg=Path.GetFullPath("input.pkg");
            var a=new Installer(root,pkg,(n,message)=>{
                if(n==5 || n==39 || n==46 || n==52 || n==66 || n==83 || n==86 || n==93 || n==100)
                    Console.WriteLine("{0} {1} {2} {3}",op,timer.ElapsedMilliseconds,n,message);
            });
            a.AssertLabFixture();
            Need(File.Exists(".owner") && IsSetup(pkg),"sandbox");
            if(op=="restore"){
                if(a.Installed || a.HasSwitch || a.HasPending)a.Run("restore");
                a.ForgetEntry(a.P(PlayFile),ProgramReceipt);
                Need(!a.Installed && !a.HasSwitch && !a.HasPending && !File.Exists(a.P(PlayFile)),"rollback");
                Console.WriteLine("restored "+timer.ElapsedMilliseconds);
                return 0;
            }
            bool old=op=="564";
            Need(old || op=="565","test mode");
            a.Donor=Path.Combine(Directory.GetParent(root).FullName,"donor");
            a.FollowInstalled=true;
            var state=a.EntryForWindow(true);
            Console.WriteLine(op+" detected "+state);
            Need(state==(old?EntryMode.Fresh:EntryMode.Upgrade),"expected upgrade classification");
            if(!old){
                Need(a.DualSelected && a.MissingEntry(),"old entry or language");
                Need(a.OwnedEntry(a.P(PlayFile),ProgramReceipt),"missing receipt");
            }
            a.ChooseAutomatically(state,true);
            a.Run("smart");
            a.InstallProgram();
            Need(!a.MissingEntry(),"stub");
            long installed=timer.ElapsedMilliseconds;
            var b=new Installer(root,pkg,null){FollowInstalled=true};
            Need(b.EntryForWindow(true)==EntryMode.Active && b.DualSelected,"new state");
            b.VerifyLive();
            var p=b.LoadPlan();
            Need(p.Release.StartsWith(old?"5.6.4/":"5.6.5/") && p.AliasCount==90430 &&
                p.EnglishChecks.Count==(old?13475:13479) && p.Checks.Count==(old?14013:14017),"migration coverage");
            File.Copy(b.P(b.PlanRel),"result.txt");
            Console.WriteLine(op+" installed="+installed+" verified="+timer.ElapsedMilliseconds+" "+CascHash.Sha256File(b.P(PlayFile)));
            return 0;
        }catch(Exception ex){Console.WriteLine(ex);return 1;}
    }
}
