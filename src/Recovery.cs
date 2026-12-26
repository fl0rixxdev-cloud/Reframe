using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using H=System.IntPtr;
using static Reframe.Lang;

namespace Reframe {
// Only the source window bearing our per-session property may be restored.
// Never look up a replacement by executable name alone.
internal sealed class WindowBackup {
    [DllImport("user32",CharSet=CharSet.Unicode)] static extern bool SetPropW(H h,string name,H value);
    [DllImport("user32",CharSet=CharSet.Unicode)] static extern H GetPropW(H h,string name);
    [DllImport("user32",CharSet=CharSet.Unicode)] static extern H RemovePropW(H h,string name);
    const int Mask=unchecked((int)0x80C40000);
    readonly Guid token;
    readonly H window;
    readonly int owner,pid,style;
    readonly long born,created;
    readonly string path;
    readonly Rectangle rect,normal;
    string Marker=>"Reframe.Backup."+token.ToString("N");
    static string Folder=>Path.Combine(Program.Data,"Restore");
    string Record=>Path.Combine(Folder,token.ToString("N")+".state");
    static long Started(int id){
        try{using(var p=Process.GetProcessById(id))return p.StartTime.ToUniversalTime().Ticks;}catch{return -1;}
    }
    WindowBackup(Guid id,BinaryReader r){
        token=id;owner=r.ReadInt32();born=r.ReadInt64();window=(H)r.ReadInt64();pid=r.ReadInt32();created=r.ReadInt64();
        path=r.ReadString();style=r.ReadInt32();
        rect=new Rectangle(r.ReadInt32(),r.ReadInt32(),r.ReadInt32(),r.ReadInt32());
        if(r.BaseStream.Position<r.BaseStream.Length)
            normal=new Rectangle(r.ReadInt32(),r.ReadInt32(),r.ReadInt32(),r.ReadInt32());
    }
    WindowBackup(Target target,Rectangle original,int current){
        token=Guid.NewGuid();window=target.Handle;pid=target.Pid;path=target.Path;
        if(Desktop.IsZoomed(window))normal=Desktop.NormalBounds(window);
        owner=Desktop.OwnPid;born=Started(owner);created=Started(pid);style=current;rect=original;
    }
    internal static WindowBackup Arm(Target target,Rectangle rect,int style,TraceLog log){
        if(Program.Testing)return null;
        var b=new WindowBackup(target,rect,style);
        try{
            if(b.born<=0||b.created<=0||!target.Alive||!SetPropW(b.window,b.Marker,(H)1))
                throw new InvalidOperationException();
            Directory.CreateDirectory(Folder);
            using(var r=new BinaryWriter(File.Open(b.Record,FileMode.CreateNew,FileAccess.Write,FileShare.None))){
                r.Write(b.owner);r.Write(b.born);r.Write(b.window.ToInt64());r.Write(b.pid);r.Write(b.created);
                r.Write(b.path);r.Write(style);r.Write(rect.X);r.Write(rect.Y);r.Write(rect.Width);r.Write(rect.Height);
                if(!b.normal.IsEmpty){r.Write(b.normal.X);r.Write(b.normal.Y);r.Write(b.normal.Width);r.Write(b.normal.Height);}
            }
            using(var guard=Process.Start(new ProcessStartInfo(Application.ExecutablePath,"--restore-window "+b.token.ToString("N")){
                UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden
            })){if(guard==null)throw new InvalidOperationException();}
            return b;
        }catch{
            b.Clear();log?.Add("recovery unavailable",false,true);
            throw new InvalidOperationException(T("Нельзя сохранить состояние окна. Размер сохранён.","Unable to protect window state. Resize skipped."));
        }
    }
    internal void Clear(){
        if(GetPropW(window,Marker)==(H)1)RemovePropW(window,Marker);
        try{File.Delete(Record);}catch{}
    }
    static WindowBackup Load(Guid id){
        string file=Path.Combine(Folder,id.ToString("N")+".state");
        using(var reader=new BinaryReader(File.OpenRead(file))){
            if(reader.BaseStream.Length>16384)throw new IOException();
            return new WindowBackup(id,reader);
        }
    }
    bool Confirmed()=>born>0&&created>0&&rect.Width>0&&rect.Height>0&&rect.Width<=32768&&rect.Height<=32768&&
        GetPropW(window,Marker)==(H)1&&Desktop.Pid(window)==pid&&Started(pid)==created&&
        string.Equals(path,Desktop.ProcessPath(pid),StringComparison.OrdinalIgnoreCase);
    bool Restore(){
        if(!Confirmed()){Clear();return false;}
        if(!Desktop.Responsive(window))return false;
        int current=Desktop.GetWindowLongW(window,-16);
        if(Desktop.SetWindowLongW(window,-16,(current&~Mask)|(style&Mask))==0)return false;
        if(!normal.IsEmpty){
            if(normal.Width<1||normal.Height<1||normal.Width>32768||normal.Height>32768||
               !Desktop.RestoreMaximized(window,normal))return false;
        }else if(!Desktop.SetWindowPos(window,H.Zero,rect.Left,rect.Top,rect.Width,rect.Height,0x34))return false;
        Clear();return true;
    }
    internal static int Monitor(Guid token){
        try{
            var state=Load(token);
            if(Started(state.owner)==state.born){
                using(var p=Process.GetProcessById(state.owner)){
                    while(!p.WaitForExit(600))if(!File.Exists(state.Record))return 0;
                }
            }
            if(File.Exists(state.Record))return state.Restore()?0:1;
            return 0;
        }catch{return 1;}
    }
    internal static void Recover(){
        if(Program.Testing||!Directory.Exists(Folder))return;
        try{
            foreach(string file in Directory.EnumerateFiles(Folder,"*.state").Take(12)){
                try{
                    if(!Guid.TryParseExact(Path.GetFileNameWithoutExtension(file),"N",out var token))continue;
                    var state=Load(token);
                    if(state.born==Started(state.owner))continue;
                    if(!state.Confirmed()){state.Clear();continue;}
                    if(MessageBox.Show(T("После сбоя восстановить окно ","Recover window after interrupted scaling? ")+
                        Path.GetFileName(state.path)+" · "+Layout.Dim(state.rect.Size)+"?","Reframe",MessageBoxButtons.YesNo)==DialogResult.Yes)
                        state.Restore();
                    else state.Clear();
                }catch{}
            }
        }catch{}
    }
}
}

