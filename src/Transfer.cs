using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Xml;
using System.Xml.Serialization;
using static Reframe.Lang;
namespace Reframe {
internal static class ProfileFile {
    static readonly XmlSerializer codec=new XmlSerializer(typeof(List<Profile>));
    internal static List<Profile> Load(Stream file){
        using(var r=XmlReader.Create(file,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=2000000})){
            var items=(List<Profile>)codec.Deserialize(r);
            if(items==null||items.Count==0||items.Count>256)throw new InvalidDataException("1–256 profiles");
            foreach(var p in items){
                if(p==null||string.IsNullOrWhiteSpace(p.Class)||string.IsNullOrWhiteSpace(p.Label)||!ValidPath(p.Path)||
                    !string.IsNullOrEmpty(p.Alternate)&&(!ValidPath(p.Alternate)||string.IsNullOrEmpty(p.AlternateClass)))throw new InvalidDataException("Invalid profile");
                p.Check();
                p.Id=Guid.NewGuid().ToString("N");p.Auto=false;p.Binding=0;
            }
            return items;
        }
    }
    static bool ValidPath(string path)=>!string.IsNullOrWhiteSpace(path)&&path.Length>3&&path.Length<=2048&&
        char.IsLetter(path[0])&&path[1]==':'&&path[2]=='\\'&&path.EndsWith(".exe",StringComparison.OrdinalIgnoreCase);
    internal static void Save(Stream file,IEnumerable<Profile> profiles){codec.Serialize(file,profiles.ToList());}
    internal static bool Duplicate(Profile a,Profile b)=>string.Equals(a.Path,b.Path,StringComparison.OrdinalIgnoreCase)&&
        a.Class==b.Class&&string.Equals(a.Match,b.Match,StringComparison.OrdinalIgnoreCase);
}
internal sealed partial class AppShell {
    void Export(IEnumerable<Profile> profiles){
        if(!profiles.Any())throw new InvalidOperationException(T("Список пуст.","No profiles."));
        var dialog=new Microsoft.Win32.SaveFileDialog{FileName="Reframe-profiles.xml",Filter="Reframe XML|*.xml",Title=T("Экспорт с путями к программам","Export including program paths")};
        if(dialog.ShowDialog(win)!=true)return;
        using(var stream=dialog.OpenFile())ProfileFile.Save(stream,profiles);
        Status(T("Профили экспортированы","Profiles exported"));
    }
    void Import(){
        var dialog=new Microsoft.Win32.OpenFileDialog{Filter="Reframe XML|*.xml"};
        if(dialog.ShowDialog(win)!=true)return;
        List<Profile> incoming;
        using(var stream=dialog.OpenFile())incoming=ProfileFile.Load(stream);
        var merged=prefs.Items.ToList();
        foreach(var p in incoming){
            if(merged.Any(old=>ProfileFile.Duplicate(old,p)&&(!p.Variant&&!old.Variant||p.Label==old.Label)))continue;
            string label=p.Label;
            for(int n=2;merged.Any(old=>string.Equals(old.Label,p.Label,StringComparison.OrdinalIgnoreCase));n++)
                p.Label=label.Substring(0,Math.Min(label.Length,74))+" ("+n+")";
            merged.Add(p);
        }
        int count=merged.Count-prefs.Items.Count;
        if(count==0){Status(T("Все правила уже есть.","All rules already exist."));return;}
        if(MessageBox.Show(win,T("Добавить профилей без авторастяга и горячих клавиш? ","Import profiles with auto-start and shortcuts off? ")+count+
            T("\nПовторяющиеся правила пропущены. Проверь пути к EXE.","\nDuplicate rules skipped. Check the EXE paths."),
            "Reframe",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
        var oldList=prefs.Items;prefs.Items=merged;
        try{Write();}catch{prefs.Items=oldList;throw;}
        ShowProfiles(merged.Last().Id);Status(T("Добавлено профилей · ","Imported profiles · ")+count);
    }
    ContextMenu ProfileMenu(Profile p){
        var menu=new ContextMenu();
        void Add(string name,Action op){
            var item=new MenuItem{Header=name};
            item.Click+=(s,e)=>Guard(()=>{ShowProfiles(p.Id);op();});
            menu.Items.Add(item);
        }
        Add(T("Включить","Start"),()=>RunProfile(p));
        Add(T("Параметры окна","Window settings"),Use);
        Add(T("Переименовать","Rename"),()=>{Field("ProfileName").Focus();Field("ProfileName").SelectAll();});
        Add(T("Создать копию","Duplicate"),()=>CopyVariant(p));
        Add(T("Привязать к выбранному окну","Bind to selected window"),()=>{
            if(Selected==null)throw new InvalidOperationException(T("Сначала выбери окно во вкладке «Экран».","Select a window first."));
            var changed=p.Copy();changed.Path=Selected.Path;changed.Class=Selected.Class;changed.Alternate=changed.AlternateClass="";
            Put(changed);ShowProfiles(p.Id);SelectTarget();
        });
        Add(T("Экспорт XML","Export XML"),()=>Export(new[]{p}));
        Add(T("Удалить","Delete"),Delete);
        return menu;
    }
    void CopyVariant(Profile input){
        var p=input.Copy();p.Id=Guid.NewGuid().ToString("N");p.Auto=false;p.Binding=0;p.Variant=prefs.Items.Any(old=>!old.Variant&&ProfileFile.Duplicate(old,p));
        string title=p.Label.Substring(0,Math.Min(70,p.Label.Length));
        for(int n=2;;n++){
            p.Label=title+" ("+n+")";
            if(!prefs.Items.Any(i=>string.Equals(p.Label,i.Label,StringComparison.OrdinalIgnoreCase)))break;
        }
        Put(p);ShowProfiles(p.Id);Field("ProfileName").Focus();Field("ProfileName").SelectAll();
    }
}
}
