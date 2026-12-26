using System;
using System.Windows;
using Microsoft.Win32;
using static Reframe.Lang;
namespace Reframe {
internal sealed class Startup {
    const string Key=@"Software\Microsoft\Windows\CurrentVersion\Run";
    const string Entry="Reframe";
    readonly bool simulate;
    internal string SimulatedValue;
    internal Startup(bool test){simulate=test;}
    internal string Read(){
        if(simulate)return SimulatedValue;
        using(var key=Registry.CurrentUser.OpenSubKey(Key))return key?.GetValue(Entry) as string;
    }
    internal static string Line(bool quiet)=>"\""+System.Windows.Forms.Application.ExecutablePath+"\""+(quiet?" --silent":"");
    internal void Set(bool launch,bool quiet){
        string value=launch?Line(quiet):null;
        if(simulate){SimulatedValue=value;return;}
        using(var key=Registry.CurrentUser.CreateSubKey(Key)){
            if(value==null)key.DeleteValue(Entry,false);
            else key.SetValue(Entry,value,RegistryValueKind.String);
        }
        if(Read()!=value)throw new InvalidOperationException(T("Windows не сохранила автозапуск.","Windows did not save the startup entry."));
    }
}
internal sealed partial class AppShell {
    Startup startup;
    internal DeveloperPanel tools;
    void ConfigureSettings(){
        startup=new Startup(preview||Program.Testing);
        try{
            string value=startup.Read();
            Toggle("Startup").IsChecked=!string.IsNullOrEmpty(value);
            Toggle("Quiet").IsChecked=value==null?prefs.Silent:value.EndsWith(" --silent",StringComparison.OrdinalIgnoreCase);
        }catch{Toggle("Startup").IsEnabled=false;}
        Toggle("Quiet").IsEnabled=Toggle("Startup").IsChecked==true;
        Toggle("Startup").Click+=(s,e)=>ChangeLogin();
        Toggle("Quiet").Click+=(s,e)=>ChangeLogin();
        Toggle("Developer").IsChecked=prefs.Developer;
        Btn("Tools").Visibility=prefs.Developer?Visibility.Visible:Visibility.Collapsed;
        Toggle("Developer").Click+=(s,e)=>Guard(()=>{
            prefs.Developer=Toggle("Developer").IsChecked==true;
            Btn("Tools").Visibility=prefs.Developer?Visibility.Visible:Visibility.Collapsed;
            if(engine!=null){
                engine.Log.Enabled=prefs.Developer;
                if(!prefs.Developer){tools?.Close();engine.Log.Clear();engine.Log.Verbose=false;}
            }
            Write();
        });
        Wire("Tools",()=>{
            if(!prefs.Developer||engine==null)return;
            if(tools==null){
                tools=new DeveloperPanel(win,engine);
                tools.Closed+=(s,e)=>tools=null;
            }
            tools.Show();tools.Activate();
        });
    }
    void ChangeLogin(){
        Guard(()=>{
            try{
                startup.Set(Toggle("Startup").IsChecked==true,Toggle("Quiet").IsChecked==true);
                prefs.Silent=Toggle("Quiet").IsChecked==true;Write();
                Status(T("Настройки запуска сохранены","Startup options saved"));
            }finally{
                string value=startup.Read();
                Toggle("Startup").IsChecked=!string.IsNullOrEmpty(value);
                Toggle("Quiet").IsEnabled=Toggle("Startup").IsChecked==true;
                Toggle("Quiet").IsChecked=value==null?prefs.Silent:value.EndsWith(" --silent",StringComparison.OrdinalIgnoreCase);
            }
        });
    }
}
}
