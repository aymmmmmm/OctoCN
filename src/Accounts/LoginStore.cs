using System;
using System.IO;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Security.Cryptography;

// Local records only. Neither the installer journal nor the diagnostic exporter
// has an account store reference. The outer envelope never contains a clear password.
internal sealed class LoginBook {
    internal sealed class Entry {
        internal string Name,Note;
        internal byte[] Secret;
        // Volatile, protected with CurrentUser and the same per-account scope.
        // Commit only serializes Secret. Session-only material never enters the book.
        internal byte[] Session;
        internal bool Available {get{return Saved || Session!=null;}}
        internal void Forget(){if(Session!=null)Array.Clear(Session,0,Session.Length);Session=null;}
        internal bool Saved {get{return Secret.Length>0;}}
        internal bool Match(string s){
            return Name.IndexOf(s,StringComparison.OrdinalIgnoreCase)>=0 ||
                   Note.IndexOf(s,StringComparison.OrdinalIgnoreCase)>=0;
        }
    }
    internal sealed class Layout {
        internal Size Size;
        internal Point Account,Password;
        internal bool Valid {
            get{return Size.Width>=400 && Size.Height>=300 && Account.X>0 && Account.Y>0 &&
                Password.X>0 && Password.Y>Account.Y+20 && Password.Y<Size.Height &&
                Account.X<Size.Width && Password.X<Size.Width;}
        }
        internal bool Near(Size size,Point p,bool password){
            var q=password?Password:Account;
            return Valid && size==Size && Math.Abs((long)p.X-q.X)<=20 && Math.Abs((long)p.Y-q.Y)<=8;
        }
    }
    const int Maximum=1024*1024;
    const string Version="OctoCN.Login/1";
    readonly string id;
    readonly byte[] scope;
    internal readonly string FileName;
    byte[] snapshot;
    internal List<Entry> Entries=new List<Entry>();
    internal Layout Positions;
    internal bool ShowWithPlay;
    static readonly UTF8Encoding Utf8=new UTF8Encoding(false,true);

