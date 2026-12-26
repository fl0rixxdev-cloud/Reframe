using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Threading.Tasks;
using H=System.IntPtr;

namespace Reframe {
internal static partial class Checks {
    static void Extras(){
        Suite("game pointer model",GamePointerModel);
        var screen=new Rectangle(0,0,2560,1440);
        Check(!PointerState.Pinned(new Rectangle(100,100,640,480),screen)&&
            !PointerState.Pinned(screen,screen),"a confined menu is not hidden");
        Check(PointerState.Pinned(new Rectangle(500,300,1,1),screen),"one-pixel lock");
        var s=new PointerState();s.Step(true,false,false);s.Step(true,false,true);s.Step(true,false,true);
        Check(!s.Hidden,"manual override does not repeat");
        s.Step(false,false,false);s.Step(true,false,false);
        Check(s.Hidden,"auto visibility resumes after lock change");
        var c=Command.Parse(new[]{"--start","--target","game.exe","--profile","Тест 4:3","--silent"});
        Check(c.Silent&&c.Name=="Тест 4:3"&&c.Matches(new Target{Path=@"C:\Apps\Game.exe"}),"one-off named CLI override");
        Check(Command.Parse(new[]{"--start","--stop"})==null&&Command.Parse(new[]{"--target"})==null&&
            Command.Parse(new[]{"--stop","--target","one"})==null&&Command.Parse(new[]{"--profile","a\nb"})==null,"reject invalid CLI requests");
        var channel=Mailbox.Name+Guid.NewGuid();
        using(var server=new Mailbox(channel)){
            var work=Task.Run(()=>Mailbox.Send(channel,new[]{"--start","--profile","Тест 4:3"},false));
            var time=Stopwatch.StartNew();
            while(!work.IsCompleted&&time.ElapsedMilliseconds<3000){
                server.Poll(cmd=>(42,cmd.Name));Pump(20);
            }
            Check(work.IsCompleted&&work.Result.Item1==42&&work.Result.Item2=="Тест 4:3","local mailbox Unicode roundtrip");
        }
        var startup=new Startup(true);
        startup.Set(true,true);startup.Set(true,true);
        Check(startup.Read()==Startup.Line(true)&&startup.Read().EndsWith("\" --silent"),"quoted silent login command, idempotent (simulated)");
        startup.Set(true,false);Check(!startup.Read().Contains("--silent"),"normal login (simulated)");
        startup.Set(false,false);Check(startup.Read()==null,"remove login (simulated)");
        var log=new TraceLog{Enabled=true};
        for(int i=0;i<300;i++)log.Add("test "+i,false,i==299);
        Check(log.Read(false).Split('\n').Length==240&&log.Read(true).Split('\n').Length==1,"log capacity and error filter");
        Check(Layout.Fit(screen.Size,new Profile{X=1280,Y=960,Resize=true,Pixels=true})==new Size(1280,960),"literal dimensions");
        string dir=Path.Combine(Path.GetTempPath(),"Reframe-legacy-"+Guid.NewGuid());
        Directory.CreateDirectory(dir);
        var file=Path.Combine(dir,"profiles.xml");
        try{
            File.WriteAllText(file,"<Preferences><Items><Profile><Path>old.exe</Path><X>4</X><Y>3</Y><Resize>true</Resize><Auto>true</Auto></Profile></Items></Preferences>");
            var old=new Store(dir).Read();
            Check(old.Items.Single().Resize&&!old.Items[0].Pixels&&old.Items[0].Auto&&!old.Developer&&!old.Silent,"0.3.1 XML migration defaults");
            Check(!old.Items[0].ProjectCursor,"legacy profiles keep their input mode");
            Check(old.Items[0].UniformSpeed,"profiles without a speed flag default to automatic correction");
            old.Items[0].UniformSpeed=false;
            old.Items[0].ProjectCursor=true;
            string other=Path.Combine(dir,"test-save");
            try{
                var store=new Store(other);store.Write(old);
                Check(store.Read().Items.Single().ProjectCursor,"game cursor round-trips through XML");
                Check(!store.Read().Items.Single().UniformSpeed,"per-profile opt-out survives saving and reopening XML");
            }finally{
                if(Directory.Exists(other)){File.Delete(Path.Combine(other,"profiles.xml"));Directory.Delete(other);}
            }
        }finally{File.Delete(file);Directory.Delete(dir);}
    }
    static void ToolbarAfterFirstFrame(Target src,Rectangle monitor,Profile p,Size fit){
        var h=src.Handle;
        var before=Desktop.Frame(h);
        int style=Desktop.GetWindowLongW(h,-16);
        try{
            using(var late=new Session(src,p,monitor)){
                for(int i=0;i<25&&late.View==null;i++){Pump(45);late.Sync(true,monitor);}
                var v=late.View;
                Check(v!=null&&v.Visible&&v.CropRect.Size==fit,"target reached before the tool strip appears");
                if(!Desktop.PostMessageW(h,0x8053,H.Zero,H.Zero))throw new Exception("Cannot add toolbar");
                for(int n=0;n<35&&Viewport.Inner(src,Desktop.Client(h),true).Top!=40;n++)Pump(25);
                for(int i=0;i<25;i++){Pump(55);late.Sync(true,monitor);}
                Check(v!=null&&late.View==v&&v.Visible&&v.CropRect==new Rectangle(0,40,fit.Width,fit.Height),
                    "toolbar appearing after the first frame keeps the exact size and surface "+late.Measurement);
            }
        }finally{Desktop.PostMessageW(h,0x8054,H.Zero,H.Zero);Pump(180);}
        Check(Desktop.GetWindowLongW(h,-16)==style&&Desktop.Frame(h)==before,"restore after post-display toolbar");
    }
    static void Sizing(Target src,Rectangle monitor){
        H h=src.Handle;var before=Desktop.Frame(h);var style=Desktop.GetWindowLongW(h,-16);
        var fit=Layout.Fit(monitor.Size,new Profile{X=4,Y=3});
        var p=new Profile{X=fit.Width,Y=fit.Height,Resize=true,Pixels=true};
        using(var exact=new Session(src,p,monitor)){
            Pump(350);exact.Sync(true,monitor);Pump(250);exact.Sync(true,monitor);
            Check(exact.View?.CropRect.Size==fit,"framed window full physical height "+exact.Measurement);
            if(fit.Height==monitor.Height){
                using(var b=Sample(monitor)){
                    int count=0;
                    for(int i=0;i<30;i++)if(Pixel(b,b.Width/2,100+i,i%2==0?Color.White:Color.Black))count++;
                    Check(count>=28,"one pixel horizontal lines at Y x1 "+count+"/30");
                }
            }
            exact.Sync(false,monitor);Pump(75);exact.Sync(true,monitor);Pump(90);
            Check(exact.View?.Visible==true,"exact output restored after focus change");
        }
        Pump(200);Check(Desktop.GetWindowLongW(h,-16)==style&&Desktop.Frame(h)==before,"style and frame restored after exact");
        Desktop.PostMessageW(h,0x8053,H.Zero,H.Zero);
        for(int n=0;n<40&&Viewport.Inner(src,Desktop.Client(h),true).Top!=40;n++)Pump(25);
        Check(Viewport.Inner(src,Desktop.Client(h),true).Top==40,"fixture toolbar ready before resizing");
        try{
            var trace=new TraceLog{Enabled=true,Verbose=true};
            using(var panel=new Session(src,p,monitor,trace)){
                for(int n=0;n<18;n++){Pump(55);panel.Sync(true,monitor);}
                var box=panel.View?.CropRect;
                if(box?.Size!=fit)Log("Toolbar diagnostic "+panel.Measurement+" client="+Desktop.Client(h)+" frame="+Desktop.Frame(h)+" style="+Desktop.GetWindowLongW(h,-16).ToString("X")+"\n"+trace.Read(false));
                Check(box?.Y==40&&box?.Size==fit,"40px panel with exact content "+box);
                if(box!=null)Check(Layout.Map(Point.Empty,monitor.Size,box.Value).Y==40,"exact header mapped coordinates");
            }
        }finally{Desktop.PostMessageW(h,0x8054,H.Zero,H.Zero);Pump(180);}
        Check(Desktop.GetWindowLongW(h,-16)==style&&Desktop.Frame(h)==before,"restore after toolbar");
        using(var late=new Session(src,p,monitor)){
            Desktop.PostMessageW(h,0x8053,H.Zero,H.Zero);
            try{
                for(int n=0;n<35&&Viewport.Inner(src,Desktop.Client(h),true).Top!=40;n++)Pump(25);
                for(int n=0;n<18;n++){Pump(65);late.Sync(true,monitor);}
                Check(late.View?.CropRect==new Rectangle(0,40,fit.Width,fit.Height),"late toolbar preserves requested content "+late.Measurement);
            }finally{Desktop.PostMessageW(h,0x8054,H.Zero,H.Zero);Pump(180);}
        }
        Pump(180);
        Suite("toolbar on visible target",()=>ToolbarAfterFirstFrame(src,monitor,p,fit));
        Desktop.PostMessageW(h,0x8056,H.Zero,H.Zero);Pump(150);
        try{
            int warnings=0;
            using(var limited=new Session(src,p,monitor)){
                limited.Warning+=message=>warnings++;
                for(int i=0;i<16;i++){Pump(100);limited.Sync(true,monitor);}
                Check(limited.View?.Visible==true&&warnings==1&&limited.View.CropRect.Size!=fit,"limited app scales with exactly one warning "+limited.Measurement);
            }
        }finally{Desktop.PostMessageW(h,0x8057,H.Zero,H.Zero);Pump(200);}
        Check(Desktop.GetWindowLongW(h,-16)==style&&Desktop.Frame(h)==before,"restore after size refusal");
    }
    static void Switch(AppShell ui,string key,bool value){
        var c=ui.Get<CheckBox>(key);c.IsChecked=value;
        c.RaiseEvent(new System.Windows.RoutedEventArgs(CheckBox.ClickEvent));Pump(80);
    }
    static void DeveloperTests(AppShell ui,Target src){
        Check(ui.Get<CheckBox>("Developer").IsChecked==false&&!ui.Get<Button>("Tools").IsVisible,"developer mode off by default");
        Switch(ui,"Startup",true);Switch(ui,"Quiet",true);
        Check(ui.LoginLine==Startup.Line(true),"startup UI writes to test backend");
        Switch(ui,"Startup",false);Check(ui.LoginLine==null,"startup UI disable");
        Switch(ui,"Developer",true);Draw(ui.win,"options-enabled.png");Click(ui,"Tools");Pump(180);
        var tools=ui.tools;
        Check(tools!=null&&tools.IsVisible,"developer window opened");
        tools.Run();
        for(int i=0;i<100&&tools.Measuring;i++)Pump(65);
        Check(!tools.Measuring&&tools.Result.Contains("DWM")&&tools.Result.Contains("PrintWindow"),"benchmark ran "+tools.Result);
        Draw(tools,"developer.png");
        var profile=ui.Settings.Items.Single();
        profile.Match="late-game";
        ui.Execute(Command.Parse(new[]{"--resume"}));
        Desktop.SetForegroundWindow(src.Handle);Pump(2260);
        Check(ui.Active==null,"nonmatching foreground stays unscaled");
        Desktop.PostMessageW(src.Handle,0x8055,H.Zero,H.Zero);Pump(1130);
        Check(ui.Active?.View?.Visible==true,"auto recognizes title after 2 seconds");
        tools.Overlay(true);Pump(310);
        Check(tools.HudVisible&&Desktop.GetForegroundWindow()==src.Handle,"debug overlay does not activate");
        var text=tools.Report();
        Check(text.StartsWith("Reframe 1.0 RC6"),"diagnostics match the current release");
        Check(!text.Contains("late-game")&&!text.Contains(src.Path)&&!text.Contains("capture "),"report excludes titles, paths and pointer samples");
        ui.Execute(Command.Parse(new[]{"--stop"}));Pump(820);
        Check(ui.Active==null&&ui.IsPaused,"manual stop suppresses rematch");
        var result=ui.Execute(Command.Parse(new[]{"--profile","missing"}));
        Check(result.Item1==3,"unknown profile error");
        var duplicate=profile.Copy();ui.Settings.Items.Add(duplicate);
        Check(ui.Execute(Command.Parse(new[]{"--profile",profile.Label})).Item1==4,"ambiguous profile error");
        ui.Settings.Items.Remove(duplicate);
        var cliStart=ui.Execute(Command.Parse(new[]{"--start","--profile",profile.Label,"--target",src.Pid.ToString()}));
        Pump(520);
        if(ui.Active?.View!=null){
            var view=ui.Active.View;
            Desktop.PostMessageW(src.Handle,0x8058,H.Zero,H.Zero);Pump(160);
            Check(view.Observing&&view.HasShape(System.Windows.Forms.Cursors.Cross.Handle),"real source cursor shape mirrored on overlay");
            Desktop.PostMessageW(src.Handle,0x805A,H.Zero,H.Zero);Pump(180);
            Check(view.CursorReason=="source hidden"&&view.HasShape(H.Zero),"source hides overlay cursor independently of binding");
            Desktop.PostMessageW(src.Handle,0x8059,H.Zero,H.Zero);Pump(180);
            Check(view.CursorReason=="visible"&&view.HasShape(System.Windows.Forms.Cursors.Default.Handle),"source restores cursor shape without binding");
            Desktop.PostMessageW(src.Handle,0x805A,H.Zero,H.Zero);Pump(115);
            Desktop.PostMessageW(src.Handle,0x8052,H.Zero,H.Zero);Pump(225);
            Check(!view.Visible&&view.CursorReason=="idle"&&!view.Observing,"cursor observation released on focus loss");
            Desktop.PostMessageW(src.Handle,0x8059,H.Zero,H.Zero);Desktop.SetForegroundWindow(src.Handle);Pump(220);
            Check(view.Visible&&view.Observing&&view.CursorReason=="visible","cursor observation resumes after focus return");
        }
        Check(cliStart.Item1==0&&ui.Active?.View?.Visible==true&&ui.Active.Mode.Id==profile.Id,"explicit CLI profile started");
        Check(ui.Execute(Command.Parse(new[]{"--status"})).Item2.StartsWith("active "),"CLI active status");
        ui.Execute(Command.Parse(new[]{"--toggle"}));Pump(320);
        Check(ui.IsPaused&&ui.Active==null,"CLI toggle off");
        ui.Execute(Command.Parse(new[]{"--toggle"}));Pump(500);
        Check(ui.Active?.View?.Visible==true&&ui.Active.Mode.Id==profile.Id,"CLI toggle reuses last target");
        ui.Execute(Command.Parse(new[]{"--stop"}));Pump(260);
        Desktop.PostMessageW(src.Handle,0x8052,H.Zero,H.Zero);Pump(180);
        profile.Match="";
        tools.Run();Pump(75);
        Switch(ui,"Developer",false);
        Check(!tools.Measuring&&!tools.HudVisible&&ui.tools==null,"disable stops benchmark and HUD");
        Click(ui,"Home");Click(ui,"R1");ui.Get<ComboBox>("Sizing").SelectedIndex=2;Pump(100);
        var literal=ui.Edited;
        Check(literal.Pixels&&literal.Resize&&literal.X==Layout.Fit(System.Windows.Forms.Screen.PrimaryScreen.Bounds.Size,new Profile{X=4,Y=3}).Width,"literal size UI reads dimensions");
        Draw(ui.win,"exact.png");
    }
}
internal sealed partial class Surface {
    internal bool HasShape(H cursor){
        var info=new CursorInfo{size=System.Runtime.InteropServices.Marshal.SizeOf(typeof(CursorInfo))};
        return GetCursorInfo(ref info)&&(cursor==H.Zero?info.shape==H.Zero||info.flags==0:info.shape==cursor&&info.flags==1);
    }
}
internal sealed partial class AppShell {
    internal Profile Edited=>Read();
    internal string LoginLine=>startup.Read();
    internal Preferences Settings=>prefs;
}
}
