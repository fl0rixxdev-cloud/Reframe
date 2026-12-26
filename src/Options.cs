using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Collections.Generic;
using F=System.Windows.Forms;
using static Reframe.Lang;
namespace Reframe {
internal sealed partial class AppShell {
    void Tune(){
        var p=Read();
        var w=NewWindow(T("Изображение и мышь","Picture and mouse"),645,750);
        StackPanel body=Sheet(w,()=>{
            p.Check();
            draft=p.Copy();
            editing=true;
            if(p.Filter!=0||p.Sharp!=0)Combo("Method").SelectedIndex=1;
            editing=false;
            Describe();
            if(Selected!=null&&engine.Current?.Source.Handle==Selected.Handle)ApplyNow();
            else Status(T("Настройки применены. Сохрани профиль, чтобы оставить их.","Applied. Save the profile to keep your changes."));
        });
        CheckBox Flag(string title,bool value,Action<bool> set){
            var field=new CheckBox{Content=title,IsChecked=value};body.Children.Add(field);
            field.Click+=(s,e)=>set(field.IsChecked==true);return field;
        }
        void Range(string title,int value,int min,int max,Action<int> set){
            var field=new DockPanel();
            var amount=new TextBlock{Width=58,Text=value+"%",VerticalAlignment=VerticalAlignment.Center,TextAlignment=TextAlignment.Right};
            DockPanel.SetDock(amount,Dock.Right);field.Children.Add(amount);
            var bar=new Slider{Minimum=min,Maximum=max,Value=value,TickFrequency=1,IsSnapToTickEnabled=true,Margin=new Thickness(0,6,0,6)};
            bar.ValueChanged+=(s,e)=>{set((int)bar.Value);amount.Text=(int)bar.Value+"%";};
            field.Children.Add(bar);Row(body,title,field);
        }
        if(p.ProjectCursor){
            Heading(body,T("Игровой курсор","Game cursor"));
            var uniform=Flag(T("Равномерная скорость мыши","Uniform mouse speed"),p.UniformSpeed,x=>p.UniformSpeed=x);
            System.Windows.Automation.AutomationProperties.SetAutomationId(uniform,"UniformSpeed");
            uniform.ToolTip=
                T("Замедляет более быструю ось при растяжении. Выключи, если игра сама выравнивает движение.",
                  "Slows the faster axis when stretching. Turn off if your game already compensates.");
            Hint(body,T("Для меню и камер, которые используют движения указателя. На прямой Raw Input игры не влияет. Скорость в Windows не меняется.",
                        "For menus and cameras using pointer movement. Games reading Raw Input directly are unaffected. Windows speed settings stay unchanged."));
        }
        Heading(body,T("Экран и масштаб","Display and scale"));
        var screens=F.Screen.AllScreens;
        var monitors=new ComboBox{ItemsSource=new[]{T("Экран приложения","Follow window")}.Concat(screens.Select((s,i)=>
            (i+1)+"  ·  "+Layout.Dim(s.Bounds.Size)+(s.Primary?T("  ·  основной","  ·  primary"):""))).ToArray(),
            SelectedIndex=Array.FindIndex(screens,s=>s.DeviceName==p.Display)+1};
        monitors.SelectionChanged+=(s,e)=>p.Display=monitors.SelectedIndex<=0?"":screens[monitors.SelectedIndex-1].DeviceName;
        Row(body,T("Вывод","Output"),monitors);
        Flag(T("Сохранять пропорции кадра","Preserve aspect ratio"),p.Preserve,x=>p.Preserve=x);
        Range(T("Ширина","Width"),p.ZoomX,25,300,x=>p.ZoomX=x);
        Range(T("Высота","Height"),p.ZoomY,25,300,x=>p.ZoomY=x);
        Hint(body,T("100% заполняет выбранную область. Значения выше 100% приближают центр. При сохранении пропорций оставь значения одинаковыми.",
            "100% fills the chosen area. Higher values zoom into the center. Keep values equal to retain the original ratio."));
        Flag(T("Определять чёрные полосы при старте","Detect black bars on start"),p.AutoBars,x=>p.AutoBars=x);
        Hint(body,T("Сравниваем четыре снимка одного окна через PrintWindow. В тёмных сценах и при сомнениях оставляем весь кадр.",
            "Checks four PrintWindow samples. Dark or ambiguous scenes keep the full frame."));
        Heading(body,T("Обработка изображения","Image processing"));
        var filter=new ComboBox{ItemsSource=new[]{T("По умолчанию","Default"),T("Ближайший пиксель","Nearest neighbor"),T("Билинейный","Bilinear"),T("Бикубический","Bicubic")},SelectedIndex=p.Filter};
        filter.SelectionChanged+=(s,e)=>p.Filter=filter.SelectedIndex;
        Row(body,T("Фильтр","Filter"),filter);
        Range(T("Резкость","Sharpness"),p.Sharp,0,100,x=>p.Sharp=x);
        Hint(body,T("Фильтры и резкость включают PrintWindow с обработкой на CPU. Для быстрой игры оставь DWM и резкость 0%.",
            "Filters and sharpening require CPU processing via PrintWindow. For speed, use DWM with 0% sharpening."));
        Heading(body,T("Перетаскивание в режиме точных кликов","Dragging with mapped clicks"));
        Flag(T("Перетаскивать в пикселях исходного окна","Drag in source pixels"),p.Compensate,x=>p.Compensate=x).ToolTip=
            T("При 100% один шаг равен пикселю исходника по обеим осям. Для движения за указателем оставь выключенным.",
              "At 100%, one step equals one source pixel on either axis. Leave off to follow the displayed pointer.");
        Range(T("Чувствительность X","Sensitivity X"),p.GainX,10,400,x=>p.GainX=x);
        Range(T("Чувствительность Y","Sensitivity Y"),p.GainY,10,400,x=>p.GainY=x);
        Flag(T("Raw Input для перетаскивания · эксперимент","Raw Input for dragging · experimental"),p.Raw,x=>p.Raw=x).ToolTip=
            T("Использовать смещения с устройства при перетаскивании. Попробуй, если обычное движение прерывается у края экрана.",
              "Read relative mouse movement during drags. Try this if dragging stops at the display edge.");
        Hint(body,T("Влияет только на движение с нажатой кнопкой. В прямом режиме игра сама получает движение. Скорость указателя Windows не меняется.",
            "Only affects dragging. Direct mode leaves input to the game. Windows pointer speed stays unchanged."));
        if(Selected!=null){
            Heading(body,T("Связанное окно","Linked window"));
            var others=Desktop.Windows().Where(t=>t.Handle!=Selected.Handle).ToList();
            var picker=new ComboBox{ItemsSource=new[]{T("Без второго окна","No second window")}.Concat(others.Select(t=>t.ProcessName+" · "+t.Title)).ToArray()};
            int at=others.FindIndex(t=>t.Path==p.Alternate&&t.Class==p.AlternateClass);
            if(at<0&&p.Alternate.Length>0){
                others.Add(new Target{Path=p.Alternate,Class=p.AlternateClass,Title=T("Закрыто","Closed")});
                picker.ItemsSource=new[]{T("Без второго окна","No second window")}.Concat(others.Select(t=>t.ProcessName+" · "+t.Title)).ToArray();
                at=others.Count-1;
            }
            picker.SelectedIndex=at+1;
            picker.SelectionChanged+=(s,e)=>{
                var t=picker.SelectedIndex>0?others[picker.SelectedIndex-1]:null;
                p.Alternate=t?.Path??"";p.AlternateClass=t?.Class??"";
            };
            Row(body,T("Второй процесс","Alternate process"),picker);
            Hint(body,T("Выбери уже открытое окно игры, если лаунчер передаёт ей запуск. Правило заголовка действует для обоих процессов.",
                "Select the running game if a launcher hands off to it. The title rule applies to both processes."));
        }
        w.ShowDialog();
    }
    void Bindings(){
        var codes=new List<int>{prefs.ToggleCode,prefs.HoldKey,prefs.CursorKey,prefs.CycleKey,prefs.PanelKey,prefs.RefreshKey,prefs.StopKey};
        var names=new List<string>{T("Растяг вкл / выкл","Toggle scaling"),T("Скрыть, пока держу","Hide while held"),T("Курсор","Cursor"),
            T("Следующий профиль","Next profile"),T("Открыть панель","Open panel"),T("Обновить в панели","Refresh in panel"),T("Стоп в панели","Stop in panel")};
        foreach(var p in prefs.Items){names.Add(p.Label);codes.Add(p.Binding);}
        var w=NewWindow(T("Сочетания клавиш","Shortcuts"),590,575);
        var buttons=new List<Button>();
        int capture=-1;
        var body=Sheet(w,()=>{
            if(codes[0]==0||codes.Any(c=>!Chord.Valid(c))||codes.Where(c=>c!=0).GroupBy(c=>c).Any(g=>g.Count()>1))
                throw new InvalidOperationException(T("Проверь повторы. У растяга должно быть сочетание.","Check for duplicates. Scaling requires a shortcut."));
            prefs.ToggleKey=codes[0];prefs.HoldKey=codes[1];prefs.CursorKey=codes[2];prefs.CycleKey=codes[3];prefs.PanelKey=codes[4];
            prefs.RefreshKey=codes[5];prefs.StopKey=codes[6];
            for(int i=0;i<prefs.Items.Count;i++)prefs.Items[i].Binding=codes[i+7];
            if(loaded!=null)draft.Binding=loaded.Binding;
            Write();KeyStatus();
        });
        Hint(body,T("Нажми на сочетание, затем введи новое. Для букв и цифр нужен модификатор. Поддерживаются Mouse 4 и 5. Esc отменяет ввод, Delete очищает.",
            "Click a binding, then press a key or Mouse 4/5. Letters and digits need a modifier. Esc cancels, Delete clears."));
        void Finish(int value){
            if(capture<0)return;
            if(value>=0&&!Chord.Valid(value)){buttons[capture].Content=T("Добавь Ctrl, Alt или Shift","Add Ctrl, Alt or Shift");return;}
            if(value>=0)codes[capture]=value;
            buttons[capture].Content=Chord.Text(codes[capture]);capture=-1;
        }
        for(int i=0;i<codes.Count;i++){
            if(i==7)Heading(body,T("Профили","Profiles"));
            int index=i;
            var b=ActionButton(Chord.Text(codes[i]),()=>{
                Finish(-1);capture=index;buttons[index].Content=T("Нажми клавишу…","Press a key…");
            });
            buttons.Add(b);Row(body,names[i],b);
        }
        body.Children.Add(ActionButton(T("Стандартные сочетания","Restore defaults"),()=>{
            Finish(-1);int[] defaults={0x679,0x67A,0x64D,0x678,0x677,116,27};
            for(int i=0;i<codes.Count;i++){codes[i]=i<7?defaults[i]:0;buttons[i].Content=Chord.Text(codes[i]);}
        }));
        w.PreviewKeyDown+=(s,e)=>{
            if(capture<0){if(e.Key==Key.Escape)w.Close();return;}
            e.Handled=true;
            Key key=e.Key==Key.System?e.SystemKey:e.Key;
            int vk=KeyInterop.VirtualKeyFromKey(key);
            if(vk>=160&&vk<=165||vk==91||vk==92||e.IsRepeat)return;
            Finish(key==Key.Delete?0:key==Key.Escape&&capture!=6?-1:vk|(Chord.Mods<<8));
        };
        w.PreviewMouseDown+=(s,e)=>{
            if(capture<0||e.ChangedButton!=MouseButton.XButton1&&e.ChangedButton!=MouseButton.XButton2)return;
            e.Handled=true;Finish((e.ChangedButton==MouseButton.XButton1?5:6)|(Chord.Mods<<8));
        };
        engine.EditingKeys=true;
        if(engine.Hot)Desktop.UnregisterHotKey(host,71);
        try{w.ShowDialog();}finally{engine.EditingKeys=false;engine.Register();KeyStatus();}
    }
}
}
