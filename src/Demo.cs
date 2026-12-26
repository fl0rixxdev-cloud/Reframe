using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Diagnostics;
using System.Windows.Forms;
using System.Reflection;
using static Reframe.Lang;

namespace Reframe {
internal static class Horizon {
    static Color C(int rgb)=>Color.FromArgb(255,Color.FromArgb(rgb));
    // Coordinates in a 960 x 720 viewport; the sun doubles as an aspect-ratio reference.
    public static void Paint(Graphics g,double phase){
        g.SmoothingMode=SmoothingMode.AntiAlias;
        using(var sky=new LinearGradientBrush(new Rectangle(0,0,960,721),Color.Black,Color.White,90f)){
            sky.InterpolationColors=new ColorBlend{Colors=new[]{C(0x171039),C(0x5534ab),C(0xb273ec),C(0xff9aa9),C(0x2f185e),C(0x100e24)},Positions=new[]{0f,.27f,.46f,.585f,.604f,1f}};
            g.FillRectangle(sky,0,0,960,720);
        }
        var rand=new Random(459);
        using(var dots=new SolidBrush(Color.FromArgb(155,255,249,255))){
            for(int i=0;i<130;i++){int s=rand.Next(1,5);g.FillEllipse(dots,rand.Next(960),rand.Next(310),s,s);}
        }
        using(var path=new GraphicsPath()){
            path.AddEllipse(190,33,580,580);
            using(var halo=new PathGradientBrush(path){CenterColor=Color.FromArgb(178,255,156,160),SurroundColors=new[]{Color.FromArgb(0,249,96,163)}})
                g.FillPath(halo,path);
        }
        using(var sun=new LinearGradientBrush(new Rectangle(0,177,1,264),C(0xffefbe),C(0xff789c),90f)){
            var state=g.Save();
            using(var disc=new GraphicsPath()){
                disc.AddEllipse(350,178,260,260);
                g.SetClip(disc,CombineMode.Intersect);
                g.FillRectangle(sun,340,177,280,112);
                for(int i=0;i<10;i++)g.FillRectangle(sun,340,292+i*16,280,14-i);
            }
            g.Restore(state);
        }
        for(int j=0;j<3;j++){
            using(var land=new SolidBrush(C(new[]{0x7745b1,0x422488,0x201347}[j])))
            using(var edge=new Pen(C(new[]{0xce8def,0x9564e6,0x7041bb}[j]),2f)){
                var ridge=new PointF[31];
                for(int i=0;i<29;i++){
                    float x=i*960f/28;
                    float y=418+j*7-(float)Math.Pow(Math.Abs(x-480)/480,1.3)*(245-j*25)-rand.Next(95)*(float)(Math.Abs(x-480)/420);
                    ridge[i]=new PointF(x,y);
                }
                ridge[29]=new PointF(962,440);ridge[30]=new PointF(-1,440);
                g.FillPolygon(land,ridge);g.DrawLines(edge,ridge);
            }
        }
        using(var ground=new LinearGradientBrush(new Rectangle(0,440,1,281),C(0x412184),C(0x100c29),90f))
            g.FillRectangle(ground,0,440,960,280);
        using(var line=new Pen(Color.FromArgb(135,171,97,254),2f)){
            for(int i=-18;i<=18;i++)g.DrawLine(line,480+i*4,440,480+i*176,721);
            for(int j=0;j<=14;j++){
                float y=440+300*(float)Math.Pow((j+phase)/15,2.35);g.DrawLine(line,0,y,960,y);
            }
        }
        using(var road=new SolidBrush(C(0x190f36)))using(var edge=new Pen(C(0xff97ce),4f)){
            var pts=new[]{new Point(462,440),new Point(498,440),new Point(820,721),new Point(140,721)};
            g.FillPolygon(road,pts);g.DrawLine(edge,pts[0],pts[3]);g.DrawLine(edge,pts[1],pts[2]);
            for(int j=0;j<6;j++){
                float k=(float)((j+phase)/6),y=440+280*k*k;
                g.FillRectangle(Brushes.Lavender,480-5*k,y,10*k,38*k*k);
            }
        }
    }
    public static Bitmap Render(){
        var b=new Bitmap(960,720);
        using(var g=Graphics.FromImage(b))Paint(g,.52);
        return b;
    }
}
internal sealed class Demo:Form {
    readonly Timer timer=new Timer{Interval=25};
    readonly Stopwatch watch=Stopwatch.StartNew();
    readonly Point[] marks={new Point(85,85),new Point(875,85),new Point(480,308),new Point(85,635),new Point(875,635)};
    int mask;
    public Demo(){
        Text="Reframe • "+T("Проверка 4:3","Test pattern 4:3");
        Icon=Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);
        AutoScaleMode=AutoScaleMode.None;DoubleBuffered=true;KeyPreview=true;
        StartPosition=FormStartPosition.CenterScreen;ClientSize=new Size(960,720);
        if(Screen.PrimaryScreen.WorkingArea.Height<780)ClientSize=new Size(720,540);
        timer.Tick+=(s,e)=>{if(WindowState!=FormWindowState.Minimized)Invalidate();};
        Shown+=(s,e)=>{Desktop.Dark(Handle);timer.Start();};
        FormClosed+=(s,e)=>timer.Dispose();
        KeyDown+=(s,e)=>{if(e.KeyCode==Keys.R){mask=0;Text=Text.Split('|')[0].TrimEnd();}if(e.KeyCode==Keys.Escape)Close();};
        MouseDown+=(s,e)=>{
            for(int i=0;i<5;i++){
                double x=e.X*960.0/ClientSize.Width-marks[i].X,y=e.Y*720.0/ClientSize.Height-marks[i].Y;
                if(x*x+y*y<39*39)mask|=1<<i;
            }
            if(mask==31)Text=Text.Split('|')[0].TrimEnd()+" | 5/5";
        };
    }
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;
        g.ScaleTransform(ClientSize.Width/960f,ClientSize.Height/720f);
        Horizon.Paint(g,(watch.Elapsed.TotalSeconds*1.65)%1);
        int hits=0;
        using(var font=new Font("Segoe UI",15,FontStyle.Bold))using(var fill=new SolidBrush(Color.FromArgb(213,25,16,57)))
        using(var center=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center}){
            for(int i=0;i<marks.Length;i++){
                var pt=marks[i];bool hit=(mask&(1<<i))!=0;if(hit)hits++;
                using(var pen=new Pen(hit?Color.Aquamarine:Color.White,4)){
                    g.FillEllipse(fill,pt.X-34,pt.Y-34,68,68);g.DrawEllipse(pen,pt.X-34,pt.Y-34,68,68);
                    g.DrawString(hit?"✓":(i+1).ToString(),font,pen.Brush,pt,center);
                }
            }
            g.FillRectangle(fill,175,31,610,56);
            g.DrawString((hits==5?T("Точно!","Complete!"):T("Нажми на все мишени","Click each target"))+"    "+hits+" / 5    ·    R ↻    ·    Esc "+T("выход","exit"),font,Brushes.White,new PointF(480,59),center);
        }
    }
}
}

