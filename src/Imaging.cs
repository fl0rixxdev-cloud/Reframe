using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using H=System.IntPtr;
using static Reframe.Lang;

namespace Reframe {
internal static class Projection {
    internal static Rectangle Monitor(Target t,Profile p){
        if(!string.IsNullOrEmpty(p.Display))foreach(var s in Screen.AllScreens)
            if(string.Equals(s.DeviceName,p.Display,StringComparison.OrdinalIgnoreCase))return s.Bounds;
        return Screen.FromHandle(t==null?H.Zero:t.Handle).Bounds;
    }
    internal static Rectangle Center(Rectangle area,int w,int h)=>new Rectangle(
        area.Left+(area.Width-w)/2,area.Top+(area.Height-h)/2,w,h);
    internal static Rectangle Fit(Rectangle area,Size size){
        double factor=Math.Min((double)area.Width/size.Width,(double)area.Height/size.Height);
        return Center(area,Math.Max(1,(int)Math.Round(size.Width*factor)),Math.Max(1,(int)Math.Round(size.Height*factor)));
    }
    internal static (Rectangle source,Rectangle destination) Calculate(Rectangle src,Rectangle output,Profile p){
        var basis=p.Preserve?Fit(output,src.Size):output;
        int zx=Math.Max(1,(int)Math.Round(p.ZoomX*(double)basis.Width/output.Width));
        int zy=Math.Max(1,(int)Math.Round(p.ZoomY*(double)basis.Height/output.Height));
        var source=Center(src,Kernel.Visible(src.Width,zx),Kernel.Visible(src.Height,zy));
        var dest=Center(output,Kernel.Extent(output.Width,zx),Kernel.Extent(output.Height,zy));
        if(p.Preserve&&p.ZoomX==100&&p.ZoomY==100)dest=basis;
        return (source,dest);
    }
    internal static Point Map(Point pt,Rectangle dst,Rectangle src)=>
        Layout.Map(new Point(pt.X-dst.X,pt.Y-dst.Y),dst.Size,src);
    internal static InterpolationMode Sampling(int code)=>code==1?InterpolationMode.NearestNeighbor:
        code==2?InterpolationMode.HighQualityBilinear:code==3?InterpolationMode.HighQualityBicubic:InterpolationMode.Bilinear;
    internal static bool Software(Profile p)=>p.Fallback||p.Filter!=0||p.Sharp>0;
}
internal static class ImageOps {
    const PixelFormat RGB=PixelFormat.Format32bppRgb;
    internal static Bitmap Capture(Target t,Size size){
        if(size.Width<16||size.Height<16||size.Width*(long)size.Height>24000000||!t.Alive)
            throw new InvalidOperationException(T("Окно недоступно для снимка.","Cannot capture window."));
        var bitmap=new Bitmap(size.Width,size.Height,RGB);
        try{
            using(var g=Graphics.FromImage(bitmap)){
                var dc=g.GetHdc();
                try{if(!Desktop.PrintWindow(t.Handle,dc,3))throw new InvalidOperationException("PrintWindow");}
                finally{g.ReleaseHdc(dc);}
            }
            return bitmap;
        }catch{bitmap.Dispose();throw;}
    }
    internal static unsafe Bitmap Enhance(Bitmap original,int amount){
        if(amount==0)return original;
        var box=new Rectangle(Point.Empty,original.Size);
        var result=new Bitmap(box.Width,box.Height,RGB);
        try{
            var a=original.LockBits(box,ImageLockMode.ReadOnly,RGB);
            try{
                var b=result.LockBits(box,ImageLockMode.WriteOnly,RGB);
                try{
                    if(a.Stride!=b.Stride||a.Stride<4*box.Width)throw new InvalidOperationException("Stride");
                    Kernel.Sharpen((byte*)a.Scan0,(byte*)b.Scan0,box.Width,box.Height,a.Stride,amount);
                }finally{result.UnlockBits(b);}
            }finally{original.UnlockBits(a);}
            return result;
        }catch{result.Dispose();throw;}finally{original.Dispose();}
    }
    internal static unsafe Rectangle Detect(Bitmap image,Rectangle region){
        if(region.Width<100||region.Height<100||!new Rectangle(Point.Empty,image.Size).Contains(region))return Rectangle.Empty;
        var data=image.LockBits(region,ImageLockMode.ReadOnly,RGB);
        try{
            int w=region.Width,h=region.Height,stride=data.Stride;
            byte* start=(byte*)data.Scan0;
            if(stride<4*w||Kernel.Scene(start,w,h,stride)==0)return Rectangle.Empty;
            int top=Kernel.Edge(start,w,h,stride,0),bottom=Kernel.Edge(start,w,h,stride,1);
            int left=Kernel.Edge(start,w,h,stride,2),right=Kernel.Edge(start,w,h,stride,3);
            if(Kernel.Pair(top,bottom,h)==0)top=bottom=0;
            if(Kernel.Pair(left,right,w)==0)left=right=0;
            return Rectangle.FromLTRB(region.Left+left,region.Top+top,region.Right-right,region.Bottom-bottom);
        }finally{image.UnlockBits(data);}
    }
    static int sampling;
    internal static async Task<Rectangle> StableBars(Target target,Size size,Rectangle region){
        if(Interlocked.CompareExchange(ref sampling,1,0)!=0)return Rectangle.Empty;
        try{
            Rectangle candidate=Rectangle.Empty;
            for(int n=0;n<4;n++){
                if(n!=0)await Task.Delay(195).ConfigureAwait(false);
                if(!target.Alive||Desktop.Client(target.Handle)!=size||Desktop.IsIconic(target.Handle)||!Desktop.Responsive(target.Handle))return Rectangle.Empty;
                using(var b=Capture(target,size)){
                    var next=Detect(b,region);
                    if(next.IsEmpty||next==region||(n>0&&next!=candidate))return Rectangle.Empty;
                    candidate=next;
                }
            }
            return candidate;
        }catch{return Rectangle.Empty;}finally{Interlocked.Exchange(ref sampling,0);}
    }
}
internal sealed partial class Surface {
    internal Rectangle Output {get;private set;}
    Rectangle bars,barRegion;
    Task<Rectangle> search;
    int attempts;
    long nextSample;
    readonly System.Diagnostics.Stopwatch elapsed=System.Diagnostics.Stopwatch.StartNew();
    internal Point Mapped(Point pt)=>Projection.Map(pt,Output,CropRect);
    Rectangle DetectBorders(Size size,Rectangle input){
        if(!Mode.AutoBars)return input;
        if(input!=barRegion||size!=lastSize){
            barRegion=input;bars=Rectangle.Empty;search=null;attempts=0;nextSample=0;
        }
        if(search!=null&&search.IsCompleted){bars=search.Result;search=null;}
        if(!bars.IsEmpty)return bars;
        if(search==null&&attempts<3&&elapsed.ElapsedMilliseconds/1000L>=nextSample){
            attempts++;nextSample=elapsed.ElapsedMilliseconds/1000L+3;
            var source=Source;
            search=Task.Run(()=>ImageOps.StableBars(source,size,input));
        }
        return input;
    }
}
}
