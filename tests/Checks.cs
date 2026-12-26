using System;
using System.Diagnostics;
using System.Threading;
using System.IO;
using System.Drawing;
using System.Windows.Forms;
using System.Reflection;
using System.Linq;
using System.Collections.Generic;
using H=System.IntPtr;

namespace Reframe {
internal sealed class Fixture:Form {
    readonly System.Windows.Forms.Timer beat=new System.Windows.Forms.Timer{Interval=60};
    int tick,observe;
    bool painted;
    public Fixture(){
        AutoScaleMode=AutoScaleMode.None;ClientSize=new Size(640,480);
        Text="Reframe.Probe";Location=new Point(25,30);StartPosition=FormStartPosition.Manual;
        DoubleBuffered=true;
        Shown+=(s,e)=>{Desktop.ShowWindowAsync(Handle,5);Desktop.SetForegroundWindow(Handle);};
        MouseDown+=(s,e)=>Text="Click "+e.X+" "+e.Y;
        beat.Tick+=(s,e)=>{tick++;Invalidate();};beat.Start();
    }
    protected override void WndProc(ref Message m){
        // One-shot observation for this test fixture only.
        if(m.Msg==0x8060){observe=m.WParam.ToInt32();return;}
        if(observe!=0&&m.Msg==observe){
            observe=0;
            Text="Input "+m.Msg+" "+m.WParam.ToInt64()+" "+(short)m.LParam.ToInt64()+" "+(short)(m.LParam.ToInt64()>>16);
        }
        if(m.Msg==522||m.Msg==526){
            var pt=new Point((short)m.LParam.ToInt64(),(short)(m.LParam.ToInt64()>>16));
            // Like widgets that reject scrolling over unrelated HWNDs, verify
            // the mapped screen point from inside the receiving process.
            bool local=Desktop.Pid(Desktop.WindowFromPoint(pt))==Desktop.OwnPid;
            var xy=PointToClient(pt);
            Text="Wheel "+m.Msg+" "+(short)(m.WParam.ToInt64()>>16)+" "+(ushort)m.WParam.ToInt64()+" "+xy.X+" "+xy.Y+" "+local;
            return;
        }
        if(m.Msg==0x805E){m.Result=painted?(H)1:H.Zero;return;}
        if(m.Msg==0x805B){Text="Reframe.Second";Desktop.SetWindowLongW(Handle,-20,Desktop.GetWindowLongW(Handle,-20)|0x80);return;}
        if(m.Msg==0x805C){Text="Reframe.Renamed";return;}
        if(m.Msg==0x805D){Text="";return;}
        if(m.Msg==0x8053){
            Controls.Add(new Panel{Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right|AnchorStyles.Bottom,Bounds=new Rectangle(0,40,ClientSize.Width,ClientSize.Height-40),BackColor=Color.Lime});
            return;
        }
        if(m.Msg==0x8055){Text="late-game";return;}
        if(m.Msg==0x8056){MaximumSize=new Size(840,720);return;}
        if(m.Msg==0x8057){MaximumSize=Size.Empty;return;}
        if(m.Msg==0x8058){Cursor=Cursors.Cross;System.Windows.Forms.Cursor.Current=Cursors.Cross;return;}
        if(m.Msg==0x805A){System.Windows.Forms.Cursor.Current=null;return;}
        if(m.Msg==0x8059){Cursor=Cursors.Default;System.Windows.Forms.Cursor.Current=Cursors.Default;return;}
        if(m.Msg==0x8054){Controls.Clear();Invalidate();return;}
        if(m.Msg==0x8052){
            var panel=Desktop.Windows().FirstOrDefault(x=>x.Title=="Reframe"&&x.Path==Application.ExecutablePath);
            if(panel!=null)Desktop.SetForegroundWindow(panel.Handle);
            return;
        }
        if(m.Msg==0x8051){FormBorderStyle=FormBorderStyle.None;return;}
        base.WndProc(ref m);
    }
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;int w=ClientSize.Width,h=ClientSize.Height;
        g.Clear(Color.Lime);g.FillRectangle(Brushes.Red,0,0,w/10,h);
        g.FillRectangle(Brushes.Blue,w-w/10,0,w/10,h);
        g.FillRectangle(Brushes.Yellow,0,0,w,h/10);
        g.FillRectangle(Brushes.Cyan,0,h-h/10,w,h/10);
        for(int i=0;i<30;i++)g.FillRectangle(i%2==0?Brushes.White:Brushes.Black,w/2-55,100+i,110,1);
        g.DrawString("Reframe",SystemFonts.CaptionFont,Brushes.Black,w/2-20,145);
        painted=true;
        g.FillRectangle(tick%2==0?Brushes.White:Brushes.Black,w/4,h/4,w/8,h/8);
    }
}
internal static partial class Checks {
    static StreamWriter log;
    static int fails;
    static void Log(string msg){log.WriteLine(msg);log.Flush();}
    static void Check(bool state,string name){Log((state?"PASS   ":"FAIL   ")+name);if(!state)fails++;}
    internal static void Pump(int ms){
        var sw=Stopwatch.StartNew();
        do{Application.DoEvents();Thread.Sleep(4);}while(sw.ElapsedMilliseconds<ms);
    }
    static void Suite(string name,Action a){try{a();}catch(Exception e){Log("FAIL   "+name+" "+e);fails++;}}
    static void Model(){
        var state=new PointerState();
        state.Step(false,true,false);state.Step(false,true,false);
        Check(state.Hidden,"hidden by source without a key");
        state.Step(false,false,false);
        Check(!state.Hidden,"source visible again");
        state.Step(false,false,false);state.Step(true,true,false);
        Check(state.Hidden,"pinned and hidden together");
        state.Step(false,false,false);Check(!state.Hidden,"clip release");
        state.Step(false,false,true);Check(state.Hidden,"manual cursor toggle");
        state.Reset();Check(!state.Hidden,"cursor restored on suspend");

        Check(Viewport.Estimate(new Size(1709,1321),true,96)==new Rectangle(0,39,1709,1282),"MuMu screenshot geometry 1709 x 1321");
        Check(Viewport.Estimate(new Size(1920,1480),true,96)==new Rectangle(0,40,1920,1440),"MuMu tabs 40 px");
        Check(Viewport.Estimate(new Size(1920,1440),true,96).Top==0,"no extra crop on bare 4:3");
        Check(Viewport.Estimate(new Size(1920,1480),false,96).Top==0,"no guessed trim outside MuMu");
        var native=new Rectangle(380,48,1808,1356);
        Check(Viewport.VisibleDisplay(new Rectangle(0,0,2568,1404),native)==native,"MuMu maximized native viewport with side bars");
        var overscan=Viewport.VisibleDisplay(new Rectangle(0,0,1709,1321),new Rectangle(0,40,1709,1282));
        Check(overscan.Top==40&&overscan.Height==1281,"MuMu 1px overflow retains real title strip");
        Check(Viewport.VisibleDisplay(new Rectangle(0,0,1920,1480),new Rectangle(0,40,1920,1440))==new Rectangle(0,40,1920,1440),"MuMu full-height content");
        Check(Viewport.VisibleDisplay(new Rectangle(0,0,1920,1480),new Rectangle(0,40,1920,1500)).IsEmpty,"stale child ignored during resize");
        var p=new Profile{X=4,Y=3,Path="test.exe",Class="app",Auto=true};
        Check(Reframe.Layout.Fit(new Size(2560,1440),p)==new Size(1920,1440),"1440p 4:3");
        Check(Reframe.Layout.Fit(new Size(1920,1080),p)==new Size(1440,1080),"1080p 4:3");
        Check(Reframe.Layout.Fit(new Size(1280,1920),p)==new Size(1280,960),"portrait monitor");
        var crop=Reframe.Layout.Crop(new Size(2560,1440),p);
        Check(crop==new Rectangle(320,0,1920,1440),"center crop");
        bool valid=true;var rand=new Random(42);
        for(int i=0;i<10000;i++){
            var viewport=new Size(rand.Next(25,8000),rand.Next(25,5000));
            var region=new Rectangle(rand.Next(400),rand.Next(400),rand.Next(16,4000),rand.Next(16,4000));
            valid&=Reframe.Layout.Map(Point.Empty,viewport,region)==region.Location &&
                Reframe.Layout.Map(new Point(viewport.Width-1,viewport.Height-1),viewport,region)==new Point(region.Right-1,region.Bottom-1)
                &&region.Contains(Reframe.Layout.Map(new Point(rand.Next(-100,9000),rand.Next(-100,6000)),viewport,region));
        }
        Check(valid,"10,000 randomized coordinate mappings, edges included");
        bool rejected=false;try{Reframe.Layout.Crop(new Size(640,480),new Profile{Top=500});}catch(ArgumentException){rejected=true;}
        Check(rejected,"invalid margins rejected");
        var folder=Path.Combine(Path.GetTempPath(),"Reframe-check-"+Guid.NewGuid().ToString("N"));
        try{
            var st=new Store(folder);var pref=new Preferences();pref.Items.Add(p);st.Write(pref);
            var other=p.Copy();other.Match="Game 2";other.Id="2";pref.Items.Add(other);st.Write(pref);
            var read=st.Read();
            Check(read.Match(new Target{Path="Test.exe",Class="app",Title="Game 2 - scene"},true)?.Id=="2","serialized profile and specific title priority");
            File.WriteAllText(Path.Combine(folder,"profiles.xml"),"<bad>");
            Check(st.Read().Items.Count==1&&st.Recovered,"recovery after corrupted file");
        }finally{foreach(string f in new[]{"profiles.xml","profiles.xml.bak"})File.Delete(Path.Combine(folder,f));Directory.Delete(folder);}
    }
    static bool Pixel(Bitmap b,int x,int y,Color c){
        Color p=b.GetPixel(x,y);
        return Math.Abs(p.R-c.R)+Math.Abs(p.G-c.G)+Math.Abs(p.B-c.B)<40;
    }
    static Bitmap Sample(Rectangle r){
        var b=new Bitmap(r.Width,r.Height);
        using(var g=Graphics.FromImage(b))g.CopyFromScreen(r.Location,Point.Empty,r.Size);
        return b;
    }
    static void Visual(Target src,Rectangle r,Profile mode,string label){
        Desktop.SetForegroundWindow(src.Handle);Pump(70);
        using(var s=new Session(src,mode,r)){
            s.Sync(true,r);
            for(int i=0;i<9;i++){s.Sync(true,r);Pump(28);}
            var v=s.View;
            using(var b=Sample(r)){
                int w=b.Width,h=b.Height;
                bool ok=Pixel(b,w/2,h/2,Color.Lime)&&Pixel(b,w/2,8,Color.Yellow)&&Pixel(b,w/2,h-8,Color.Cyan)&&
                    Pixel(b,8,h/2,Color.Red)&&Pixel(b,w-8,h/2,Color.Blue)&&Pixel(b,w*9/100,h/2,Color.Red)&&Pixel(b,w*11/100,h/2,Color.Lime);
                Check(ok,label+" 7 pixel markers "+w+"x"+h+" actual "+v.Bounds+" center "+b.GetPixel(w/2,h/2));
            }
            bool white=false,black=false;
            for(int i=0;i<13;i++){
                s.Sync(true,r);Pump(24);
                using(var b=Sample(new Rectangle(r.X+r.Width*3/10,r.Y+r.Height*3/10,1,1))){
                    white|=Pixel(b,0,0,Color.White);black|=Pixel(b,0,0,Color.Black);
                }
            }
            Check(white&&black,label+" moving frames");
            if(mode.Direct)Check(Desktop.WindowFromPoint(new Point(r.X+r.Width/2,r.Y+r.Height/2))!=v.Handle,"transparent hit-test");
            else {
                int hit=0;
                foreach(var pt in new[]{new Point(4,4),new Point(4,r.Height-5),new Point(r.Width/2,r.Height/2),new Point(r.Width-5,4),new Point(r.Width-5,r.Height-5)}){
                    var p=Reframe.Layout.Map(pt,v.ClientSize,v.CropRect);
                    bool ok=v.Forward(513,(H)1,pt);v.Forward(514,H.Zero,pt);Pump(35);
                    if(ok&&Desktop.Title(src.Handle)=="Click "+p.X+" "+p.Y)hit++;
                }
                Check(hit==5,label+" cross-process click delivery "+hit+"/5");
            }
            s.Sync(false,r);Pump(55);Check(!v.Visible,label+" suspend");
            s.Sync(true,r);Pump(130);
            using(var b=Sample(new Rectangle(r.X+r.Width/2,r.Y+r.Height/2,1,1)))
                Check(s.View==v&&v.Visible&&Pixel(b,0,0,Color.Lime),label+" resume on same surface");
        }
    }
    static void DesktopTests(){
        var monitor=Screen.PrimaryScreen.Bounds;
        Log("Display "+monitor);
        using(var proc=Process.Start(Assembly.GetExecutingAssembly().Location,"--fixture")){
            try{
                Target src=null;
                for(int i=0;i<50&&src==null;i++){Pump(60);src=Desktop.Windows().Find(t=>t.Pid==proc.Id);}
                Check(src!=null,"enumerate separate target");
                if(src==null){proc.Refresh();Log("fixture handle="+proc.MainWindowHandle+" path="+Desktop.ProcessPath(proc.Id));return;}
                // The HWND is enumerable before the first WM_PAINT. Wait for the fixture,
                // independently of any pixel result from the Reframe surface.
                bool painted=false;
                for(int i=0;i<40&&!painted;i++){
                    Pump(25);
                    painted=Desktop.SendMessageTimeoutW(src.Handle,0x805E,H.Zero,H.Zero,0x23,50,out var ready)!=H.Zero&&ready==(H)1;
                }
                Check(painted&&Desktop.DwmFlush()>=0,"fixture first paint submitted to DWM");
                var r=new Rectangle(monitor.X+80,monitor.Y+80,800,450);
                Suite("normal",()=>Visual(src,r,new Profile(),"DWM"));
                Suite("direct",()=>Visual(src,r,new Profile{Direct=true},"DWM direct"));
                Suite("fallback",()=>Visual(src,r,new Profile{Fallback=true},"PrintWindow"));
                Rectangle old=Desktop.Frame(src.Handle);
                using(var s=new Session(src,new Profile{Resize=true,X=4,Y=3},monitor)){
                    Pump(290);s.Sync(true,monitor);Pump(330);s.Sync(true,monitor);Pump(100);var actual=Desktop.Client(src.Handle);
                    Check(actual.Width*3==actual.Height*4&&actual.Height>=monitor.Height-80,"actual 4:3 client size "+Desktop.Client(src.Handle));
                    if(s.View!=null){
                        s.Sync(true,monitor);Pump(310);
                        using(var b=Sample(monitor))Check(Pixel(b,8,b.Height/2,Color.Red)&&Pixel(b,b.Width-8,b.Height/2,Color.Blue)&&Pixel(b,b.Width/2,b.Height/2,Color.Lime),"fullscreen stretch edge + center");
                    }
                }
                Pump(200);Check(Desktop.Frame(src.Handle)==old,"restore original bounds");
                Suite("sizing",()=>Sizing(src,monitor));
                Suite("live geometry",()=>NewDesktop(src,r));
                More(src,r);
                Desktop.PostMessageW(src.Handle,0x8051,H.Zero,H.Zero);Pump(120);
                using(var exact=new Session(src,new Profile{Resize=true,X=4,Y=3},monitor)){
                    Pump(320);exact.Sync(true,monitor);Pump(260);
                    Check(Desktop.Client(src.Handle)==Layout.Fit(monitor.Size,exact.Mode),"borderless client "+Desktop.Client(src.Handle));
                    using(var b=Sample(monitor))Check(Pixel(b,6,b.Height/2,Color.Red)&&Pixel(b,b.Width-6,b.Height/2,Color.Blue)&&Pixel(b,b.Width/2,b.Height/2,Color.Lime),"borderless fullscreen "+monitor.Size);
                }
                proc.CloseMainWindow();Pump(200);Check(!src.Alive,"target closure");
                Check(Screen.PrimaryScreen.Bounds==monitor,"same display resolution");
            }finally{if(!proc.HasExited){proc.CloseMainWindow();if(!proc.WaitForExit(1200))proc.Kill();}}
        }
    }
    static partial void More(Target src,Rectangle r);
    public static int Run(){
        using(log=new StreamWriter("Reframe-check.txt",false)){
            Log("Reframe 1.0 RC6 | Windows self-test");
            Suite("geometry",Model);Suite("new features",Extras);Suite("1.0 model",ReleaseModel);Suite("desktop",DesktopTests);Suite("recovery",RecoveryTest);
            Log("Failures: "+fails);
        }
        return fails;
    }
}
}




