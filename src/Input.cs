using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using H=System.IntPtr;
using static Reframe.Lang;

namespace Reframe {
internal static class Chord {
    internal static bool Valid(int code){
        int key=code&255;
        return code==0||code>0&&code<=2047&&(key==5||key==6||
            (key>=8&&key<255&&key!=16&&key!=17&&key!=18&&key!=91&&key!=92&&(key<160||key>165)&&
            (key<48||key>90||code>=256)));
    }
    internal static bool Down(int key)=>Desktop.GetAsyncKeyState(key)<0;
    internal static int Mods=>(Down(16)?1:0)|(Down(17)?2:0)|(Down(18)?4:0);
    internal static bool Pressed(int code,int mods)=>code!=0&&mods==(code>>8)&&Down(code&255);
    internal static string Text(int code){
        if(code==0)return T("Нет","Off");
        int k=code&255;
        return ((code&512)!=0?"Ctrl + ":"")+((code&1024)!=0?"Alt + ":"")+((code&256)!=0?"Shift + ":"")+
            (k==5?"Mouse 4":k==6?"Mouse 5":((Keys)k).ToString());
    }
    internal static int WinMods(int code)=>0x4000|((code&256)!=0?4:0)|((code&512)!=0?2:0)|((code&1024)!=0?1:0);
}
internal sealed partial class Controller {
    readonly HashSet<int> held=new HashSet<int>();
    bool bypass;
    internal bool EditingKeys;
    internal Action<Profile> UseProfile;
    internal Action CycleProfile;
    internal bool Holding=>bypass;
    internal void CheckKeys(){
        if(EditingKeys){bypass=false;return;}
        int mods=Chord.Mods;
        bool Edge(int code){
            if(!Chord.Pressed(code,mods)){held.Remove(code);return false;}
            return held.Add(code);
        }
        if(!Hot&&Edge(prefs.ToggleCode))Toggle();
        if(Edge(prefs.PanelKey))RestoreRequested?.Invoke();
        if(Edge(prefs.CycleKey))CycleProfile?.Invoke();
        if(Edge(prefs.CursorKey))Current?.View?.ToggleCursor();
        bypass=Current!=null&&Chord.Pressed(prefs.HoldKey,mods);
        foreach(var p in prefs.Items)if(p.Binding!=0&&Edge(p.Binding)){UseProfile?.Invoke(p);break;}
    }
}
internal sealed partial class Surface {
    [StructLayout(LayoutKind.Sequential)]
    struct RawDevice {internal ushort page,usage;internal uint flags;internal H target;}
    [StructLayout(LayoutKind.Sequential)]
    struct RawPacket {
        internal uint type,length;
        internal H device,param;
        internal ushort flags,reserved;
        internal uint buttons,rawButtons;
        internal int x,y;
        internal uint extra;
    }
    [DllImport("user32",SetLastError=true)] static extern bool RegisterRawInputDevices([In] RawDevice[] list,uint count,uint size);
    [DllImport("user32")] static extern uint GetRawInputData(H handle,uint what,out RawPacket packet,ref uint size,uint header);
    bool listening;
    Point anchor,anchorClient,rawDelta;
    bool haveRaw;
    internal bool RawActive=>listening;
    void Listen(bool enable){
        if(enable==listening)return;
        var mouse=new RawDevice{page=1,usage=2,flags=enable?0x100u:1u,target=enable?Handle:H.Zero};
        if(RegisterRawInputDevices(new[]{mouse},1,(uint)Marshal.SizeOf(typeof(RawDevice))))listening=enable;
        haveRaw=false;rawDelta=Point.Empty;
    }
    void ObserveMotion(H handle){
        if(!listening||(!Mode.ProjectCursor&&down==0)||!Visible||Desktop.GetForegroundWindow()!=Source.Handle)return;
        uint size=(uint)Marshal.SizeOf(typeof(RawPacket));
        if(GetRawInputData(handle,0x10000003,out var packet,ref size,24)!=48||packet.type!=0||(packet.flags&1)!=0)return;
        if(Mode.ProjectCursor){
            // Direction evidence only. Never replay or modify raw device packets.
            RecordMotion(packet.x,packet.y);
            return;
        }
        rawDelta.X=Kernel.Limit(rawDelta.X+Kernel.Limit(packet.x,-8192,8192),-32768,32768);
        rawDelta.Y=Kernel.Limit(rawDelta.Y+Kernel.Limit(packet.y,-8192,8192),-32768,32768);
        haveRaw=true;
    }
    internal Point ClientPoint(Point local){
        if(!Mode.ProjectCursor)return Mapped(local);
        Desktop.MapWindowPoints(Handle,Source.Handle,ref local,1);
        return local;
    }
    Point MousePoint(Point pt,int msg){
        if(Mode.ProjectCursor){
            var client=ClientPoint(pt);
            return msg==512?CameraPoint(client):client;
        }
        if(down==0){
            if(ButtonDown(msg)){
                anchor=pt;anchorClient=Mapped(pt);rawDelta=Point.Empty;haveRaw=false;
            }
            return Mapped(pt);
        }
        if(Mode.GainX==100&&Mode.GainY==100&&!Mode.Compensate&&!listening)return Mapped(pt);
        var d=listening&&haveRaw?rawDelta:new Point(pt.X-anchor.X,pt.Y-anchor.Y);
        int scale=Mode.Compensate?1:0;
        return new Point(
            Kernel.Limit(anchorClient.X+Kernel.Drag(d.X,Output.Width,CropRect.Width,Mode.GainX,scale),CropRect.Left,CropRect.Right-1),
            Kernel.Limit(anchorClient.Y+Kernel.Drag(d.Y,Output.Height,CropRect.Height,Mode.GainY,scale),CropRect.Top,CropRect.Bottom-1));
    }
}
}
