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
    static void Contracts(){
        string dir=Environment.CurrentDirectory;
        Need(new DirectoryInfo(dir).Name=="Octo56-audit-"+File.ReadAllText(".owner"),"scratch");
        var a=new Installer(dir,Path.Combine(dir,"fixture.pkg"),null);
        CheckResult(!a.DualSelected,"default");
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