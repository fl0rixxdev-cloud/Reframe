using System;
using System.IO;
using System.Windows.Forms;
using System.Reflection;
using System.Threading;
[assembly:AssemblyTitle("Reframe")]
[assembly:AssemblyProduct("Reframe")]
[assembly:AssemblyMetadata("License","GPL-3.0-only")]
[assembly:AssemblyVersion("1.0.0.0")]
[assembly:AssemblyFileVersion("1.0.0.6")]
[assembly:AssemblyInformationalVersion("1.0.0-rc.6")]
namespace Reframe {
internal static class Program {
    internal static string Standard=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Reframe","Desktop");
    internal static string Root=AppDomain.CurrentDomain.BaseDirectory;
    internal static string Marker=Path.Combine(Root,"portable.flag");
    internal static string Portable=Path.Combine(Root,"Data");
    internal static string Data=File.Exists(Marker)?Portable:Standard;
    internal static bool Testing;
    internal static EventWaitHandle Wake;
    internal static string Channel=@"Local\Reframe.Show.03";
    [System.Runtime.InteropServices.DllImport("user32")]
    internal static extern bool AllowSetForegroundWindow(int pid);
    internal static bool Claim(string channel, out EventWaitHandle signal,bool quiet=false){
        signal=new EventWaitHandle(false,EventResetMode.AutoReset,channel,out bool first);
        if(!first&&!quiet){
            using(var self=System.Diagnostics.Process.GetCurrentProcess()){
                foreach(var process in System.Diagnostics.Process.GetProcessesByName(self.ProcessName))
                using(process){
                    if(process.Id!=self.Id&&Desktop.ProcessPath(process.Id)==Application.ExecutablePath)AllowSetForegroundWindow(process.Id);
                }
            }
            signal.Set();
        }
        return first;
    }
    [STAThread] static int Main(string[] args){
        try{
            Application.EnableVisualStyles();
            if(args.Length>0){
                if(args[0]=="--restore-window"&&args.Length==2&&Guid.TryParseExact(args[1],"N",out var token))
                    return WindowBackup.Monitor(token);
                if(args[0]=="--wake-check" && args.Length==2 && Guid.TryParse(args[1],out var testId)){
                    var first=Claim(@"Local\Reframe.Test."+testId,out var testSignal);
                    testSignal.Dispose();return first?1:0;
                }
                if(args[0]=="--selfcheck"){Testing=true;return Checks.SelfCheck();}
                if(args[0]=="--orphan-probe"&&args.Length==3&&Guid.TryParseExact(args[1],"N",out var sample)&&int.TryParse(args[2],out var fixture))
                    return Checks.Interrupt(sample,fixture);
                if(args[0]=="--check-restore"){Testing=true;return Checks.VerifyRestore();}
                if(args.Length==1&&args[0].Equals("--check-mouse",StringComparison.OrdinalIgnoreCase)){
                    if(EventWaitHandle.TryOpenExisting(Channel,out var active)){
                        active.Dispose();
                        return Command.Output(5,"Exit Reframe from the tray before running the mouse check.",false);
                    }
                    Testing=true;return Checks.MouseProbe();
                }
                if(args[0]=="--test"){Testing=true;return Checks.Run();}
                if(args[0]=="--demo"){Lang.English=args.Length>1;Application.Run(new Demo());return 0;}
                if(args[0]=="--fixture"){Application.Run(new Fixture());return 0;}
                if(args[0]=="--preview")return Checks.Preview();
            }
            var cmd=Command.Parse(args);
            if(cmd==null)return Command.Output(2,Command.Help,false);
            if(cmd.Verb=="--help")return Command.Output(0,Command.Help,cmd.Silent);
            if(cmd.Verb!=null){
                var result=Mailbox.Send(Mailbox.Name,args,true);
                return Command.Output(result.Item1,result.Item2,cmd.Silent);
            }
            if(!Claim(Channel,out Wake,cmd.Silent)){Wake.Dispose();return 0;}
            using(Wake){WindowBackup.Recover();return AppShell.Run(cmd.Silent);}
        }catch(Exception ex){
            if(args.Length==0)MessageBox.Show(ex.Message,"Reframe");
            else Command.Output(1,ex.Message,false);
            return 1;
        }
    }
}
}

