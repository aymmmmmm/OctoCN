#if DUAL_LOCALE || (TEST && OFFLINE_LAB)
using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Collections.Generic;

internal sealed partial class Installer {
    // These complete records already have an entry in the Chinese directory.
    // No decoding, header editing, or replacement under another encoding.
    static readonly Dictionary<int,string> OpaqueRecords=new Dictionary<int,string>{
        // ID -> CKey, EKey, SHA-256 of stored bytes, raw and stored lengths.
        {841631,"f20fd69ac81c32bcb8d93b73b2957a04,91728e7dcbbebc7d656a5816c603f543,9e772280d0ccc7036ef350082fb6fbf5fcc499931c206b4b92c33f3768790d53,11017,4220"},
        {974813,"62b9f7651ec44b70396267b2cf9813cb,96b48aa9d344de4aff74847d1323461b,47b3253b68f778c7cc9b4c99a5ab514d7483ad3ae6ab19cb5c12796bf500f7b3,5311,2992"},
        {1045411,"2085869508cc3c6ddfc3d4dffd8e28fc,0aa0162d9fbdd3df4a773ff339498e8c,3b79e42ce7e8810e9d2bc54ac6fc96ed4dce25df5199830321e868ffdcb685e4,134622,19416"},
        {1134586,"3bab1f5cd8a2d186065e69a2fdece6d4,faaf1e10d1d145371da4a0cf97048820,d01269ebed413f72e062593c24430fbca6deeacb35fcd4206593f8f549436b5d,1238,800"},
        {1361033,"a17601450049d3b8380248f09e205bbe,00e2942ec0422ca739dc57b98af2985b,65a320a18b229564678f1a341879fea4849c155a2f5e9c7a6bcfd32fc46edb00,3852,1643"},
        {1375435,"ad21341145c340c2d03f7d7e8290c6cf,0d028de4bbfcd453b9727cc014387a1a,064e48be6fce514c82e7bc643557f8700b0d4310f416158d7d659b17abcbaf25,5518,2372"},
        {1376213,"4a13508f6f04cee3f2a09f3ecb46ab80,b4780bf4c17343c25724968d71abd5a3,15173e7639cd979c0e8f92789e3531b0c1ede2ed7185791b2c1ace1e7e661892,1209,810"},
        {1815417,"a5ca01e38c1fce44eb840c59126a32a7,4a886d5507610a05e35579f95ef29ea5,932635e4591ceb9dc4bc00862c54bff7a15d6e1f380ebc7b7e8c5aeacec14bf1,1704,859"},
    };
    static void VerifyOpaque(int id,string ck,string ek,int size,byte[] blob){
        string proof;
        Need(OpaqueRecords.TryGetValue(id,out proof) &&
            proof==String.Join(",",ck,ek,CascHash.Sha256Hex(blob),size,blob.Length),"未验证的原始中文封装 "+id);
    }
    static readonly int[] ExtraTables={7928017,8208798};
    const int LoadLocaleFile=5612369, ComponentFile=849426;
    static byte[] ReferenceBytes(CascStoreReader store,Dictionary<string,List<byte[]>> enc,byte[] key){
        List<byte[]> eks;
        Need(enc.TryGetValue(CascHash.Hex(key),out eks),"缺少英文对照记录。");
        foreach(var ek in eks){
            IdxLocation loc;
            if(store.TryGetLocation(CascHash.Slice(ek,0,9),out loc))
                return BlteCodec.Decode(store.ReadBlob(loc),ek,key);
        }
        throw new InvalidDataException("本地英文对照记录不可用。");
    }
    static CascRecord Rebuilt(byte[] original,byte[] b,byte[] expected){
        byte[] ck,ek;
        var blob=BlteCodec.Encode(b,out ck,out ek);
        Need(CascHash.BytesEqual(ck,expected),"额外语言资源与原版中文内容键不符。");
        return new CascRecord{OldCKey=original,CKey=ck,EKey=ek,Blob=blob,RawSize=b.Length};
    }

