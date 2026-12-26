using System;
using System.IO;
using System.Linq;

namespace Reframe {
internal static partial class Checks {
    static void SettingsRecovery(){
        string dir=Path.Combine(Path.GetTempPath(),"Reframe-settings-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var file=Path.Combine(dir,"profiles.xml");
        var backup=file+".bak";
        try{
            var s=new Store(dir);
            var p=new Preferences{English=true};
            var original=new Profile{Path=@"C:\Apps\Example.exe",Class="Example",ProjectCursor=true,UniformSpeed=false,Label="First"};
            p.Items.Add(original);
            s.Write(p);p.Tray=true;s.Write(p);
            var good=File.ReadAllBytes(backup);
            File.WriteAllText(file,"<Preferences><Items>");
            var loaded=s.Read();
            Check(s.Recovered&&s.FromBackup&&loaded.English&&loaded.Items.Single().ProjectCursor&&
                !loaded.Items.Single().UniformSpeed,"restore game cursor preferences from a valid backup");
            loaded.Items.Single().Label="Recovered";
            s.Write(loaded);
            Check(good.SequenceEqual(File.ReadAllBytes(backup))&&s.Read().Items.Single().Label=="Recovered"&&!s.Recovered,
                "saving a recovered profile cannot rotate corrupt XML over a good backup");
            var archive=Directory.GetFiles(dir,"profiles.xml.damaged-*.xml").Single();
            Check(File.ReadAllText(archive)=="<Preferences><Items>","retain damaged input without modifying it");
            File.WriteAllText(file,"<bad>");
            var again=new Store(dir).Read();
            Check(again.Items.Single().Label=="First","second failure still recovers the last known good backup");
            File.Delete(file);
            var missing=s.Read();
            Check(s.FromBackup&&s.Recovered&&missing.Items.Single().Id==original.Id,"missing primary loads backup before legacy settings");
            s.Write(missing);
            var bytes=File.ReadAllBytes(file);
            var invalid=missing.Items.Single().Copy();invalid.ZoomX=0;missing.Items.Add(invalid);
            bool rejected=false;
            try{s.Write(missing);}catch(InvalidDataException){rejected=true;}
            Check(rejected&&bytes.SequenceEqual(File.ReadAllBytes(file))&&good.SequenceEqual(File.ReadAllBytes(backup))&&
                Directory.GetFiles(dir,"*.tmp").Length==0,"invalid settings never replace either copy or leave a temporary file");
            missing.Items.Remove(invalid);
            using(var locked=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.None)){
                bool refused=false;
                try{s.Write(missing);}catch(IOException){refused=true;}
                Check(refused,"sharing violation is not treated as damaged XML");
            }
            Check(Directory.GetFiles(dir,"profiles.xml.damaged-*.xml").Length==1&&good.SequenceEqual(File.ReadAllBytes(backup)),
                "locked files are not archived or rotated");
            var second=missing.Items[0].Copy();second.Label="Second";second.Match="Other";missing.Items.Add(second);
            s.Write(missing);
            var distinct=new Store(dir).Read();
            Check(distinct.Items.Count==2&&distinct.Items[0].Id==original.Id&&distinct.Items[1].Id!=original.Id,
                "duplicate profile IDs receive independent identities");
            s.Write(distinct);
            Check(s.Read().Items[1].Id==distinct.Items[1].Id,"repaired profile ID persists across a normal save");
        }finally{
            foreach(string name in Directory.GetFiles(dir))File.Delete(name);
            Directory.Delete(dir);
        }
    }
}
}
