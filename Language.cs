using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

// ROOT bits, top-level TVFS names and WDC5 locale IDs belong to different
// formats. A build has a source, a reference dictionary and an output branch.
internal sealed class LanguageBranch {
    internal readonly string Code,Path;
    internal readonly uint RootBit,Table;
    LanguageBranch(string code,uint mask,uint table){
        Code=code;RootBit=mask;Table=table;Path=mask.ToString("X8")+"00000000";
    }
    internal static readonly LanguageBranch English=new LanguageBranch("enUS",2u,1u);
    internal static readonly LanguageBranch Chinese=new LanguageBranch("zhCN",64u,16u);
    internal static LanguageBranch Parse(string code){
        if(code=="enUS")return English;
        if(code=="zhCN")return Chinese;
        throw new InvalidDataException("未识别的文本语言，已保留原版。");
    }
    static readonly Regex TextTag=new Regex(@"(?<![A-Za-z0-9_])(?<lang>[a-zA-Z]{4})[ \t]+text(?=[?: \t]|$)",RegexOptions.CultureInvariant);
    static readonly Regex VoiceTag=new Regex(@"(?<![A-Za-z0-9_])(?<lang>[a-zA-Z]{4})[ \t]+speech(?=[?: \t]|$)",RegexOptions.CultureInvariant);
    internal static LanguageBranch Read(string tags){
        var all=TextTag.Matches(tags??"");
        if(all.Count!=1)throw new InvalidDataException("构建文本语言缺失或重复，已停止写入。");
        return Parse(all[0].Groups["lang"].Value);
    }
    internal static void CheckSpeech(string tags){
        var all=VoiceTag.Matches(tags??"");
        if(all.Count>1 || (all.Count==1 && all[0].Groups["lang"].Value!="enUS"))
            throw new InvalidDataException("双分支模式只保留英文语音。");
    }
    internal static void EditTags(byte[] bytes,int begin,int end,LanguageBranch expected,LanguageBranch next){
        var tags=Encoding.ASCII.GetString(bytes,begin,end-begin);
        if(Read(tags)!=expected)throw new InvalidDataException("原版语言标签变化。");
        if(expected==next)return;
        CheckSpeech(tags);
        var token=TextTag.Match(tags).Groups["lang"];
        Encoding.ASCII.GetBytes(next.Code).CopyTo(bytes,begin+token.Index);
    }
}