    internal LoginBook(string parent,string root){
        if(!Path.IsPathRooted(parent) || !Path.IsPathRooted(root))throw new InvalidDataException();
        scope=Utf8.GetBytes(Version+"/"+Path.GetFullPath(root).TrimEnd('\\').ToUpperInvariant());
        using(var sha=SHA256.Create())id=BitConverter.ToString(sha.ComputeHash(scope)).Replace("-","");
        FileName=Path.Combine(parent,"OctoCN","ForeverLogin",id+".dat");
        Read();
    }
    internal static LoginBook ForRoot(string root){
        return new LoginBook(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),root);
    }
    static void Require(bool ok){if(!ok)throw new InvalidDataException("本机登录资料格式无效。");}
    internal static bool Field(string s,int max){
        return !String.IsNullOrEmpty(s) && s.Length<=max && !s.Any(c=>Char.IsControl(c) ||
            Char.IsSurrogate(c) || c=='\u2028' || c=='\u2029');
    }
    byte[] Extra(string name){return Utf8.GetBytes(Version+"/password/"+id+"/"+name);}
    static byte[] Protect(byte[] raw,byte[] entropy){
        try{return ProtectedData.Protect(raw,entropy,DataProtectionScope.CurrentUser);}
        finally{Array.Clear(raw,0,raw.Length);}
    }
    // One confirmed F9 field or one opt-in double-click on a verified password control.
    internal void WithSecret(Entry entry,Action<char[]> use){
        Require(Entries.Contains(entry) && entry.Available);
        var latest=ReadBytes();
        Require(latest!=null && latest.SequenceEqual(snapshot));
        byte[] raw=ProtectedData.Unprotect(entry.Saved?entry.Secret:entry.Session,Extra(entry.Name),DataProtectionScope.CurrentUser);
        try{
            char[] value=Utf8.GetChars(raw);
            try{
                Require(value.Length>0 && value.Length<=128 && !value.Any(c=>Char.IsControl(c)||Char.IsSurrogate(c)||c=='\u2028'||c=='\u2029'));
                use(value);
            }finally{Array.Clear(value,0,value.Length);}
        }finally{Array.Clear(raw,0,raw.Length);}
    }
    byte[] ReadBytes(){
        Installer.CheckTree(FileName);
        if(!File.Exists(FileName))return null;
        using(var s=File.OpenRead(FileName)){
            Require(s.Length>0 && s.Length<=Maximum);
            using(var r=new BinaryReader(s))return r.ReadBytes((int)s.Length);
        }
    }
    void Read(){
        snapshot=ReadBytes();
        if(snapshot==null)return;
        byte[] buffer=ProtectedData.Unprotect(snapshot,scope,DataProtectionScope.CurrentUser);
        try{
            using(var r=new BinaryReader(new MemoryStream(buffer,false),Utf8)){
                Require(r.ReadString()==Version);
                ShowWithPlay=r.ReadBoolean();
                if(r.ReadBoolean()){
                    Positions=new Layout{Size=new Size(r.ReadInt32(),r.ReadInt32()),
                        Account=new Point(r.ReadInt32(),r.ReadInt32()),Password=new Point(r.ReadInt32(),r.ReadInt32())};
                    Require(Positions.Valid);
                }
                int count=r.ReadInt32();Require(count>=0 && count<=512);
                var keys=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for(int i=0;i<count;i++){
                    var row=new Entry{Name=r.ReadString(),Note=r.ReadString()};
                    Require(Field(row.Name,128) && keys.Add(row.Name) && (row.Note=="" || Field(row.Note,128)));
                    int n=r.ReadInt32();Require(n>=0 && n<=8192);
                    row.Secret=r.ReadBytes(n);Require(row.Secret.Length==n);
                    Entries.Add(row);
                }
                Require(r.BaseStream.Position==buffer.Length);
            }
        }finally{Array.Clear(buffer,0,buffer.Length);}
    }
    void Commit(List<Entry> rows,Layout pos,bool show){
        Require(rows.Count<=512 && (pos==null || pos.Valid));
        byte[] ciphertext;
        using(var stream=new MemoryStream())
        using(var w=new BinaryWriter(stream,Utf8)){
            w.Write(Version);w.Write(show);w.Write(pos!=null);
            if(pos!=null){
                w.Write(pos.Size.Width);w.Write(pos.Size.Height);
                w.Write(pos.Account.X);w.Write(pos.Account.Y);w.Write(pos.Password.X);w.Write(pos.Password.Y);
            }
            w.Write(rows.Count);
            foreach(var item in rows){
                w.Write(item.Name);w.Write(item.Note);w.Write(item.Secret.Length);w.Write(item.Secret);
            }
            w.Flush();
            ciphertext=Protect(stream.ToArray(),scope);
            Array.Clear(stream.GetBuffer(),0,(int)stream.Length);
        }
        Require(ciphertext.Length<=Maximum);
        Installer.CheckTree(FileName);
        Directory.CreateDirectory(Path.GetDirectoryName(FileName));
        using(var fence=new FileStream(FileName+".lock",FileMode.CreateNew,FileAccess.Write,FileShare.None,1,FileOptions.DeleteOnClose)){
            var now=ReadBytes();
            if((now==null)!=(snapshot==null) || (now!=null && !now.SequenceEqual(snapshot)))
                throw new InvalidOperationException("本机资料已更新。请关闭助手后重新打开。");
            string temp=FileName+"."+Guid.NewGuid().ToString("N")+".new";
            try{
                using(var s=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                    s.Write(ciphertext,0,ciphertext.Length);s.Flush(true);
                }
                if(snapshot==null)File.Move(temp,FileName);
                else File.Replace(temp,FileName,null);
            }finally{if(File.Exists(temp))File.Delete(temp);}
        }
        Entries=rows;Positions=pos;ShowWithPlay=show;snapshot=ciphertext;
    }
    internal Entry Save(Entry edited,string name,string note,bool remember,string password){
        name=name.Trim();note=note.Trim();
        if(!Field(name,128) || (note.Length>0 && !Field(note,128)))
            throw new ArgumentException("请填写账号。账号和备注各限 128 个常用字符，不能包含换行。");
        if(Entries.Any(e=>e!=edited && String.Equals(name,e.Name,StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("已存在相同账号，请编辑原记录。");
        var next=new Entry{Name=name,Note=note,Secret=new byte[0]};
        if(remember){
            if(password.Length>0){
                if(!Field(password,128))throw new ArgumentException("密码包含无法填写的字符，或长度超出 128。");
                next.Secret=Protect(Utf8.GetBytes(password),Extra(name));
            }else if(edited!=null && edited.Name==name && edited.Available)
                next.Secret=edited.Saved?edited.Secret:(byte[])edited.Session.Clone();
            else throw new ArgumentException("请填写密码，或取消本机保存。更改账号名后需重新输入密码。");
        }
        var rows=new List<Entry>(Entries);
        if(edited==null)rows.Add(next);
        else {Require(Entries.Contains(edited));rows[rows.IndexOf(edited)]=next;}
        Commit(rows,Positions,ShowWithPlay);return next;
    }
    internal void EndSession(){foreach(var e in Entries)e.Forget();}
    internal Entry SaveForUse(Entry edited,string name,string note,bool remember,string password){
        byte[] transient=null;
        if(!remember && !String.IsNullOrEmpty(password)){
            if(!Field(password,128))throw new ArgumentException("密码包含无法填写的字符，或长度超出 128。");
            transient=Protect(Utf8.GetBytes(password),Extra(name.Trim()));
        }else if(!remember && edited!=null && edited.Session!=null && edited.Name==name.Trim()){
            transient=(byte[])edited.Session.Clone();
        }
        try{
            var row=Save(edited,name,note,remember,password);
            if(edited!=null)edited.Forget();
            row.Session=transient;transient=null;
            return row;
        }finally{if(transient!=null)Array.Clear(transient,0,transient.Length);}
    }
    internal void Remove(Entry item){
        var rows=new List<Entry>(Entries);Require(rows.Remove(item));Commit(rows,Positions,ShowWithPlay);item.Forget();
    }
    internal void Calibrate(Layout pos){Commit(Entries,pos,ShowWithPlay);}
    internal void SetShow(bool show){Commit(Entries,Positions,show);}
}
