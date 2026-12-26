using System;
using System.Drawing;
using System.Windows.Forms;
using H=System.IntPtr;

namespace Reframe {
// Some games repeatedly restore the client center instead of confining the cursor.
// Count separate samples with device motion, not mere time spent near the center.
internal sealed class CameraLock {
    int hits;
    long lastHit,away=-1;
    bool locked;
    internal bool Locked=>locked;
    internal void Reset(){hits=0;away=-1;locked=false;}
    internal bool Sample(Point client,Size size,bool moved,long ms){
        if(size.Width<16||size.Height<16){Reset();return false;}
        bool center=Math.Abs(client.X-size.Width/2)<=1&&Math.Abs(client.Y-size.Height/2)<=1;
        if(center){
            away=-1;
            if(moved){
                if(ms-lastHit>160)hits=0;
                if(hits==0||ms-lastHit>=10){lastHit=ms;if(++hits>=3)locked=true;}
            }
        }else{
            if(!locked)hits=0;
            if(away<0)away=ms;
            if(ms-away>=65)Reset();
        }
        return locked;
    }
}

// Only this cursor-sized, non-activating window moves. The underlying DWM
// thumbnail keeps its normal path. Input.cs handles the physical coordinates.
internal sealed class CursorSprite:Form {
    H shape;
    Point hot;
    Bitmap glyph;
    protected override bool ShowWithoutActivation=>true;
    protected override CreateParams CreateParams {
        get{
            var cp=base.CreateParams;
            cp.ExStyle|=0x080800A0; // NOACTIVATE, LAYERED, TOOLWINDOW, TRANSPARENT
            return cp;
        }
    }
    internal CursorSprite(){
        FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;
        ShowInTaskbar=false;TopMost=true;AutoScaleMode=AutoScaleMode.None;
        BackColor=TransparencyKey=Color.FromArgb(3,2,1);
        ClientSize=SystemInformation.CursorSize;
    }
    internal void Place(Form owner,Point screen,H cursor){
        if(cursor==H.Zero)cursor=Cursors.Default.Handle;
        if(shape!=cursor||glyph==null||glyph.Size!=ClientSize)Render(cursor);
        var p=new Point(screen.X-hot.X,screen.Y-hot.Y);
        if(Location!=p)Location=p;
        if(!Visible){Show(owner);Update();}
    }
    void Render(H cursor){
        // A non-null system handle can still draw a fully transparent bitmap.
        // Cache a visible pointer for this shape. Visibility is controlled separately.
        shape=cursor;
        glyph?.Dispose();glyph=new Bitmap(ClientSize.Width,ClientSize.Height,System.Drawing.Imaging.PixelFormat.Format32bppRgb);
        using(var image=new Cursor(shape))
        using(var g=Graphics.FromImage(glyph)){
            hot=image.HotSpot;
            g.Clear(BackColor);image.Draw(g,ClientRectangle);
        }
        bool ink=false;
        for(int y=0;y<glyph.Height&&!ink;y++)for(int x=0;x<glyph.Width;x++)
            if(glyph.GetPixel(x,y).ToArgb()!=BackColor.ToArgb()){ink=true;break;}
        if(!ink){
            using(var g=Graphics.FromImage(glyph)){
                float scale=Math.Min(glyph.Width,glyph.Height)/32f;
                if(hot.X+16*scale>=glyph.Width||hot.Y+23*scale>=glyph.Height)hot=Point.Empty;
                g.TranslateTransform(hot.X,hot.Y);g.ScaleTransform(scale,scale);
                g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                var arrow=new[]{new Point(1,1),new Point(1,18),new Point(6,14),new Point(10,22),
                    new Point(14,20),new Point(10,13),new Point(16,13)};
                g.FillPolygon(Brushes.White,arrow);
                g.DrawPolygon(Pens.Black,arrow);
            }
        }
        Invalidate();
    }
    protected override void OnPaint(PaintEventArgs e){
        if(glyph!=null)e.Graphics.DrawImageUnscaled(glyph,0,0);
    }
    protected override void Dispose(bool disposing){
        if(disposing){glyph?.Dispose();glyph=null;}
        base.Dispose(disposing);
    }
}
}
