namespace Reframe {
// Operate only on validated, owned 32-bit BGRA buffers. No allocations per pixel.
// The same method bodies run in the portable arithmetic tests.
internal static unsafe class Kernel {
    internal static int Limit(int v,int lo,int hi){return v<lo?lo:v>hi?hi:v;}
    internal static int Extent(int size,int percent){
        return percent>=100?size:Limit((size*percent+50)/100,1,size);
    }
    internal static int Visible(int size,int percent){
        return percent<=100?size:Limit((size*100+percent/2)/percent,1,size);
    }
    internal static int Coordinate(int x,int src,int dst){
        if(dst<=1)return 0;
        return (Limit(x,0,dst-1)*(src-1)+(dst-1)/2)/(dst-1);
    }
    internal static int Drag(int delta,int output,int source,int gain,int compensate){
        double d=(double)delta*gain/100;
        if(compensate==0)d=d*source/output;
        return (int)(d+(d<0?-0.5:0.5));
    }
    internal static int Bright(byte* p){return (p[0]*29+p[1]*150+p[2]*77)>>8;}
    internal static int LightCount(byte* start,int step,int n){
        int count=0;
        for(int i=0;i<80;i++)if(Bright(start+((i*n+n/2)/80)*step)>20)count++;
        return count;
    }
    internal static int Edge(byte* buf,int w,int h,int stride,int side){
        int axis=side<2?h:w;
        int n=side<2?w:h;
        int offset=side==1?(h-1)*stride:side==3?(w-1)*4:0;
        int advance=side==0?stride:side==1?-stride:side==2?4:-4;
        int step=side<2?4:stride;
        int quiet=0,bright=0;
        for(int i=0;i<axis/4;i++){
            int light=LightCount(buf+offset+i*advance,step,n);
            if(light<=1&&bright==0)quiet++;
            else if(light>=14)bright++;
            else return 0;
            if(bright==4)return quiet>=4?quiet:0;
        }
        return 0;
    }
    internal static int Pair(int a,int b,int size){
        int diff=a-b;
        return a>=4&&b>=4&&diff>=-2&&diff<=2&&a+b<size/2?1:0;
    }
    internal static int Scene(byte* buf,int w,int h,int stride){
        int lit=0,dim=0;
        for(int y=1;y<20;y++)for(int x=1;x<20;x++){
            int v=Bright(buf+(y*h/20)*stride+(x*w/20)*4);
            if(v>=50)lit++;
            if(v<230)dim++;
        }
        return lit>=58&&dim>=30?1:0;
    }
    internal static void Sharpen(byte* input,byte* output,int w,int h,int stride,int gain){
        for(int y=0;y<h;y++){
            byte* line=input+y*stride;
            byte* dest=output+y*stride;
            for(int x=0;x<w;x++){
                int j=4*x;
                dest[j+3]=255;
                for(int c=j;c<j+3;c++){
                    int v=line[c];
                    if(x>0&&y>0&&x<w-1&&y<h-1){
                        int high=4*v-line[c-4]-line[c+4]-line[c-stride]-line[c+stride];
                        v+=Limit(high*gain/400,-40,40);
                    }
                    dest[c]=(byte)Limit(v,0,255);
                }
            }
        }
    }
}
}
