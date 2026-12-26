using System;
using System.Drawing;
using System.Diagnostics;
using System.Runtime.InteropServices;
using H=System.IntPtr;
using static Reframe.Lang;

namespace Reframe {
internal sealed class Session:IDisposable {
    internal readonly Target Source;
    internal readonly Profile Mode;
    internal Surface View;
    internal event Action EscapeRequested;
    internal event Action<string> Warning;
    internal readonly Rectangle Original;
    internal readonly Size Goal;
    internal string Measurement=>"target="+(Goal.IsEmpty?"-":Layout.Dim(Goal))+" area="+
        (View==null?"-":Layout.Dim(View.CropRect.Size))+" output="+Layout.Dim(View==null?monitor.Size:View.Output.Size);
    readonly TraceLog log;
    Rectangle monitor;
    readonly Stopwatch since=Stopwatch.StartNew(),firstFrame=new Stopwatch();
    bool changed,warned,speedWarned,adjusted,settled,addedPopup;
    WindowBackup backup;
    Rectangle normal;
    bool waitingRestore,remeasured;
    Size requestedInsets;
    int removed;
    string reason;
    Size last;
    const int Popup=unchecked((int)0x80000000);
    const int FrameMask=0x00C40000;
    H Window=>Source.Handle;
    internal static Size Desired(Target t,Size client,Size display,Profile p){
        if(p.Resize&&p.X>0)return Layout.Fit(display,p);
        if((p.X!=0&&p.X*3!=p.Y*4)||!p.ContentOnly||!Viewport.Emulator(t)||p.Left+p.Top+p.Right+p.Bottom!=0)return Size.Empty;
        var area=Viewport.Inner(t,client,true);
        // Auto-fit a recognizable native 4:3 emulator view. Never infer a game's backing texture.
        if(Math.Abs(area.Width*3-area.Height*4)>6)return Size.Empty;
        var fit=Layout.Fit(display,new Profile{X=4,Y=3});
        return area.Height<fit.Height?fit:Size.Empty;
    }
    public Session(Target t,Profile p,Rectangle screen,TraceLog trace=null){
        Source=t;Mode=p.Copy();monitor=screen;log=trace;
        p.Check();
        if(!t.Alive||Desktop.IsIconic(Window))throw new Exception(T("Верни окно с панели задач.","Restore the source window."));
        Original=Desktop.Frame(Window);
        Size before=Desktop.Client(Window);
        Goal=Desired(t,before,screen.Size,p);
        if(Goal.IsEmpty)return;
        try{
            bool maximized=Desktop.IsZoomed(Window);
            if(maximized&&!(p.ContentOnly&&Viewport.NativeDisplay(t,before,out _))){
                reason=T("окно развёрнуто","window maximized");settled=true;return;
            }
            if(Goal.Width>screen.Width||Goal.Height>screen.Height){
                reason=T("цель больше экрана","target exceeds display");settled=true;return;
            }
            var inner=Viewport.Inner(Source,before,p.ContentOnly);
            if(inner.Width==Goal.Width+p.Left+p.Right&&inner.Height==Goal.Height+p.Top+p.Bottom){settled=true;return;}
            var style=Desktop.GetWindowLongW(Window,-16);
            if(!Desktop.Responsive(Window)){reason=T("окно занято","window busy");settled=true;return;}
            try{backup=WindowBackup.Arm(t,Original,style,log);}
            catch(Exception e){reason=e.Message;settled=true;return;}
            if(maximized){
                normal=Desktop.NormalBounds(Window);
                if(normal.Width<1||normal.Height<1||!Desktop.ShowWindowAsync(Window,9)){
                    reason=T("не удалось вернуть оконный режим","could not restore window");settled=true;return;
                }
                changed=waitingRestore=true;since.Restart();return;
            }
            Resize(inner,before,style);
        }catch{Restore();throw;}
    }
    void Resize(Rectangle inner,Size before,int style){
        var p=Mode;var screen=monitor;
        requestedInsets=new Size(before.Width-inner.Width,before.Height-inner.Height);
        var initial=Desktop.Frame(Window);
        int clientH=Goal.Height+before.Height-inner.Height+p.Top+p.Bottom;
        int clientW=Goal.Width+before.Width-inner.Width+p.Left+p.Right;
        // Only request a popup when a toolbar needs space beyond the display.
        // An ordinary client that fits should retain the app's normal size limits.
        bool oversize=clientH>screen.Height||clientW>screen.Width;
        bool framed=initial.Height-before.Height>=16;
        if(oversize&&removed!=0&&(style&Popup)==0){
            if(Desktop.SetWindowLongW(Window,-16,style|Popup)!=0){
                addedPopup=true;
                if(!Desktop.SetWindowPos(Window,H.Zero,0,0,0,0,0x37))WinError("frame");
            }else WinError("style");
        }else if((framed||oversize)&&(style&FrameMask)!=0&&(initial.Height-before.Height+clientH>screen.Height||
            initial.Width-before.Width+clientW>screen.Width)){
            if(!Desktop.Responsive(Window)){reason=T("окно занято","window busy");settled=true;return;}
            if(Desktop.SetWindowLongW(Window,-16,(style&~FrameMask)|(oversize?Popup:0))!=0){
                removed=style&FrameMask;addedPopup=oversize&&(style&Popup)==0;
                if(!Desktop.SetWindowPos(Window,H.Zero,0,0,0,0,0x37))WinError("frame");
            }else WinError("style");
        }
        Move(Goal,inner,before);
    }
    void WinError(string op){
        var error=Marshal.GetLastWin32Error();
        reason=T("ошибка Windows ","Windows error ")+error;
        log?.Add(op+" Win32 "+error,false,true);
    }
    void Move(Size goal,Rectangle inner,Size before){
        int w=goal.Width+Mode.Left+Mode.Right+before.Width-inner.Width;
        int h=goal.Height+Mode.Top+Mode.Bottom+before.Height-inner.Height;
        if(w>16384||h>16384||(long)w*h>32000000)throw new ArgumentException(T("Слишком большие отступы.","Margins too large."));
        var frame=Desktop.Frame(Window);
        var now=Desktop.Client(Window);
        Point origin=Point.Empty;Desktop.MapWindowPoints(Window,H.Zero,ref origin,1);
        int x=monitor.Left+(monitor.Width-goal.Width)/2-inner.Left-Mode.Left-(origin.X-frame.Left);
        int y=monitor.Top+(monitor.Height-goal.Height)/2-inner.Top-Mode.Top-(origin.Y-frame.Top);
        var box=new Rectangle(x,y,w+frame.Width-now.Width,h+frame.Height-now.Height);
        if(Desktop.Move(Window,box)){
            changed=true;log?.Add("requested client "+w+"x"+h+" frame="+box,true);
        }else{WinError("resize");settled=true;}
        since.Restart();
    }
    bool RefitToolbar(Size size,Rectangle inner){
        int inset=size.Height-inner.Height;
        if(remeasured||adjusted||!changed||inner.Width!=size.Width||inner.Top<4||inset>240)return false;
        // A window may clamp its initial request to the display height while
        // creating its toolbar. Give this exact shortfall a single retry.
        bool lostInset=size.Width==Goal.Width+Mode.Left+Mode.Right&&size.Height==Goal.Height+Mode.Top+Mode.Bottom;
        if(inset<=requestedInsets.Height&&!lostInset)return false;
        remeasured=true;
        log?.Add("toolbar refit "+inset+" px",true);
        Resize(inner,size,Desktop.GetWindowLongW(Window,-16));
        return true;
    }
    bool Ready(){
        if(Goal.IsEmpty||settled)return true;
        if(since.ElapsedMilliseconds<140)return false;
        var size=Desktop.Client(Window);
        var inner=Viewport.Inner(Source,size,Mode.ContentOnly);
        if(waitingRestore){
            if(Desktop.IsZoomed(Window)||!Viewport.NativeDisplay(Source,size,out inner)){
                if(since.ElapsedMilliseconds<1000)return false;
                reason=T("область Android ещё не готова","Android view not ready");settled=true;return true;
            }
            waitingRestore=false;
            Resize(inner,size,Desktop.GetWindowLongW(Window,-16));
            return false;
        }
        int w=inner.Width-Mode.Left-Mode.Right,h=inner.Height-Mode.Top-Mode.Bottom;
        if(w==Goal.Width&&h==Goal.Height){settled=true;return true;}
        if(since.ElapsedMilliseconds<260)return false;
        // A toolbar can be created after the first move. Measure its height
        // before treating a smaller content region as an application limit.
        if(RefitToolbar(size,inner))return false;
        if(!adjusted){
            adjusted=true;
            // Preserve complete content if the owner imposed a smaller maximum.
            int a=Goal.Width,b=Goal.Height;
            while(b!=0){int r=a%b;a=b;b=r;}
            int dx=Goal.Width/a,dy=Goal.Height/a;
            int units=Math.Min(a,Math.Min(w/dx,h/dy));
            if(units>0&&(w!=dx*units||h!=dy*units)){
                Move(new Size(dx*units,dy*units),inner,size);return false;
            }
        }
        settled=true;return true;
    }
    internal void Sync(bool focus,Rectangle display){
        if(!Source.Alive||!focus||Desktop.IsIconic(Window)){View?.Suspend();return;}
        if(View==null){
            if(!Ready())return;
            View=new Surface(Source,Mode,display);
            View.EscapeRequested+=()=>EscapeRequested?.Invoke();
            View.InputError+=text=>{EscapeRequested?.Invoke();Warning?.Invoke(text);};
            View.SpeedWarning+=text=>{log?.Add(text,false,true);Warning?.Invoke(text);};
            View.Prepare();firstFrame.Start();
        }
        monitor=display;View.Present(monitor);
        if(!speedWarned&&Mode.ProjectCursor&&Mode.UniformSpeed&&!View.RawActive&&
           AxisScale.For(View.CropRect.Size,View.Output.Size).Active){
            speedWarned=true;
            var warning=T("Нет данных о движении мыши. Коррекция недоступна.","Mouse movement unavailable. Speed correction inactive.");
            log?.Add(warning,false,true);Warning?.Invoke(warning);
        }
        var actual=View.Content.Size;
        if(actual!=last){
            // Some apps create the child view after the first presentation.
            // Reuse the same surface. Never keep chasing a later user resize.
            if(!Goal.IsEmpty&&actual!=Goal&&changed&&!remeasured&&!adjusted&&!warned&&
               Mode.ContentOnly&&firstFrame.ElapsedMilliseconds<=1600){
                var client=Desktop.Client(Window);
                RefitToolbar(client,Viewport.Inner(Source,client,true));
            }
            last=actual;since.Restart();
            log?.Add(Measurement,true);
        }
        if(!Goal.IsEmpty&&actual!=Goal&&!warned&&since.ElapsedMilliseconds>430){
            warned=true;
            string text=Layout.Dim(Goal)+" → "+Layout.Dim(actual)+" · "+
              (reason??T("приложение ограничило размер","app limited the size"))+
              T(". Возможна потеря резкости.",". Sharpness may be reduced.");
            log?.Add(text,false,true);Warning?.Invoke(text);
        }
    }
    internal bool ApplyLive(Profile p){
        var q=Mode;
        if(q.Direct!=p.Direct||q.ProjectCursor!=p.ProjectCursor||Projection.Software(q)!=Projection.Software(p)||q.Resize!=p.Resize||
            q.Display!=p.Display||q.X!=p.X||q.Y!=p.Y||q.ContentOnly!=p.ContentOnly||
            q.Pixels!=p.Pixels||q.Top!=p.Top||q.Bottom!=p.Bottom||q.Left!=p.Left||q.Right!=p.Right)return false;
        q.ZoomX=p.ZoomX;q.ZoomY=p.ZoomY;q.Preserve=p.Preserve;q.Filter=p.Filter;q.Sharp=p.Sharp;q.Fallback=p.Fallback;
        q.UniformSpeed=p.UniformSpeed;q.Compensate=p.Compensate;q.Raw=p.Raw;q.GainX=p.GainX;q.GainY=p.GainY;q.AutoBars=p.AutoBars;
        q.Label=p.Label;q.Id=p.Id;q.Match=p.Match;q.Path=p.Path;q.Class=p.Class;q.Alternate=p.Alternate;q.AlternateClass=p.AlternateClass;
        View?.Reproject();View?.ReconnectInput();return true;
    }
    void Restore(){
        if((changed||removed!=0)&&Source.Alive){
            bool ok=true;
            if(removed!=0){
                int now=Desktop.GetWindowLongW(Window,-16);
                if(Desktop.SetWindowLongW(Window,-16,(addedPopup?now&~Popup:now)|removed)==0){WinError("restore style");ok=false;}
            }
            int flags=Desktop.Responsive(Window)?0x14:0x4014;
            if(!normal.IsEmpty){
                if(!Desktop.RestoreMaximized(Window,normal)){WinError("restore maximized");ok=false;}
            }else if(!Desktop.SetWindowPos(Window,H.Zero,Original.X,Original.Y,Original.Width,Original.Height,
                flags|(removed==0?0:0x20))){WinError("restore bounds");ok=false;}
            if(ok)backup?.Clear();
            log?.Add("restored bounds "+Layout.Dim(Original.Size),true);
        }
        else backup?.Clear();
        changed=false;removed=0;
    }
    public void Dispose(){
        try{View?.Dispose();View=null;}finally{Restore();}
    }
}
}




