using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using System.Text;

internal sealed partial class Installer {
    public static int Main(string[] args){
        try{
            Console.OutputEncoding=new UTF8Encoding(false);
            string root=Path.GetFullPath(args[0]);
            var app=new Installer(root,null,(n,m)=>{});
            app.AssertLabFixture();
            var p=new Projection();
            using(var r=new BinaryReader(File.OpenRead("reference.bin"))){
                Need(r.ReadInt32()==560 && r.ReadInt32()==90430,"archived labels");
                while(r.BaseStream.Position<r.BaseStream.Length){
                    var row=new NativeAlias{Id=r.ReadInt32(),Key=ReadExact(r,16),EKey=ReadExact(r,16),Digest=ReadExact(r,32),
                        Stored=r.ReadInt32(),Raw=r.ReadInt32(),Spec=r.ReadString(),Kind=r.ReadString(),Custom=r.ReadBoolean()};
                    p.Files.Add(row.Id,row);
                }
            }
            Need(MatchesProof(p,FullProof),"reference hash");
            Need(ReadHints("older",p)==null && ReadHints(Build70938,new Projection())==null,"different builds");
            foreach(var row in p.Files.Values){row.Kind=null;row.Raw=0;}
            Need(ReadHints(Build70938,p)==FullProof && MatchesProof(p,FullProof),"embedded hints");
            var first=p.Files.Values.First();
            first.Digest[0]^=1;
            Need(!MatchesProof(p,FullProof),"changed digest");
            first.Digest[0]^=1;
            first.Raw++;
            Need(!MatchesProof(p,FullProof),"different decoded length");
            first.Raw--;
            Console.WriteLine("verified 90430 labels, wrong build, count, digest and length rejected");
            using(var s=new CascStoreReader(Path.Combine(Directory.GetParent(root).FullName,"reference"),false,root,true)){
                var expected=new Projection();
                var subset=new List<NativeAlias>();
                var pass=new AliasPass();
                var actual=new Projection();
                using(pass.Pins=new PinnedFiles()){
                    foreach(var old in p.Files.Values.Where(x=>x.Kind=="BLP2" && x.Raw<262144).Take(320)){
                        expected.Files.Add(old.Id,old);
                        var row=new NativeAlias{Id=old.Id,Key=old.Key,EKey=old.EKey,Stored=old.Stored,Spec=old.Spec,Custom=old.Custom};
                        Need(s.TryGetLocation(CascHash.Slice(row.EKey,0,9),out row.Location),"source");
                        pass.Pins.Read(s.ArchivePath(row.Location.Volume));
                        old.Location=row.Location;
                        subset.Add(row);
                    }
                    Need(subset.Count==320,"sample");
                    app.PrepareAliases(s,actual,subset,pass);
                    Need(app.FastReferences==0 && app.DecodedReferences==320,"fallback");
                    Need(CascHash.BytesEqual(AliasBytes(actual),AliasBytes(expected)),"full decoding differs");
                    pass.Rows=actual.Files;
                    var check=expected.Files.Values.First();
                    Need(pass.SameInput(s,check),"pinned readback");
                    check.Location.Offset++;
                    Need(!pass.SameInput(s,check),"moved data");
                    check.Location.Offset--;
                    check.Digest[4]^=1;
                    Need(!pass.SameInput(s,check),"changed data");
                    check.Digest[4]^=1;
                }
                Need(!pass.SameInput(s,expected.Files.Values.First()),"expired lease");
                Console.WriteLine("320 real textures re-decoded exactly, offset, digest and expired pins rejected");
            }
            return 0;
        }catch(Exception ex){Console.WriteLine(ex);return 1;}
    }
}
