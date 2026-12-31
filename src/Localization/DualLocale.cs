#if DUAL_LOCALE || (TEST && OFFLINE_LAB)
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
internal sealed partial class Installer {
    static bool LoginPairReady(DynamicMergePlan zh,DynamicMergePlan en){
        if(zh.Login)return en.Login;
        return zh.FreshDual && !en.Login && zh.OriginalLoginKey!=null && en.OriginalLoginKey!=null &&
            CascHash.BytesEqual(zh.OriginalLoginKey,en.OriginalLoginKey) &&
            !zh.SharedUi.ContainsKey(LoginFile) && !en.SharedUi.ContainsKey(LoginFile);
    }
    // Never reuse native WDC5 bodies for the English fallback. Generate both
    // from the same pinned snapshot with the same font / plugin preferences.
    DynamicMergePlan EnglishPair(CascStoreReader store,NativePayloadData data,DynamicMergePlan zh){
        var worker=new Installer(Root,source,progress){
            FontMode=FontMode,PluginLocale=PluginLocale,TextOnly=TextOnly,
            AllowNoDonor=AllowNoDonor,Donor=Donor,official=official,pairedReader=true
        };
        var pair=worker.BuildDynamicMergePlan(store,data,true);
        if(!pair.ContainerSupported){
            Phase("enUS 兼容分支 "+worker.phase);
            throw new InvalidOperationException("兼容分支未生成。"+pair.IncompatReason,pair.Cause);
        }
        Need(LoginPairReady(zh,pair) && pair.DynamicTooltip && !pair.HostIncomplete &&
             (pair.CoveredFonts==4 || FontMode==3) && data.Db2Tables.All(t=>pair.ChangedDb2AndAssets.ContainsKey(t.Fid) || OpaqueRecords.ContainsKey(t.Fid) || zh.RetiredTables.Contains(t.Fid) && !pair.LiveEnCKeyByFid.ContainsKey(t.Fid)),
             "兼容分支缺少关键资源，保留已安装版本。");
        if(zh.PrivateTables.Count>0){
            var english=new Dictionary<int,byte[]>();
            foreach(int id in zh.PrivateTables.Keys){
                byte[] key;
                Need(zh.LiveEnCKeyByFid.TryGetValue(id,out key) && !pair.ChangedDb2AndAssets.ContainsKey(id) &&
                     !zh.ChangedDb2AndAssets.ContainsKey(id),"新增表缺少完整原版双分支 "+id);
                english.Add(id,key);
            }
            PreserveTables(store,zh,zh.PrivateTables,LanguageBranch.Chinese);
            PreserveTables(store,pair,english,LanguageBranch.English);
            zh.Notes.Add("双分支原生表已独立验证并原样保留 "+String.Join(",",english.Keys));
        }
        pair.OrigVfsRoot=pair.OrigRoot=pair.OrigEncoding=null;
        return pair;
    }
    static bool SingleOptionalArt(DynamicMergePlan zh,DynamicMergePlan en,FallbackSpec[] valid){
        return zh.FreshDual && valid.Length==1 && !zh.ChangedDb2AndAssets.ContainsKey(valid[0].Fid) &&
            !en.ChangedDb2AndAssets.ContainsKey(valid[0].Fid);
    }
    // An unbound, optional donor lookup is by prefix and size only. If it misses
    // the full digest, exclude the candidate only after a stable read-back.
    static bool StableArtMiss(CascStoreReader reader,DonorProbeSummary donor,NativePayloadData.DonorAssetItem asset,
                              IdxLocation probe,byte[] observed){
        IdxLocation now;
        if(observed==null || observed.Length!=asset.BlteSize ||
           CascHash.BytesEqual(CascHash.Sha256Bytes(observed,0,observed.Length),asset.BlteSha256) ||
           donor.ProbeBuild!=reader.BuildKey || donor.ProbeGenerations==null ||
           !reader.ActiveIdxGenerations.SequenceEqual(donor.ProbeGenerations) ||
           !reader.TryGetLocation(CascHash.Slice(asset.PreferredEKey,0,9),out now) ||
           now.Volume!=probe.Volume || now.Offset!=probe.Offset || now.Size!=probe.Size)return false;
        string path=reader.ArchivePath(now.Volume);
        CheckTree(path);
        using(var pin=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.Read)){
            pin.Position=now.Offset+now.Size-observed.Length;
            return CascHash.BytesEqual(observed,new BinaryReader(pin).ReadBytes(observed.Length)) &&
                File.ReadAllText(Path.Combine(reader.RootDir,".build.info"))==reader.BuildInfoText;
        }
    }
    // Admission for maps absent from the zhCN tree requires a validated
    // English binding plus an exact, type-checked translation for this ID.
    int PairArt(NativePayloadData data,DynamicMergePlan zh,DynamicMergePlan en,DonorProbeSummary donor,
                HashSet<int> included,TextureQuota quota,HashSet<int> reserved){
        var known=KnownTextures(data);
        int added=0;
        Action<int,CascRecord> bind=(id,rec)=>{
            if(reserved.Contains(id) || en.ChangedDb2AndAssets.ContainsKey(id))return;
            byte[] old;
            if(!en.LiveEnCKeyByFid.TryGetValue(id,out old) || !OriginalMatches(known,id,old))return;
            CascRecord stock;
            if(zh.ChangedDb2AndAssets.TryGetValue(id,out stock)){
                string kind;
                if(!zh.Stock.TryGetValue(id,out kind) || kind!="texture" ||
                   !CascHash.BytesEqual(stock.CKey,rec.CKey))return;
                rec.SpecIndex=stock.SpecIndex;
            }
            if(!quota.Allow(rec.EKey,id))return;
            rec.OldCKey=old;
            en.ChangedDb2AndAssets.Add(id,rec);
            if(stock==null){
                zh.ChangedDb2AndAssets.Add(id,rec);
                zh.Stock.Add(id,"texture");added++;
            }
        };
        if(!TextOnly)foreach(var e in data.EmbeddedAssets){
            int size;
            if(!AcceptTexture(e.Blte,e.EKey,e.ZhCKey,out size))continue;
            foreach(int id in e.Fids)bind(id,new CascRecord{CKey=e.ZhCKey,EKey=e.EKey,RawSize=size,Blob=e.Blte});
        }
        using(var reader=donor.HasDonor?new CascStoreReader(Path.GetFullPath(Donor),true):null){
            foreach(var slot in donor.ExactLocsByAssetIdx.OrderBy(k=>k.Value.Volume).ThenBy(k=>k.Value.Offset)){
                int i=slot.Key;
                var a=data.DonorAssets[i];
                var valid=a.Fids.Where(f=>{
                    byte[] key;
                    return !reserved.Contains(f.Fid) && en.LiveEnCKeyByFid.TryGetValue(f.Fid,out key) && CanBindTexture(f,key);
                }).ToArray();
                if(valid.Length==0)continue;
                int size=a.ZhRawSize;
                if(!included.Contains(i)){
                    byte[] observed=null,blob;
                    try{blob=ExactTexture(i,a,()=>observed=reader.ReadBlob(slot.Value,a.BlteSize));}
                    catch(InvalidOperationException){
                        if(!SingleOptionalArt(zh,en,valid) || !StableArtMiss(reader,donor,a,slot.Value,observed))throw;
                        zh.Notes.Add("贴图候选内容未匹配，保留原图 "+valid[0].Fid);
                        continue;
                    }
                    // 5.4 leaves raw length unset on many donor-only maps. A zero
                    // descriptor is not a decoded length. Verify the full container
                    // and BLP before using its actual size in both TVFS records.
                    if(!AcceptTexture(blob,a.PreferredEKey,a.OrigZhCKey,out size) ||
                       (a.ZhRawSize!=0 && size!=a.ZhRawSize))continue;
                    a.ZhRawSize=size;
                }
                foreach(var f in valid){
                    int prev=en.ChangedDb2AndAssets.Count;
                    bind(f.Fid,new CascRecord{CKey=a.OrigZhCKey,EKey=a.PreferredEKey,RawSize=size,
                         cachedBlobSize=a.BlteSize,SpecIndex=a.ZhSpecIdx});
                    if(en.ChangedDb2AndAssets.Count!=prev)included.Add(i);
                }
            }
        }
        zh.Notes.Add("复用兼容分支已校验贴图 "+added+" 个，包含中文目录缺项。");
        return added;
    }
    static byte[] ApplyEnglish(byte[] root,DynamicMergePlan pair){
        var edits=pair.ChangedDb2AndAssets.Concat(pair.SharedUi).ToDictionary(x=>x.Key,x=>x.Value.CKey);
        return RootBuilder.Native(root,RootBuilder.Slots(root,LanguageBranch.Chinese),
            RootBuilder.Slots(root,LanguageBranch.English),edits,LanguageBranch.English);
    }
    static CascRecord PairDirectory(CascStoreReader store,NativePayloadData data,DynamicMergePlan zh,DynamicMergePlan en){
        var raw=TvfsBuilder.BuildLangTvfs(store,zh.OrigEncoding,zh.OrigVfsRoot,en.OrigLanguage,null,
            en.ChangedDb2AndAssets,en.SharedUi,new Dictionary<int,FallbackSpec>(),data.Specs,null,null);
        CheckOriginalPaths(en.OrigLanguage,raw);
        en.OrigLanguage=null;
        byte[] ck,ek;
        var blob=BlteCodec.Encode(raw,out ck,out ek);
        return new CascRecord{OldCKey=en.LanguageKey,CKey=ck,EKey=ek,RawSize=raw.Length,Blob=blob};
    }
}
#endif
