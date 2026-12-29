using System;
using System.Threading;

// Pure policy tests. All controls are in memory, not attached to any process.
internal static class QuickLoginTests {
    const string Root=@"D:\Test\Forever", Hero="hero@example.invalid";
    static int checks;
    static void Must(bool ok,string test){
        if(!ok)throw new Exception(test);
        checks++;
    }
    static QuickLogin Ticket(){return new QuickLogin(Root,42,1000);}
    sealed class Form : ILoginForm {
        internal string Name="",Trace="";
        internal bool Present=true,Change,Reject,FailSubmit;
        internal Action OnPassword;
        internal int Reads;
        public string Account {get{return Name;}}
        public bool Matches(){return Present;}
        public void SetAccount(string name){Trace+="A";if(!Reject)Name=name;}
        public void SetPassword(char[] value){
            Trace+="P";
            if(Change)Name="other@example.invalid";
            if(OnPassword!=null)OnPassword();
        }
        public void Submit(){Trace+="S";if(FailSubmit)throw new Exception();}
        internal void Secret(Action<char[]> consumer){
            Reads++;
            char[] test={'x'};
            try{consumer(test);}finally{Array.Clear(test,0,test.Length);}
        }
    }
    static bool Ready(){return true;}
    static QuickResult Use(QuickLogin q,Form f){return q.Run(Hero,f.Secret,f,Ready);}
    public static int Main(){
        var t=Ticket();
        Must(t.Matches(Root.ToUpperInvariant(),42,1000,1),"selected installation");
        Must(!t.Matches(Root+"2",42,1000,1),"different folder");
        Must(!t.Matches(Root,43,1000,1),"another process");
        Must(!t.Matches(Root,42,1010,1),"reused process id");
        Must(!t.Matches(Root,42,1000,2),"same folder multiple instances");
        Must(!t.Matches(Root,42,1000,0),"process disappeared");
        Must(QuickLogin.AccountLabel("账号：") && QuickLogin.AccountLabel("Account Name"),"supported labels");
        Must(!QuickLogin.AccountLabel("验证码") && !QuickLogin.AccountLabel(null),"unknown fields");
        Must(QuickLogin.LoginButton("LOG IN") && QuickLogin.LoginButton("登录"),"login button");
        Must(!QuickLogin.LoginButton("确认") && !QuickLogin.LoginButton("Accept") &&
            !QuickLogin.LoginButton("登录其他账号"),"no generic confirmation");
        var f=new Form();
        Must(Use(t,f)==QuickResult.Submitted && f.Trace=="APS" && f.Reads==1,"one full request");
        Must(Use(t,f)==QuickResult.Stopped && f.Trace=="APS","no retry");
        f=new Form{Name=Hero};
        Must(Use(Ticket(),f)==QuickResult.Submitted && f.Trace=="PS","matching account");
        f=new Form{Name="alt@example.invalid"};
        Must(Use(Ticket(),f)==QuickResult.Conflict && f.Trace=="" && f.Reads==0,"wrong prefilled account");
        f=new Form();
        Must(Ticket().Run(Hero,null,f,Ready)==QuickResult.Assisted && f.Trace=="","no saved/session password");
        Must(Ticket().Run(Hero,f.Secret,null,Ready)==QuickResult.Assisted && f.Reads==0,"custom game canvas");
        Must(Ticket().Run(Hero,f.Secret,f,()=>false)==QuickResult.Stopped && f.Reads==0,"not ready");
        f=new Form{Present=false};
        Must(Use(Ticket(),f)==QuickResult.Stopped && f.Trace=="" && f.Reads==0,"invalid controls");
        t=Ticket();t.Cancel();
        Must(!t.Matches(Root,42,1000,1) && Use(t,f)==QuickResult.Stopped && f.Reads==0,"cancel before ready");
        f=new Form{Reject=true};
        Must(Use(Ticket(),f)==QuickResult.Inspect && f.Trace=="A","provider ignores account");
        f=new Form{Change=true};
        Must(Use(Ticket(),f)==QuickResult.Inspect && f.Trace=="AP","name changed");
        f=new Form();t=Ticket();f.OnPassword=t.Cancel;
        Must(Use(t,f)==QuickResult.Inspect && f.Trace=="AP","cancel before submit");
        f=new Form{FailSubmit=true};t=Ticket();
        Must(Use(t,f)==QuickResult.Inspect && Use(t,f)==QuickResult.Stopped && f.Trace=="APS","uncertain submit");
        f=new Form();
        Must(Ticket().Run(Hero,use=>{throw new Exception();},f,Ready)==QuickResult.Inspect && f.Trace=="A","store conflict");
        f=new Form();
        Must(Ticket().Run(Hero,use=>{f.Present=false;f.Secret(use);},f,Ready)==QuickResult.Inspect &&
             f.Trace=="A","field replaced");
        for(int cut=1;cut<=4;cut++){
            int probe=0;
            f=new Form();
            Ticket().Run(Hero,f.Secret,f,()=>++probe<cut);
            Must(f.Trace==(cut<=2?"":cut==3?"A":"AP"),"window or login state changed at gate "+cut);
        }
        f=new Form{Reject=true};
        Use(Ticket(),f);
        Must(f.Reads==0,"no secret on failed account write");
        f=new Form{Name=Hero};
        Must(Ticket().Run(Hero,null,f,Ready)==QuickResult.Manual && f.Trace=="","no duplicate on prefilled account");
        f=new Form{Name="different"};
        Must(Ticket().Run(Hero,null,f,Ready)==QuickResult.Conflict && f.Trace=="","no assisted overwrite");
        f=new Form();
        Must(Ticket().Run(Hero,use=>{},f,Ready)==QuickResult.Inspect && f.Trace=="A","missing callback");
        f=new Form();t=Ticket();
        int pass=0;
        Must(t.Run(Hero,f.Secret,f,()=>{if(++pass==4)t.Cancel();return true;})==QuickResult.Inspect &&
             f.Trace=="AP","cancel during final probe");
        f=new Form();pass=0;
        Must(Ticket().Run(Hero,f.Secret,f,()=>{if(++pass==3)f.Name="new";return true;})==QuickResult.Inspect &&
             f.Trace=="A","account switch during pre-password check");
        f=new Form();pass=0;
        Must(Ticket().Run(Hero,f.Secret,f,()=>{if(++pass==4)f.Name="new";return true;})==QuickResult.Inspect &&
             f.Trace=="AP","account switch during pre-submit check");
        f=new Form();t=Ticket();
        ThreadStart race=delegate{Use(t,f);};
        var a=new Thread(race);var b=new Thread(race);
        a.Start();b.Start();a.Join();b.Join();
        Must(f.Trace=="APS" && f.Reads==1,"simultaneous completion");
        Console.WriteLine("TOTAL "+checks);
        return 0;
    }
}
