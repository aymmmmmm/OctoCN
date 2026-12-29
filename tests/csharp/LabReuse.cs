using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Diagnostics;
internal sealed partial class Installer {
    public static int Main(){
        try{
            Console.OutputEncoding=new UTF8Encoding(false);
            string root=Directory.GetCurrentDirectory();
            Need(new DirectoryInfo(root).Name=="Octo56-audit-"+File.ReadAllText(".owner"),"isolated receipt");
            Directory.CreateDirectory("_forever_");File.WriteAllText("_forever_/Wow.exe","fixture");
            File.WriteAllText(".octo-forever","fixture");
            var a=new Installer(root,null,null);
            a.AssertLabFixture();
            a.ChooseAutomatically(EntryMode.Fresh,true);
            a.transaction=new string('a',32);
            var file=a.P(a.PlanRel);
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.Copy("pair.txt",file);
            var t=Stopwatch.StartNew();
            var plan=a.LoadPlan();
            Need(plan.OutputLanguage==LanguageBranch.Chinese && plan.Release!=a.ReleaseId &&
                plan.Release.StartsWith("5.6.5/") && plan.EnglishChecks.Count==13479 &&
                plan.Checks.Count==14017 && plan.AliasCount==90430,"5.6.5 archive");
            Console.WriteLine("5.6.5 pair recognized, entries "+plan.EnglishChecks.Count+"+"+plan.Checks.Count+
                ", references "+plan.AliasCount+", elapsed "+t.ElapsedMilliseconds+"ms");
            var lines=File.ReadAllLines(file);
            File.WriteAllLines(file,lines.Where(x=>!x.StartsWith("PAIR|")));
            bool rejected=false;
            try{a.LoadPlan();}catch(InvalidOperationException){rejected=true;}
            Need(rejected,"absent seal");
            File.Copy("single.txt",file,true);
            var en=a.LoadPlan();
            Need(en.OutputLanguage==Reference && en.Release!=a.ReleaseId,"old single");
            Console.WriteLine("damaged pair rejected, single route needs upgrade");
            return 0;
        }catch(Exception e){Console.WriteLine(e);return 1;}
    }
}
