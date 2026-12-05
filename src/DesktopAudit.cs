using System;
using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Threading;
using System.Windows.Threading;

namespace WatermelonCat
{
    // A neutral staging window for observing the real layered pet HWND and
    // exercising normal Windows mouse and keyboard message delivery.
    internal sealed class DesktopAudit
    {
        private readonly string directory;
        private Window host;
        private TextBlock clickMeter;
        private CheckBox allowKeys;
        private int clicks;
        private double nextSample;
        private string lastAction;
        private readonly BlockingCollection<Tuple<string,string>> telemetry=new BlockingCollection<Tuple<string,string>>();
        private readonly Thread writer;
        private bool finishing;
        [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd,int option,ref int value,int size);
        public Native.Rect Bounds { get; private set; }
        public bool SafePointer { get { return host != null && host.IsActive && allowKeys.IsChecked == true; } }

        public DesktopAudit(string directory)
        {
            this.directory=directory;
            Directory.CreateDirectory(directory);
            writer=new Thread(WriteTelemetry) { IsBackground=true,Name="Desktop audit telemetry" };
            writer.Start();
        }

        public void Attach(PetWindow pet, Action<string> key)
        {
            var scene=new Grid { Background=new LinearGradientBrush(Color.FromRgb(231,238,221),Color.FromRgb(176,202,172),37) };
            var columns=new Grid { IsHitTestVisible=false };
            columns.ColumnDefinitions.Add(new ColumnDefinition());
            columns.ColumnDefinitions.Add(new ColumnDefinition());
            var right=new Border { Background=PetSurface.Paint(202,221,189,120) };
            Grid.SetColumn(right,1); columns.Children.Add(right); scene.Children.Add(columns);

            var controls=new StackPanel { Margin=new Thickness(24,18,24,0), VerticalAlignment=VerticalAlignment.Top };
            controls.Children.Add(new TextBlock { Text="西瓜猫 · Windows 桌面实测",FontSize=24,FontWeight=FontWeights.SemiBold,
                Foreground=PetSurface.Paint(34,68,51) });
            var row=new StackPanel { Orientation=Orientation.Horizontal, Margin=new Thickness(0,12,0,0) };
            allowKeys=new CheckBox { Content="允许显示测试按键",Margin=new Thickness(0,0,24,0) };
            row.Children.Add(allowKeys);
            var through=new CheckBox { Content="鼠标穿透",Margin=new Thickness(0,0,24,0) };
            through.Click+=delegate {
                pet.Preferences.Through=through.IsChecked==true;
                pet.ApplyPreferences();
            };
            row.Children.Add(through);
            clickMeter=new TextBlock { Text="背景点击 0",Foreground=PetSurface.Paint(54,85,60) };
            row.Children.Add(clickMeter); controls.Children.Add(row); scene.Children.Add(controls);

            host=new Window { Title="西瓜猫 · Windows 桌面实测", Width=760,Height=606,
                              WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,
                              WindowStartupLocation=WindowStartupLocation.CenterScreen,Content=scene,ShowInTaskbar=true,Topmost=true };
            scene.MouseLeftButtonDown+=delegate {
                clicks++;
                clickMeter.Text="背景点击 "+clicks.ToString(CultureInfo.InvariantCulture);
            };
            host.PreviewKeyDown+=delegate(object sender, KeyEventArgs args) {
                if (!SafePointer || args.IsRepeat || (Keyboard.Modifiers&~ModifierKeys.Shift)!=ModifierKeys.None) return;
                string label=PetWindow.Label(args.Key);
                if (label!=null) { key(label); args.Handled=true; }
            };
            host.Closed+=delegate { if (!finishing) { finishing=true; pet.Close(); } };
            IntPtr overlay=new WindowInteropHelper(pet).Handle;
            host.Activated+=delegate {
                host.Dispatcher.BeginInvoke(DispatcherPriority.Input,new Action(delegate { Native.RaiseOverlay(overlay); }));
            };
            host.Show(); host.Activate(); host.UpdateLayout();
            host.Topmost=false;
            IntPtr hwnd=new WindowInteropHelper(host).Handle;
            int corners=1;
            DwmSetWindowAttribute(hwnd,33,ref corners,sizeof(int));
            Native.Rect area;
            Native.GetWindowRect(hwnd,out area);
            Bounds=area;
            Point enable=allowKeys.PointToScreen(new Point(6,7));
            Point pass=through.PointToScreen(new Point(6,7));
            File.WriteAllText(Path.Combine(directory,"layout.tsv"),String.Format(CultureInfo.InvariantCulture,
                "{0}\t{1}\t{2}\t{3}\t{4}\t{5:0}\t{6:0}\t{7:0}\t{8:0}",
                hwnd.ToInt64(),area.Left,area.Top,area.Width,area.Height,enable.X,enable.Y,pass.X,pass.Y));
        }

        public void Observe(IntPtr petHwnd,double now, Behavior state, bool dragging,bool through, double gaze, double head)
        {
            if (now < nextSample) return;
            nextSample=now+.10;
            Native.Rect petRect;
            Native.GetWindowRect(petHwnd,out petRect);
            string sample=String.Format(CultureInfo.InvariantCulture,"{0:0.000}\t{1}\t{2}\t{3}\t{4}\t{5}\t{6}\t{7}\t{8}\t{9:0.00}\t{10:0.00}\t{11:0.00}\t{12:0.00}\t{13:0.00}\t{14:0.00}",
                now,state.Action,petRect.Left,petRect.Top,petRect.Width,petRect.Height,dragging?1:0,through?1:0,
                clicks,state.Board,state.Drool,gaze,head,state.Rub,state.Jump);
            string action=null;
            if (lastAction!=state.Action)
            {
                action=now.ToString("F3",CultureInfo.InvariantCulture)+"\t"+state.Action+"\n";
                lastAction=state.Action;
            }
            telemetry.Add(Tuple.Create(sample,action));
        }

        private void WriteTelemetry()
        {
            string path=Path.Combine(directory,"state.tsv");
            foreach (var row in telemetry.GetConsumingEnumerable())
            {
                try
                {
                    File.WriteAllText(path+".tmp",row.Item1);
                    if (File.Exists(path)) File.Replace(path+".tmp",path,null);
                    else File.Move(path+".tmp",path);
                    if (row.Item2!=null) File.AppendAllText(Path.Combine(directory,"actions.tsv"),row.Item2);
                }
                catch (IOException) { }
            }
        }

        public void Finish(string report)
        {
            telemetry.CompleteAdding();
            writer.Join();
            File.WriteAllText(Path.Combine(directory,"application.txt"),report);
            if (!finishing && host!=null && host.IsVisible) { finishing=true; host.Close(); }
        }
    }
}
