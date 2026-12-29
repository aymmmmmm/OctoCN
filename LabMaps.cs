using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Collections.Generic;
internal sealed partial class Installer {
    public static int Main(string[] args){
        try{
            Console.OutputEncoding=new UTF8Encoding(false);
            var root=Path.GetFullPath(args[0]);
            var a=new Installer(root,null,null){Donor=Path.Combine(Directory.GetParent(root).FullName,"donor")};
            a.EnableNativeLab();
            var data=NativePayloadData.Parse(File.ReadAllBytes("payload.bin"));
            var d=a.ProbeDonor(data,(m,s)=>{});
            using(var orig=new CascStoreReader(Path.Combine(Directory.GetParent(root).FullName,"reference"),false,root,true)){
                var reserved=new HashSet<int>(data.Db2Tables.Select(t=>t.Fid));
                reserved.UnionWith(data.UiScripts.Select(u=>u.Fid));
                reserved.Add(LoginFile);reserved.UnionWith(FontIds);
                reserved.UnionWith(ExtraTables);reserved.Add(LoadLocaleFile);reserved.Add(ComponentFile);
                var wanted=new HashSet<int>(data.DonorAssets.SelectMany(x=>x.Fids.Select(f=>f.Fid)));
                wanted.UnionWith(data.EmbeddedAssets.SelectMany(x=>x.Fids));
                var en=new DynamicMergePlan();
                foreach(var e in BranchKeys(orig.ReadManifest("root"),wanted,Reference))en.LiveEnCKeyByFid.Add(e.Key,e.Value);
                var zh=new DynamicMergePlan();
                var quota=new TextureQuota(orig,new CascRecord[0],1L<<30,5);
                var admitted=new HashSet<int>();
                var lengths=data.DonorAssets.Select(x=>x.ZhRawSize).ToArray();
                int n=a.PairArt(data,zh,en,d,admitted,quota,reserved);
                var rows=new List<string>();ListResources(rows,en,data);
                File.WriteAllLines("maps.txt",rows);
                var blank=new HashSet<int>(admitted.Where(i=>lengths[i]==0).SelectMany(i=>data.DonorAssets[i].Fids.Select(f=>f.Fid)));
                File.WriteAllLines("missing-sizes.txt",blank.OrderBy(v=>v).Select(v=>v.ToString()));
                Need(n==13181 && n==en.ChangedDb2AndAssets.Count && n==zh.ChangedDb2AndAssets.Count && quota.Skipped==0,"mapped "+n);
                Console.WriteLine("validated="+n+" decoded length from zero="+blank.Count);
            }
            return 0;
        }catch(Exception ex){Console.WriteLine(ex);return 1;}
    }
}
