using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows.Automation;
using H=System.IntPtr;
namespace Reframe {
// A Qt top-level caption may stay constant when Android changes apps.
// Request only selected tab names from the accessibility provider. If a provider
// hangs, leave the request outstanding and do not queue more work for it.
internal static class EmulatorTabs {
    sealed class Entry {
        internal int Process;
        internal long Due,Expires;
        internal string Tab="";
        internal Task<string> Query;
    }
    static readonly Dictionary<H,Entry> cache=new Dictionary<H,Entry>();
    static readonly Stopwatch time=Stopwatch.StartNew();
    internal static string Read(Target t){
        if(!Viewport.Emulator(t)||t.Handle==H.Zero||!t.Alive)return "";
        long now=time.ElapsedMilliseconds;
        if(!cache.TryGetValue(t.Handle,out var e)||e.Process!=t.Pid){
            if(cache.Count>=12)cache.Clear();
            cache[t.Handle]=e=new Entry{Process=t.Pid};
        }
        if(e.Query!=null&&e.Query.IsCompleted){
            if(e.Query.Status==TaskStatus.RanToCompletion)e.Tab=e.Query.Result;
            else {var ignored=e.Query.Exception;e.Tab="";}
            e.Query=null;e.Expires=now+2500;
        }
        if(e.Query==null&&now>=e.Due&&Desktop.GetForegroundWindow()==t.Handle){
            e.Due=now+950;
            var handle=t.Handle;int owner=t.Pid;
            e.Query=Task.Run(()=>Selected(handle,owner));
        }
        return now<e.Expires?e.Tab:"";
    }
    static string Selected(H handle,int pid){
        try{
            if(Desktop.Pid(handle)!=pid)return "";
            var scope=AutomationElement.FromHandle(handle);
            var filter=new AndCondition(
                new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.TabItem),
                new PropertyCondition(SelectionItemPattern.IsSelectedProperty,true),
                new PropertyCondition(AutomationElement.IsOffscreenProperty,false));
            var tabs=scope.FindAll(TreeScope.Descendants,filter);
            if(tabs.Count!=1||Desktop.Pid(handle)!=pid)return "";
            var name=tabs[0].Current.Name;
            return name!=null&&name.Length<=200?name:"";
        }catch{return "";}
    }
}
}
