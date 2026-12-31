using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;

internal sealed partial class Installer {
    const string EnglishConfig="SET textLocale \"enUS\"\r\nSET audioLocale \"enUS\"\r\nSET Sound_EnableMusic \"0\"\r\n";
    const string ChineseConfig="SET textLocale \"zhCN\"\r\nSET audioLocale \"enUS\"\r\nSET Sound_EnableMusic \"0\"\r\n";
    static int checks;
    static readonly Encoding Utf=new UTF8Encoding(false,true);
    static void Assert567(bool value,string what){Need(value,what);checks++;}
    static void Case(string source,string expected){
        byte[] a=Utf.GetBytes(source),b=ClientTextPreference.Chinese(a);
        Assert567(b.SequenceEqual(Utf.GetBytes(expected)) && a.SequenceEqual(Utf.GetBytes(source)),"unexpected preference edit");
        Assert567(Object.ReferenceEquals(b,ClientTextPreference.Chinese(b)),"stable output");
    }
    static void ConfigCases(){
        foreach(string lang in new[]{"zhCN","zhTW","enUS","deDE","frFR","esES","ruRU","koKR"})
        foreach(string sound in new[]{"enUS","deDE"})
        foreach(string eol in new[]{"\n","\r\n"}){
            string other=eol+"SET audioLocale \""+sound+"\""+eol+"SET unrelated \"中文设置\"";
            Case("\ufeff\tSet TeXtLocale  \""+lang+"\"  "+other,"\ufeff\tSet TeXtLocale  \"zhCN\"  "+other);
        }
        Case(EnglishConfig,ChineseConfig);
        Case("SET textLocale \"enUS\"","SET textLocale \"zhCN\"");
        Case(EnglishConfig+ChineseConfig,ChineseConfig+ChineseConfig);
        Case("# SET textLocale \"enUS\"\nSET textLocaleExtra \"enUS\"\n",
            "# SET textLocale \"enUS\"\nSET textLocaleExtra \"enUS\"\nSET textLocale \"zhCN\"\n");
        Case("SET locale \"enUS\"","SET locale \"enUS\"\r\nSET textLocale \"zhCN\"\r\n");
        foreach(string malformed in new[]{"SET textLocale \"zhCN","SET textLocale x","x\0x","SET textLocale \"enUS\"\rSET x \"v\""}){
            bool rejected=false;
            try{ClientTextPreference.Chinese(Utf.GetBytes(malformed));}catch(InvalidDataException){rejected=true;}
            Assert567(rejected,"malformed preference");
        }
        string wf=Path.GetFullPath("test-user.wtf");
        File.WriteAllText(wf,EnglishConfig+"SET gxWindow \"1\"\r\n",Utf);
        Assert567(!ClientTextPreference.Publish(wf,Utf.GetBytes(EnglishConfig),Utf.GetBytes(ChineseConfig)) &&
                  File.ReadAllText(wf).Contains("gxWindow"),"concurrent edit");
        Assert567(ClientTextPreference.Apply(wf)=="wrote-zhCN" && File.ReadAllText(wf)==ChineseConfig+"SET gxWindow \"1\"\r\n","merge");
        Assert567(ClientTextPreference.Apply(wf)=="already-zhCN","no repeated change");
        Console.WriteLine("PASS text settings "+checks);
    }
    sealed class Mock567:ForeverHost {
        internal string Folder,Kind,Config;
        internal int OpenCount,Calls;
        internal override bool Trusted(string path,string hash,PinnedFiles pins){
            if(path.EndsWith("svptr-install.exe")){
                Need(hash==ForeverHelperDigest && path==Path.Combine(Folder,Kind=="alternate"?"_forever_":"_piece","svptr-install.exe"),"component");
                return Kind!="updated-helper";
            }
            Need(path==Path.Combine(Folder,"OctoLauncher.exe") && hash==LauncherDigest,"fallback target");
            return true;
        }
        internal override void Open(string program,string work){
            Need(program==Path.Combine(Folder,"OctoLauncher.exe") && Folder==work,"official fallback");
            ++OpenCount;Pid=444;
        }
        internal override bool HelperBusy(string helper){return Kind=="busy";}
        internal override int RunningGame(string file){
            Need(file==Path.Combine(Folder,"_forever_","Wow.exe"),"other folder");
            return Kind=="running"?320:0;
        }
        internal override int LaunchOfficial(string helper,string dir){
            ++Calls;
            ProcessStartInfo spec=OfficialCommand(helper,dir);
            Need(spec.FileName==helper && spec.WorkingDirectory==Path.GetDirectoryName(helper)
                && spec.Arguments=="launch \""+Path.Combine(Folder,"_forever_")+"\"" &&
                spec.CreateNoWindow && !spec.UseShellExecute,"launch options");
            if(Kind.StartsWith("process-")){
                string test=Kind.Substring(8);
                string expected=test=="reopen"?ChineseConfig+"SET gxWindow \"0\"\r\n":EnglishConfig;
                Need(File.ReadAllText(Config)==expected,"settings touched before launch");
                File.WriteAllText(Path.Combine(spec.WorkingDirectory,"mode.txt"),test);
                int? exit=RequestOfficialLaunch(helper,dir);
                Need(exit==(test=="refuse"?23:0),"unexpected fixture exit");
                if(exit!=0)return -2;
                Need(File.ReadAllText(Config)==EnglishConfig+"SET gxWindow \"0\"\r\n","fixture did not produce enUS");
                return 701; // a simulated client identity. No game process is executed.
            }
            Need(File.ReadAllText(Config)==EnglishConfig,"settings touched before official success");
            if(Kind=="refused")return -2;
            if(Kind=="timeout")return -1;
            if(Kind=="no-client")return 0;
            if(Kind=="no-start")throw new InvalidOperationException();
            // Simulated successful component writes the current settings, including
            // a new unrelated value so a stale profile cannot pass.
            if(Kind=="missing-file")File.Delete(Config);
            else if(Kind=="malformed")File.WriteAllText(Config,"SET textLocale x",Utf);
            else if(Kind=="blocked")File.SetAttributes(Config,FileAttributes.ReadOnly);
            else File.WriteAllText(Config,EnglishConfig+"SET gxWindow \"0\"\r\n",Utf);
            return 701;
        }
        internal override string Desktop(){throw new Exception("desktop forbidden");}
        internal override void Link(string f,string p,string r){throw new Exception("shortcut forbidden");}
    }
    static void LaunchCases(){
        string root=Directory.CreateDirectory("sample 中文 client").FullName;
        var app=new Installer(root,null,null);
        Directory.CreateDirectory(app.P("Data/data"));
        Directory.CreateDirectory(app.P("_piece"));
        Directory.CreateDirectory(app.P("_forever_/WTF/OctoCN_Community50"));
        var game=app.P("_forever_/Wow.exe");
        var cfg=app.P(Wtf);
        var old=app.P("_forever_/WTF/OctoCN_Community50/zhCN.wtf");
        var marker=app.P(".octo-forever");
        byte[] body=Utf.GetBytes("synthetic build");
        File.WriteAllText(marker,"fixture");File.WriteAllText(game,"fixture");
        File.WriteAllText(old,"old independent settings");
        var folder=app.P(Store+"/backups/"+new string('c',32));
        Directory.CreateDirectory(folder);
        string[] text=File.ReadAllLines("pair.txt");
        string planName=Path.Combine(folder,"plan.txt");
        foreach(string label in new[]{"current566","next567","current570","current571","second-launch","alternate","missing-helper","updated-helper","busy",
            "running","refused","timeout","no-client","no-start","blocked","malformed","missing-file",
            "uninstalled","pending","download","changed-build","bad-pair","english-only","process-first","process-reopen","process-refuse"}){
            string change=label=="current571"?"5.7.1/":label=="current570"?"5.7.0/":label=="next567"?"5.6.7/":"5.6.6/";
            var host=new Mock567{Folder=root,Kind=label,Config=cfg};
            string helper=app.P("_piece/svptr-install.exe"),second=app.P("_forever_/svptr-install.exe");
            foreach(string f in new[]{helper,second,app.P(app.State),app.P(app.Pending),app.P("Data/data/data.010.part")})
                if(File.Exists(f))File.Delete(f);
            if(label.StartsWith("process-"))File.Copy("LocalPreferenceFixture.exe",helper);
            else if(label!="missing-helper")File.WriteAllText(label=="alternate"?second:helper,"fixture");
            if(label!="uninstalled")File.WriteAllText(app.P(app.State),new string('c',32)+"\ninstalled\n");
            if(label=="pending")File.WriteAllText(app.P(app.Pending),"not ready");
            if(label=="download")File.WriteAllText(app.P("Data/data/data.010.part"),"download");
            File.WriteAllBytes(app.P(Build),label=="changed-build"?Utf.GetBytes("new build"):body);
            var lines=(label=="english-only"?File.ReadAllLines("single.txt"):text)
               .Where(line=>label!="bad-pair" || !line.StartsWith("PAIR|"))
               .Select(line=>line.StartsWith("NEW|.build.info|")?"NEW|.build.info|"+CascHash.Sha256Hex(body):
                   line.StartsWith("RELEASE|")?line.Replace("5.6.5/",change):line);
            File.WriteAllLines(planName,lines,Utf);
            if(label!="process-reopen")File.WriteAllText(cfg,EnglishConfig,Utf);
            var timer=Stopwatch.StartNew();
            try{app.PlaySelected(host);}finally{if(File.Exists(cfg))File.SetAttributes(cfg,FileAttributes.Normal);}
            bool selectedGame=app.Stage=="game-started" || app.Stage=="game-running";
            Need(selectedGame ? app.GamePid>0 && app.GamePid==host.Pid : app.GamePid==0,
                 "only the selected game can be targeted: "+label);
            string note=app.Result+" "+app.launchStage+" "+app.launchReason+" "+app.preference;
            bool success=new[]{"current566","next567","current570","current571","alternate","second-launch","process-first","process-reopen"}.Contains(label);
            bool unavailable=new[]{"blocked","malformed","missing-file"}.Contains(label);
            bool fallback=new[]{"missing-helper","updated-helper","refused","process-refuse","uninstalled","download","changed-build","bad-pair","english-only"}.Contains(label);
            bool requested=success||unavailable||new[]{"refused","process-refuse","timeout","no-client","no-start"}.Contains(label);
            Assert567(host.Calls==(requested?1:0) && host.OpenCount==(fallback?1:0),label+" dispatch "+note);
            if(success){
                Assert567(app.Started && host.Pid==701 && app.preference=="wrote-zhCN" && !app.LanguageNotice,label+" status "+note);
                Assert567(File.ReadAllText(cfg)==ChineseConfig+"SET gxWindow \"0\"\r\n",label+" client preferences");
                Assert567(File.ReadAllText(app.P(Store+"/last-launch-571.txt")).Contains("runtimeLocale=unverified"),"distinguish runtime");
            }else if(unavailable){
                Assert567(app.Started && app.LanguageNotice && host.Pid==701 && host.OpenCount==0,label+" language failure");
                Assert567(label=="missing-file"?!File.Exists(cfg):File.ReadAllText(cfg)==(label=="blocked"?EnglishConfig:"SET textLocale x"),label+" keep original");
            }else{
                Assert567(File.ReadAllText(cfg)==EnglishConfig && app.preference=="not-requested",label+" no change "+note);
                Assert567(app.Started==fallback,label+" status "+note);
            }
            Assert567(File.ReadAllText(old)=="old independent settings" &&
                !Directory.EnumerateFiles(root,"*.tmp",SearchOption.AllDirectories).Any(),"no leftovers");
            Console.WriteLine("PASS {0} stage={1} preference={2} totalMs={3}",label,app.launchStage,app.preference,timer.ElapsedMilliseconds);
        }
    }
    public static int Main(){
        try{
            string wd=Environment.CurrentDirectory;
            Need(new DirectoryInfo(wd).Name=="Octo56-audit-"+File.ReadAllText(".owner"),"isolated");
            Console.OutputEncoding=Utf;
            ConfigCases();LaunchCases();Console.WriteLine("TOTAL "+checks);return 0;
        }catch(Exception ex){Console.Error.WriteLine(ex.ToString());return 1;}
    }
}
