using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Controls;
using System.Windows.Interop;
using H=System.IntPtr;

namespace Reframe {
internal static partial class Checks {
    internal static int SelfCheck(){
        using(log=new StreamWriter("Reframe-selfcheck.txt",false)){
            Suite("geometry",Model);
            Suite("release",ReleaseModel);
            Suite("shell",()=>{
                var app=new System.Windows.Application{ShutdownMode=System.Windows.ShutdownMode.OnExplicitShutdown};
                var ui=new AppShell(true);
                Check(ui.Get<Button>("Tune")!=null&&ui.Get<Button>("Frame")!=null&&ui.Get<Button>("Mini")!=null,"load XAML controls");
                ui.win.Close();
            });
            Log("Failures: "+fails);
        }
        return fails;
    }
    static void ReleaseModel(){
        Suite("uniform speed",UniformSpeedModel);
        Suite("settings recovery",SettingsRecovery);
        var size=new Rectangle(0,0,2560,1440);
        var source=new Rectangle(0,40,1920,1440);
        var p=new Profile{Path=@"C:\Apps\Emulator.exe",Class="Qt",Match="Standoff",Label="Тест",Auto=true,Binding=5};
        var test=Projection.Calculate(source,size,p);
        Check(test.source==source&&test.destination==size,"default 4:3 stretch retains full content");
        p.Preserve=true;test=Projection.Calculate(source,size,p);
        Check(test.destination==new Rectangle(320,0,1920,1440),"preserve aspect with pillarboxing");
        Check(Projection.Map(new Point(320,0),test.destination,test.source)==new Point(0,40),"input compensates for pillarbox");
        p.Preserve=false;p.ZoomX=150;p.ZoomY=75;
        test=Projection.Calculate(source,size,p);
        Check(test.source==new Rectangle(320,40,1280,1440)&&test.destination==new Rectangle(0,180,2560,1080),"separate zoom factors");
        Check(Projection.Map(new Point(2559,1259),test.destination,test.source)==new Point(1599,1479),"zoomed pointer corner");
        Check(Kernel.Drag(120,2560,1920,100,0)==90&&Kernel.Drag(120,2560,1920,100,1)==120,"per-axis mouse compensation");
        Check(Chord.Valid(5)&&Chord.Valid(6)&&!Chord.Valid(65)&&Chord.Valid(0x241)&&!Chord.Valid(0xFFFF),"mouse and keyboard binding validation");
        var old=new Preferences{StopF=8};
        Check(old.ToggleCode==0x677,"legacy custom F8 retained");
        p.Alternate=@"C:\Apps\Game.exe";p.AlternateClass="Game";
        var alternate=new Target{Path=p.Alternate,Class=p.AlternateClass,Title="Standoff 2"};
        Check(p.Matches(alternate),"second executable and title match");
        alternate.Title="Launcher";Check(!p.Matches(alternate),"alternate title still enforced");
        var variant=p.Copy();variant.Variant=true;variant.Match="Launcher";old.Items.Add(variant);
        Check(old.Match(alternate)==null,"manual copy never wins auto matching");
        using(var data=new MemoryStream()){
            ProfileFile.Save(data,new[]{p});data.Position=0;
            var copy=ProfileFile.Load(data).Single();
            Check(copy.Label==p.Label&&copy.Id!=p.Id&&!copy.Auto&&copy.Binding==0&&copy.Alternate==p.Alternate&&copy.ZoomX==150,"profile roundtrip and import defaults");
        }
        bool blocked=false;
        using(var data=new MemoryStream(System.Text.Encoding.UTF8.GetBytes("<!DOCTYPE test><ArrayOfProfile />"))){
            try{ProfileFile.Load(data);}catch{blocked=true;}
        }
        Check(blocked,"reject DTD or empty import");
        using(var b=new Bitmap(640,480,System.Drawing.Imaging.PixelFormat.Format32bppRgb)){
            using(var g=Graphics.FromImage(b)){g.Clear(Color.Black);g.FillRectangle(Brushes.Coral,0,60,640,360);}
            var region=new Rectangle(Point.Empty,b.Size);
            Check(ImageOps.Detect(b,region)==new Rectangle(0,60,640,360),"detect symmetric black bars");
            using(var up=ImageOps.Enhance((Bitmap)b.Clone(),60))
                Check(up.GetPixel(110,140).ToArgb()==Color.Coral.ToArgb(),"uniform colors retained during sharpen");
            using(var g=Graphics.FromImage(b))g.Clear(Color.FromArgb(8,8,8));
            Check(ImageOps.Detect(b,region).IsEmpty,"no crop on black screen");
        }
        p.ZoomX=0;blocked=false;try{p.Check();}catch(ArgumentException){blocked=true;}
        Check(blocked,"reject invalid zoom");
    }
    static void NewDesktop(Target src,Rectangle screen){
        var start=new Profile();
        using(var s=new Session(src,start,screen)){
            s.Sync(true,screen);Pump(120);
            var view=s.View;
            var next=start.Copy();next.ZoomX=75;
            Check(s.ApplyLive(next)&&s.View==view&&view.Output.Width==screen.Width*3/4,"live update reuses the overlay");
            Check(!view.Forward(513,(H)1,Point.Empty),"black margin never clicks source");
            next.Filter=2;
            Check(!s.ApplyLive(next),"software method requires surface replacement");
        }
        using(var s=new Session(src,new Profile{Filter=1,Sharp=35},screen)){
            for(int n=0;n<14;n++){s.Sync(true,screen);Pump(45);}
            using(var b=Sample(screen))Check(Pixel(b,b.Width/2,b.Height/2,Color.Lime),"software filter output");
        }
    }
    // The isolated executable owns a purpose-made fixture and a private portable directory.
    // An early exit leaves the window in the hands of the real restoration process.
    public static int Interrupt(Guid id,int sourceId){
        var exe=System.Reflection.Assembly.GetExecutingAssembly().Location;
        if(!string.Equals(Path.GetDirectoryName(exe),Path.Combine(Path.GetTempPath(),"Reframe-Guard-"+id.ToString("N")),StringComparison.OrdinalIgnoreCase)||
           !File.Exists(Program.Marker))return 4;
        var t=Desktop.Windows().FirstOrDefault(x=>x.Pid==sourceId&&string.Equals(x.Path,exe,StringComparison.OrdinalIgnoreCase)&&x.Title=="Reframe.Probe");
        if(t==null)return 3;
        var frame=Desktop.Frame(t.Handle);
        var style=Desktop.GetWindowLongW(t.Handle,-16);
        var backup=WindowBackup.Arm(t,frame,style,null);
        if(backup==null)return 5;
        if(Desktop.IsZoomed(t.Handle)){
            Desktop.ShowWindowAsync(t.Handle,9);
            for(int i=0;i<30&&Desktop.IsZoomed(t.Handle);i++)Pump(25);
            style=Desktop.GetWindowLongW(t.Handle,-16);
        }
        Desktop.SetWindowLongW(t.Handle,-16,style&~0x00C40000);
        Desktop.SetWindowPos(t.Handle,H.Zero,frame.X+35,frame.Y+30,785,553,0x34);
        Pump(160);
        return Desktop.Frame(t.Handle)!=frame?0:2;
    }
    internal static int VerifyRestore(){
        using(log=new StreamWriter("Recovery-check.txt",false)){Suite("recovery",RecoveryTest);Log("Failures: "+fails);}
        return fails;
    }
    static void RecoveryTest(){
        var id=Guid.NewGuid();
        string dir=Path.Combine(Path.GetTempPath(),"Reframe-Guard-"+id.ToString("N"));
        Directory.CreateDirectory(dir);
        string exe=Path.Combine(dir,"Reframe.exe");
        string marker=Path.Combine(dir,"portable.flag");
        File.Copy(System.Reflection.Assembly.GetExecutingAssembly().Location,exe,false);
        File.WriteAllText(marker,"recovery test");
        try{
            Log("Recovery: isolated fixture");
            using(var fixture=Process.Start(new ProcessStartInfo(exe,"--fixture"){UseShellExecute=false})){
                try{
                    Target t=null;
                    for(int n=0;n<55&&t==null;n++){Pump(55);t=Desktop.Windows().Find(x=>x.Pid==fixture.Id);}
                    if(t==null)throw new Exception("missing fixture");
                    foreach(bool maximized in new[]{false,true}){
                        if(maximized){Desktop.ShowWindowAsync(t.Handle,3);Pump(400);}
                        var frame=Desktop.Frame(t.Handle);
                        var normal=Desktop.NormalBounds(t.Handle);
                        int style=Desktop.GetWindowLongW(t.Handle,-16);
                        Check(Desktop.IsZoomed(t.Handle)==maximized,"fixture maximized="+maximized);
                        Log("Recovery: start owner");
                        using(var owner=Process.Start(new ProcessStartInfo(exe,"--orphan-probe "+id.ToString("N")+" "+fixture.Id){UseShellExecute=false})){
                            int result=owner.WaitForExit(6000)?owner.ExitCode:-1;
                            Check(result==0,"interrupted process moved private test window (code "+result+")");
                            if(result!=0)return;
                        }
                        for(int n=0;n<70&&(Desktop.Frame(t.Handle)!=frame||Desktop.GetWindowLongW(t.Handle,-16)!=style);n++)Pump(65);
                        Check(t.Alive&&Desktop.Frame(t.Handle)==frame&&Desktop.GetWindowLongW(t.Handle,-16)==style&&
                            Desktop.NormalBounds(t.Handle)==normal,"guard restores original frame, placement and style on exit, maximized="+maximized);
                    }
                }finally{fixture.CloseMainWindow();fixture.WaitForExit(2500);}
            }
        }finally{
            Pump(200);
            try{
                File.Delete(marker);File.Delete(exe);
                var data=Path.Combine(dir,"Data");
                if(Directory.Exists(Path.Combine(data,"Restore")))Directory.Delete(Path.Combine(data,"Restore"));
                if(Directory.Exists(data))Directory.Delete(data);
                Directory.Delete(dir);
            }catch(IOException){Log("Temporary test directory pending cleanup");}
        }
    }
}
}



