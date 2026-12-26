using System;
using System.Drawing;

namespace Reframe {
internal static partial class Checks {
    static void MotionBatches(){
        var wide=AxisScale.For(new Size(1600,1200),new Size(2560,1440));
        var travel=new PointerTravel();
        var raw=new MotionEvidence();
        var start=new Point(-800,324);
        travel.Anchor(start);
        raw.Record(13,4,1);raw.Record(-1,0,2);
        var next=travel.MoveLive(new Point(-788,328),wide,ref raw,3);
        Check(next==new Point(-791,328),"coalesced motion uses net direction after a small reversal");
        raw.Record(12,0,4);
        Check(travel.MoveLive(next,wide,ref raw,5)==next&&
            travel.MoveLive(new Point(-779,328),wide,ref raw,6)==new Point(-782,328),
            "an unchanged pointer echo cannot consume the next device move");
        travel.Reset();travel.Anchor(start);raw=default;
        raw.Record(10,4,7);
        var vertical=travel.MoveLive(new Point(-800,328),wide,ref raw,8);
        var horizontal=travel.MoveLive(new Point(-790,328),wide,ref raw,9);
        Check(vertical==new Point(-800,328)&&horizontal==new Point(-792,328),"axis evidence survives a separate update on the other axis");
        raw.Record(10,0,10);raw.Record(0,7,90);
        Check(travel.MoveLive(new Point(-780,335),wide,ref raw,91)==new Point(-780,335),
            "recent vertical input cannot revive expired horizontal evidence");
        raw.Record(12,0,92);raw.Record(-12,0,93);
        Check(travel.MoveLive(start,wide,ref raw,94)==start,"opposing device packets cannot legitimize an unrelated pointer jump");
        var camera=new CameraLock();
        var size=new Size(1600,1200);var center=new Point(800,600);
        bool locked=false;
        for(int i=0;i<10;i++){
            locked|=camera.Sample(center,size,true,i*32);
            locked|=camera.Sample(new Point(806,600),size,true,i*32+16);
        }
        Check(!locked,"repeated passes through the center never accumulate a camera lock");
        var random=new Random(90807);
        bool precise=true;
        for(int i=0;i<180;i++){
            var src=new Size(random.Next(90,4096),random.Next(90,3000));
            var dest=new Size(random.Next(360,5121),random.Next(360,2881));
            var scale=AxisScale.For(src,dest);
            travel.Reset();travel.Anchor(start);raw=default;
            var current=start;int x=0,y=0;
            for(int k=0;k<250;k++){
                int dx=random.Next(-20,21),dy=random.Next(-20,21);x+=dx;y+=dy;
                raw.Record(dx,dy,k);
                if(k%5==0)travel.MoveLive(current,scale,ref raw,k);
                current=travel.MoveLive(new Point(current.X+dx,current.Y+dy),scale,ref raw,k);
                precise&=Math.Abs(current.X-start.X-x*scale.X)<=.5000001&&Math.Abs(current.Y-start.Y-y*scale.Y)<=.5000001;
            }
        }
        Check(precise,"45,000 signed pointer moves across 180 layouts retain half-pixel precision");
    }
}
}