    // Six ruleset records. Rebuild the string pool of the verified layout only,
    // preserving numeric columns, non-localized atlas names and record ordering.
    static byte[] Ruleset(byte[] raw){
        Need(CascHash.Hex(CascHash.Md5(raw))=="8e17cfb08379688c4616db4fd3f0def5" &&
            raw.Length==1548 && BitConverter.ToInt32(raw,136)==6 && BitConverter.ToInt32(raw,144)==20 &&
            BitConverter.ToInt32(raw,212)==488 && BitConverter.ToInt32(raw,216)==6,"规则集版本变化，需重新核对。");
        string[,] fields={
            {"PvP","该规则集专注于玩家对战；你几乎随时都有可能遭到敌对阵营玩家的攻击。"},
            {"普通","该规则集专注于冒险与讨伐怪物，是否与其他玩家交战由你自行决定。"},
            {"角色扮演","该规则集有严格的命名限制和行为规则，适合那些喜欢在游戏世界中扮演虚拟角色的玩家。"},
            {"专家模式","该高难度规则集具备角色永久死亡机制。已死亡的角色可转移至其他规则集以复活。"},
            {"无限派对线下试玩","该规则集专用于10月16日-10月18日期间于上海举办的“魔兽世界无限派对”嘉年华线下试玩。非线下试玩的玩家进入该规则集会自动转入【普通】规则集。"},
            {"角色扮演PvP","该规则集对命名和行为有严格规定，适合希望在以玩家对战为主的奇幻世界中沉浸扮演角色的玩家；你几乎随时都有遭到敌对玩家攻击的风险。"}
        };
        byte[] head=CascHash.Slice(raw,0,608);
        var pool=new List<byte>{0,0};
        for(int i=0;i<6;i++)for(int j=0;j<4;j++){
            int p=488+i*20+4*j;
            int off=BitConverter.ToInt32(raw,p);
            if(off==0)continue;
            string text=j<2?fields[i,j]:Encoding.UTF8.GetString(raw,p+off,Array.IndexOf(raw,(byte)0,p+off)-p-off);
            BitConverter.GetBytes(608+pool.Count-p).CopyTo(head,p);
            pool.AddRange(Encoding.UTF8.GetBytes(text));pool.Add(0);
        }
        BitConverter.GetBytes(pool.Count).CopyTo(head,148);
        BitConverter.GetBytes(pool.Count).CopyTo(head,220);
        BitConverter.GetBytes(LanguageBranch.Chinese.Table).CopyTo(head,168);
        return head.Concat(pool).ToArray();
    }
    static Dictionary<int,int> OriginalSpecs(NativePayloadData data,byte[] lang,Dictionary<int,byte[]> zh){
        var targets=data.Db2Tables.Where(x=>x.Mode==2).ToDictionary(t=>RootBuilder.VName(t.Fid,t.DonorZhCKey));
        var found=new Dictionary<int,int>();
        var specs=data.Specs.ToList();
        int w=TvfsBuilder.SpecWidth(lang);
        TvfsBuilder.WalkTvfsAny(lang,(name,p,c,x,y)=>{
            Db2TableSpec t;
            if(!targets.TryGetValue(name,out t))return;
            byte[] key;
            if(!zh.TryGetValue(t.Fid,out key) || !CascHash.BytesEqual(key,t.DonorZhCKey))return;
            if(CascHash.CompareBytes(lang,c,t.DonorZhEKey,0,9)!=0 ||
               CascHash.CompareBytes(lang,c+17+w,t.DonorZhCKey,0,16)!=0 ||
               CascHash.ReadBE32(lang,c+9)!=t.DonorBlob.Length || CascHash.ReadBE32(lang,c+13+w)!=t.DonorRawSize ||
               CascHash.ReadBE32(lang,p+5)!=t.DonorRawSize)return;
            byte[] sp=Encoding.ASCII.GetBytes(TvfsBuilder.SpecAt(lang,c,w)+"\0");
            int index=specs.FindIndex(a=>CascHash.BytesEqual(a,sp));
            if(index<0){index=specs.Count;specs.Add(sp);}
            found.Add(t.Fid,index);
        });
        data.Specs=specs.ToArray();
        return found;
    }
    static void OriginalChineseTable(DynamicMergePlan mp,Db2TableSpec t,byte[] en,Dictionary<int,int> recipes,bool encode){
        int recipe;
        Need(recipes.TryGetValue(t.Fid,out recipe),"未找到匹配的原版中文表及压缩规格 "+t.Fid);
        if(OpaqueRecords.ContainsKey(t.Fid)){
            VerifyOpaque(t.Fid,CascHash.Hex(t.DonorZhCKey),CascHash.Hex(t.DonorZhEKey),t.DonorRawSize,t.DonorBlob);
            mp.Opaque.Add(t.Fid);
            mp.Notes.Add(t.TableName+"("+t.Fid+") 原版中文封装已核对，内部语言和实机读取待验。");
        }else{
            var raw=BlteCodec.Decode(t.DonorBlob,t.DonorZhEKey,t.DonorZhCKey);
            VerifyTable(raw,t.Fid,LanguageBranch.Chinese);
            Need(raw.Length==t.DonorRawSize,"中文原件长度错误。");
            mp.UnchangedDonorDb2Tables++;
        }
        if(encode)mp.ChangedDb2AndAssets.Add(t.Fid,new CascRecord{OldCKey=en,CKey=t.DonorZhCKey,EKey=t.DonorZhEKey,
            Blob=t.DonorBlob,RawSize=t.DonorRawSize,SpecIndex=recipe});
    }
    // Missing Encoding/idx entries do not establish removal. Check every
    // ROOT group (including non-language groups) and both language trees.
    static void CheckRetiredTables(Db2TableSpec[] absent,byte[] root,byte[] zh,byte[] en){
        var ids=new HashSet<int>(absent.Select(t=>t.Fid));
        var oldKeys=absent.SelectMany(t=>new[]{t.Base70938EnCKey,t.TargetB2ZhCKey,t.DonorZhCKey})
            .Where(k=>k!=null && k.Length==16).ToLookup(k=>k[0]);
        RootBuilder.Groups(root,(p,n,width)=>{
            int id=-1;
            for(int j=0;j<n;j++){
                int delta=BitConverter.ToInt32(root,p+17+4*j);
                Need(delta>=0,"核对撤表时发现 ROOT 编号异常。");
                id=checked(id+1+delta);
                if(ids.Contains(id))throw new InvalidDataException("缺失的英文表在其它分组仍有引用 "+id);
                int off=p+17+4*n+16*j;
                if(!oldKeys.Contains(root[off]))continue;
                foreach(var key in oldKeys[root[off]])if(CascHash.CompareBytes(root,off,key,0,16)==0)
                    throw new InvalidDataException("旧表内容仍有其它编号引用 "+id);
            }
        });
        foreach(var tree in new[]{zh,en}){
            int paths=0,width=TvfsBuilder.SpecWidth(tree);
            TvfsBuilder.WalkTvfsAny(tree,(name,p,c,a,b)=>{
                paths++;
                int off=c+17+width;
                if(oldKeys.Contains(tree[off]))foreach(var key in oldKeys[tree[off]])
                    if(CascHash.CompareBytes(tree,off,key,0,16)==0)throw new InvalidDataException("语言目录仍引用旧表内容。");
                int id;
                if(name.Length==40 && Int32.TryParse(name.Substring(0,8),System.Globalization.NumberStyles.HexNumber,
                   System.Globalization.CultureInfo.InvariantCulture,out id) && ids.Contains(id))
                    throw new InvalidDataException("原版语言目录仍有表路径 "+id);
            });
            Need(paths>0,"语言目录为空，无法确认撤表。");
        }
    }
    // Keep both native routes byte-for-byte. Existing RESOURCE rows let
    // staged and live verification re-read them without creating any edit.
    static void PreserveTables(CascStoreReader store,DynamicMergePlan mp,Dictionary<int,byte[]> keys,LanguageBranch branch){
        var names=keys.ToDictionary(x=>RootBuilder.VName(x.Key,x.Value),x=>x.Key);
        var encoding=CascStoreReader.ParseEncodingCKeys(mp.OrigEncoding,new HashSet<string>(keys.Values.Select(k=>CascHash.Hex(k))));
        var routes=new Dictionary<int,NativeAlias>();
        Need(TvfsBuilder.SpecWidth(mp.OrigLanguage)==2,"新增表的语言目录宽度不受支持。");
        TvfsBuilder.WalkTvfsAny(mp.OrigLanguage,(name,p,c,a,b)=>{
            int id;
            if(!names.TryGetValue(name,out id))return;
            var ck=keys[id];
            List<byte[]> choices=null;
            Need(!routes.ContainsKey(id) && encoding.TryGetValue(CascHash.Hex(ck),out choices),
                 "新增原表路径重复或缺少编码 "+id);
            var matching=choices.Where(k=>CascHash.CompareBytes(k,0,mp.OrigLanguage,c,9)==0).ToArray();
            Need(matching.Length==1,"新增表无法确认唯一编码 "+id);
            routes.Add(id,new NativeAlias{Id=id,Key=ck,EKey=matching[0],
                Spec=TvfsBuilder.SpecAt(mp.OrigLanguage,c,2),Stored=checked((int)CascHash.ReadBE32(mp.OrigLanguage,c+9)),
                Raw=checked((int)CascHash.ReadBE32(mp.OrigLanguage,c+15))});
        });
        Need(routes.Count==keys.Count,"缺少新增原表的 "+branch.Code+" 路径。");
        RecipesFor(mp.OrigEncoding,routes.Values);
        var checks=new List<string>();
        foreach(var r in routes.Values.OrderBy(v=>v.Id))
            checks.Add(String.Join("|","RESOURCE","table",r.Id,CascHash.Hex(r.Key),CascHash.Hex(r.EKey),
                                               r.Raw,r.Stored,CascHash.Hex(r.Key)));
        VerifyBindings(store,mp.OrigRoot,mp.OrigLanguage,checks,branch);
        mp.PreservedTables.Clear();
        mp.PreservedTables.AddRange(checks);
    }
    static void CheckNativeKey(Dictionary<int,byte[]> zh,int id,byte[] expected){
        byte[] actual;
        if(!zh.TryGetValue(id,out actual) || !CascHash.BytesEqual(actual,expected))
            throw new LocaleUnavailable("zhCN 附表或组件基线变化 "+id);
    }
    static void NativeExtras(CascStoreReader store,NativePayloadData data,DynamicMergePlan mp,
                             Dictionary<int,byte[]> zh,Dictionary<string,List<byte[]>> enc,bool encode){
        foreach(int id in ExtraTables.Concat(new[]{LoadLocaleFile})){
            var src=mp.LiveEnCKeyByFid[id];
            var expected=data.DonorAssets.Single(a=>a.Fids.Any(f=>f.Fid==id));
            var slot=expected.Fids.Single(f=>f.Fid==id);
            Need(CascHash.BytesEqual(src,slot.EnCKey),"原版附表或界面脚本的基线变化 "+id);
            byte[] b=ReferenceBytes(store,enc,src);
            CheckNativeKey(zh,id,expected.OrigZhCKey);
            if(id==LoadLocaleFile){
                string t=new UTF8Encoding(false,true).GetString(b);
                Need(t.Contains("LOCALE_enUS = true;") && t.Contains("UI_LOCALE = \"enUS\";"),"原版语言脚本已变化。");
                // Reconstruct Blizzard's own zhCN display symbols. Never assign GetLocale.
                b=Encoding.UTF8.GetBytes(t.Replace("LOCALE_enUS = true;","LOCALE_zhCN = true;")
                                            .Replace("UI_LOCALE = \"enUS\";","UI_LOCALE = \"zhCN\";"));
                var rec=Rebuilt(src,b,zh[id]);
                if(encode)mp.SharedUi.Add(id,rec);
            }else{
                VerifyTable(b,id,LanguageBranch.English);
                if(id==8208798)b=Ruleset(b);else BitConverter.GetBytes(LanguageBranch.Chinese.Table).CopyTo(b,168);
                VerifyTable(b,id,LanguageBranch.Chinese);
                var rec=Rebuilt(src,b,zh[id]);
                if(encode)mp.ChangedDb2AndAssets.Add(id,rec);
                mp.Extra.Add(id);
            }
        }
        var cmp=data.EmbeddedAssets.Single(x=>x.Fids.Contains(ComponentFile));
        var body=BlteCodec.Decode(cmp.Blte,cmp.EKey,cmp.ZhCKey);
        Need(Encoding.ASCII.GetString(body).Contains("wow-zhcn"),"内置中文组件描述不完整。");
        CheckNativeKey(zh,ComponentFile,cmp.ZhCKey);
        if(encode)mp.ChangedDb2AndAssets.Add(ComponentFile,Rebuilt(zh[ComponentFile],body,zh[ComponentFile]));
        mp.Notes.Add("两张附表、界面语言标识及组件描述已匹配原版中文内容键。");
    }
}
#endif
