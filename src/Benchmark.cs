using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using static Reframe.Lang;

namespace Reframe {
internal sealed class Benchmark:IDisposable {
    sealed class Scene:Form {
        internal int Frame;
        internal Scene(){
            FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;StartPosition=FormStartPosition.Manual;
            ClientSize=new Size(640,480);AutoScaleMode=AutoScaleMode.None;DoubleBuffered=true;
        }
        protected override bool ShowWithoutActivation=>true;
        protected override CreateParams CreateParams {
            get{var cp=base.CreateParams;cp.ExStyle|=0x08000080;return cp;}
        }
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;g.Clear(Color.FromArgb(22,23,25));
            for(int i=0;i<640;i+=20)g.DrawLine(Pens.DimGray,i,0,i,480);
            for(int i=0;i<480;i+=20)g.DrawLine(Pens.DimGray,0,i,640,i);
            g.FillRectangle(Brushes.Coral,Frame*20,222,46,46);
            g.DrawString("Reframe   /   640 × 480",SystemFonts.CaptionFont,Brushes.White,28,32);
        }
    }
    readonly Scene src=new Scene(),dst=new Scene();
    readonly Bitmap pixels=new Bitmap(640,480,System.Drawing.Imaging.PixelFormat.Format32bppRgb);
    readonly Timer timer=new Timer{Interval=22};
    readonly List<double> samples=new List<double>();
    Thumbnail thumb;
    Action<string> complete;
    string dwm;
    int step;
    bool fallback;
    internal void Begin(Action<string> callback){
        complete=callback;
        var area=Screen.PrimaryScreen.WorkingArea;
        src.Location=new Point(area.Left+Math.Max(0,(area.Width-1290)/2),area.Top+Math.Max(0,(area.Height-480)/2));
        dst.Location=new Point(Math.Min(src.Left+650,area.Right-640),src.Top);
        src.Show();dst.Show();src.Refresh();dst.Refresh();
        timer.Tick+=(s,e)=>Tick();timer.Start();
    }
    void Tick(){
        try{
            src.Frame=step;src.Refresh();
            if(!fallback&&thumb==null)thumb=new Thumbnail(dst.Handle,src.Handle);
            long t=Stopwatch.GetTimestamp();
            if(!fallback)thumb.Draw(dst.ClientRectangle,src.ClientRectangle);
            else{
                using(var g=Graphics.FromImage(pixels)){
                    var dc=g.GetHdc();
                    try{if(!Desktop.PrintWindow(src.Handle,dc,3))throw new InvalidOperationException();}
                    finally{g.ReleaseHdc(dc);}
                }
                if(pixels.GetPixel(20*step+10,240).R<200)throw new InvalidOperationException();
                using(var g=dst.CreateGraphics())g.DrawImageUnscaled(pixels,0,0);
            }
            if(Desktop.DwmFlush()!=0)throw new InvalidOperationException();
            var ms=1000d*(Stopwatch.GetTimestamp()-t)/Stopwatch.Frequency;
            if(step++>=3)samples.Add(ms);
            if(samples.Count<25)return;
            samples.Sort();Finish(samples[12].ToString("0.00")+T(" мс"," ms"));
        }catch{Finish(T("недоступно","unavailable"));}
    }
    void Finish(string value){
        if(!fallback){
            dwm=value;thumb?.Dispose();thumb=null;
            samples.Clear();fallback=true;step=0;
        }else{timer.Stop();complete("DWM "+dwm+"    ·    PrintWindow "+value);}
    }
    public void Dispose(){
        timer.Stop();timer.Dispose();thumb?.Dispose();pixels.Dispose();src.Dispose();dst.Dispose();
    }
}
}
