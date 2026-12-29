using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

// User preferences only. Read the current standard file after a successful
// launch. The 5.4 profile, audio language, launcher files and logs are not inputs.
internal static class ClientTextPreference {
    const int Limit=1024*1024;
    // Use a reversible single-byte mapping so non-ASCII bytes in other lines
    // never pass through a charset conversion.
    static readonly Encoding Bytes=Encoding.GetEncoding(28591);
    static readonly Regex Key=new Regex(@"(?im)^[ \t]*SET[ \t]+textLocale(?=[ \t\r\n]|\z)",RegexOptions.CultureInvariant);
    static readonly Regex Line=new Regex(@"(?im)^([ \t]*SET[ \t]+textLocale[ \t]+"")([a-z]{4})(""[ \t]*(?:#[^\r\n]*)?\r?)$",RegexOptions.CultureInvariant);
    internal static byte[] Chinese(byte[] original){
        if(original==null || original.Length>Limit || Array.IndexOf(original,(byte)0)>=0)
            throw new InvalidDataException("非标准文本配置。");
        int start=original.Length>=3 && original[0]==239 && original[1]==187 && original[2]==191 ? 3 : 0;
        string text=Bytes.GetString(original,start,original.Length-start);
        int count=Key.Matches(text).Count;
        if(text.Replace("\r\n","").IndexOf('\r')>=0 || count!=Line.Matches(text).Count)
            throw new InvalidDataException("无法确认语言字段格式。");
        string result;
        if(count==0){
            string nl=text.Contains("\n") && !text.Contains("\r\n") ? "\n" : "\r\n";
            result=text+((text.Length>0 && !text.EndsWith("\n",StringComparison.Ordinal))?nl:"")+"SET textLocale \"zhCN\""+nl;
        }else result=Line.Replace(text,m=>m.Groups[1].Value+"zhCN"+m.Groups[3].Value);
        if(result==text)return original;
        if(result.Length+start>Limit)throw new InvalidDataException();
        byte[] edited=new byte[result.Length+start];
        Buffer.BlockCopy(original,0,edited,0,start);
        Bytes.GetBytes(result,0,result.Length,edited,start);
        return edited;
    }
    static byte[] Read(string path){
        Installer.CheckTree(path);
        using(var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
            if(file.Length>Limit)throw new InvalidDataException();
            using(var r=new BinaryReader(file)){
                int n=(int)file.Length;
                var b=r.ReadBytes(n);
                if(n!=b.Length || file.Length!=n)throw new IOException();
                return b;
            }
        }
    }
    internal static bool Publish(string path,byte[] before,byte[] after){
        if(Object.ReferenceEquals(before,after))return true;
        string tmp=Path.Combine(Path.GetDirectoryName(path),"OctoCN-"+Guid.NewGuid().ToString("N")+".tmp");
        bool created=false;
        try{
            using(var file=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                created=true;
                file.Write(after,0,after.Length);
            }
            // Do not revert any change the client made to another setting.
            if(!Read(path).SequenceEqual(before))return false;
            File.Replace(tmp,path,null);created=false;return true;
        }finally{if(created)File.Delete(tmp);}
    }
    internal static string Apply(string path){
        for(int attempt=0;;attempt++){
            try{
                var before=Read(path);
                if(before.Length==0)return "empty";
                var after=Chinese(before);
                if(!Publish(path,before,after))return "concurrent-edit";
                // A readback verifies the file only, never the in-game API.
                var actual=Read(path);
                if(!Object.ReferenceEquals(Chinese(actual),actual))return "not-retained";
                return Object.ReferenceEquals(after,before)?"already-zhCN":"wrote-zhCN";
            }catch(FileNotFoundException){return "missing";}
             catch(DirectoryNotFoundException){return "missing";}
             catch(InvalidDataException){return "unsupported";}
             catch(IOException e){
                int reason=e.HResult & 65535;
                if((reason!=32 && reason!=33) || attempt>=4)return "io";
                Thread.Sleep(20);
            }
        }
    }
}
