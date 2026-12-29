using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Drawing;
using System.Security.Cryptography;
internal class LoginTests {
    static int checks;
    static void Must(bool ok,string feature){
        if(!ok)throw new Exception(feature);
        checks++;
    }
    static void Deny(Action action,string feature){
        try{action();}
        catch(InvalidOperationException){checks++;return;}
        catch(InvalidDataException){checks++;return;}
        catch(ArgumentException){checks++;return;}
        catch(CryptographicException){checks++;return;}
        throw new Exception(feature);
    }
    static LoginPoint PointAt(int y,int pid=32,int width=1920){
        return new LoginPoint{Window=(IntPtr)7,Cursor=new Point(width/2,y),Size=new Size(width,1080),Pid=pid,Born=400};
    }
    static string State(int id,int frame,int cred,int auth){
        return "{\"kind\":\"login-state-v1\",\"pid\":"+id+",\"generation\":3,\"frame_command\":"+frame+
            ",\"credentials_state\":"+cred+",\"auth_state\":"+auth+"}";
    }
    static void States(string wd){
        string a=State(32,2,0,0),b=State(32,4,2,1);
        Must(LoginState.AtLogin(a,32),"login");
        int generation;
        Must(LoginState.AtLogin(a,32,out generation) && generation==3,"pin generation");
        var one=PointAt(410);var two=PointAt(620);
        one.Generation=generation;two.Generation=generation;
        Must(one.Same(two),"same login page, second field");
        two.Generation++;
        Must(!one.Same(two),"same window with new login session");
        Must(!LoginState.AtLogin(a,11),"unrelated pid");
        Must(LoginState.AtLogin(a+"\r\n"+State(11,4,1,1)+"\n",32),"filter");
        Must(!LoginState.AtLogin(a+"\n"+b,32),"new submission");
        Must(!LoginState.AtLogin(a+"\n"+State(32,2,1,0),32),"submit pending");
        Must(!LoginState.AtLogin(a+"\n"+State(32,2,0,1),32),"auth pending");
        Must(!LoginState.AtLogin(a.Replace("3,\"frame","0,\"frame"),32),"generation zero");
        Must(!LoginState.AtLogin(a.Replace(",\"auth_state\":0",""),32),"missing state");
        Must(!LoginState.AtLogin(a+"\n{invalid",32),"partial record");
        Must(!LoginState.AtLogin(a+"\n{malformed}",32),"bad record");
        Must(!LoginState.AtLogin("",32),"no records");
        string path=Path.Combine(wd,"fake-status.jsonl");
        Must(!LoginState.FromFile(path,32,DateTime.UtcNow),"absent");
        File.WriteAllText(path,new string(' ',66000)+"\r\n"+a+"\r\n");
        Must(LoginState.FromFile(path,32,DateTime.UtcNow.AddHours(-1)),"bounded status");
        Must(!LoginState.FromFile(path,32,DateTime.UtcNow.AddHours(1)),"prelaunch");
        Console.WriteLine("PASS synthetic login page records "+checks);
    }
    static void Books(string wd,LoginBook.Layout layout){
        int start=checks;
        string fake=Path.Combine(wd,"simulated game"),other=fake+"2";
        var book=new LoginBook(wd,fake);
        Must(!File.Exists(book.FileName) && !book.ShowWithPlay,"no implicit setup");
        const string name="sample-account-91",note="样本备注",pw="Demo_only-930%!";
        var entry=book.Save(null,name,note,false,pw);
        Must(!entry.Saved && entry.Match("ACCOUNT") && entry.Match("样本") && !entry.Match("missing"),"non-secret row and query");
        Deny(()=>book.Save(null,name.ToUpperInvariant(),"",false,""),"duplicate");
        Deny(()=>book.Save(null,"acct\rnext","",false,""),"control account");
        Deny(()=>book.Save(entry,name,note,true,"bad\npw"),"control secret");
        Deny(()=>book.Save(entry,name,note,true,""),"blank password");
        entry=book.Save(entry,name,note,true,pw);
        book.Calibrate(layout);book.SetShow(true);
        var copy=new LoginBook(wd,fake);
        Must(copy.Positions.Valid && copy.Entries.Count==1 && copy.ShowWithPlay,"reload settings");
        var row=copy.Entries.First();
        Must(row.Name==name && row.Note==note && row.Saved,"reload account");
        string fileText=Encoding.UTF8.GetString(File.ReadAllBytes(copy.FileName));
        Must(!fileText.Contains(name) && !fileText.Contains(note) && !fileText.Contains(pw),"no plaintext");
        char[] buffer=null;
        copy.WithSecret(row,chars=>{buffer=chars;Must(chars.SequenceEqual(pw),"dpapi roundtrip");});
        Must(buffer.All(c=>c==0),"clear success");
        Deny(()=>copy.WithSecret(row,chars=>{buffer=chars;throw new InvalidOperationException();}),"abort entry");
        Must(buffer.All(c=>c==0),"clear failure");
        row=copy.Save(row,name,note+"2",true,"");
        copy.WithSecret(row,chars=>Must(chars.SequenceEqual(pw),"retain password"));
        Deny(()=>copy.Save(row,"another-name",note,true,""),"do not move secret");
        Deny(()=>book.SetShow(false),"stale writer");
        Deny(()=>book.WithSecret(entry,chars=>{}),"stale read");
        var otherBook=new LoginBook(wd,other);
        Must(otherBook.Entries.Count==0 && otherBook.FileName!=copy.FileName,"directory isolation");
        File.Copy(copy.FileName,otherBook.FileName);
        Deny(()=>new LoginBook(wd,other),"wrong directory");
        var damaged=File.ReadAllBytes(otherBook.FileName);
        Array.Clear(damaged,0,damaged.Length);
        File.WriteAllBytes(otherBook.FileName,damaged);
        Deny(()=>new LoginBook(wd,other),"corrupt ciphertext");
        Must(File.ReadAllBytes(otherBook.FileName).SequenceEqual(damaged),"preserve unreadable");
        row=copy.Save(row,name,note,false,pw);
        Must(!new LoginBook(wd,fake).Entries.Single().Saved,"forget secret");
        copy.Remove(row);copy.SetShow(false);
        Must(new LoginBook(wd,fake).Entries.Count==0 && !new LoginBook(wd,fake).ShowWithPlay,"delete and disable");
        Must(!Directory.GetFiles(Path.GetDirectoryName(copy.FileName)).Any(f=>!f.EndsWith(".dat")),"no stray file");
        Console.WriteLine("PASS isolated account storage "+(checks-start));
    }
    static LoginBook.Layout Steps(){
        int start=checks;int sent=0;
        Action<bool> stub=p=>sent+=p?10:1;
        var learn=new LoginSequence(true,null,false);
        Must(learn.Confirm(8,0,PointAt(430),stub) && !learn.Confirm(9,4000,PointAt(490),stub),"learn");
        Must(sent==0 && learn.Learned.Valid,"no input during calibration");
        var pos=learn.Learned;
        var q=new LoginSequence(false,pos,true);
        Must(q.Confirm(8,1000,PointAt(430),stub) && sent==1,"first field only");
        Must(!q.Confirm(9,2000,PointAt(490),stub) && sent==11,"second field only");
        Deny(()=>q.Confirm(9,2001,PointAt(490),stub),"one use");
        sent=0;
        foreach(var dims in new[]{new Size(1366,768),new Size(1920,1080),new Size(2560,1440),new Size(3440,1440)}){
            var profile=new LoginBook.Layout{Size=dims,Account=new Point(dims.Width/2,300),Password=new Point(dims.Width/2,350)};
            Must(profile.Near(dims,profile.Account,false)&&profile.Near(dims,profile.Password,true),"dimensions");
            Must(!profile.Near(dims,profile.Password,false) && !profile.Near(new Size(800,600),profile.Password,true),"fields");
        }
        Deny(()=>new LoginSequence(false,null,false),"no calibration");
        Deny(()=>new LoginSequence(false,pos,true).Confirm(9,100,PointAt(490),stub),"password first");
        Deny(()=>new LoginSequence(false,pos,true).Confirm(8,45000,PointAt(430),stub),"timeout");
        Deny(()=>new LoginSequence(false,pos,true).Confirm(8,12,PointAt(490),stub),"wrong field");
        Deny(()=>new LoginSequence(false,pos,true).Confirm(8,12,PointAt(430,32,1366),stub),"resize");
        var inverted=new LoginSequence(true,null,true);inverted.Confirm(8,12,PointAt(490),stub);
        Deny(()=>inverted.Confirm(9,32,PointAt(430),stub),"reversed");
        Must(sent==0,"unconfirmed no output");
        var single=new LoginSequence(false,pos,false);
        Must(!single.Confirm(8,21,PointAt(430),stub),"manual password");
        Deny(()=>single.Confirm(9,100,PointAt(490),stub),"manual no password");
        foreach(string which in new[]{"pid","instance","window","focus","repeat"}){
            var r=new LoginSequence(false,pos,true);
            r.Confirm(8,1,PointAt(430),stub);var p=PointAt(490);
            if(which=="pid")p.Pid++;
            if(which=="instance")p.Born++;
            if(which=="window")p.Window=(IntPtr)9;
            if(which=="focus")p.Cursor=new Point(0,0);
            Deny(()=>r.Confirm(which=="repeat"?8:9,200,p,stub),"invalid "+which);
            Deny(()=>r.Confirm(9,250,PointAt(490),stub),"previous failure ends session");
        }
        Must(sent==6,"no password on failure");
        Console.WriteLine("PASS calibration and confirmation "+(checks-start));
        return pos;
    }
    public static int Main(){
        try{
            string wd=Directory.GetCurrentDirectory();
            Must(new DirectoryInfo(wd).Name=="Octo56-audit-"+File.ReadAllText(".owner"),"dedicated scratch");
            States(wd);Books(wd,Steps());
            Console.WriteLine("TOTAL "+checks);return 0;
        }catch(Exception e){Console.Error.WriteLine(e.GetType().Name+" "+e.Message);return 1;}
    }
}
