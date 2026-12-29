#if DUAL_LOCALE || (TEST && OFFLINE_LAB)
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;

// Keep the original headers, flags and name hashes. Apply edits to one branch
// at a time. The first map is always the protected sibling.
internal static partial class RootBuilder {
    internal struct Slot {
        internal int Group,Ck,Name;
        internal byte[] Key(byte[] r){return CascHash.Slice(r,Ck,16);}
        internal byte[] Hash(byte[] r){return Name==0?null:CascHash.Slice(r,Name,8);}
        internal uint Mask(byte[] r){return BitConverter.ToUInt32(r,Group+4);}
        internal uint A(byte[] r){return BitConverter.ToUInt32(r,Group+8);}
        internal uint B(byte[] r){return BitConverter.ToUInt32(r,Group+12);}
        internal byte Flag(byte[] r){return r[Group+16];}
        internal bool Custom(byte[] r){return Mask(r)==2 && (B(r)==0x12000000 || (B(r)==0x14000000 && Flag(r)==34));}
    }
    internal static Dictionary<int,Slot> Slots(byte[] r,LanguageBranch branch){
        var map=new Dictionary<int,Slot>(Math.Min(1500000,r.Length/20));
        Groups(r,(p,n,width)=>{
            uint mask=BitConverter.ToUInt32(r,p+4);
            if((mask&branch.RootBit)==0)return;
            int id=-1;
            for(int i=0;i<n;i++){
                int delta=BitConverter.ToInt32(r,p+17+i*4);
                if(delta<0)throw new InvalidDataException("ROOT 顺序异常。");
                id=checked(id+1+delta);
                if(mask==branch.RootBit || !map.ContainsKey(id))
                    map[id]=new Slot{Group=p,Ck=p+17+4*n+16*i,Name=width==28?p+17+20*n+8*i:0};
            }
        });
        return map;
    }

    internal static byte[] Native(byte[] root,Dictionary<int,Slot> en,Dictionary<int,Slot> zh,Dictionary<int,byte[]> edits,LanguageBranch branch=null){
        branch=branch??LanguageBranch.Chinese;
        uint bit=branch.RootBit;
        int total=0,named=0;
        var pending=new HashSet<int>(edits.Keys);
        using(var dest=new MemoryStream(root.Length+3200000)){
            dest.Write(root,0,BitConverter.ToInt32(root,4));
            Groups(root,(p,n,width)=>{
                uint mask=BitConverter.ToUInt32(root,p+4);
                uint a=BitConverter.ToUInt32(root,p+8),b=BitConverter.ToUInt32(root,p+12);
                byte flag=root[p+16];
                int at=p+17,id=-1;
                bool touched=false;
                if((mask&bit)!=0)for(int i=0;i<n;i++){
                    id+=1+BitConverter.ToInt32(root,at+4*i);
                    if(pending.Contains(id) && zh[id].Group==p &&
                       CascHash.CompareBytes(root,zh[id].Ck,edits[id],0,16)!=0){touched=true;break;}
                }
                if(!touched){
                    dest.Write(root,p,17+width*n);
                    total+=n;if(width==28)named+=n;
                    return;
                }
                var same=new List<Entry>(n);
                var keep=new List<Entry>();var only=new List<Entry>();
                id=-1;
                for(int i=0;i<n;i++){
                    id+=1+BitConverter.ToInt32(root,at+4*i);
                    var item=new Entry{Fid=id,CKey=CascHash.Slice(root,at+4*n+16*i,16),
                        NameHash=width==28?CascHash.Slice(root,at+20*n+8*i,8):null};
                    byte[] next;
                    if(!edits.TryGetValue(id,out next) || zh[id].Group!=p || CascHash.BytesEqual(next,item.CKey)){
                        same.Add(item);continue;
                    }
                    if(!pending.Remove(id))throw new InvalidDataException("中文 ROOT 重复绑定 "+id);
                    var replacement=new Entry{Fid=id,CKey=next,NameHash=item.NameHash};
                    if(mask==bit)same.Add(replacement);
                    else {keep.Add(item);only.Add(replacement);}
                }
                EmitGroup(dest,mask,a,b,flag,width==28,same,ref total,ref named);
                if(keep.Count>0)EmitGroup(dest,mask&~bit,a,b,flag,width==28,keep,ref total,ref named);
                if(only.Count>0)EmitGroup(dest,bit,a,b,flag,width==28,only,ref total,ref named);
            });
            foreach(var g in pending.Where(id=>!zh.ContainsKey(id)).GroupBy(id=>en[id].Group).OrderBy(s=>s.Key)){
                var first=en[g.First()];
                var list=g.OrderBy(id=>id).Select(id=>new Entry{Fid=id,CKey=edits[id],NameHash=en[id].Hash(root)}).ToList();
                EmitGroup(dest,bit,first.A(root),first.B(root),first.Flag(root),first.Name!=0,list,ref total,ref named);
            }
            byte[] nextRoot=dest.ToArray();
            BitConverter.GetBytes(total).CopyTo(nextRoot,12);
            BitConverter.GetBytes(named).CopyTo(nextRoot,16);
            CheckMap(root,en,nextRoot,branch==LanguageBranch.Chinese?LanguageBranch.English:LanguageBranch.Chinese,null);
            CheckMap(root,zh,nextRoot,branch,edits);
            return nextRoot;
        }
    }
    static void CheckMap(byte[] source,Dictionary<int,Slot> before,byte[] built,LanguageBranch branch,Dictionary<int,byte[]> edits){
        var after=Slots(built,branch);
        if(after.Count!=before.Count+(edits==null?0:edits.Keys.Count(i=>!before.ContainsKey(i))))
            throw new InvalidDataException(branch.Code+" ROOT 文件数变化。");
        foreach(var item in before){
            Slot slot;
            if(!after.TryGetValue(item.Key,out slot))throw new InvalidDataException("ROOT 引用丢失。");
            var prev=item.Value;
            bool intended=edits!=null && edits.ContainsKey(item.Key);
            if((!intended && CascHash.CompareBytes(source,prev.Ck,built,slot.Ck,16)!=0) ||
               prev.A(source)!=slot.A(built) || prev.B(source)!=slot.B(built) || prev.Flag(source)!=slot.Flag(built) ||
               (prev.Name==0)!=(slot.Name==0) || (prev.Name!=0 && CascHash.CompareBytes(source,prev.Name,built,slot.Name,8)!=0))
                throw new InvalidDataException(branch.Code+" ROOT 非预期修改 "+item.Key);
        }
        if(edits!=null)foreach(var pair in edits){
            Slot slot;
            if(!after.TryGetValue(pair.Key,out slot) || CascHash.CompareBytes(built,slot.Ck,pair.Value,0,16)!=0)
                throw new InvalidDataException("中文 ROOT 目标未生效 "+pair.Key);
        }
    }
}
#endif
