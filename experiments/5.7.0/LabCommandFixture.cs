// Non-GUI isolation fixture. Only touches a generated scratch tree. No game,
// network, user folder, account, desktop, installed files or other processes.
using System;
using System.IO;
using System.Text;
using System.Linq;
internal static class FixtureCommand {
    public static int Main(string[] args){
        var work=new DirectoryInfo(Environment.CurrentDirectory);
        if(work.Name!="_piece" || work.Parent==null || work.Parent.Name!="sample 中文 client")return 11;
        var scope=work.Parent.Parent;
        if(scope==null || !scope.Name.StartsWith("Octo56-audit-") ||
            scope.Name!="Octo56-audit-"+File.ReadAllText(Path.Combine(scope.FullName,".owner")))return 12;
        string game=Path.Combine(work.Parent.FullName,"_forever_");
        if(args.Length!=2 || args[0]!="launch" || args[1]!=game)return 13;
        if(!File.ReadAllBytes(Path.Combine(game,"Wow.exe")).SequenceEqual(Encoding.ASCII.GetBytes("fixture")))return 14;
        string test=File.ReadAllText("mode.txt");
        string cfg=Path.Combine(game,"WTF","Config.wtf");
        if(test=="refuse")return 23;
        if(test!="first" && test!="reopen")return 15;
        string before=File.ReadAllText(cfg);
        if(test=="reopen" && !before.Contains("SET textLocale \"zhCN\""))return 16;
        string next="SET textLocale \"enUS\"\r\nSET audioLocale \"enUS\"\r\nSET Sound_EnableMusic \"0\"\r\nSET gxWindow \"0\"\r\n";
        File.WriteAllText(cfg,next,new UTF8Encoding(false));
        return File.ReadAllText(cfg)==next?0:17;
    }
}
