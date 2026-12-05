using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Interop;

namespace WatermelonCat
{
    internal static class Native
    {
        [StructLayout(LayoutKind.Sequential)]
        internal struct Point
        {
            public int X, Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct Rect
        {
            public int Left, Top, Right, Bottom;
            public int Width { get { return Right-Left; } }
            public int Height { get { return Bottom-Top; } }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MonitorInfo
        {
            public int Size;
            public Rect Monitor, Work;
            public uint Flags;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct LastInput
        {
            public int Size;
            public uint Timestamp;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct RawDevice
        {
            public ushort Page, Usage;
            public uint Flags;
            public IntPtr Window;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct GuiThreadInfo
        {
            public int Size;
            public uint Flags;
            public IntPtr Active, Focus, Capture, MenuOwner, MoveSize, Caret;
            public Rect CaretRect;
        }

        internal struct ForegroundEditor
        {
            public IntPtr Window, Focus;
            public uint Process;
            public bool Matches(ForegroundEditor other) {
                return Window==other.Window && Focus==other.Focus && Process==other.Process;
            }
        }

        [DllImport("user32.dll")] internal static extern bool GetCursorPos(out Point point);
        [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint process);
        [DllImport("user32.dll")] private static extern bool GetGUIThreadInfo(uint thread,ref GuiThreadInfo info);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd,StringBuilder name,int size);
        [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] private static extern IntPtr SendMessageTimeout(
            IntPtr hwnd,uint message,IntPtr wParam,IntPtr lParam,uint flags,uint timeout,out IntPtr result);
        [DllImport("user32.dll")] internal static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);
        [DllImport("user32.dll")] internal static extern IntPtr WindowFromPoint(Point point);
        [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(Point point, uint flags);
        [DllImport("user32.dll", CharSet=CharSet.Auto)] private static extern bool GetMonitorInfo(IntPtr handle, ref MonitorInfo info);
        [DllImport("user32.dll")] private static extern bool GetLastInputInfo(ref LastInput info);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll", EntryPoint="GetWindowLongPtrW")] private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);
        [DllImport("user32.dll", EntryPoint="SetWindowLongPtrW")] private static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);
        [DllImport("user32.dll", SetLastError=true)]
        internal static extern bool RegisterRawInputDevices(RawDevice[] devices, uint count, uint size);
        [DllImport("user32.dll")]
        internal static extern uint GetRawInputData(IntPtr input, uint command, IntPtr buffer, ref uint bytes, uint headerSize);
        [DllImport("user32.dll")]
        internal static extern uint GetRegisteredRawInputDevices([Out] RawDevice[] devices, ref uint count, uint size);

        public static Rect WorkArea(Point point)
        {
            var info = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };
            if (!GetMonitorInfo(MonitorFromPoint(point, 2), ref info))
                throw new System.ComponentModel.Win32Exception();
            return info.Work;
        }

        public static double IdleSeconds()
        {
            var info = new LastInput { Size = 8 };
            return GetLastInputInfo(ref info) ? unchecked((uint)Environment.TickCount-info.Timestamp)/1000.0 : 0;
        }

        internal static ForegroundEditor Editor()
        {
            IntPtr window=GetForegroundWindow();
            uint process=0;
            uint thread=window==IntPtr.Zero ? 0 : GetWindowThreadProcessId(window,out process);
            if (thread==0) return default(ForegroundEditor);
            var info=new GuiThreadInfo { Size=Marshal.SizeOf(typeof(GuiThreadInfo)) };
            if (!GetGUIThreadInfo(thread,ref info) || info.Active!=window ||
                info.Focus==IntPtr.Zero || (info.Flags&0x1e)!=0) return default(ForegroundEditor);
            return new ForegroundEditor { Window=window,Focus=info.Focus,Process=process };
        }

        internal static bool BlockedEditor(ForegroundEditor editor)
        {
            string top=ClassName(editor.Window);
            if (top=="ConsoleWindowClass" || top=="CASCADIA_HOSTING_WINDOW_CLASS" ||
                top=="VirtualConsoleClass" || top=="PuTTY") return true;
            string control=ClassName(editor.Focus);
            if (control.Equals("Edit",StringComparison.OrdinalIgnoreCase) ||
                control.StartsWith("RichEdit",StringComparison.OrdinalIgnoreCase))
            {
                if ((GetWindowLongPtr(editor.Focus,-16).ToInt64() & 0x820) != 0) return true;
                IntPtr passwordMask;
                if (SendMessageTimeout(editor.Focus,0x00d2,IntPtr.Zero,IntPtr.Zero,2,30,out passwordMask)==IntPtr.Zero ||
                    passwordMask!=IntPtr.Zero) return true;
            }
            return false;
        }

        private static string ClassName(IntPtr hwnd)
        {
            var name=new StringBuilder(128);
            GetClassName(hwnd,name,name.Capacity);
            return name.ToString();
        }

        internal static bool ShortcutDown()
        {
            return GetAsyncKeyState(0x11)<0 || GetAsyncKeyState(0x12)<0 ||
                   GetAsyncKeyState(0x5b)<0 || GetAsyncKeyState(0x5c)<0;
        }

        public static void Move(IntPtr hwnd, int x, int y) { SetWindowPos(hwnd, IntPtr.Zero, x, y, 0, 0, 0x15); }
        public static void RaiseOverlay(IntPtr hwnd) { SetWindowPos(hwnd, new IntPtr(-1), 0, 0, 0, 0, 0x13); }

        public static void MarkToolWindow(IntPtr hwnd)
        {
            long style = GetWindowLongPtr(hwnd, -20).ToInt64();
            SetWindowLongPtr(hwnd, -20, new IntPtr((style | 0x80) & ~0x40000));
        }

        public static void SetClickThrough(IntPtr hwnd, bool enabled)
        {
            long style = GetWindowLongPtr(hwnd, -20).ToInt64();
            long changed = enabled ? style | 0x20 : style & ~0x20;
            if (changed != style) SetWindowLongPtr(hwnd, -20, new IntPtr(changed));
        }
    }

