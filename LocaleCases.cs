#if TEST && OFFLINE_LAB
using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Collections.Generic;
internal static class LocaleCases {
    public static void Main(string[] args){
        Console.OutputEncoding=new UTF8Encoding(false);
        try{Installer.CheckLocaleCases(args[0]);}
        catch(Exception ex){Console.WriteLine(ex);Environment.ExitCode=1;}
    }
}
internal sealed partial class Installer {
    static int assertions;
    static void Expect(bool ok,string test){if(!ok)throw new Exception(test);assertions++;}
    static void Deny560(Action action,string test){
        try{action();}
        catch(InvalidOperationException){assertions++;return;}
        catch(InvalidDataException){assertions++;return;}
        throw new Exception("expected rejection "+test);
    }
    static void CheckLanguages(){
        var en=LanguageBranch.English;var zh=LanguageBranch.Chinese;
        Expect(en.RootBit==2 && zh.RootBit==64 && en.Path=="0000000200000000" &&
            zh.Path=="0000004000000000" && en.Table==1 && zh.Table==16,"constants");
        foreach(string tags in new[]{"","enUS text? zhCN text?","zhCN text? zhCN text?", "xenUS text?","enUS speech?",
            "zhTW text?","enUS text? zhcn text?","text enUS","deDE text?"})
            Deny560(()=>LanguageBranch.Read(tags),"untrusted tags "+tags);
        Deny560(()=>LanguageBranch.CheckSpeech("zhCN speech? enUS text?"),"voice");
        string a=OutputId("a","b","c",en,en);
        var ids=new[]{a,OutputId("a2","b","c",en,en),OutputId("a","b2","c",en,en),OutputId("a","b","c2",en,en),
            OutputId("a","b","c",en,zh),OutputId("a","b","c",zh,zh)};
        Expect(ids.Distinct().Count()==ids.Length,"release dependencies");
        var b=new byte[244];Encoding.ASCII.GetBytes("WDC5").CopyTo(b,0);b[200]=1;
        foreach(var lang in new[]{en,zh}){
            BitConverter.GetBytes(lang.Table).CopyTo(b,168);
            VerifyTable(b,999999,lang);
            Deny560(()=>VerifyTable(b,999999,lang==zh?en:zh),"#121 opposite");
        }
        b[200]=2;
        Deny560(()=>VerifyTable(b,999999,zh),"truncated section");
        foreach(var x in new[]{"--[[\n","--[==[\n","local v=[==[\n"}){
            string end=x.StartsWith("--[[")?"]]":"]==]";
            Expect(TranslateLogin(Encoding.UTF8.GetBytes(x+"self.UI.AccountEditBox.Label:SetText(\"Account\")\n"+end))==null,"hidden login label");
        }
        Console.WriteLine("OK identifiers, voice, tags, section bounds and login anchors");
    }
    static void CheckDirs(string root){
        var en=LanguageBranch.English;var zh=LanguageBranch.Chinese;
        string file=Path.Combine(root,Build);
        byte[] original=File.ReadAllBytes(file);
        string body=File.ReadAllText(file).Replace("enUS text?","enUS speech?:x enUS text?");
        body=body.Replace("\r\n","\n").Replace("\n","\r\n")+"other|0|bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb|enUS text?|11.0.0.1\r\n";
        File.WriteAllText(file,body,new UTF8Encoding(true));
        byte[] before=File.ReadAllBytes(file);
        using(var store=new CascStoreReader(root,false)){
            byte[] enkey,zhkey;
            var top=store.ReadManifest("vfs-root");
            var english=TvfsBuilder.Branch(store,top,en,out enkey);
            var chinese=TvfsBuilder.Branch(store,top,zh,out zhkey);
            Expect(CascHash.BytesEqual(chinese,store.ReadManifest("vfs-73")) && !CascHash.BytesEqual(enkey,zhkey),"dynamic index");
            var changed=BuildUpdatedBuildInfo(store,new string('a',32),en,zh);
            var expected=body.Replace(store.BuildKey,new string('a',32)).Replace("x enUS text?","x zhCN text?");
            Expect(changed.SequenceEqual(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(expected))),"only build and text tags");
            var clone=(byte[])top.Clone();
            int offset=Encoding.ASCII.GetString(clone).IndexOf(en.Path,StringComparison.Ordinal);
            Encoding.ASCII.GetBytes(zh.Path).CopyTo(clone,offset);
            Deny560(()=>TvfsBuilder.Branch(store,clone,zh,out zhkey),"duplicate route");
            Deny560(()=>TvfsBuilder.Branch(store,clone,en,out enkey),"missing route");
            var r=store.ReadManifest("root");
            var e=RootBuilder.Slots(r,en);var z=RootBuilder.Slots(r,zh);
            int id=e.Keys.Single();
            var key=Enumerable.Repeat((byte)7,16).ToArray();
            var edits=new Dictionary<int,byte[]>{{id,key}};
            var built=RootBuilder.Native(r,e,z,edits);
            Expect(CascHash.BytesEqual(BranchKeys(built,null,zh)[id],key) &&
                CascHash.BytesEqual(EnglishKeys(built,null)[id],EnglishKeys(r,null)[id]),"append zh-only");
            BitConverter.GetBytes(66u).CopyTo(r,28);
            var split=RootBuilder.Native(r,RootBuilder.Slots(r,en),RootBuilder.Slots(r,zh),edits);
            Expect(CascHash.BytesEqual(BranchKeys(split,null,zh)[id],key) &&
                CascHash.BytesEqual(EnglishKeys(split,null)[id],EnglishKeys(r,null)[id]),"split shared");
            var badRoot=(byte[])r.Clone();
            BitConverter.GetBytes(-1).CopyTo(badRoot,41);
            Deny560(()=>EnglishKeys(badRoot,null),"descending id");
            badRoot=(byte[])r.Clone();
            BitConverter.GetBytes(9).CopyTo(badRoot,12);
            Deny560(()=>BranchKeys(badRoot,null,zh),"bad record count");
            BitConverter.GetBytes(-1).CopyTo(r,24);
            Deny560(()=>RootBuilder.Slots(r,zh),"negative group");
            File.WriteAllBytes(file,changed);
            using(var now=CascStoreReader.Header(root)){
                Expect(LanguageBranch.Read(now.Tags)==zh,"new tag");
                var back=BuildUpdatedBuildInfo(now,store.BuildKey,zh,en);
                Expect(before.SequenceEqual(back),"byte restore");
            }
        }
        File.WriteAllBytes(file,original);
        Console.WriteLine("OK vfs-73, ROOT split, missing and duplicate routes, BOM/CRLF/speech");
    }
    static void CheckAssets(string root,string pkg){
        var app=new Installer(root,pkg,null){TextOnly=true};
        var other=new Installer(root,pkg,null){TextOnly=true};
        app.BeginMemo();other.BeginMemo();other.EnableNativeLab();
        Expect(app.AssetPath!=other.AssetPath && app.AssetScope()!=other.AssetScope(),"scopes");
        var b=new byte[244];Encoding.ASCII.GetBytes("WDC5").CopyTo(b,0);b[200]=1;b[168]=1;
        byte[] ck,ek;var blob=BlteCodec.Encode(b,out ck,out ek);
        var k=app.AssetKey("db",982459,ck);
        app.Remember(k,new CascRecord{Blob=blob,CKey=ck,EKey=ek,RawSize=b.Length});
        byte[] script=Encoding.UTF8.GetBytes("return true");
        var encoded=BlteCodec.Encode(script,out ck,out ek);
        var good=new CascRecord{Blob=encoded,CKey=ck,EKey=ek,RawSize=script.Length};
        var host=app.AssetKey("ui",5613055,ck);
        var wrongType=app.AssetKey("cross",21,ck);
        var bad=app.AssetKey("db",22,ck);
        app.Remember(host,good,1,1);
        app.Remember(wrongType,good);
        app.Remember(bad,new CascRecord{Blob=new byte[]{0},CKey=ck,EKey=ek,RawSize=19});
        app.SaveAssets();
        app.LoadAssets();
        Asset a;
        Expect(app.Reuse(k,out a,false),"valid pack");
        Expect(app.Reuse(host,out a,false,true,true),"ui ok");
        Expect(!app.Reuse(host,out a,false,false,true) && !app.Reuse(host,out a,false,true,false),"ui metadata");
        Expect(!app.Reuse(wrongType,out a,false),"cross texture");
        Expect(!app.Reuse(bad,out a,false),"optional bad cache");
        other.LoadAssets();Expect(!other.Reuse(k,out a),"cold native");
        Directory.CreateDirectory(other.P(other.AssetPath));
        foreach(var name in new[]{"pack.dat","assets.bin"})
            File.Copy(app.P(app.AssetPath+name),other.P(other.AssetPath+name));
        other.LoadAssets();Expect(!other.Reuse(k,out a),"moved authenticated pack");
        other.Remember(k,app.assetIndex[k].Record(null));
        other.SaveAssets();other.LoadAssets();
        Expect(other.assetIndex.ContainsKey(k) && !other.Reuse(k,out a),"authenticated wrong-header cache");
        var scope=other.AssetScope();
        other.official=LanguageBranch.Chinese;
        Expect(other.AssetScope()!=scope && !File.Exists(other.P(other.AssetPath+"assets.bin")),"official language");
        app.PluginLocale=!app.PluginLocale;
        app.LoadAssets();Expect(!app.Reuse(k,out a,false),"option change");
        Console.WriteLine("OK DPAPI moved pack, wrong table locale, option and source isolation");
    }
    static void CheckReceipt(string root,string pkg){
        var en=new Installer(root,pkg,null){TextOnly=true,AllowNoDonor=true};
        en.Run("smart");en.VerifyLive();
        Need(en.ReadState()=="installed","active");
        string file=en.P(en.PlanRel);
        byte[] old=File.ReadAllBytes(file);
        string original=Encoding.UTF8.GetString(old);
        var row="LOCALE|enUS|enUS|enUS";
        string forged=original.Replace(row,"LOCALE|enUS|enUS|zhCN").Replace("5.6.1/enUS/enUS/enUS/","5.6.1/enUS/enUS/zhCN/");
        foreach(string bad in new[]{original.Replace(row,""),original.Replace(row,row+"\n"+row),
            original.Replace(row,"LOCALE|enUS|zhCN|enUS"),original.Replace(row,"LOCALE|enUS|enUS|zhCN"),forged}){
            try{
                File.WriteAllText(file,bad,new UTF8Encoding(false));
                Deny560(()=>en.LoadPlan(),"forged plan");
            }finally{File.WriteAllBytes(file,old);}
        }
        var exp=new Installer(root,pkg,null){TextOnly=true,AllowNoDonor=true};
        exp.EnableNativeLab();
        Expect(exp.EntryForWindow(true)==EntryMode.Upgrade,"switch offer");
        var data=Directory.GetFiles(Path.Combine(root,"Data/data")).Concat(new[]{Path.Combine(root,Build),file}).ToDictionary(p=>p,CascHash.Sha256File);
        Deny560(()=>exp.Run("smart"),"insufficient native baseline");
        Expect(data.All(kv=>CascHash.Sha256File(kv.Key)==kv.Value),"old overlay preserved");
        en.VerifyLive();en.Run("restore");
        Expect(!en.Installed,"restore");
        Console.WriteLine("OK transactional language binding, incomplete candidate keeps working enUS");
    }
    internal static void CheckLocaleCases(string path){
        Expect(File.Exists(".owner") && !Directory.Exists(path),"isolated");
        var package=Path.GetFullPath("fixture.pkg");
        CheckLanguages();
        var root=LocaleFixture.Make(path,1,true);
        CheckDirs(root);
        CheckAssets(LocaleFixture.Make(Path.Combine(path,"cache"),1),package);
        CheckReceipt(root,package);
        string alt=LocaleFixture.Make(Path.Combine(path,"alt"),1,true);
        string info=Path.Combine(alt,Build);
        byte[] before=File.ReadAllBytes(info);
        File.WriteAllText(info,File.ReadAllText(info).Replace("enUS text?","zhCN text?"),new UTF8Encoding(false));
        using(var store=CascStoreReader.Header(alt)){
            var en=new Installer(alt,package,null);
            Deny560(()=>en.Baseline(store),"single english writer on zhCN");
            en.pairedReader=true;
            Expect(en.Baseline(store)==LanguageBranch.Chinese,"paired read from zhCN baseline");
        }
        File.WriteAllBytes(info,before);
        var request=new Installer(alt,package,null){TextOnly=true,AllowNoDonor=true,Requested=EntryMode.Fresh};
        request.SelectDual(true);
        request.Run("smart");
        Expect(!request.DualSelected && request.Result.Contains("已切换兼容汉化"),"first native fallback");
        var running=new Installer(alt,package,null);
        running.VerifyLive();
        running.Run("restore");
        Expect(!running.Installed && before.SequenceEqual(File.ReadAllBytes(info)),"fallback clean restore");
        var bad=new Installer(root,package,null);
        File.WriteAllText(Path.Combine(root,"_forever_/Wow.exe"),"real-like");
        Deny560(()=>bad.EnableNativeLab(),"real executable");
        Console.WriteLine("OK "+assertions+" assertions");
    }
}
#endif
