using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;

#if SEALED_LAB
[assembly: AssemblyTitle("OctoCN 5.6 原生简中离线测试")]
[assembly: AssemblyDescription("OctoWoW Forever enUS / zhCN experimental language resources")]
#else
[assembly: AssemblyTitle("OctoCN 简体中文安装工具 (5.7.0 汉化预览版 2)")]
[assembly: AssemblyDescription("OctoWoW Forever Dual Locale Experimental")]
#endif
[assembly: AssemblyVersion("5.7.0.0")]
[assembly: AssemblyFileVersion("5.7.0.0")]

// The picker describes the next action. Only the installer can approve a write.
internal enum EntryMode { Choose, Invalid, Download, Conflict, Legacy, Interrupted, Lost,
    Fresh, Addon, Active, Update, Upgrade, Mixed, Manager, Unsupported, Recheck }

internal sealed partial class Installer {
    internal bool SwitchPending {get{return HasSwitch;}}
    internal bool RestoringNow(){
        try{return HasSwitch?SwitchToEnglish():ReadState()=="restoring";}catch(Exception){return false;}
    }
    internal EntryMode EntryForWindow(bool setup,bool launch=false) {
        if(!File.Exists(P(".octo-forever")) || !Directory.Exists(P("Data/data")))return EntryMode.Invalid;
        if(DownloadPending())return EntryMode.Download;
        var markers=Recoverable.Where(d=>File.Exists(P(d+"/active.txt")) || File.Exists(P(d+"/pending.txt"))).ToArray();
        if(markers.Length>1 || File.Exists(P("OctoCN_70938/active.json")) ||
            LegacyStores.Except(Recoverable).Any(d=>File.Exists(P(d+"/active.txt")) || File.Exists(P(d+"/pending.txt"))))
            return EntryMode.Conflict;
        if(HasSwitch){
            if(markers.Length==1 && markers[0]!=Store)return EntryMode.Conflict;
            Finding=SwitchToEnglish()?"上次选择了还原英文。请继续完成还原。":"检测到升级中断。点「恢复安装」核对并恢复中文，或选择「还原英文」。";
            return EntryMode.Interrupted;
        }
        if(markers.Length==1 && markers[0]!=Store)return EntryMode.Legacy;
        if(HasPending || (Installed && ReadState()!="installed"))return EntryMode.Interrupted;
        if(!File.Exists(P(Build)) || !File.Exists(P("_forever_/Wow.exe")))return EntryMode.Invalid;
        if(Installed)return launch?EntryMode.Active:PreviewInstalled(setup);
        if(!setup)return EntryMode.Manager;
        return Partial?EntryMode.Addon:EntryMode.Fresh;
    }
}

internal static class ClientFolders {
    internal static string Normalize(string p) {
        p = p.Trim().Trim('"').TrimEnd('\\');
        if (p.EndsWith(@"\_forever_", StringComparison.OrdinalIgnoreCase)) p = Path.GetDirectoryName(p);
        return p;
    }

    internal static string NormalizeDonor(string p) {
        if (string.IsNullOrWhiteSpace(p)) return p;
        p = p.Trim().Trim('"').TrimEnd('\\');
        foreach (string sub in new[] { @"\_retail_", @"\_classic_", @"\_classic_era_", @"\_classic_titan_", @"\_ptr_", @"\Data" }) {
            if (p.EndsWith(sub, StringComparison.OrdinalIgnoreCase)) p = Path.GetDirectoryName(p);
        }
        return p;
    }

    internal static string DetectOcto(string exe) {
        var from = Path.GetDirectoryName(exe);
        if (File.Exists(Path.Combine(from, ".octo-forever"))) return from;
        var paths = DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed)
            .Select(d => Path.Combine(d.Name, "OctoWoW Forever"))
            .Concat(new[] { Path.Combine(from, "OctoWoW Forever"), Path.GetDirectoryName(from) })
            .Where(p => !string.IsNullOrEmpty(p) && File.Exists(Path.Combine(p, ".octo-forever")))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return paths.Count == 1 ? paths[0] : "";
    }

    internal static string DetectDonor(string octoFolder) {
        foreach (var drive in DriveInfo.GetDrives()) {
            if (drive.DriveType != DriveType.Fixed) continue;
            foreach (string rel in new[] { "World of Warcraft", @"Battle.net\World of Warcraft", @"Games\World of Warcraft", @"Program Files (x86)\World of Warcraft" }) {
                string dir = Path.Combine(drive.Name, rel);
                if (!string.Equals(dir, octoFolder, StringComparison.OrdinalIgnoreCase) &&
                    !File.Exists(Path.Combine(dir, ".octo-forever")) &&
                    Directory.Exists(Path.Combine(dir, "Data", "data")) &&
                    File.Exists(Path.Combine(dir, ".build.info"))) {
                    return dir;
                }
            }
        }
        return "";
    }

    internal static string Guidance(EntryMode state){
        switch(state){
            case EntryMode.Choose: return "请选择游戏根目录。";
            case EntryMode.Invalid: return "目录或安装记录无法读取。请检查路径及文件完整性，保留原备份。";
            case EntryMode.Download: return "下载文件刚刚变化或正在占用。请退出游戏和启动器，稍后重新检查。";
            case EntryMode.Conflict: return "多个活动记录或不支持的旧版记录。请保留备份，勿叠装或交叉还原。";
            case EntryMode.Legacy: return "检测到旧版活动记录。请先点「还原英文」，核对通过后再安装新版。";
            case EntryMode.Interrupted: return "检测到中断。将先撤回未完成步骤。还原中断时只继续还原。";
            case EntryMode.Lost: return "中文资源需要修复。点「修复中文」核对原版并重新合入。";
            case EntryMode.Mixed: return "无法确认资源归属。请查看下方原因，可导出诊断。";
            case EntryMode.Upgrade: return "中文内容或贴图来源已更改。升级前将完整暂存并验证。";
            case EntryMode.Active: return "已安装中文。「启动无限」优先通过官方组件直接启动，并尝试恢复简中配置。";
            case EntryMode.Update: return "检测到官方资源变化。更新中文会保留当前官方版本。";
            case EntryMode.Addon: return "已安装提示插件。可直接升级为简体中文，安装前会核对插件文件。";
            case EntryMode.Manager: return "这是还原工具。安装中文请使用完整安装包。";
            case EntryMode.Unsupported: return "当前资源不支持汉化安装。请查看检查结果，勿强行覆盖。";
            case EntryMode.Recheck: return "文件检查未通过。请按下方提示处理后重新检查。";
            default: return "可直接点「安装中文」，工具会先检查文件。已成功还原的玩家无需再还原。";
        }
    }

    internal static bool Local(string folder){
        return !String.IsNullOrEmpty(folder) && folder.Length>3 && folder.Length<=200 &&
            Char.IsLetter(folder[0]) && folder.Substring(1,2)==@":\" &&
            new DriveInfo(folder.Substring(0,3)).DriveType==DriveType.Fixed;
    }
}
