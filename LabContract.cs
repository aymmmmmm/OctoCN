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
    static void Contracts(){
        string dir=Environment.CurrentDirectory;
        Need(new DirectoryInfo(dir).Name=="Octo56-audit-"+File.ReadAllText(".owner"),"scratch");
        var a=new Installer(dir,Path.Combine(dir,"fixture.pkg"),null);
        DownloadCases(dir);RetryCases(dir);CheckResult(!a.DualSelected,"default");
        a.SelectDual(true);
        CheckResult(a.DualSelected,"explicit choice");
        a.SelectDual(false);
        var enc=new UTF8Encoding(false,true);
        foreach(string nl in new[]{"\r\n","\n","\r"})foreach(string header in new[]{"","\ufeff"}){
            string rest=header+"# textLocale untouched"+nl+"SET gxResolution \"中文 1920\""+nl;
            var before=enc.GetBytes(rest+" set   textLocale \t\"ruRU\""+nl+"SET TEXTLOCALE \"zhTW\""+nl+"set AUDIOLOCALE \"frFR\"");
            byte[] data=ProfileData(before);
            CheckResult(enc.GetString(data)==rest+"SET textLocale \"zhCN\""+nl+"SET audioLocale \"enUS\""+nl,"preserve profile");
            CheckResult(data.SequenceEqual(ProfileData(data)),"idempotence");
            CheckResult(enc.GetString(before).Contains("frFR"),"source intact");
        }
        CheckResult(enc.GetString(ProfileData(new byte[0]))=="SET textLocale \"zhCN\"\r\nSET audioLocale \"enUS\"\r\n","minimal");
        Reject(()=>ProfileData(new byte[]{0,1}),"null");
        Reject(()=>ProfileData(new byte[]{255}),"encoding");
        Reject(()=>ProfileData(new byte[1024*1024+1]),"size");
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
        p.Release=Pair563Id(Reference);
        CheckResult(p.Release=="5.6.3/enUS/enUS/zhCN/5a1b600537314490d0f810b85173711652f261ae87740937b153a76cf4b08c56" && a.CompatiblePair(p),"5.6.3 archived pair");
        p.Release=PreviousPairId(Reference);
        CheckResult(p.Release=="5.6.2/enUS/enUS/zhCN/86fe14b02b09014338c01932df4eef02bb6f8c9549177230fa5577ed4c710e9f","archived 5.6.2 release");
        a.ValidateLanguages(p);CheckResult(a.CompatiblePair(p),"compatible pair");
        p.Release="5.6.2/enUS/enUS/zhCN/"+new string('a',64);
        CheckResult(!a.CompatiblePair(p),"unknown pair");
        p.Release=OutputId(Map.PayloadSha256,Map.RulesHash,Map.CodeHash,Reference,LanguageBranch.Chinese);
        a.ValidateLanguages(p);CheckResult(p.Release.StartsWith("5.6.4/"),"current version");
        p.Release=p.Release.Replace("5.6.4/","5.6.5/");
        Reject(()=>a.ValidateLanguages(p),"future version");
        p.Release=p.Release.Replace("5.6.5/","5.6.4/");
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