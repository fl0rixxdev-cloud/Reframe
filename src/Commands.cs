using System;
using System.Diagnostics;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Linq;
using System.Text;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using H=System.IntPtr;

namespace Reframe {
internal sealed class Command {
    internal string Verb, Name, Target;
    internal bool Silent;
    internal const string Help=@"Reframe 1.0 RC6
  Reframe.exe [--silent]
  Reframe.exe --start | --toggle [--profile ""Name""] [--target game.exe|PID] [--silent]
  Reframe.exe --stop | --status | --resume [--silent]
  Reframe.exe --check-mouse   (interactive desktop, exit Reframe first)
Use an open window. A named profile with an explicit target is a one-time override.
0 OK, 1 error, 2 syntax, 3 not found, 4 ambiguous, 5 busy or unavailable.";
    internal static Command Parse(string[] args){
        var c=new Command();
        for(int i=0;i<args.Length;i++){
            var a=args[i].ToLowerInvariant();
            switch(a){
                case "--start":case "--toggle":case "--stop":case "--help":case "--status":case "--resume":
                    if(c.Verb!=null)return null;c.Verb=a;break;
                case "--silent":if(c.Silent)return null;c.Silent=true;break;
                case "--profile":case "--target":
                    if(++i>=args.Length)return null;
                    var v=args[i].Trim();
                    if(v.Length==0||v.Length>1024||v.StartsWith("--")||v.Any(char.IsControl))return null;
                    if(a=="--target"){if(c.Target!=null)return null;c.Target=v;}
                    else {if(c.Name!=null)return null;c.Name=v;}
                    break;
                default:return null;
            }
        }
        if(c.Name!=null||c.Target!=null){
            c.Verb=c.Verb??"--start";
            if(c.Verb!="--start"&&c.Verb!="--toggle")return null;
        }
        return c;
    }
    internal bool Matches(Target t)=>Target==null||Target==t.Pid.ToString()||
        new[]{t.Path,Path.GetFileName(t.Path),t.ProcessName}.Contains(Target,StringComparer.OrdinalIgnoreCase);
    internal static int Output(int code,string message,bool silent){
        if(!silent)try{
            if(GetStdHandle(-11)==H.Zero||GetStdHandle(-11)==(H)(-1))AttachConsole(-1);
            var handle=GetStdHandle(-11);
            string line=message+Environment.NewLine;
            if(!WriteConsoleW(handle,line,line.Length,out _,H.Zero)){
                byte[] b=Encoding.UTF8.GetBytes(line);
                using(var stream=Console.OpenStandardOutput()){stream.Write(b,0,b.Length);stream.Flush();}
            }
        }catch(IOException){}
        return code;
    }
    [DllImport("kernel32")] static extern H GetStdHandle(int id);
    [DllImport("kernel32")] static extern bool AttachConsole(int id);
    [DllImport("kernel32",CharSet=CharSet.Unicode)] static extern bool WriteConsoleW(H h,string s,int n,out int written,H reserved);
}

// One bounded mailbox per interactive logon. Only the main dispatcher touches windows.
// Writers are serialized. A request ID prevents a timed-out reply from reaching another client.
internal sealed class Mailbox:IDisposable {
    readonly MemoryMappedFile file;
    readonly MemoryMappedViewAccessor view;
    readonly EventWaitHandle pending,done;
    const int Capacity=32768, Reply=16384;
    internal static string Name{
        get{using(var user=System.Security.Principal.WindowsIdentity.GetCurrent())return Program.Channel+".04."+user.User.Value;}
    }
    internal Mailbox(string name){
        file=MemoryMappedFile.CreateOrOpen(name,Capacity);
        view=file.CreateViewAccessor();
        pending=new EventWaitHandle(false,EventResetMode.AutoReset,name+".request");
        done=new EventWaitHandle(false,EventResetMode.AutoReset,name+".reply");
        view.Write(0,Desktop.OwnPid);
    }
    static string Read(MemoryMappedViewAccessor m,int pos){
        int length=m.ReadInt32(pos);
        if(length<0||length>Reply-32)return "";
        byte[] b=new byte[length];m.ReadArray(pos+4,b,0,length);
        return Encoding.UTF8.GetString(b);
    }
    static void Write(MemoryMappedViewAccessor m,int pos,string text){
        var b=Encoding.UTF8.GetBytes(text);
        if(b.Length>Reply-32)throw new IOException("Command too long");
        m.Write(pos,b.Length);m.WriteArray(pos+4,b,0,b.Length);
    }
    internal void Poll(Func<Command,(int,string)> run){
        if(!pending.WaitOne(0))return;
        long id=view.ReadInt64(8);
        (int code,string text) result=(2,"Invalid command");
        try{
            var c=Command.Parse(Read(view,24).Split('\n'));
            if(c?.Verb!=null&&view.ReadInt64(16)>=DateTime.UtcNow.Ticks)result=run(c);
        }catch(Exception ex){result=(1,ex.Message);}
        if(view.ReadInt64(8)!=id)return;
        Write(view,Reply+12,result.text.Length>1024?result.text.Substring(0,1024):result.text);
        view.Write(Reply+8,result.code);view.Write(Reply,id);done.Set();
    }
    internal static (int,string) Send(string name,string[] args,bool launch){
        using(var gate=new Mutex(false,name+".gate")){
            try{if(!gate.WaitOne(6000))return (5,"Busy");}catch(AbandonedMutexException){}
            try{
                EventWaitHandle running=null;
                if(launch&&!EventWaitHandle.TryOpenExisting(Program.Channel,out running)){
                    if(args.Contains("--stop",StringComparer.OrdinalIgnoreCase)||args.Contains("--status",StringComparer.OrdinalIgnoreCase))return (0,"stopped");
                    using(var child=Process.Start(new ProcessStartInfo(Application.ExecutablePath,"--silent"){UseShellExecute=false})){
                        Program.AllowSetForegroundWindow(child.Id);
                    }
                }else if(launch)running.Dispose();
                var clock=Stopwatch.StartNew();
                while(clock.ElapsedMilliseconds<5500){
                    try{
                        using(var request=EventWaitHandle.OpenExisting(name+".request"))
                        using(var reply=EventWaitHandle.OpenExisting(name+".reply"))
                        using(var f=MemoryMappedFile.OpenExisting(name))
                        using(var m=f.CreateViewAccessor(0,Capacity)){
                            int pid=m.ReadInt32(0);
                            if(pid<=0){Thread.Sleep(15);continue;}
                            if(Desktop.ProcessPath(pid)==Application.ExecutablePath)Program.AllowSetForegroundWindow(pid);
                            long id=BitConverter.ToInt64(Guid.NewGuid().ToByteArray(),0);
                            reply.Reset();m.Write(8,id);m.Write(16,DateTime.UtcNow.AddSeconds(3).Ticks);
                            Write(m,24,string.Join("\n",args));request.Set();
                            while(reply.WaitOne(3200)){
                                if(m.ReadInt64(Reply)==id)return (m.ReadInt32(Reply+8),Read(m,Reply+12));
                                if(clock.ElapsedMilliseconds>=8500)break;
                            }
                            break;
                        }
                    }catch(WaitHandleCannotBeOpenedException){Thread.Sleep(40);}
                     catch(FileNotFoundException){Thread.Sleep(40);}
                }
                return (5,"Reframe 1.0 RC6 is unavailable. Close any older instance.");
            }finally{gate.ReleaseMutex();}
        }
    }
    public void Dispose(){pending.Dispose();done.Dispose();view.Dispose();file.Dispose();}
}
internal sealed partial class AppShell {
    internal (int,string) Execute(Command cmd){
        var current=engine.Current;
        if(cmd.Verb=="--status"&&engine.Pending!=null)return (0,"waiting "+engine.Pending.Pid);
        if(cmd.Verb=="--toggle"&&engine.Pending!=null&&cmd.Matches(engine.Pending)&&
                (cmd.Name==null||string.Equals(cmd.Name,engine.PendingMode.Label,StringComparison.OrdinalIgnoreCase))){
            engine.ClearPending();Footer();Status(Lang.T("Ожидание отменено","Cancelled"));return (0,"cancelled");
        }
        if(cmd.Verb=="--status")return (0,current==null?(engine.Paused?"paused":"idle"):
            (current.View?.Visible==true?"active":"waiting")+" "+current.Source.Pid+" "+current.Measurement);
        if(cmd.Verb=="--resume"){engine.Resume();return (0,"resumed");}
        if(cmd.Verb=="--stop"||cmd.Verb=="--toggle"&&current!=null&&cmd.Matches(current.Source)&&
            (cmd.Name==null||string.Equals(cmd.Name,current.Mode.Label,StringComparison.OrdinalIgnoreCase))){
            if(current!=null||engine.Pending!=null)engine.Stop();return (0,"stopped");
        }
        if(cmd.Verb!="--start"&&cmd.Verb!="--toggle")return (2,"Invalid command");
        Profile rule=null;
        if(cmd.Name!=null){
            var match=prefs.Items.Where(x=>string.Equals(x.Label,cmd.Name,StringComparison.OrdinalIgnoreCase)).ToList();
            if(match.Count!=1)return match.Count==0?(3,"Profile not found"):(4,"Duplicate profile name");
            rule=match[0];
        }
        Target t;
        if(cmd.Target==null&&rule==null){
            t=(engine.Previous?.Alive==true?engine.Previous:null)??Selected??Desktop.Inspect(Desktop.GetForegroundWindow());
            if(t!=null&&(t.Class=="ConsoleWindowClass"||t.Class=="CASCADIA_HOSTING_WINDOW_CLASS"))t=null;
        }else{
            var matches=Desktop.Windows().Where(x=>cmd.Target!=null?cmd.Matches(x):rule.Matches(x)).ToList();
            if(matches.Count>1)return (4,"Multiple matching windows. Use a PID or a more specific profile.");
            t=matches.SingleOrDefault();
        }
        if(t==null||!t.Alive)return (3,"No matching open window");
        var p=rule??(cmd.Target==null&&engine.Previous?.Handle==t.Handle?engine.PreviousMode:null)??(Selected?.Handle==t.Handle?Read():prefs.Match(t))??new Profile();
        if(current!=null&&current.Source.Handle==t.Handle&&Desktop.GetForegroundWindow()==t.Handle&&rule==null)return (0,"already active");
        live=false;DropMirror();bool started=engine.Request(t,p);
        return (0,(started?"started ":"waiting ")+t.Pid);
    }
}
}
