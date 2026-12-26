using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Interop;
using System.Windows.Controls;
using H=System.IntPtr;

namespace Reframe {
internal static partial class Checks {
    static partial void More(Target src,Rectangle r){
        Suite("crop",()=>{
            using(var s=new Session(src,new Profile{Left=64,Top=48,Right=64,Bottom=48},r)){
                s.Sync(true,r);Pump(230);
                using(var b=Sample(r)){
                    var pts=new[]{new Point(6,6),new Point(792,6),new Point(6,443),new Point(792,443)};
                    Check(pts.All(p=>Pixel(b,p.X,p.Y,Color.Lime)),"crop four margins of framed window "+string.Join(" ",pts.Select(p=>b.GetPixel(p.X,p.Y))));
                }
            }
        });
        Suite("content only",()=>{
            Desktop.PostMessageW(src.Handle,0x8053,H.Zero,H.Zero);Pump(180);
            try{
                var client=Desktop.Client(src.Handle);
                var region=Viewport.Inner(src,client,true);
                Check(region==new Rectangle(0,40,client.Width,client.Height-40),"child viewport detected "+region);
                Check(Viewport.Inner(src,client,false)==new Rectangle(Point.Empty,client),"content switch off");
                using(var session=new Session(src,new Profile(),r)){
                    session.Sync(true,r);Pump(260);
                    using(var b=Sample(r))Check(Pixel(b,395,7,Color.Lime)&&Pixel(b,395,439,Color.Lime),"header pixels excluded");
                    Check(Layout.Map(Point.Empty,r.Size,session.View.CropRect).Y==40,"mapped click skips header");
                }
            }finally{Desktop.PostMessageW(src.Handle,0x8054,H.Zero,H.Zero);Pump(140);}
        });
        Suite("end-to-end",()=>PanelTest(src));
    }
    static void PanelTest(Target src){
        var temp=Path.Combine(Path.GetTempPath(),"Reframe-UI-"+Guid.NewGuid().ToString("N"));
        Program.Data=temp;
        var app=new System.Windows.Application{ShutdownMode=System.Windows.ShutdownMode.OnExplicitShutdown};
        var ui=new AppShell(false);
        try{
            ui.win.Show();Pump(260);
            var hwnd=new WindowInteropHelper(ui.win).Handle;
            Check(!ui.Get<CheckBox>("Tray").IsChecked.Value,"default minimize stays on taskbar");
            ui.win.WindowState=System.Windows.WindowState.Minimized;Pump(160);
            Check(ui.win.IsVisible&&ui.win.ShowInTaskbar,"minimized window remains in taskbar");
            ui.win.WindowState=System.Windows.WindowState.Normal;Pump(120);
            ui.ForceTray();
            var testId=Guid.NewGuid();
            Program.Claim(@"Local\Reframe.Test."+testId,out Program.Wake);
            ui.win.WindowState=System.Windows.WindowState.Minimized;Pump(150);
            Check(!ui.win.IsVisible,"opt-in tray hiding");
            using(var other=Process.Start(System.Reflection.Assembly.GetExecutingAssembly().Location,"--wake-check "+testId)){
                for(int i=0;i<45&&!other.HasExited;i++)Pump(65);
                Pump(280);
                Check(other.HasExited&&other.ExitCode==0&&ui.win.IsVisible&&ui.win.WindowState==System.Windows.WindowState.Normal,"second process restores tray window");
            }
            var signal=Program.Wake;Program.Wake=null;signal.Dispose();
            var combo=ui.Get<ComboBox>("Targets");
            combo.SelectedItem=combo.Items.OfType<Target>().FirstOrDefault(x=>x.Handle==src.Handle);
            Check(ui.Selected!=null,"WPF actual selection");
            Suite("panel regressions",()=>PanelRegressions(ui,src,temp));
            var inputMode=ui.Get<ComboBox>("MouseMode");int previousMode=inputMode.SelectedIndex;
            inputMode.SelectedIndex=2;
            Check(ui.Edited.ProjectCursor&&!ui.Edited.Direct,"game cursor selection in the display panel");
            Suite("speed editor",()=>SpeedEditor(ui));
            inputMode.SelectedIndex=previousMode;
            Click(ui,"R1");
            Pump(250);
            var live=ui.Get<Border>("LiveArea");var origin=live.PointToScreen(new System.Windows.Point(0,0));
            var end=live.PointToScreen(new System.Windows.Point(live.ActualWidth,live.ActualHeight));
            using(var b=Sample(Rectangle.FromLTRB((int)origin.X,(int)origin.Y,(int)end.X,(int)end.Y))){
                Check(Pixel(b,b.Width/2,b.Height/2,Color.Lime)&&Pixel(b,8,b.Height/2,Color.Red),"DWM preview in WPF client");
            }
            Click(ui,"PreviewToggle");
            Desktop.SetForegroundWindow(src.Handle);Pump(100);
            Suite("wheel routing",()=>WheelRouting(src,System.Windows.Forms.Screen.FromHandle(src.Handle).Bounds));
            Suite("game cursor",()=>GamePointerDesktop(src,System.Windows.Forms.Screen.FromHandle(src.Handle).Bounds));
            Desktop.PostMessageW(hwnd,786,(H)71,H.Zero);Pump(1300);
            Check(ui.Active?.View?.Visible==true,"hotkey stays active without a saved rule after two auto scans");
            if(ui.Active!=null){Desktop.PostMessageW(hwnd,786,(H)71,H.Zero);Pump(160);}
            Desktop.PostMessageW(src.Handle,0x8052,H.Zero,H.Zero);Pump(180);
            ui.Get<CheckBox>("Auto").IsChecked=true;
            Click(ui,"Save");Pump(60);
            var disk=new Store(temp).Read();Check(disk.Match(src)?.Auto==true,"save through GUI");
            Click(ui,"Library");Check(ui.Get<StackPanel>("List").Children.Count==1,"library renders saved profile");
            Click(ui,"Use");Pump(60);
            Check(ui.Selected?.Handle==src.Handle,"load from library");
            Log("Hotkey registration Win32 code: "+ui.KeyError);
            Click(ui,"Start");Pump(560);
            string msg()=>ui.Get<TextBlock>("Status").Text;
            Check(Desktop.GetForegroundWindow()==src.Handle&&ui.Active?.View?.Visible==true,"manual start, foreground retained: "+msg());
            var v=ui.Active?.View;
            // Repeat the exact foreground assertion to exercise input-queue transitions.
            for(int pass=0;pass<3;pass++){
                if(pass>0)Pump(210);
                var timer=Stopwatch.StartNew();
                bool fg=Desktop.PostMessageW(src.Handle,0x8052,H.Zero,H.Zero);
                while(v!=null&&v.Visible&&timer.ElapsedMilliseconds<800)Pump(5);
                var observed=Desktop.GetForegroundWindow();
                if(observed!=hwnd){
                    var cls=new System.Text.StringBuilder(256);
                    Desktop.GetClassName(observed,cls,cls.Capacity);
                    Log("Focus diagnostic, expected "+hwnd+" got "+observed+" class "+cls+" own="+(Desktop.Pid(observed)==Desktop.OwnPid)+" source="+(observed==src.Handle));
                }
                Check(fg&&Desktop.GetForegroundWindow()==hwnd&&v!=null&&!v.Visible,"foreground shift hides surface (host="+(Desktop.GetForegroundWindow()==hwnd)+", observed "+timer.ElapsedMilliseconds+" ms)");
                timer.Restart();
                fg=Desktop.SetForegroundWindow(src.Handle);
                while(v!=null&&!v.Visible&&timer.ElapsedMilliseconds<800)Pump(5);
                Check(fg&&Desktop.GetForegroundWindow()==src.Handle&&v!=null&&v.Visible&&v==ui.Active?.View,"foreground return reuses same surface (observed "+timer.ElapsedMilliseconds+" ms)");
            }
            if(ui.Active?.View!=null)Desktop.PostMessageW(ui.Active.View.Handle,516,(H)6,(H)((10<<16)|10));
            Pump(200);
            Check(ui.Active==null&&ui.IsPaused,"Shift + right-click corner via overlay message");
            Desktop.PostMessageW(hwnd,786,(H)71,H.Zero);Pump(480);
            Check(ui.Active?.View?.Visible==true,"toggle starts foreground app after stop");
            v=ui.Active?.View;
            Click(ui,"Exit");Pump(90);
            Check(!ui.win.IsVisible&&ui.Active?.View==v&&v?.Visible==true,"close to tray keeps the active surface");

            Desktop.PostMessageW(hwnd,786,(H)71,H.Zero);Pump(490);
            Check(ui.Active==null&&ui.IsPaused,"stop-message dispatch and auto pause");
            ui.OpenTrayPanel();Pump(130);
            Desktop.PostMessageW(src.Handle,0x8052,H.Zero,H.Zero);Pump(150);
            Click(ui,"Save");Pump(100);
            Desktop.SetForegroundWindow(src.Handle);Pump(750);
            Check(ui.Active?.View?.Visible==true,"automatic start after profile focus: "+msg());
            Desktop.PostMessageW(src.Handle,0x8052,H.Zero,H.Zero);Pump(100);
            Desktop.PostMessageW(hwnd,786,(H)71,H.Zero);Pump(120);Check(ui.Active==null&&ui.IsPaused,"WM_HOTKEY handler with active profile");
            Click(ui,"Options");ui.Get<ComboBox>("Language").SelectedIndex=1;
            Check(ui.Get<Button>("Library").Content.ToString()=="Profiles","English UI");
            ui.Get<ComboBox>("Language").SelectedIndex=0;
            Check(ui.Get<Button>("Library").Content.ToString()=="Профили","Russian UI");
            Suite("0.4 UI",()=>DeveloperTests(ui,src));
            Suite("test scene",()=>{
                Click(ui,"Home");Click(ui,"Demo");
                for(int i=0;i<30&&(ui.Selected==null||ui.Selected.Handle==src.Handle);i++)Pump(100);
                var demo=ui.Selected;
                Check(demo!=null&&demo.Handle!=src.Handle&&demo.Path==System.Reflection.Assembly.GetExecutingAssembly().Location,"launch demo from button");
                if(demo==null||demo.Handle==src.Handle)return;
                Pump(150);
                Click(ui,"Start");Pump(530);
                var view=ui.Active?.View;
                Check(view?.Visible==true&&Desktop.GetForegroundWindow()==demo.Handle,"demo stretch visible "+msg());
                if(view!=null){
                    int w=view.ClientSize.Width,h=view.ClientSize.Height;
                    foreach(var pt in new[]{new Point(85,85),new Point(875,85),new Point(480,308),new Point(85,635),new Point(875,635)}){
                        var xy=(H)(((pt.Y*h/720)<<16)|(pt.X*w/960));
                        Desktop.PostMessageW(view.Handle,513,(H)1,xy);
                        Desktop.PostMessageW(view.Handle,514,H.Zero,xy);
                        Pump(50);
                    }
                    Pump(130);
                    Check(Desktop.Title(demo.Handle).Contains("5/5"),"demo 5/5 using Windows messages through overlay");
                }
                Desktop.PostMessageW(demo.Handle,16,H.Zero,H.Zero);
                Pump(530);
                Check(!demo.Alive&&ui.Active==null,"close active demo releases overlay");
            });
            Switch(ui,"CloseToTray",false);
            Click(ui,"Exit");Pump(70);
            Check(!ui.win.IsLoaded&&!ui.HasTray,"opt-out X exits and disposes the tray icon");
            var again=new AppShell(false);
            try{
                again.win.Show();Pump(100);
                Check(!again.Settings.CloseToTray,"saved close preference loaded in next panel");
                Switch(again,"CloseToTray",true);
                Click(again,"Exit");Pump(80);
                again.ExitTray();Pump(80);
                Check(!again.win.IsLoaded&&!again.HasTray,"explicit tray exit closes hidden main window");
            }finally{if(again.win.IsLoaded)again.Quit();}
        }finally{
            if(ui.win.IsLoaded)ui.Quit();Pump(35);
            if(Directory.Exists(temp)){
                foreach(string f in new[]{"profiles.xml","profiles.xml.bak"})File.Delete(Path.Combine(temp,f));
                Directory.Delete(temp);
            }
        }
    }
}
internal sealed partial class AppShell {
    internal void ForceTray(){prefs.Tray=true;}
    internal int KeyError=>engine.RegistrationError; internal Session Active=>engine?.Current;
    internal bool IsPaused=>engine.Paused;
}
}






