#if TEST && OFFLINE_LAB && SEALED_LAB
using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Threading;

internal static class LabRelease {
    public static int Main(string[] args){
        Console.OutputEncoding=new UTF8Encoding(false);
        if(args.Length==0 || args.Length==1 && args[0]=="--help"){
            Console.WriteLine("OctoCN 5.6 原生简中离线审计。请使用随附的 lab_runner.py 生成专属副本。此工具没有玩家安装入口。");
            return 0;
        }
        try{
            Installer.OfflineOnly(args);
            return 0;
        }catch(Exception ex){
            Console.WriteLine("离线审计未通过。"+ex.Message);
            return 1;
        }
    }
}
internal sealed partial class Installer {
    static bool HexToken(string value,int size){
        return Regex.IsMatch(value,@"\A[a-f0-9]{"+size+@"}\z",RegexOptions.CultureInvariant);
    }
    static void LockedInput(string path){
        CheckTree(path);
        var lines=new Dictionary<string,string>(StringComparer.Ordinal);
        using(var f=typeof(Installer).Assembly.GetManifestResourceStream("base.sha256"))
        using(var r=new StreamReader(f,Encoding.ASCII)){
            while(!r.EndOfStream){
                string[] kv=r.ReadLine().Split('|');
                Need(kv.Length==2 && HexToken(kv[1],64),"基线清单不完整。");
                lines.Add(kv[0],kv[1]);
            }
        }
        Need(lines.Count==121 && lines.ContainsKey(Build),"基线文件数量不匹配。");
        foreach(var kv in lines){
            string p=Path.GetFullPath(Path.Combine(path,kv.Key));
            Need(p.StartsWith(path+"\\",StringComparison.OrdinalIgnoreCase),"基线路径错误。");
            CheckTree(p);
            Need(File.Exists(p) && CascHash.Sha256File(p)==kv.Value,"隔离副本不符合 70938 prod20 基线 "+kv.Key);
        }
        var data=Path.Combine(path,"Data","data");
        Need(Directory.GetFiles(data).Length==119 && Directory.GetDirectories(data).Length==0,"副本含多余分卷或索引。");
        Need(!Directory.Exists(Path.Combine(path,Store)),"只接收从未安装的隔离副本。");
    }
    internal static void OfflineOnly(string[] args){
        Need((args.Length==2 || args.Length==4 && args[2]=="--art") &&
            args[0]=="--fixture" && HexToken(args[1],16),"请使用 lab_runner.py。拒绝游戏路径或其他参数。");
        var tmp=Path.GetFullPath(Path.GetTempPath()).TrimEnd('\\');
        var parent=Path.Combine(tmp,"Octo56-"+args[1]);
        var path=Path.Combine(parent,"original");
        var scratch=new DirectoryInfo(Environment.CurrentDirectory);
        Need(scratch.Parent!=null && scratch.Parent.FullName.Equals(tmp,StringComparison.OrdinalIgnoreCase) &&
            Regex.IsMatch(scratch.Name,@"\AOcto56-audit-[a-f0-9]{12}\z") && File.Exists(".owner") &&
            scratch.Name=="Octo56-audit-"+File.ReadAllText(".owner") &&
            Directory.GetFileSystemEntries(scratch.FullName).Length==1,"缺少专用工作目录。");
        CheckTree(scratch.FullName);CheckTree(path);
        Need(File.Exists(Path.Combine(parent,".owner")) && File.ReadAllText(Path.Combine(parent,".owner"))==args[1] &&
             !Directory.Exists(Path.Combine(parent,"donor")),"测试目录归属无法确认。");
        using(var gate=new Mutex(false,@"Local\OctoCN56Offline_"+args[1])){
            if(!gate.WaitOne(0))throw new IOException("该副本仍在使用。");
            try{
                var probe=Pack(path,"zhCN");
                probe.AssertLabFixture();
                Console.WriteLine("正在核对 121 个基线文件。不会启动游戏。");
                LockedInput(path);
                if(args.Length==4){
                    string art=Path.GetFullPath(args[3]);
                    Need(!art.StartsWith(parent+"\\",StringComparison.OrdinalIgnoreCase) &&
                        !File.Exists(Path.Combine(art,".octo-forever")),"请选择独立的可选资源目录。");
                    CopyLabDonor(new[]{path,art},probe.ReadNative());
                    File.WriteAllText("use-donor","verified");
                }
                Trial(new[]{path,"enUS","zhCN","enUS"});
                Console.WriteLine("仅通过离线核验，官方 Play、GetLocale 和实机稳定性待验。");
            }finally{gate.ReleaseMutex();}
        }
    }
}
#endif
