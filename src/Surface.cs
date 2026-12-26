using System;
using System.Drawing;
using System.Windows.Forms;
using System.Drawing.Drawing2D;
using System.Threading;
using System.Diagnostics;
using H=System.IntPtr;
using static Reframe.Lang;

namespace Reframe {
// Only the preview and the surface own thumbnail registrations. No per-frame copy in DWM mode.
internal sealed partial class Surface:Form {
    internal readonly Target Source;
    internal readonly Profile Mode;
    internal Rectangle CropRect {get;private set;}
    internal Rectangle Content {get;private set;}
    internal event Action EscapeRequested;
    internal event Action<string> InputError;
    readonly Stopwatch geometry=Stopwatch.StartNew();
    Size lastSize;
    Thumbnail link;
    Bitmap frame;
    volatile bool busy;
    int failures;
    long started;
    H mouseOwner;
    int down;
    Point prev;
    // Chromium checks WindowFromPoint again at the mapped screen location.
    // A visible nontransparent overlay can make it discard the event.
    bool Widget=>Source?.Class?.StartsWith("Chrome_WidgetWin_",StringComparison.Ordinal)==true;
    protected override bool ShowWithoutActivation=>true;
    protected override CreateParams CreateParams {
        get {
            var cp=base.CreateParams;
            cp.ExStyle|=0x08000080; // never activate, not listed in Alt+Tab
            if(Mode!=null&&Mode.Direct)cp.ExStyle|=0x80020;
            else if(Widget)cp.ExStyle|=0x80000;
            return cp;
        }
    }
    public Surface(Target src,Profile mode,Rectangle screen){
        Text=T("Reframe · Вывод","Reframe · Output");
        Source=src;Mode=mode;FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;
        AutoScaleMode=AutoScaleMode.None;ShowInTaskbar=false;BackColor=Color.Black;Bounds=screen;
        DoubleBuffered=Projection.Software(mode);
    }
    public void Prepare(){
        PreparePointer();
        if((Mode.Direct||Widget)&&!Desktop.SetLayeredWindowAttributes(Handle,0,255,2))
            throw new Exception(T("Недоступен прямой ввод.","Direct input unavailable."));
        int off=1;Desktop.DwmSetWindowAttribute(Handle,3,ref off,4);
        int square=1;Desktop.DwmSetWindowAttribute(Handle,33,ref square,4);
        if(!Projection.Software(Mode))link=new Thumbnail(Handle,Source.Handle);
        UpdateCropRect();
    }
    public void Present(Rectangle monitor){
        bool resized=Bounds!=monitor;
        if(resized)Bounds=monitor;
        UpdateCropRect(resized);
        if(Mode.ProjectCursor){
            var origin=CropRect.Location;
            Desktop.MapWindowPoints(Source.Handle,H.Zero,ref origin,1);
            if(!monitor.Contains(new Rectangle(origin,CropRect.Size)))
                throw new InvalidOperationException(T("Игровой курсор требует, чтобы кадр игры целиком помещался на выбранном экране.","Game cursor requires the game image to fit on the selected display."));
        }
        if(!Visible){
            Show();
            if(!Mode.Direct){Listen(Mode.Raw||Mode.ProjectCursor);observer=new CursorObserver(Source);StartTravel();cursorPoll.Start();}
            Desktop.SetWindowPos(Handle,(H)(-1),monitor.X,monitor.Y,monitor.Width,monitor.Height,0x10);
            link?.Draw(Output,CropRect);
        }
        if(Projection.Software(Mode))Grab();
    }
    public void Suspend(){Listen(false);ResetPointer();ReleaseButtons();if(Visible)Hide();}
    void UpdateCropRect(bool force=false){
        var size=Desktop.Client(Source.Handle);
        if(!force&&size==lastSize&&geometry.ElapsedMilliseconds<600)return;
        geometry.Restart();
        Content=Viewport.Crop(Source,size,Mode);
        var region=DetectBorders(size,Content);
        lastSize=size;
        var projected=Projection.Calculate(region,ClientRectangle,Mode);
        if(!force&&projected.source==CropRect&&projected.destination==Output)return;
        if(down!=0)ReleaseButtons();
        CropRect=projected.source;Output=projected.destination;
        speed=AxisScale.For(CropRect.Size,Output.Size);
        StartTravel();
        link?.Draw(Output,CropRect);Invalidate();
    }
    internal void Reproject(){lastSize=Size.Empty;UpdateCropRect(true);}
    internal void ToggleCursor(){if(Visible&&!Mode.Direct)manualFlip=true;}
    bool manualFlip;
    internal void ReconnectInput(){Listen(Visible&&!Mode.Direct&&(Mode.Raw||Mode.ProjectCursor));}
    // PrintWindow is synchronous. Keep at most one request in flight per surface.
    void Grab(){
        if(failures>=3 || (busy&&Stopwatch.GetTimestamp()-started>3*Stopwatch.Frequency))
            throw new Exception(T("PrintWindow не отвечает. Попробуй DWM.","PrintWindow timed out. Try DWM."));
        if(busy)return;
        Size s=Desktop.Client(Source.Handle);
        if(s.Width*(long)s.Height>24000000)throw new Exception(T("Окно слишком большое для PrintWindow.","Window too large for PrintWindow."));
        busy=true;started=Stopwatch.GetTimestamp();
        ThreadPool.QueueUserWorkItem(_=>{
            Bitmap b=null;
            try{
                b=ImageOps.Enhance(ImageOps.Capture(Source,s),Mode.Sharp);
                BeginInvoke((Action)(()=>{
                    if(IsDisposed){b.Dispose();return;}
                    frame?.Dispose();frame=b;failures=0;busy=false;Invalidate();
                }));
            }catch{b?.Dispose();Interlocked.Increment(ref failures);busy=false;}
        });
    }
    protected override void OnPaint(PaintEventArgs e){
        if(frame==null)return;
        e.Graphics.InterpolationMode=Projection.Sampling(Mode.Filter);
        e.Graphics.PixelOffsetMode=PixelOffsetMode.Half;
        e.Graphics.DrawImage(frame,Output,CropRect,GraphicsUnit.Pixel);
    }
    static H Pack(Point p)=>(H)((p.Y<<16)|(p.X&65535));
    static bool ButtonDown(int msg)=>msg==513||msg==515||msg==516||msg==518||msg==519||msg==521||msg==523||msg==525;
    static int ButtonBit(int msg,H w){
        if(msg>=513&&msg<=515)return 1;
        if(msg>=516&&msg<=518)return 2;
        if(msg>=519&&msg<=521)return 16;
        if(msg<523||msg>525)return 0;
        int extra=(int)(w.ToInt64()>>16)&65535;
        return extra==1?32:extra==2?64:0;
    }
    void ReleaseButtons(int mask=-1){
        if((down&mask)==0)return;
        bool valid=mouseOwner!=H.Zero&&Desktop.Pid(mouseOwner)==Source.Pid;
        // Include remaining buttons in the low word and which side button
        // was released in the high word. Never release into a different app.
        void Release(int bit,int msg,int extra=0){
            if((mask&down&bit)==0)return;
            down&=~bit;
            if(valid)Desktop.PostMessageW(mouseOwner,msg,(H)(down|(extra<<16)),Pack(prev));
        }
        Release(1,514);Release(2,517);Release(16,520);Release(32,524,1);Release(64,524,2);
        if(down==0)mouseOwner=H.Zero;
    }
    H Recipient(ref Point p){
        H dest=Source.Handle;
        if(mouseOwner!=H.Zero&&Desktop.IsWindow(mouseOwner)){
            Desktop.MapWindowPoints(dest,mouseOwner,ref p,1);dest=mouseOwner;
        }else{
            for(int depth=0;depth<16;depth++){
                H child=Desktop.ChildWindowFromPointEx(dest,p,7);
                if(child==H.Zero||child==dest)break;
                Desktop.MapWindowPoints(dest,child,ref p,1);dest=child;
            }
        }
        return dest;
    }
    bool WidgetWheel(int msg,H w,Point client){
        if(!Source.Alive||Desktop.GetForegroundWindow()!=Source.Handle)return false;
        Desktop.MapWindowPoints(Source.Handle,H.Zero,ref client,1);
        H overlay=Handle;
        int style=Desktop.GetWindowLongW(overlay,-20);
        if((style&0x80000)==0||Desktop.SetWindowLongW(overlay,-20,style|0x20)==0)return false;
        try{
            // Keep click-through scoped to one bounded synchronous dispatch.
            // Never resend on timeout. The target might have processed it.
            return Desktop.SendMessageTimeoutW(Source.Handle,(uint)msg,w,Pack(client),0x23,30,out _)!=H.Zero;
        }finally{
            if(Desktop.SetWindowLongW(overlay,-20,style)==0){
                int error=System.Runtime.InteropServices.Marshal.GetLastWin32Error();
                Suspend();
                InputError?.Invoke(new System.ComponentModel.Win32Exception(error).Message);
            }
        }
    }
    internal bool Forward(int msg,H w,Point local){
        if(!Mode.ProjectCursor&&down==0&&!Output.Contains(local))return false;
        Point p=MousePoint(local,msg);
        if(Mode.ProjectCursor&&down==0&&!CropRect.Contains(p))return false;
        if((msg==522||msg==526)&&Widget)return WidgetWheel(msg,w,p);
        bool corrected=msg==512&&Balance&&camera.Locked&&p!=ClientPoint(local);
        H dest=Recipient(ref p);
        if(Desktop.Pid(dest)!=Source.Pid)return false;
        var client=p;
        if(msg==522||msg==526)Desktop.MapWindowPoints(dest,H.Zero,ref p,1);
        if(!Desktop.PostMessageW(dest,msg,w,Pack(p)))return false;
        if(corrected)cameraMoves++;
        prev=client;
        int button=ButtonBit(msg,w);
        if(button!=0){
            if(ButtonDown(msg)){mouseOwner=dest;down|=button;}
            else{down&=~button;if(down==0)mouseOwner=H.Zero;}
        }
        return true;
    }
    protected override void WndProc(ref Message m){
        if(m.Msg==255)ObserveMotion(m.LParam);
        if(m.Msg==31||m.Msg==533)ReleaseButtons(); // WM_CANCELMODE, WM_CAPTURECHANGED
        if(m.Msg==32&&pointer!=null&&Source!=null&&ApplyCursor()){
            m.Result=(H)1;return;
        }
        if(m.Msg==33){m.Result=(H)3;return;}
        if(m.Msg>=512&&m.Msg<=526&&Source!=null&&Desktop.GetForegroundWindow()==Source.Handle){
            if(!Mode.Direct){
                long bits=m.LParam.ToInt64();
                Point pt=new Point((short)bits,(short)(bits>>16));
                if(m.Msg==522||m.Msg==526)pt=PointToClient(pt);
                // Emergency exit is local to the overlay. No keyboard hook is required.
                if(m.Msg==516 && (m.WParam.ToInt64()&4)!=0 && new Rectangle(0,0,48,48).Contains(pt)){
                    BeginInvoke((Action)(()=>EscapeRequested?.Invoke()));return;
                }
                if(m.Msg==512){
                    // Windows can deliver button-up to a second display while the
                    // overlay remains foreground. Reconcile on the next actual move.
                    if(down!=0)ReleaseButtons(~(int)m.WParam.ToInt64());
                    if(Balance&&BalanceMove(ref pt))ShowGameCursor(PointToScreen(pt));
                }
                Forward(m.Msg,m.WParam,pt);
            }
            return;
        }
        base.WndProc(ref m);
    }
    protected override void Dispose(bool disposing){
        if(disposing){Listen(false);ResetPointer();cursorPoll.Dispose();ReleaseButtons();link?.Dispose();link=null;frame?.Dispose();frame=null;}
        base.Dispose(disposing);
    }
}
}
