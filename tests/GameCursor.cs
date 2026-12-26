using System;
using System.Drawing;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using H=System.IntPtr;

namespace Reframe {
internal static partial class Checks {
    [DllImport("gdi32",SetLastError=true)]static extern bool BitBlt(H dest,int x,int y,int w,int h,H src,int left,int top,uint mode);
    static void SampleLayered(Bitmap image,Rectangle region){
        // SRCCOPY alone can omit layered windows. Include them explicitly.
        using(var src=Graphics.FromHwnd(H.Zero))
        using(var dst=Graphics.FromImage(image)){
            var a=src.GetHdc();
            try{
                var b=dst.GetHdc();
                try{
                    if(!BitBlt(b,0,0,image.Width,image.Height,a,region.X,region.Y,0x40CC0020))
                        throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
                }finally{dst.ReleaseHdc(b);}
            }finally{src.ReleaseHdc(a);}
        }
    }
    static void GamePointerModel(){
        var size=new Size(1600,1200);var center=new Point(800,600);
        var motion=new CameraLock();
        bool idle=false;
        for(int i=0;i<60;i++)idle|=motion.Sample(center,size,false,i*16);
        Check(!idle,"idle pointer at center stays visible");
        bool crossing=motion.Sample(center,size,true,1000)||motion.Sample(new Point(867,521),size,true,1016)||
            motion.Sample(new Point(923,520),size,true,1110);
        Check(!crossing,"crossing the center does not engage a lock");
        motion.Sample(center,size,true,1220);motion.Sample(center,size,true,1236);
        Check(motion.Sample(center,size,true,1252)&&motion.Sample(center,size,false,2400),"sustained mouse motion at fixed center locks through idle");
        Check(motion.Sample(new Point(816,600),size,true,2420)&&!motion.Sample(new Point(830,600),size,true,2490),
            "cursor unlocks after leaving center without flicker on one sample");
        motion.Sample(center,size,true,2700);motion.Sample(center,size,true,2716);motion.Reset();
        Check(!motion.Sample(center,size,true,2732),"focus loss clears motion evidence");
        var monitor=new Rectangle(-1920,0,1920,1080);
        Check(PointerState.Pinned(new Rectangle(-900,540,0,0),monitor)&&
            !PointerState.Pinned(new Rectangle(400,540,0,0),monitor)&&!PointerState.Pinned(Rectangle.Empty,monitor),"zero area pin limited to active monitor");
        var crop=new Rectangle(50,24,1500,1080);
        var dest=new Rectangle(72,40,1776,999);
        bool matched=true;
        foreach(var p in new[]{crop.Location,new Point(1549,1103),new Point(801,536),new Point(50,1103),new Point(1549,24)}){
            var projected=Projection.Map(p,crop,dest);
            var back=Projection.Map(projected,dest,crop);
            matched&=Math.Abs(p.X-back.X)<=1&&Math.Abs(p.Y-back.Y)<=1&&dest.Contains(projected);
        }
        Check(matched&&Projection.Map(crop.Location,crop,dest)==dest.Location&&
            Projection.Map(new Point(1549,1103),crop,dest)==new Point(dest.Right-1,dest.Bottom-1),
            "game cursor crop, letterbox and endpoints round trip");
        bool rejected=false;
        try{new Profile{Direct=true,ProjectCursor=true}.Check();}catch(ArgumentException){rejected=true;}
        Check(rejected,"conflicting input modes rejected");
    }
    static void GamePointerDesktop(Target src,Rectangle screen){
        using(var s=new Session(src,new Profile{ProjectCursor=true,Left=11,Top=7,Right=10,Bottom=8,GainX=250,Compensate=true},screen)){
            s.Sync(true,screen);Pump(100);
            var v=s.View;
            Check(v.RawActive&&Desktop.GetForegroundWindow()==src.Handle,"game cursor receives movement evidence without taking focus");
            var box=v.CropRect;
            int good=0;
            foreach(var point in new[]{box.Location,new Point(box.Right-1,box.Top),new Point(box.Left,box.Bottom-1),
                new Point(box.Right-1,box.Bottom-1),new Point(box.Left+box.Width/2,box.Top+box.Height/2)}){
                var physical=point;Desktop.MapWindowPoints(src.Handle,H.Zero,ref physical,1);
                var local=v.PointToClient(physical);
                bool sent=v.Forward(513,(H)1,local)&&v.Forward(514,H.Zero,local);Pump(40);
                if(sent&&Desktop.Title(src.Handle)=="Click "+point.X+" "+point.Y)good++;
            }
            Check(good==5,"game cursor cross-process clicks match physical client points "+good+"/5");
            var outside=new Point(box.Left-1,box.Top);Desktop.MapWindowPoints(src.Handle,H.Zero,ref outside,1);
            Check(!v.Forward(513,(H)1,v.PointToClient(outside)),"ignore clicks outside physical crop");
            Desktop.PostMessageW(src.Handle,0x805A,H.Zero,H.Zero);Pump(165);
            Check(v.CursorReason=="source hidden"&&v.OwnedForms.Length<=1&&
                (v.OwnedForms.Length==0||!v.OwnedForms[0].Visible),"hidden game cursor has no duplicate");
            Desktop.PostMessageW(src.Handle,0x8059,H.Zero,H.Zero);Pump(175);
            var physicalCursor=Cursor.Position;
            Desktop.MapWindowPoints(H.Zero,src.Handle,ref physicalCursor,1);
            var expected=v.PointToScreen(Projection.Map(physicalCursor,box,v.Output));
            Check(v.CursorReason=="visible"&&v.HasShape(H.Zero)&&v.OwnedForms.Length==1&&v.OwnedForms[0].Visible&&
                v.OwnedForms[0].PointToScreen(Cursors.Default.HotSpot)==expected,"menu restores one projected cursor at the correct position");
            var tip=new Point(screen.X+screen.Width*2/3,screen.Y+screen.Height*2/3);
            using(var icon=new CursorSprite()){
                icon.Place(v,tip,Cursors.Default.Handle);Pump(65);
                Check(icon.Visible&&icon.PointToScreen(Cursors.Default.HotSpot)==tip&&
                    Desktop.WindowFromPoint(tip)==v.Handle&&Desktop.GetForegroundWindow()==src.Handle,
                    "cursor hotspot, click-through and source focus");
                int ink=0,clear=0;
                Marshal.ThrowExceptionForHR(Desktop.DwmFlush());
                using(var b=new Bitmap(icon.Width,icon.Height)){
                    SampleLayered(b,icon.Bounds);
                    for(int x=0;x<b.Width;x++)for(int y=0;y<b.Height;y++){
                        if(Pixel(b,x,y,Color.Lime))clear++;else ink++;
                    }
                }
                if(ink<=8||clear<=8)Log("Pointer layer style "+Desktop.GetWindowLongW(icon.Handle,-20).ToString("X")+" bounds "+icon.Bounds+" owner="+(Desktop.GetWindow(icon.Handle,4)==v.Handle));
                Check(ink>8&&clear>8,"visible cursor pixels with transparent background "+ink+"/"+clear);
            }
            Check(!s.ApplyLive(new Profile{Left=11,Top=7,Right=10,Bottom=8}),"input mode switch requires a fresh surface");
            Suite("game speed",()=>UniformSpeedDesktop(s));
            s.Sync(false,screen);Pump(50);
            Check(!v.Visible&&!v.RawActive&&v.OwnedForms.Length==0,"suspend releases cursor layer and device listener");
            s.Sync(true,screen);Pump(65);
            Check(v.Visible&&v.RawActive&&s.View==v,"game cursor resumes on original surface");
            Suite("button recovery",()=>ButtonRecovery(v));
        }
    }
}
}
