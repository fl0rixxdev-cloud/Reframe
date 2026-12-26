using System;
using System.Runtime.InteropServices;
using System.Threading;
using H=System.IntPtr;

namespace Reframe {
// The observer has no windows. It never links the overlay's UI queue to another app.
// Read the foreground client's cursor handle, independent of the global overlay cursor.
internal sealed class CursorObserver:IDisposable {
    [DllImport("user32")] static extern bool AttachThreadInput(uint from,uint to,bool attach);
    [DllImport("user32")] static extern H GetCursor();
    [DllImport("kernel32")] static extern uint GetCurrentThreadId();
    [DllImport("user32")] static extern bool PeekMessageW(out Msg msg,H hwnd,uint min,uint max,uint remove);
    [StructLayout(LayoutKind.Sequential)] struct Msg {public H window;public uint id;public H w,l;public uint time;public int x,y;public uint extra;}
    readonly Target target;
    readonly Thread thread;
    volatile bool stop;
    internal volatile bool Ready;
    internal H Shape;
    internal CursorObserver(Target source){
        target=source;
        thread=new Thread(Watch){IsBackground=true,Name="Reframe.Cursor"};
        thread.Start();
    }
    void Watch(){
        uint from=GetCurrentThreadId();
        uint to=Desktop.GetWindowThreadProcessId(target.Handle,out int pid);
        if(to==0||pid!=target.Pid||pid==Desktop.OwnPid)return;
        PeekMessageW(out _,H.Zero,0,0,0);
        // Do not bind during a hotkey chord or an in-progress mouse drag.
        while(!stop&&Desktop.GetForegroundWindow()==target.Handle&&
            (Desktop.GetAsyncKeyState(17)<0||Desktop.GetAsyncKeyState(18)<0||Desktop.GetAsyncKeyState(16)<0||
             Desktop.GetAsyncKeyState(1)<0||Desktop.GetAsyncKeyState(2)<0))Thread.Sleep(25);
        if(stop||Desktop.GetForegroundWindow()!=target.Handle||!AttachThreadInput(from,to,true))return;
        try{
            // Detaching while Windows is switching input queues can give focus
            // back to the source. Do not read a cursor during that transition.
            int pending=0;
            while(!stop){
                H active=Desktop.GetForegroundWindow();
                if(active==H.Zero&&pending++<6){Thread.Sleep(16);continue;}
                if(active!=target.Handle)break;
                pending=0;
                Interlocked.Exchange(ref Shape,GetCursor());Ready=true;
                Thread.Sleep(16);
            }
        }finally{Ready=false;AttachThreadInput(from,to,false);}
    }
    public void Dispose(){stop=true;thread.Join(60);}
}
}
