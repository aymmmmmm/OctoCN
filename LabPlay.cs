using System;
using System.Text;
using System.Linq;
using System.IO;
using System.Collections.Generic;
internal sealed partial class Installer {
    // No external program can be started by this driver. The real process
    // backend is not even compiled into OFFLINE_LAB.
    sealed class TrialHost : PlayHost {
        internal string Base,Reason;
        internal int Requests,Checks;
        internal override bool Trusted(string path,string digest,PinnedFiles pins){
            Need(path==Path.Combine(Base,"OctoLauncher.exe") && digest==LauncherDigest,"unexpected trust target");
            Checks++;
            if(Reason=="denied")throw new UnauthorizedAccessException();
            return Reason!="missing" && Reason!="unknown";
        }
        internal override void Open(string program,string work){
            Need(program==Path.Combine(Base,"OctoLauncher.exe") && work==Base,"nonofficial");
            Requests++;
            if(Reason=="failed")throw new System.ComponentModel.Win32Exception();
            Pid=565;
        }
        internal override string Desktop(){return Directory.GetCurrentDirectory();}
        internal override bool Resident(string path){return Reason=="resident";}
        internal override void Link(string file,string program,string folder){
            Need(folder==Base && program==Path.Combine(Base,PlayFile) && File.Exists(program),"shortcut");
            File.WriteAllText(file,"simulated shortcut");
        }
    }
    static void LaunchAudit(string root,bool dual){
        var a=Pack(root,"enUS");
        var host=new TrialHost{Base=root};
        var state=CascHash.Sha256File(a.P(a.State));
        string wtf=a.P("_forever_/WTF"),profile=a.P("_forever_/WTF/OctoCN_Community564/zhCN.wtf"),personal=a.P(Wtf);
        Need(!Directory.Exists(wtf) && !File.Exists(Path.Combine(host.Desktop(),LaunchLink)) && !File.Exists(a.P(LinkReceipt)),"dedicated fixture");
        // Only this run's synthetic files are removed below, never a user directory.
        
        try{
            a.ManageLink(host,false);
            Need(!a.MissingEntry() && IsPlayer(a.P(PlayFile),new string[0]) &&
                IsPlayer(a.P(PlayFile),new[]{"--play",root}) && !IsPlayer(a.P(PlayFile),new[]{"--play",root+"-foreign"}),"standalone entry");
            var programHash=CascHash.Sha256File(a.P(PlayFile));
            var detached=new Installer(root,null,null);
            Need(!detached.MissingEntry(),"source moved");
            a.ManageLink(host,false);
            Need(programHash==CascHash.Sha256File(a.P(PlayFile)),"idempotent program");
            Need(File.Exists(Path.Combine(host.Desktop(),LaunchLink)),"entry written");
            a.ManageLink(host,true);
            Need(!File.Exists(Path.Combine(host.Desktop(),LaunchLink)) && !File.Exists(a.P(PlayFile)) && !File.Exists(a.P(ProgramReceipt)) && !File.Exists(a.P(LinkReceipt)),"entry removed");
            a.ManageLink(host,false);
            File.WriteAllText(Path.Combine(host.Desktop(),LaunchLink),"foreign");
            a.ManageLink(host,true);
            Need(File.ReadAllText(Path.Combine(host.Desktop(),LaunchLink))=="foreign","foreign shortcut");
            File.Delete(Path.Combine(host.Desktop(),LaunchLink));
            if(File.Exists(a.P(LinkReceipt)))File.Delete(a.P(LinkReceipt));
            a.ManageLink(host,false);
            Directory.CreateDirectory(Path.GetDirectoryName(profile));
            File.WriteAllBytes(profile,new byte[]{255,0,1});
            File.WriteAllText(personal,"SET textLocale \"enUS\"\r\n");
            var cfg=CascHash.Sha256File(personal);
            foreach(var item in new[]{"ok","unknown","missing","denied","failed","resident"}){
                host.Reason=item;host.Requests=host.Checks=0;
                int n=a.ReadVolumes;
                a.PlaySelected(host);
                string tag=item=="ok"?"official":item=="resident"?"official-running":"manual";
                Need(host.Requests==((item=="ok"||item=="failed")?1:0) && host.Checks==(item=="resident"?0:1) &&
                    a.Started==(item=="ok") && a.ReadVolumes==n && a.launchStage==tag,"dispatch "+item);
                Need(File.ReadAllBytes(profile).SequenceEqual(new byte[]{255,0,1}) && CascHash.Sha256File(personal)==cfg,"profile preserved");
                Need(CascHash.Sha256File(a.P(a.State))==state,"journal");
                var status=File.ReadAllText(a.P(Store+"/last-launch-565.txt"));
                Need(status.Contains("runtimeLocale=unverified") && !status.Contains(root) &&
                    status.Contains("stage="+tag+" ") && (item!="ok" || status.Contains("pid=565 ")),"status");
                Log("mock launch "+item+" ["+tag+"]");
                Log("launch status "+status.Trim().Split('\n').Last());
            }
        }finally{
            a.ManageLink(host,true);
            foreach(string file in new[]{personal,profile,Path.Combine(host.Desktop(),LaunchLink),a.P(LinkReceipt)})
                if(File.Exists(file)){CheckTree(file);File.Delete(file);}
            if(Directory.Exists(Path.GetDirectoryName(profile)))Directory.Delete(Path.GetDirectoryName(profile),false);
            if(Directory.Exists(wtf))Directory.Delete(wtf,false);
        }
        a.AssertLabFixture();
    }
}
