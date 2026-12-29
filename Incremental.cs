using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

internal sealed partial class Installer {
    // A hit requires the same open file, including the NTFS change sequence. The
    // caller retains the read handle without write/delete sharing through commit.
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool GetFileInformationByHandle(SafeFileHandle h,[Out] byte[] info);
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool GetFileInformationByHandleEx(SafeFileHandle h,int type,[Out] byte[] info,uint size);
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool DeviceIoControl(SafeFileHandle h,uint code,IntPtr input,int n,[Out] byte[] data,int size,out int bytes,IntPtr asyncHandle);
    static string Stamp(FileStream f){
        byte[] info=new byte[52],basic=new byte[40],record=new byte[4096];
        int n;
        var h=f.SafeFileHandle;
        if(!GetFileInformationByHandle(h,info) || !GetFileInformationByHandleEx(h,0,basic,40) ||
           !DeviceIoControl(h,0x900eb,IntPtr.Zero,0,record,record.Length,out n,IntPtr.Zero) ||
           n<60 || BitConverter.ToUInt16(record,4)!=2 || BitConverter.ToInt64(record,24)<=0 ||
           BitConverter.ToInt64(basic,24)<=0)return null;
        return String.Join(":",BitConverter.ToUInt32(info,28),BitConverter.ToUInt64(info,44),
            BitConverter.ToInt64(basic,0),BitConverter.ToInt64(basic,16),BitConverter.ToInt64(basic,24),
            f.Length,BitConverter.ToUInt64(record,8),BitConverter.ToInt64(record,24));
    }

    const string CachePath=Store+"/incremental/";
    string AssetPath {get{return CachePath+"5.6/"+official.Code+"-"+Reference.Code+"-"+target.Code+"/";}}
    string PartPath(string part){return part=="volumes"?CachePath:AssetPath;}
    internal int ReusedVolumes,ReadVolumes,ReusedAssets;
    readonly Dictionary<string,string> stamps=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string,string> outputs=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
    byte[] Entropy(string part){return HashText("OctoCN/cache/1/"+Root.ToUpperInvariant()+"/"+(part=="volumes"?part:AssetPath+part));}
    static byte[] HashText(string value){var b=Encoding.UTF8.GetBytes(value);return CascHash.Sha256Bytes(b,0,b.Length);}
    byte[] OpenMemo(string part){
        string file=P(PartPath(part)+part+".dat");
        if(!File.Exists(file) || new FileInfo(file).Length>4*1024*1024)return null;
        return ProtectedData.Unprotect(File.ReadAllBytes(file),Entropy(part),DataProtectionScope.CurrentUser);
    }
    void SaveMemo(string part,byte[] data){
        Atomic(PartPath(part)+part+".dat",ProtectedData.Protect(data,Entropy(part),DataProtectionScope.CurrentUser),true);
    }
    // Same-root, one-shot handoff for a failed first native attempt only.
    // VolumeHash still opens, pins and re-identifies every file. No language
    // assets, open handles or unfinished install state cross this boundary.
    Dictionary<string,string> retryVolumes;
    void BeginMemo(){
        memoChanged=false;ReusedVolumes=ReadVolumes=ReusedAssets=0;
        stamps.Clear();outputs.Clear();assetIndex.Clear();nextAssets.Clear();assetBudget=artBudget=0;
        try{
            var data=OpenMemo("volumes");
            if(data!=null)foreach(string line in Encoding.UTF8.GetString(data).Split('\n')){
                string[] x=line.Split('|');
                if(x.Length==2 && x[1].Length==64)stamps.Add(x[0],x[1]);
            }
        }catch(Exception){stamps.Clear();}
        if(retryVolumes!=null){
            foreach(var item in retryVolumes)stamps[item.Key]=item.Value;
            if(retryVolumes.Count>0)memoChanged=true;
            retryVolumes=null;
        }
    }
    // Window scans do not mutate disk or replace the transaction's cache.
    // Keep only a small process-local set of strongly identified overlay digests.
    static readonly Dictionary<string,string> previews=new Dictionary<string,string>();
    bool preview;
    internal EntryMode PreviewInstalled(bool setup){
        BeginMemo();damaged.Clear();preview=true;
        try{return InstalledMode(setup);}
        finally{preview=false;}
    }
    bool PreviewHit(string key,out string digest){
        digest=null;
        if(!preview)return false;
        lock(previews)return previews.TryGetValue(Root.ToUpperInvariant()+"|"+key,out digest);
    }
    bool memoChanged;
    string VolumeHash(string rel,FileStream f){
        var s=Stamp(f);
        string key=rel+":"+s,hash;
        if(s!=null && (stamps.TryGetValue(key,out hash) || PreviewHit(key,out hash))){
            ReusedVolumes++;
        }else{
            hash=Digest(f);
            ReadVolumes++;
            if(s==null)return hash;
            Need(s==Stamp(f),"校验过程中分卷变化，请重新检查。");
            if(preview){
                lock(previews){
                    if(previews.Count>=128)previews.Clear();
                    previews[Root.ToUpperInvariant()+"|"+key]=hash;
                }
            }else{stamps[key]=hash;memoChanged=true;}
        }
        outputs[key]=hash;
        return hash;
    }
    void CheckOriginalDigests(TransactionPlan plan){
        if(MetadataOnlyTest || !plan.SameIndex)return;
        using(var pins=new PinnedFiles()){
            foreach(var pair in plan.Volumes){
                var f=pins.Read(P(pair.Key));
                Need(VolumeHash(pair.Key,f)==pair.Value,"原版分卷与当前备份不一致，已停止。请先完成官方校验。"+pair.Key);
            }
        }
    }
    void SaveVolumes(){
        if(!memoChanged || outputs.Count==0)return;
        try{
            SaveMemo("volumes",Encoding.UTF8.GetBytes(String.Join("\n",outputs.Select(e=>e.Key+"|"+e.Value))));
            memoChanged=false;
        }catch(Exception){Result+="\r\n无法保存校验缓存，下次将重新核对分卷。";}
    }

