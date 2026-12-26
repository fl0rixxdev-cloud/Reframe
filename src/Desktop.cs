using System;
using System.Text;
using System.Drawing;
using System.IO;
using System.Diagnostics;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using H=System.IntPtr;

namespace Reframe {
public sealed class Target {
    public H Handle;
    public int Pid;
    public string Path,Class;
    public string Title {get;set;}
    public string ProcessName=>System.IO.Path.GetFileNameWithoutExtension(Path);
    public override string ToString()=>Title;
    bool examined;
    readonly List<string> children=new List<string>();
    public bool Contains(string title){
        if((Title??"").IndexOf(title,StringComparison.OrdinalIgnoreCase)>=0)return true;
        string tab=EmulatorTabs.Read(this);
        if(tab.Length>0)return tab.IndexOf(title,StringComparison.OrdinalIgnoreCase)>=0;
        if(!examined){
            examined=true;
            if(Handle!=H.Zero&&Alive)Desktop.EnumChildWindows(Handle,(child,_)=>{
                if(Desktop.Pid(child)==Pid&&Desktop.IsWindowVisible(child)){
                    string caption=Desktop.Title(child);
                    if(caption.Length>0)children.Add(caption);
                }
                return children.Count<48;
            },H.Zero);
        }
        return children.Exists(c=>c.IndexOf(title,StringComparison.OrdinalIgnoreCase)>=0);
    }
    public System.Windows.Media.ImageSource Icon {get;set;}
    public bool Alive=>Desktop.IsWindow(Handle)&&Desktop.Pid(Handle)==Pid;
}
internal static class Desktop {
    [StructLayout(LayoutKind.Sequential)]
    internal struct Rect {
        public int l,t,r,b;
        public Rect(Rectangle a){l=a.Left;t=a.Top;r=a.Right;b=a.Bottom;}
        public Rectangle Box=>Rectangle.FromLTRB(l,t,r,b);
    }
    [StructLayout(LayoutKind.Sequential)]
    internal struct Props {public int flags;public Rect dest,src;public byte opacity;public int visible,client;}
    [StructLayout(LayoutKind.Sequential)]
    internal struct Placement {
        internal int length,flags,show;
        internal Point min,max;
        internal Rect normal;
    }
    [DllImport("user32",SetLastError=true)] static extern bool GetWindowPlacement(H h,ref Placement p);
    [DllImport("user32",SetLastError=true)] static extern bool SetWindowPlacement(H h,ref Placement p);
    internal static Rectangle NormalBounds(H h){
        var p=new Placement{length=Marshal.SizeOf(typeof(Placement))};
        return GetWindowPlacement(h,ref p)?p.normal.Box:Rectangle.Empty;
    }
    internal static bool RestoreMaximized(H h,Rectangle normal){
        var p=new Placement{length=Marshal.SizeOf(typeof(Placement))};
        if(!GetWindowPlacement(h,ref p))return false;
        p.normal=new Rect(normal);
        p.flags=0;
        p.show=3;
        return SetWindowPlacement(h,ref p);
    }
    internal delegate bool Visitor(H h,H arg);
    internal delegate void EventProc(H hook,uint ev,H win,int obj,int child,uint thread,uint ms);
    [DllImport("user32")] internal static extern H SetWinEventHook(uint first,uint last,H mod,EventProc cb,uint pid,uint tid,uint flags);
    [DllImport("user32")] internal static extern bool UnhookWinEvent(H hook);
    [DllImport("user32")] internal static extern bool EnumChildWindows(H h,Visitor visit,H arg);
    [DllImport("user32")] internal static extern H GetWindow(H h,uint command);
    [DllImport("user32")] internal static extern H GetAncestor(H h,uint flags);
    [DllImport("user32",SetLastError=true)] internal static extern bool EnumWindows(Visitor visit,H arg);
    [DllImport("user32")] internal static extern bool IsWindowVisible(H h);
    [DllImport("user32")] internal static extern bool IsWindow(H h);
    [DllImport("user32")] internal static extern bool IsIconic(H h);
    [DllImport("user32")] internal static extern bool IsZoomed(H h);
    [DllImport("user32")] internal static extern H GetForegroundWindow();
    [DllImport("user32")] internal static extern bool SetForegroundWindow(H h);
    [DllImport("user32")] internal static extern bool ShowWindowAsync(H h,int n);
    [DllImport("user32")] internal static extern bool GetWindowRect(H h,out Rect r);
    [DllImport("user32")] internal static extern bool GetClientRect(H h,out Rect r);
    [DllImport("user32",SetLastError=true)] internal static extern int SetWindowLongW(H h,int index,int style);
    [DllImport("user32",SetLastError=true)] internal static extern bool SetWindowPos(H h,H after,int x,int y,int w,int height,int flags);
    [DllImport("user32")] internal static extern int GetWindowLongW(H h,int index);
    [DllImport("user32")] internal static extern uint GetWindowThreadProcessId(H h,out int pid);
    [DllImport("user32",CharSet=CharSet.Unicode)] internal static extern int GetWindowText(H h,StringBuilder text,int n);
    [DllImport("user32",CharSet=CharSet.Unicode)] internal static extern int GetClassName(H h,StringBuilder text,int n);
    [DllImport("kernel32")] static extern H OpenProcess(uint access,bool inherit,int id);
    [DllImport("kernel32")] static extern bool CloseHandle(H h);
    [DllImport("kernel32",CharSet=CharSet.Unicode)] static extern bool QueryFullProcessImageName(H h,uint flags,StringBuilder s,ref int n);
    [DllImport("user32",SetLastError=true)] internal static extern bool RegisterHotKey(H h,int id,int mods,int key);
    [DllImport("user32")] internal static extern bool UnregisterHotKey(H h,int id);
    [DllImport("user32")] internal static extern short GetAsyncKeyState(int key);
    [DllImport("user32")] internal static extern bool PostMessageW(H hwnd,int msg,H w,H l);
    [DllImport("user32")] internal static extern H ChildWindowFromPointEx(H h,Point p,uint flags);
    [DllImport("user32")] internal static extern int MapWindowPoints(H a,H b,ref Point pt,int count);
    [DllImport("user32")] internal static extern bool PrintWindow(H h,H dc,uint flags);
    [DllImport("user32")] internal static extern bool SetLayeredWindowAttributes(H h,uint key,byte opacity,uint flags);
    [DllImport("dwmapi")] internal static extern int DwmGetWindowAttribute(H h,int key,out int result,int size);
    [DllImport("dwmapi")] internal static extern int DwmSetWindowAttribute(H h,int key,ref int val,int size);
    [DllImport("dwmapi")] internal static extern int DwmRegisterThumbnail(H dst,H source,out H thumb);
    [DllImport("dwmapi")] internal static extern int DwmUnregisterThumbnail(H thumb);
    [DllImport("dwmapi")] internal static extern int DwmUpdateThumbnailProperties(H h,ref Props props);
    [DllImport("dwmapi")] internal static extern int DwmFlush();
    [DllImport("user32")] internal static extern H WindowFromPoint(Point p);
    public static int Pid(H h){GetWindowThreadProcessId(h,out int n);return n;}
    public static Size Client(H h){GetClientRect(h,out var r);return r.Box.Size;}
    public static Rectangle Frame(H h){GetWindowRect(h,out var r);return r.Box;}
    public static int OwnPid=Process.GetCurrentProcess().Id;
    public static string ProcessPath(int pid){
        H h=OpenProcess(0x1000,false,pid);
        if(h==H.Zero)return "";
        try{int len=2048;var s=new StringBuilder(len);return QueryFullProcessImageName(h,0,s,ref len)?s.ToString():"";}
        finally{CloseHandle(h);}
    }
    public static string Title(H h){var s=new StringBuilder(1024);GetWindowText(h,s,s.Capacity);return s.ToString();}
    public static Target Inspect(H h,bool includeOwn=false)=>Inspect(h,includeOwn,out _);
    static Target Inspect(H h,bool includeOwn,out bool inaccessible){
        inaccessible=false;
        if(h==H.Zero||!IsWindowVisible(h))return null;
        int id=Pid(h);
        if(id<=0||(!includeOwn&&id==OwnPid))return null;
        if(DwmGetWindowAttribute(h,14,out int cloaked,4)==0&&cloaked!=0)return null;
        string title=Title(h);
        int ex=GetWindowLongW(h,-20);
        bool untitled=string.IsNullOrWhiteSpace(title);
        // Tool windows and dialogs may be independent apps. Skip noninteractive
        // overlays, menus and empty utility surfaces, not all WS_EX_TOOLWINDOWs.
        if((ex&0x08000000)!=0&&(ex&0x40000)==0)return null;
        if(!IsIconic(h)){
            var size=Client(h);
            if(size.Width<=0||size.Height<=0)return null;
        }
        if(untitled&&(ex&0x40000)==0){
            if((ex&0x80)!=0||GetWindow(h,4)!=H.Zero)return null;
            // An unowned borderless app may have neither caption nor title.
            var bounds=Frame(h);
            if((GetWindowLongW(h,-16)&0x00C40000)==0&&(bounds.Width<100||bounds.Height<80))return null;
        }
        var c=new StringBuilder(256);GetClassName(h,c,256);
        string cls=c.ToString();
        if(cls=="Progman"||cls=="WorkerW"||cls=="Shell_TrayWnd"||cls=="Shell_SecondaryTrayWnd"||
           cls=="#32768"||cls=="tooltips_class32"||cls=="Windows.UI.Core.CoreWindow"&&untitled)return null;
        if(cls.StartsWith("WindowsForms10."))cls=cls.Split(new[]{"_r","_ad","app."},StringSplitOptions.None)[0];
        if(cls.StartsWith("HwndWrapper["))cls=cls.Split(';')[0];
        string path=ProcessPath(id);
        if(path==""){inaccessible=true;return null;}
        if(untitled)title=Path.GetFileNameWithoutExtension(path);
        return new Target{Handle=h,Pid=id,Path=path,Title=title,Class=cls};
    }
    public static List<Target> Windows()=>Windows(out _);
    internal static List<Target> Windows(out int unavailable){
        var list=new List<Target>();int skipped=0;
        if(!EnumWindows((h,a)=>{
            var t=Inspect(h,false,out bool denied);
            if(t!=null)list.Add(t);
            if(denied)skipped++;
            return true;
        },H.Zero))throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        unavailable=skipped;return list;
    }
    [DllImport("user32",SetLastError=true)] internal static extern H SendMessageTimeoutW(H h,uint msg,H w,H l,uint flags,uint ms,out H result);
    internal static bool Responsive(H window)=>SendMessageTimeoutW(window,0,H.Zero,H.Zero,0x23,90,out _)!=H.Zero;
    public static bool Move(H h,Rectangle r)=>SetWindowPos(h,H.Zero,r.X,r.Y,r.Width,r.Height,0x4014);
    public static void Dark(H h){int on=1;DwmSetWindowAttribute(h,20,ref on,4);}
}
internal sealed class Thumbnail:IDisposable {
    H h;
    public Thumbnail(H host,H source){Marshal.ThrowExceptionForHR(Desktop.DwmRegisterThumbnail(host,source,out h));}
    public void Draw(Rectangle dest,Rectangle src){
        var p=new Desktop.Props{flags=31,dest=new Desktop.Rect(dest),src=new Desktop.Rect(src),opacity=255,visible=1,client=1};
        Marshal.ThrowExceptionForHR(Desktop.DwmUpdateThumbnailProperties(h,ref p));
    }
    public void Dispose(){if(h!=H.Zero)Desktop.DwmUnregisterThumbnail(h);h=H.Zero;}
}
}


