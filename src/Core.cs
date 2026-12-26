using System;
using System.IO;
using System.Xml;
using System.Xml.Serialization;
using System.Collections.Generic;
using System.Linq;
using System.Drawing;

namespace Reframe {
public static class Lang {
    public static bool English;
    public static string T(string ru,string en) => English?en:ru;
}
public sealed class Profile {
    public string Id=Guid.NewGuid().ToString("N"), Path="", Class="", Match="", Label="";
    public bool Auto, Direct, ProjectCursor, Fallback, Resize, Pixels;
    public bool ContentOnly=true;
    public bool UniformSpeed=true;
    public string Display="",Alternate="",AlternateClass="";
    public bool AutoBars, Preserve, Compensate, Raw, Variant;
    public int ZoomX=100,ZoomY=100,GainX=100,GainY=100,Filter,Sharp;
    public int Binding;
    public bool Owner(Target t)=>t!=null&&(
        (string.Equals(Path,t.Path,StringComparison.OrdinalIgnoreCase)&&Class==t.Class)||
        (!string.IsNullOrWhiteSpace(Alternate)&&string.Equals(Alternate,t.Path,StringComparison.OrdinalIgnoreCase)&&AlternateClass==t.Class));
    public int Left,Top,Right,Bottom;
    public int X,Y;
    public Profile Copy() => (Profile)MemberwiseClone();
    public string Ratio => Pixels?X+" × "+Y:X==0 ? Lang.T("Исходное","Original") : X+":"+Y;
    public bool Matches(Target t) => Owner(t)&&(string.IsNullOrWhiteSpace(Match)||t.Contains(Match));
    public void Check(){
        if((Direct&&ProjectCursor)||ZoomX<25||ZoomX>300||ZoomY<25||ZoomY>300||GainX<10||GainY<10||GainX>400||GainY>400||
           Sharp<0||Sharp>100||Filter<0||Filter>3||Display==null||Alternate==null||AlternateClass==null||
           !Chord.Valid(Binding)||Label==null||Label.Length>256||Match==null||Match.Length>512)
            throw new ArgumentException(Lang.T("Проверь параметры профиля.","Invalid profile settings."));
        if((Pixels&&(!Resize||X<160||Y<120||X*(long)Y>24000000))||X<0||Y<0||X>9999||Y>9999||(X==0)!=(Y==0)||(X>0&&(X>Y*8||Y>X*8)) ||
           new[]{Left,Right,Top,Bottom}.Any(x=>x<0||x>16384))
            throw new ArgumentException(Lang.T("Проверь пропорции и отступы.","Check ratio and crop margins."));
    }
}
public sealed class Preferences {
    public bool English,Tray,Silent,Developer;
    public bool CloseToTray=true;
    public int StopF=10;
    public bool Notices=true,Live=true;
    public int ToggleKey, CursorKey=0x64D, HoldKey=0x67A, CycleKey=0x678, PanelKey=0x677, RefreshKey=116, StopKey=27;
    public List<string> Recent=new List<string>();
    public int ToggleCode=>ToggleKey==0?0x600+111+StopF:ToggleKey;
    public List<Profile> Items=new List<Profile>();
    public Profile Match(Target t,bool autoOnly=false) => Items.Where(p=>!p.Variant&&(!autoOnly||p.Auto)&&p.Matches(t))
        .OrderByDescending(p=>p.Match.Length).FirstOrDefault();
}
internal sealed class Store {
    readonly string file;
    readonly XmlSerializer serializer=new XmlSerializer(typeof(Preferences));
    public bool Recovered {get;private set;}
    internal bool FromBackup {get;private set;}
    public Store(string directory){file=Path.Combine(directory,"profiles.xml");}
    // Only format errors are candidates for archival. Do not replace a file
    // just because another process has locked it or Windows denied access.
    static bool Malformed(Exception e)=>e is XmlException||e is InvalidDataException||
        e is ArgumentException||e is InvalidOperationException&&!(e.InnerException is IOException)&&
            !(e.InnerException is UnauthorizedAccessException);
    Preferences ReadDocument(string name,out bool partial){
        Preferences p;
        using(var input=File.OpenRead(name))
        using(var xml=XmlReader.Create(input,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=2000000})){
            p=(Preferences)serializer.Deserialize(xml);
            while(xml.Read()){} // validate through EOF, including trailing data
        }
        if(p==null||p.Items==null)throw new InvalidDataException("Invalid preferences");
        if(p.StopF<6||p.StopF>12)p.StopF=10;
        partial=p.Items.RemoveAll(x=>x==null||string.IsNullOrWhiteSpace(x.Path)||x.Match==null||x.Class==null)>0;
        var ids=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var item in p.Items){
            item.Check();
            // Saving one rule must never remove a second rule with the same ID.
            if(string.IsNullOrWhiteSpace(item.Id)||!ids.Add(item.Id)){
                item.Id=Guid.NewGuid().ToString("N");ids.Add(item.Id);
            }
        }
        if(!Chord.Valid(p.ToggleKey))p.ToggleKey=0;
        if(!Chord.Valid(p.CursorKey))p.CursorKey=0x64D;
        if(!Chord.Valid(p.HoldKey))p.HoldKey=0;
        if(!Chord.Valid(p.CycleKey))p.CycleKey=0;
        if(!Chord.Valid(p.PanelKey))p.PanelKey=0;
        var used=new HashSet<int>{p.ToggleCode};
        int Unique(int key)=>Chord.Valid(key)&&used.Add(key)?key:0;
        p.CursorKey=Unique(p.CursorKey);p.HoldKey=Unique(p.HoldKey);
        p.CycleKey=Unique(p.CycleKey);p.PanelKey=Unique(p.PanelKey);
        p.RefreshKey=Unique(p.RefreshKey);p.StopKey=Unique(p.StopKey);
        foreach(var item in p.Items)item.Binding=Unique(item.Binding);
        if(p.Recent==null)p.Recent=new List<string>();
        return p;
    }
    public Preferences Read(){
        Recovered=FromBackup=false;
        foreach(string f in new[]{file,file+".bak"}){
            if(!File.Exists(f))continue;
            try{
                var p=ReadDocument(f,out var partial);
                FromBackup=f!=file;Recovered=FromBackup||partial;
                return p;
            }catch(Exception e)when(Malformed(e)||e is IOException||e is UnauthorizedAccessException){
                Recovered=true;
            }
        }
        return new Preferences();
    }
    bool CanRotate(){
        try{ReadDocument(file,out var partial);return !partial;}
        catch(Exception e)when(Malformed(e)){return false;}
    }
    public void Write(Preferences prefs){
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        string tmp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            using(var stream=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                serializer.Serialize(stream,prefs);
                stream.Flush(true);
            }
            // Enforce the same document size and validation rules on writes as on startup.
            try{
                ReadDocument(tmp,out var partial);
                if(partial)throw new InvalidDataException("Incomplete profile");
            }catch(Exception e)when(Malformed(e)){
                throw new InvalidDataException(Lang.T("Не удалось проверить новые настройки. Старый файл сохранён.",
                    "Cannot validate the new settings. Existing files were kept."),e);
            }
            if(!File.Exists(file)){File.Move(tmp,file);return;}
            if(!CanRotate()){
                // Preserve both the last good backup and the exact damaged input.
                File.Replace(tmp,file,file+".damaged-"+Guid.NewGuid().ToString("N")+".xml");
                return;
            }
            string legacy=Path.Combine(Path.GetDirectoryName(file),"profiles.pre-1.0.xml");
            if(!File.Exists(legacy)&&new FileInfo(file).Length<=4000000&&!File.ReadAllText(file).Contains("<ToggleKey>"))
                File.Copy(file,legacy,false);
            File.Replace(tmp,file,file+".bak");
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
}
internal static class Layout {
    public static Size Fit(Size screen,Profile p){
        p.Check();
        if(p.X==0)return screen;
        if(p.Pixels)return new Size(p.X,p.Y);
        double unit=Math.Min((double)screen.Width/p.X,(double)screen.Height/p.Y);
        return new Size((int)Math.Round(p.X*unit),(int)Math.Round(p.Y*unit));
    }
    public static Rectangle Crop(Size source, Profile p){
        p.Check();
        int w=source.Width-p.Left-p.Right,h=source.Height-p.Top-p.Bottom;
        if(w<16||h<16)throw new ArgumentException(Lang.T("После обрезки осталось слишком мало пикселей.","Crop leaves too few pixels."));
        var r=new Rectangle(p.Left,p.Top,w,h);
        if(p.X==0||p.Resize)return r;
        var fit=Fit(r.Size,p);
        if(fit.Width<16||fit.Height<16)throw new ArgumentException(Lang.T("Слишком узкая область.","Region too narrow."));
        return new Rectangle(r.X+(w-fit.Width)/2,r.Y+(h-fit.Height)/2,fit.Width,fit.Height);
    }
    public static Size Requested(Size monitor,Profile p){
        Size s=Fit(monitor,p);
        return new Size(s.Width+p.Left+p.Right,s.Height+p.Top+p.Bottom);
    }
    static int Scale(int n,int from,int to) => Kernel.Coordinate(n,to,from);
    public static Point Map(Point pt,Size dest,Rectangle src) =>
        new Point(src.Left+Scale(pt.X,dest.Width,src.Width),src.Top+Scale(pt.Y,dest.Height,src.Height));
    public static string Dim(Size s)=>s.Width+" × "+s.Height;
}
}
