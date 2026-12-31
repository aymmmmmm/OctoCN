using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Reflection;

internal static class PhaseContent {
    public static void Run(string root){
        string path=SyntheticPhase.Make(Path.Combine(root,"content"),1);
        Installer.TestPhaseContent(path);
        Console.WriteLine("PhaseContent PASS");
    }
}

internal sealed partial class Installer {
    static void ContentReject(Action action,string expected){
        try{action();}
        catch(InvalidDataException ex){if(ex.Message.Contains(expected))return;throw;}
        catch(InvalidOperationException ex){if(ex.Message.Contains(expected))return;throw;}
        throw new Exception("expected rejection "+expected);
    }
    static void WriteConfigCase(string path,string config,string header){
        byte[] bytes=Encoding.UTF8.GetBytes(config);
        string key=CascHash.Hex(CascHash.Md5(bytes));
        string dest=Path.Combine(path,"Data","config",key.Substring(0,2),key.Substring(2,2),key);
        Directory.CreateDirectory(Path.GetDirectoryName(dest));
        File.WriteAllBytes(dest,bytes);
        File.WriteAllText(Path.Combine(path,".build.info"),header.Replace("$",key),new UTF8Encoding(true));
    }
    internal static void TestPhaseContent(string path){
        string key=new string('a',32),other=new string('b',32);
        string fields="Active|Build Key|Product|Tags\r\n";
        string info=fields+"0|"+other+"|other|enUS text?\r\n1|$|wow|enUS text?";
        string first=key+" "+other, second=other+" "+key;
        string raw=String.Join("\r\n",new[]{"\uFEFF# 其他字段 root = "+first,"shadow-root = "+first,
            "  root\t=\t"+key+"\t  "+other+"  # test","vfs-root = "+first,"VFS-38="+first,
            "VFS-38-size\t= 6\t7","encoding="+first,"root-size= 100  200"});
        WriteConfigCase(path,raw,info);
        var change=new CascRecord{OldCKey=CascHash.FromHex(key),CKey=CascHash.FromHex(other),
            EKey=CascHash.FromHex(key),RawSize=35,cachedBlobSize=66};
        var edits=new Dictionary<string,CascRecord>{{"root",change},{"vfs-38",change}};
        using(var store=new CascStoreReader(path)){
            string digest;
            byte[] updated=BuildUpdatedBuildConfig(store,edits,out digest);
            string expected=raw.Replace(key+"\t  "+other,other+"\t  "+key)
                .Replace("VFS-38="+first,"VFS-38="+second).Replace("6\t7","35\t66").Replace("100  200","35  66");
            SyntheticPhase.Assert(updated.SequenceEqual(Encoding.UTF8.GetBytes(expected)) &&
                digest==CascHash.Hex(CascHash.Md5(updated)),"config exact field spans");
            byte[] next=BuildUpdatedBuildInfo(store,key,Reference,LanguageBranch.Chinese);
            SyntheticPhase.Assert(next.SequenceEqual(Encoding.UTF8.GetBytes("\uFEFF"+info.Replace("$|wow|enUS",
                key+"|wow|zhCN"))),"one active pointer and UTF8 BOM");
        }
        foreach(var header in new[]{info+"\r\n1|"+other+"|other|enUS text?",info.Replace("1|$","0|$").Replace(other,"$"),
                                    fields.Replace("Product","Active")+"1|$|1|enUS text?"}){
            WriteConfigCase(path,raw,header);
            using(var store=new CascStoreReader(path)){
                ContentReject(()=>store.CheckWriteTarget(),"活动构建");
            }
            using(var store=CascStoreReader.Header(path))SyntheticPhase.Assert(!store.UniqueBuildRow,"ambiguous header");
        }
        WriteConfigCase(path,raw,"Product|Build Key|Tags\nwow|$|enUS text?");
        using(var store=new CascStoreReader(path))store.CheckWriteTarget();
        WriteConfigCase(path,raw+"\nRoot="+second,info);
        using(var store=new CascStoreReader(path))ContentReject(()=>store.CheckWriteTarget(),"重复");
        WriteConfigCase(path,raw.Replace("encoding="+first,"encoding="+other),info);
        using(var store=new CascStoreReader(path))ContentReject(()=>store.CheckWriteTarget(),"清单键");
        WriteConfigCase(path,raw.Replace("100  200","100"),info);
        using(var store=new CascStoreReader(path))ContentReject(()=>{string digest;BuildUpdatedBuildConfig(store,edits,out digest);},"字段格式");

        using(var store=new CascStoreReader(SyntheticPhase.Make(Path.Combine(path,"tables"),1))){
            var root=store.ReadManifest("root");
            var enc=store.ReadManifest("encoding");
            var top=store.ReadManifest("vfs-root");
            byte[] branch;
            var language=TvfsBuilder.EnglishBranch(store,top,out branch);
            foreach(uint value in new uint[]{0x80000000,0xffffffff,0x7fffffff}){
                byte[] broken=(byte[])top.Clone();
                CascHash.WriteBE32(broken,46+broken[46]+2,value);
                ContentReject(()=>TvfsBuilder.WalkTvfsAny(broken,(n,p,c,e,l)=>{}),"TVFS");
            }
            byte[] badSpan=(byte[])top.Clone();
            CascHash.WriteBE32(badSpan,24,2);
            ContentReject(()=>TvfsBuilder.WalkTvfsAny(badSpan,(n,p,c,e,l)=>{}),"文件偏移");
            byte[] lc,le;
            BlteCodec.Encode(language,out lc,out le);
            var numbered="\nVFS-81\t=\t"+CascHash.Hex(lc)+" "+CascHash.Hex(le);
            WriteConfigCase(path,raw+numbered,info);
            using(var extra=new CascStoreReader(path))extra.CheckLanguageLinks(top,Reference,branch);
            WriteConfigCase(path,raw+numbered.Replace(CascHash.Hex(le),other),info);
            using(var extra=new CascStoreReader(path))ContentReject(()=>extra.CheckLanguageLinks(top,Reference,branch),"编码键不一致");
            WriteConfigCase(path,raw+numbered+numbered,info);
            using(var extra=new CascStoreReader(path))ContentReject(()=>extra.CheckLanguageLinks(top,Reference,branch),"重复");
            int id=982459;
            var keys=BranchKeys(root,null,Reference);
            var ck=keys[id];
            var ek=CascStoreReader.ParseEncodingCKeys(enc,null)[CascHash.Hex(ck)].Single();
            IdxLocation loc;
            SyntheticPhase.Assert(store.TryGetLocation(CascHash.Slice(ek,0,9),out loc),"table fixture index");
            int size=store.ReadBlob(loc).Length;
            var tree=(byte[])typeof(SyntheticPhase).GetMethod("Tree",BindingFlags.Static|BindingFlags.NonPublic)
                .Invoke(null,new object[]{new[]{RootBuilder.VName(id,ck)},new[]{ck},new[]{ek},new[]{244},new[]{size}});
            var absent=new[]{new Db2TableSpec{Fid=id+1,Base70938EnCKey=CascHash.FromHex(other)}};
            CheckRetiredTables(absent,root,tree,language);
            absent[0].Base70938EnCKey=ck;
            ContentReject(()=>CheckRetiredTables(absent,root,tree,language),"其它编号");
            absent[0].Fid=id;
            ContentReject(()=>CheckRetiredTables(absent,root,tree,language),"其它分组");
            var missing=(byte[])root.Clone();
            BitConverter.GetBytes(id+2).CopyTo(missing,41);
            var detached=(byte[])missing.Clone();
            CascHash.FromHex(key).CopyTo(detached,45);
            ContentReject(()=>CheckRetiredTables(absent,detached,language,tree),"仍引用旧表内容");
            absent[0].Base70938EnCKey=null;
            ContentReject(()=>CheckRetiredTables(absent,missing,language,tree),"仍有表路径");
            var mp=new DynamicMergePlan{OrigEncoding=enc,OrigRoot=root,OrigLanguage=tree};
            PreserveTables(store,mp,keys,Reference);
            SyntheticPhase.Assert(mp.PreservedTables.Count==1 && mp.ChangedDb2AndAssets.Count==0,"unchanged private route");
            var plan=new List<string>();
            ListResources(plan,mp,new NativePayloadData());
            VerifyBindings(store,root,tree,plan,Reference);
            var zh=(byte[])root.Clone();
            BitConverter.GetBytes(LanguageBranch.Chinese.RootBit).CopyTo(zh,28);
            zh[40]=16;
            var privateIds=new HashSet<int>();
            BranchKeys(zh,new HashSet<int>(),LanguageBranch.Chinese,privateIds);
            SyntheticPhase.Assert(privateIds.SetEquals(new[]{id}),"new private table discovery");
            var wrong=new DynamicMergePlan{OrigEncoding=enc,OrigRoot=zh,OrigLanguage=tree};
            ContentReject(()=>PreserveTables(store,wrong,keys,LanguageBranch.Chinese),"语言或格式");
            wrong.OrigLanguage=language;
            ContentReject(()=>PreserveTables(store,wrong,keys,LanguageBranch.Chinese),"缺少新增原表");

            // A genuinely different Chinese payload must survive both checks
            // without mutating the original, English or the candidate bodies.
            byte[] chinese=BlteCodec.Decode(store.ReadBlob(loc),ek,ck),zc,ze,ec,ee;
            BitConverter.GetBytes(LanguageBranch.Chinese.Table).CopyTo(chinese,168);
            var packed=BlteCodec.Encode(chinese,out zc,out ze);
            var record=new CascRecord{CKey=zc,EKey=ze,Blob=packed,RawSize=chinese.Length};
            var encoding=EncodingBuilder.Extend(enc,new[]{record},new[]{TvfsBuilder.GeneratedSpec});
            var eblob=BlteCodec.Encode(encoding,out ec,out ee);
            var layout=VolumeLayout.Inspect(store.ActiveIdxBytes,n=>store.ArchivePath(n));
            string stage=Path.Combine(path,"staged");
            using(var writer=new OverlayArchiveWriter(stage,layout,store)){
                writer.Add(ze,packed);writer.Add(ee,eblob);writer.Finish();
                uint[] generations;
                OverlayArchiveWriter.BuildIndices(writer.Entries,store,stage,out generations);
            }
            WriteConfigCase(stage,Encoding.ASCII.GetString(store.BuildConfigBytes).Replace(store.BuildConfig["encoding"],
                CascHash.Hex(ec)+" "+CascHash.Hex(ee)),info);
            using(var live=new CascStoreReader(stage,false,store.RootDir)){
                zc.CopyTo(zh,45);
                var both=root.Concat(zh.Skip(24)).ToArray();
                both[12]=both[16]=2;both[40]=16;
                var ztree=(byte[])typeof(SyntheticPhase).GetMethod("Tree",BindingFlags.Static|BindingFlags.NonPublic)
                    .Invoke(null,new object[]{new[]{RootBuilder.VName(id,zc)},new[]{zc},new[]{ze},new[]{244},new[]{packed.Length}});
                var fresh=new DynamicMergePlan{OrigEncoding=encoding,OrigRoot=both,OrigLanguage=ztree};
                fresh.PrivateTables.Add(id,zc);
                PreserveTables(live,fresh,fresh.PrivateTables,LanguageBranch.Chinese);
                PreserveTables(live,fresh,fresh.PrivateTables,LanguageBranch.Chinese);
                SyntheticPhase.Assert(fresh.PreservedTables.Count==1,"single receipt after capacity retry");
                VerifyBindings(live,both,tree,plan,Reference);
                var inspector=new Installer(store.RootDir,null,(p,m)=>{});
                var projection=inspector.ResolveProjection(live,fresh,null);
                SyntheticPhase.Assert(projection.Build(fresh).SequenceEqual(both),"untouched bilingual ROOT");
                VerifyBindings(live,both,ztree,fresh.PreservedTables,LanguageBranch.Chinese);
                SyntheticPhase.Assert(fresh.ChangedDb2AndAssets.Count==0 && !CascHash.BytesEqual(ck,zc),"original bilingual tables");
            }
        }
    }
}
