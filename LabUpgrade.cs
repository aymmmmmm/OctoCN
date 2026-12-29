using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;

internal sealed partial class Installer {
    static Dictionary<string,string> Snapshot560(string root) {
        return Directory.GetFiles(Path.Combine(root,"Data/data")).Concat(new[]{Path.Combine(root,Build)})
            .Concat(File.Exists(Path.Combine(root,Store,"active.txt"))?new[]{Path.Combine(root,Store,"active.txt")}:new string[0])
            .ToDictionary(k=>k,CascHash.Sha256File);
    }
    static void Match560(string root,Dictionary<string,string> expected){
        var actual=Snapshot560(root);
        Need(actual.Count==expected.Count && expected.All(kv=>actual.ContainsKey(kv.Key) && actual[kv.Key]==kv.Value),"metadata changed");
    }
    static Installer Start560(string root,Action<int,string> status=null){
        return new Installer(root,Path.GetFullPath("fixture.pkg"),status){TextOnly=true,AllowNoDonor=true};
    }
    static void Step(string root,string op){
        if(op=="legacy")UpgradeFixture.Make(root,1);
        var app=Start560(root);
        if(op=="legacy"){
            File.WriteAllLines("before.txt",Snapshot560(root).Select(p=>p.Key+"|"+p.Value));
            Need(app.EntryForWindow(true)==EntryMode.Fresh,"expected fresh");
            app.Run("smart");app.VerifyLive();
            Need(app.LoadPlan().Release.StartsWith("5.5.13/"),"legacy version");
            Console.WriteLine("installed "+app.LoadPlan().Release);
        }else if(op=="broken"){
            Need(app.EntryForWindow(true)==EntryMode.Upgrade,"expected upgrade");
            var before=Snapshot560(root);
            bool injected=false,stopped=false;
            app=Start560(root,(n,s)=>{if(!injected && n==88){injected=true;throw new IOException("test interrupted index 4");}});
            try{app.Run("smart");}
            catch(InvalidOperationException ex){stopped=true;Console.WriteLine(ex.Message);}
            Need(injected && stopped,"fault not injected");
            Match560(root,before);var old=Start560(root);old.VerifyLive();
            Need(old.LoadPlan().Release.StartsWith("5.5.13/") && !old.HasPending && !old.HasSwitch,"old state");
            Console.WriteLine("verified original R3 transaction after interruption");
        }else if(op=="inspect"){
            Need(app.EntryForWindow(true)==EntryMode.Active,"R3 should still be active");
            app.VerifyLive();Console.WriteLine("R3 independently verified after rollback");
        }else if(op=="upgrade"){
            Need(app.EntryForWindow(true)==EntryMode.Upgrade,"expected upgrade");
            app.Run("smart");app=Start560(root);
            Need(app.EntryForWindow(true)==EntryMode.Active,"new state");app.VerifyLive();
            Need(app.LoadPlan().Release.StartsWith("5.6.2/enUS/enUS/enUS/"),"new version");
            Console.WriteLine("upgraded "+app.LoadPlan().Release);
        }else if(op=="future"){
            var before=Snapshot560(root);
            bool refused=false;
            try{var mode=app.EntryForWindow(true);refused=mode==EntryMode.Mixed;Console.WriteLine("older reader detected "+mode);}
            catch(Exception ex){refused=true;Console.WriteLine(ex.Message);}
            Need(refused,"R3 did not distinguish a newer journal");
            Match560(root,before);
        }else if(op=="restore"){
            app.Run("restore");
            Match560(root,File.ReadAllLines("before.txt").Select(x=>x.Split('|')).ToDictionary(x=>x[0],x=>x[1]));
            Need(!app.Installed && !app.HasPending && !app.HasSwitch,"restore unfinished");
            Console.WriteLine("exact original files after upgrade + restore");
        }else throw new ArgumentException("op");
    }
    public static void Main(string[] args){
        Console.OutputEncoding=new UTF8Encoding(false);
        try{
            Need(File.Exists(".owner") && Path.GetFileName(Environment.CurrentDirectory)=="Octo56-audit-"+File.ReadAllText(".owner"),"owner");
            Step(Path.GetFullPath("synthetic"),args[0]);
        }catch(Exception ex){Console.WriteLine(ex);Environment.ExitCode=1;}
    }
}
