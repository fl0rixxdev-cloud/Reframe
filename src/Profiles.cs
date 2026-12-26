using System;
using System.Windows;
using System.Windows.Controls;
using System.Linq;
using System.IO;
using static Reframe.Lang;

namespace Reframe {
internal sealed partial class AppShell {
    void SaveCurrent(){
        if(tab!=0){engine?.Resume();return;}
        if(Selected==null)return;
        var p=Read();
        if(p.Resize)Layout.Crop(Layout.Requested(oldMonitor.Size,p),p);else Viewport.Crop(Selected,Desktop.Client(Selected.Handle),p);
        if(loaded==null&&prefs.Items.Any(i=>!i.Variant&&i.Matches(Selected)&&string.IsNullOrEmpty(i.Match)))
            throw new Exception(T("Это окно уже имеет основной профиль.","A default profile already exists."));
        if(p.Auto)p.Variant=false;
        if(loaded!=null)p.Binding=loaded.Binding;
        Put(p);loaded=p;draft=p.Copy();
        engine?.Resume();Status(T("Профиль сохранён","Profile saved")+"  ·  "+p.Label);
    }
    void Put(Profile p){
        p.Check();
        if(!p.Variant&&prefs.Items.Any(x=>!x.Variant&&x.Id!=p.Id&&x.Path.Equals(p.Path,StringComparison.OrdinalIgnoreCase)&&x.Class==p.Class&&
            x.Match.Equals(p.Match,StringComparison.OrdinalIgnoreCase)))
            throw new Exception(T("Такое правило уже есть. Уточни заголовок для копии.","Rule already exists. Use a unique title filter."));
        var backup=prefs.Items.ToList();
        prefs.Items.RemoveAll(x=>x.Id==p.Id);prefs.Items.Add(p);
        try{Write();}catch{prefs.Items=backup;throw;}
    }
    void ShowProfiles(string id){
        var list=Get<StackPanel>("List");list.Children.Clear();
        editingProfile=prefs.Items.Find(x=>x.Id==id)??prefs.Items.FirstOrDefault();
        if(editingProfile==null){
            list.Children.Add(new TextBlock{Text=T("Здесь появятся сохранённые профили. Выбери приложение во вкладке «Растяг» и нажми «Сохранить профиль».","Select an app in Reframe and click Save profile to add it here."),Foreground=Color("#BDBBCD"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,12,24,0),LineHeight=23});
        }
        foreach(var p in prefs.Items.OrderBy(a=>a.Label)){
            var details=new StackPanel{Width=385};
            details.Children.Add(new TextBlock{Text=p.Label,FontSize=16,FontWeight=FontWeights.SemiBold,TextTrimming=TextTrimming.CharacterEllipsis});
            details.Children.Add(new TextBlock{Text=p.Ratio+"   ·   "+(p.Auto?T("Авто","Auto"):T("Вручную","Manual"))+"   ·   "+(p.Match==""?Path.GetFileName(p.Path):p.Match),Foreground=Color("#B5B5B3"),TextTrimming=TextTrimming.CharacterEllipsis,Margin=new Thickness(0,4,0,0)});
            var btn=new Button{Height=78,Content=details,Margin=new Thickness(0,0,8,8),Background=Color(p==editingProfile?"#453024":"#222325")};
            btn.ContextMenu=ProfileMenu(p);
            btn.Click+=(s,e)=>ShowProfiles(p.Id);list.Children.Add(btn);
        }
        var v=editingProfile;
        Txt("EditPath").Text=v?.Path??"—";Txt("EditPath").ToolTip=v?.Path;
        Field("ProfileName").Text=v?.Label??"";Field("Match").Text=v?.Match??"";Toggle("EditAuto").IsChecked=v?.Auto==true;
        foreach(string key in new[]{"SaveEdit","Duplicate","Use","Delete"})Btn(key).IsEnabled=v!=null;
        foreach(string key in new[]{"ProfileName","Match"})Field(key).IsEnabled=v!=null;
        Toggle("EditAuto").IsEnabled=v!=null;
    }
    void SaveDetails(bool duplicate){
        var p=editingProfile.Copy();
        if(duplicate){
            p.Label=Field("ProfileName").Text.Trim();
            if(string.IsNullOrWhiteSpace(p.Label))p.Label=editingProfile.Label;
            p.Match=Field("Match").Text.Trim();CopyVariant(p);return;
        }
        p.Label=Field("ProfileName").Text.Trim();
        if(p.Label.Length==0)p.Label=Path.GetFileNameWithoutExtension(p.Path);
        p.Match=Field("Match").Text.Trim();
        p.Auto=Toggle("EditAuto").IsChecked==true;
        if(p.Auto||!prefs.Items.Any(x=>x.Id!=p.Id&&!x.Variant&&ProfileFile.Duplicate(x,p)))p.Variant=false;
        Put(p);ShowProfiles(p.Id);
        if(Selected!=null)SelectTarget();
        engine?.Resume();Status(T("Правило сохранено","Rule saved")+"  ·  "+p.Label);
    }
    void Delete(){
        var p=editingProfile;
        if(MessageBox.Show(win,T("Удалить профиль «","Delete profile “")+p.Label+T("»?","”?"),"Reframe",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
        prefs.Items.Remove(p);
        try{Write();}catch{prefs.Items.Add(p);throw;}
        ShowProfiles(null);SelectTarget();Status(T("Профиль удалён","Profile deleted"));
    }
    void Use(){
        var p=editingProfile;RefreshList();
        var target=Combo("Targets").Items.OfType<Target>().FirstOrDefault(x=>p.Matches(x));
        if(target==null)throw new Exception(T("Сначала запусти приложение с подходящим заголовком.","Open a matching window first."));
        Combo("Targets").SelectedItem=target;loaded=p;Apply(p);Page(0);Status(p.Label);
    }
    void KeyStatus(){
        Btn("Bindings").Content=engine?.Shortcut??Chord.Text(prefs.ToggleCode);
        Txt("KeyHint").Text=T("Вкл / выкл","Toggle")+"    "+(engine?.Shortcut??"Ctrl + Alt + F10")+"      ·      "+Chord.Text(prefs.RefreshKey)+"  "+T("обновить","refresh");
        Btn("Refresh").ToolTip=T("Обновить список  ·  ","Refresh list  ·  ")+Chord.Text(prefs.RefreshKey);
        Txt("KeyState").Text=engine?.Hot==false?T("Глобальная регистрация недоступна. Включена резервная проверка. В режиме кликов нажми Shift + ПКМ в левом верхнем углу экрана. Также доступен Alt+Tab.","Hotkey registration unavailable. Fallback polling active. Use Shift + right-click at the top left in mapped mode, or Alt+Tab to Reframe."):
            T("Включает растяг активного окна. Повторное нажатие выключает его и ставит автопрофили на паузу.","Scale the active window. Press again to stop and pause auto profiles.");
    }
    void CloseHint(){
        Btn("Min").ToolTip=prefs.Tray?T("Скрыть в трей","Hide in tray"):T("Свернуть","Minimize");
        Btn("Exit").ToolTip=prefs.CloseToTray?T("Скрыть в трей","Hide in tray"):T("Выйти из Reframe","Exit Reframe");
    }
    void Localize(){
        void Set(string name,string ru,string en){
            var obj=win.FindName(name);
            if(obj is ContentControl c)c.Content=T(ru,en);else if(obj is TextBlock tb)tb.Text=T(ru,en);
        }
        void Items(string name,string[] arr){
            var combo=Combo(name);int n=combo.SelectedIndex;combo.ItemsSource=arr;combo.SelectedIndex=Math.Max(n,0);
        }
        Items("Sizing",new[]{T("Обрезать по центру","Center crop"),T("Вписать окно","Fit window"),T("Точный размер, px","Exact size, px")});
        Items("MouseMode",new[]{T("Точные клики","Mapped clicks"),T("Прямой ввод","Direct input"),T("Игровой курсор","Game cursor")});
        Items("Method",new[]{"DWM  ·  "+T("основной","default"),"PrintWindow  ·  "+T("резерв","fallback")});
        Set("ContentOnly","Только содержимое","Content only");Set("Placeholder","Выбери открытое окно…","Select an open window…");Set("Home","Экран","Display");Set("Library","Профили","Profiles");Set("Options","Настройки","Settings");
        Set("Demo","Открыть тест ↗","Open test ↗");Set("SourceText","Окно приложения","Application window");
        Set("PreviewLabel","ДЕМО   /   4:3 → 16:9","DEMO   /   4:3 → 16:9");Set("OutLabel","Экран","Display");
        Set("RatioTitle","Пропорции источника","Source aspect ratio");Set("CropTitle","Дополнительная обрезка, px","Trim edges · px");
        Set("R0","Всё","Original");Set("R4","Свои","Custom");Set("MouseTitle","Мышь","Mouse");
        Set("MethodTitle","Вывод","Output");Set("Auto","Автоматически при фокусе","Auto-scale on focus");
        Set("LibraryTitle","Сохранённые профили","Saved profiles");Set("EditTitle","Параметры профиля","Profile details");
        Set("NameLabel","Название","Name");Set("TitleLabel","Часть заголовка окна · необязательно","Window title contains · optional");
        Set("ProfileHint","Укажи часть заголовка для конкретного окна. Оставь поле пустым для всех окон этого класса и приложения.","Enter part of a title to match a specific window. Leave blank to match all windows of this class in the app.");
        Set("EditAuto","Автоматически при фокусе","Auto-scale on focus");
        Set("SaveEdit","Сохранить","Save");Set("Duplicate","Создать копию","Duplicate");Set("Use","К настройкам окна","Edit window setup");Set("Delete","Удалить","Delete");
        Set("General","Приложение","Application");Set("StopTitle","Все сочетания клавиш и кнопок мыши  ↗","Keyboard and mouse shortcuts  ↗");
        Set("Mini","Мини","Mini");Set("Tune","Изображение и мышь","Picture and mouse");
        Set("ApplyNow","Применить","Apply");Set("Frame","Кадр и сравнение","Crop and compare");
        Set("Import","Импорт","Import");Set("Export","Экспорт","Export");
        Set("Portable","Хранить настройки в папке Reframe","Store settings in the Reframe folder");
        Set("Live","Предпросмотр при выборе окна","Live preview on selection");
        Set("Notices","Уведомления поверх изображения","On-screen notifications");
        Btn("Recent").ToolTip=T("Недавние окна","Recent windows");
        Btn("Pick").ToolTip=T("Перетащи прицел на нужное окно","Drag the crosshair onto a window");
        Btn("Bindings").Content=engine?.Shortcut??Chord.Text(prefs.ToggleCode);
        Set("Startup","Запускать при входе в Windows","Start at Windows sign-in");
        Set("Quiet","Сразу в трей","Start in tray");Set("Developer","Для разработчиков","Developer mode");Set("Tools","Инструменты  ↗","Tools  ↗");
        Set("Tray","При сворачивании скрывать в трей","Minimize to tray");Set("Folder","Открыть папку профилей","Open profile folder");
        Set("CloseToTray","Скрывать в трей при закрытии (×)","Close to tray (×)");
        Set("Tips","Выбор окна\nОткрой приложение в оконном режиме. Обнови список или перетащи прицел на нужное окно.\n\nРазмер кадра\nВыбери пропорции или «Свои». Для точного размера выбери режим в пикселях и укажи ширину и высоту содержимого. Размер экрана указан под схемой.\n\nМышь\nДля меню оставь «Точные клики». Для захвата мыши есть «Прямой ввод». Если в игре клики смещаются, попробуй «Игровой курсор». Настройка скорости — в «Изображение и мышь».\n\nЧёрный экран\nПопробуй PrintWindow. Этот режим использует процессор. Защищённое содержимое может остаться недоступным.\n\nЧтобы полностью выйти, выбери «Выход» в меню значка Reframe в трее.",
            "Select a window\nOpen an app in windowed mode. Refresh the list or drag the crosshair onto the window.\n\nFrame size\nPick a ratio or choose Custom. For a specific size, select Exact size, px and enter the content width and height. Check the display size below the preview.\n\nMouse\nUse mapped clicks for menus. Try Direct input for mouse capture or Game cursor when menu clicks drift. Adjust speed in Picture and mouse.\n\nBlack screen\nTry PrintWindow. This uses the CPU. Protected content may remain unavailable.\n\nTo quit, choose Exit from the Reframe tray menu.");
        for(int i=0;i<4;i++){Set("Edge"+i,new[]{"Слева","Сверху","Справа","Снизу"}[i],new[]{"Left","Top","Right","Bottom"}[i]);System.Windows.Automation.AutomationProperties.SetName(Field("C"+i),Txt("Edge"+i).Text);}
                foreach(string id in new[]{"Targets","Sizing","MouseMode","Method","Language","StopKey","ProfileName","Match"}){
            var label=new System.Collections.Generic.Dictionary<string,string>{{"Targets","SourceText"},{"Sizing","RatioTitle"},{"MouseMode","MouseTitle"},{"Method","MethodTitle"},{"Language","LanguageTitle"},{"StopKey","StopTitle"},{"ProfileName","NameLabel"},{"Match","TitleLabel"}};
            System.Windows.Automation.AutomationProperties.SetName(Get<FrameworkElement>(id),Txt(label[id]).Text);
        }
        CloseHint();
        void Tip(string id,string ru,string en){Get<FrameworkElement>(id).ToolTip=T(ru,en);}
        Tip("Targets","Выбери открытое окно. Если его нет, обнови список или перетащи прицел.","Choose an open window. If it is missing, refresh the list or drag the crosshair.");
        Tip("CloseToTray","Крестик оставляет растяг и сочетания активными. Отключи, чтобы крестик завершал Reframe и восстанавливал окно.","Keep scaling and shortcuts active after closing the panel. Turn off to quit and restore the source window with ×.");
        Tip("Tray","При нажатии «−» скрывать значок с панели задач. Включи, если удобнее открывать Reframe из трея.","Hide the taskbar button when minimized. Enable if you prefer to reopen Reframe from the tray.");
        Tip("Portable","Скопировать настройки и профили в папку Data рядом с Reframe.exe. Удобно для переноса. Нужна запись в эту папку.","Copy settings and profiles to Data beside Reframe.exe. Use for a portable copy in a writable folder.");
        Tip("Live","Показывать выбранное окно в панели. Отключи, если во время демонстрации экрана нужно скрыть содержимое.","Show a live image of the selected window. Turn off for privacy when sharing your screen.");
        Tip("Notices","Показывать короткие сообщения о работе растяга поверх окна. Отключи, если они мешают.","Show brief scaling updates over the picture. Disable to avoid interruptions.");
        Tip("Startup","Открывать Reframe при входе в Windows, чтобы профили и сочетания сразу работали.","Start Reframe when you sign in so shortcuts and automatic profiles are ready.");
        Tip("Quiet","При запуске вместе с Windows скрыть панель. Используй для фоновой работы с профилями.","Hide the panel at Windows sign-in. Use for automatic profiles in the background.");
        Tip("Developer","Открыть доступ к журналу, диагностике и тесту производительности. Включи для поиска ошибок.","Show logs, diagnostics and the benchmark. Enable when troubleshooting.");
        Tip("ContentOnly","Попробовать убрать внутренние панели окна. Отключи, если пропала нужная часть кадра. Отступы добавляются отдельно.","Try to omit embedded toolbars before applying manual trim. Disable if part of the picture is missing.");
        foreach(string id in new[]{"Auto","EditAuto"})Tip(id,"Включать сохранённый профиль при фокусе окна. Оставь Reframe запущенным. После ручной остановки возобнови профили из трея.","Apply the saved profile when its window gains focus. Keep Reframe running. Resume auto profiles from the tray after a manual stop.");
        Tip("Sizing","Обрезка скрывает края. Вписывание меняет размер окна под экран. Для известного размера выбери пиксели.","Crop hides edges. Fit resizes the source to suit your display. Choose pixels for a specific content size.");
        Tip("Method","DWM подходит для обычной работы. Если изображение чёрное, попробуй PrintWindow с обработкой на процессоре.","Use DWM for normal operation. Try the CPU-based PrintWindow fallback if the image is black.");
        Tip("MouseMode","Точные клики — для обычных окон. Прямой ввод — для захвата мыши. Если в игре клики смещаются к краям, выбери игровой курсор.","Use mapped clicks for desktop apps and direct input for mouse capture. Try Game cursor if clicks drift near the edges of game menus.");
        Tip("ApplyNow","Обновить активный растяг без сохранения профиля. Удобно для сравнения настроек.","Update the active session without saving a profile. Use to compare changes.");
        Tip("Mini","Выбор окна и запуск с текущими настройками в компактной панели.","Choose a window and start scaling with the current settings in a compact panel.");
    }
}
}



