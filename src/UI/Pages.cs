using System;
using System.Drawing;
using System.Linq;

internal sealed partial class View {
    void Status(string id,string text,string detail,bool ok=true){
        bool hi=HitBox(id,27,416,311,64);Icon(ok?"check":"warn",43,448,ok?Green:Gold);
        T(text,65,423,258,26,15,hi?Gold:White,true);T(detail,65,449,268,24,12,Soft);
        if(id!="")Icon("right",68+text.Length*15+7,437,hi?Gold:Dim);
    }
    void Input(string id,int x,int y,int w,string value,string hint,bool active){
        bool search=id=="search",hi=HitBox(id,x,y,w,35);
        Box(x,y,w,35,4,0x111417,hi?0xb39765:0x4a4d4f);
        int pad=search?32:11;
        if(search)Icon("search",x+16,y+17,Dim);
        int gap=search?28:9;
        Field=new Rectangle(x+pad,y+7,w-pad-gap,22);
        if(!active)T(value==""?hint:value,x+pad,y,w-pad-gap,35,14,value==""?Dim:White);
        if(search && value!="")Icon("cross",x+w-15,y+17,HitBox("clear",x+w-28,y,28,35)?Gold:Dim);
    }
    void Row(int y,string title,string help,int topic,bool divider=true){
        T(title,Left,y+4,358,27,15,White);
        HelpIcon(topic,Left+title.Length*15+19,y+18);
        T(help,Left,y+31,topic==2?370:460,23,13,Soft);
        if(divider)Fill(Left,y+61,Wide,1,Edge);
    }
    void LabeledToggle(string id,bool on,int y){
        T(on?"已开启":"已关闭",598,y-5,62,31,13,on?Warm:Soft,false,2);
        Toggle(id,on,676,y,62);
    }
    void Frame(string title,int h){
        int y=(H-h)/2;
        Box(155,y+5,438,h,8,0x0a0b0c);
        Box(154,y,440,h,7,0x262a2e,0xad905a,0x181b1f);
        Box(157,y+3,434,h-6,5,-1,0x424342);
        T(title,180,y+13,342,40,18,Gold,true);
        Icon("cross",562,y+33,HitBox("cancel",543,y+14,39,38)?Gold:Soft);
        Fill(178,y+61,391,1,Edge);
    }
    void Actions(int y,string action,string label,string back="取消"){
        Ghost("cancel",back,335,y,90,39,Soft);
        Primary(action,label,437,y,131,39);
    }
    void Ask(string title,string line1,string line2,string action,string label,string back="取消"){
        Frame(title,232);T(line1,180,226,389,35,15,White);T(line2,180,261,389,32,13,Soft);Actions(324,action,label,back);
    }
    void Patch(){
        T("汉化管理",Left,91,144,36,19,White,true);
        Ghost("recommend","使用推荐设置",466,89,140,38);
        Fill(613,102,1,15,Edge);
        Ghost("check","检查文件",622,89,106,38);
        Row(140,"中文字体",Hub.FontHints[s.FontChoice],1);
        Choice("font",Hub.Fonts[s.FontChoice],526,153,192);
        Row(204,"地图与载入画面",!s.Maps?"保留原版图片，不影响文字汉化。":s.Donor!=""?"来源　"+s.Donor:"优先自动查找。没有战网版也能安装文字汉化。",2);
        if(s.Maps)Choice("source",s.Donor!=""?"手动指定目录":Hub.Sources[0],405,217,181);
        LabeledToggle("maps",s.Maps,224);
        Row(268,"插件简中兼容",s.Addons?"推荐开启。帮助部分插件显示中文，出现异常时可关闭。":"插件自行选择语言。游戏本体的汉化仍然保留。",3);
        LabeledToggle("addons",s.Addons,288);
        Row(332,"无限游戏目录",s.Root==""?"选择包含 Data 和 _forever_ 的游戏根目录":s.Root,6,false);
        Ghost("paths","管理客户端",626,340,101,38);
        Status("log",s.Status,s.Changed?"点「"+s.PatchAction+"」后生效":s.Details!=""?"查看最近操作详情":"安装和修复均不会启动游戏",s.Mode==EntryMode.Active);
        if((!s.Fresh || s.Residual) && s.Ready && !s.NeedsRestore)Ghost("restore",s.Fresh?"核对残留":"还原英文",415,424,112,48,Soft);
        Primary("patch",s.PatchAction);
    }
    void Preferences(){
        T("设置",Left,91,144,36,19,White,true);
        Ghost("link:0","管理账号",486,89,106,38);
        Ghost("paths","管理客户端",604,89,122,38);
        Row(140,"启动后提醒填写账号",s.Prompt?"普通启动后提醒逐项填写。双击快捷登录单独设置。":"关闭提醒后仍可点「准备填写」。",4);
        LabeledToggle("prompt",s.Prompt,160);
        Row(204,"登录校准",s.Lang+(s.Layout!=null?"  已校准 "+s.Layout.Size.Width+" × "+s.Layout.Size.Height+"。缩放变化后请重新校准。":"  尚未校准。手动登录可跳过。"),5);
        Button("calibrate",s.Layout!=null?"重新校准":"开始校准",610,217,108);
        Row(268,"双击快捷登录",s.Client.QuickLogin?"仅当前客户端。识别登录控件后提交一次，否则转为辅助。":"仅在双击账号时尝试填写并登录。每个客户端单独开启。",4);
        LabeledToggle("quickSetting",s.Client.QuickLogin,288);
        Row(332,"启动诊断","查看最近启动、配置回读、汉化状态或导出本地诊断。",7,false);
        Button("diagnose","查看详情",610,345,108);
        Status("log","本机设置","重置将关闭快捷登录并清除校准");
        Button("defaults","重置登录设置",568,430,150);
    }
}
