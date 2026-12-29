#if DUAL_LOCALE || (TEST && OFFLINE_LAB)
using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Collections.Generic;
internal sealed partial class Installer {
    // A single bounded sidecar avoids loading a 100k-row transaction in the
    // window preview. Restoration relies only on the original-file journal.
    static byte[] AliasBytes(Projection projection){
        using(var stream=new MemoryStream())
        using(var w=new BinaryWriter(stream)){
            w.Write(560);w.Write(projection.Files.Count);
            foreach(var row in projection.Files.Values.OrderBy(x=>x.Id)){
                w.Write(row.Id);w.Write(row.Key);w.Write(row.EKey);w.Write(row.Digest);
                w.Write(row.Stored);w.Write(row.Raw);w.Write(row.Spec);w.Write(row.Kind);w.Write(row.Custom);
            }
            w.Flush();return stream.ToArray();
        }
    }
    string SaveAliases(Projection projection,List<string> lines){
        var bytes=AliasBytes(projection);
        Need(bytes.Length<=64*1024*1024,"离线目录引用超出记录上限。");
        Atomic(BackupDir+AliasFile,bytes,false);
        var hash=CascHash.Sha256Hex(bytes);
        lines.Add("ALIAS|"+projection.Files.Count+"|"+hash);
        return hash;
    }
    void VerifyAliases(CascStoreReader live,byte[] root,byte[] tree,TransactionPlan plan,AliasPass proof=null){
        string path=P(BackupDir+AliasFile);
        Need(plan.AliasHash!=null && File.Exists(path) && new FileInfo(path).Length<=64*1024*1024,"缺少中文引用清单。");
        var bytes=File.ReadAllBytes(path);
        Need(CascHash.Sha256Hex(bytes)==plan.AliasHash,"中文引用清单不匹配。");
        var byName=new Dictionary<string,NativeAlias>(StringComparer.Ordinal);
        var byId=new Dictionary<int,NativeAlias>();
        using(var r=new BinaryReader(new MemoryStream(bytes,false))){
            Need(r.ReadInt32()==560 && r.ReadInt32()==plan.AliasCount,"中文引用数量不一致。");
            for(int i=0;i<plan.AliasCount;i++){
                var item=new NativeAlias{Id=r.ReadInt32(),Key=ReadExact(r,16),EKey=ReadExact(r,16),Digest=ReadExact(r,32),
                    Stored=r.ReadInt32(),Raw=r.ReadInt32(),Spec=r.ReadString(),Kind=r.ReadString(),Custom=r.ReadBoolean()};
                Need(item.Id>0 && item.Stored>0 && item.Raw>0 && item.Spec.Length>0,"中文引用记录无效。");
                byId.Add(item.Id,item);
                byName.Add(RootBuilder.VName(item.Id,item.Key),item);
            }
            Need(r.BaseStream.Position==bytes.Length,"额外的中文引用条目。");
        }
        foreach(var branch in new[]{LanguageBranch.English,LanguageBranch.Chinese}){
            var keys=BranchKeys(root,new HashSet<int>(byId.Keys),branch);
            foreach(var row in byId.Values){
                byte[] ck;
                Need(keys.TryGetValue(row.Id,out ck) && CascHash.BytesEqual(row.Key,ck),branch.Code+" 引用不匹配 "+row.Id);
            }
        }
        var enc=live.ReadManifest("encoding");
        RecipesFor(enc,byId.Values);
        var choices=CascStoreReader.ParseEncodingCKeys(enc,new HashSet<string>(byId.Values.Select(x=>CascHash.Hex(x.Key))));
        int width=TvfsBuilder.SpecWidth(tree);
        TvfsBuilder.WalkTvfsAny(tree,(name,p,c,e,l)=>{
            NativeAlias row;
            if(!byName.TryGetValue(name,out row))return;
            List<byte[]> keys;
            Need(choices.TryGetValue(CascHash.Hex(row.Key),out keys) && keys.Any(k=>CascHash.BytesEqual(k,row.EKey)) &&
                CascHash.CompareBytes(tree,c,row.EKey,0,9)==0 && CascHash.CompareBytes(tree,c+17+width,row.Key,0,16)==0 &&
                CascHash.ReadBE32(tree,p+5)==row.Raw && CascHash.ReadBE32(tree,c+13+width)==row.Raw &&
                CascHash.ReadBE32(tree,c+9)==row.Stored && TvfsBuilder.SpecAt(tree,c,width)==row.Spec &&
                live.TryGetLocation(CascHash.Slice(row.EKey,0,9),out row.Location),"目录映射或索引错误 "+row.Id);
            byName.Remove(name);
        });
        Need(byName.Count==0,"目录未绑定的定制引用 "+byName.Count);
        foreach(var row in byId.Values.OrderBy(a=>a.Location.Volume).ThenBy(a=>a.Location.Offset)){
            if(proof!=null && proof.Hash==plan.AliasHash && proof.SameInput(live,row)){
                PinnedChecks++;
                continue;
            }
            var data=live.ReadBlob(row.Location,row.Stored);
            Need(CascHash.BytesEqual(row.Digest,CascHash.Sha256Bytes(data,0,data.Length)),"原版引用字节变化 "+row.Id);
        }
    }
}
#endif
