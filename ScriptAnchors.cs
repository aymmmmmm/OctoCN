using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Collections.Generic;

// Applied to *unknown* hotfixes. Scan the unmodified source once. Never look
// for a later hunk in a block inserted by an earlier hunk.
internal static partial class LuaPatcher {
    sealed class Scope {
        internal string Header;
        internal int Cursor;
    }
    sealed class Lexed {
        internal readonly bool[] Hidden;
        internal readonly HashSet<int> Comments=new HashSet<int>();
        internal readonly SortedDictionary<int,string> Frames=new SortedDictionary<int,string>();
        internal bool Valid;
        static bool Word(char ch){return ch=='_' || (ch>='a' && ch<='z') || (ch>='A' && ch<='Z') || (ch>='0' && ch<='9');}
        static int Bracket(string t,int i){
            if(i>=t.Length || t[i]!='[')return -1;
            int j=i+1;
            while(j<t.Length && t[j]=='=')j++;
            if(j>=t.Length || t[j]!='[')return -1;
            string close="]"+new string('=',j-i-1)+"]";
            int end=t.IndexOf(close,j+1,StringComparison.Ordinal);
            return end<0?-2:end+close.Length;
        }
        internal Lexed(string t){
            Hidden=new bool[t.Length];
            var stack=new Stack<Scope>();
            stack.Push(new Scope{Header="chunk"});
            Frames[0]="chunk";
            int i=0;
            while(i<t.Length){
                int start=i;
                char ch=t[i];
                if(ch=='\0')return;
                if(ch=='-' && i+1<t.Length && t[i+1]=='-'){
                    Comments.Add(start);
                    i=Bracket(t,i+2);
                    if(i==-2)return;
                    if(i<0){i=start+2;while(i<t.Length && t[i]!='\n' && t[i]!='\r')i++;}
                }else if(ch=='[' && Bracket(t,i)!=-1){
                    i=Bracket(t,i);
                    if(i<0)return;
                }else if(ch=='"' || ch=='\''){
                    i++;
                    while(i<t.Length && t[i]!=ch){
                        if(t[i]=='\r' || t[i]=='\n')return;
                        if(t[i]=='\\'){
                            i++;
                            if(i>=t.Length)return;
                            if(t[i]=='\r' && i+1<t.Length && t[i+1]=='\n')i++;
                            else if(t[i]=='z'){i++;while(i<t.Length && Char.IsWhiteSpace(t[i]))i++;continue;}
                        }
                        i++;
                    }
                    if(i==t.Length)return;
                    i++;
                }else if(Word(ch)){
                    i++;
                    while(i<t.Length && Word(t[i]))i++;
                    string word=t.Substring(start,i-start);
                    if(word=="function"){
                        int j=i;
                        while(j<t.Length && (Word(t[j]) || t[j]==':' || t[j]=='.' || Char.IsWhiteSpace(t[j])))j++;
                        if(j>=t.Length || t[j]!='(')return;
                        string name=t.Substring(i,j-i).Trim();
                        if(name.Length==0){
                            var parent=stack.First(s=>s.Header!=null);
                            name="#"+(++parent.Cursor);
                        }
                        stack.Push(new Scope{Header=name});
                        Frames[i]=String.Join("/",stack.Reverse().Where(s=>s.Header!=null).Select(s=>s.Header));
                    }else if(word=="do" || word=="repeat" || word=="if")stack.Push(new Scope());
                    else if(word=="end" || word=="until"){
                        if(stack.Count<=1)return;
                        if(stack.Pop().Header!=null)
                            Frames[i]=String.Join("/",stack.Reverse().Where(s=>s.Header!=null).Select(s=>s.Header));
                    }
                    continue;
                }else {i++;continue;}
                for(int j=start;j<i;j++)Hidden[j]=true;
            }
            Valid=stack.Count==1;
        }
        internal string Fingerprint(string text,int start,int length){
            int i=start,end=i+length;
            while(i<end && (Char.IsWhiteSpace(text[i]) || text[i]=='\ufeff'))i++;
            if(i>=end || Hidden[i])return null;
            // Both ends of an edit must stay in the reviewed function(s).
            string a="chunk",b="chunk";
            foreach(var f in Frames){
                if(f.Key>end)break;
                if(f.Key<=i)a=f.Value;
                b=f.Value;
            }
            return a+"|"+b;
        }
    }
    internal static bool Statement(string text,int start,int length){
        if(start<0 || length<=0 || start>text.Length-length)return false;
        var lex=new Lexed(text);
        return lex.Valid && lex.Fingerprint(text,start,length)!=null;
    }
    sealed class Cut {
        internal int At,Length;
        internal string Value;
    }
    static int Unique(string body,string anchor){
        if(String.IsNullOrEmpty(anchor))return -1;
        int first=body.IndexOf(anchor,StringComparison.Ordinal);
        if(first<0)return -1;
        return body.IndexOf(anchor,first+1,StringComparison.Ordinal)<0?first:-2;
    }
    internal static string ScopeDigest(LuaScriptSpec spec,string live,out string edited){
        edited=null;
        if(spec.Hunks==null || spec.Hunks.Length==0)return null;
        var code=new Lexed(live);
        if(!code.Valid)return null;
        var cuts=new List<Cut>();
        int next=0;
        var fingerprint=new StringBuilder();
        foreach(var h in spec.Hunks){
            bool header=(h.Flags&1)!=0 && String.IsNullOrWhiteSpace(h.CoreOld);
            int i=header?live.IndexOf(h.CtxOld,StringComparison.Ordinal):Unique(live,h.CtxOld);
            if(i==-2 || h.CtxOld.Length==0)return null;
            string old=h.CtxOld,value=h.CtxNew;
            int start=i<0?-1:h.CtxOld.IndexOf(h.CoreOld,StringComparison.Ordinal);
            if(i<0){
                if(h.CoreOld.Length<12)return null;
                i=Unique(live,h.CoreOld);old=h.CoreOld;value=h.CoreNew;start=0;
            }
            if(i<next || start<0)return null;
            string scope;
            if(header){
                // The reviewed host starts with one of four identical headers.
                // Any new occurrence, even in a comment, is ambiguous.
                int expected=spec.Fid==5613055?4:1,count=0;
                for(int at=i;at>=0;at=live.IndexOf(old,at+1,StringComparison.Ordinal))
                    if(++count>expected)return null;
                if(count!=expected)return null;
                if(cuts.Count!=0 || (h.CoreOld.Length==0 && !value.EndsWith(old,StringComparison.Ordinal)))return null;
                for(int j=0;j<i;j++)if(!code.Hidden[j] && !Char.IsWhiteSpace(live[j]) && live[j]!='\ufeff')return null;
                if(code.Hidden[i] && !code.Comments.Contains(i))return null;
                scope="header";
            }else scope=code.Fingerprint(live,i+start,h.CoreOld.Length);
            if(scope==null)return null;
            fingerprint.Append(scope).Append('\n');
            next=i+old.Length;
            cuts.Add(new Cut{At=i,Length=old.Length,Value=value});
        }
        var buf=new StringBuilder();
        int cursor=0;
        foreach(var cut in cuts){
            buf.Append(live,cursor,cut.At-cursor).Append(cut.Value);
            cursor=cut.At+cut.Length;
        }
        edited=buf.Append(live,cursor,live.Length-cursor).ToString();
        if(live==edited)return null;
        return CascHash.Sha256Hex(Utf8NoBom.GetBytes(fingerprint.ToString()));
    }
    static bool ApplyReviewedHotfix(LuaScriptSpec spec,string live,out string edited){
        if(spec.IsHost && (live.Contains("OctoCN52Lookup") || live.Contains("cn52dispatch"))){edited=null;return false;}
        string expected;
        string digest=ScopeDigest(spec,live,out edited);
        return digest!=null && PatchScopes.TryGetValue(spec.Fid,out expected) && expected==digest;
    }
    // The two current non-baseline matches have verified source hashes. The
    // appearance panel additionally changed control flow. Its translation is
    // literally reversible, including both server confirmation notices.
    static bool Known70938(int fid,string sha){
        return (fid==7211412 && sha=="c660f3d33bad5f302161023f03e1490be67f327e773680046013c9c30831ddd5") ||
            (fid==13200107 && sha=="7734b0af3c3ff22ad8c19ebf854511bd13ca867cff8cf0ebad548653cf0de886");
    }
    internal static readonly string[,] PanelLabels={
        {"Show Helm","显示头盔"},{"Show Cloak","显示披风"},{"Equipment appearance","装备外观"},
        {"Could not request equipment appearance. Reopen this panel to retry.","无法获取装备外观。请重新打开面板再试。"},
        {"Could not send the appearance change. Click again to retry.","无法发送外观更改。请再次点击重试。"},
        {"Reading equipment appearance from the server...","正在从服务器读取装备外观……"},
        {"Server state has not arrived. Close and reopen this panel to retry.","尚未收到服务器状态。请重新打开面板再试。"},
        {"Waiting for the server to confirm the change...","正在等待服务器确认更改……"},
        {"Checking the server's current appearance state...","正在核对服务器上的外观状态……"},
        {"Server confirmation is unavailable. Reopen this panel to retry.","未能获得服务器确认。请重新打开面板再试。"},
        {"Server visibility state is unavailable.","无法获取服务器上的外观显示状态。"},
        {"Equipment appearance is server confirmed.","服务器已确认装备外观。"},
        {"These choices are saved by the realm for this character.","服务器会为当前角色保存这些设置。"},
        {"Equipment appearance is available in the world.","进入游戏世界后即可设置装备外观。"}
    };
    static string Panel(string source){
        for(int i=0;i<PanelLabels.GetLength(0);i++){
            string from="\""+PanelLabels[i,0]+"\"",to="\""+PanelLabels[i,1]+"\"";
            int expected=(i==7 || i==13)?2:1;
            if(source.Contains(to) || source.Split(new[]{from},StringSplitOptions.None).Length!=expected+1)return null;
            source=source.Replace(from,to);
        }
        return source;
    }
}
