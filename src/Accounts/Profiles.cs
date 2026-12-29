using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Drawing;
using System.Collections.Generic;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;

[DataContract] internal sealed class ClientProfile {
    [DataMember] public string Root,Title,Art="";
    [DataMember] public bool Maps=true,Plugins=true,Prompt=true;
    [DataMember] public int Font;
    [DataMember] public List<Label> Labels=new List<Label>();
    [DataMember] public int[] Chinese,English;
    [DataMember] public bool Imported;
    // Older profiles opt out automatically. Never inherit permission from Prompt.
    [DataMember(EmitDefaultValue=false)] public bool QuickLogin;
    [DataContract] internal sealed class Label {
        [DataMember] public string Account,Group="";
        [DataMember] public bool Pin;
    }
    internal static bool Same(string a,string b){return String.Equals(a,b,StringComparison.OrdinalIgnoreCase);}
    internal void Sync(LoginBook b){
        Labels.RemoveAll(t=>!b.Entries.Any(e=>Same(t.Account,e.Name)));
        foreach(var e in b.Entries)if(!Labels.Any(t=>Same(t.Account,e.Name)))Labels.Add(new Label{Account=e.Name});
        Labels=Labels.OrderByDescending(x=>x.Pin).ToList();
    }
    internal void Move(int i,int j){
        if(i==j || i<0 || j<0 || i>=Labels.Count || j>=Labels.Count)return;
        Label a=Labels[i],b=Labels[j];
        a.Pin=b.Pin;Labels.RemoveAt(i);Labels.Insert(j,a);
    }
    internal void Layout(bool zh,LoginBook.Layout value){
        if(value!=null && !value.Valid)throw new InvalidDataException();
        var v=value==null?null:new[]{value.Size.Width,value.Size.Height,value.Account.X,value.Account.Y,value.Password.X,value.Password.Y};
        if(zh)Chinese=v;else English=v;
    }
    internal LoginBook.Layout Layout(bool zh){
        var v=zh?Chinese:English;
        if(v==null || v.Length!=6)return null;
        var pos=new LoginBook.Layout{Size=new Size(v[0],v[1]),Account=new Point(v[2],v[3]),Password=new Point(v[4],v[5])};
        return pos.Valid?pos:null;
    }
    internal void Import(LoginBook b,bool zh){
        if(!Imported){
            if(b.Positions!=null)Layout(zh,b.Positions);
            if(File.Exists(b.FileName))Prompt=b.ShowWithPlay;
            Imported=true;
        }
        Sync(b);
    }
}

[DataContract] internal sealed class Profiles {
    [DataMember] public List<ClientProfile> Clients=new List<ClientProfile>();
    [DataMember] public string Last;
    internal string Home,FileName;
    byte[] stamp;
    internal bool Unavailable;
    static readonly byte[] Scope=Encoding.UTF8.GetBytes("OctoCN/clients/570");
    internal ClientProfile Find(string path){return Clients.FirstOrDefault(c=>ClientProfile.Same(c.Root,path));}
    internal ClientProfile Add(string path,string title){
        string root=Path.GetFullPath(ClientFolders.Normalize(path)).TrimEnd('\\');
        if(!ClientFolders.Local(root) || !File.Exists(Path.Combine(root,".octo-forever")) ||
            !File.Exists(Path.Combine(root,"_forever_","Wow.exe")))throw new ArgumentException("请选择含 _forever_ 和 Data 的无限客户端根目录。");
        Installer.CheckTree(root);
        if(Find(root)!=null)throw new ArgumentException("该客户端已在列表中。");
        var c=new ClientProfile{Root=root,Title=String.IsNullOrWhiteSpace(title)?Path.GetFileName(root):title.Trim()};
        Clients.Add(c);return c;
    }
    static byte[] Read(string file){
        Installer.CheckTree(file);
        if(!File.Exists(file))return null;
        if(new FileInfo(file).Length>8*1024*1024)throw new InvalidDataException();
        return File.ReadAllBytes(file);
    }
    internal static Profiles Load(string home){
        var path=Path.Combine(home,"OctoCN","clients-570.dat");
        var p=new Profiles{Home=home,FileName=path};
        try{
            var raw=Read(path);
            if(raw!=null){
                byte[] clear=ProtectedData.Unprotect(raw,Scope,DataProtectionScope.CurrentUser);
                try{
                    using(var stream=new MemoryStream(clear)){
                        var saved=(Profiles)new DataContractJsonSerializer(typeof(Profiles)).ReadObject(stream);
                        foreach(var c in saved.Clients)if(!ClientFolders.Local(c.Root) || c.Labels==null || c.Font<0 || c.Font>3 || c.Title==null)
                            throw new InvalidDataException();
                        p.Clients=saved.Clients;p.Last=saved.Last;p.stamp=raw;
                    }
                }finally{Array.Clear(clear,0,clear.Length);}
            }
        }catch(Exception){p.Unavailable=true;}
        return p;
    }
    internal void LegacySelection(){
        if(Clients.Count>0)return;
        try{
            string path=Path.Combine(Home,"OctoCN","selection.txt");
            Installer.CheckTree(path);
            if(!File.Exists(path)||new FileInfo(path).Length>4096)return;
            var lines=File.ReadAllLines(path);int font;
            if(lines.Length!=5 || !int.TryParse(lines[1],out font) || font<0 || font>3)return;
            var c=Add(lines[0],"");Last=c.Root;
            c.Font=font;c.Plugins=lines[2]=="yes";c.Maps=lines[3]=="yes";
            if(ClientFolders.Local(lines[4]))c.Art=lines[4];
        }catch(Exception){}
    }
    internal bool IsCurrent(){
        if(Unavailable || stamp==null)return false;
        var current=Read(FileName);
        return current!=null && current.SequenceEqual(stamp);
    }
    internal bool Save(){
        if(Unavailable)return false;
        try{
            Installer.CheckTree(FileName);
            Directory.CreateDirectory(Path.GetDirectoryName(FileName));
            using(var fence=new FileStream(FileName+".lock",FileMode.CreateNew,FileAccess.Write,FileShare.None,1,FileOptions.DeleteOnClose)){
                byte[] old=Read(FileName);
                if((old==null)!=(stamp==null) || old!=null && !old.SequenceEqual(stamp))return false;
                byte[] data;
                using(var ms=new MemoryStream()){
                    new DataContractJsonSerializer(typeof(Profiles)).WriteObject(ms,this);
                    byte[] clear=ms.ToArray();
                    try{data=ProtectedData.Protect(clear,Scope,DataProtectionScope.CurrentUser);}
                    finally{Array.Clear(clear,0,clear.Length);}
                }
                if(data.Length>8*1024*1024)return false;
                string tmp=FileName+"."+Guid.NewGuid().ToString("N")+".tmp";
                try{
                    using(var output=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){output.Write(data,0,data.Length);output.Flush(true);}
                    if(stamp==null)File.Move(tmp,FileName);else File.Replace(tmp,FileName,null);
                    stamp=data;
                }finally{if(File.Exists(tmp))File.Delete(tmp);}
            }
            return true;
        }catch(Exception){return false;}
    }
}
