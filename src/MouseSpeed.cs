using System;
using System.Drawing;
using System.Runtime.InteropServices;
using static Reframe.Lang;

namespace Reframe {
// Screen velocity = client velocity * destination / source. Keep the slower
// axis unchanged. Use the final rectangles, including zoom and trimmed edges.
internal readonly struct AxisScale {
    internal readonly double X,Y;
    AxisScale(double x,double y){X=x;Y=y;}
    internal bool Active=>X>0&&Y>0&&(X!=1||Y!=1);
    internal string Label=>"X "+(X*100).ToString("0.#")+"%   Y "+(Y*100).ToString("0.#")+"%";
    internal static AxisScale For(Size source,Size destination){
        if(source.Width<=0||source.Height<=0||destination.Width<=0||destination.Height<=0)
            return new AxisScale(1,1);
        long x=(long)destination.Width*source.Height;
        long y=(long)destination.Height*source.Width;
        // Ignore the half-pixel rounding of an aspect-preserving fit.
        if(Math.Abs(x-y)*2<=Math.Max(source.Width,source.Height))return new AxisScale(1,1);
        return x>y?new AxisScale((double)y/x,1):new AxisScale(1,(double)x/y);
    }
}

// Raw input and ordinary moves do not come in one-to-one pairs. Accumulate
// each axis separately until a live move on that axis consumes its evidence.
internal struct MotionEvidence {
    const int Lifetime=50;
    int x,y;
    long stampX,stampY;
    static void Note(ref int total,ref long stamp,int amount,long now){
        if(amount==0)return;
        if(now-stamp>Lifetime)total=0;
        total=Kernel.Limit(total+Kernel.Limit(amount,-32768,32768),-1048576,1048576);
        stamp=now;
    }
    internal void Record(int dx,int dy,long now){
        Note(ref x,ref stampX,dx,now);Note(ref y,ref stampY,dy,now);
    }
    internal Point Take(Point delta,long now){
        var direction=new Point();
        if(delta.X!=0){if(now-stampX<=Lifetime)direction.X=Math.Sign(x);x=0;}
        if(delta.Y!=0){if(now-stampY<=Lifetime)direction.Y=Math.Sign(y);y=0;}
        return direction;
    }
}

// Carry subpixel motion, never a scaled absolute position. Repeated one-pixel
// moves must add up to the same distance as a single large move.
internal sealed class PointerTravel {
    Point previous,reported;
    double carryX,carryY;
    bool ready;
    internal void Reset(){ready=false;carryX=carryY=0;}
    internal void Anchor(Point current){previous=current;ready=true;}
    static int Scale(int d,double gain,ref double carry){
        if(d==0||gain==1)return d;
        double exact=d*gain+carry;
        int whole=(int)Math.Round(exact,MidpointRounding.AwayFromZero);
        carry=exact-whole;
        return whole;
    }
    internal Point MoveLive(Point current,AxisScale scale,ref MotionEvidence evidence,long now){
        if(!ready){evidence=default;Anchor(current);return current;}
        var delta=new Point(current.X-previous.X,current.Y-previous.Y);
        return Move(current,scale,evidence.Take(delta,now));
    }
    internal Point Move(Point current,AxisScale scale,Point evidence){
        if(!ready){Anchor(current);return current;}
        int dx=current.X-previous.X,dy=current.Y-previous.Y;
        // Ignore SetCursorPos echoes and game warps without matching hardware movement.
        if(Math.Sign(dx)==Math.Sign(evidence.X))current.X=previous.X+Scale(dx,scale.X,ref carryX);
        else if(dx!=0)carryX=0;
        if(Math.Sign(dy)==Math.Sign(evidence.Y))current.Y=previous.Y+Scale(dy,scale.Y,ref carryY);
        else if(dy!=0)carryY=0;
        Anchor(current);return current;
    }
    internal Point FromCenter(Point current,Point center,AxisScale scale){
        // A recenter is a new origin, not a backwards mouse movement.
        // Retain subpixel carry across strokes, but not across lock changes.
        if(!ready||current==center){Anchor(center);reported=center;}
        reported.X+=Scale(current.X-previous.X,scale.X,ref carryX);
        reported.Y+=Scale(current.Y-previous.Y,scale.Y,ref carryY);
        Anchor(current);return reported;
    }
}

internal sealed partial class Surface {
    [DllImport("user32",SetLastError=true)] static extern bool SetCursorPos(int x,int y);
    [DllImport("user32",SetLastError=true)] static extern bool GetCursorPos(out Point point);
    readonly PointerTravel travel=new PointerTravel(),cameraTravel=new PointerTravel();
    MotionEvidence motion;
    long correctedMoves,cameraMoves;
    internal string SpeedSummary {
        get{
            if(!Mode.ProjectCursor)return "";
            if(!Mode.UniformSpeed)return T("Коррекция выключена","Correction off");
            if(!speed.Active)return T("Равный масштаб по осям","Equal scaling on both axes");
            string state=PositionBlocked?T("нет доступа","blocked"):
                Visible&&!listening?T("нет ввода","unavailable"):correctedMoves.ToString();
            return speed.Label+T(" · Курсор "," · Pointer ")+state+T(" · Камера "," · Camera ")+cameraMoves;
        }
    }
    AxisScale speed;
    bool Balance=>Mode.ProjectCursor&&Mode.UniformSpeed&&speed.Active;
    internal event Action<string> SpeedWarning;
    internal bool PositionBlocked {get;private set;}
    void PositionFailed(int code){
        PositionBlocked=true;
        travel.Reset();
        var error=new System.ComponentModel.Win32Exception(code);
        SpeedWarning?.Invoke(T("Скорость указателя без коррекции до перезапуска растяжения. ",
                               "Pointer speed unchanged until scaling restarts. ")+error.Message+" ("+code+")");
    }
    void RecordMotion(int x,int y){
        if(x==0&&y==0)return;
        relativeMotion=true;
        if(Balance&&!PositionBlocked&&!camera.Locked)
            motion.Record(x,y,samples.ElapsedMilliseconds);
    }
    void ResetTravel(){
        travel.Reset();cameraTravel.Reset();motion=default;
    }
    void StartTravel(){
        ResetTravel();
        if(Balance&&GetCursorPos(out var pt)&&Bounds.Contains(pt)&&
           CropRect.Contains(ClientPoint(PointToClient(pt))))travel.Anchor(pt);
    }
    Point CameraPoint(Point client){
        if(!Balance||!camera.Locked)return client;
        return cameraTravel.FromCenter(client,new Point(lastSize.Width/2,lastSize.Height/2),speed);
    }
    // Only a live move is eligible. Clicks, wheel events and test/CLI messages
    // are never rescaled. Keep the OS point consistent for games polling it.
    bool BalanceMove(ref Point local){
        if(PositionBlocked||pointer.Hidden||camera.Locked||sourceHidden||!listening){
            travel.Reset();motion=default;return true;
        }
        var screen=PointToScreen(local);
        // A newer physical move may already be queued. Do not consume its
        // evidence, move the pointer backwards or draw an obsolete position.
        if(!GetCursorPos(out var live)){
            PositionFailed(Marshal.GetLastWin32Error());return true;
        }
        if(live!=screen)return false;
        if(!Bounds.Contains(screen)||!CropRect.Contains(ClientPoint(local))){
            travel.Reset();motion=default;return true;
        }
        var next=travel.MoveLive(screen,speed,ref motion,samples.ElapsedMilliseconds);
        if(next==screen)return true;
        if(!GetClipCursor(out var clip)){
            PositionFailed(Marshal.GetLastWin32Error());return true;
        }
        if(!Bounds.Contains(next)||!CropRect.Contains(ClientPoint(PointToClient(next)))||
           !clip.Box.Contains(next)||PointerState.Pinned(clip.Box,Bounds)||
           Desktop.WindowFromPoint(screen)!=Handle||Desktop.WindowFromPoint(next)!=Handle||
           Desktop.GetForegroundWindow()!=Source.Handle){
            travel.Reset();motion=default;return true;
        }
        // Recheck immediately before the write, after the ownership checks.
        if(!GetCursorPos(out live)){
            PositionFailed(Marshal.GetLastWin32Error());return true;
        }
        if(live!=screen){travel.Reset();motion=default;return false;}
        if(!SetCursorPos(next.X,next.Y)){
            // Keep physical clicks and camera forwarding working on restricted desktops.
            PositionFailed(Marshal.GetLastWin32Error());return true;
        }
        correctedMoves++;
        local=PointToClient(next);return true;
    }
}
}
