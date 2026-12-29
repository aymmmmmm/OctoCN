#if DUAL_LOCALE || (TEST && OFFLINE_LAB)
using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.IO.Compression;
using System.Threading.Tasks;
using System.Diagnostics;
internal sealed partial class Installer {
    // Only type labels and uncompressed lengths are embedded. They are hints
    // until a fresh scan reproduces the entire previously verified sidecar.
    const string Build70938="c19e6c3eead9e199eb89eaf7cb60e928";
    const string FullProof="b7b89d513f50f8c9d8fd661acf1b48963e946f05b2f52d4b2119be2e9db3233e";
    const string CoreProof="c0c56551d276b5cec1374d768b6d367b4705b2ec632c96a652cad423e8e3a644";
    static readonly string[] HintKinds={"AVI-VP9","BLP2","SKIN","MD21","MD20","REVM","AFM2","RVXT","custom-zero-header","fallback-text"};
    static string ReadHints(string build,Projection projection){
        int count=projection.Files.Count;
        if(build!=Build70938 || (count!=90430 && count!=100387))return null;
        using(var stream=typeof(Installer).Assembly.GetManifestResourceStream("AliasSizes.gz")){
            if(stream==null)return null;
            try{
                using(var zip=new GZipStream(stream,CompressionMode.Decompress))
                using(var reader=new BinaryReader(zip)){
                    foreach(int n in new[]{90430,100387}){
                        if(reader.ReadInt32()!=n)return null;
                        if(n!=count){
                            if(reader.ReadBytes(n*5).Length!=n*5)return null;
                            continue;
                        }
                        foreach(var row in projection.Files.Values.OrderBy(x=>x.Id)){
                            int raw=reader.ReadInt32(),kind=reader.ReadByte();
                            if(raw<=0 || kind>=HintKinds.Length)return null;
                            row.Raw=raw;row.Kind=HintKinds[kind];
                        }
                        return n==90430?FullProof:CoreProof;
                    }
                }
            }catch(InvalidDataException){return null;}catch(IOException){return null;}
        }
        return null;
    }
    static bool MatchesProof(Projection p,string expected){
        return expected!=null && CascHash.Sha256Hex(AliasBytes(p))==expected;
    }
    // Only used by the installing transaction. Verification of a previous
    // transaction, recovery and independent inspections always read the blobs.
    sealed class AliasPass {
        internal PinnedFiles Pins;
        internal string Hash;
        internal Dictionary<int,NativeAlias> Rows;
        readonly Dictionary<int,string> paths=new Dictionary<int,string>();
        internal void Remember(CascStoreReader store,int volume){
            if(!paths.ContainsKey(volume)){
                string path=store.ArchivePath(volume);
                paths.Add(volume,Pins.Holds(path)?path:null);
            }
        }
        internal bool SameInput(CascStoreReader live,NativeAlias row){
            NativeAlias old;
            string path;
            return Rows.TryGetValue(row.Id,out old) &&
                row.Location.Volume==old.Location.Volume && row.Location.Offset==old.Location.Offset &&
                row.Location.Size==old.Location.Size && row.Stored==old.Stored &&
                CascHash.BytesEqual(row.Digest,old.Digest) && paths.TryGetValue(row.Location.Volume,out path) &&
                path!=null && Pins.Holds(path) &&
                String.Equals(live.ArchivePath(row.Location.Volume),path,StringComparison.OrdinalIgnoreCase);
        }
    }
    sealed class AliasWork {
        internal NativeAlias Row;
        internal byte[] Blob;
    }
    internal int FastReferences,DecodedReferences,PinnedChecks;
    void ScanReferences(CascStoreReader store,List<NativeAlias> ordered,bool decode,AliasPass pass){
        int next=0;
        var tick=Stopwatch.StartNew();
        var batch=new List<AliasWork>();
        var options=new ParallelOptions{MaxDegreeOfParallelism=Math.Min(4,Math.Max(1,Environment.ProcessorCount/2))};
        Action<AliasWork> inspect=w=>{
            var a=w.Row;
            a.Digest=CascHash.Sha256Bytes(w.Blob,0,w.Blob.Length);
            if(decode){
                var raw=BlteCodec.Decode(w.Blob,a.EKey,a.Key);
                a.Kind=ResourceKind(a,raw);a.Raw=raw.Length;
            }
        };
        while(next<ordered.Count){
            batch.Clear();
            long bytes=0;
            while(next<ordered.Count && batch.Count<256 && bytes<24L*1024*1024){
                var row=ordered[next++];
                var blob=store.ReadBlob(row.Location,row.Stored);
                pass.Remember(store,row.Location.Volume);
                batch.Add(new AliasWork{Row=row,Blob=blob});
                bytes+=blob.Length;
                // Large decoded chunks must not run concurrently.
                if(decode){
                    if(blob.Length<12 || CascHash.ReadBE32(blob,4)==0)break;
                    bytes+=Math.Max(0,EstimateBlteRawSize(blob));
                }
            }
            try{
                if(batch.Count<2 || bytes>48L*1024*1024)batch.ForEach(inspect);
                else Parallel.ForEach(batch,options,inspect);
            }catch(AggregateException ex){throw new InvalidDataException(ex.GetBaseException().Message,ex);}
            if(tick.ElapsedMilliseconds>=500 || next==ordered.Count){
                progress(49+2*next/ordered.Count,(decode?"正在解码地图和模型 ":"正在核验地图和模型 ")+next+"/"+ordered.Count);
                tick.Restart();
            }
        }
    }
    void PrepareAliases(CascStoreReader store,Projection p,List<NativeAlias> rows,AliasPass pass){
        foreach(var row in rows)p.Files.Add(row.Id,row);
        var ordered=rows.OrderBy(x=>x.Location.Volume).ThenBy(x=>x.Location.Offset).ToList();
        string proof=ReadHints(store.BuildKey,p);
        if(proof!=null){
            ScanReferences(store,ordered,false,pass);
            if(MatchesProof(p,proof)){
                FastReferences=rows.Count;
                progress(51,"原版引用逐项摘要和完整目录匹配，复用 "+rows.Count+" 条解码结果。");
                return;
            }
            progress(49,"原版资源存在变化，正在对当前内容重新解码…");
        }
        ScanReferences(store,ordered,true,pass);
        DecodedReferences=rows.Count;
    }
}
#endif
