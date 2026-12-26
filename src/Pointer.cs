using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using H=System.IntPtr;
namespace Reframe {
internal sealed class PointerState {
    internal bool Hidden {get;private set;}
    internal string Reason {get;private set;}="idle";
    bool previousManual,automatic;
    bool? forced;
    internal void Reset(){
        previousManual=automatic=Hidden=false;forced=null;Reason="idle";
    }
    internal void Step(bool pinned,bool hiddenBySource,bool manual){
        bool hide=pinned||hiddenBySource;
        if(hide!=automatic)forced=null;
        automatic=hide;
        if(manual&&!previousManual)forced=!Hidden;
        Hidden=forced??hide;previousManual=manual;
        Reason=forced!=null?"manual":pinned?"pinned":hiddenBySource?"source hidden":"visible";
    }
    internal static bool Pinned(Rectangle clip,Rectangle monitor)=>clip.Width>=0&&clip.Height>=0&&
        clip.Width<=4&&clip.Height<=4&&monitor.IntersectsWith(new Rectangle(clip.X,clip.Y,Math.Max(1,clip.Width),Math.Max(1,clip.Height)));
}
internal sealed partial class Surface {
    [StructLayout(LayoutKind.Sequential)]
    struct CursorInfo {internal int size,flags;internal H shape;internal Point point;}
    [StructLayout(LayoutKind.Sequential)]
    struct GuiInfo {internal int size,flags;internal H active,focus,capture,menu,moving,caret;internal Desktop.Rect box;}
    [DllImport("user32")] static extern bool GetCursorInfo(ref CursorInfo info);
    [DllImport("user32")] static extern bool GetGUIThreadInfo(uint thread,ref GuiInfo info);
    [DllImport("user32",SetLastError=true)] static extern bool GetClipCursor(out Desktop.Rect rect);
    [DllImport("user32")] static extern H SetCursor(H h);
    [DllImport("user32")] static extern H GetClassLongPtrW(H h,int index);
    readonly PointerState pointer=new PointerState();
    readonly Timer cursorPoll=new Timer{Interval=16};
    CursorObserver observer;
    readonly CameraLock camera=new CameraLock();
    readonly System.Diagnostics.Stopwatch samples=System.Diagnostics.Stopwatch.StartNew();
    CursorSprite sprite;
    bool blanked,sourceHidden,relativeMotion;
    H sourceShape,lastRecipient;
    long lastQuery;
    internal bool Observing=>observer?.Ready==true;
    internal string CursorReason=>Mode.Direct?"direct":pointer.Reason;
    internal string InspectCursor(){
        var info=new GuiInfo{size=Marshal.SizeOf(typeof(GuiInfo))};
        bool capture=GetGUIThreadInfo(Desktop.GetWindowThreadProcessId(Source.Handle,out _),ref info)&&info.capture!=H.Zero;
        var pt=PointToClient(System.Windows.Forms.Cursor.Position);
        Point to=ClientPoint(pt);
        var ci=new CursorInfo{size=Marshal.SizeOf(typeof(CursorInfo))};
        string visible=GetCursorInfo(ref ci)?((ci.flags&1)!=0?"shown":"hidden"):"?";
        return CursorReason+(Mode.ProjectCursor?(RawActive?" · game":" · game (no raw)"):Mode.Raw?(RawActive?" · RAW":" · WM"):"")+" · "+visible+" · capture "+(capture?"yes":"no")+
            (Mode.Direct?"":" · "+pt.X+","+pt.Y+" → "+to.X+","+to.Y);
    }
    void PreparePointer(){
        if(Mode.Direct)return;
        cursorPoll.Tick+=(s,e)=>RefreshPointer();
    }
    void RequestShape(H dest){
        if(dest==H.Zero||Desktop.Pid(dest)!=Source.Pid)return;
        long now=System.Diagnostics.Stopwatch.GetTimestamp();
        if(dest==lastRecipient&&now-lastQuery<System.Diagnostics.Stopwatch.Frequency/15)return;
        lastRecipient=dest;lastQuery=now;
        // Let the client handle HTCLIENT / WM_MOUSEMOVE. Never synchronously wait on a game.
        Desktop.PostMessageW(dest,32,dest,(H)0x02000001);
    }
    void ShowGameCursor(Point screen){
        if(pointer.Hidden){sprite?.Hide();return;}
        Desktop.MapWindowPoints(H.Zero,Source.Handle,ref screen,1);
        if(sprite==null)sprite=new CursorSprite();
        sprite.Place(this,PointToScreen(Projection.Map(screen,CropRect,Output)),sourceShape);
    }
    void RefreshPointer(){
        if(!Visible||Mode.Direct||Desktop.GetForegroundWindow()!=Source.Handle){
            sprite?.Hide();relativeMotion=false;camera.Reset();ResetTravel();return;
        }
        var ci=new CursorInfo{size=Marshal.SizeOf(typeof(CursorInfo))};
        if(!GetCursorInfo(ref ci)){sprite?.Hide();return;}
        if(down!=0&&!Bounds.Contains(ci.point))ReleaseButtons();
        var under=Desktop.WindowFromPoint(ci.point);
        if(under!=Handle&&Desktop.Pid(under)!=Source.Pid){
            sprite?.Hide();relativeMotion=false;camera.Reset();ResetTravel();return;
        }
        bool pin=GetClipCursor(out var clip)&&PointerState.Pinned(clip.Box,Bounds);
        if(Mode.ProjectCursor){
            var game=ci.point;
            Desktop.MapWindowPoints(H.Zero,Source.Handle,ref game,1);
            bool locked=camera.Locked;
            if(pin)camera.Reset();
            else pin=camera.Sample(game,lastSize,relativeMotion,samples.ElapsedMilliseconds);
            if(locked!=camera.Locked)ResetTravel();
            else if(locked&&Balance&&game.X==lastSize.Width/2&&game.Y==lastSize.Height/2)
                cameraTravel.FromCenter(game,game,speed);
            relativeMotion=false;
        }
        bool manual=manualFlip;manualFlip=false;
        if(observer?.Ready==true){
            H shape=System.Threading.Interlocked.CompareExchange(ref observer.Shape,H.Zero,H.Zero);
            sourceHidden=shape==H.Zero;
            if(!sourceHidden)sourceShape=shape;
        }else if((ci.flags&1)!=0&&ci.shape!=H.Zero){
            sourceHidden=false;
            if(ci.shape!=Cursors.Default.Handle||sourceShape==H.Zero)sourceShape=ci.shape;
        }else if(!blanked)sourceHidden=true;
        bool was=pointer.Hidden;
        pointer.Step(pin,sourceHidden,manual);
        if(was!=pointer.Hidden)ResetTravel();
        if(under!=Handle){sprite?.Hide();return;}
        if(Mode.ProjectCursor){
            if(!blanked||ci.shape!=H.Zero){SetCursor(H.Zero);blanked=true;}
            ShowGameCursor(ci.point);
        }else if(pointer.Hidden){
            if(!blanked||ci.shape!=H.Zero){SetCursor(H.Zero);blanked=true;}
        }else if(was||blanked||observer?.Ready==true&&!sourceHidden&&ci.shape!=sourceShape){
            blanked=false;
            SetCursor(sourceShape==H.Zero?Cursors.Default.Handle:sourceShape);
            if(observer?.Ready!=true)RequestShape(Source.Handle);
        }
    }
    bool ApplyCursor(){
        if(Mode.Direct||!Visible||Desktop.GetForegroundWindow()!=Source.Handle)return false;
        if(Mode.ProjectCursor){
            SetCursor(H.Zero);blanked=true;
            if(!Balance)ShowGameCursor(System.Windows.Forms.Cursor.Position);
            return true;
        }
        var local=PointToClient(System.Windows.Forms.Cursor.Position);
        var pt=Mapped(local);
        var dest=Recipient(ref pt);
        if(!pointer.Hidden&&!sourceHidden)RequestShape(dest);
        if(pointer.Hidden){SetCursor(H.Zero);blanked=true;return true;}
        if(sourceShape==H.Zero)sourceShape=GetClassLongPtrW(dest,-12);
        if(sourceShape!=H.Zero)SetCursor(sourceShape);
        return true;
    }
    void ResetPointer(){
        cursorPoll.Stop();observer?.Dispose();observer=null;
        sprite?.Dispose();sprite=null;camera.Reset();relativeMotion=false;
        if(blanked&&Visible&&Desktop.WindowFromPoint(System.Windows.Forms.Cursor.Position)==Handle)
            SetCursor(Cursors.Default.Handle);
        sourceShape=lastRecipient=H.Zero;sourceHidden=blanked=false;
        manualFlip=false;pointer.Reset();ResetTravel();
    }
}
}
