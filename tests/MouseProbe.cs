using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using H=System.IntPtr;

namespace Reframe {
internal static partial class Checks {
    // Same checks as --test, using only the standalone fixture. Never open a
    // game, update a user profile, or substitute a simulated pass for Win32.
    internal static int MouseProbe(){
        using(var buffer=new MemoryStream()){
            using(log=new StreamWriter(buffer,new System.Text.UTF8Encoding(false),1024,true)){
                Log("Reframe 1.0 RC6 | Mouse check");
                Suite("cursor model",GamePointerModel);
                Suite("uniform speed",UniformSpeedModel);
                Suite("mouse window",()=>{
                    var exe=Assembly.GetExecutingAssembly().Location;
                    using(var child=Process.Start(new ProcessStartInfo(exe,"--fixture"){UseShellExecute=false})){
                        try{
                            Target src=null;
                            for(int i=0;i<60;i++){
                                Pump(50);
                                if(child.HasExited)throw new InvalidOperationException("Test window closed");
                                src=Desktop.Windows().FirstOrDefault(t=>t.Pid==child.Id&&t.Path==exe&&t.Title=="Reframe.Probe");
                                if(src!=null&&Desktop.SendMessageTimeoutW(src.Handle,0x805E,H.Zero,H.Zero,0x23,60,out var painted)!=H.Zero&&painted==(H)1)break;
                            }
                            if(src==null||!src.Alive)throw new InvalidOperationException("Mouse test window unavailable");
                            Desktop.SetForegroundWindow(src.Handle);Pump(100);
                            if(Desktop.GetForegroundWindow()!=src.Handle)throw new InvalidOperationException("Test lost focus. Retry without switching apps.");
                            GamePointerDesktop(src,Screen.FromHandle(src.Handle).Bounds);
                        }finally{
                            if(!child.HasExited){
                                child.CloseMainWindow();
                                if(!child.WaitForExit(2200))Check(false,"test window did not close");
                            }
                        }
                    }
                });
                Log("Failures: "+fails);
            }
            return Command.Output(fails==0?0:1,System.Text.Encoding.UTF8.GetString(buffer.ToArray()).TrimEnd(),false);
        }
    }
    static void CameraDelivery(Surface v){
        var size=Desktop.Client(v.Source.Handle);
        var center=new Point(size.Width/2,size.Height/2);
        var client=new Point(center.X+40,center.Y+40);
        var local=client;Desktop.MapWindowPoints(v.Source.Handle,v.Handle,ref local,1);
        var speed=v.CurrentSpeed;
        int x=center.X+(int)Math.Round(40*speed.X,MidpointRounding.AwayFromZero);
        int y=center.Y+(int)Math.Round(40*speed.Y,MidpointRounding.AwayFromZero);
        var before=v.CameraCount;
        bool sent=Desktop.PostMessageW(v.Source.Handle,0x8060,(H)512,H.Zero)&&v.ForwardLocked(local);
        Pump(70);
        Check(sent&&Desktop.Title(v.Source.Handle)=="Input 512 0 "+x+" "+y&&v.CameraCount==before+1,
            "another process receives corrected camera coordinates for the current zoom");
        sent=v.Forward(513,(H)1,local)&&v.Forward(514,H.Zero,local);
        Pump(60);
        Check(sent&&Desktop.Title(v.Source.Handle)=="Click "+client.X+" "+client.Y&&v.CameraCount==before+1,
            "leaving camera control restores unmodified click coordinates");
    }
    static void ButtonRecovery(Surface v){
        var src=v.Source.Handle;
        var point=new Point(v.CropRect.Left+v.CropRect.Width/2,v.CropRect.Top+v.CropRect.Height/2);
        var local=point;Desktop.MapWindowPoints(src,v.Handle,ref local,1);
        bool sent=v.Forward(513,(H)1,local)&&v.Forward(523,(H)((2<<16)|65),local);
        sent&=Desktop.PostMessageW(src,0x8060,(H)514,H.Zero);
        // Inspect the exact dispatch before a real desktop mouse move with no
        // physically held buttons can arrive and legitimately release the rest.
        sent&=Desktop.SendMessageTimeoutW(v.Handle,512,(H)64,(H)((local.Y<<16)|(local.X&65535)),3,200,out _)!=H.Zero;
        int held=v.HeldButtons;
        Pump(80);
        Check(sent&&Desktop.Title(src)=="Input 514 64 "+point.X+" "+point.Y&&held==64,
            "missing left release is reconciled without releasing a held side button");
        if(v.HeldButtons!=0)v.Forward(524,(H)(2<<16),local);
        sent=v.Forward(523,(H)((2<<16)|64),local)&&v.HeldButtons==64&&Desktop.PostMessageW(src,0x8060,(H)524,H.Zero);
        v.Suspend();Pump(80);
        Check(sent&&Desktop.Title(src)=="Input 524 "+(2<<16)+" "+point.X+" "+point.Y&&v.HeldButtons==0,
            "suspend forwards the correct side-button release and clears the drag owner");
    }
}
internal sealed partial class Surface {
    internal int HeldButtons=>down;
    internal long CameraCount=>cameraMoves;
    internal bool ForwardLocked(Point local){
        var center=new Point(lastSize.Width/2,lastSize.Height/2);
        camera.Reset();ResetTravel();
        try{
            for(int i=0;i<3;i++)camera.Sample(center,lastSize,true,i*16);
            return camera.Locked&&Forward(512,H.Zero,local);
        }finally{camera.Reset();StartTravel();}
    }
}
}
