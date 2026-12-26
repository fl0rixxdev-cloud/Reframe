using System;
using System.Diagnostics;
using System.Windows.Threading;
using System.Windows.Interop;
using System.Windows.Forms;
using System.Drawing;
using H=System.IntPtr;
using static Reframe.Lang;
namespace Reframe {
internal sealed partial class Controller:IDisposable {
    readonly H host;
    readonly HwndSource messages;
    readonly Preferences prefs;
    readonly DispatcherTimer tick;
    readonly Desktop.EventProc foreground;
    readonly H listener;
    internal Session Current;
    internal bool Paused,Hot; internal int RegistrationError;
    bool stopping,automatic;
    readonly Stopwatch switchingFocus=new Stopwatch();
    readonly Stopwatch retry= new Stopwatch(), ruleTimer=Stopwatch.StartNew();
    Profile lost;
    H candidate;
    string changing;
    int stable;
    internal event Action<Target> Started;
    internal bool SuppressAuto;
    H last;
    readonly Rules rules;
    internal readonly TraceLog Log=new TraceLog();
    internal string RuleInfo=>Paused?T("пауза","paused"):SuppressAuto?T("идёт тест","test window"):rules.Reason;
    internal event Action<string> Warning;
    Target stoppedSource;
    internal Target Pending,Previous;
    internal Profile PendingMode,PreviousMode;
    readonly Stopwatch activation=new Stopwatch();
    internal bool Request(Target target,Profile profile){
        profile.Check();
        if(!target.Alive)throw new InvalidOperationException("Window closed");
        if(Desktop.IsIconic(target.Handle)||Desktop.GetForegroundWindow()!=target.Handle){
            if(Desktop.IsIconic(target.Handle))Desktop.ShowWindowAsync(target.Handle,9);
            else Desktop.SetForegroundWindow(target.Handle);
            if(Desktop.IsIconic(target.Handle)||Desktop.GetForegroundWindow()!=target.Handle){
                Pending=target;PendingMode=profile.Copy();activation.Restart();
                Changed?.Invoke(T("Растяг включится при возврате в окно","Waiting for the target window"),false);
                return false;
            }
        }
        Start(target,profile,true);return true;
    }
    internal void ClearPending(){Pending=null;PendingMode=null;activation.Reset();}
    Mailbox mailbox;
    Func<Command,(int,string)> dispatch;
    internal void Connect(Func<Command,(int,string)> run){
        dispatch=run;mailbox=new Mailbox(Mailbox.Name);
    }
    public event Action<string,bool> Changed;
    public event Action ToggleRequested, RestoreRequested;
    void Toggle(){if(Current!=null||Pending!=null)Stop();else ToggleRequested?.Invoke();}
    public string Shortcut=>Chord.Text(prefs.ToggleCode);
    public Controller(HwndSource source,Preferences settings){
        messages=source;host=source.Handle;prefs=settings;rules=new Rules(settings);Log.Enabled=settings.Developer;
        messages.AddHook(Hotkey);
        Register();
        tick=new DispatcherTimer(DispatcherPriority.Normal){Interval=TimeSpan.FromMilliseconds(45)};
        tick.Tick+=(s,e)=>Cycle();
        foreground=(hook,id,hwnd,obj,child,thread,time)=>{
            if(!stopping&&Current!=null)messages.Dispatcher.BeginInvoke(new Action(Cycle),DispatcherPriority.Input);
        };
        listener=Desktop.SetWinEventHook(3,3,H.Zero,foreground,0,0,0);
        tick.Start();
    }
    public void Register(){
        if(Hot)Desktop.UnregisterHotKey(host,71);
        held.Clear();int code=prefs.ToggleCode;
        Hot=(code&255)>6&&Desktop.RegisterHotKey(host,71,Chord.WinMods(code),code&255);RegistrationError=Hot?0:System.Runtime.InteropServices.Marshal.GetLastWin32Error();
    }
    H Hotkey(H hwnd,int msg,H w,H l,ref bool done){
        if(msg==786&&w==(H)71){done=true;if(!EditingKeys)try{Toggle();}catch(Exception e){Changed?.Invoke(e.Message,true);}}return H.Zero;
    }
    public void Stop(string why=null,bool fault=false){
        lost=null;var prev=Current;Current=null;Paused=true;
        stoppedSource=Pending??prev?.Source;
        Previous=stoppedSource??Previous;PreviousMode=PendingMode??prev?.Mode??PreviousMode;
        ClearPending();
        prev?.Dispose();rules.Reset();
        Log.Add(fault?"session failed":"stopped",false,fault);
        Changed?.Invoke(why??T("Остановлено. Автопрофили на паузе.","Stopped. Auto profiles paused."),fault);
    }
    public void Resume(){
        Paused=false;stoppedSource=null;last=H.Zero;rules.Reset();
        Changed?.Invoke(T("Автопрофили включены","Auto profiles enabled"),false);
    }
    public void Start(Target target,Profile profile,bool manual,bool stay=false){
        if(target==null||!target.Alive||!Desktop.IsWindowVisible(target.Handle))
            throw new InvalidOperationException(T("Окно закрыто. Обнови список.","Window closed. Refresh the list."));
        if(Desktop.IsIconic(target.Handle)){
            Desktop.ShowWindowAsync(target.Handle,9);
            throw new Exception(T("Окно свёрнуто. Восстанови его и повтори запуск.","Restore the minimized window and retry."));
        }
        if(!string.Equals(Desktop.ProcessPath(target.Pid),target.Path,StringComparison.OrdinalIgnoreCase))throw new Exception(T("Окно изменилось. Обнови список.","Window changed. Refresh the list."));
        if(manual&&!stay&&Desktop.GetForegroundWindow()!=target.Handle&&!Desktop.SetForegroundWindow(target.Handle))
            throw new Exception(T("Не удалось передать фокус. Используй автопрофиль.","Focus refused. Try an auto profile."));
        profile.Check();
        if(!profile.Resize)Viewport.Crop(target,Desktop.Client(target.Handle),profile);
        ClearPending();lost=null;automatic=!manual;changing=null;stable=0;ruleTimer.Restart();
        if(Current!=null&&Current.Source.Handle==target.Handle&&Current.ApplyLive(profile)){
            Changed?.Invoke(T("Профиль применён","Profile applied")+"  ·  "+profile.Label,false);return;
        }
        var before=Current;Current=null;before?.Dispose();
        Current=new Session(target,profile,Projection.Monitor(target,profile),Log);
        Current.Warning+=text=>Warning?.Invoke(text);
        int index=prefs.Items.FindIndex(p=>p.Id==profile.Id);
        Log.Add((manual?"manual":"automatic")+" start "+(index<0?"unsaved":"profile #"+(index+1)));
        var running=Current;running.EscapeRequested+=()=>{if(Current==running)Stop();};
        Paused=false;stoppedSource=null;last=target.Handle;
        Started?.Invoke(target);
        Changed?.Invoke(T("Растяг включён","Scaling active")+"  ·  "+target.ProcessName,false);
    }
    internal void Cycle(){
        if(stopping)return;
        try{
            mailbox?.Poll(dispatch);
            if(Program.Wake!=null && Program.Wake.WaitOne(0))RestoreRequested?.Invoke();
            CheckKeys();
            H fg=Desktop.GetForegroundWindow();
            // Between WM_ACTIVATE messages the foreground HWND can briefly be
            // null. Keep the UI queue free until the switch completes. Pointer
            // forwarding already requires the source itself to be foreground.
            if(fg==H.Zero&&Current?.View?.Visible==true&&!bypass&&Current.Source.Alive&&!Desktop.IsIconic(Current.Source.Handle)){
                if(!switchingFocus.IsRunning)switchingFocus.Start();
                if(switchingFocus.ElapsedMilliseconds<90)return;
            }else switchingFocus.Reset();
            if(fg!=last){last=fg;Log.Add(fg==Current?.Source.Handle?"focus on source":"focus changed",true);}
            if(Pending!=null){
                if(!Pending.Alive||!Desktop.IsWindowVisible(Pending.Handle)){
                    ClearPending();Changed?.Invoke(T("Окно закрыто","Window closed"),false);
                }else if(fg!=Pending.Handle||Desktop.IsIconic(fg))activation.Restart();
                else if(activation.ElapsedMilliseconds>=170&&Desktop.Responsive(fg)){
                    Start(Pending,PendingMode,true);
                }
            }
            if(Paused&&stoppedSource!=null&&!stoppedSource.Alive)Resume();
            if(Current!=null){
                Target src=Current.Source;
                if(!src.Alive||!Desktop.IsWindowVisible(src.Handle)){
                    var old=Current;Current=null;
                    if(!automatic){lost=old.Mode.Copy();if(!lost.Owner(src)){lost.Path=src.Path;lost.Class=src.Class;}candidate=H.Zero;retry.Restart();}
                    old.Dispose();rules.Reset();
                    Changed?.Invoke(T("Исходное окно закрыто","Source window closed"),false);
                }else{
                    bool focus=fg==src.Handle;
                    bool showing=Current.View?.Visible==true;
                    Current.Sync(focus&&!bypass,Projection.Monitor(src,Current.Mode));
                    if(showing!=(Current.View?.Visible==true))
                        Changed?.Invoke((bypass?T("Временно скрыто","Temporarily hidden"):focus?T("Растяг включён","Scaling active"):T("Скрыто до возврата в окно","Hidden until you switch back"))+"  ·  "+src.ProcessName,false);
                    if(focus){
                        if(automatic&&Pending==null&&!bypass&&ruleTimer.ElapsedMilliseconds>=360){
                            ruleTimer.Restart();
                            var now=Desktop.Inspect(fg);
                            if(now!=null){
                                var next=prefs.Match(now);
                                string key=next?.Id??"-";
                                if(key==changing)stable++;else{changing=key;stable=1;}
                                if(stable>=2&&key!=Current.Mode.Id){
                                    if(next?.Auto==true&&Desktop.GetForegroundWindow()==fg)Start(now,next,false);
                                    else{
                                        var prior=Current;Current=null;prior.Dispose();rules.Reset();
                                        Changed?.Invoke(T("Правило больше не подходит","Rule no longer matches"),false);
                                    }
                                }
                            }
                        }
                        return;
                    }
                }
            }
            if(Pending!=null||Paused||SuppressAuto)return;
            if(Current==null&&lost!=null&&ruleTimer.ElapsedMilliseconds>=250){
                ruleTimer.Restart();
                var now=Desktop.Inspect(fg);
                if(retry.ElapsedMilliseconds>15000)lost=null;
                else if(now!=null&&lost.Matches(now)&&Rules.Eligible(fg,Desktop.Client(fg))&&Desktop.Responsive(fg)){
                    if(candidate==fg&&Desktop.GetForegroundWindow()==fg){Start(now,lost,true,true);return;}
                    candidate=fg;
                }else candidate=H.Zero;
            }
            var (target,auto)=rules.Poll(fg,host);
            if(auto!=null)Start(target,auto,false);
        }catch(Exception ex){Log.Add("HRESULT 0x"+ex.HResult.ToString("X8"),false,true);Stop(ex.Message,true);}
    }
    public void Dispose(){
        stopping=true;tick.Stop();mailbox?.Dispose();if(listener!=H.Zero)Desktop.UnhookWinEvent(listener);
        if(Hot)Desktop.UnregisterHotKey(host,71);
        messages.RemoveHook(Hotkey);
        Current?.Dispose();Current=null;
    }
}
}