    // One bounded pack, authenticated independently of game files. Never restore a
    // manifest, original, volume location or index from this optimization cache.
    sealed class Asset {
        internal byte[] Blob,CK,EK;
        internal int Size,A,B;
        internal string Note;
        internal CascRecord Record(byte[] old){
            return new CascRecord{OldCKey=old,Blob=Blob,CKey=CK,EKey=EK,RawSize=Size};
        }
    }
    const int Limit=256*1024*1024;
    int assetBudget,artBudget;
    // Keep exact matches within a separate share of the overall asset budget.
    // A location hit alone never authorizes writing a blob.
    void KeepTexture(string key,NativePayloadData.DonorAssetItem item,byte[] blob){
        bool fits=blob.Length<=8*1024*1024 && artBudget+blob.Length<=64*1024*1024 && assetBudget+blob.Length<=Limit;
        if(fits)artBudget+=blob.Length;
        Remember(key,new CascRecord{Blob=fits?blob:new byte[0],CKey=item.OrigZhCKey,EKey=item.PreferredEKey,RawSize=item.ZhRawSize});
    }
    internal byte[] ExactTexture(int id,NativePayloadData.DonorAssetItem item,Func<byte[]> read){
        Asset a;
        string key=AssetKey("art",id,item.BlteSha256);
        if(nextAssets.TryGetValue(key,out a) && a.Blob.Length==item.BlteSize && a.Blob.Length>0 &&
           CascHash.BytesEqual(CascHash.Sha256Bytes(a.Blob,0,a.Blob.Length),item.BlteSha256))return a.Blob;
        byte[] raw=read();
        Need(raw.Length==item.BlteSize && CascHash.BytesEqual(CascHash.Sha256Bytes(raw,0,raw.Length),item.BlteSha256),
            "写入期间战网资源发生变化，请关闭战网更新后重试。");
        return raw;
    }
    readonly Dictionary<string,Asset> assetIndex=new Dictionary<string,Asset>(),nextAssets=new Dictionary<string,Asset>();
    string AssetKey(string type,int id,byte[] key){
        return type+":"+id+":"+CascHash.Hex(key);
    }
    string AssetScope(){
        return ReleaseId+"/"+FontMode+"/"+PluginLocale+"/"+TextOnly;
    }
    void LoadAssets(){
        assetIndex.Clear();
        try{
            var expected=OpenMemo("pack");
            if(expected==null)return;
            using(var f=File.OpenRead(P(AssetPath+"assets.bin")))
            using(var r=new BinaryReader(f)){
                if(f.Length>Limit+16*1024*1024 || !CascHash.BytesEqual(HashText(Digest(f)),expected))return;
                f.Position=0;
                if(r.ReadString()!=AssetScope())return;
                int n=r.ReadInt32();
                if(n<0 || n>40000)return;
                for(int i=0;i<n;i++){
                    string key=r.ReadString();
                    var item=new Asset{Size=r.ReadInt32(),A=r.ReadInt32(),B=r.ReadInt32(),Note=r.ReadString(),
                        CK=ReadExact(r,16),EK=ReadExact(r,16)};
                    int length=r.ReadInt32();
                    if(length<0 || length>64*1024*1024 || item.Size<=0)throw new InvalidDataException();
                    item.Blob=ReadExact(r,length);
                    assetIndex.Add(key,item);
                }
                if(f.Position!=f.Length)assetIndex.Clear();
            }
        }catch(Exception){assetIndex.Clear();}
    }
    void Remember(string key,CascRecord rec,int a=0,int b=0,string note=""){
        if(rec.Blob==null || rec.BlobSize>64*1024*1024 || assetBudget+rec.BlobSize>Limit ||
           nextAssets.ContainsKey(key) || nextAssets.Count>=40000)return;
        assetBudget+=rec.BlobSize;
        nextAssets.Add(key,new Asset{Blob=rec.Blob,CK=rec.CKey,EK=rec.EKey,Size=rec.RawSize,A=a,B=b,Note=note??""});
    }
    bool Reuse(string key,out Asset item,bool keep=true,bool? host=null,bool? exact=null){
        if(!assetIndex.TryGetValue(key,out item))return false;
        // A cache is disposable. Its format and branch must still agree with
        // the current job, even after the pack's digest has been checked.
        if(!key.StartsWith("art:",StringComparison.Ordinal)){
            try{
                var parts=key.Split(':');
                byte[] raw=BlteCodec.Decode(item.Blob,item.EK,item.CK);
                if(raw.Length!=item.Size || item.A<0 || item.B<0 || parts.Length!=3)return false;
                int id=int.Parse(parts[1]);
                if(parts[0]=="db")VerifyTable(raw,id,target);
                else if(parts[0]=="ui"){
                    if(!host.HasValue || !exact.HasValue ||
                        item.B!=(host.Value?1:0) || item.A!=(exact.Value?1:0))return false;
                    VerifyResourceData("lua",id,raw,target);
                }else if(parts[0]=="cross"){
                    if(parts[2]!=CascHash.Hex(item.CK) || !IsTexture(raw))return false;
                }else return false;
            }catch(InvalidDataException){return false;}catch(InvalidOperationException){return false;}
             catch(IOException){return false;}catch(ArgumentException){return false;}
             catch(FormatException){return false;}catch(OverflowException){return false;}
             catch(IndexOutOfRangeException){return false;}
        }
        if(keep){ReusedAssets++;Remember(key,item.Record(null),item.A,item.B,item.Note);}
        return true;
    }
    void SaveAssets(){
        if(nextAssets.Count==0)return;
        string tmp=null;
        try{
            string rel=AssetPath+"assets.bin",dest=P(rel);
            Directory.CreateDirectory(Path.GetDirectoryName(dest));
            if(new DriveInfo(Path.GetPathRoot(Root)).AvailableFreeSpace<assetBudget+64L*1024*1024)return;
            string path=P(AssetPath+Guid.NewGuid().ToString("N")+".tmp");
            string hash;
            using(var f=new FileStream(path,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None))
            using(var w=new BinaryWriter(f)){
                tmp=path;
                w.Write(AssetScope());w.Write(nextAssets.Count);
                foreach(var pair in nextAssets){
                    var q=pair.Value;
                    w.Write(pair.Key);w.Write(q.Size);w.Write(q.A);w.Write(q.B);w.Write(q.Note);
                    w.Write(q.CK);w.Write(q.EK);w.Write(q.Blob.Length);w.Write(q.Blob);
                }
                w.Flush();f.Flush(true);hash=Digest(f);
            }
            if(File.Exists(dest))File.Replace(tmp,dest,null);else File.Move(tmp,dest);
            tmp=null;SaveMemo("pack",HashText(hash));
        }catch(Exception){Result+="\r\n资源缓存未保存，不影响本次安装。";}
        finally{if(tmp!=null)try{File.Delete(tmp);}catch(IOException){}catch(UnauthorizedAccessException){}}
    }
}
