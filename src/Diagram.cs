using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Globalization;
using D=System.Drawing;
using static Reframe.Lang;
namespace Reframe {
internal sealed partial class AppShell {
    void Diagram(D.Size input,D.Size output){
        var background=Color("#18191B");var accent=Color("#FF8150");var faint=Color("#343638");var white=Color("#EAE9E4");
        var graph=new DrawingGroup();
        using(var g=graph.Open()){
            g.DrawRectangle(background,null,new Rect(0,0,554,310));
            void Line(Brush b,double w,double x,double y,double x2,double y2)=>g.DrawLine(new Pen(b,w),new Point(x,y),new Point(x2,y2));
            void Label(string txt,double x,double y,Brush b,int size=12){
                var ft=new FormattedText(txt,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface("Consolas"),size,b,1);
                g.DrawText(ft,new Point(x-ft.Width/2,y));
            }
            string Ratio(D.Size s){
                int a=s.Width,b=s.Height;
                while(b!=0){int r=a%b;a=b;b=r;}
                int u=s.Width/a,v=s.Height/a;
                return u<60&&v<60?u+":"+v:((double)s.Width/s.Height).ToString("0.00");
            }
            var outer=new Rect(0,0,554,310);
            for(int i=5;i<554;i+=16)for(int j=11;j<310;j+=16)
                g.DrawRectangle(faint,null,new Rect(i,j,1.5,1.5));
            var fit=Layout.Fit(new D.Size(420,224),new Profile{X=output.Width,Y=output.Height});
            double h=fit.Height,w=fit.Width;
            var dst=new Rect(277-w/2,155-h/2,w,h);
            double k=Math.Min(w/input.Width,h/input.Height);
            double iw=k*input.Width,ih=k*input.Height;
            var src=new Rect(277-iw/2,155-ih/2,iw,ih);
            g.DrawRectangle(Color("#38261F"),null,dst);
            g.PushClip(new RectangleGeometry(dst));
            for(double x=-200;x<550;x+=8)Line(Color("#69402F"),1,x,280,x+260,20);
            g.Pop();
            g.DrawRectangle(Color("#202224"),new Pen(white,1.2),src);
            for(int i=1;i<8;i++)Line(faint,1,src.Left+iw*i/8,src.Top,src.Left+iw*i/8,src.Bottom);
            for(int i=1;i<6;i++)Line(faint,1,src.Left,src.Top+i*ih/6,src.Right,src.Top+i*ih/6);
            double radius=Math.Min(iw,ih)*.28;
            var center=new Point(277,155);
            g.DrawEllipse(null,new Pen(Color("#797B7E"),1){DashStyle=DashStyles.Dash},center,radius,radius);
            g.DrawEllipse(null,new Pen(accent,1.65),center,radius*w/iw,radius*h/ih);
            Line(white,1,269,155,285,155);Line(white,1,277,147,277,163);
            g.DrawRectangle(null,new Pen(accent,1),dst);
            foreach(int sign in new[]{-1,1}){
                double bx=277+sign*w/2;
                foreach(int side in new[]{-1,1}){
                    double by=155+side*h/2;
                    Line(accent,3,bx,by,bx-sign*14,by);Line(accent,3,bx,by,bx,by-side*14);
                }
                if(w-iw>18){
                    double x=bx+sign*30;
                    Line(accent,1.7,bx+sign*8,155,x,155);
                    Line(accent,1.7,x,155,x-sign*6,149);Line(accent,1.7,x,155,x-sign*6,161);
                }
            }
            Label(T("ИСТОЧНИК  ","SOURCE  ")+Ratio(input),277,13,white,13);
            Label(T("ЭКРАН  ","DISPLAY  ")+Ratio(output),277,280,accent,13);
        }
        graph.Freeze();Get<Border>("Art").Background=new DrawingBrush(graph){Stretch=Stretch.Uniform};
    }
}
}
