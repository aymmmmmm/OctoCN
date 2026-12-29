using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Linq;

internal sealed partial class Installer {
    internal bool DualSelected {get{return NativeLab;}}
    internal bool FollowInstalled;
    // The UI has no language switch. Opening or checking a previous installation
    // follows its journal. New installations and upgrades prefer both branches.
    internal void ChooseAutomatically(EntryMode mode,bool applying){
        FollowInstalled=!applying;
        if(applying)SelectDual(true);
        if(applying)Requested=mode;
    }
    internal void SelectDual(bool enabled){
        FollowInstalled=false;
        if(enabled){
#if TEST && OFFLINE_LAB
            EnableNativeLab();
#elif DUAL_LOCALE
            target=LanguageBranch.Chinese;
#else
            throw new InvalidOperationException("此构建未包含双分支。");
#endif
        }else target=LanguageBranch.English;
    }
    // The profile belongs to this transaction only. Never edit a shared WTF,
    // previous standalone profile, portal, or launcher preference.
    internal static byte[] ProfileData(byte[] source){
        if(source.Length>1024*1024 || Array.IndexOf(source,(byte)0)>=0)
            throw new InvalidDataException("配置文件编码或大小不支持。");
        var enc=new UTF8Encoding(false,true);
        string text=enc.GetString(source);
        string bom=text.StartsWith("\uFEFF",StringComparison.Ordinal)?"\uFEFF":"";
        text=text.Substring(bom.Length);
        string nl=text.Contains("\r\n")?"\r\n":text.Contains("\n")?"\n":text.Contains("\r")?"\r":"\r\n";
        var lines=new StringBuilder(bom);
        var key=new Regex(@"^[ \t]*SET[ \t]+(?:textLocale|audioLocale)(?=[ \t=]|$)",
                          RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        foreach(Match match in Regex.Matches(text,@"[^\r\n]*(?:\r\n|\r|\n|$)")){
            string line=match.Value.TrimEnd('\r','\n');
            if(!key.IsMatch(line))lines.Append(match.Value);
        }
        if(lines.Length>bom.Length && lines[lines.Length-1]!='\n' && lines[lines.Length-1]!='\r')lines.Append(nl);
        lines.Append("SET textLocale \"zhCN\"").Append(nl).Append("SET audioLocale \"enUS\"").Append(nl);
        return enc.GetBytes(lines.ToString());
    }
    string SaveProfile(){
        if(!NativeLab)return "";
        try{
            string src=P("_forever_/WTF/Config.wtf");
            var info=new FileInfo(src);
            if(info.Exists && info.Length>1024*1024)throw new InvalidDataException();
            var bytes=ProfileData(info.Exists?File.ReadAllBytes(src):new byte[0]);
            string file=BackupDir+"zhCN.wtf";
            Atomic(file,bytes,false);
            return "已准备中文启动配置。\r\n";
        }catch(Exception ex){
            if(!OptionalFailure(ex))throw;
            return "未生成配置副本，启动时将重新准备。\r\n";
        }
    }
    static bool OptionalFailure(Exception ex){
        return ex is IOException || ex is InvalidDataException || ex is InvalidOperationException ||
               ex is UnauthorizedAccessException || ex is ArgumentException || ex is FormatException ||
               ex is NotSupportedException || ex is OverflowException || ex is System.Security.SecurityException;
    }
    bool artUnavailable,artChecked;
    void WithoutArt(string why){
        artUnavailable=true;
        TextOnly=AllowNoDonor=true;
        Donor=null;
        riskNote+=why+"。已跳过可选来源，继续使用内置汉化。\r\n";
    }
    void CheckOptionalArt(){
        if(TextOnly || artChecked)return;
        artChecked=true;
        if(String.IsNullOrWhiteSpace(Donor)){WithoutArt("未指定可选贴图");return;}
        try{
            string dir=Path.GetFullPath(Donor).TrimEnd('\\');
            CheckTree(dir);
            Need(!String.Equals(dir,Root,StringComparison.OrdinalIgnoreCase) &&
                 !File.Exists(Path.Combine(dir,".octo-forever")) && File.Exists(Path.Combine(dir,Build)) &&
                 Directory.Exists(Path.Combine(dir,"Data","data")),"战网目录不可用。");
            using(var reader=new CascStoreReader(dir,true)){}
        }catch(Exception ex){
            if(!OptionalFailure(ex))throw;
            WithoutArt("战网目录或索引不可用");
        }
    }
    void PreserveArt(System.Collections.Generic.List<string> candidate){
        if(replacement==null || !replacement.Healthy || (TextOnly && !artUnavailable))return;
        var existing=replacement.Prior.EnglishChecks.Count>0?replacement.Prior.EnglishChecks:replacement.Prior.Checks;
        if(existing.Count==0)return;
        var ids=new System.Collections.Generic.HashSet<string>(candidate.Where(s=>s.StartsWith("RESOURCE|texture|")).Select(s=>s.Split('|')[2]));
        if(existing.Any(s=>s.StartsWith("RESOURCE|texture|") && !ids.Contains(s.Split('|')[2])))
            throw new InvalidOperationException("新来源不能覆盖当前贴图，已保留现有中文。可更换来源或取消勾选贴图后继续。");
    }

    // A failed experimental candidate must not convert a clean first install
    // into a permanent error. Retry only from the exact same clean baseline.
    bool InstallSelected(){
        if(!NativeLab || (Requested!=EntryMode.Fresh && Requested!=EntryMode.Addon) || EntryForWindow(true)!=Requested){SmartInstall();return false;}
        string prior=CascHash.Sha256File(P(Build));
        try{SmartInstall();return false;}
        catch(Exception ex){
            if(!OptionalFailure(ex) || HasSwitch || HasPending || Installed || NeedsRestore ||
               EntryForWindow(true)!=Requested || CascHash.Sha256File(P(Build))!=prior)throw;
            using(var baseline=CascStoreReader.Header(Root)){
                if(LanguageBranch.Read(baseline.Tags)!=Reference)throw;
            }
            Idle();CheckNoDownloads();
            var fallback=new Installer(Root,source,progress){TextOnly=TextOnly,AllowNoDonor=AllowNoDonor,
                Donor=Donor,FontMode=FontMode,PluginLocale=PluginLocale,Requested=this.Requested,ConfirmRetry=ConfirmRetry,retryVolumes=outputs};
            progress(1,"原生候选未生效，已核对原版，继续兼容安装…");
            fallback.Run("smart");
            target=Reference;
            Unsupported=false;
            Result=riskNote+"原生候选未生效，已切换兼容汉化。"+ex.Message+"\r\n"+fallback.Result+recoveryNote;
            // The successful inner Run already saved its current digests,
            // swept journals and reported the markers. Do not overwrite it.
            return true;
        }
    }
}
