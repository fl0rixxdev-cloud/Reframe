using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Controls;
using System.Windows.Threading;
using F=System.Windows.Forms;
using D=System.Drawing;
using H=System.IntPtr;
using static Reframe.Lang;

namespace Reframe {
internal sealed partial class AppShell {
    Profile draft=new Profile();
    Window mini;
    ComboBox quickWindows;
    Button quickAction;
    TextBlock quickStatus;
    Toast toast;
    bool picking;
    readonly Dictionary<string,ImageSource> icons=new Dictionary<string,ImageSource>(StringComparer.OrdinalIgnoreCase);
    void SetupWorkspace(){
        Wire("Mini",Compact);
        var recent=new ContextMenu();
        Btn("Recent").Click+=(s,e)=>{
            recent.Items.Clear();
            RefreshList();
            var open=Combo("Targets").Items.OfType<Target>().ToList();
            foreach(string path in prefs.Recent){
                var matches=open.Where(t=>string.Equals(path,t.Path,StringComparison.OrdinalIgnoreCase)).ToList();
                if(matches.Count==0)recent.Items.Add(new MenuItem{Header=Path.GetFileNameWithoutExtension(path),IsEnabled=false});
                foreach(var t in matches){
                    var item=new MenuItem{Header=t.ProcessName+"  ·  "+t.Title.Substring(0,Math.Min(60,t.Title.Length)),
                        Icon=new Image{Source=t.Icon,Width=18,Height=18}};
                    item.Click+=(a,b)=>Combo("Targets").SelectedItem=t;
                    recent.Items.Add(item);
                }
            }
            if(prefs.Recent.Count>0)recent.Items.Add(new Separator());
            var clear=new MenuItem{Header=prefs.Recent.Count>0?T("Очистить историю","Clear history"):T("История пуста","No recent windows"),IsEnabled=prefs.Recent.Count>0};
            clear.Click+=(a,b)=>Guard(()=>{prefs.Recent.Clear();Write();RefreshList();});
            recent.Items.Add(clear);recent.PlacementTarget=Btn("Recent");recent.IsOpen=true;
        };
        Wire("Tune",Tune);
        Wire("Frame",EditFrame);
        Wire("Import",Import);
        Wire("Export",()=>Export(prefs.Items));
        Wire("Bindings",Bindings);
        Wire("ApplyNow",ApplyNow);
        var picker=Btn("Pick");
        picker.PreviewMouseLeftButtonDown+=(s,e)=>{
            picking=picker.CaptureMouse();
            if(picking){Mouse.OverrideCursor=Cursors.Cross;e.Handled=true;}
        };
        picker.LostMouseCapture+=(s,e)=>{if(picking){picking=false;Mouse.OverrideCursor=null;}};
        picker.PreviewMouseLeftButtonUp+=(s,e)=>{
            if(!picking)return;
            var point=F.Cursor.Position;
            picker.ReleaseMouseCapture();Mouse.OverrideCursor=null;picking=false;e.Handled=true;
            Guard(()=>{
                var hit=Desktop.GetAncestor(Desktop.WindowFromPoint(point),2);
                RefreshList();
                var found=Combo("Targets").Items.OfType<Target>().FirstOrDefault(t=>t.Handle==hit);
                if(found!=null)Combo("Targets").SelectedItem=found;
                else Status(T("Перетащи прицел на обычное окно приложения.","Drag the crosshair onto an application window."),true);
            });
        };
        Toggle("Portable").IsChecked=Program.Data==Program.Portable;
        Toggle("Portable").Click+=(s,e)=>Guard(ChangeStorage);
        Toggle("Live").IsChecked=prefs.Live;
        Toggle("Live").Click+=(s,e)=>Guard(()=>{prefs.Live=Toggle("Live").IsChecked==true;live=prefs.Live&&Selected!=null;Write();});
        Toggle("Notices").IsChecked=prefs.Notices;
        Toggle("Notices").Click+=(s,e)=>Guard(()=>{prefs.Notices=Toggle("Notices").IsChecked==true;if(!prefs.Notices)toast?.Hide();Write();});
    }
    void OnReady(){
        engine.UseProfile=p=>Guard(()=>RunProfile(p));
        engine.CycleProfile=()=>Guard(NextProfile);
        engine.Started+=t=>{
            if(preview||Program.Testing||string.Equals(t.Path,F.Application.ExecutablePath,StringComparison.OrdinalIgnoreCase))return;
            if(string.Equals(prefs.Recent.FirstOrDefault(),t.Path,StringComparison.OrdinalIgnoreCase))return;
            prefs.Recent.RemoveAll(item=>string.Equals(item,t.Path,StringComparison.OrdinalIgnoreCase));
            prefs.Recent.Insert(0,t.Path);
            if(prefs.Recent.Count>8)prefs.Recent.RemoveRange(8,prefs.Recent.Count-8);
            try{Write();}catch{engine.Log.Add("recent apps write failed",false,true);}
        };
    }
    void OnChange(string text,bool error){
        if(quickStatus!=null)QuickContext(error?text:null);
        var v=engine.Current?.View;
        if(v?.Visible!=true)toast?.Hide();
        else if(prefs.Notices&&!Program.Testing&&Desktop.GetForegroundWindow()==engine.Current.Source.Handle){
            if(toast==null)toast=new Toast();
            toast.Notify(text,v.Bounds);
        }
    }
    void PrepareTargets(List<Target> items){
        if(icons.Count>120)icons.Clear();
        foreach(var t in items){
            if(!icons.TryGetValue(t.Path,out var img)){
                try{
                    using(var icon=D.Icon.ExtractAssociatedIcon(t.Path)){
                        if(icon!=null){
                            img=Imaging.CreateBitmapSourceFromHIcon(icon.Handle,Int32Rect.Empty,System.Windows.Media.Imaging.BitmapSizeOptions.FromWidthAndHeight(22,22));
                            img.Freeze();
                        }
                    }
                }catch{}
                icons[t.Path]=img;
            }
            t.Icon=img;
        }
        int Rank(Target t){int index=prefs.Recent.FindIndex(path=>string.Equals(t.Path,path,StringComparison.OrdinalIgnoreCase));return index<0?99:index;}
        var ordered=items.OrderBy(Rank).ToList();items.Clear();items.AddRange(ordered);
    }
    void ChangeStorage(){
        bool portable=Toggle("Portable").IsChecked==true;
        try{
            if(preview||Program.Testing)return;
            if(engine.Current!=null||engine.Pending!=null)
                throw new InvalidOperationException(T("Сначала останови растяг.","Stop scaling first."));
            string dir=portable?Program.Portable:Program.Standard;
            var next=new Store(dir);
            if((File.Exists(Path.Combine(dir,"profiles.xml"))||File.Exists(Path.Combine(dir,"profiles.xml.bak")))&&MessageBox.Show(win,
                T("Скопировать текущие настройки в выбранную папку? Предыдущий файл останется в этой папке.",
                  "Copy current settings to this location? The previous file will be kept in that folder."),
                "Reframe",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
            next.Write(prefs);
            if(portable)File.WriteAllText(Program.Marker,"Reframe");else File.Delete(Program.Marker);
            Program.Data=dir;store=next;Status(T("Папка профилей изменена","Storage location updated"));
        }finally{Toggle("Portable").IsChecked=Program.Data==Program.Portable;}
    }
    void ApplyNow(){
        if(Selected==null)return;
        var p=Read();live=false;DropMirror();
        if(engine.Current?.Source.Handle==Selected.Handle)engine.Start(Selected,p,true,true);
        else engine.Request(Selected,p);
    }
    void RunProfile(Profile p){
        var source=engine.Current?.Source;
        if(source!=null&&source.Alive)source=Desktop.Inspect(source.Handle);
        var active=Desktop.Inspect(Desktop.GetForegroundWindow());
        Target t=p.Matches(active)?active:p.Matches(source)?source:null;
        if(t==null){
            var open=Desktop.Windows().Where(x=>p.Matches(x)).ToList();
            if(open.Count!=1){
                Show();Page(1);ShowProfiles(p.Id);
                Status(open.Count>1?T("Уточни окно фильтром заголовка.","Refine the title filter."):T("Подходящее окно не открыто.","Open a matching window."),true);
                return;
            }
            t=open[0];
        }
        if(win.IsLoaded){
            RefreshList();
            Combo("Targets").SelectedItem=Combo("Targets").Items.OfType<Target>().FirstOrDefault(x=>x.Handle==t.Handle);
            loaded=p;Apply(p);
        }
        live=false;DropMirror();
        engine.Request(t,p);
    }
    void NextProfile(){
        var t=engine.Current?.Source??Desktop.Inspect(Desktop.GetForegroundWindow())??Selected;
        if(t?.Alive==true)t=Desktop.Inspect(t.Handle)??t;
        var items=prefs.Items.Where(p=>p.Matches(t)).OrderBy(p=>p.Label).ToList();
        if(items.Count==0){Status(T("Нет профилей для этого окна.","No profiles for this window."));return;}
        int index=items.FindIndex(p=>p.Id==(engine.Current?.Mode.Id??loaded?.Id));
        RunProfile(items[(index+1)%items.Count]);
    }
    void TrayItems(F.ContextMenuStrip menu){
        var group=new F.ToolStripMenuItem(T("Профили","Profiles"));
        menu.Items.Add(group);
        menu.Opening+=(s,e)=>{
            while(group.DropDownItems.Count!=0){
                var entry=group.DropDownItems[0];group.DropDownItems.RemoveAt(0);entry.Dispose();
            }
            group.Enabled=prefs.Items.Count>0;
            foreach(var p in prefs.Items.OrderBy(x=>x.Label))
                group.DropDownItems.Add(p.Label.Replace("&","&&"),null,(a,b)=>Guard(()=>RunProfile(p)));
        };
        menu.Items.Add(T("Быстрый запуск","Quick launch"),null,(s,e)=>Guard(()=>{Show();Compact();}));
    }
    bool syncingQuick,expand;
    void QuickContext(string feedback=null){
        if(quickStatus==null)return;
        var current=engine?.Current?.Source;
        var pending=engine?.Pending;
        var selected=quickWindows.SelectedItem as Target;
        var target=current??pending??selected;
        string prefix=current!=null?(engine.Current.View?.Visible==true?T("Активно","Scaling"):T("При возврате","On return")):
                pending!=null?T("Ожидание","Waiting"):
            T("Выбрано","Selected");
        string caption=target==null?T("Выбери окно в списке","Choose an open window"):
            prefix+"  ·  "+target.Title;
        if(target!=null&&target.Handle==selected?.Handle)caption=prefix+"  ·  "+selected.Title;
        quickStatus.Text=feedback==null?caption:feedback+"\n"+caption;
        quickStatus.ToolTip=quickStatus.Text;
        if(quickAction!=null){
            quickAction.Content=current==null&&pending==null?T("Включить","Start"):T("Остановить","Stop");
            if(target==null)quickAction.Content=T("Запустить тест","Start test");
        }
    }
    void SyncQuick(){
        if(quickWindows==null)return;
        syncingQuick=true;
        try{
            quickWindows.ItemsSource=Combo("Targets").ItemsSource;
            quickWindows.SelectedItem=Selected;
        }finally{syncingQuick=false;}
        QuickContext();
    }
    void Compact(){
        if(mini!=null){mini.Show();mini.Activate();return;}
        var w=NewWindow(T("Быстрый запуск","Quick launch"),430,245);
        w.MinWidth=Math.Min(410,w.Width);w.MinHeight=Math.Min(222,w.Height);
        w.Owner=null;w.ShowInTaskbar=true;w.WindowStartupLocation=WindowStartupLocation.CenterScreen;
        mini=w;var stack=new StackPanel{Margin=new Thickness(18)};
        w.Content=stack;
        quickWindows=new ComboBox{DisplayMemberPath="Title",Height=38};
        quickWindows.SelectionChanged+=(s,e)=>{
            if(!syncingQuick&&quickWindows?.SelectedItem is Target t)Combo("Targets").SelectedItem=t;
        };
        stack.Children.Add(quickWindows);
        quickStatus=new TextBlock{Margin=new Thickness(0,12,0,10),Height=42,
            TextWrapping=TextWrapping.Wrap,TextTrimming=TextTrimming.CharacterEllipsis};
        stack.Children.Add(quickStatus);
        var row=new System.Windows.Controls.Primitives.UniformGrid{Columns=3};
        quickAction=ActionButton("",()=>{Page(0);StartOrStop();});
        quickAction.Background=Color("#AD4820");row.Children.Add(quickAction);
        row.Children.Add(ActionButton(T("Обновить","Refresh"),RefreshRequested));
        row.Children.Add(ActionButton(T("Развернуть","Expand"),()=>{expand=true;w.Close();}));stack.Children.Add(row);
        BindPanelShortcuts(w);
        w.StateChanged+=(s,e)=>{if(w.WindowState==WindowState.Minimized&&prefs.Tray&&tray!=null)w.Hide();};
        w.Closed+=(s,e)=>{
            mini=null;quickAction=null;quickWindows=null;quickStatus=null;
            if(cleanup||ending)return;
            if(expand){expand=false;Show();}
            else if(!prefs.CloseToTray||tray==null)Quit();
        };
        // Keep an active Reframe window throughout the handoff. Hiding the
        // current panel first can transfer foreground to an unrelated app.
        RefreshList();DropMirror();w.Show();win.Hide();
    }
    Window NewWindow(string title,double width,double height){
        var w=new Window{Title="Reframe   /   "+title,Owner=win,ShowInTaskbar=false,Background=win.Background,
            Foreground=win.Foreground,FontFamily=win.FontFamily,FontSize=14,Icon=win.Icon,
            Width=Math.Min(width,SystemParameters.WorkArea.Width-16),Height=Math.Min(height,SystemParameters.WorkArea.Height-16),
            WindowStartupLocation=WindowStartupLocation.CenterOwner};
        w.Resources.MergedDictionaries.Add(win.Resources);
        w.SourceInitialized+=(s,e)=>Desktop.Dark(new WindowInteropHelper(w).Handle);
        return w;
    }
    Button ActionButton(string title,Action job){
        var b=new Button{Content=title,Margin=new Thickness(3),Padding=new Thickness(10,0,10,0),Height=36};
        b.Click+=(s,e)=>Guard(job);return b;
    }
    StackPanel Sheet(Window w,Action commit){
        var panel=new DockPanel{Margin=new Thickness(20)};
        w.Content=panel;
        var bottom=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,12,0,0)};
        DockPanel.SetDock(bottom,Dock.Bottom);panel.Children.Add(bottom);
        bottom.Children.Add(ActionButton(T("Отмена","Cancel"),w.Close));
        var apply=ActionButton(T("Применить","Apply"),()=>{
            try{commit();w.DialogResult=true;}
            catch(Exception e){MessageBox.Show(w,e.Message,"Reframe");}
        });
        apply.Background=Color("#AD4820");bottom.Children.Add(apply);
        var stack=new StackPanel{Margin=new Thickness(0,0,10,0)};
        panel.Children.Add(new ScrollViewer{Content=stack,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        w.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape&&!engine.EditingKeys)w.Close();};
        return stack;
    }
    void Heading(Panel stack,string title){
        stack.Children.Add(new TextBlock{Text=title,Foreground=Color("#FF976A"),FontSize=16,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,10,0,6)});
    }
    void Hint(Panel stack,string title){
        stack.Children.Add(new TextBlock{Text=title,TextWrapping=TextWrapping.Wrap,Foreground=Color("#B5B5B3"),Margin=new Thickness(0,5,0,9),FontSize=13});
    }
    void Row(Panel panel,string title,FrameworkElement field){
        var row=new Grid{Margin=new Thickness(0,3,0,3)};
        row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(195)});
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.Children.Add(new TextBlock{Text=title,VerticalAlignment=VerticalAlignment.Center,TextWrapping=TextWrapping.Wrap});
        Grid.SetColumn(field,1);row.Children.Add(field);panel.Children.Add(row);
    }
}
internal sealed class Toast:F.Form {
    readonly F.Timer life=new F.Timer{Interval=1500};
    readonly F.Label label;
    internal Toast(){
        FormBorderStyle=F.FormBorderStyle.None;StartPosition=F.FormStartPosition.Manual;ShowInTaskbar=false;
        BackColor=D.Color.FromArgb(25,25,27);Opacity=.94;
        label=new F.Label{Dock=F.DockStyle.Fill,TextAlign=D.ContentAlignment.MiddleLeft,
            ForeColor=D.Color.FromArgb(255,176,133),Padding=new F.Padding(14,0,10,0),AutoEllipsis=true};
        Controls.Add(label);life.Tick+=(s,e)=>{life.Stop();Hide();};
    }
    protected override bool ShowWithoutActivation=>true;
    protected override F.CreateParams CreateParams {get{var p=base.CreateParams;p.ExStyle|=0x080800A0;return p;}}
    internal void Notify(string message,D.Rectangle screen){
        label.Text=message;
        Bounds=new D.Rectangle(screen.Left+18,screen.Bottom-70,Math.Min(screen.Width-36,370),48);
        if(!Visible)Show();
        Desktop.SetWindowPos(Handle,(H)(-1),0,0,0,0,0x13);
        life.Stop();life.Start();
    }
    protected override void Dispose(bool disposing){if(disposing)life.Dispose();base.Dispose(disposing);}
}
}
