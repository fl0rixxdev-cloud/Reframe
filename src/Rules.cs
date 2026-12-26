using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using H=System.IntPtr;
using static Reframe.Lang;

namespace Reframe {
internal sealed class Rules {
    sealed class Observation {
        internal int Pid;
        internal Size Size;
        internal Rectangle Content;
        internal string Rule;
        internal long Since;
    }
    readonly Dictionary<H,Observation> observations=new Dictionary<H,Observation>();
    readonly Preferences prefs;
    readonly Stopwatch clock=Stopwatch.StartNew();
    long nextScan,nextCheck;
    H last;
    internal string Reason=T("ожидание","idle");
    internal Rules(Preferences settings){prefs=settings;}
    internal void Reset(){observations.Clear();nextScan=nextCheck=0;}
    internal static bool Eligible(H h,Size size){
        if(size.Width<320||size.Height<200||Desktop.IsIconic(h))return false;
        int style=Desktop.GetWindowLongW(h,-16);
        return !((style&0x00c40000)==0&&size.Width<700&&size.Height<420);
    }
    Profile Observe(Target target,bool report){
        if(target==null){if(report)Reason=T("окно недоступно","unsupported window");return null;}
        var h=target.Handle;
        var rule=prefs.Match(target);
        var size=Desktop.Client(h);
        if(rule?.Auto!=true||!Eligible(h,size)){
            observations.Remove(h);
            if(report)Reason=rule==null?T("нет совпадения по пути, классу и заголовку","no path, class and title match"):!rule.Auto?T("ручной профиль","manual profile"):T("окно свёрнуто или ещё загружается","minimized or splash");
            return null;
        }
        // Qt can finish sizing the host before Android creates its render child.
        var content=Rectangle.Empty;
        bool device=rule.ContentOnly&&string.Equals(target.ProcessName,"MuMuNxDevice",StringComparison.OrdinalIgnoreCase);
        if(device)Viewport.NativeDisplay(target,size,out content);
        if(!observations.TryGetValue(h,out var old)||old.Pid!=target.Pid||old.Rule!=rule.Id||old.Size!=size||old.Content!=content){
            observations[h]=new Observation{Pid=target.Pid,Size=size,Content=content,Rule=rule.Id,Since=clock.ElapsedMilliseconds};
            if(report)Reason=T("ждём стабильного размера","waiting for stable window");
            return null;
        }
        if(clock.ElapsedMilliseconds-old.Since<330)return null;
        if(device&&content.IsEmpty&&clock.ElapsedMilliseconds-old.Since<5000){
            if(report)Reason=T("ждём окно Android","waiting for Android view");
            return null;
        }
        if(report&&!Desktop.Responsive(h)){if(report)Reason=T("окно занято","window busy");return null;}
        if(report)Reason=T("правило №","matched #")+(prefs.Items.IndexOf(rule)+1)+(rule.Match.Length>0?T(" (заголовок)"," (title)"):T(" (путь и класс)"," (path and class)"));
        return rule;
    }
    internal (Target,Profile) Poll(H fg,H host){
        var now=clock.ElapsedMilliseconds;
        if(last==fg&&now<nextCheck)return default;
        last=fg;nextCheck=now+130;
        if(!prefs.Items.Any(p=>p.Auto)){Reason=T("нет включённых правил","no enabled rules");return default;}
        if(now>=nextScan){
            nextScan=now+1600;
            var windows=Desktop.Windows();
            var open=new HashSet<H>(windows.Select(w=>w.Handle));
            foreach(var gone in observations.Keys.Where(x=>!open.Contains(x)).ToArray())observations.Remove(gone);
            foreach(var t in windows)if(t.Handle!=fg)Observe(t,false);
        }
        if(fg==H.Zero||fg==host||Desktop.IsIconic(fg)){Reason=T("ожидание фокуса","waiting for focus");return default;}
        var target=Desktop.Inspect(fg);
        var p=Observe(target,true);
        if(p==null||Desktop.GetForegroundWindow()!=fg)return default;
        return (target,p);
    }
}
internal sealed class TraceLog {
    readonly Queue<string> entries=new Queue<string>();
    internal bool Enabled,Verbose;
    internal void Add(string text,bool detail=false,bool error=false){
        if(!Enabled||detail&&!Verbose)return;
        if(entries.Count>=240)entries.Dequeue();
        entries.Enqueue(DateTime.Now.ToString("HH:mm:ss.fff")+(error?"  ERR  ":detail?"  DBG  ":"  INF  ")+text);
    }
    internal string Read(bool errors)=>string.Join(Environment.NewLine,entries.Where(s=>!errors||s.Contains("  ERR  ")));
    internal void Clear()=>entries.Clear();
}
}
