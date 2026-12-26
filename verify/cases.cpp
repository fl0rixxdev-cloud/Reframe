#include <cassert>
#include <random>
#include <cstdio>
#include <vector>
#include <algorithm>
struct Pic {
    int w,h,stride;
    std::vector<byte> data;
    Pic(int width,int height,int padding):w(width),h(height),stride(4*w+padding),data(h*stride,0){}
    void draw(int top,int bottom,int left,int right,int v){
        for(int y=top;y<h-bottom;y++)for(int x=left;x<w-right;x++)
            for(int channel=0;channel<3;channel++)data[stride*y+4*x+channel]=v;
    }
    int edge(int side){return Edge(data.data(),w,h,stride,side);}
    bool valid(){return Scene(data.data(),w,h,stride)!=0;}
};
int main(){
    std::mt19937 gen(1234);
    for(int i=0;i<100000;i++){
        int src=16+gen()%16369,dst=2+gen()%16383,p=25+gen()%276;
        int w=Visible(src,p),d=Extent(dst,p);
        assert(w>=1&&w<=src&&d>=1&&d<=dst);
        assert(p>100?d==dst:w==src);
        int q=gen()%dst;
        assert(Coordinate(-123,src,dst)==0&&Coordinate(dst+99,src,dst)==src-1);
        assert(Coordinate(q,src,dst)<=Coordinate(q+1,src,dst));
        assert(std::abs(Coordinate(q,src,dst)-double(q)*(src-1)/(dst-1))<=.50000001);
        int motion=int(gen()%65537)-32768;
        assert(Drag(motion,dst,src,100,1)==motion);
        assert(Drag(motion,dst,src,160,0)==-Drag(-motion,dst,src,160,0));
    }
    puts("PASS 100000 randomized zoom, pointer and gain cases");
    assert(Drag(120,2560,1920,100,0)==90&&Drag(120,2560,1920,100,1)==120);
    assert(Extent(2560,75)==1920&&Visible(1920,150)==1280);
    Pic dark(1709,1282,12);
    dark.draw(0,0,0,0,9);assert(!dark.valid());
    dark.draw(120,120,200,200,29);assert(!dark.valid());
    Pic partial(1440,1080,0);partial.draw(70,0,0,0,100);
    assert(!Pair(partial.edge(0),partial.edge(1),1080));
    Pic noise(1440,1080,0);noise.draw(50,50,0,0,150);
    noise.draw(0,1040,0,1220,230);
    assert(!Pair(noise.edge(0),noise.edge(1),1080));
    Pic one(1200,900,0);one.draw(1,1,1,1,180);
    for(int i=0;i<4;i++)assert(one.edge(i)==0);
    for(int i=0;i<240;i++){
        int w=320+gen()%800,h=220+gen()%500;
        int top=4+gen()%(h/6),left=4+gen()%(w/6);
        Pic sample(w,h,4*(i%5));sample.draw(top,top,left,left,60+gen()%160);
        assert(sample.valid());
        assert(sample.edge(0)==top&&sample.edge(1)==top&&sample.edge(2)==left&&sample.edge(3)==left);
        assert(Pair(top,top+2,h)&&!Pair(left,left+3,w));
    }
    puts("PASS 240 bar geometries with padded rows, dim scenes, thin edges, asymmetry and HUD");
    for(int k=0;k<128;k++){
        Pic p(1+gen()%120,1+gen()%120,4*(k%5));
        for(auto& value:p.data)value=gen()%256;
        auto out=p.data;int gain=gen()%101;
        Sharpen(p.data.data(),out.data(),p.w,p.h,p.stride,gain);
        for(int y=0;y<p.h;y++)for(int x=0;x<p.w;x++){
            int j=y*p.stride+x*4;
            for(int c=j;c<j+3;c++){
                assert(std::abs(out[c]-p.data[c])<=40);
                if(!gain||x==0||y==0||x==p.w-1||y==p.h-1)assert(out[c]==p.data[c]);
            }
            assert(out[j+3]==255);
        }
    }
    puts("PASS 128 sharpen bounds and alpha cases");
}
