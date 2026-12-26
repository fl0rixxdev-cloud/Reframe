using System;
using System.Linq;
using System.Drawing;
using System.Diagnostics;
using System.Windows.Controls;
using System.Windows.Interop;
using H=System.IntPtr;
using W=System.Windows;

namespace Reframe {
internal static partial class Checks {
    static void WheelRouting(Target src,Rectangle r){
        Check(Desktop.GetForegroundWindow()==src.Handle,"wheel source in foreground before dispatch");
        var widget=new Target{Handle=src.Handle,Pid=src.Pid,Path=src.Path,Class="Chrome_WidgetWin_1",Title=src.Title};
        using(var session=new Session(widget,new Profile(),r)){
            session.Sync(true,r);Pump(220);
            var view=session.View;
            using(var b=Sample(r))Check(Pixel(b,r.Width/2,r.Height/2,Color.Lime)&&Pixel(b,8,r.Height/2,Color.Red),"widget layered DWM output");
            var pt=new Point(r.Width/2,r.Height/2);
            var mapped=Projection.Map(pt,view.Output,view.CropRect);
            var screen=mapped;
            Desktop.MapWindowPoints(src.Handle,H.Zero,ref screen,1);
            int style=Desktop.GetWindowLongW(view.Handle,-20);
            Check(Desktop.WindowFromPoint(screen)==view.Handle,"mapped point initially covered by widget overlay");
            foreach(int msg in new[]{522,526}){
                int delta=msg==522?-120:60;
                var mouse=view.PointToScreen(pt);
                Desktop.PostMessageW(view.Handle,msg,(H)((delta<<16)|4),(H)((mouse.Y<<16)|(mouse.X&65535)));
                Pump(100);
                string title=Desktop.Title(src.Handle);
                Check(title=="Wheel "+msg+" "+delta+" 4 "+mapped.X+" "+mapped.Y+" True","widget wheel cross-process screen hit, modifier and delta: "+title);
                Check(Desktop.GetWindowLongW(view.Handle,-20)==style&&Desktop.WindowFromPoint(screen)==view.Handle,"overlay captures input again after "+msg);
            }
            Check(!view.Forward(522,(H)(120<<16),new Point(-1,-1)),"ignore wheel outside the destination");
        }
    }
    static void PanelRegressions(AppShell ui,Target src,string temp){
        var w=ui.win;
        H hwnd=new WindowInteropHelper(w).Handle;
        var combo=ui.Get<ComboBox>("Targets");
        int Hit(W.FrameworkElement child,double fraction=.5){
            var pt=child.PointToScreen(new W.Point(child.ActualWidth*fraction,child.ActualHeight/2));
            if(Desktop.SendMessageTimeoutW(hwnd,0x84,H.Zero,(H)(((int)pt.Y<<16)|((int)pt.X&65535)),3,100,out var code)==H.Zero)return -1;
            return code.ToInt32();
        }
        var width=w.Width;var height=w.Height;
        foreach(var size in new[]{new Size(710,492),new Size(890,850),new Size(1250,510)}){
            w.Width=size.Width;w.Height=size.Height;Pump(120);
            var bar=ui.Get<Border>("Bar");
            var p=bar.TranslatePoint(new W.Point(),w);
            Check(p.Y<3&&p.X<3&&Hit(bar,.06)==2&&Hit(bar,.77)==2,"native drag caption after resize "+size+" hit "+Hit(bar,.06)+"/"+Hit(bar,.77));
            Check(new[]{"Home","Library","Options","Mini","Min","Exit","Refresh"}.All(id=>Hit(ui.Get<Button>(id))==1),"interactive controls remain client area "+size);
            var frame=ui.Get<Button>("Frame");var main=ui.Get<Grid>("Main");
            Check(frame.TranslatePoint(new W.Point(0,frame.ActualHeight),main).Y<=main.ActualHeight+1&&ui.Get<Border>("LiveArea").ActualHeight>100,"crop button and preview fit "+size);
        }
        w.Width=width;w.Height=height;Pump(120);
        Check(ui.HasTray&&ui.Get<CheckBox>("CloseToTray").IsChecked==true,"default close to tray with menu and icon");
        Switch(ui,"CloseToTray",false);
        Check(!new Store(temp).Read().CloseToTray,"close setting persisted");
        Switch(ui,"CloseToTray",true);
        Click(ui,"Exit");Pump(70);
        Check(!w.IsVisible&&ui.HasTray,"X hides and keeps one tray menu");
        ui.OpenTrayPanel();Pump(120);
        Check(w.IsVisible,"tray open restores full panel");
        Click(ui,"Options");Pump(80);
        var help=ui.Get<ScrollViewer>("HelpScroll");
        foreach(var size in new[]{new Size(710,492),new Size(1120,945),new Size(1250,510)}){
            w.Width=size.Width;w.Height=size.Height;Pump(120);
            var area=(DockPanel)help.Parent;
            double bottom=help.TranslatePoint(new W.Point(0,help.ActualHeight),area).Y;
            Check(help.ViewportHeight>0&&Math.Abs(bottom-area.ActualHeight)<=1,"help fits available height "+size);
            help.ScrollToEnd();Pump(70);
            Check(Math.Abs(help.VerticalOffset-help.ScrollableHeight)<=1,"last help line reachable "+size);
        }
        w.Width=width;w.Height=height;Pump(120);help.ScrollToTop();Pump(70);
        help.PageDown();Pump(100);
        Check(help.VerticalOffset>0&&help.ScrollableHeight>0,"dark help scrollbar pages");
        Check(new[]{"CloseToTray","Tray","Live","Notices","Portable","Quiet","Startup","Developer","ContentOnly","Auto"}.All(id=>ui.Get<CheckBox>(id).ToolTip is string hint&&hint.Length>25),"setting explanations");
        Click(ui,"Home");
        using(var other=Process.Start(System.Reflection.Assembly.GetExecutingAssembly().Location,"--fixture")){
            try{
                Target t=null;
                for(int i=0;t==null&&i<50;i++){Pump(50);t=Desktop.Windows().Find(x=>x.Pid==other.Id);}
                if(t==null)throw new Exception("No second fixture");
                Desktop.PostMessageW(t.Handle,0x805D,H.Zero,H.Zero);Pump(100);
                Check(Desktop.Inspect(t.Handle)?.Title==t.ProcessName,"untitled application uses executable name");
                Desktop.PostMessageW(t.Handle,0x805B,H.Zero,H.Zero);Pump(100);
                Desktop.ShowWindowAsync(t.Handle,6);Pump(150);
                Check(Desktop.IsIconic(t.Handle)&&Desktop.Windows().Any(x=>x.Handle==t.Handle),"minimized tool remains discoverable");
                Click(ui,"Refresh");
                combo.SelectedItem=combo.Items.OfType<Target>().First(x=>x.Handle==t.Handle);
                Check(ui.Get<TextBlock>("InSize").Text=="—"&&!ui.Get<Button>("Frame").IsEnabled,"minimized window hides placeholder dimensions");
                Desktop.ShowWindowAsync(t.Handle,9);Pump(520);
                Check(ui.Get<TextBlock>("InSize").Text!="—"&&ui.Get<Button>("Frame").IsEnabled,"source dimensions recover after restore");
                combo.SelectedItem=combo.Items.OfType<Target>().First(x=>x.Handle==src.Handle);
                ui.Get<TextBox>("C0").Text="7";
                Click(ui,"Refresh");
                Check(combo.Items.OfType<Target>().Any(x=>x.Pid==other.Id&&x.Title=="Reframe.Second")&&ui.Get<TextBlock>("Status").Text.Contains("обновлён"),"refresh sees new titled tool window and reports result");
                Check(ui.Selected?.Handle==src.Handle&&ui.Edited.Left==7,"refresh preserves identity and unsaved edit");
                FocusPanel(w,hwnd,src,t);
                Click(ui,"Mini");
                ui.QuickList.SelectedItem=ui.QuickList.Items.OfType<Target>().First(x=>x.Pid==other.Id);
                Check(ui.Selected?.Pid==other.Id&&ui.QuickText.Contains("Reframe.Second"),"mini selection has independent context");
                Suite("mini shortcuts",()=>MiniShortcuts(ui,hwnd,t));
                Desktop.PostMessageW(t.Handle,0x805C,H.Zero,H.Zero);Pump(90);
                ui.QuickButton(1);Pump(80);
                Check(ui.QuickText.Contains("Reframe.Renamed")&&ui.Selected?.Title=="Reframe.Renamed","mini refresh updates changed title");
                other.CloseMainWindow();
                if(!other.WaitForExit(1200)){Desktop.PostMessageW(t.Handle,16,H.Zero,H.Zero);other.WaitForExit(1000);}
                Pump(560);
                Check(ui.Selected==null&&ui.QuickList.SelectedItem==null&&!ui.QuickText.Contains("Reframe.Renamed"),"closed mini target clears both selections");
                ui.QuickList.SelectedItem=ui.QuickList.Items.OfType<Target>().First(x=>x.Handle==src.Handle);
                ui.QuickButton(2);Pump(130);
                Check(w.IsVisible&&ui.Selected?.Handle==src.Handle&&ui.QuickList==null,"expand retains selection");
            }finally{
                if(!other.HasExited){other.CloseMainWindow();if(!other.WaitForExit(1000))other.Kill();}
            }
        }
        w.Activate();Pump(100);
    }
}
internal sealed partial class AppShell {
    internal bool HasTray=>tray?.Visible==true&&tray.Icon!=null&&tray.ContextMenuStrip.Items.Count>=5;
    internal void ExitTray()=>tray.ContextMenuStrip.Items[tray.ContextMenuStrip.Items.Count-1].PerformClick();
    internal void OpenTrayPanel()=>tray.ContextMenuStrip.Items[0].PerformClick();
    internal ComboBox QuickList=>quickWindows;
    internal string QuickText=>quickStatus.Text;
    internal W.Window QuickWindow=>mini;
    internal void QuickButton(int index){
        var row=(System.Windows.Controls.Primitives.UniformGrid)((StackPanel)mini.Content).Children[2];
        ((Button)row.Children[index]).RaiseEvent(new W.RoutedEventArgs(Button.ClickEvent));
    }
}
}
