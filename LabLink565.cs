using System;
using System.IO;
using System.Reflection;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

// Console-only probe. Does not call Main on the installer, start the target,
// or resolve a real Desktop folder.
internal sealed partial class Installer {
    [STAThread]
    public static int Main(string[] args){
        try{
            Console.OutputEncoding=new UTF8Encoding(false);
            string cwd=Directory.GetCurrentDirectory();
            Need(new DirectoryInfo(cwd).Name=="Octo56-audit-"+File.ReadAllText(".owner"),"scratch");
            Need(args.Length==0,"arguments");
            string root=Directory.CreateDirectory("OctoWoW Forever 测试").FullName;
            string icon=Directory.CreateDirectory("isolated-links").FullName;
            string file=Path.Combine(icon,LaunchLink);
            var app=new Installer(root,Path.Combine(cwd,"candidate.pkg"),null);
            app.InstallProgram();
            string program=app.P(PlayFile);
            Need(app.OwnedEntry(program,ProgramReceipt) && !app.MissingEntry(),"owned stub");
            var adapter=new DesktopPlay();
            adapter.Link(file,program,root);
            CheckTree(file);
            var type=Type.GetTypeFromProgID("WScript.Shell");
            object shell=Activator.CreateInstance(type),link=null;
            try{
                link=type.InvokeMember("CreateShortcut",BindingFlags.InvokeMethod,null,shell,new object[]{file});
                Func<string,string> get=n=>(string)link.GetType().InvokeMember(n,BindingFlags.GetProperty,null,link,null);
                Need(String.Equals(get("TargetPath"),program,StringComparison.OrdinalIgnoreCase),"target");
                Need(String.Equals(get("WorkingDirectory"),root,StringComparison.OrdinalIgnoreCase),"directory");
                Need(get("Arguments")=="--play \""+root+"\"","args");
                Console.WriteLine("PASS Windows shortcut target, directory, quoted root, desktop untouched");
            }finally{
                if(link!=null)Marshal.FinalReleaseComObject(link);
                Marshal.FinalReleaseComObject(shell);
            }
            var flags=BindingFlags.Static|BindingFlags.NonPublic;
            var spec=(ProcessStartInfo)typeof(DesktopPlay).GetMethod("Command",flags).Invoke(null,
                 new object[]{app.P("OctoLauncher.exe"),root});
            Need(spec.FileName==app.P("OctoLauncher.exe") && spec.WorkingDirectory==root &&
                spec.Arguments=="" && !spec.UseShellExecute,"process specification");
            Console.WriteLine("PASS official process specification without execution");
            try{
                typeof(DesktopPlay).GetMethod("Command",flags).Invoke(null,new object[]{app.P("Wow.exe"),root});
                throw new Exception("client allowed");
            }catch(TargetInvocationException ex){Need(ex.InnerException is InvalidOperationException,"other exception");}
            Console.WriteLine("PASS client launch rejected");
            return 0;
        }catch(Exception ex){Console.WriteLine(ex);return 1;}
    }
}
