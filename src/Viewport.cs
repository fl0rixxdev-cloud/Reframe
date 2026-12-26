using System;
using System.Drawing;
using System.Runtime.InteropServices;
using H=System.IntPtr;

namespace Reframe {
internal static class Viewport {
    [DllImport("user32")] static extern bool EnumChildWindows(H parent,Desktop.Visitor visitor,H param);
    [DllImport("user32")] internal static extern uint GetDpiForWindow(H window);
    internal static Rectangle Estimate(Size size,bool emulator,int dpi){
        var full=new Rectangle(Point.Empty,size);
        if(!emulator)return full;
        // MuMu's tab strip is part of the client area. A maximized Android view
        // can have no bar at all. Keep near-exact ratios untouched.
        double scale=Math.Max(96,dpi)/96.0;
        var ratios=new[]{4/3.0,16/9.0,16/10.0,5/4.0,3/4.0,9/16.0,21/9.0};
        int best=0;double cost=double.MaxValue;
        foreach(var ratio in ratios){
            int extra=size.Height-(int)Math.Round(size.Width/ratio);
            if(Math.Abs(extra)<3)return full;
            double score=Math.Abs(extra-40*scale);
            if(extra>=22*scale&&extra<=68*scale&&score<cost){cost=score;best=extra;}
        }
        return new Rectangle(0,best,size.Width,size.Height-best);
    }
    internal static bool Emulator(Target t)=>t!=null&&(t.ProcessName.StartsWith("MuMu",StringComparison.OrdinalIgnoreCase)||
            t.ProcessName.StartsWith("NemuPlayer",StringComparison.OrdinalIgnoreCase));
    // MuMu uses a native render child even when Qt adds large side gutters.
    internal static Rectangle VisibleDisplay(Rectangle full,Rectangle child){
        // At certain Qt sizes the native surface overhangs by one pixel.
        // Keep its true origin so the size request includes the whole title bar.
        if(child.Width<64||child.Height<64||child.Left<0||child.Top<0||
           child.Right>full.Right+2||child.Bottom>full.Bottom+2)return Rectangle.Empty;
        return Rectangle.Intersect(full,child);
    }
    internal static bool NativeDisplay(Target t,Size client,out Rectangle display){
        var found=Rectangle.Empty;
        if(Emulator(t)&&!client.IsEmpty){
            var full=new Rectangle(Point.Empty,client);
            Desktop.EnumChildWindows(t.Handle,(h,_)=>{
                if(Desktop.Pid(h)!=t.Pid||!Desktop.IsWindowVisible(h))return true;
                var name=new System.Text.StringBuilder(64);
                Desktop.GetClassName(h,name,name.Capacity);
                if(!string.Equals(name.ToString(),"nemuwin",StringComparison.OrdinalIgnoreCase)||
                   !string.Equals(Desktop.Title(h),"nemudisplay",StringComparison.OrdinalIgnoreCase))return true;
                var pt=Point.Empty;Desktop.MapWindowPoints(h,t.Handle,ref pt,1);
                var box=VisibleDisplay(full,new Rectangle(pt,Desktop.Client(h)));
                if(box.IsEmpty)return true;
                if((long)box.Width*box.Height>(long)found.Width*found.Height)found=box;
                return true;
            },H.Zero);
        }
        display=found;
        return !found.IsEmpty;
    }
    internal static Rectangle Inner(Target source,Size size,bool enabled){
        var full=new Rectangle(Point.Empty,size);
        if(!enabled||source==null||size.IsEmpty)return full;
        bool mumu=Emulator(source);
        if(mumu&&NativeDisplay(source,size,out var display))return display;
        Rectangle result=full;
        int best=-1;
        EnumChildWindows(source.Handle,(h,_)=>{
            if(!Desktop.IsWindowVisible(h))return true;
            var s=Desktop.Client(h);
            if(s.Width<size.Width*.72||s.Height<size.Height*.60)return true;
            var pt=Point.Empty;Desktop.MapWindowPoints(h,source.Handle,ref pt,1);
            var box=new Rectangle(pt,s);
            if(!full.Contains(box)||box==full)return true;
            int dx=size.Width-s.Width,dy=size.Height-s.Height;
            if(dx>200||dy>240||Math.Max(dx,dy)<4)return true;
            // Prefer a central viewport spanning the width; ignore floating panels.
            if(box.Left>120||box.Top>180||(!mumu&&box.Top<4&&dx>12))return true;
            int score=(box.Top>=8?1000:0)+box.Top-dx;
            if(score>best){result=box;best=score;}
            return true;
        },H.Zero);
        if(best>=0 && (!mumu||result.Top>=8))return result;
        return Estimate(size,mumu,(int)GetDpiForWindow(source.Handle));
    }
    internal static Rectangle Crop(Target t,Size size,Profile p){
        var inner=Inner(t,size,p.ContentOnly);
        var r=Layout.Crop(inner.Size,p);
        r.Offset(inner.Location);return r;
    }
}
}
