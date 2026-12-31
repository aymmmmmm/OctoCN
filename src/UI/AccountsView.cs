using System;
using System.Drawing;
using System.Linq;
using System.Collections.Generic;

internal sealed partial class View {
    internal static string Mask(string n){
        int split=n.IndexOf('@');string part=split<0?n:n.Substring(0,split);
        return part.Substring(0,Math.Min(2,part.Length))+"***"+(split>=0?n.Substring(split):part.Length>4?part.Substring(part.Length-2):"");
    }
    void Footer(){
        bool hi=HitBox("clients",21,494,357,35);
        T("客户端",29,491,55,40,12,Dim);T(s.Client.Title,88,491,248,40,13,hi?Gold:Warm);
        Icon("down",350,511,hi?Gold:Warm);
        T(s.Running?"游戏运行中":"",378,491,140,40,13,Green,false,2);
        Ghost("details","操作详情",533,493,94,36,Soft,13);
        Fill(633,504,1,15,Edge);Ghost("rescan","重新检测",643,492,82,38,Soft,13);
    }
    static string GroupName(ClientProfile.Label l){return String.IsNullOrEmpty(l.Group)?"未分组":l.Group;}
    void Play(bool native){
        T("我的账号",Left,94,96,36,19,White,true);
        HelpIcon(9,126,112);
        Choice("groups",s.Filter==""?"全部分组":s.Filter,179,95,150);
        Input("search",344,95,241,s.Query,"搜索账号、备注或分组",native && s.Popup=="");
        Button("add","添加账号",598,95,120,35,true);
        Box(Left,146,Wide,216,5,0x15181b,0x414446);
        var rows=s.Visible;int count=s.Book==null?0:s.Book.Entries.Count;
        int pages=Math.Max(1,(rows.Count+3)/4),k=0;
        foreach(int i in rows.Skip(s.PageNum*4).Take(4)){
            var a=s.Entry(i);var label=s.Client.Labels[i];bool on=a==s.Selected;
            int y=146+k*54;
            bool hi=HitBox("pick:"+i,31,y+1,684,52);
            if(k>0)Fill(48,y,649,1,0x33373b);
            if(on)Box(Left,y,Wide,54,4,0x393225,0xb18c4b,0x302a20);
            else if(hi)Box(31,y+1,Wide-2,52,4,0x262a2e);
            bool pin=HitBox("pin:"+i,39,y+6,37,42);
            T(label.Pin?"★":"☆",38,y,39,54,19,pin||label.Pin?Gold:Dim,false,1);
            T(a.Note==""?Mask(a.Name):a.Note,84,y,139,54,15,on?Gold:White,on);
            T(a.Note==""?"":Mask(a.Name),226,y,180,54,13,Soft);
            T(GroupName(label),408,y,104,54,13,label.Group==""?Dim:Warm);
            Icon(a.Available?"lock":"pen",532,y+27,on?Warm:Dim);
            T(a.Saved?"本机加密":a.Available?"仅本次":"手动输入",546,y,88,54,13,Soft);
            Ghost("edit:"+i,"编辑",641,y+5,63,44,Warm,14);
            if(s.Drag>=0 && hi)Fill(40,y+1,665,2,0xd3ab56);
            k++;
        }
        if(rows.Count==0){
            bool pick=!s.Ready,bad=s.Book==null;
            T(pick?"先选择无限客户端":bad?"暂时无法读取本机账号":count==0?"还没有账号":"没有匹配的账号",50,195,648,40,17,White,false,1);
            T(pick?"选择包含 Data 和 _forever_ 的游戏目录。":bad?"仍可手动登录。原账号文件会保留。":"可以添加账号，也可以直接手动登录。",50,234,648,32,14,Soft,false,1);
            Ghost(pick?"clients":bad?"reload":count==0?"add":"clear",pick?"管理客户端":bad?"重新读取":count==0?"添加账号":"清空筛选",292,279,164,35);
        }
        if(pages>1){
            if(s.PageNum>0)Icon("left",46,384,HitBox("prev",30,366,33,36)?Gold:Soft);
            T((s.PageNum+1)+" / "+pages,61,366,65,36,13,Soft,false,1);
            if(s.PageNum+1<pages)Icon("right",139,384,HitBox("next",122,366,34,36)?Gold:Soft);
        }
        T(s.Client.QuickLogin?"双击快捷登录  ·  单击选中后可辅助填写":s.Running?"选择账号后，到登录页按提示填写。":"双击启动  ·  点星号置顶  ·  拖动排序",pages>1?175:Left,364,380,39,13,Dim);
        bool ch=HitBox("calibrate",582,365,137,38);
        Icon("cal",622,384,ch?Gold:Soft);T("登录校准",638,364,81,39,13,ch?Gold:Soft,false,1);
        if(s.Running)Status("diagnose",s.GameState==2?"登录页已就绪":s.GameState==3?"同目录有多个窗口":s.GameState==4?"游戏弹窗待处理":"游戏正在运行",
            s.GameState==2?(s.Client.QuickLogin?"双击快捷登录，或点准备填写":"每次填写需确认，最后自行提交"):s.GameState==3?"请手动登录":s.GameState==4?"关闭弹窗后再准备填写":"暂未确认登录页，可手动登录",s.GameState<3);
        else Status("link:1",s.Status,s.Fresh?"安装不会启动游戏":!s.Ready?"请先添加客户端":s.Mode==EntryMode.Active?"启动时优先使用简体中文":"点击查看汉化管理",s.Mode==EntryMode.Active || s.Mode==EntryMode.Upgrade);
        if(!s.Running && s.Ready)Ghost("manual","手动登录",416,424,112,48,Soft);
        Primary("primary",s.LaunchAction);
    }
    void ListPopup(bool clients){
        Frame(clients?"管理客户端":"按分组筛选",409);
        int count=clients?s.Store.Clients.Count:s.Groups.Length;
        for(int i=s.Offset;i<Math.Min(s.Offset+4,count);i++){
            int y=135+(i-s.Offset)*65;
            if(clients){
                var c=s.Store.Clients[i];bool active=c==s.Client;
                bool hover=HitBox("client:"+i,172,y,330,61);
                if(hover||active)Box(172,y,325,61,4,0x373024,0x746345);
                T(c.Title,181,y+4,306,25,15,active?Gold:White,true);
                T(c.Root,181,y+29,306,27,13,Soft);
                Ghost("rename:"+i,"编辑",503,y+9,69,43);
            }else{
                string group=s.Groups[i];bool active=(i==0?s.Filter=="":s.Filter==group);
                bool hover=HitBox("filter:"+i,172,y,400,61);
                if(hover||active)Box(172,y,400,61,4,0x373024,0x746345);
                T(group,184,y,367,61,15,active?Gold:White);
                if(active)Icon("tick",549,y+30,Gold);
            }
        }
        if(count==0)T("请选择无限客户端根目录。",175,184,396,55,15,Soft,false,1);
        if(s.Offset>0)Ghost("less","上一页",170,407,79,41);
        if(count>s.Offset+4)Ghost("more","下一页",253,407,79,41);
        if(clients)Button("browse","添加客户端",436,409,133,35,true);
        else Button("cancel","关闭",460,409,103);
    }
    // Native text boxes are positioned over these frames only while editing.
    internal static readonly string[] EditorLabels={"登录账号","密码","备注","分组"};
    internal static Rectangle EditorRect(int index){return new Rectangle(271,150+index*48,296,33);}
    void Editing(bool rename){
        Frame(rename?"编辑客户端":s.Edited==null?"添加账号":"编辑账号",392);
        for(int i=0;i<(rename?1:4);i++){
            var r=EditorRect(i);
            T(rename?"显示名称":EditorLabels[i],177,r.Y,92,33,14,White);
            Box(r.X,r.Y,r.Width,r.Height,4,0x111417,0x555758);
        }
        if(rename){
            T(s.Store.Clients[s.ClientIndex].Root,177,202,393,39,14,Warm);
            T("移除只影响列表，保留游戏文件和本机账号。",177,257,395,45,14,Soft);
            Ghost("drop","移除客户端",165,405,106,42,Red);
        }else{
            T("在本机加密保存密码",177,338,249,30,14,White);Toggle("remember",s.Remember,528,343,185);
            T(s.Remember?(s.Edited!=null && s.Edited.Saved?"密码留空沿用原密码。更改账号后需重填。":"密码仅供当前 Windows 用户使用。"):(s.Edited!=null && s.Edited.Saved?"保存后移除原密码。若输入新密码，仅本次可用。":"密码可留空。输入后仅本次可用，退出即清除。"),177,368,390,28,13,Warm);
            if(s.Edited!=null){
                Ghost("askDelete","删除",168,406,61,38,Red);
                Ghost("move:-1","上移",230,406,49,38);
                Ghost("move:1","下移",280,406,49,38);
            }
        }
        Actions(405,rename?"saveTitle":"save","保存");
    }
    void Overlay(bool native){
        switch(s.Popup){
            case "clients":case "groups":ListPopup(s.Popup=="clients");break;
            case "font":case "source":SelectWithHelp();break;
            case "edit":case "rename":Editing(s.Popup=="rename");break;
            case "drop":Ask("移除客户端","从列表移除「"+s.Store.Clients[s.ClientIndex].Title+"」？","保留游戏目录、汉化文件和本机账号。","yesDrop","移除");break;
            case "delete":Ask("删除账号","确认删除这个账号及已保存密码？","只影响当前客户端，删除后需要重新添加。","delete","删除");break;
            case "restore":
                if(s.Fresh && s.Residual)Ask("核对残留","核对后恢复可确认的旧事务，或隔离已确认的残留文件。",s.Root,"yesResidual","核对并恢复");
                else Ask("还原英文","退出游戏和启动器后还原，保留账号和校准。",s.Root,"yesRestore","还原英文");
                break;
            case "again":Ask("重新安装","按当前选项重新安装中文。请先退出游戏。",s.Root,"yesInstall","确认安装");break;
            case "quickOptIn":Ask("开启双击快捷登录？","仅对此客户端生效。双击将尝试提交一次。","有弹窗请自行处理。无法识别控件时改用辅助填写。","enableQuick","确认开启");break;
            case "quickWait":
                Frame("双击快捷登录",264);
                T("本次账号　"+Mask(s.Selected.Name),178,204,392,39,15,Gold,true);
                T("请将游戏切到前台，自行处理适龄提示和验证。",178,249,392,28,13,White);
                T("识别后仅提交一次，无法识别可辅助填写。剩余 "+s.Seconds+" 秒",178,277,392,28,13,Soft);
                Button("cancel","取消",461,339,108);break;
            case "reset":Ask("重置登录设置","关闭快捷登录，开启提醒并清除中英文校准。","保留账号和汉化设置。","defaults","重置");break;
            case "confirm":Ask("准备填写",s.Selected==null?"请选择账号":"本次账号　"+Mask(s.Selected.Name),
                 s.Layout==null?"首次使用须先校准。校准不会输入任何文字。":s.Selected!=null && !s.Selected.Available?"只填写账号。密码请手动输入，最后手动登录。":"清空两框。填写前核对焦点，密码可能因焦点错误而外露。","approve",s.Layout==null?"开始校准":"确认填写","手动填写");break;
            case "calibrate":Ask("校准登录框","请先进入登录页。校准只记录位置，不输入文字。","依次点账号框和密码框中央，分别按 F8、F9。","learn","开始校准");break;
            case "sequence":
                Frame("登录助手",264);
                T(s.Message,178,204,392,39,15,Gold,true);
                T(s.Message.StartsWith("校准")?"校准只记录位置，请按提示点击并保持鼠标不动。":
                    s.Message.Contains("F9")?"先确认输入光标在密码框中，再按 F9。":"先清空两框。点击账号框中央，保持鼠标不动。",178,249,392,28,13,White);
                T("先核对焦点再按键。不会自动提交。剩余 "+s.Seconds+" 秒。",178,277,392,28,13,Soft);
                Button("cancel","取消",461,339,108);break;
            case "busy":
                Frame("正在处理",216);
                T(s.Message,178,231,392,41,14,White);
                Box(180,287,387,7,3,0x0d0e10);Box(180,287,Math.Max(6,s.Percent*387/100),7,3,0xc69748);
                T("已用 "+s.Seconds+" 秒　·　请等待完成",180,315,388,34,13,Dim);
                break;
            case "report":
                Frame("操作详情",402);
                Button("export","导出诊断",180,408,118);Button("cancel","关闭",460,408,106);break;
            case "diagnose":
                Frame("启动诊断",332);
                string[] labels={"客户端","汉化状态","最近操作","配置语言","原生语言"};
                string[] values={s.Client.Title,s.Status,s.Last,s.Ready?s.ConfigLabel:"未选择","请在游戏中确认 GetLocale()"};
                for(int i=0;i<5;i++){T(labels[i],179,172+i*38,90,38,14,Soft);T(values[i],268,172+i*38,299,38,14,White,false,2);}
                Button("export","导出诊断",180,376,118);Button("cancel","关闭",460,376,106);break;
        }
    }
}
