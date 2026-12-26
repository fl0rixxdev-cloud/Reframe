using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using H=System.IntPtr;

namespace Reframe {
internal static partial class Checks {
    static void FocusPanel(Window w,H hwnd,Target first,Target second){
        // UI Automation invokes buttons without a physical click. Model a
        // user opening Mini from the foreground panel, not from the fixture.
        var fg=Desktop.GetForegroundWindow();
        if(fg==first.Handle||fg==second.Handle)Desktop.PostMessageW(fg,0x8052,H.Zero,H.Zero);
        else if(fg!=hwnd)w.Activate();
        for(int n=0;n<25&&Desktop.GetForegroundWindow()!=hwnd;n++)Pump(30);
        if(Desktop.GetForegroundWindow()!=hwnd)throw new Exception("Cannot focus the full panel before switching to Mini");
    }
    static void MiniShortcuts(AppShell ui,H hwnd,Target selected){
        Window w=ui.QuickWindow;
        var mini=new WindowInteropHelper(w).Handle;
        try{
            for(int n=0;n<20&&Desktop.GetForegroundWindow()!=mini;n++)Pump(30);
            bool active=Desktop.GetForegroundWindow()==mini;
            if(!active)throw new Exception("Mini window did not receive focus before testing its shortcut");
            if(Desktop.SendMessageTimeoutW(hwnd,786,(H)71,H.Zero,3,500,out _)==H.Zero)
                throw new Exception("Mini hotkey was not delivered");
            for(int i=0;i<30&&ui.Active?.View?.Visible!=true;i++)Pump(45);
            bool scaled=active&&ui.Active?.Source.Handle==selected.Handle&&ui.Active.View?.Visible==true&&
                ui.QuickWindow==w&&!ui.win.IsVisible;
            if(!scaled)Log("Mini toggle diagnostic: foreground before="+active+", target owns focus="+
                (Desktop.GetForegroundWindow()==selected.Handle)+", correct source="+(ui.Active?.Source.Handle==selected.Handle)+
                ", panel expanded="+ui.win.IsVisible+", state="+ui.Execute(Command.Parse(new[]{"--status"})).Item2);
            Check(scaled,"global toggle scales the mini selection without expanding the panel");
            w.Activate();Pump(120);
            var key=new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(w),Environment.TickCount,Key.Escape){
                RoutedEvent=Keyboard.PreviewKeyDownEvent
            };
            w.RaiseEvent(key);Pump(80);
            Check(key.Handled&&ui.Active==null&&ui.QuickWindow==w&&ui.Selected?.Handle==selected.Handle,
                "mini local stop key keeps the selected window");
        }finally{
            ui.Execute(Command.Parse(new[]{"--stop"}));
            ui.Execute(Command.Parse(new[]{"--resume"}));
        }
    }
    static void SpeedEditor(AppShell ui){
        void Edit(bool value,bool apply){
            Exception problem=null;
            bool invoked=false;
            ui.win.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>{
                Window w=null;
                try{
                    w=ui.win.OwnedWindows.OfType<Window>().Single(x=>x.IsVisible);
                    var panel=(DockPanel)w.Content;
                    var buttons=panel.Children.OfType<StackPanel>().Single();
                    var controls=(StackPanel)panel.Children.OfType<ScrollViewer>().Single().Content;
                    var toggle=controls.Children.OfType<CheckBox>().Single(x=>AutomationProperties.GetAutomationId(x)=="UniformSpeed");
                    if(!toggle.IsVisible||toggle.IsChecked!=ui.Edited.UniformSpeed||string.IsNullOrEmpty(toggle.ToolTip as string))
                        throw new Exception("Missing game cursor setting or incorrect starting value");
                    toggle.IsChecked=value;
                    toggle.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
                    ((Button)buttons.Children[apply?1:0]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    invoked=true;
                }catch(Exception ex){problem=ex;}
                finally{if(w?.IsVisible==true)w.Close();}
            }));
            ui.Get<Button>("Tune").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(problem!=null)throw new Exception("Cannot edit uniform mouse speed",problem);
            if(!invoked)throw new Exception("Speed dialog did not open");
        }
        Edit(false,false);
        Check(ui.Edited.ProjectCursor&&ui.Edited.UniformSpeed,"cancel keeps the original speed checkbox");
        Edit(false,true);
        Check(ui.Edited.ProjectCursor&&!ui.Edited.UniformSpeed,"applying speed opt-out updates the selected profile draft");
        Edit(true,true);
        Check(ui.Edited.ProjectCursor&&ui.Edited.UniformSpeed,"reopening the editor reads the draft and can re-enable correction");
    }
}
}
