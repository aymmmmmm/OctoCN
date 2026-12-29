using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Drawing;
using System.Drawing.Imaging;
using System.Collections.Generic;

internal sealed partial class View {
    internal readonly HashSet<string> Overflows=new HashSet<string>();
    partial void CheckText(string text,int w,Font face,StringFormat fmt){
        if(g.MeasureString(text,face,3000,fmt).Width>w+0.5f && !text.Contains(@":\") && !text.Contains("@example"))
            Overflows.Add(text+" > "+w);
    }
}
internal static class UnifiedTests {
    static int n;
    static Hub h;
    static View v;
    static void Must(bool value,string name){
        if(!value)throw new InvalidOperationException("failed "+name);
        n++;
    }
    static string Game(string home,string name){
        var r=Path.Combine(home,name);Directory.CreateDirectory(Path.Combine(r,"_forever_","WTF"));
        Directory.CreateDirectory(Path.Combine(r,"Data","data"));
        File.WriteAllText(Path.Combine(r,".octo-forever"),"fixture");
        File.WriteAllText(Path.Combine(r,"_forever_","Wow.exe"),"fixture");
        File.WriteAllText(Path.Combine(r,"_forever_","WTF","Config.wtf"),"SET textLocale \"zhCN\"\r\n");
        File.WriteAllText(Path.Combine(r,".build.info"),"fixture");
        return r;
    }
    static void Paint(string image="",float ratio=1){
        using(var b=new Bitmap((int)Math.Ceiling(View.W*ratio),(int)Math.Ceiling(View.H*ratio)))
        using(var g=Graphics.FromImage(b)){
            g.ScaleTransform(ratio,ratio);v.Draw(g,h);
            var rect=new Rectangle(0,0,View.W,View.H);
            foreach(var hit in v.Hits){
                var r=hit.Bounds;
                Must(rect.Contains(r) && v.At(new Point(r.Left+r.Width/2,r.Top+r.Height/2))==hit.Id,"hit "+hit.Id+" "+h.Popup);
            }
            if(image!="")b.Save(image+".png",ImageFormat.Png);
        }
    }
    static void Action(string id){
        Paint();
        Must(v.Hits.Any(x=>x.Id==id),id+" exists");h.Action(id);
    }
    static LoginBook.Layout Pos(int w){
        return new LoginBook.Layout{Size=new Size(w,768),Account=new Point(510,270),Password=new Point(510,380)};
    }
    static void Tests(){
        string home=Environment.CurrentDirectory;
        Must(new DirectoryInfo(home).Name=="Octo56-audit-"+File.ReadAllText(".owner"),"isolated");
        string a=Game(home,"Forever A"), b=Game(home,"Forever B");
        var profiles=Profiles.Load(home);
        var c=profiles.Add(a,"无限主客户端");
        var alt=profiles.Add(b,"测试客户端");
        try{profiles.Add(a,"dup");Must(false,"duplicate path");}catch(ArgumentException){n++;}
        var legacy=new LoginBook(home,a);
        const string pw="Synthetic-Only-570!";
        legacy.Save(null,"north@example.invalid","主账号",true,pw);
        legacy.SetShow(true);legacy.Calibrate(Pos(1366));
        h=new Hub(profiles,"package");h.Select(c);
        Must(h.Zh && h.Layout.Size.Width==1366 && h.Selected.Saved && h.Prompt,"5.6 login data");
        Must(h.Fresh && h.Ready && h.Client.Labels.Count==1,"quick discovery");
        Must(!c.QuickLogin && !alt.QuickLogin && !h.QuickAllowed,"no automatic opt-in on import");
        var before=File.ReadAllBytes(h.Book.FileName);
        h.Select(alt);Must(h.Book.Entries.Count==0 && h.Selected==null && h.Layout==null,"switch isolation");
        h.Select(c);Must(File.ReadAllBytes(h.Book.FileName).SequenceEqual(before),"nonmutating import");
        h.Edited=h.Selected;h.Remember=true;h.SaveAccount(h.Selected.Name,"主账号","日常","");
        h.Book.WithSecret(h.Selected,value=>Must(value.SequenceEqual(pw),"password retained on edit"));
        h.Remember=false;h.SaveAccount("bank@example.invalid","仓库","仓库","");
        h.Remember=true;h.SaveAccount("moon@example.invalid","月影","日常",pw);
        h.Remember=false;h.SaveAccount("guest@example.invalid","临时","",pw);
        var guest=h.Selected;
        Must(!guest.Saved && guest.Available,"session-only option");
        h.Book.WithSecret(guest,x=>Must(x.SequenceEqual(pw),"session-only password available"));
        h.Edited=guest;h.SaveAccount(guest.Name,"备用账号","","");
        Must(!guest.Available && h.Selected.Available && !h.Selected.Saved,"session-only secret retained on edit");
        guest=h.Selected;
        h.Book.WithSecret(guest,x=>Must(x.SequenceEqual(pw),"volatile secret after edit"));
        var clean=new LoginBook(home,a);
        Must(!clean.Entries.Last().Available,"temporary password never serialized");
        h.Select(alt);Must(!guest.Available,"temporary credential dropped on switch");h.Select(c);
        h.Page=0;
        h.Mode=EntryMode.Active;h.Notice="";Action("pin:0");Action("pick:0");Paint("Home");
        Action("groups");Paint("Groups");Action("filter:1");Must(h.Visible.Count==2,"group filter");
        h.Input("月影");Must(h.Visible.Count==1 && !h.SelectedHere,"filter never silently uses a hidden row");
        h.Input("日常");Must(h.Visible.Count==2,"search by group");h.Action("clear");
        h.Reorder(2,1);Must(h.Entry(1).Note=="月影","drag order");
        h.Client.Layout(false,Pos(1440));h.Persist();Must(!profiles.Unavailable && File.Exists(profiles.FileName),"profile saved");
        var disk=Profiles.Load(home);Must(!disk.Unavailable && disk.Clients.Count==2,"profile reload");
        h=new Hub(disk,"package");h.Select(disk.Find(a));h.Mode=EntryMode.Active;
        Must(h.Client.Labels[0].Pin && h.Entry(1).Note=="月影" && h.Groups.Length==3,"persistence");
        Must(h.Client.Layout(false).Size.Width==1440 && h.Layout.Size.Width==1366,"distinct language coordinates");
        var flow=new LoginSequence(false,h.Layout,true);
        var q=new LoginPoint{Pid=10,Born=12,Window=(IntPtr)1,Size=h.Layout.Size,Cursor=h.Layout.Account};
        int calls=0;
        Must(flow.Confirm(8,100,q,password=>{Must(!password,"account first");calls++;}) && calls==1,"confirmation 1");
        var q2=new LoginPoint{Pid=10,Born=12,Window=(IntPtr)1,Size=h.Layout.Size,Cursor=h.Layout.Password};
        Must(!flow.Confirm(9,500,q2,password=>{
            Must(password,"secret second");h.Book.WithSecret(h.Selected,x=>Must(x.SequenceEqual(pw),"saved local password available"));calls++;
        }) && calls==2,"no submission");
        Must(!Encoding.UTF8.GetString(File.ReadAllBytes(disk.FileName)).Contains("north@example") &&
            !Encoding.UTF8.GetString(File.ReadAllBytes(h.Book.FileName)).Contains(pw),"no plaintext");
        h.Popup="edit";h.Remember=true;h.Edited=h.Selected;Paint("Editor");h.Action("cancel");
        h.Popup="confirm";Paint("Confirm");h.Action("cancel");Action("clients");
        // Offline rendering only. Do not access the fictional display paths.
        var first=h.Client;var other=h.Store.Clients[1];
        first.Root=@"D:\Games\OctoWoW Forever";other.Root=@"D:\Games\Forever Test";
        Paint("Clients");Action("cancel");
        Action("tab:1");Paint("Patch");first.Root=a;other.Root=b;Action("font");Action("help:1");Action("back");Must(h.Popup=="font","return to dialog");
        Action("choose:2");Action("maps");Action("addons");Must(h.Changed && h.PatchAction=="应用更改","option state");
        Action("recommend");Must(!h.Changed,"defaults");h.Notice="";
        Action("tab:2");Paint("Settings");Action("prompt");Must(!h.Prompt,"optional reminder");
        Action("quickSetting");Must(h.Popup=="quickOptIn" && !h.Client.QuickLogin,"explicit permission");
        Action("cancel");Must(!h.Client.QuickLogin,"decline");
        Action("quickSetting");Action("enableQuick");
        Must(h.Client.QuickLogin && !other.QuickLogin && !h.QuickAllowed,"only the chosen client, only on login page");
        Must(Profiles.Load(home).Find(a).QuickLogin && h.Store.IsCurrent(),"opt-in persisted");
        Action("tab:0");Must(h.QuickAllowed,"visible selection");
        h.Input("absent-player");Must(!h.QuickAllowed,"never use hidden account");h.Action("clear");
        h.Popup="quickWait";h.Seconds=90;Paint();h.Action("cancel");h.Notice="";
        Action("tab:2");Action("quickSetting");Must(!h.Client.QuickLogin,"disable quick login");
        Action("tab:3");Paint("Help");Must(Guide.All.Length==10 && Guide.All.All(x=>x.Lines.Length==12),"guide coverage");
        foreach(var size in new[]{new Size(1366,768),new Size(1920,1080),new Size(2560,1440),new Size(3440,1440)})
        foreach(var zoom in new[]{1f,1.25f,1.5f,2f}){
            float k=Math.Min(zoom,Math.Min((size.Height-72f)/View.H,(size.Width-24f)/View.W));
            for(int i=0;i<Guide.All.Length;i++){h.Topic=i;Paint("",k);}
            for(int i=0;i<3;i++){h.Page=i;Paint("",k);}
            h.Page=3;
        }
        h.Page=0;h.ClientIndex=0;
        h.Running=true;
        for(int i=1;i<=4;i++){h.GameState=i;Paint();}
        h.Running=false;h.GameState=0;
        foreach(string pop in new[]{"diagnose","busy","source","confirm","sequence","calibrate","report","rename","drop","delete","restore","again","reset","groups"}){
            h.Popup=pop;Paint();
        }
        h.Action("cancel");
        for(int i=0;i<30;i++)h.SaveAccount("demo"+i,"样本"+i,"第"+(i%6)+"组","");
        Must(h.PageNum==8 && h.Visible.Count==34,"last page");Action("prev");Must(h.PageNum==7,"paging");
        h.Edited=h.Entry(0);h.Action("delete");Must(h.Visible.Count==33,"delete");
        Must(!profiles.Save(),"concurrent profile conflict");
        File.WriteAllText(h.Book.FileName,"broken");
        h.Select(h.Client);Must(h.Ready && h.Book==null && h.Fresh,"unavailable account does not block install or play");
        h.Popup="";Paint();
        foreach(string s in v.Overflows)Console.WriteLine("width "+s);
        Must(v.Overflows.Count==0,"static labels fit");
        Console.WriteLine("TOTAL "+n);
    }
    public static int Main(){
        try{
            Console.OutputEncoding=new UTF8Encoding(false);
            using(v=new View())Tests();
            return 0;
        }catch(Exception e){Console.WriteLine(e);return 1;}
    }
}
