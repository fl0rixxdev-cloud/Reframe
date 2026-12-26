using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Threading;
using System.Threading.Tasks;
using D=System.Drawing;
using static Reframe.Lang;

namespace Reframe {
internal sealed partial class AppShell {
    static int frameBusy;
    async void EditFrame(){
        var target=Selected;
        if(target==null||Interlocked.CompareExchange(ref frameBusy,1,0)!=0)return;
        try{
            var size=Desktop.Client(target.Handle);
            var options=Read();
            if(!target.Alive||Desktop.IsIconic(target.Handle)||!Desktop.Responsive(target.Handle))
                throw new InvalidOperationException(T("Восстанови окно и дождись загрузки.","Restore the window and wait for it to load."));
            Btn("Frame").IsEnabled=false;
            var capture=Task.Run(()=>ImageOps.Capture(target,size));
            if(await Task.WhenAny(capture,Task.Delay(2200))!=capture){
                _=capture.ContinueWith(t=>{
                    if(t.Status==TaskStatus.RanToCompletion)t.Result.Dispose();
                    else {var ignored=t.Exception;}
                    Interlocked.Exchange(ref frameBusy,0);
                });
                Status(T("Окно не отвечает на запрос снимка.","Capture timed out."),true);
                Btn("Frame").IsEnabled=true;return;
            }
            using(var bitmap=await capture){
                if(!cleanup&&target.Handle==Selected?.Handle&&Desktop.Client(target.Handle)==size)
                    FrameDialog(target,options,bitmap);
            }
        }catch(Exception e){if(!cleanup)Status(e.Message,true);}
        Btn("Frame").IsEnabled=Selected!=null;Interlocked.Exchange(ref frameBusy,0);
    }
    static BitmapSource Pixels(D.Bitmap picture){
        using(var bytes=new MemoryStream()){
            picture.Save(bytes,D.Imaging.ImageFormat.Png);bytes.Position=0;
            var loadedImage=new BitmapImage();
            loadedImage.BeginInit();loadedImage.CacheOption=BitmapCacheOption.OnLoad;loadedImage.StreamSource=bytes;
            loadedImage.EndInit();loadedImage.Freeze();return loadedImage;
        }
    }
    static Image Layer(BitmapSource data,int width,int height){
        return new Image{Source=data,Width=width,Height=height,Stretch=Stretch.Fill,IsHitTestVisible=false};
    }
    void FrameDialog(Target target,Profile p,D.Bitmap bitmap){
        var monitor=Projection.Monitor(target,p);
        var inner=Viewport.Inner(target,bitmap.Size,p.ContentOnly);
        var selected=D.Rectangle.FromLTRB(inner.Left+p.Left,inner.Top+p.Top,inner.Right-p.Right,inner.Bottom-p.Bottom);
        var original=selected;
        const int W=840,Ht=428;
        var field=new D.Rectangle(0,0,W,Ht);
        var initial=Projection.Fit(field,inner.Size);
        var output=Projection.Fit(field,monitor.Size);
        var source=new D.Bitmap(W,Ht);
        using(source){
            using(var g=D.Graphics.FromImage(source)){
                g.Clear(D.Color.Black);g.DrawImage(bitmap,initial,inner,D.GraphicsUnit.Pixel);
            }
            var raw=Pixels(source);
            var w=NewWindow(T("Кадр и сравнение","Crop and compare"),940,730);
            var body=Sheet(w,()=>{
                if(!target.Alive||target.Handle!=Selected?.Handle||bitmap.Size!=Desktop.Client(target.Handle))
                    throw new InvalidOperationException(T("Размер окна изменился. Открой снимок заново.","Window resized. Reopen the frame."));
                if(selected!=original){
                    p.Left=selected.Left-inner.Left;p.Top=selected.Top-inner.Top;
                    p.Right=inner.Right-selected.Right;p.Bottom=inner.Bottom-selected.Bottom;
                    if(!p.Resize){p.X=p.Y=0;}
                    p.AutoBars=false;p.Check();Apply(p);
                    if(engine.Current?.Source.Handle==target.Handle)ApplyNow();
                }
            });
            Hint(body,T("Выдели область мышью. Сравнение использует один снимок окна до изменения его размера. Ручная область заменит автообрезку и обрезку по пропорциям.",
                "Drag to select. Both views use one snapshot before resizing. A manual crop replaces automatic bars and ratio cropping."));
            var canvas=new Canvas{Width=W,Height=Ht,ClipToBounds=true,Background=Brushes.Black,Cursor=System.Windows.Input.Cursors.Cross};
            var view=new Viewbox{MaxHeight=Ht,Stretch=Stretch.Uniform,Child=canvas};body.Children.Add(view);
            var before=Layer(raw,W,Ht);
            var after=Layer(null,W,Ht);
            var rect=new System.Windows.Shapes.Rectangle{Stroke=Color("#FF8C57"),StrokeThickness=2,IsHitTestVisible=false};
            var line=new System.Windows.Shapes.Rectangle{Height=Ht,Width=2,Fill=Brushes.White,IsHitTestVisible=false};
            canvas.Children.Add(before);canvas.Children.Add(after);canvas.Children.Add(rect);canvas.Children.Add(line);
            var controls=new DockPanel{Margin=new Thickness(0,8,0,0)};
            var split=new Slider{Minimum=0,Maximum=W,Value=W/2,VerticalAlignment=VerticalAlignment.Center};
            var info=new TextBlock{Foreground=Color("#FF976A"),VerticalAlignment=VerticalAlignment.Center,Width=150};
            var compare=new CheckBox{Content=T("До / после   ","Before / after   "),Width=155};
            controls.Children.Add(info);controls.Children.Add(compare);controls.Children.Add(split);
            body.Children.Add(controls);
            bool comparing=false;
            void ShowRect(){
                info.Text=Layout.Dim(selected.Size);
                rect.Width=initial.Width*(double)selected.Width/inner.Width;
                rect.Height=initial.Height*(double)selected.Height/inner.Height;
                Canvas.SetLeft(rect,initial.Left+(selected.Left-inner.Left)*(double)initial.Width/inner.Width);
                Canvas.SetTop(rect,initial.Top+(selected.Top-inner.Top)*(double)initial.Height/inner.Height);
            }
            void Divide(){
                after.Clip=new RectangleGeometry(new Rect(split.Value,0,W-split.Value,Ht));
                Canvas.SetLeft(line,split.Value);
            }
            void Render(){
                comparing=compare.IsChecked==true;
                rect.Visibility=comparing?Visibility.Hidden:Visibility.Visible;
                split.IsEnabled=comparing;
                after.Visibility=line.Visibility=comparing?Visibility.Visible:Visibility.Hidden;
                ShowRect();
                if(!comparing)return;
                var sample=selected==original?Viewport.Crop(target,bitmap.Size,p):selected;
                var projected=Projection.Calculate(sample,output,p);
                using(var changed=ImageOps.Enhance((D.Bitmap)bitmap.Clone(),p.Sharp))
                using(var b=new D.Bitmap(W,Ht)){
                    using(var g=D.Graphics.FromImage(b)){
                        g.Clear(D.Color.Black);g.InterpolationMode=Projection.Sampling(p.Filter);
                        g.PixelOffsetMode=D.Drawing2D.PixelOffsetMode.Half;
                        g.DrawImage(changed,projected.destination,projected.source,D.GraphicsUnit.Pixel);
                    }
                    after.Source=Pixels(b);
                }
                Divide();
            }
            split.ValueChanged+=(s,e)=>Divide();compare.Click+=(s,e)=>Guard(Render);
            D.Point Pick(Point pt)=>new D.Point(inner.Left+Kernel.Limit((int)Math.Round((pt.X-initial.Left)*inner.Width/initial.Width),0,inner.Width),
                inner.Top+Kernel.Limit((int)Math.Round((pt.Y-initial.Top)*inner.Height/initial.Height),0,inner.Height));
            D.Point start=D.Point.Empty;
            canvas.MouseLeftButtonDown+=(s,e)=>{
                if(comparing){split.Value=e.GetPosition(canvas).X;canvas.CaptureMouse();return;}
                start=Pick(e.GetPosition(canvas));canvas.CaptureMouse();
            };
            canvas.MouseMove+=(s,e)=>{
                if(!canvas.IsMouseCaptured)return;
                var pt=e.GetPosition(canvas);
                if(comparing){split.Value=pt.X;return;}
                D.Point end=Pick(pt);
                if(Math.Abs(end.X-start.X)<16||Math.Abs(end.Y-start.Y)<16)return;
                selected=D.Rectangle.FromLTRB(Math.Min(start.X,end.X),Math.Min(start.Y,end.Y),Math.Max(start.X,end.X),Math.Max(start.Y,end.Y));ShowRect();
            };
            canvas.MouseLeftButtonUp+=(s,e)=>canvas.ReleaseMouseCapture();
            var row=new StackPanel{Orientation=Orientation.Horizontal};
            row.Children.Add(ActionButton(T("Весь кадр","Full frame"),()=>{selected=inner;Render();}));
            row.Children.Add(ActionButton(T("Отменить выделение","Reset selection"),()=>{selected=original;Render();}));
            body.Children.Add(row);
            Hint(body,T("Если снимок чёрный, приложение не поддерживает PrintWindow. Используй живой просмотр DWM и числовые отступы.",
                "If the snapshot is black, use live DWM and numeric margins instead."));
            Render();w.ShowDialog();
        }
    }
}
}
