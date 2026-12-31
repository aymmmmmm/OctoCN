using System;
using System.IO;

internal sealed class TaskRunner {
    internal string Kind,Root,Source,Donor,Export,Failure;
    internal bool Maps,Addons,Changed,Continuing,Missing;
    internal int Font,GamePid;
    internal EntryMode Mode;
    internal string Result,LaunchStage,Preference;
    internal bool WroteOptions,Started;
    Installer app;
    internal bool ResidualHint {get{return app!=null && app.NeedsRestore && (Mode==EntryMode.Fresh || Mode==EntryMode.Addon);}}
    internal string Failed(Exception ex){
        if(Kind=="export" || Kind=="play" || Kind=="entry")return Failure;
        return app==null?Kind+" "+ex.GetType().Name+" "+Installer.ErrorCategory(ex.Message):app.DiagnosticSnapshot(Kind,ex);
    }
    internal TaskRunner(Hub h,string kind){
        Root=h.Root;Source=h.Package;Kind=kind;Font=h.FontChoice;
        Maps=h.Maps;Addons=h.Addons;Donor=h.Donor;Changed=h.Changed;Failure=h.Failure;
        Mode=h.Mode;
    }
    internal void Run(Action<int,string> progress,Func<string,bool> ask){
        app=new Installer(Root,Source,progress);
        if(Kind=="play"){
            app.Run("play");LaunchStage=app.Stage;Preference=app.Preference;
            Started=LaunchStage=="game-started" || LaunchStage=="game-running";
            GamePid=app.GamePid;
            Result=app.Result;return;
        }
        if(Kind=="export"){
            app.ExportDiagnostic(Export,Failure);
            Result="已在本机保存诊断报告。";return;
        }
        if(Kind=="restore" || Kind=="residual"){
            app.ResidualOnly=Kind=="residual";
            app.ManageShortcut=!app.ResidualOnly;
            app.Run("restore");Result=app.Result;Failure="";return;
        }
        app.FollowInstalled=true;
        bool install=Kind=="install";
        // Explicit reinstall and modified options both use the transaction-backed
        // replacement path. A launch never waits for this full preview.
        app.ChangeSource=install || Changed;
        var state=app.EntryForWindow(true);
        Continuing=state==EntryMode.Interrupted && app.RestoringNow();
        Mode=state;
        if(Kind=="entry"){
            if(state!=EntryMode.Active){Result=ClientFolders.Guidance(state);return;}
            app.ManageShortcut=true;app.Run("entry");Result=app.Result;return;
        }
        if(Kind=="scan"){
            Missing=state==EntryMode.Active && app.MissingEntry();
            Result=ClientFolders.Guidance(state)+"\r\n"+app.Finding+app.HistorySummary();
            return;
        }
        if(state==EntryMode.Invalid || state==EntryMode.Download || state==EntryMode.Conflict ||
            state==EntryMode.Legacy || state==EntryMode.Mixed || (Continuing && install) ||
            (state==EntryMode.Interrupted && !install)){
            Result=ClientFolders.Guidance(state)+"\r\n"+app.Finding;return;
        }
        string art=Donor;
        if(Maps && String.IsNullOrWhiteSpace(art)){
            try{art=ClientFolders.DetectDonor(Root);}catch(IOException){}catch(UnauthorizedAccessException){}
        }
        app.Donor=Maps && !String.IsNullOrWhiteSpace(art)?art:null;
        // A missing donor is different from explicitly removing the maps.
        // CheckOptionalArt keeps healthy installed textures in that case.
        app.TextOnly=!Maps;
        app.AllowNoDonor=true;app.FontMode=Font;app.PluginLocale=Addons;
        app.ChooseAutomatically(state,install);app.ManageShortcut=install;
        if(install)app.ConfirmRetry=message=>ask(message);
        app.Run(install?"smart":"inspect");
        Result=app.Result;
        if(install || app.Observation!="" || Failure=="")Failure=app.DiagnosticSnapshot(Kind,null);
        WroteOptions=install && !app.Unsupported && app.EntryForWindow(true,true)==EntryMode.Active;
    }
}
