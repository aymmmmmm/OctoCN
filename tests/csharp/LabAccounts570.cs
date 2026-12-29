using System;
using System.Linq;
using System.IO;
using System.Drawing;
internal class CrossVersion {
    public static int Main(string[] args){
        try{
            var home=Environment.CurrentDirectory;
            if(new DirectoryInfo(home).Name!="Octo56-audit-"+File.ReadAllText(".owner"))throw new InvalidDataException();
            var root=Path.Combine(home,"First");
            Directory.CreateDirectory(root);
            var book=new LoginBook(home,root);
            const string fake="Fixture-Only-Az09!%#+";
            if(args[0]=="seed"){
                if(book.Entries.Count!=0)throw new InvalidDataException();
                book.Save(null,"player@example.invalid","test",true,fake);
                book.Calibrate(new LoginBook.Layout{Size=new Size(1280,720),Account=new Point(642,275),Password=new Point(642,350)});
                book.SetShow(true);
            }else{
                bool ok=false;
                var row=book.Entries.Single();
                book.WithSecret(row,x=>ok=x.SequenceEqual(fake));
                if(!ok || book.Positions.Password.Y!=350 || !book.ShowWithPlay ||
                   new LoginBook(home,Path.Combine(home,"Second")).Entries.Count>0)throw new InvalidDataException();
                if(args[0]=="edit")book.Save(row,row.Name,"edited",true,"");
                else if(row.Note!="edited")throw new InvalidDataException();
            }
            Console.WriteLine("PASS "+args[0]);return 0;
        }catch(Exception e){Console.WriteLine(e.GetType().Name);return 1;}
    }
}
