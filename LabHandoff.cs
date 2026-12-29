using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Text;
using System.Collections.Generic;
internal sealed partial class Installer {
    public static int Main(string[] args){
        try{
            Console.OutputEncoding=new UTF8Encoding(false);
            var src=new Installer(Path.GetFullPath(args[0]),null,null);
            src.AssertLabFixture();
            src.BeginMemo();
            var rels=File.ReadAllLines("original.txt").Select(x=>x.Split('|')).ToDictionary(x=>x[0],x=>x[1]);
            Need(rels.Count==103,"volumes");
            using(var pins=new PinnedFiles())
                foreach(var kv in rels)Need(src.VolumeHash(kv.Key,pins.Read(src.P(kv.Key)))==kv.Value,"baseline digest");
            Need(src.outputs.Count==103,"USN support required for this specific test");
            // No volumes.dat for the retry. Hashes come only from the memory handoff.
            string root=Directory.CreateDirectory("no-persistent-cache").FullName;
            var retry=new Installer(root,null,null){retryVolumes=src.outputs};
            Need(!File.Exists(retry.P(CachePath+"volumes.dat")),"unexpected memo");
            var watch=Stopwatch.StartNew();
            retry.BeginMemo();
            using(var pins=new PinnedFiles())
                foreach(var kv in rels)Need(retry.VolumeHash(kv.Key,pins.Read(src.P(kv.Key)))==kv.Value,"retry digest");
            Console.WriteLine("handoff reused="+retry.ReusedVolumes+" reread="+retry.ReadVolumes+" seconds="+watch.Elapsed.TotalSeconds.ToString("F3"));
            Need(retry.ReadVolumes==0 && retry.ReusedVolumes==103 && retry.retryVolumes==null,"handoff");
            retry.BeginMemo();
            Need(retry.stamps.Count==0 && !Directory.Exists(retry.P(Store)),"no persistent memo");
            return 0;
        }catch(Exception e){Console.WriteLine(e);return 1;}
    }
}