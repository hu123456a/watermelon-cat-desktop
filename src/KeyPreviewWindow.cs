using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace WatermelonCat
{
    internal sealed class KeyPreviewWindow : Window
    {
        internal const double HoldSeconds = 1.35;
        private readonly Border pad;
        private readonly Button enable;
        private readonly TextBlock current;
        private readonly Action<string> onKey;
        private readonly Action onClear;
        private readonly DispatcherTimer expiry;
        private HwndSource source;
        private bool armed;

        public bool Listening
        {
            get { return armed && IsActive && pad.IsKeyboardFocused && source!=null && !source.IsDisposed &&
                         source.Handle==Native.GetForegroundWindow(); }
        }

        public string Displayed { get; private set; }
        internal Point EnablePoint { get { return enable.PointToScreen(new Point(enable.ActualWidth*.5,enable.ActualHeight*.5)); } }

        public KeyPreviewWindow(Window owner, Action<string> onKey, Action onClear)
        {
            this.onKey=onKey;
            this.onClear=onClear;
            Owner=owner;
            Title="西瓜猫 · 按键预览";
            Topmost=true;
            ShowInTaskbar=false;
            WindowStartupLocation=WindowStartupLocation.CenterScreen;
            SizeToContent=SizeToContent.Height;
            ResizeMode=ResizeMode.NoResize;
            Width=382;
            Background=PetSurface.Paint(246,250,241);

            var stack=new StackPanel { Margin=new Thickness(23) };
            stack.Children.Add(new TextBlock { Text="按键预览", FontSize=22,FontWeight=FontWeights.SemiBold,
                                               Foreground=PetSurface.Paint(28,57,43) });
            stack.Children.Add(new TextBlock { Text="启用后，在下面的按键区试一下 H、A 或空格。键名会同时出现在西瓜猫旁边。",
                TextWrapping=TextWrapping.Wrap,FontSize=14,Margin=new Thickness(0,10,0,14) });
            enable=new Button { Content="启用按键预览",Height=33,FontSize=14 };
            stack.Children.Add(enable);
            current=new TextBlock { Text="等待启用",FontSize=19,FontWeight=FontWeights.SemiBold,
                Foreground=PetSurface.Paint(33,62,43), TextAlignment=TextAlignment.Center,
                HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center };
            pad=new Border { Focusable=true,Height=68,Margin=new Thickness(0,12,0,0),Child=current,
                CornerRadius=new CornerRadius(7),BorderThickness=new Thickness(1.5),
                BorderBrush=PetSurface.Paint(181,200,169),Background=PetSurface.Paint(232,243,219) };
            InputMethod.SetIsInputMethodEnabled(pad,false);
            InputMethod.SetIsInputMethodSuspended(pad,true);
            System.Windows.Automation.AutomationProperties.SetName(pad,"按键区");
            stack.Children.Add(pad);
            Content=stack;

            expiry=new DispatcherTimer(DispatcherPriority.Input) { Interval=TimeSpan.FromSeconds(HoldSeconds) };
            expiry.Tick+=delegate { Clear(); };
            enable.Click+=delegate {
                armed=true;
                enable.Content="预览已启用";
                enable.IsTabStop=false;
                FocusPad();
            };
            pad.PreviewMouseLeftButtonDown+=delegate { if (armed) FocusPad(); };
            pad.GotKeyboardFocus+=delegate { if (Displayed==null) SetPrompt(); };
            pad.LostKeyboardFocus+=delegate { Clear(); };
            Deactivated+=delegate { Clear(); };
            Activated+=delegate { if (armed) FocusPad(); };
            SourceInitialized+=delegate {
                source=(HwndSource)PresentationSource.FromVisual(this);
                source.AddHook(WindowMessage);
            };
            Closed+=delegate {
                if (source!=null && !source.IsDisposed) source.RemoveHook(WindowMessage);
                Clear();
            };
            PreviewKeyDown+=ManagedKey;
        }

        private void FocusPad()
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Input,new Action(delegate {
                if (!IsActive || !armed) return;
                Keyboard.Focus(pad);
                if (Displayed==null) SetPrompt();
            }));
        }

        private void SetPrompt()
        {
            current.Text=!armed ? "等待启用" : Listening ? "按一个键" : "点击这里继续预览";
        }

        private void Clear()
        {
            expiry.Stop();
            Displayed=null;
            SetPrompt();
            onClear();
        }

        private static bool PlainKey()
        {
            return (Keyboard.Modifiers & ~ModifierKeys.Shift)==ModifierKeys.None;
        }

        private IntPtr WindowMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            const int KeyDown=0x0100;
            // Only accept the foreground preview pad's own keyboard message;
            // the global Raw Input source never supplies a key name.
            if (message!=KeyDown || !Listening || !PlainKey()) return IntPtr.Zero;
            string label=PetWindow.Label(KeyInterop.KeyFromVirtualKey(wParam.ToInt32()));
            if (label==null) return IntPtr.Zero;
            handled=true;
            if ((lParam.ToInt64() & (1L<<30))==0) Display(label);
            return IntPtr.Zero;
        }

        private void ManagedKey(object sender, KeyEventArgs args)
        {
            if (args.Key==Key.Escape) { args.Handled=true; Close(); return; }
            if (!Listening || args.IsRepeat || !PlainKey()) return;
            Key key=args.Key==Key.ImeProcessed ? args.ImeProcessedKey : args.Key;
            string label=PetWindow.Label(key);
            if (label==null) return;
            Display(label);
            args.Handled=true;
        }

        private void Display(string label)
        {
            Displayed=label;
            current.Text=label;
            onKey(label);
            expiry.Stop();
            expiry.Start();
        }
    }
}
