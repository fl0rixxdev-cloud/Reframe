using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
namespace Reframe {
internal static partial class Checks {
    static void Draw(Window w,string file){
        w.UpdateLayout();
        var img=new RenderTargetBitmap((int)w.ActualWidth,(int)w.ActualHeight,96,96,PixelFormats.Pbgra32);
        img.Render(w);
        var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(img));
        using(var f=File.Create(file))enc.Save(f);
    }
    static void Click(AppShell shell,string id){
        var btn=shell.Get<Button>(id);
        var peer=new ButtonAutomationPeer(btn);
        ((IInvokeProvider)peer.GetPattern(PatternInterface.Invoke)).Invoke();
        shell.win.Dispatcher.Invoke(()=>{},DispatcherPriority.ApplicationIdle);
        shell.win.UpdateLayout();
    }
    public static int Preview(){
        var app=new Application();
        var shell=new AppShell(true);Window w=shell.win;
        w.Show();w.Dispatcher.Invoke(()=>{},DispatcherPriority.ApplicationIdle);w.UpdateLayout();
        Draw(w,"Reframe.png");
        Click(shell,"R4");Click(shell,"Options");Draw(w,"settings.png");
        shell.Get<ComboBox>("Language").SelectedIndex=1;
        Click(shell,"Library");Draw(w,"profiles.png");
        Click(shell,"Options");Draw(w,"settings-en.png");
        Click(shell,"Home");
        // Only use the bundled test scene for documentation. A preview must
        // never enumerate, photograph or name an actual user's applications.
        using(var scene=new Demo()){
            scene.Show();Desktop.ShowWindowAsync(scene.Handle,5);Pump(140);
            var example=Desktop.Inspect(scene.Handle,true);
            if(example==null)throw new InvalidOperationException("Demo window unavailable");
            example.Icon=w.Icon;
            var live=shell.Get<CheckBox>("Live");
            live.IsChecked=false;live.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            void SelectScene(){
                var list=shell.Get<ComboBox>("Targets");
                list.ItemsSource=new[]{example};
                list.SelectedItem=example;
                Click(shell,"R1");
                shell.Get<ComboBox>("MouseMode").SelectedIndex=2;
            }
            SelectScene();
            w.Dispatcher.Invoke(()=>{},DispatcherPriority.ApplicationIdle);
            Draw(w,"english.png");
            Click(shell,"Mini");
            SelectScene();
            var quick=shell.QuickWindow;
            quick.Dispatcher.Invoke(()=>{},DispatcherPriority.ApplicationIdle);
            Draw(quick,"mini-en.png");
            shell.QuickButton(2);
        }
        w.Close();return 0;
    }
}
}
