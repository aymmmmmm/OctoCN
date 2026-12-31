using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;

internal sealed partial class Hub {
    internal readonly Profiles Store;
    internal readonly string Package;
    internal ClientProfile Client=new ClientProfile{Root="",Title="选择客户端"};
    internal LoginBook Book;
    internal LoginBook.Entry Selected,Edited;
    internal string Root {get{return Client.Root;}}
    internal bool Ready;
    internal string ConfigLabel="未确认";
    internal bool Zh,Remember,Running,Busy,Continuing,UpdatingEntry;
    internal string Notice="",Popup="",Query="",Filter="",ReturnPopup="",Last="尚未启动",Details="",Failure="",Message="";
    internal int GameState,Page,Topic,ReturnPage,PageNum,Offset,ClientIndex,Percent,Seconds,Drag=-1;
    internal EntryMode Mode=EntryMode.Choose;
    internal int FontChoice;
    internal bool Maps,Addons,Residual;
    internal string Donor="";
    internal bool Changed {get{return FontChoice!=Client.Font || Maps!=Client.Maps || Addons!=Client.Plugins || (Maps && Donor!=Client.Art);}}
    internal int ChoiceIndex {get{return Popup=="font"?FontChoice:String.IsNullOrEmpty(Donor)?0:1;}}
    internal string[] Choices {get{return Popup=="font"?Fonts:Sources;}}
    internal string Lang {get{return Zh?"zhCN":"enUS";}}
    internal LoginBook.Layout Layout {get{return Client.Layout(Zh);}}
    internal bool HasHelp {get{return Page==3;}}
    internal bool CanHelp {get{return Popup=="" || Popup=="font" || Popup=="source";}}
    internal string SearchInput {get{return Popup=="" && Page==0?"search":"";}}
    internal bool Prompt {get{return Client.Prompt;}}
    internal bool QuickAllowed {get{return Ready && Client.QuickLogin && Book!=null && SelectedHere && Page==0;}}
    internal bool Fresh {get{return Mode==EntryMode.Fresh || Mode==EntryMode.Addon;}}
    internal bool CanApply {get{return Fresh || Mode==EntryMode.Active || Mode==EntryMode.Upgrade || Mode==EntryMode.Lost || Mode==EntryMode.Update || Mode==EntryMode.Interrupted;}}
    internal bool NeedsRestore {get{return Mode==EntryMode.Legacy || Continuing;}}
    internal string Status {
        get{
            switch(Mode){
                case EntryMode.Active:return "简体中文已安装";
                case EntryMode.Fresh:return "尚未安装中文";
                case EntryMode.Upgrade:return "中文已安装，可升级";
                case EntryMode.Update:return "游戏已更新";
                case EntryMode.Lost:return "汉化需要修复";
                case EntryMode.Choose:return "请选择客户端";
                case EntryMode.Interrupted:return "上次操作未完成";
                case EntryMode.Legacy:return "旧版汉化待还原";
                case EntryMode.Addon:return "已安装提示插件";
                default:return "请检查客户端";
            }
        }
    }
    internal string PatchAction {
        get{
            if(!Ready)return "选择客户端";
            if(NeedsRestore)return Continuing?"继续还原":"还原英文";
            if(!CanApply)return "检查文件";
            return Fresh?"安装中文":Mode==EntryMode.Lost?"修复中文":Mode==EntryMode.Interrupted?"恢复安装":
                Mode==EntryMode.Update?"更新中文":Mode==EntryMode.Upgrade?"升级中文":Changed?"应用更改":UpdatingEntry?"更新启动入口":"重新安装";
        }
    }
    internal string LaunchAction {get{return !Ready?"选择客户端":Running?(Selected==null?"已启动":"准备填写"):Fresh?"安装中文":"启动无限";}}
    internal string[] Groups {get{return new[]{"全部分组"}.Concat(Client.Labels.Where(l=>l.Group.Length!=0).Select(l=>l.Group).Distinct(StringComparer.OrdinalIgnoreCase)).ToArray();}}
    internal LoginBook.Entry Entry(int index){return Book.Entries.First(e=>ClientProfile.Same(e.Name,Client.Labels[index].Account));}
    internal List<int> Visible {
        get{
            var list=new List<int>();
            if(Book==null)return list;
            string q=Query.Trim();
            for(int i=0;i<Client.Labels.Count;i++){
                var a=Client.Labels[i];
                if(Filter!="" && !ClientProfile.Same(a.Group,Filter))continue;
                if(q=="" || a.Group.IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0 || Entry(i).Match(q))list.Add(i);
            }
            return list;
        }
    }
    internal bool SelectedHere {get{return Selected!=null && Visible.Skip(PageNum*4).Take(4).Any(i=>Entry(i)==Selected);}}
    internal Hub(Profiles profiles,string package){Store=profiles;Package=package;}
    internal void Persist(){
        if(!Store.Save())Notice="列表设置暂未保存。请关闭其他版本后重新打开。";
    }
    internal bool ConfigChinese(){
        ConfigLabel="未确认";
        try{
            string path=Path.Combine(Root,@"_forever_\WTF\Config.wtf");
            Installer.CheckTree(path);
            if(File.Exists(path) && new FileInfo(path).Length<=1048576){
                foreach(string line in File.ReadLines(path)){
                    var m=Regex.Match(line,"^\\s*SET\\s+textLocale\\s+\"([a-zA-Z]{4})\"",RegexOptions.IgnoreCase);
                    if(m.Success){ConfigLabel=m.Groups[1].Value;return ConfigLabel=="zhCN";}
                }
            }
        }catch(Exception){}
        return false;
    }
    internal void Select(ClientProfile c){
        if(Book!=null)Book.EndSession();
        Query=Filter=Popup=Notice=Failure=Details="";Last="尚未启动";Running=false;GameState=0;
        Book=null;Selected=Edited=null;Remember=false;Mode=EntryMode.Choose;
        PageNum=Offset=0;UpdatingEntry=Continuing=Residual=false;
        Client=c??new ClientProfile{Root="",Title="选择客户端"};
        FontChoice=Client.Font;Maps=Client.Maps;Addons=Client.Plugins;Donor=Client.Art??"";
        Store.Last=Root;Ready=false;ConfigLabel="未确认";
        if(c==null){Page=1;return;}
        Zh=ConfigChinese();
        try{
            Book=new LoginBook(Store.Home,Root);Client.Import(Book,Zh);
            if(Client.Labels.Count>0)Selected=Entry(0);
        }catch(Exception){Book=null;Notice="本机账号库暂不可用，仍可启动并手动登录。";}
        Page=0;InspectQuick();
    }
    internal void InspectQuick(){
        if(Root==""){Mode=EntryMode.Choose;return;}
        Ready=File.Exists(Path.Combine(Root,"_forever_","Wow.exe")) && File.Exists(Path.Combine(Root,".octo-forever"));
        try{
            var app=new Installer(Root,Package,null);
            Mode=app.EntryForWindow(true,true);
            Continuing=Mode==EntryMode.Interrupted && app.RestoringNow();
        }
        catch(Exception ex){Mode=EntryMode.Invalid;Details=ex.Message;}
    }
    internal void SaveAccount(string name,string note,string group,string pass){
        group=group.Trim();
        if(group.Length>0 && (!LoginBook.Field(group,24) || group=="全部分组"))throw new ArgumentException("分组最多 24 个字符，请换一个名称。");
        var label=Edited==null?null:Client.Labels.First(l=>ClientProfile.Same(l.Account,Edited.Name));
        var e=Book.SaveForUse(Edited,name,note,Remember,pass);
        if(label==null){label=new ClientProfile.Label();Client.Labels.Add(label);}
        label.Account=e.Name;label.Group=group;
        Client.Sync(Book);Selected=e;Edited=null;Remember=false;Filter=Query=Popup="";PageNum=Client.Labels.IndexOf(label)/4;
        Notice=e.Session!=null?"密码仅本次可用，切换客户端或退出即清除。":e.Saved?"已在本机加密保存。":"账号已保存，密码请手动输入。";Persist();
    }
    internal void Reorder(int from,int to){
        Client.Move(from,to);Selected=Entry(to);PageNum=Math.Max(0,Visible.IndexOf(to)/4);Persist();
    }
    internal void Pick(int i){Selected=Entry(i);}
    internal void FitPage(){PageNum=Math.Max(0,Math.Min(PageNum,(Visible.Count-1)/4));}
    internal void Help(int topic){if(!HasHelp){ReturnPage=Page;ReturnPopup=Popup;}Popup="";Topic=topic;Page=3;}
    internal void Back(){Page=ReturnPage;Popup=ReturnPopup;ReturnPopup="";}
    internal void PopupList(string which){Offset=0;Popup=which;}
    internal void Input(string text){Query=text;PageNum=0;}
    internal void CommitOptions(){
        Client.Font=FontChoice;Client.Plugins=Addons;Client.Maps=Maps;Client.Art=Donor;
        Persist();
    }
    internal void Action(string id){
        string[] p=id.Split(':');int n=p.Length>1?Int32.Parse(p[1]):0;
        switch(p[0]){
            case "tab":case "link":if(n==3){if(!HasHelp)Help(0);}else Page=n;break;
            case "back":Back();break;
            case "topic":Topic=n;break;
            case "help":Help(n);break;
            case "guideKey":if(CanHelp){if(HasHelp)Back();else Help(Popup=="font"?1:Popup=="source"?2:Page==2?4:0);}break;
            case "cancel":Popup="";Edited=null;Remember=false;break;
            case "prev":PageNum--;FitPage();break;
            case "next":PageNum++;FitPage();break;
            case "clear":Query="";Filter="";PageNum=0;break;
            case "pick":Pick(n);break;
            case "pin":
                var tag=Client.Labels[n];tag.Pin=!tag.Pin;Client.Sync(Book);Selected=Entry(Client.Labels.IndexOf(tag));
                PageNum=Math.Max(0,Visible.IndexOf(Client.Labels.IndexOf(tag))/4);Persist();break;
            case "move":
                int i=Client.Labels.FindIndex(l=>ClientProfile.Same(l.Account,Edited.Name));
                if(i+n>=0 && i+n<Client.Labels.Count){Reorder(i,i+n);Notice="顺序已调整。";}break;
            case "delete":
                Book.Remove(Edited);Client.Sync(Book);if(Selected==Edited)Selected=null;Edited=null;
                if(!Groups.Contains(Filter))Filter="";FitPage();Popup="";Persist();break;
            case "groups":case "clients":case "font":case "source":case "diagnose":PopupList(id);break;
            case "filter":Filter=n==0?"":Groups[n];PageNum=0;Popup="";break;
            case "choose":if(Popup=="font")FontChoice=n;else Donor="";Popup="";break;
            case "maps":Maps=!Maps;break;
            case "addons":Addons=!Addons;break;
            case "recommend":FontChoice=0;Maps=Addons=true;Donor="";Notice=Changed?"已选推荐设置。点右下角按钮应用。":"已是推荐设置。";break;
            case "prompt":Client.Prompt=!Client.Prompt;Persist();break;
            case "quickSetting":
                if(!Client.QuickLogin){Popup="quickOptIn";break;}
                Client.QuickLogin=false;
                if(!Store.Save())Notice="仅本次关闭。设置保存失败，下次请先核对开关。";
                break;
            case "enableQuick":
                if(Popup!="quickOptIn" || !Ready)break;
                Popup="";Client.QuickLogin=true;
                if(!Store.Save()){Client.QuickLogin=false;Notice="未能保存，快捷登录未开启。";}
                else Notice="已开启。请在「登录游戏」双击要使用的账号。";
                break;
            case "defaults":
                Client.Chinese=Client.English=null;Client.Prompt=true;Client.QuickLogin=false;
                if(!Store.Save())Notice="仅本次重置。设置保存失败，下次请先核对开关。";
                break;
        }
    }
}
