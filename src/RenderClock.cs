using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Threading;
using Microsoft.Win32.SafeHandles;

namespace WatermelonCat
{
    // At 60 Hz request a new frame on a steady schedule independent of WPF's
    // composition callback cadence. Display-sync mode uses that callback directly.
    internal sealed class RenderClock : IDisposable
    {
        private readonly ManualResetEvent stop = new ManualResetEvent(false);
        private readonly Dispatcher dispatcher;
        private readonly Action draw;
        private readonly Thread thread;
        private int pending;
        private volatile bool disposed;

        public RenderClock(Dispatcher dispatcher, Action draw)
        {
            this.dispatcher = dispatcher;
            this.draw = draw;
            thread = new Thread(Loop) { IsBackground = true, Name = "Watermelon Cat frame clock" };
            thread.Start();
        }

        [DllImport("kernel32.dll", CharSet=CharSet.Unicode)]
        private static extern IntPtr CreateWaitableTimerEx(IntPtr attributes, string name, uint flags, uint access);
        [DllImport("kernel32.dll")]
        private static extern bool SetWaitableTimer(IntPtr timer, ref long due, int period, IntPtr callback, IntPtr callbackArg, bool resume);

        private void Loop()
        {
            const double frame = 1.0/60;
            var stopwatch = Stopwatch.StartNew();
            double next = frame;
            using (var signal = new AutoResetEvent(false))
            {
                IntPtr handle = CreateWaitableTimerEx(IntPtr.Zero, null, 2, 0x001F0003);
                if (handle != IntPtr.Zero) signal.SafeWaitHandle = new SafeWaitHandle(handle, true);
                var waits = new WaitHandle[] { stop, signal };
                while (!disposed)
                {
                    double delay = Math.Max(0, next-stopwatch.Elapsed.TotalSeconds);
                    long due = -Math.Max(1, (long)(delay*10000000));
                    if (handle != IntPtr.Zero && SetWaitableTimer(handle, ref due, 0, IntPtr.Zero, IntPtr.Zero, false))
                    {
                        if (WaitHandle.WaitAny(waits) == 0) break;
                    }
                    else if (stop.WaitOne((int)Math.Max(1, Math.Round(delay*1000)))) break;
                    RequestFrame();
                    next = Math.Max(next+frame, stopwatch.Elapsed.TotalSeconds+frame*.65);
                }
            }
        }

        public void RequestFrame()
        {
            if (disposed || Interlocked.CompareExchange(ref pending, 1, 0) != 0) return;
            dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate {
                try { if (!disposed) draw(); }
                finally { Interlocked.Exchange(ref pending, 0); }
            }));
        }

        public void Dispose()
        {
            disposed = true;
            stop.Set();
            thread.Join();
            stop.Dispose();
        }
    }
}
