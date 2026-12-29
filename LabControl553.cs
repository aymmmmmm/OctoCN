
    public static void Main(string[] args){
        Console.OutputEncoding=new UTF8Encoding(false);
        try{
            string root=Make(args[0],1), dir=root+"/Data/data/",info=root+"/.build.info";
            File.WriteAllText(info,File.ReadAllText(info),new UTF8Encoding(false));
            var before=File.ReadAllBytes(info);
            var indexes=Directory.GetFiles(dir,"*.idx").ToDictionary(f=>f,File.ReadAllBytes);
            byte[] cache=new byte[336];cache[0]=5;
            for(int i=0;i<16;i++)cache[272+4*i]=4;
            File.WriteAllBytes(dir+"shmem",cache);
            var app=new Installer(root,Path.GetFullPath("fixture.pkg"),null){TextOnly=true};
            app.Run("auto");app.VerifyLive();
            Assert(new FileInfo(info).Length==before.Length,"metadata length");
            Assert(Directory.GetFiles(dir,"*.idx").Length==32 && indexes.All(e=>File.ReadAllBytes(e.Key).SequenceEqual(e.Value)),"553 base inventory");
            var active=File.ReadAllBytes(dir+"shmem");
            foreach(var pair in indexes) {
                int b=Convert.ToInt32(Path.GetFileName(pair.Key).Substring(0,2),16);
                Assert(BitConverter.ToInt32(active,272+b*4)==5,"generation");
                // Explicit fault injection, not an observation of the game.
                File.Delete(pair.Key);
            }
            Assert(indexes.Keys.Count(k=>!File.Exists(k))==16,"selection");
            foreach(var pair in indexes)File.WriteAllBytes(pair.Key,pair.Value);
            File.WriteAllBytes(info,before);
            Assert(app.IsSupersededByLauncherUpdate(),"reset");
            Console.WriteLine("553 control: original indexes intact after install; simulated stale generation purge selects 16; simulated shared-piece overwrite resets build");
        }catch(Exception e){Console.WriteLine(e.Message);Environment.ExitCode=1;}
    }
}
