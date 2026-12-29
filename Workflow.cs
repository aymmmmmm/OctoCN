using System;
using System.IO;
using System.Linq;
using System.Text;

internal sealed partial class Installer {
    internal EntryMode? Requested;
    internal bool ChangeSource;
    internal EntryMode InstalledMode(bool setup){
        var plan=LoadPlan();
        Need(plan.Release==null || plan.Release.StartsWith("5.5.13/",StringComparison.Ordinal) || plan.ExplicitLocale,"请使用对应版本或更高版本的汉化器。");
        Finding="";
        try{VerifyBackupFiles(plan);}
        catch(InvalidOperationException ex){
            Finding=ex.Message+"。请保留现有文件，找回相同事务的备份或导出诊断。不要混用其他版本备份。";
            return EntryMode.Mixed;
        }
        var owner=LiveOwner(plan);
        if(owner==BuildOwner.Conflict){Finding=Foreign(Build);return EntryMode.Mixed;}
        if(owner==BuildOwner.Updated)return setup?EntryMode.Update:EntryMode.Manager;
        bool lost=owner==BuildOwner.Original;
        if(lost)Finding="官方构建指针已恢复。";
        foreach(var kv in plan.NewFiles){
            if(kv.Key==Build)continue;
            if(!File.Exists(P(kv.Key))){lost=true;Finding=kv.Key+" 缺失。";continue;}
            var digest=CheckedHash(kv.Key);
            if(digest==kv.Value)continue;
            string original;
            if(IsIndex(kv.Key) && plan.OrigFiles.TryGetValue(kv.Key,out original) && digest==original){
                lost=true;Finding=kv.Key+" 已恢复原版。";continue;
            }
            if(IsVolume(kv.Key)){
                try{ProveOverlay(plan,kv.Key,digest);}
                catch(InvalidOperationException ex){Finding=ex.Message;return EntryMode.Mixed;}
                lost=true;Finding=kv.Key+" 内容变化，核验后将备份隔离。";continue;
            }
            Finding=Foreign(kv.Key);return EntryMode.Mixed;
        }
        if(lost)return EntryMode.Lost;
        if(setup && (ChangeSource || plan.Release!=OutputId(Map.PayloadSha256,Map.RulesHash,Map.CodeHash,plan.BaseLanguage,target))){
            return EntryMode.Upgrade;
        }
        return EntryMode.Active;
    }

    // Verify everything available before retiring an existing transaction. An
    // upgrade can end on a verified English baseline, never an untracked overlay.
    void CheckMigration(){
        CheckSpace();
        ReadNative();
        if(!TextOnly){
            Need(!String.IsNullOrWhiteSpace(Donor),"请先选择贴图来源。");
            string dir=Path.GetFullPath(Donor).TrimEnd('\\');
            CheckTree(dir);
            Need(!File.Exists(Path.Combine(dir,".octo-forever")) && Directory.Exists(Path.Combine(dir,"Data","data")),
                 "战网资源目录不可用，请重新选择或关闭贴图选项。");
            using(var reader=new CascStoreReader(dir,true)){}
        }
        if(Partial)CheckAddonIntact();
    }
    void SmartInstall(){
        var mode=EntryForWindow(true);
        Need(!Requested.HasValue || mode==Requested.Value,"文件状态已变化，请核对新的操作提示。");
        Need(mode==EntryMode.Active || mode==EntryMode.Lost || mode==EntryMode.Upgrade ||
             mode==EntryMode.Fresh || mode==EntryMode.Addon || mode==EntryMode.Interrupted ||
             mode==EntryMode.Update,"当前状态不允许自动合入，请先核对文件。");
        if(mode==EntryMode.Active){InspectOnly();return;}
        CheckNoDownloads();
        bool retired=false;
        if(mode==EntryMode.Interrupted){
            string phase=ReadState();
            // A user who asked for English must never get a silent reinstall.
            if(phase=="restoring"){Restore();return;}
            CheckMigration();
            Restore();retired=true;
            mode=EntryForWindow(true);
            Need(mode!=EntryMode.Interrupted,"已撤回中断的步骤，请继续核对上一笔事务。");
        }
        if(mode==EntryMode.Lost || mode==EntryMode.Upgrade){
            PrepareReplacement(mode,false);
        }else if(mode==EntryMode.Update){
            RootCheck();CheckMigration();PrepareUpgrade();
            // A small official update may leave our last data.NNN beyond its
            // highest active archive. Retire only a proven unreferenced orphan.
            using(var live=new CascStoreReader(Root,false)){
                VerifySnapshot(live,upgrade);
                var extras=VolumeLayout.Extra(P("Data/data"),Layout(live).Last);
                if(extras.Count!=0){
                    foreach(var v in extras)Need(upgrade.Retired.ContainsKey(VolPath(v)),
                        "新版资源旁存在归属不明的分卷，请先完成官方校验。");
                    retired=true;
                }
            }
            upgrade=null;
            if(retired){Restore();Need(!Installed,"跨阶段清理尚未完成。");}
        }
        Idle();CheckNoDownloads();
        try{AutoInstall();}
        catch(Exception ex){
            if(!retired || Installed)throw;
            throw new InvalidOperationException("已撤回旧记录，中文未安装。请重新检查当前文件。\n"+ex.Message,ex);
        }
    }
}