internal sealed partial class Installer {
    static readonly LanguageBranch Reference=LanguageBranch.English;
    LanguageBranch official=LanguageBranch.English;
    // This private reader builds the paired enUS route from the already
    // validated parent snapshot. It is never a selectable installation mode.
    bool pairedReader;
    LanguageBranch target=LanguageBranch.English;
    bool NativeLab {get{return target==LanguageBranch.Chinese;}}
#if TEST && OFFLINE_LAB
    // This method and its caller are absent from the player executable.
    internal void EnableNativeLab(){
        AssertLabFixture();
        target=LanguageBranch.Chinese;
    }
    void AssertLabFixture(){
        var canonical=Path.GetFullPath(Root).TrimEnd('\\');
        var tmp=Path.GetFullPath(Path.GetTempPath()).TrimEnd('\\')+"\\";
        Need(canonical.StartsWith(tmp,StringComparison.OrdinalIgnoreCase),"仅限隔离目录。");
        CheckTree(canonical);
        var folder=new DirectoryInfo(canonical);
        bool owned=false;
        while(folder!=null && folder.FullName.StartsWith(tmp,StringComparison.OrdinalIgnoreCase)){
            if((folder.Name.StartsWith("Octo56-") || folder.Name.StartsWith("octocn-code-")) &&
               File.Exists(Path.Combine(folder.FullName,".owner")) &&
               folder.Name.EndsWith("-"+File.ReadAllText(Path.Combine(folder.FullName,".owner")),StringComparison.Ordinal)){
                owned=true;break;
            }
            folder=folder.Parent;
        }
        Need(owned && new FileInfo(P("_forever_/Wow.exe")).Length==7 &&
             File.ReadAllText(P("_forever_/Wow.exe"))=="fixture" && File.ReadAllText(P(".octo-forever"))=="fixture" &&
             !Directory.Exists(P("_forever_/WTF")) && !Directory.Exists(P("_forever_/Interface")),"未找到隔离测试标记。");
    }
#endif
    LanguageBranch Baseline(CascStoreReader s){
        var b=LanguageBranch.Read(s.Tags);
        if(b!=Reference || NativeLab){
#if TEST && OFFLINE_LAB
            Need(NativeLab || pairedReader,"兼容模式仅接受英文原版。");
            AssertLabFixture();
            LanguageBranch.CheckSpeech(s.Tags);
#elif DUAL_LOCALE
            Need(NativeLab || pairedReader,"当前官方基底为中文，请选择双分支模式。");
            LanguageBranch.CheckSpeech(s.Tags);
#else
            throw new InvalidOperationException("兼容版只处理 enUS 原版。已保留现有构建。");
#endif
        }
        return b;
    }
    void SelectBaseline(CascStoreReader s){
        official=Baseline(s);
        LoadAssets();
    }
    static string Scope(LanguageBranch b,LanguageBranch t){
        return b.Code+"/"+Reference.Code+"/"+t.Code;
    }
    internal static string OutputId(string payload,string rules,string code,LanguageBranch b,LanguageBranch t){
        return "5.6.4/"+Scope(b,t)+"/"+CascHash.Hex(HashText(payload+"/"+rules+"/"+code));
    }
    // A launcher-only upgrade must not force a rebuild of a known 5.6.2 pair.
    // Compare the complete old compiler fingerprint, current payload and current rules.
    const string PreviousPairCode="5cb8bad29013495e7ddd79c33298f819b12fd0e0859538e89b629fc80a6e4f10";
    static string PreviousPairId(LanguageBranch b){
        return "5.6.2/"+Scope(b,LanguageBranch.Chinese)+"/"+CascHash.Hex(HashText(
            Map.PayloadSha256+"/"+Map.RulesHash+"/"+PreviousPairCode));
    }
    const string Pair563Code="dd55265f8ef2bfecde4f3aa499599c2d28fe5eddf348b6e4bf457dc4fdbc55f4";
    static string Pair563Id(LanguageBranch b){
        return "5.6.3/"+Scope(b,LanguageBranch.Chinese)+"/"+CascHash.Hex(HashText(
            Map.PayloadSha256+"/"+Map.RulesHash+"/"+Pair563Code));
    }
    bool CompatiblePair(TransactionPlan p){
        return NativeLab && p.OutputLanguage==LanguageBranch.Chinese && p.ExplicitLocale &&
            p.EnglishChecks.Count>0 && p.PairSeal!=null && (p.Release==PreviousPairId(p.BaseLanguage) || p.Release==Pair563Id(p.BaseLanguage));
    }
    string ReleaseId { get{return OutputId(Map.PayloadSha256,Map.RulesHash,Map.CodeHash,official,target);} }
    string LocaleRow { get{return "LOCALE|"+official.Code+"|"+Reference.Code+"|"+target.Code;} }
    void ValidateLanguages(TransactionPlan plan){
        bool expectPair=plan.Release!=null && (plan.Release.StartsWith("5.6.1/",StringComparison.Ordinal) || plan.Release.StartsWith("5.6.2/",StringComparison.Ordinal) || plan.Release.StartsWith("5.6.3/",StringComparison.Ordinal) || plan.Release.StartsWith("5.6.4/",StringComparison.Ordinal)) &&
            plan.OutputLanguage==LanguageBranch.Chinese;
        if(expectPair && (plan.PatchKey!=null || plan.NewFiles.Count>0 || plan.PairSeal!=null)){
            Need(plan.EnglishChecks.Count>0 && plan.PairSeal=="PAIR|"+plan.EnglishChecks.Count+"|"+
                 CascHash.Hex(HashText(String.Join("\n",plan.EnglishChecks))),"兼容分支清单缺失或损坏。");
        }else Need(plan.PairSeal==null && plan.EnglishChecks.Count==0,"事务与兼容记录不一致。");
        if(plan.Release==null || !plan.Release.StartsWith("5.6.",StringComparison.Ordinal)){
            Need(!plan.ExplicitLocale,"旧事务不能带有 5.6 语言字段。");
            return;
        }
        Need(plan.ExplicitLocale && plan.Release.Substring(5).StartsWith("/"+Scope(plan.BaseLanguage,plan.OutputLanguage)+"/",StringComparison.Ordinal) &&
             Regex.IsMatch(plan.Release,@"^5\.6\.[01234]/(enUS|zhCN)/enUS/(enUS|zhCN)/[a-f0-9]{64}\z"),"安装记录的构建语言或发布标识不完整。");
        if(plan.BaseLanguage!=Reference || plan.OutputLanguage!=Reference){
#if TEST && OFFLINE_LAB
            AssertLabFixture();
            Need(plan.OutputLanguage==LanguageBranch.Chinese,"不支持此实验方向。");
#elif DUAL_LOCALE
            Need(plan.OutputLanguage==LanguageBranch.Chinese,"中文基底记录缺少中文输出。");
#else
            throw new InvalidOperationException("检测到离线实验记录，已保留全部文件。");
#endif
        }
        if(plan.SameIndex && plan.NewFiles.Count>0 && !MetadataOnlyTest){
            string expected;
            Need(plan.PatchKey!=null && plan.NewFiles.TryGetValue(Build,out expected),"语言事务缺少目标构建。");
            if(!plan.OrigFiles.ContainsKey(Build) || !File.Exists(P(BackupDir+Build)) ||
               CascHash.Sha256File(P(BackupDir+Build))!=plan.OrigFiles[Build])return; // report via VerifyBackupFiles
            using(var baseline=CascStoreReader.Header(P(BackupDir))){
                Need(plan.BaseKey==baseline.BuildKey,"原版构建不符。");
                var candidate=BuildUpdatedBuildInfo(baseline,plan.PatchKey,plan.BaseLanguage,plan.OutputLanguage);
                Need(CascHash.Sha256Hex(candidate)==plan.NewFiles[Build],"语言与原版、目标构建记录不一致。");
            }
        }
    }
    static void VerifyBranchCore(CascStoreReader store,LanguageBranch branch){
        Need(LanguageBranch.Read(store.Tags)==branch,"原版构建语言与记录不符。");
        if(branch==LanguageBranch.Chinese)LanguageBranch.CheckSpeech(store.Tags);
        byte[] root=store.ReadManifest("root"),top=store.ReadManifest("vfs-root"),key;
        Need(root.Length>=24 && Encoding.ASCII.GetString(root,0,4)=="TSFM" &&
             BitConverter.ToInt32(root,8)==2,"原版 ROOT 无法验证，已保留事务。");
        var lang=TvfsBuilder.Branch(store,top,branch,out key);
        Need(lang.Length>=46 && Encoding.ASCII.GetString(lang,0,4)=="TVFS","原版语言目录异常。");
        int count=0;
        TvfsBuilder.WalkTvfsAny(lang,(name,p,c,a,b)=>{count++;});
        Need(count>0,"原版语言目录为空。");
        var enc=store.ReadManifest("encoding");
        Need(enc.Length>=22 && enc[0]=='E' && enc[1]=='N' && enc[2]==1,"原版编码清单异常。");
    }
    void VerifyBaseline(CascStoreReader s){VerifyBranchCore(s,Baseline(s));}
    // Pre-5.5 records have no locale metadata and always restore from English.
    static void VerifyEnglishCore(CascStoreReader s){VerifyBranchCore(s,LanguageBranch.English);}
}
