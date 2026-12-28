using System;
using System.IO;
using System.Text;

internal sealed partial class Installer {
    sealed class Mock : PlayHost {
        internal int Calls,Checks;
        internal string Reason,Folder;
        internal override void Open(string program,string work){
            Need(program==Path.Combine(Folder,"OctoLauncher.exe") && work==Folder,"official only");
            Calls++;
            if(Reason=="fail")throw new System.ComponentModel.Win32Exception();
            Pid=31;
        }
        internal override bool Trusted(string program,string digest,PinnedFiles pins){
            Checks++;
            Need(program==Path.Combine(Folder,"OctoLauncher.exe") && digest==LauncherDigest,"unexpected");
            if(Reason=="denied")throw new UnauthorizedAccessException();
            return Reason!="missing" && Reason!="unknown";
        }
        internal override bool Resident(string program){return Reason=="running";}
        internal override string Desktop(){throw new Exception("desktop");}
        internal override void Link(string f,string p,string r){throw new Exception("link");}
    }
    public static int Main(){
        try{
            var cwd=Environment.CurrentDirectory;
            Need(new DirectoryInfo(cwd).Name=="Octo56-audit-"+File.ReadAllText(".owner"),"scratch");
            var root=Directory.CreateDirectory("fake client").FullName;
            var app=new Installer(root,null,null);
            var settings=app.P("_forever_/WTF/Config.wtf");
            Directory.CreateDirectory(Path.GetDirectoryName(settings));
            File.WriteAllText(settings,"SET textLocale \"enUS\"\r\nSET audioLocale \"enUS\"\r\n");
            var initial=CascHash.Sha256File(settings);
            foreach(var scenario in new[]{"ok","running","missing","unknown","denied","fail","pending"}){
                if(scenario=="pending"){
                    Directory.CreateDirectory(Path.GetDirectoryName(app.P(app.Pending)));
                    File.WriteAllText(app.P(app.Pending),"fixture");
                }
                var host=new Mock{Reason=scenario,Folder=root};
                app.PlaySelected(host);
                Need(app.Started==(scenario=="ok"),"dispatch");
                Need(app.CanOfferAssistant==(scenario=="ok" || scenario=="running"),"assistant remains optional");
                Need(host.Calls==((scenario=="ok" || scenario=="fail")?1:0),"no double launch");
                Need(host.Checks==((scenario=="running" || scenario=="pending")?0:1),"official verification");
                Need(CascHash.Sha256File(settings)==initial,"leave default settings alone");
                Need(!Directory.Exists(Path.Combine(root,"OctoCN","ForeverLogin")),"no store near client");
                Console.WriteLine("PASS official handoff "+scenario);
            }
            return 0;
        }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
    }
}
