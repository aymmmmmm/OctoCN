using System;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using System.Reflection;
using System.Windows.Forms;

internal static class WindowCases {
    static void Need(bool ok,string name){if(!ok)throw new Exception(name);}
    static T Get<T>(Window form,string key){
        return (T)typeof(Window).GetField(key,BindingFlags.Instance|BindingFlags.NonPublic).GetValue(form);
    }
    internal static void Check(string package,string root,EntryMode expected,bool install,bool restore,bool options,bool check){
        using(var host=new Panel())
        using(var w=new Window(package,"")){
            // Host the control hierarchy without ever showing a top-level window.
            w.TopLevel=false;
            host.Controls.Add(w);
            Need(host.Handle!=IntPtr.Zero,"host handle");
            w.Visible=true;
            var input=Get<TextBox>(w,"path");
            input.Text=root;
            w.WaitScan();
            var combo=Get<ComboBox>(w,"fontMode");
            // Force handle creation so the native selection is available even without a message loop.
            Need(combo.Handle!=IntPtr.Zero,"combo handle");
            if(expected==EntryMode.Fresh){
                for(int i=combo.Items.Count-1;i>=0;i--){
                    combo.SelectedIndex=i;
                    Need(combo.Text==combo.Items[i].ToString(),"selected font mode");
                    using(var b=new Bitmap(combo.Width,combo.Height)){
                        combo.DrawToBitmap(b,new Rectangle(Point.Empty,b.Size));
                        int ink=0,dark=0;
                        for(int y=0;y<b.Height;y++)for(int x=6;x<b.Width-32;x++){
                            var px=b.GetPixel(x,y);
                            if(px.R>=170 && px.G>=180 && px.B>=190)ink++;
                            if(px.R<70 && px.G<90 && px.B<110)dark++;
                        }
                        Need(ink>75 && dark>500,"font choice text "+i);
                    }
                }
            }
            Need(combo.SelectedIndex==0 && combo.Text.Contains("优先"),"font selection");
            Need(Get<EntryMode>(w,"mode")==expected,"mode "+expected+" "+Get<EntryMode>(w,"mode"));
            var main=Get<Button>(w,"install");
            var back=Get<Button>(w,"restore");
            Need(Get<Button>(w,"export").Enabled==(expected!=EntryMode.Choose),"diagnostic");
            if(expected==EntryMode.Active || expected==EntryMode.Lost || expected==EntryMode.Upgrade || expected==EntryMode.Update){
                Need(main.Text==(expected==EntryMode.Active?"检查中文":expected==EntryMode.Lost?"修复中文":expected==EntryMode.Upgrade?"升级中文":"更新中文"),"main caption");
                Need(Get<Button>(w,"donorButton").Enabled,"donor switch");
            }
            if(expected==EntryMode.Interrupted)Need(main.Text==(options?"恢复安装":"继续还原"),"interrupt intent");
            foreach(Control control in w.Controls)Need(!control.Text.Contains("仅装提示"),"helper still offered");
            Need(main.Enabled==install && back.Enabled==restore && Get<Button>(w,"check").Enabled==check,"buttons "+expected);
            foreach(var key in new[]{"art","locale","fontMode"})Need(Get<Control>(w,key).Enabled==options,"option "+expected);
            if(expected==EntryMode.Legacy || expected==EntryMode.Fresh){
                if(expected==EntryMode.Legacy){
                    Need(back.BackColor.R==255 && !Get<TextBox>(w,"details").Text.Contains("安装简体中文"),"legacy instructions");
                    foreach(var key in new[]{"art","locale","install","check","lockedFont"}){
                        var c=Get<Control>(w,key);
                        using(var b=new Bitmap(c.Width,c.Height)){
                            c.DrawToBitmap(b,new Rectangle(Point.Empty,b.Size));
                            int light=0;
                            for(int y=0;y<b.Height;y++)for(int x=25;x<b.Width;x++){
                                var px=b.GetPixel(x,y);
                                if(px.R>=155 && px.G>=165 && px.B>=180)light++;
                            }
                            Need(light>35,key+" disabled text not painted "+light);
                        }
                    }
                }
                using(var img=new Bitmap(w.Width,w.Height)){
                    w.DrawToBitmap(img,new Rectangle(Point.Empty,img.Size));
                    // Invisible forms do not paint child HWNDs in WM_PRINT. Render
                    // the children individually without showing or activating a window.
                    var corner=host.PointToClient(w.PointToScreen(Point.Empty));
                    corner.Offset(-w.Left,-w.Top);
                    foreach(Control c in w.Controls){
                        if(c==Get<Label>(w,"lockedFont") && options)continue;
                        if(c==Get<ComboBox>(w,"fontMode") && !options)continue;
                        var rect=c.Bounds;
                        rect.Offset(corner);
                        c.DrawToBitmap(img,rect);
                    }
                    img.Save(expected+".png",ImageFormat.Png);
                }
            }
            Console.WriteLine("OK "+expected);
        }
    }
    [STAThread] public static void Main(string[] args){
        try{
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            string pkg=Path.GetFullPath("fixture.pkg");
            string root=Path.GetFullPath(args[0]);
            Need(File.Exists(".owner") && !Directory.Exists(root) && root.StartsWith(Path.GetFullPath(".")+"\\",StringComparison.OrdinalIgnoreCase),"test root");
            Check(pkg,"",EntryMode.Choose,false,false,false,false);
            Directory.CreateDirectory(root);
            Check(pkg,root,EntryMode.Invalid,false,false,false,true);
            Directory.CreateDirectory(root+"/Data/data");
            Directory.CreateDirectory(root+"/_forever_");
            foreach(string f in new[]{".octo-forever",".build.info","_forever_/Wow.exe"})File.WriteAllText(root+"/"+f,"fixture");
            Check(pkg,root,EntryMode.Fresh,true,true,true,true);
            Check(root+"/stub.exe",root,EntryMode.Manager,false,true,false,false);
            File.WriteAllText(root+"/Data/data/download.part","fixture");
            Check(pkg,root,EntryMode.Download,false,false,false,true);
            File.Delete(root+"/Data/data/download.part");
            string old=root+"/OctoCN-Community5511",current=root+"/"+Installer.Store;
            Directory.CreateDirectory(old);
            Directory.CreateDirectory(current);
            File.WriteAllText(old+"/active.txt","fixture");
            Check(pkg,root,EntryMode.Legacy,false,true,false,false);
            string v54=root+"/OctoCN-Community540";
            Directory.CreateDirectory(v54);
            File.Delete(old+"/active.txt");
            File.WriteAllText(v54+"/active.txt","fixture");
            Check(pkg,root,EntryMode.Legacy,false,true,false,false);
            File.Delete(v54+"/active.txt");
            File.WriteAllText(old+"/active.txt","fixture");
            File.WriteAllText(current+"/pending.txt","fixture");
            Check(pkg,root,EntryMode.Conflict,false,false,false,true);
            File.Delete(old+"/active.txt");
            Check(pkg,root,EntryMode.Interrupted,true,true,true,false);
            File.Delete(current+"/pending.txt");
            File.WriteAllText(current+"/active.txt",new string('a',32)+"\nrestoring\n");
            Check(pkg,root,EntryMode.Interrupted,true,true,false,false);
            File.Delete(current+"/active.txt");
            Directory.CreateDirectory(old+"/backups");
            Check(pkg,root,EntryMode.Fresh,true,true,true,true);
            Directory.CreateDirectory(root+"/"+Installer.Addon);
            Check(pkg,root,EntryMode.Addon,true,true,true,true);
        }catch(Exception e){Console.WriteLine(e);Environment.ExitCode=1;}
    }
}