    internal sealed class KeyboardPulse : IDisposable
    {
        private const uint Sink = 0x100, Remove = 1, ReadInput = 0x10000003;
        private readonly uint headerSize = (uint)(8+IntPtr.Size*2);
        private readonly HwndSource source;
        private readonly Action<int> onPulse;
        private readonly Func<bool> canReadKey;
        public bool Enabled { get; private set; }

        public KeyboardPulse(HwndSource source, Action<int> onPulse,Func<bool> canReadKey)
        {
            this.source = source;
            this.onPulse = onPulse;
            this.canReadKey=canReadKey;
            source.AddHook(HandleInput);
        }

        public bool SetEnabled(bool enable)
        {
            var device = new Native.RawDevice {
                Page = 1, Usage = 6, Flags = enable ? Sink : Remove,
                Window = enable ? source.Handle : IntPtr.Zero
            };
            if (!Native.RegisterRawInputDevices(new[] { device }, 1, (uint)Marshal.SizeOf(typeof(Native.RawDevice))))
                return false;
            Enabled = enable;
            return true;
        }

        public bool Registered()
        {
            uint count = 0, size = (uint)Marshal.SizeOf(typeof(Native.RawDevice));
            if (Native.GetRegisteredRawInputDevices(null, ref count, size) == uint.MaxValue || count == 0) return false;
            var devices = new Native.RawDevice[count];
            if (Native.GetRegisteredRawInputDevices(devices, ref count, size) == uint.MaxValue) return false;
            foreach (Native.RawDevice device in devices)
                if (device.Page == 1 && device.Usage == 6 && device.Window == source.Handle) return true;
            return false;
        }

        private unsafe IntPtr HandleInput(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (message != 0xff || !Enabled) return IntPtr.Zero;
            uint size = 64;
            byte* buffer = stackalloc byte[64];
            uint read = Native.GetRawInputData(lParam, ReadInput, (IntPtr)buffer, ref size, headerSize);
            if (read <= 64 && read >= headerSize+16 && *(uint*)buffer == 1 &&
                (buffer[headerSize+2] & 1) == 0)
            {
                int key=0;
                if (canReadKey() && !Native.ShortcutDown())
                {
                    int candidate=*(ushort*)(buffer+headerSize+6);
                    if (candidate>=0x41 && candidate<=0x5a || candidate>=0x30 && candidate<=0x39 || candidate==0x20)
                        key=candidate;
                }
                onPulse(key);
            }
            return IntPtr.Zero; // Let the default handler perform RAWINPUT cleanup.
        }

        public void Dispose()
        {
            if (Enabled) SetEnabled(false);
            if (!source.IsDisposed) source.RemoveHook(HandleInput);
        }
    }
}
