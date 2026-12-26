using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using F=System.Windows.Forms;
using D=System.Drawing;
using H=System.IntPtr;
using static Reframe.Lang;

namespace Reframe {
internal sealed class DeveloperPanel:Window {
    readonly Controller engine;
    readonly DispatcherTimer pulse=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(240)};
    readonly TextBlock info=new TextBlock(),result=new TextBlock();
    readonly TextBox journal=new TextBox();
    readonly CheckBox verbose,errors,overlay,outline;
    readonly Button run;
    DebugHud hud;
    Benchmark bench;
    string lastSummary="";
    internal string Result=>result.Text;
    internal bool Measuring=>bench!=null;
    internal DeveloperPanel(Window owner,Controller controller){
        Owner=owner;engine=controller;
        Title=T("Reframe   /   Для разработчиков","Reframe   /   Developer tools");
        Background=owner.Background;Foreground=owner.Foreground;FontSize=14;FontFamily=owner.FontFamily;
        Icon=owner.Icon;Resources.MergedDictionaries.Add(owner.Resources);
        Width=730;Height=Math.Min(SystemParameters.WorkArea.Height-16,650);MinWidth=620;MinHeight=480;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        SourceInitialized+=(s,e)=>Desktop.Dark(new WindowInteropHelper(this).Handle);
        var box=new DockPanel{Margin=new Thickness(22)};
        Content=box;
        void Add(FrameworkElement e,Dock dock=Dock.Top){DockPanel.SetDock(e,dock);box.Children.Add(e);}
        void Heading(string title){
            Add(new TextBlock{Text=title,Foreground=(Brush)FindResource("Accent"),FontSize=17,FontWeight=FontWeights.SemiBold});
        }
        CheckBox Flag(Panel row,string title,bool value=false){
            var c=new CheckBox{Content=title+"   ",IsChecked=value,Margin=new Thickness(0,0,24,0)};
            row.Children.Add(c);return c;
        }
        Button ButtonIn(Panel row,string title,Action onClick){
            var b=new Button{Content=title,Height=34,Padding=new Thickness(14,0,14,0)};
            b.Click+=(s,e)=>{try{onClick();}catch(Exception ex){engine.Log.Add("HRESULT 0x"+ex.HResult.ToString("X8"),false,true);result.Text=T("Операция недоступна","Operation unavailable");}};
            row.Children.Add(b);return b;
        }
        Heading(T("Текущий сеанс","Current session"));
        info.FontFamily=new FontFamily("Consolas");info.LineHeight=21;info.TextWrapping=TextWrapping.Wrap;
        info.Margin=new Thickness(0,8,0,0);info.MinHeight=88;Add(info);
        var display=new WrapPanel{Margin=new Thickness(0,0,0,16)};Add(display);
        overlay=Flag(display,T("Показатели поверх игры","Live overlay"));
        outline=Flag(display,T("Выделить область кадра","Outline captured area"));
        Heading(T("Сравнение вывода","Output comparison"));
        var actions=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,10,0,4)};Add(actions);
        run=ButtonIn(actions,T("Запустить замер","Run benchmark"),Run);
        result.VerticalAlignment=VerticalAlignment.Center;result.Margin=new Thickness(12,0,0,0);
        result.Text=T("Два метода · одна сцена · 640 × 480","Two methods · one scene · 640 × 480");
        actions.Children.Add(result);
        Add(new TextBlock{Text=T("Медиана времени вывода с ожиданием DWM. FPS игры и задержка ввода не измеряются.","Median output time including DWM sync. Game FPS and input latency are excluded."),
            Foreground=(Brush)FindResource("Mute"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,2,0,18)});
        Heading(T("Журнал в памяти","In-memory log"));
        var filters=new WrapPanel{Margin=new Thickness(0,5,0,8)};Add(filters);
        verbose=Flag(filters,T("Подробный","Verbose"),engine.Log.Verbose);
        verbose.Click+=(s,e)=>engine.Log.Verbose=verbose.IsChecked==true;
        errors=Flag(filters,T("Только ошибки","Errors only"));
        var footer=new DockPanel{Margin=new Thickness(0,12,0,0)};Add(footer,Dock.Bottom);
        var report=ButtonIn(footer,T("Просмотреть отчёт  ↗","Preview report  ↗"),Preview);
        DockPanel.SetDock(report,Dock.Right);
        footer.Children.Add(new TextBlock{Text=T("До 240 строк. Автоотправки нет.","240 entries max. No automatic uploads."),VerticalAlignment=VerticalAlignment.Center,Foreground=(Brush)FindResource("Mute")});
        journal.Style=null;journal.IsReadOnly=true;journal.Background=Background;journal.Foreground=Foreground;
        journal.BorderBrush=(Brush)FindResource("Panel");journal.Padding=new Thickness(8);
        journal.FontFamily=new FontFamily("Consolas");journal.FontSize=13;journal.TextWrapping=TextWrapping.Wrap;
        journal.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;box.Children.Add(journal);
        Closed+=(s,e)=>{pulse.Stop();StopBench();hud?.Dispose();hud=null;};
        pulse.Tick+=(s,e)=>Refresh();Refresh();pulse.Start();
    }
    internal void Run(){
        if(bench!=null){StopBench();result.Text=T("Остановлено","Stopped");return;}
        if(engine.Current!=null){result.Text=T("Останови растяг перед замером","Stop scaling first");return;}
        engine.SuppressAuto=true;
        try{
            bench=new Benchmark();
            run.Content=T("Остановить","Stop");
            result.Text=T("Измеряем…","Measuring…");
            bench.Begin(text=>{result.Text=text;StopBench();});
        }catch{StopBench();throw;}
    }
    void StopBench(){
        if(bench==null)return;
        bench.Dispose();bench=null;engine.SuppressAuto=false;
        run.Content=T("Запустить замер","Run benchmark");
    }
    internal void Overlay(bool show){overlay.IsChecked=outline.IsChecked=show;Refresh();}
    internal bool HudVisible=>hud?.Visible==true;
    void Refresh(){
        var s=engine.Current;
        var v=s?.View;
        lastSummary=T("Автопрофиль  ","Auto profile  ")+engine.RuleInfo;
        string coords="";
        if(v!=null&&!v.IsDisposed&&s.Source.Alive){
            var client=Desktop.Client(s.Source.Handle);
            var crop=v.CropRect;
            lastSummary+="\n"+(Projection.Software(s.Mode)?"PrintWindow":"DWM")+" · "+Layout.Dim(client)+" px · "+
                Viewport.GetDpiForWindow(s.Source.Handle)+" DPI · "+crop.X+","+crop.Y+" → "+crop.Right+","+crop.Bottom;
            lastSummary+="\n"+Layout.Dim(crop.Size)+" → "+Layout.Dim(v.Output.Size)+" · X ×"+
                ((double)v.Output.Width/crop.Width).ToString("0.000")+" · Y ×"+((double)v.Output.Height/crop.Height).ToString("0.000");
            if(s.Mode.ProjectCursor)lastSummary+="\n"+v.SpeedSummary;
            if(v.Visible&&Desktop.GetForegroundWindow()==s.Source.Handle)coords="\n"+v.InspectCursor();
            if(v.Visible&&(overlay.IsChecked==true||outline.IsChecked==true)&&coords!=""){
                if(hud==null)hud=new DebugHud();
                hud.Present(v.Bounds,overlay.IsChecked==true?lastSummary+coords:"",outline.IsChecked==true,client,crop);
            }else hud?.Hide();
        }else{hud?.Hide();lastSummary+="\n"+T("Нет активного вывода","No active output");}
        info.Text=lastSummary+coords;
        string text=engine.Log.Read(errors.IsChecked==true);
        if(text!=journal.Text){journal.Text=text;journal.ScrollToEnd();}
    }
    // Only preformatted numerical geometry and fixed event labels. No titles, paths, or cursor samples.
    internal string Report()=>"Reframe 1.0 RC6\n"+lastSummary+"\n"+result.Text+"\n"+engine.Log.Read(errors.IsChecked==true);
    void Preview(){
        string snapshot=Report();
        var dialog=new Window{Owner=this,Title=T("Предпросмотр отчёта","Preview report"),Width=650,Height=480,
            WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=Background,Foreground=Foreground};
        dialog.Resources.MergedDictionaries.Add(Owner.Resources);
        var box=new DockPanel{Margin=new Thickness(16)};dialog.Content=box;
        var save= new Button{Content=T("Сохранить как TXT","Save as TXT"),Margin=new Thickness(0,10,0,0)};
        DockPanel.SetDock(save,Dock.Bottom);box.Children.Add(save);
        box.Children.Add(new TextBox{Style=null,Background=Background,Foreground=Foreground,Text=snapshot,IsReadOnly=true,
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto,TextWrapping=TextWrapping.Wrap,FontFamily=new FontFamily("Consolas")});
        save.Click+=(s,e)=>{
            var dlg=new Microsoft.Win32.SaveFileDialog{FileName="Reframe-report.txt",Filter="TXT|*.txt"};
            if(dlg.ShowDialog(dialog)!=true)return;
            try{File.WriteAllText(dlg.FileName,snapshot,System.Text.Encoding.UTF8);dialog.Close();}
            catch(Exception ex){MessageBox.Show(dialog,ex.Message,"Reframe");}
        };
        dialog.ShowDialog();
    }
}
internal sealed class DebugHud:F.Form {
    string text;
    bool outline;
    D.Rectangle highlight;
    internal DebugHud(){
        FormBorderStyle=F.FormBorderStyle.None;ShowInTaskbar=false;StartPosition=F.FormStartPosition.Manual;
        BackColor=TransparencyKey=D.Color.Magenta;DoubleBuffered=true;
    }
    protected override bool ShowWithoutActivation=>true;
    protected override F.CreateParams CreateParams {
        get{var cp=base.CreateParams;cp.ExStyle|=0x080800A0;return cp;}
    }
    internal void Present(D.Rectangle screen,string message,bool frame,D.Size client,D.Rectangle crop){
        text=message;outline=frame;
        double k=Math.Min(145.0/client.Width,78.0/client.Height);
        highlight=new D.Rectangle(28+(int)(k*crop.X),34+(int)(k*crop.Y),(int)(k*crop.Width),(int)(k*crop.Height));
        if(Bounds!=screen)Bounds=screen;
        if(!Visible){Show();Desktop.SetWindowPos(Handle,(H)(-1),screen.X,screen.Y,screen.Width,screen.Height,0x10);}
        Invalidate();
    }
    protected override void OnPaint(F.PaintEventArgs e){
        var g=e.Graphics;
        if(outline){
            using(var p=new D.Pen(D.Color.Coral,3)){
                g.DrawRectangle(p,1,1,ClientSize.Width-3,ClientSize.Height-3);
                g.FillRectangle(D.Brushes.Black,16,18,174,110);
                g.DrawRectangle(p,highlight);
            }
        }
        if(!string.IsNullOrEmpty(text)){
            int x=outline?190:16;
            using(var font=new D.Font("Consolas",11)){
                var size=g.MeasureString(text,font);
                g.FillRectangle(D.Brushes.Black,x,18,size.Width+24,size.Height+22);
                g.DrawString(text,font,D.Brushes.White,x+12,29);
            }
        }
    }
}
}
