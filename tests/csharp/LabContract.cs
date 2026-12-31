using System;
using System.Collections.Generic;
using System.Text;
using System.IO;
using System.Linq;
internal sealed partial class Installer {
    static int count;
    static void CheckResult(bool ok, string label){Need(ok,label);count++;}
    static void Reject(Action act,string label){
        try{act();}catch(Exception ex){if(!OptionalFailure(ex))throw;count++;return;}
        throw new Exception("failed to reject "+label);
    }
    static void DownloadCases(string dir){
        string root=Path.Combine(dir,"guard");
        string data=Path.Combine(root,"Data","data");
        Directory.CreateDirectory(data);
        var a=new Installer(root,null,null);
        string old=Path.Combine(data,"update.part");
        string control=Path.Combine(root,"forever.torrent.aria2");
        string other=Path.Combine(root,"notes.part");
        string archive=Path.Combine(data,"update");
        File.WriteAllText(old,"interrupted");
        File.WriteAllText(control,"old");
        File.WriteAllText(other,"notes");
        CheckResult(a.DownloadPending(),"recent marker");
        File.SetLastWriteTimeUtc(control,DateTime.UtcNow.AddDays(-1));
        File.SetLastWriteTimeUtc(old,DateTime.UtcNow.AddHours(-1));
        string digest=CascHash.Sha256File(old);
        CheckResult(!a.DownloadPending(),"quiet pair");
        using(var busy=File.Open(old,FileMode.Open,FileAccess.Write,FileShare.ReadWrite))
            CheckResult(a.DownloadPending(),"active marker");
        File.WriteAllText(archive,"current");
        using(var busy=File.Open(archive,FileMode.Open,FileAccess.Write,FileShare.ReadWrite))
            CheckResult(a.DownloadPending(),"active target");
        using(var busy=File.Open(other,FileMode.Open,FileAccess.Write,FileShare.ReadWrite))
            CheckResult(a.DownloadPending(),"unrecognized writer");
        using(a.downloadFence=new DownloadFence()){
            a.CheckNoDownloads();
            CheckResult(a.downloadFence.Ready && a.downloadFence.Held.Count==2,"lease");
            Reject(()=>{using(var f=File.OpenWrite(old)){}}, "changing held marker");
            a.CheckNoDownloads();
            string next=Path.Combine(data,"data.002.part");
            File.WriteAllText(next,"x");
            File.SetLastWriteTimeUtc(next,DateTime.UtcNow.AddDays(-2));
            Reject(()=>a.CheckNoDownloads(),"new backdated marker");
        }
        a.downloadFence=null;
        using(var f=File.OpenWrite(old)){}
        CheckResult(!a.DownloadPending() && digest==CascHash.Sha256File(old) &&
            File.ReadAllText(other)=="notes" && File.ReadAllText(control)=="old","preservation");
        File.SetLastWriteTimeUtc(old,DateTime.UtcNow.AddMinutes(1));
        CheckResult(a.DownloadPending(),"future marker");
        File.SetLastWriteTimeUtc(old,DateTime.UtcNow.AddDays(-2));
        CheckResult(!a.DownloadPending(),"retry");
    }
    static void RetryCases(string dir){
        string root=Path.Combine(dir,"retry");
        Directory.CreateDirectory(root);
        string file=Path.Combine(root,"data.000");
        File.WriteAllText(file,"first");
        DateTime time=File.GetLastWriteTimeUtc(file);
        var a=new Installer(root,null,null);
        a.BeginMemo();
        string first;
        bool stamped;
        using(var f=File.OpenRead(file)){
            stamped=Stamp(f)!=null;
            first=a.VolumeHash("data.000",f);
        }
        CheckResult(a.ReadVolumes==1,"first digest");
        var retry=new Installer(root,null,null){retryVolumes=a.outputs};
        retry.BeginMemo();
        using(var f=File.OpenRead(file))
            CheckResult(retry.VolumeHash("data.000",f)==first && retry.ReusedVolumes==(stamped?1:0),"retry identity");
        CheckResult(retry.retryVolumes==null && !Directory.Exists(Path.Combine(root,Store)),"local transfer");
        File.WriteAllText(file,"other");
        File.SetLastWriteTimeUtc(file,time);
        var changed=new Installer(root,null,null){retryVolumes=a.outputs};
        changed.BeginMemo();
        using(var f=File.OpenRead(file))
            CheckResult(changed.VolumeHash("data.000",f)!=first && changed.ReadVolumes==1 && changed.ReusedVolumes==0,"same size and mtime, different content");
        var cold=new Installer(root,null,null);
        retry.BeginMemo();
        CheckResult(retry.stamps.Count==0 && cold.stamps.Count==0,"one use");
    }
    static void HistoryCases(string dir){
        string root=Path.Combine(dir,"history");
        Directory.CreateDirectory(root);
        string launcher=Path.Combine(root,"OctoLauncher.exe");
        File.WriteAllText(launcher,"fixture");
        var app=new Installer(root,null,null){transaction=new string('c',32)};
        string last=app.P(Store+"/last.txt"),env=app.P(app.BackupDir+EnvironmentFile);
        Directory.CreateDirectory(Path.GetDirectoryName(env));
        Need(app.LastEnvironment()=="","missing history");
        File.WriteAllText(last,app.transaction);
        File.WriteAllText(env,"previous");
        Need(app.LastEnvironment()=="previous","read history");
        foreach(string file in new[]{last,env}){
            app.riskNote="";
            using(File.Open(file,FileMode.Open,FileAccess.Read,FileShare.None)){
                app.ObserveComponents();
                Need(app.riskNote.Contains("已跳过历史对比"),"locked history");
                app.StableComponents();
            }
        }
        File.AppendAllText(launcher,"updated");
        bool rejected=false;
        try{app.StableComponents();}catch(InvalidOperationException){rejected=true;}
        Need(rejected,"current components changed");
        Need(HistoryAccessError(new IOException("sharing",unchecked((int)0x80070020))) &&
             HistoryAccessError(new UnauthorizedAccessException()) &&
             !HistoryAccessError(new IOException("full",unchecked((int)0x80070070))) &&
             !HistoryAccessError(new IOException("conflict",unchecked((int)0x80070050))) &&
             !HistoryAccessError(new IOException("path",new Exception())),"report error scope");
        string report=app.BackupDir+"changes.txt";
        Need(app.WriteHistory(report,new byte[]{1}),"create report");
        rejected=false;
        try{app.WriteHistory(report,new byte[]{2});}
        catch(IOException){rejected=true;}
        Need(rejected && File.ReadAllBytes(app.P(report)).SequenceEqual(new byte[]{1}),"report conflict");
        bool asked=false;
        app.ConfirmRetry=prompt=>{asked=true;return false;};
        app.AskRetry(1);
        Need(!asked,"one previous loss");
        foreach(int n in new[]{-1,2}){
            asked=rejected=false;
            try{app.AskRetry(n);}catch(OperationCanceledException){rejected=true;}
            Need(asked && rejected,"retry declined");
        }
    }
    static void ContentCases(string dir){
        const string call="self.UI.AccountEditBox.Label:SetText(";
        const string stock=call+"\"Account\")", changedLabel=call+"\"Account name\")";
        bool changed;
        var patched=TranslateLogin(Encoding.UTF8.GetBytes(stock),out changed);
        CheckResult(patched!=null && !changed && Encoding.UTF8.GetString(patched).Contains("账号"),"stock login label");
        CheckResult(TranslateLogin(Encoding.UTF8.GetBytes(changedLabel),out changed)==null && changed,"caption drift keeps original");
        foreach(string bad in new[]{"",stock+"\n"+stock,changedLabel+"\n"+changedLabel,
            "-- "+changedLabel,"--[[\n"+changedLabel+"\n]]",call+"value)",changedLabel+"; run()",changedLabel+"\0"})
            CheckResult(TranslateLogin(Encoding.UTF8.GetBytes(bad),out changed)==null && !changed,"untrusted login label");
        CheckResult(TranslateLogin(Encoding.UTF8.GetBytes(stock+"\n-- "+changedLabel),out changed)!=null,
            "preserve existing label support");
        var keys=new Dictionary<int,byte[]>();
        foreach(bool present in new[]{false,true}){
            if(present)keys[7]=new byte[]{1};
            bool fallback=false;
            try{CheckNativeKey(keys,7,new byte[]{2});}catch(LocaleUnavailable){fallback=true;}
            CheckResult(fallback,"explicit language candidate");
        }
        CheckNativeKey(keys,7,new byte[]{1});
        Reject(()=>TranslateLogin(new byte[]{255}),"invalid login UTF-8");
        // Single TVFS path, single extent and a 36-byte content record.
        var tree=new byte[138];
        var ck=new byte[16];
        var ek=new byte[16];
        ck[0]=7;ek[0]=9;
        Encoding.ASCII.GetBytes("TVFS").CopyTo(tree,0);
        tree[4]=1;
        CascHash.WriteBE32(tree,12,46);CascHash.WriteBE32(tree,16,46);
        CascHash.WriteBE32(tree,20,92);CascHash.WriteBE32(tree,24,10);
        CascHash.WriteBE32(tree,28,102);CascHash.WriteBE32(tree,32,36);
        tree[46]=40;tree[87]=255;tree[92]=1;
        Encoding.ASCII.GetBytes(RootBuilder.VName(LoginFile,ck)).CopyTo(tree,47);
        CascHash.WriteBE32(tree,97,128);
        Array.Copy(ek,0,tree,102,9);
        CascHash.WriteBE32(tree,111,96);CascHash.WriteBE32(tree,117,128);
        ck.CopyTo(tree,121);
        CheckResult(OriginalLoginRoute(tree,ck,ek,128,96,false),"verified direct route");
        CheckResult(!OriginalLoginRoute(tree,ck,ek,129,96,true) && !OriginalLoginRoute(tree,ck,ek,128,95,true),"wrong login sizes");
        tree[102]++;
        CheckResult(!OriginalLoginRoute(tree,ck,ek,128,96,true),"wrong login encoding");
        tree[102]--;tree[121]++;
        CheckResult(!OriginalLoginRoute(tree,ck,ek,128,96,true),"wrong login content");
        CascHash.WriteBE32(tree,16,0);
        CheckResult(OriginalLoginRoute(tree,ck,ek,128,96,true) && !OriginalLoginRoute(tree,ck,ek,128,96,false),"encoding-only route");
        byte[] absent;
        CheckResult(TvfsBuilder.Branch(null,tree,LanguageBranch.Chinese,out absent,true)==null && absent==null,"optional branch absent");
        Reject(()=>TvfsBuilder.Branch(null,tree,LanguageBranch.Chinese,out absent),"required branch absent");
        Reject(()=>TvfsBuilder.Branch(null,new byte[38],LanguageBranch.Chinese,out absent,true),"malformed language tree");
        var zh=new DynamicMergePlan{FreshDual=true,OriginalLoginKey=new byte[16]};
        var en=new DynamicMergePlan{OriginalLoginKey=new byte[16]};
        CheckResult(LoginPairReady(zh,en),"both originals retained");
        var single=new[]{new FallbackSpec{Fid=100}};
        CheckResult(SingleOptionalArt(zh,en,single) && !SingleOptionalArt(zh,en,new[]{single[0],new FallbackSpec{Fid=101}}),"single optional image");
        zh.FreshDual=false;
        CheckResult(!LoginPairReady(zh,en) && !SingleOptionalArt(zh,en,single),"upgrade still strict");
        zh.FreshDual=true;
        en.OriginalLoginKey[0]=1;
        CheckResult(!LoginPairReady(zh,en),"different original login");
        en.OriginalLoginKey=null;
        CheckResult(!LoginPairReady(zh,en),"unproven original login");
        en.Login=true;
        CheckResult(!LoginPairReady(zh,en),"mixed login");
        zh.Login=true;
        CheckResult(LoginPairReady(zh,en),"both labels translated");
        foreach(var branch in new[]{zh,en}){
            branch.ChangedDb2AndAssets.Add(100,new CascRecord());
            CheckResult(!SingleOptionalArt(zh,en,single),"bound image");
            branch.ChangedDb2AndAssets.Clear();
        }
        var a=new Installer(dir,null,null);
        var item=new NativePayloadData.DonorAssetItem{BlteSize=4,BlteSha256=new byte[32]};
        Reject(()=>a.ExactTexture(1,item,()=>new byte[4]),"required image digest");
    }
    static void StorageCases(string dir){
        string root=Path.Combine(dir,"storage");
        Directory.CreateDirectory(root);
        var a=new Installer(root,null,null){transaction=Guid.NewGuid().ToString("N")};
        string foreign=a.P(a.StageDir+Build);
        Directory.CreateDirectory(Path.GetDirectoryName(foreign));
        File.WriteAllText(foreign,"untouched");
        Reject(()=>a.ReserveStage(),"pre-existing stage");
        CheckResult(!a.Installed && File.ReadAllText(foreign)=="untouched","no journal for foreign stage");
        a.transaction=Guid.NewGuid().ToString("N");
        string claim=a.ReserveStage();
        CheckResult(!Directory.EnumerateFileSystemEntries(claim).Any(),"fresh stage");
        File.WriteAllText(a.P(a.State),"other journal");
        Reject(()=>a.SaveState("extracting"),"journal collision");
        CheckResult(File.ReadAllText(a.P(a.State))=="other journal" &&
            File.ReadAllText(foreign)=="untouched","preserve external files");

        root=Path.Combine(dir,"index-check");
        Directory.CreateDirectory(Path.Combine(root,"Data","data"));
        a=new Installer(root,null,null);
        var plan=new TransactionPlan{SameIndex=true};
        File.WriteAllText(a.P(Build),"fixture");
        string info=CascHash.Sha256File(a.P(Build));
        plan.OrigFiles.Add(Build,info);
        for(int b=0;b<16;b++){
            string rel="Data/data/"+b.ToString("x2")+"00000002.idx";
            File.WriteAllText(a.P(rel),"current");
            plan.OrigFiles.Add(rel,CascHash.Sha256File(a.P(rel)));
        }
        plan.NewFiles.Add(VolPath(103),"planned");
        a.ValidateBeforeSwitch(plan,info,"absent");
        string old=a.P("Data/data/0400000001.idx");
        // Inventory reads physical rows. One 30-byte marker is enough to retain a volume.
        var row=new byte[40+18+1];
        row[0]=16;row[8]=7;row[10]=4;
        row[12]=4;row[13]=5;row[14]=9;row[15]=30;row[32]=18;row[54]=30;
        BitConverter.GetBytes(CascHash.Lookup3Single(CascHash.Slice(row,8,16))).CopyTo(row,4);
        Action<int> publish=volume=>{
            long address=((long)volume<<30)+120;
            for(int k=53;k>=49;k--){row[k]=(byte)address;address>>=8;}
            BitConverter.GetBytes(IndexV7.Rows(row,18,false)).CopyTo(row,36);
            File.WriteAllBytes(old,row);
        };
        publish(102);
        a.ValidateBeforeSwitch(plan,info,"absent");
        row[8]=6;publish(102);
        Reject(()=>a.GuardRestoreIndexes(plan,true),"unknown retained version");
        row[8]=7;publish(103);
        Reject(()=>a.ValidateBeforeSwitch(plan,info,"absent"),"inactive index references new volume");
        Reject(()=>a.GuardRestoreIndexes(plan),"retain referenced new volume");
        row[58]=1;publish(102);
        Reject(()=>a.ValidateBeforeSwitch(plan,info,"absent"),"inactive index changed tail");
        row[58]=0;publish(102);
        File.WriteAllText(a.P("Data/data/unknown.idx"),"foreign");
        Reject(()=>a.GuardRestoreIndexes(plan,true),"unrecognized candidate index");
        a.GuardRestoreIndexes(plan); // An old transaction keeps its original restore policy.
        CheckResult(!File.Exists(a.P(VolPath(103))) && File.ReadAllBytes(old).SequenceEqual(row),"precommit checks only");
    }
    static void DiagnosticCases(string dir){
        string root=Path.Combine(dir,"survey");
        Directory.CreateDirectory(Path.Combine(root,"Data","data"));
        var a=new Installer(root,null,null);
        foreach(var mode in new[]{EntryMode.Fresh,EntryMode.Addon,EntryMode.Update,EntryMode.Upgrade,EntryMode.Lost}){
            a.ChooseAutomatically(mode,false);
            CheckResult(a.DualSelected && a.Requested==mode && !a.FollowInstalled,"preview and apply agree");
        }
        a.ChooseAutomatically(EntryMode.Active,false);
        CheckResult(a.FollowInstalled,"existing journal wins");
        a.Phase("基础索引与分卷");
        var err=new InvalidDataException("data.091 分段头索引引用仅 10/16。");
        err.Data["volume"]=91;
        err.Data["missingSlots"]=new int[]{1,3,5,7,9,11};
        string snapshot=a.DiagnosticSnapshot("install",new InvalidOperationException("private-id",err));
        CheckResult(snapshot.Contains("10/16") && snapshot.Contains("data.091") && snapshot.Contains("1,3,5,7,9,11") &&
                    snapshot.Contains("实体头未查") && !snapshot.Contains("private-id"),"first fault evidence");
        string secret=@"C:\Users\private-id\cache\data.091";
        CheckResult(!a.FailureInfo("check",new IOException(secret)).Contains("private-id"),"no user paths");
        a.firstAttempt=a.FailureInfo("install",new LocaleUnavailable("zhCN"));
        var retry=a.DiagnosticSnapshot("install",new UnauthorizedAccessException(secret));
        CheckResult(retry.Contains("LocaleUnavailable") && retry.Contains("UnauthorizedAccessException") &&
            !retry.Contains("private-id"),"both attempts");
        var bytes=new byte[480];
        File.WriteAllBytes(a.P(VolPath(0)),bytes);
        File.WriteAllBytes(a.P("Data/data/0000000002.idx"),new byte[40]);
        File.WriteAllText(a.P("Data/data/private-id.idx"),secret);
        string dest=Path.Combine(dir,"diagnostic.txt");
        a.ExportDiagnostic(dest,snapshot);
        string report=File.ReadAllText(dest);
        CheckResult(report.Contains(snapshot) && report.Contains("0000000002.idx") && report.Contains("data.000") &&
            report.Contains("实体 480") && !report.Contains("private-id"),"partial export, privacy");
        Reject(()=>a.ExportDiagnostic(dest,snapshot),"no overwrite");
        Reject(()=>a.ExportDiagnostic(a.P("report.txt"),snapshot),"outside game only");
        CheckResult(File.ReadAllText(dest)==report && !File.Exists(a.P("report.txt")) && !Directory.Exists(a.P(Store)) &&
            File.ReadAllBytes(a.P(VolPath(0))).SequenceEqual(bytes),"read-only survey");
    }
    static void Contracts(){
        string dir=Environment.CurrentDirectory;
        Need(new DirectoryInfo(dir).Name=="Octo56-audit-"+File.ReadAllText(".owner"),"scratch");
        var a=new Installer(dir,Path.Combine(dir,"fixture.pkg"),null);
        HistoryCases(dir);ContentCases(dir);StorageCases(dir);DiagnosticCases(dir);
        DownloadCases(dir);RetryCases(dir);CheckResult(!a.DualSelected,"default");
        a.SelectDual(true);
        CheckResult(a.DualSelected,"explicit choice");
        a.SelectDual(false);
        a.Donor=Path.Combine(dir,"missing");a.CheckOptionalArt();
        CheckResult(a.TextOnly && a.AllowNoDonor && a.Donor==null && a.artUnavailable,"missing donor");
        var b=new Installer(dir,null,null){Donor=dir};
        b.CheckOptionalArt();
        CheckResult(b.TextOnly && b.Donor==null,"self donor");
        var c=new Installer(dir,null,null){Donor=Path.Combine(dir,"invalid")};
        Directory.CreateDirectory(Path.Combine(c.Donor,"Data/data"));File.WriteAllText(Path.Combine(c.Donor,Build),"invalid");
        c.CheckOptionalArt(); CheckResult(c.TextOnly && c.Donor==null,"invalid donor");
        var p=new TransactionPlan{Release="5.5.13/test"};a.ValidateLanguages(p);count++;
        p.ExplicitLocale=true;Reject(()=>a.ValidateLanguages(p),"5.5 locale mismatch");
        p.Release="5.6.0/enUS/enUS/enUS/"+new string('a',64);a.ValidateLanguages(p);count++;
        p.Release="5.6.0/enUS/enUS/zhCN/"+new string('a',64);p.OutputLanguage=LanguageBranch.Chinese;a.ValidateLanguages(p);count++;
        p.Release="5.6.1/enUS/enUS/zhCN/"+new string('a',64);p.PatchKey=new string('b',32);
        Reject(()=>a.ValidateLanguages(p),"no fallback");
        string row="RESOURCE|texture|42|"+new string('c',32)+"|"+new string('d',32)+"|100|51|"+new string('e',32);
        p.EnglishChecks.Add(row);
        p.PairSeal="PAIR|1|"+CascHash.Hex(HashText(row));
        a.ValidateLanguages(p);count++;
        a.ChooseAutomatically(EntryMode.Fresh,true);
        CheckResult(a.DualSelected && !a.FollowInstalled && a.Requested==EntryMode.Fresh,"automatic");
        foreach(var version in new[]{"5.6.2","5.6.3","5.6.4","5.6.5","5.6.6","5.6.7","5.7.0"}){
            p.Release=version+"/enUS/enUS/zhCN/"+new string('a',64);
            a.ValidateLanguages(p);
            CheckResult(p.Release!=OutputId(Map.PayloadSha256,Map.RulesHash,Map.CodeHash,Reference,LanguageBranch.Chinese),"old host requires upgrade");
        }
        p.Release=OutputId(Map.PayloadSha256,Map.RulesHash,Map.CodeHash,Reference,LanguageBranch.Chinese);
        a.ValidateLanguages(p);CheckResult(p.Release.StartsWith("5.7.1/"),"current version");
        p.Release=p.Release.Replace("5.7.1/","5.7.2/");
        Reject(()=>a.ValidateLanguages(p),"future version");
        p.Release=p.Release.Replace("5.7.2/","5.7.1/");
        a.SelectDual(false);
        p.EnglishChecks.Add(row);
        Reject(()=>a.ValidateLanguages(p),"duplicated");
        p.EnglishChecks.Clear();p.EnglishChecks.Add(row+"0");
        Reject(()=>a.ValidateLanguages(p),"changed");
        a.replacement=new Replacement{Healthy=true,Prior=p};
        Reject(()=>a.PreserveArt(new List<string>()),"protect old textures");
        a.PreserveArt(new List<string>{row});count++;
        var tr=new TransactionPlan{Release="5.6.1/enUS/enUS/enUS/"+new string('a',64),ExplicitLocale=true,PairSeal=p.PairSeal};
        Reject(()=>a.ValidateLanguages(tr),"unpaired mode");
        var enc=Encoding.UTF8;
        foreach(string code in new[]{"enUS","zhCN"}){
            var branch=LanguageBranch.Parse(code);
            byte[] bytes=enc.GetBytes("enUS text? enUS speech?");
            LanguageBranch.EditTags(bytes,0,bytes.Length,Reference,branch);
            CheckResult(enc.GetString(bytes)==code+" text? enUS speech?","voice");
        }
        Reject(()=>LanguageBranch.CheckSpeech("zhCN speech?"),"unsupported voice");
        CheckResult(!a.RelevantProcess("Wow",Path.Combine(Path.GetDirectoryName(dir),"other","Wow.exe")),"other client");
        CheckResult(a.RelevantProcess("Wow",Path.Combine(dir,"_forever_","Wow.exe")),"same client");
        Console.WriteLine("PASS "+count);
    }
    public static int Main(){
        try{Console.OutputEncoding=new UTF8Encoding(false);Contracts();return 0;}
        catch(Exception ex){Console.WriteLine(ex);return 1;}
    }
}