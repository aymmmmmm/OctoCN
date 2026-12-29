using System;
using System.Text;
using System.Linq;
using System.IO;
using System.Collections.Generic;
internal sealed partial class Installer {
    // No external program can be started by this driver. The real process
    // backend is not even compiled into OFFLINE_LAB.
    sealed class TrialHost:PlayHost {
        internal string Reason="";
        internal readonly List<string> Seen=new List<string>();
        internal string Base;
        internal Action SeedProfile;
        internal override bool Trusted(string path,string digest,PinnedFiles pins){
            if(digest==WowDigest)Need(path==Path.Combine(Base,@"_forever_\Wow.exe"),"game target");
            if(digest==VerifyDigest)Need(path==Path.Combine(Base,@"_piece\svptr-install.exe"),"verify target");
            if(digest==LauncherDigest)Need(path==Path.Combine(Base,"OctoLauncher.exe"),"launcher target");
            return !(Reason=="old" && digest==WowDigest || Reason=="missing" && digest==VerifyDigest ||
                     Reason=="unknown" && (digest==LauncherDigest || digest==WowDigest));
        }
        internal override bool Verify(string program,string work,string args){
            Need(work==Path.Combine(Base,"_piece") && args=="verify \""+Path.Combine(Base,"_forever_")+"\"","verify inputs");
            Seen.Add("verify");
            if(Reason=="fail" || Reason=="residentFail")return false;
            if(Reason=="io")throw new IOException("test verify");
            if(Reason=="busy")Test.ForceBusy=true;
            if(Reason=="ok" || Reason=="uncertain" || Reason=="malformed" || Reason=="restart")SeedProfile();
            return true;
        }
        internal override void Open(string program,string work,string args){
            if(program==Path.Combine(Base,"OctoLauncher.exe")){
                Need(args=="" && work==Base,"official args");
                Seen.Add("official");
            }else{
                Need(program==Path.Combine(Base,@"_forever_\Wow.exe") && work==Path.Combine(Base,"_forever_") &&
                    args==@"-config OctoCN_Community564\zhCN.wtf" &&
                    File.Exists(Path.Combine(Base,LaunchProfile)),"game inputs");
                Seen.Add("game");
                if(Reason=="denied")throw new System.ComponentModel.Win32Exception(5);
                Pid=564;Config="present";
                if(Reason=="uncertain")throw new IOException("test after dispatch");
            }
        }
        internal override string Desktop(){return Directory.GetCurrentDirectory();}
        internal override bool Resident(Installer app){
            app.CheckActivity(true);
            return Reason=="resident" || Reason=="residentFail";
        }
        internal override void Link(string file,string program,string folder){
            Need(folder==Base && program==Path.Combine(Base,PlayFile) && File.Exists(program),"shortcut");
            File.WriteAllText(file,"simulated shortcut");
        }
    }
    static void LaunchAudit(string root,bool dual){
        var a=Pack(root,"enUS");
        var host=new TrialHost{Base=root};
        var state=CascHash.Sha256File(a.P(a.State));
        string wtf=a.P("_forever_/WTF"),profile=a.P(LaunchProfile),personal=a.P(Wtf);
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
            string cfg="SET textLocale \"enUS\"\r\nSET audioLocale \"enUS\"\r\nSET gxWindow \"1\"\r\n";
            var cases=dual?new[]{"ok","fail","old","missing","io","busy","unknown","uncertain","malformed","restart","resident","residentFail","denied"}:new[]{"compatible"};
            foreach(var item in cases){
                // The fixture assertion intentionally rejects WTF at entry.
                // Model the verifier supplying settings only after the journal has been read.
                a.AssertLabFixture();
                host.SeedProfile=()=>{
                    Directory.CreateDirectory(wtf);
                    File.WriteAllText(personal,cfg,new UTF8Encoding(false));
                    if(item=="malformed" || item=="restart")Directory.CreateDirectory(Path.GetDirectoryName(profile));
                    if(item=="malformed")File.WriteAllBytes(profile,new byte[]{255});
                    if(item=="restart")File.WriteAllText(profile,"SET gxWindow \"0\"\r\nSET textLocale \"enUS\"\r\n");
                };
                var current=new Installer(root,a.P(PlayFile),null);
                host.Reason=item;host.Seen.Clear();
                try{current.PlaySelected(host);}finally{Test.ForceBusy=false;}
                string seen=String.Join(",",host.Seen);
                string expected=item=="ok" || item=="restart" || item=="resident" || item=="uncertain"?"verify,game":item=="denied"?"verify,game,official":
                    item=="compatible" || item=="old" || item=="missing"?"official":
                    item=="busy" || item=="residentFail"?"verify":item=="unknown"?"":"verify,official";
                Need(seen==expected && current.Started==(item!="uncertain" && item!="busy" && item!="residentFail" && item!="unknown"),"launch "+item+" "+seen+" "+current.Result);
                if(item=="ok" || item=="restart"){
                    string text=File.ReadAllText(profile);
                    Need(text.Contains("SET textLocale \"zhCN\"") && text.Contains("SET audioLocale \"enUS\"") &&
                        text.Contains("gxWindow \""+(item=="ok"?"1":"0")+"\""),"profile content");
                }
                if(item=="malformed")Need(File.ReadAllBytes(profile).SequenceEqual(new byte[]{255}),"invalid profile preserved");
                if(!dual)Need(!File.Exists(profile),"no profile on compatibility");
                Need(CascHash.Sha256File(a.P(a.State))==state,"journal");
                if(File.Exists(personal)){
                    Need(File.ReadAllText(personal)==cfg,"default config changed");
                    File.Delete(personal);
                }
                if(File.Exists(profile))File.Delete(profile);
                if(Directory.Exists(Path.GetDirectoryName(profile)))Directory.Delete(Path.GetDirectoryName(profile),false);
                if(Directory.Exists(wtf))Directory.Delete(wtf,false);
                var status=File.ReadAllText(a.P(Store+"/last-launch-564.txt"));
                Need(status.Contains("runtimeLocale=unverified") && !status.Contains(root) &&
                    (item!="ok" || status.Contains("stage=game") && status.Contains("pid=564 config=present")),"status");
                Log("mock launch "+item+" ["+seen+"]");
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
