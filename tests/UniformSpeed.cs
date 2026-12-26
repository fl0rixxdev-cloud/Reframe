using System;
using System.Drawing;
using H=System.IntPtr;

namespace Reframe {
internal static partial class Checks {
    static void UniformSpeedModel(){
        Suite("motion batches",MotionBatches);
        var wide=AxisScale.For(new Size(1600,1200),new Size(2560,1440));
        var tall=AxisScale.For(new Size(1920,1080),new Size(1440,1080));
        Check(wide.X==0.75&&wide.Y==1&&tall.X==1&&tall.Y==0.75,"uniform speed damps only the faster axis");
        var src=new Rectangle(25,50,1600,1000);
        var dst=new Rectangle(-3440,0,3440,1440);
        var a=AxisScale.For(src.Size,dst.Size);
        Check(Math.Abs(a.X*3440/1600-a.Y*1440/1000)<1e-9,"ultrawide equalizes screen travel without a fixed ratio");
        var fit=Projection.Calculate(src,dst,new Profile{Preserve=true});
        Check(!AxisScale.For(fit.source.Size,fit.destination.Size).Active&&!AxisScale.For(Size.Empty,dst.Size).Active,
              "fit and missing geometry do not change speed");
        var zoom=Projection.Calculate(src,dst,new Profile{ZoomX=150,ZoomY=75});
        var z=AxisScale.For(zoom.source.Size,zoom.destination.Size);
        Check(z.X<a.X&&Math.Abs(z.X*zoom.destination.Width/zoom.source.Width-z.Y*zoom.destination.Height/zoom.source.Height)<1e-9,
              "uniform speed uses visible crop and zoomed destination");
        var t=new PointerTravel();
        var start=new Point(-500,150);
        Point current=start;t.Anchor(start);
        bool echo=true;
        for(int i=0;i<100;i++){
            current=t.Move(new Point(current.X+1,current.Y+1),wide,new Point(1,1));
            echo&=t.Move(current,wide,Point.Empty)==current;
        }
        Check(echo&&current==new Point(-425,250),"slow diagonal movement retains fractions and ignores position echoes");
        for(int i=0;i<100;i++)current=t.Move(new Point(current.X-1,current.Y-1),wide,new Point(-1,-1));
        Check(current==start,"reverse movement returns to the origin");
        Check(t.Move(new Point(777,600),wide,Point.Empty)==new Point(777,600)&&
              t.Move(start,wide,new Point(1,1))==start,"unrelated pointer warps are not resisted");
        t.Reset();
        Check(t.Move(start,tall,new Point(-1,-1))==start&&t.Move(new Point(-460,190),tall,new Point(1,1))==new Point(-460,180),
              "new geometry starts at the real position and adjusts vertical motion");
        var c=new Point(400,300);
        t.Reset();int total=0;
        for(int i=0;i<100;i++){
            total+=t.FromCenter(new Point(401,300),c,wide).X-c.X;
            if(t.FromCenter(c,c,wide)!=c)throw new Exception("center drift");
        }
        Check(total==75,"locked camera keeps subpixel motion across recentering");
        var moved=new Point(412,308);
        t.FromCenter(new Point(404,303),c,wide);
        Check(t.FromCenter(moved,c,wide)==new Point(409,308)&&t.FromCenter(moved,c,wide)==new Point(409,308),
              "several camera moves per frame use incremental distances");
    }
    static void UniformSpeedDesktop(Session s){
        var v=s.View;
        var original=s.Mode.Copy();
        var q=original.Copy();
        q.UniformSpeed=false;
        Check(s.ApplyLive(q)&&!v.SpeedEnabled&&v.RawActive,"live speed opt-out preserves the camera listener");
        q.UniformSpeed=true;
        // Force a wide stretch even on a portrait test display.
        q.ZoomX=200;q.ZoomY=50;
        if(v.ClientSize.Width<v.ClientSize.Height){q.ZoomX=50;q.ZoomY=200;}
        Check(s.ApplyLive(q)&&s.View==v&&v.SpeedEnabled&&v.CurrentSpeed.Equals(AxisScale.For(v.CropRect.Size,v.Output.Size)),
              "live zoom re-enables correction on the existing surface");
        Suite("camera delivery",()=>CameraDelivery(v));
        string error=v.CheckPointerTravel();
        Check(error==null,"foreground game cursor corrects the real point on the test window"+(error==null?"":" / "+error));
        string warning=null;
        s.Warning+=message=>warning=message;
        v.TestPositionDenied();
        Check(v.PositionBlocked&&warning!=null&&warning.Contains("(5)")&&v.Visible&&v.RawActive,
              "pointer permission failure warns and keeps the session active");
        Check(v.CheckCameraTravel(),"locked movement is balanced while clicks and wheel keep physical coordinates");
        Check(s.ApplyLive(original)&&v.CurrentSpeed.Equals(AxisScale.For(v.CropRect.Size,v.Output.Size)),
              "restoring zoom restores the original speed");
    }
}

internal sealed partial class Surface {
    internal bool SpeedEnabled=>Balance;
    internal AxisScale CurrentSpeed=>speed;
    internal string CheckPointerTravel(){
        // Simulate device evidence only inside this fixture. Never send input to other apps.
        if(!Balance||!listening)return "correction or device listener inactive";
        if(!GetCursorPos(out var saved))return "cannot read cursor";
        if(Desktop.GetForegroundWindow()!=Source.Handle||Desktop.WindowFromPoint(saved)!=Handle)
            return "test surface does not own the pointer";
        var client=new Point(CropRect.Left+CropRect.Width/2,CropRect.Top+CropRect.Height/2);
        var target=client;Desktop.MapWindowPoints(Source.Handle,H.Zero,ref target,1);
        var from=new Point(target.X-24,target.Y-24);
        var expected=new Point(from.X+(int)Math.Round(24*speed.X,MidpointRounding.AwayFromZero),
                               from.Y+(int)Math.Round(24*speed.Y,MidpointRounding.AwayFromZero));
        if(Desktop.WindowFromPoint(target)!=Handle||!CropRect.Contains(new Point(client.X-24,client.Y-24)))
            return "test target outside the active crop";
        try{
            if(!SetCursorPos(target.X,target.Y))
                return "SetCursorPos Win32 code "+System.Runtime.InteropServices.Marshal.GetLastWin32Error();
            ResetTravel();travel.Anchor(from);RecordMotion(24,24);
            var local=PointToClient(target);
            BalanceMove(ref local);
            if(PositionBlocked)return "speed correction reported an input error";
            if(!GetCursorPos(out var actual))return "cannot read corrected position";
            if(expected==target||PointToScreen(local)!=expected||actual!=expected||
               ClientPoint(local)!=new Point(client.X+expected.X-target.X,client.Y+expected.Y-target.Y))
                return "expected "+expected+", got "+actual+", forwarded "+PointToScreen(local)+", pointer "+CursorReason;
            return null;
        }finally{
            if(GetCursorPos(out var now)&&(now==target||now==expected)&&Desktop.GetForegroundWindow()==Source.Handle&&
               !SetCursorPos(saved.X,saved.Y))throw new InvalidOperationException("test pointer restore failed");
            relativeMotion=false;StartTravel();
        }
    }
    internal void TestPositionDenied(){PositionFailed(5);}
    internal bool CheckCameraTravel(){
        var center=new Point(lastSize.Width/2,lastSize.Height/2);
        var source=new Point(center.X+40,center.Y+40);
        var pt=source;Desktop.MapWindowPoints(Source.Handle,Handle,ref pt,1);
        try{
            camera.Reset();ResetTravel();
            for(int i=0;i<3;i++)camera.Sample(center,lastSize,true,16*i);
            Point scaled=MousePoint(pt,512);
            return camera.Locked&&scaled!=source&&Math.Abs(scaled.X-center.X-40*speed.X)<=0.5&&
                Math.Abs(scaled.Y-center.Y-40*speed.Y)<=0.5&&MousePoint(pt,513)==source&&MousePoint(pt,522)==source;
        }finally{camera.Reset();StartTravel();}
    }
}
}
