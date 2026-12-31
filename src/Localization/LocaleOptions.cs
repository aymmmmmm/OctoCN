using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Linq;

internal sealed partial class Installer {
    // Only a demonstrated difference in the optional language branch permits a retry.
    sealed class LocaleUnavailable : InvalidOperationException {
        internal LocaleUnavailable(string reason):base(reason){}
    }
    internal bool DualSelected {get{return NativeLab;}}
    internal bool FollowInstalled;
    // The UI has no language switch. Opening or checking a previous installation
    // follows its journal. New installations and upgrades prefer both branches.
    internal void ChooseAutomatically(EntryMode mode,bool applying){
        Requested=mode;
        FollowInstalled=!applying;
        if(applying || mode==EntryMode.Fresh || mode==EntryMode.Addon || mode==EntryMode.Update ||
           mode==EntryMode.Upgrade || mode==EntryMode.Lost)SelectDual(true);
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
    bool ProtectArt {get{return replacement!=null && replacement.Healthy && (!TextOnly || artUnavailable);}}
    void PreserveArt(System.Collections.Generic.List<string> candidate,bool native=false){
        if(!ProtectArt)return;
        var prior=replacement.Prior;
        // In a dual install each original binding must survive in its own branch.
        if(native && prior.EnglishChecks.Count==0)return;
        var existing=native || prior.EnglishChecks.Count==0?prior.Checks:prior.EnglishChecks;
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
        catch(LocaleUnavailable ex){
            firstAttempt=FailureInfo("install",ex);
            Phase("兼容分支前置复核");
            if(HasSwitch || HasPending || Installed || NeedsRestore ||
               EntryForWindow(true)!=Requested || CascHash.Sha256File(P(Build))!=prior)throw;
            using(var baseline=CascStoreReader.Header(Root)){
                if(LanguageBranch.Read(baseline.Tags)!=Reference)throw;
            }
            Idle();CheckNoDownloads();
            var fallback=new Installer(Root,source,progress){TextOnly=TextOnly,AllowNoDonor=AllowNoDonor,
                Donor=Donor,FontMode=FontMode,PluginLocale=PluginLocale,Requested=this.Requested,ConfirmRetry=ConfirmRetry,retryVolumes=outputs};
            progress(1,"原生候选未生效，已核对原版，继续兼容安装…");
            try{fallback.Run("smart");}
            finally{phase=fallback.phase;resources=fallback.resources;}
            target=Reference;
            Unsupported=false;
            Result=riskNote+"原生候选未生效，已切换兼容汉化。"+ex.Message+"\r\n"+fallback.Result+recoveryNote;
            // The successful inner Run already saved its current digests,
            // swept journals and reported the markers. Do not overwrite it.
            return true;
        }
    }
}
