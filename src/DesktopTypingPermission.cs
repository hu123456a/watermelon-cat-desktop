using System;
using System.Diagnostics;
using System.Threading;
using System.Windows.Automation;
using System.Windows.Threading;

namespace WatermelonCat
{
    internal sealed class DesktopTypingPermission : IDisposable
    {
        internal sealed class Scope
        {
            internal readonly Native.ForegroundEditor Editor;
            internal readonly int[] Element;
            internal readonly int Generation;
            internal long CheckedAt;
            public Scope(Native.ForegroundEditor editor,int[] element,int generation)
            { Editor=editor; Element=element; Generation=generation; CheckedAt=Stopwatch.GetTimestamp(); }
        }

        private sealed class Pulse
        {
            internal readonly int Key;
            internal readonly Scope Scope;
            internal readonly long At=Stopwatch.GetTimestamp();
            internal Pulse(int key,Scope scope) { Key=key; Scope=scope; }
        }

        private readonly Dispatcher dispatcher;
        private readonly Action<int> present;
        private readonly uint petProcess;
        private readonly AutoResetEvent wake=new AutoResetEvent(false);
        private readonly Thread worker;
        private Scope scope;
        private Pulse pending;
        private int generation;
        private volatile bool enabled;
        private volatile bool stopped;

        public DesktopTypingPermission(Dispatcher dispatcher,Action<int> present)
        {
            this.dispatcher=dispatcher;
            this.present=present;
            using (var process=Process.GetCurrentProcess()) petProcess=(uint)process.Id;
            worker=new Thread(Observe) { IsBackground=true,Name="Watermelon Cat focused editor check" };
            worker.SetApartmentState(ApartmentState.MTA);
            worker.Start();
        }

        public void SetEnabled(bool value)
        {
            enabled=value;
            Invalidate();
        }

        public Scope Current()
        {
            Scope cached=Volatile.Read(ref scope);
            if (!enabled || cached==null || cached.Generation!=Volatile.Read(ref generation) ||
                Stopwatch.GetTimestamp()-Interlocked.Read(ref cached.CheckedAt)>Stopwatch.Frequency/5) return null;
            return cached.Editor.Matches(Native.Editor()) ? cached : null;
        }

        public void Offer(int key)
        {
            Scope cached=Current();
            if (cached==null || key==0) return;
            // One unplayed visual pulse at most. New input replaces it; there
            // is no history, text extraction, or queue of captured keystrokes.
            Interlocked.Exchange(ref pending,new Pulse(key,cached));
            wake.Set();
        }

        private void Invalidate()
        {
            Interlocked.Increment(ref generation);
            Volatile.Write(ref scope,null);
            Interlocked.Exchange(ref pending,null);
            if (!stopped) wake.Set();
        }

        private void FocusChanged(object sender,AutomationFocusChangedEventArgs args) { Invalidate(); }

        private void Observe()
        {
            bool watching=false;
            AutomationFocusChangedEventHandler handler=FocusChanged;
            try
            {
                while (!stopped)
                {
                    if (enabled!=watching)
                    {
                        try
                        {
                            if (enabled) { Automation.AddAutomationFocusChangedEventHandler(handler); watching=true; }
                            else { Automation.RemoveAutomationFocusChangedEventHandler(handler); watching=false; }
                        }
                        catch (Exception) { Invalidate(); wake.WaitOne(400); continue; }
                    }
                    if (!enabled || !watching) { wake.WaitOne(); continue; }
                    Pulse candidate=Interlocked.Exchange(ref pending,null);
                    Scope verified=Check();
                    if (candidate!=null && verified==candidate.Scope &&
                        Stopwatch.GetTimestamp()-candidate.At<Stopwatch.Frequency/6 &&
                        !dispatcher.HasShutdownStarted)
                    {
                        dispatcher.BeginInvoke(DispatcherPriority.Input,new Action(delegate {
                            if (Current()==candidate.Scope &&
                                Stopwatch.GetTimestamp()-candidate.At<Stopwatch.Frequency/5) present(candidate.Key);
                        }));
                    }
                    wake.WaitOne(68);
                }
            }
            finally
            {
                if (watching)
                {
                    try { Automation.RemoveAutomationFocusChangedEventHandler(handler); }
                    catch (Exception) { }
                }
            }
        }

        private Scope Check()
        {
            Native.ForegroundEditor editor=Native.Editor();
            int epoch=Volatile.Read(ref generation);
            int[] id=null;
            if (editor.Process!=0 && editor.Process!=petProcess)
            {
                try
                {
                    if (!Native.BlockedEditor(editor)) id=VerifiedEditor(editor.Process);
                }
                catch (Exception) { }
            }
            if (id==null || !enabled || epoch!=Volatile.Read(ref generation) || !editor.Matches(Native.Editor()))
            {
                Volatile.Write(ref scope,null);
                return null;
            }
            Scope cached=Volatile.Read(ref scope);
            if (cached!=null && cached.Generation==epoch && cached.Editor.Matches(editor) && Same(cached.Element,id))
            {
                Interlocked.Exchange(ref cached.CheckedAt,Stopwatch.GetTimestamp());
                return cached;
            }
            var next=new Scope(editor,id,epoch);
            Volatile.Write(ref scope,next);
            return next;
        }

        private static int[] VerifiedEditor(uint process)
        {
            AutomationElement element=AutomationElement.FocusedElement;
            if (element==null || !Equals(element.GetCurrentPropertyValue(AutomationElement.ProcessIdProperty,true),(int)process) ||
                !Equals(element.GetCurrentPropertyValue(AutomationElement.IsPasswordProperty,true),false) ||
                !Equals(element.GetCurrentPropertyValue(AutomationElement.IsEnabledProperty,true),true) ||
                !Equals(element.GetCurrentPropertyValue(AutomationElement.HasKeyboardFocusProperty,true),true)) return null;
            object kind=element.GetCurrentPropertyValue(AutomationElement.ControlTypeProperty,true);
            if (!Equals(kind,ControlType.Edit) && !Equals(kind,ControlType.Document)) return null;
            object pattern;
            if (element.TryGetCurrentPattern(ValuePattern.Pattern,out pattern))
                return ((ValuePattern)pattern).Current.IsReadOnly ? null : element.GetRuntimeId();
            if (element.TryGetCurrentPattern(TextPattern.Pattern,out pattern) &&
                Equals(((TextPattern)pattern).DocumentRange.GetAttributeValue(TextPattern.IsReadOnlyAttribute),false))
                return element.GetRuntimeId();
            return null;
        }

        private static bool Same(int[] a,int[] b)
        {
            if (a.Length!=b.Length) return false;
            for (int i=0;i<a.Length;i++) if (a[i]!=b[i]) return false;
            return true;
        }

        public void Dispose()
        {
            enabled=false;
            stopped=true;
            Invalidate();
            wake.Set();
            if (worker.Join(140)) wake.Dispose();
        }
    }
}
