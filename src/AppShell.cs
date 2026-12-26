using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media.Imaging;
using System.IO;
using System.Diagnostics;
using System.Reflection;
using System.Linq;
using System.Collections.Generic;
using F=System.Windows.Forms;
using D=System.Drawing;
using H=System.IntPtr;
using static Reframe.Lang;
namespace Reframe {
internal sealed partial class AppShell {
    internal Window win;
    readonly Preferences prefs;
    Store store;
    readonly bool preview;
    readonly DispatcherTimer watch=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(350)};
    F.NotifyIcon tray;
    Controller engine;
    H host;
    bool editing,live,cleanup;
    int ratio,tab;
    Profile editingProfile,loaded;
    Thumbnail mirror;
    H mirrored;
    Process demo;
    int attempts;
    internal Target Selected=>Combo("Targets").SelectedItem as Target;
    internal T Get<T>(string id) where T:FrameworkElement=>(T)win.FindName(id);
    Button Btn(string id)=>Get<Button>(id);
    TextBlock Txt(string id)=>Get<TextBlock>(id);
    ComboBox Combo(string id)=>Get<ComboBox>(id);
    TextBox Field(string id)=>Get<TextBox>(id);
    CheckBox Toggle(string id)=>Get<CheckBox>(id);
    void Wire(string id,Action action){Btn(id).Click+=(s,e)=>Guard(action);}
    static Brush Color(string hex)=>new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
    public static int Run(bool quiet=false){
        var app=new Application{ShutdownMode=ShutdownMode.OnMainWindowClose};
        var shell=new AppShell(false);
        app.SessionEnding+=(s,e)=>shell.ending=true;
        if(!quiet)return app.Run(shell.win);
        app.MainWindow=shell.win;
        new WindowInteropHelper(shell.win).EnsureHandle();
        return app.Run();
    }
    public AppShell(bool screenshot){
        preview=screenshot;
        store=new Store(Program.Data);
        prefs=preview?new Preferences():store.Read();
        if(!preview && !store.Recovered && !File.Exists(Path.Combine(Program.Data,"profiles.xml")) && !Program.Testing && Program.Data==Program.Standard){
            var previous=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Stretch","Desktop");
            if(File.Exists(Path.Combine(previous,"profiles.xml"))){
                prefs=new Store(previous).Read();prefs.Tray=false;
                foreach(var old in prefs.Items)if(old.Top!=0)old.ContentOnly=false;
            }
        }
        English=prefs.English;
        using(var xml=Assembly.GetExecutingAssembly().GetManifestResourceStream("Shell.xaml"))win=(Window)XamlReader.Load(xml);
        var space=SystemParameters.WorkArea;
        double factor=Math.Min(1,Math.Min((space.Width-14)/1032,(space.Height-14)/710));
        win.MinWidth=Math.Min(710,space.Width-14);win.MinHeight=Math.Min(492,space.Height-14);
        win.Width=1032*factor;win.Height=710*factor;
        // Scale down only when necessary. Let the grid fill any extra space,
        // keeping the native caption flush with the top edge at every aspect.
        var chrome=System.Windows.Shell.WindowChrome.GetWindowChrome(win);
        if(chrome.IsFrozen){
            chrome=(System.Windows.Shell.WindowChrome)chrome.Clone();
            System.Windows.Shell.WindowChrome.SetWindowChrome(win,chrome);
        }
        var scale=new ScaleTransform();
        Get<Grid>("LayoutRoot").LayoutTransform=scale;
        void FitPanel(double width,double height){
            double k=Math.Max(.1,Math.Min(1,Math.Min((width-2)/1030,(height-2)/708)));
            scale.ScaleX=scale.ScaleY=k;
            chrome.CaptionHeight=Math.Max(1,76*k-6);
        }
        FitPanel(win.Width,win.Height);
        win.SizeChanged+=(s,e)=>FitPanel(e.NewSize.Width,e.NewSize.Height);
        using(var icon=D.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location))
            win.Icon=Imaging.CreateBitmapSourceFromHIcon(icon.Handle,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());
        win.SourceInitialized+=(s,e)=>{
            host=new WindowInteropHelper(win).Handle;Desktop.Dark(host);
            HwndSource.FromHwnd(host).AddHook(SessionMessage);
            if(!preview){
                engine=new Controller(HwndSource.FromHwnd(host),prefs);
                if(!Program.Testing)engine.Connect(Execute);
                OnReady();
                engine.Warning+=message=>{Status(message,true);if(prefs.Notices)tray?.ShowBalloonTip(6500,"Reframe",message,F.ToolTipIcon.Warning);};
                engine.RestoreRequested+=()=>{if(engine.Current!=null)engine.Current.View?.Suspend();Show();};
                engine.ToggleRequested+=HotStart;
                engine.Changed+=(msg,err)=>{if(!cleanup){OnChange(msg,err);if(engine.Current!=null&&win.IsVisible&&Selected==null)FollowSession();Status(msg,err);Footer();if(Selected!=null)Describe();}};
                InitTray();KeyStatus();
            }
        };
        win.Closing+=(s,e)=>{
            if(!exiting&&!ending&&prefs.CloseToTray&&tray?.Visible==true){
                e.Cancel=true;DropMirror();win.Hide();return;
            }
            Close();
        };
        win.StateChanged+=(s,e)=>{
            if(win.WindowState==WindowState.Minimized){DropMirror();if(tray!=null&&prefs.Tray)win.Hide();}
            else if(live)win.Dispatcher.BeginInvoke(new Action(UpdatePreview),DispatcherPriority.Loaded);
        };
        win.LocationChanged+=(s,e)=>{if(live)UpdatePreview();};
        win.SizeChanged+=(s,e)=>{if(live)win.Dispatcher.BeginInvoke(new Action(UpdatePreview),DispatcherPriority.Loaded);};
        BindPanelShortcuts(win);
        Wire("Exit",win.Close);
        Wire("Min",()=>win.WindowState=WindowState.Minimized);
        Wire("Home",()=>Page(0));Wire("Library",()=>Page(1));Wire("Options",()=>Page(2));
        Wire("Refresh",RefreshRequested);Wire("Demo",RunDemo);
        Wire("PreviewToggle",()=>{live=!live;UpdatePreview();});
        Wire("Start",StartOrStop);Wire("Save",SaveCurrent);
        Wire("SaveEdit",()=>SaveDetails(false));Wire("Duplicate",()=>SaveDetails(true));Wire("Use",Use);Wire("Delete",Delete);
        Wire("Folder",()=>{Directory.CreateDirectory(Program.Data);Process.Start("explorer.exe","\""+Program.Data+"\"");});
        for(int i=0;i<5;i++){int index=i;Wire("R"+i,()=>ChooseRatio(index));}
        editing=true;
        Combo("Language").ItemsSource=new[]{"Русский","English"};
        Combo("Language").SelectedIndex=English?1:0;
        Combo("StopKey").ItemsSource=Enumerable.Range(6,7).Select(n=>"Ctrl + Alt + F"+n).ToList();
        Combo("StopKey").SelectedIndex=prefs.StopF-6;Toggle("Tray").IsChecked=prefs.Tray;
        Toggle("CloseToTray").IsChecked=prefs.CloseToTray;
        SetupWorkspace();ConfigureSettings();Localize();
        editing=false;
        Combo("Language").SelectionChanged+=(s,e)=>{
            if(editing)return;
            English=prefs.English=Combo("Language").SelectedIndex==1;
            editing=true;Localize();editing=false;Status(T("Язык изменён","Language changed"));
            Guard(()=>{Write();Page(tab);Describe();KeyStatus();if(!preview)InitTray();});
        };
        Combo("StopKey").SelectionChanged+=(s,e)=>{
            if(editing||engine==null)return;
            prefs.StopF=6+Combo("StopKey").SelectedIndex;
            engine.Register();KeyStatus();Guard(Write);
        };
        Toggle("CloseToTray").Click+=(s,e)=>{
            prefs.CloseToTray=Toggle("CloseToTray").IsChecked==true;CloseHint();Guard(Write);
        };
        Toggle("Tray").Click+=(s,e)=>{prefs.Tray=Toggle("Tray").IsChecked==true;CloseHint();Guard(Write);};
        Combo("Targets").SelectionChanged+=(s,e)=>{if(!editing)SelectTarget();};
        foreach(var key in new[]{"X","Y","C0","C1","C2","C3"})Field(key).TextChanged+=(s,e)=>{if(!editing)Describe();};
        Combo("Sizing").SelectionChanged+=(s,e)=>{
            if(editing)return;
            if(Combo("Sizing").SelectedIndex==2){
                editing=true;
                var fit=Layout.Fit(oldMonitor.Size,new Profile{X=ratio==2?5:ratio==3?16:4,Y=ratio==2?4:ratio==3?10:3});
                if(ratio!=4||!int.TryParse(Field("X").Text,out var x)||x<160){
                    Field("X").Text=fit.Width.ToString();Field("Y").Text=fit.Height.ToString();
                }
                ChooseRatio(4);editing=false;
            }
            Describe();
        };
        foreach(var key in new[]{"MouseMode","Method"})Combo(key).SelectionChanged+=(s,e)=>{if(!editing)Describe();};
        Toggle("ContentOnly").Click+=(s,e)=>Describe();
        watch.Tick+=(s,e)=>Guard(Watch);
        win.Loaded+=(s,e)=>{
            Page(0);Apply(new Profile());
            if(!preview){RefreshList();FollowSession();watch.Start();}
            else{KeyStatus();Status(T("Выбери окно или открой тест 4:3","Choose a window or open the 4:3 test"));}
            if(store.Recovered)Status(store.FromBackup?
                T("Настройки загружены из резервной копии.","Settings loaded from the backup."):
                T("Часть настроек не удалось прочитать. Проверь папку профилей.","Some settings could not be read. Check the profile folder."),true);
        };
    }
    void BindPanelShortcuts(Window panel){
        bool LocalCommand(int code){
            if(code==0||engine==null||engine.EditingKeys)return false;
            if(code==prefs.RefreshKey){Guard(RefreshRequested);return true;}
            if(code==prefs.StopKey&&(engine.Current!=null||engine.Pending!=null)){engine.Stop();return true;}
            return false;
        }
        panel.PreviewKeyDown+=(s,e)=>{
            var k=e.Key==Key.System?e.SystemKey:e.Key;
            if(!e.IsRepeat&&LocalCommand(KeyInterop.VirtualKeyFromKey(k)|(Chord.Mods<<8)))e.Handled=true;
        };
        panel.PreviewMouseDown+=(s,e)=>{
            if(e.ChangedButton==MouseButton.XButton1||e.ChangedButton==MouseButton.XButton2)
                e.Handled=LocalCommand((e.ChangedButton==MouseButton.XButton1?5:6)|(Chord.Mods<<8));
        };
    }
    void Write(){if(!preview)store.Write(prefs);}
    bool exiting,ending;
    H SessionMessage(H hwnd,int message,H w,H l,ref bool handled){
        if(message==0x11)ending=true; // WM_QUERYENDSESSION
        if(message==0x16)ending=w!=H.Zero; // WM_ENDSESSION, including cancellation
        return H.Zero;
    }
    internal void Quit(){exiting=true;win.Close();}
    void DisposeTray(){
        if(tray==null)return;
        tray.Visible=false;
        tray.ContextMenuStrip?.Dispose();
        tray.Icon?.Dispose();
        tray.Dispose();tray=null;
    }
    void InitTray(){
        DisposeTray();
        var menu=new F.ContextMenuStrip();
        menu.Items.Add(T("Открыть Reframe","Open Reframe"),null,(s,e)=>Show());
        TrayItems(menu);
        menu.Items.Add(T("Остановить","Stop"),null,(s,e)=>engine.Stop());
        menu.Items.Add(T("Включить автопрофили","Resume auto profiles"),null,(s,e)=>engine.Resume());
        menu.Items.Add(T("Выход","Exit"),null,(s,e)=>Quit());
        tray=new F.NotifyIcon{Text="Reframe",Icon=D.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location),ContextMenuStrip=menu,Visible=true};
        void Restore(object sender,F.MouseEventArgs e){if(e.Button==F.MouseButtons.Left)Show();}
        tray.MouseClick+=Restore;
        tray.MouseDoubleClick+=Restore;
    }
    void FollowSession(){
        var session=engine?.Current;
        if(session==null||Selected?.Handle==session.Source.Handle)return;
        var match=Combo("Targets").Items.OfType<Target>().FirstOrDefault(t=>t.Handle==session.Source.Handle);
        if(match==null){RefreshList();match=Combo("Targets").Items.OfType<Target>().FirstOrDefault(t=>t.Handle==session.Source.Handle);}
        if(match!=null){Combo("Targets").SelectedItem=match;Describe();}
    }
    void Show(){
        if(mini!=null){expand=true;mini.Close();return;}
        win.Show();if(win.WindowState==WindowState.Minimized)win.WindowState=WindowState.Normal;
        win.Activate();FollowSession();
        if(live)win.Dispatcher.BeginInvoke(new Action(UpdatePreview),DispatcherPriority.Loaded);
    }
    void Close(){
        cleanup=true;mini?.Close();toast?.Dispose();tools?.Close();watch.Stop();DropMirror();engine?.Dispose();
        DisposeTray();
        if(demo!=null){if(!demo.HasExited)demo.CloseMainWindow();demo.Dispose();}
    }
    void Guard(Action job){
        try{job();}catch(Exception e){Status(e.Message,true);if(quickStatus!=null)quickStatus.Text=e.Message;}
    }
    void Status(string text,bool danger=false){
        var msg=Txt("Status");msg.Text=text;msg.ToolTip=text;msg.Foreground=Color(danger?"#FFAD9D":"#E6E6E3");
    }
    void Page(int n){
        tab=n;
        for(int i=0;i<3;i++){
            var b=Btn(new[]{"Home","Library","Options"}[i]);
            b.Background=Color(n==i?"#2C2D2F":"#0014141C");
            b.Foreground=Color(n==i?"#FF966A":"#A9ABAC");
            Get<Grid>(new[]{"Main","ProfilesPage","SettingsPage"}[i]).Visibility=n==i?Visibility.Visible:Visibility.Collapsed;
        }
        if(n==1)ShowProfiles(loaded?.Id);
        if(n==0&&live)win.Dispatcher.BeginInvoke(new Action(UpdatePreview),DispatcherPriority.Loaded);
        else DropMirror();
        Footer();
    }
    void Footer(){
        Txt("Placeholder").Visibility=Selected==null?Visibility.Visible:Visibility.Collapsed;var primary=Btn("Start");
        bool active=engine?.Current!=null||engine?.Pending!=null;
        primary.Content=active?T("Остановить","Stop"):tab!=0?T("К окну   →","Back to window   →"):
            Selected==null?T("Запустить тест   →","Start test   →"):T("Включить  ↗","Scale   →");
        primary.Background=Color(active?"#FFAB8A":"#FF7949");
        var save=Btn("Save");
        save.Visibility=tab==0||engine?.Paused==true?Visibility.Visible:Visibility.Hidden;
        save.Content=engine?.Paused==true&&tab!=0?T("Снять паузу","Resume profiles"):T("Сохранить профиль","Save profile");
        save.IsEnabled=tab==0?Selected!=null:engine?.Paused==true;
        Btn("PreviewToggle").IsEnabled=Btn("Frame").IsEnabled=Selected!=null&&!Desktop.IsIconic(Selected.Handle);
        Btn("ApplyNow").IsEnabled=Selected!=null&&engine?.Current!=null;
    }
    void HotStart(){
        var fg=Desktop.GetForegroundWindow();
        bool compact=mini!=null&&fg==new WindowInteropHelper(mini).Handle;
        bool fromPanel=fg==host||compact;
        var target=fromPanel?Selected:Desktop.Inspect(fg);
        if(target==null && Selected!=null && Selected.Alive && fg==Selected.Handle)target=Selected;
        if(target==null){
            if(compact){QuickContext();return;}
            Show();Status(T("Выбери окно для вывода","Choose a target window"));return;
        }
        var p=target.Handle==Selected?.Handle?Read():prefs.Match(target)??new Profile();
        live=false;DropMirror();
        // A key press is a manual start even when the game already owns focus.
        // Automatic re-matching would otherwise stop unsaved profiles.
        if(fromPanel)engine.Request(target,p);
        else engine.Start(target,p,true);
    }
    void StartOrStop(){
        if(engine==null)return;
        if(engine.Current!=null||engine.Pending!=null){engine.Stop();return;}
        if(tab!=0){Page(0);return;}
        if(Selected==null){RunDemo();return;}
        var p=Read();
        if(p.Auto || loaded?.Auto==true){SaveCurrent();if(loaded==null)return;}
        live=false;DropMirror();UpdatePreview();
        engine.Request(Selected,p);
    }
    void RefreshRequested(){
        RefreshList();
        string message=T("Список обновлён","Refreshed")+"  ·  "+Combo("Targets").Items.Count+"  ·  "+DateTime.Now.ToString("HH:mm:ss");
        if(unavailableWindows>0)message+=T("  ·  Нет доступа к окнам  ","  ·  Access unavailable  ")+unavailableWindows;
        Status(message);
        if(quickStatus!=null)QuickContext(message);
    }
    int unavailableWindows;
    void RefreshList(){
        var selected=Selected;
        var list=preview?new List<Target>():Desktop.Windows(out unavailableWindows);
        PrepareTargets(list);
        var combo=Combo("Targets");
        editing=true;
        try{
            combo.ItemsSource=list;
            combo.SelectedItem=list.Find(t=>t.Handle==selected?.Handle&&t.Pid==selected.Pid&&t.Path==selected.Path);
        }finally{editing=false;}
        if(Selected==null&&selected!=null)SelectTarget();
        else if(Selected!=null)Describe(); // Keep unsaved edits on a rescan.
        else Footer();
        if(Selected==null)Status(list.Count==0?T("Открой приложение или запусти тест","Open an app or start the test"):
            T("Выбери окно или запусти тест","Choose a window or start the test"));
        SyncQuick();
    }
    void SelectTarget(){
        loaded=prefs.Match(Selected);
        live=prefs.Live&&Selected!=null;DropMirror();Apply(loaded??new Profile());
        if(Selected!=null)Status(loaded==null?T("Окно выбрано","Window selected")+"  ·  "+Selected.ProcessName:
            T("Профиль","Profile")+"  ·  "+loaded.Label);
        Footer();SyncQuick();
    }
    void RunDemo(){
        if(preview)return;
        if(demo!=null&&!demo.HasExited){
            Desktop.ShowWindowAsync(demo.MainWindowHandle,9);attempts=20;return;
        }
        demo?.Dispose();
        demo=Process.Start(Assembly.GetExecutingAssembly().Location,"--demo"+(English?" en":""));
        attempts=20;engine.SuppressAuto=true;
        Status(T("Открываю тестовую сцену…","Opening test scene…"));
    }
    void Watch(){
        if(attempts>0){
            attempts--;
            var d=Desktop.Windows().Find(x=>x.Pid==demo.Id);
            if(d!=null){
                attempts=0;RefreshList();var list=(List<Target>)Combo("Targets").ItemsSource;
                Combo("Targets").SelectedItem=list.Find(x=>x.Handle==d.Handle);
                Show();Desktop.SetForegroundWindow(host);
                Status(T("Тест готов. Нажми «Включить» и попади в пять мишеней.","Click Scale and hit all five targets."));
            }
            if(attempts==0){engine.SuppressAuto=false;if(d==null)Status(T("Окно теста не найдено. Обнови список.","No test window found. Refresh the list."),true);}
        }
        if(Selected!=null&&!Selected.Alive){RefreshList();return;}
        if(win.IsVisible&&tab==0&&win.WindowState!=WindowState.Minimized&&Selected!=null){
            var s=Desktop.IsIconic(Selected.Handle)?D.Size.Empty:Desktop.Client(Selected.Handle);
            var mon=Projection.Monitor(Selected,draft);
            if(s!=oldSize||mon!=oldMonitor)Describe();
        }
    }
    D.Size oldSize;
    D.Rectangle oldMonitor;
    void ChooseRatio(int index){
        ratio=index;
        if(index!=4&&Combo("Sizing").SelectedIndex==2)Combo("Sizing").SelectedIndex=1;
        for(int i=0;i<5;i++){
            var b=Btn("R"+i);b.Background=Color(index==i?"#EAE8E2":"#28292B");b.Foreground=Color(index==i?"#101113":"#D4D3D0");
        }
        Get<StackPanel>("Custom").Visibility=index==4?Visibility.Visible:Visibility.Collapsed;
        Grid.SetColumnSpan(Combo("Sizing"),index==4?1:2);
        Get<Border>("OriginalHint").Visibility=index==0?Visibility.Visible:Visibility.Collapsed;Combo("Sizing").IsEnabled=index!=0;Combo("Sizing").Visibility=index==0?Visibility.Hidden:Visibility.Visible;
        if(!editing)Describe();
    }
    void Apply(Profile p){
        draft=p.Copy();editing=true;
        int[] edges={p.Left,p.Top,p.Right,p.Bottom};
        for(int i=0;i<4;i++)Field("C"+i).Text=edges[i].ToString();
        Field("X").Text=(p.X==0?4:p.X).ToString();Field("Y").Text=(p.Y==0?3:p.Y).ToString();
        Combo("Sizing").SelectedIndex=p.Pixels?2:p.Resize||p.X==0?1:0;Combo("MouseMode").SelectedIndex=p.Direct?1:p.ProjectCursor?2:0;
        Combo("Method").SelectedIndex=p.Fallback?1:0;Toggle("Auto").IsChecked=p.Auto;Toggle("ContentOnly").IsChecked=p.ContentOnly;
        ChooseRatio(p.X==0?0:p.X==4&&p.Y==3?1:p.X==5&&p.Y==4?2:p.X==16&&p.Y==10?3:4);
        editing=false;Describe();
    }
    int Number(string id){
        if(!int.TryParse(Field(id).Text,out int value)||value<0||((id=="X"||id=="Y")&&value==0))
            throw new ArgumentException(T("Введи целое число.","Enter a whole number."));
        return value;
    }
    Profile Read(){
        var p=draft.Copy();
        if(Selected!=null){
            if(!p.Owner(Selected)){p.Class=Selected.Class;p.Path=Selected.Path;}
            if(string.IsNullOrEmpty(p.Label))p.Label=Selected.ProcessName;
        }
        p.X=ratio==4?Number("X"):new[]{0,4,5,16}[ratio];
        p.Y=ratio==4?Number("Y"):new[]{0,3,4,10}[ratio];
        p.Left=Number("C0");p.Top=Number("C1");p.Right=Number("C2");p.Bottom=Number("C3");
        p.Direct=Combo("MouseMode").SelectedIndex==1;p.ProjectCursor=Combo("MouseMode").SelectedIndex==2;p.ContentOnly=Toggle("ContentOnly").IsChecked==true;p.Auto=Toggle("Auto").IsChecked==true;
        p.Resize=ratio!=0&&Combo("Sizing").SelectedIndex>0;p.Pixels=ratio==4&&Combo("Sizing").SelectedIndex==2;p.Fallback=Combo("Method").SelectedIndex==1;
        if(!p.Fallback){p.Filter=0;p.Sharp=0;}
        p.Check();return p;
    }
    void Describe(){
        try{
            var p=Read();
            var mon=F.Screen.FromRectangle(Projection.Monitor(Selected,p));
            oldMonitor=mon.Bounds;Txt("Suggest").Text=T("Экран","Display")+"    ·    "+Layout.Dim(mon.Bounds.Size);
            Txt("Separator").Text=p.Pixels?"×":":";
            Txt("MouseHelp").Text=p.ProjectCursor?T("Если клики в игре смещены. Окно игры должно целиком помещаться на этом экране.","For games with offset clicks. Keep the game window on this display."):
                p.Direct?T("Для приложений с захватом мыши. В меню возможен сдвиг кликов.","For apps that capture the pointer. Menu clicks may be offset."):
                T("Курсор следует за окном. Вручную — ","Follow the app cursor. Toggle with ")+Chord.Text(prefs.CursorKey);
            if(Selected!=null&&Desktop.IsIconic(Selected.Handle)){
                // Minimized windows can have a tiny placeholder client.
                oldSize=D.Size.Empty;
                DropMirror();Get<Border>("Art").Background=Color("#141517");
                Txt("InLabel").Text=T("Окно свёрнуто","Window minimized");
                Txt("InSize").Text="—";Txt("OutSize").Text=Layout.Dim(mon.Bounds.Size);
                Txt("ScreenHint").Text=T("Восстановим окно при запуске","The window will be restored on start");
                Txt("RatioHelp").Text=T("Размер кадра станет доступен после восстановления окна.","Restore the window to check the frame size.");
                UpdatePreview();return;
            }
            oldSize=Selected==null?new D.Size(960,720):Desktop.Client(Selected.Handle);
            var area=Viewport.Crop(Selected,oldSize,p);
            var goal=Session.Desired(Selected,oldSize,oldMonitor.Size,p);
            var running=engine?.Current;
            if(running!=null&&running.Source.Handle==Selected?.Handle){
                goal=running.Goal;
                if(running.View!=null)area=running.View.CropRect;
            }
            var projected=Projection.Calculate(area,new D.Rectangle(D.Point.Empty,mon.Bounds.Size),p);
            D.Size actual=projected.destination.Size;
            if(running?.View!=null&&running.Source.Handle==Selected?.Handle)actual=running.View.Output.Size;
            else area=projected.source;
            if(p.ProjectCursor&&Selected!=null){
                var view=running?.Source.Handle==Selected.Handle?running.View:null;
                var speed=AxisScale.For(area.Size,actual);
                if(view==null&&!goal.IsEmpty){
                    var estimate=Projection.Calculate(new D.Rectangle(D.Point.Empty,goal),new D.Rectangle(D.Point.Empty,mon.Bounds.Size),p);
                    speed=AxisScale.For(estimate.source.Size,estimate.destination.Size);
                }
                bool unavailable=view!=null&&view.Visible&&view.Mode.ProjectCursor&&!view.RawActive&&speed.Active&&p.UniformSpeed;
                bool blocked=view?.PositionBlocked==true&&p.UniformSpeed&&speed.Active;
                Txt("MouseHelp").Text=blocked?T("Windows не разрешила коррекцию указателя.","Windows blocked pointer correction."):
                    unavailable?T("Нет данных о движении мыши. Коррекция недоступна.","Mouse movement unavailable. Speed correction inactive."):(p.UniformSpeed?
                    (speed.Active?T("Скорость","Speed")+"  "+speed.Label:T("Равномерная скорость · 1:1","Uniform speed · 1:1")):
                    T("Равномерная скорость выключена","Uniform speed off"))+
                    T("  ·  Изображение и мышь","  ·  Picture and mouse");
            }
            Diagram(area.Size,actual);
            Txt("InSize").Text=Layout.Dim(area.Size);Txt("OutSize").Text=Layout.Dim(actual);
            Txt("InLabel").Text=Selected==null?T("Образец 4:3","Sample 4:3"):T("Область окна, px","Window area, px");
            Txt("ScreenHint").Text=(goal.IsEmpty?T("Размер окна сохранится","Keep window size"):T("Цель  ","Target  ")+Layout.Dim(goal))+
                "    ·    X ×"+((double)actual.Width/area.Width).ToString("0.00")+"    ·    Y ×"+((double)actual.Height/area.Height).ToString("0.00");
            Txt("RatioHelp").Text=p.X==0?(goal.IsEmpty?T("Весь кадр после обрезки краёв. Размер окна сохранится.","Stretch the full area after trimming. Keep window size."):
                T("Подгоним содержимое окна по высоте экрана.","Fit the content to the display height.")):
                p.Pixels?T("Ширина и высота содержимого в пикселях. При остановке окно вернётся на место.","Content width and height in pixels. Stop to restore the window."):
                p.Resize?T("Подгоним окно под экран с сохранением всего кадра. При остановке вернём размер.","Fit the entire frame to the display. Stop to restore the window."):
                T("Обрезка по центру. Часть изображения за пределами пропорций будет скрыта.","Centered crop. Parts outside the ratio will be hidden.");
            UpdatePreview();
        }catch(Exception ex){DropMirror();Txt("ScreenHint").Text=ex.Message;Txt("InSize").Text="—";}
    }
    void DropMirror(){mirror?.Dispose();mirror=null;mirrored=H.Zero;Get<Border>("Art").Visibility=Visibility.Visible;}
    void UpdatePreview(){
        bool minimized=Selected!=null&&Desktop.IsIconic(Selected.Handle);
        Btn("PreviewToggle").IsEnabled=Btn("Frame").IsEnabled=Selected!=null&&!minimized;
        Btn("PreviewToggle").Content=live&&!minimized?T("Скрыть","Hide"):T("Предпросмотр","Preview");
        if(!live||tab!=0||Selected==null||minimized||cleanup||!win.IsVisible||win.WindowState==WindowState.Minimized){
            Btn("PreviewToggle").ToolTip=T("Показать изображение из окна","Show live window content");
            DropMirror();return;
        }
        try{
            if(F.Screen.FromHandle(Selected.Handle).Bounds.Width==0||Desktop.IsIconic(Selected.Handle))throw new Exception(T("Сначала восстанови окно.","Restore window first."));
            var area=Get<Border>("LiveArea");
            var a=area.PointToScreen(new Point(0,0));var b=area.PointToScreen(new Point(area.ActualWidth,area.ActualHeight));
            var origin=win.PointToScreen(new Point(0,0));
            var dest=new D.Rectangle((int)(a.X-origin.X),(int)(a.Y-origin.Y),(int)(b.X-a.X),(int)(b.Y-a.Y));
            var p=Read();
            var crop=Viewport.Crop(Selected,Desktop.Client(Selected.Handle),p);
            if(mirrored!=Selected.Handle){DropMirror();mirror=new Thumbnail(host,Selected.Handle);mirrored=Selected.Handle;}
            var frame=Projection.Calculate(crop,Projection.Fit(dest,Projection.Monitor(Selected,p).Size),p);
            Get<Border>("Art").Visibility=Visibility.Hidden;mirror.Draw(frame.destination,frame.source);
            Btn("PreviewToggle").ToolTip=p.Resize?T("Предпросмотр до изменения размера окна","Preview before resizing the window"):
                T("Показать схему вместо изображения","Switch back to the diagram");
        }catch(Exception ex){DropMirror();Status(ex.Message,true);}
    }
}
}


