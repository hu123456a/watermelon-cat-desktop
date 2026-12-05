using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Media;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace WatermelonCat
{
    internal sealed class PetSurface : FrameworkElement
    {
        private readonly DrawingVisual visual = new DrawingVisual();
        public readonly TypingGlyphs FloatingKeys = new TypingGlyphs();
        public int FloatingVisible { get; private set; }
        private static readonly Typeface LabelFont = new Typeface("Microsoft YaHei UI");
        private static readonly Brush Ink = Paint(44, 56, 37), Badge = Paint(246, 241, 218);
        private static readonly Brush White = Paint(247, 252, 246);
        private static readonly Pen ArrowEdge = new Pen(Paint(66, 81, 49, 150), .85);
        private static readonly Pen Red = new Pen(Paint(215, 45, 42), 3.0);
        private static readonly Pen RedLight = new Pen(White, 4.7);
        private static readonly Brush Water = Paint(147, 219, 239);
        private static readonly IDictionary<string, Drawing> KeyBadges;
        private static readonly Geometry PointerShape;
        public ImageSource BoardSprite { private get; set; }
        private static readonly Rect CanvasRect=new Rect(0,0,ArtFrame.Size,ArtFrame.Size);

        static PetSurface()
        {
            KeyBadges=PrepareBadges();
            PointerShape=Path(new[] {new Point(0,0),new Point(0,17),new Point(4,13),new Point(7,19),
                                     new Point(10,17.5),new Point(7,11.5),new Point(12.5,11.5)},true);
            PointerShape.Freeze();
            ArrowEdge.Freeze();
            Red.Freeze();
            RedLight.Freeze();
        }

        public PetSurface()
        {
            AddVisualChild(visual);
            Cursor = Cursors.Arrow;
        }

        protected override int VisualChildrenCount { get { return 1; } }
        protected override Visual GetVisualChild(int index) { return visual; }

        public string Render(ImageSource pet, double jump, bool mirror, Rect clip, string key, double keyAge,
                           double fury, double drool, double time, Rig rig, double headX, double breath,
                           bool pointer, double board, double boardShake,double gaze)
        {
            using (DrawingContext draw = visual.RenderOpen())
            {
                draw.PushClip(new RectangleGeometry(clip));
                if (jump > .1)
                    draw.DrawEllipse(Paint(37, 42, 36, (byte)(55-jump*1.6)), null, new Point(170, 315), 56-jump*.6, 5);
                if (mirror) draw.PushTransform(new ScaleTransform(-1, 1, 172, 172));
                draw.DrawImage(pet, new Rect(0, -jump, ArtFrame.Size, ArtFrame.Size));
                if (mirror) draw.Pop();
                if (board > .004) DrawBoard(draw,board,boardShake);
                FloatingVisible=FloatingKeys.Draw(draw,time,board,boardShake);
                if (drool > .02) DrawDrool(draw, drool, time, breath);
                if (rig.Lying > .8) DrawSleepBubble(draw,time,breath);
                // Typing poses already carry the illustrated marks on the hat.
                if (fury > .05 && rig.Keyboard < .3) DrawFury(draw, fury, time, rig, headX);
                string shown=pointer ? DrawPointer(draw,key,keyAge,gaze) : null;
                draw.Pop();
                return shown;
            }
        }

        private void DrawBoard(DrawingContext draw,double placement,double shake)
        {
            double lift=1-placement;
            draw.PushClip(new RectangleGeometry(new Rect(0,0,344,314)));
            draw.PushTransform(new TranslateTransform(lift*22+shake*.85,lift*51+Math.Abs(shake)*.72));
            draw.PushTransform(new RotateTransform(lift*9+shake*.32,170,282));
            draw.DrawImage(BoardSprite,CanvasRect);
            draw.Pop();draw.Pop();draw.Pop();
        }

        private static void DrawSleepBubble(DrawingContext draw,double time,double breath)
        {
            double phase=(time+.67)%7.2;
            if (phase > 2.35) return;
            double s=Math.Sin(Math.PI*phase/2.35);
            draw.PushOpacity(Math.Pow(s,1.4)*.52);
            double x=123+phase*3.4, y=259-phase*17-breath*.5;
            draw.DrawEllipse(null,ArrowEdge,new Point(x,y),3.4+phase*2,3.1+phase*1.6);
            draw.DrawEllipse(White,null,new Point(x-1.4,y-1.4),.85,.85);
            draw.Pop();
        }

        private string DrawPointer(DrawingContext draw, string key, double age, double gaze)
        {
            bool typing=key != null && age < KeyPreviewWindow.HoldSeconds;
            double scale=typing ? 1+.18*Math.Exp(-age*15)*Math.Sin(age*27) : 1;
            double x=(key=="Space" || key=="Enter" ? 249 : 257)+gaze*5;
            draw.PushTransform(new MatrixTransform(scale,0,0,scale,x,223));
            draw.DrawGeometry(Badge,ArrowEdge,PointerShape);
            Drawing text;
            string shown=null;
            if (typing && KeyBadges.TryGetValue(key,out text))
            {
                draw.PushOpacity(Math.Min(1,(KeyPreviewWindow.HoldSeconds-age)*8));
                draw.DrawDrawing(text);
                draw.Pop();
                shown=key;
            }
            draw.Pop();
            return shown;
        }

        private static IDictionary<string,Drawing> PrepareBadges()
        {
            // Build the fixed preview alphabet once. Typing never creates or retains a glyph entry.
            var badges = new Dictionary<string,Drawing>();
            foreach (char letter in "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789") badges.Add(letter.ToString(),MakeBadge(letter.ToString()));
            foreach (string key in new[] { "敲击","Space","Enter","Tab","Back","Del","←","→","↑","↓" })
                badges.Add(key,MakeBadge(key));
            return badges;
        }

        private static Drawing MakeBadge(string key)
        {
            var label = new FormattedText(key,CultureInfo.CurrentUICulture,FlowDirection.LeftToRight,LabelFont,15,Ink,1);
            Geometry letters=label.BuildGeometry(new Point(15,-1));
            var group=new DrawingGroup();
            using (DrawingContext draw=group.Open())
            {
                draw.DrawGeometry(Badge,new Pen(Badge,2.6),letters);
                draw.DrawGeometry(Ink,null,letters);
            }
            group.Freeze();
            return group;
        }

        private static void DrawFury(DrawingContext draw, double value, double time, Rig rig, double headX)
        {
            double x = rig.X+74+headX*12, y = rig.Neck-139;
            double pulse = (.73+.24*value)*(1+.10*Math.Sin(time*21));
            draw.PushTransform(new ScaleTransform(pulse, pulse, x, y));
            draw.PushOpacity(Math.Min(1, value*1.6));
            for (int branch = 0; branch < 4; branch++)
            {
                draw.PushTransform(new RotateTransform(90*branch+12, x, y));
                var stroke = Path(new[] { new Point(x-11,y-3), new Point(x-5,y-4),
                                          new Point(x-4,y-10), new Point(x-4,y-13) }, false);
                draw.DrawGeometry(null, RedLight, stroke);
                draw.DrawGeometry(null, Red, stroke);
                draw.Pop();
            }
            draw.Pop(); draw.Pop();
        }

        private static void DrawDrool(DrawingContext draw, double value, double time, double breath)
        {
            double x = 147+Math.Sin(time*2)*1.1, root = 291-breath*.16;
            double length = 4+value*(12+2*Math.Sin(time*2.8));
            var shape = new StreamGeometry();
            using (var path = shape.Open())
            {
                path.BeginFigure(new Point(147,root), true, true);
                path.BezierTo(new Point(145,root+3), new Point(x-3,root+length-3), new Point(x-3,root+length), true, false);
                path.BezierTo(new Point(x-3,root+length+5), new Point(x+5,root+length+5), new Point(x+4,root+length), true, false);
                path.BezierTo(new Point(x+3,root+length-4), new Point(148,root+6), new Point(147,root), true, false);
            }
            draw.PushOpacity(value*.76);
            draw.DrawGeometry(Water, null, shape);
            draw.DrawEllipse(White, null, new Point(x-1,root+length+1), .9, 2.2);
            draw.DrawEllipse(Water, null, new Point(149,315), 9*value, 2*value);
            draw.Pop();
        }

        private static StreamGeometry Path(Point[] points, bool closed)
        {
            var geometry = new StreamGeometry();
            using (var context = geometry.Open())
            {
                context.BeginFigure(points[0], closed, closed);
                for (int i = 1; i < points.Length; i++) context.LineTo(points[i], true, false);
            }
            return geometry;
        }

        public static SolidColorBrush Paint(byte red, byte green, byte blue, byte alpha = 255)
        {
            var color = new SolidColorBrush(Color.FromArgb(alpha, red, green, blue));
            color.Freeze();
            return color;
        }
    }

    internal sealed class PetWindow : Window
    {
        private readonly Behavior pet;
        private readonly PetSurface surface = new PetSurface();
        private readonly Mesh mesh = new Mesh();
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private readonly string smokePath;
        private readonly string settingsShot;
        private readonly KeyPreviewProbe previewProbe;
        private readonly bool openPreview;
        private readonly bool floatingStartup;
        private readonly TypingEffectsAudit floatingAudit;
        private readonly CaptureRun capture;
        private readonly DesktopAudit audit;
        private readonly ImageSource portrait;
        private readonly PresentationStats stats = new PresentationStats();
        private readonly PresentationStats danceStats = new PresentationStats();
        private IntPtr handle;
        private KeyboardPulse keyboard;
        private DesktopTypingPermission desktopTyping;
        private DesktopTypingPermission.Scope glyphScope;
        private bool floatingEnabled;
        private RenderClock renderClock;
        private Forms.NotifyIcon tray;
        private KeyPreviewWindow preview;
        private double stride, landAt=-10, twitchAt=5, twitchStart=-10;
        private SettingsWindow settings;
        private DispatcherTimer saveSettings;
        private DispatcherTimer inputProbe;
        private bool preferencesDirty;
        private int probeSequence;
        private double probeKey = -1, probePointer = -1, probeEyeAtInput;
        private Point probeTarget;
        private Native.Rect work;
        private Native.Point pressAt, lastPointer;
        private Native.Rect dragOrigin;
        private ArtFrame lastArt;
        private Rect clip = new Rect(0, 0, ArtFrame.Size, ArtFrame.Size);
        private Point lastRub;
        private double x, y, lastRender, eyeX, eyeY, headX, headY, vx, vy;
        private double cap, capVelocity, stem, stemVelocity, dragged, rubTravel, lastRubAt;
        private double breathingPhase;
        private double simulationDebt;
        private double lastPointerActivity;
        private double keyTime = -10, nextBlink = 4.8, blinkStart = -10, nextEar = 5.3, earStart = -10;
        private int lastRubDirection, reversals;
        private string keyLabel, lastAction;
        private bool mouseDown, dragging, headPress, displaySync, sound, closing, renderStarted;
        private bool rawInputOptInPassed;
        private bool opaqueHit, transparentPass, testFullThrough, fullThroughVerified;
        private readonly Random random = new Random();
        private readonly PetSounds sounds = new PetSounds();
        internal PetPreferences Preferences { get; private set; }
        internal bool KeyboardEnabled { get { return keyboard != null && keyboard.Enabled; } }
        internal bool FloatingEnabled { get { return floatingEnabled; } }
        private double PetScale { get { return Preferences.Size/100.0; } }

        public PetWindow(Artwork art, string smokePath, string capturePath, bool displaySync, string settingsShot = null,
                         string desktopAudit = null,string previewTest = null,bool openPreview = false,
                         bool floatingStartup=false,string floatingAuditPath=null)
        {
            this.smokePath = smokePath;
            this.openPreview=openPreview;
            this.floatingStartup=floatingStartup;
            if (floatingAuditPath!=null) floatingAudit=new TypingEffectsAudit(floatingAuditPath);
            this.settingsShot = settingsShot;
            if (desktopAudit!=null) audit=new DesktopAudit(desktopAudit);
            if (previewTest!=null) previewProbe=new KeyPreviewProbe(previewTest);
            Preferences = smokePath == null && capturePath == null && settingsShot == null && audit == null &&
                          previewProbe==null && floatingAudit==null ? PetPreferences.Read() :
                          new PetPreferences { Sync=displaySync };
            this.displaySync = Preferences.Sync;
            sound = Preferences.Sound;
            pet = new Behavior(art,audit == null ? 1 : .11);
            portrait = art.Frame("blink2").Preview();
            surface.BoardSprite=art.Keyboard;
            if (capturePath != null) capture = new CaptureRun(capturePath);
            Width = Height = ArtFrame.Size*PetScale;
            surface.Width = surface.Height = ArtFrame.Size;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = Preferences.Top;
            Title = "西瓜猫";
            Content = new Viewbox { Child=surface, Stretch=Stretch.Uniform };
            Native.GetCursorPos(out lastPointer);
            work = Native.WorkArea(lastPointer);
            Left = work.Right+4;
            Top = work.Bottom-Height;
            SourceInitialized += Init;
            Loaded += Begin;
            Closed += Stop;
            surface.MouseLeftButtonDown += Press;
            surface.MouseLeftButtonUp += Release;
            surface.LostMouseCapture += delegate { if (mouseDown) EndDrag(); };
            surface.ContextMenuOpening += delegate { surface.ContextMenu = BuildMenu(); };
            surface.ContextMenu = BuildMenu();
        }

        private void Init(object sender, EventArgs args)
        {
            var source = (HwndSource)PresentationSource.FromVisual(this);
            handle = source.Handle;
            Native.MarkToolWindow(handle);
            Native.SetClickThrough(handle, Preferences.Through);
            source.AddHook(WindowMessage);
            keyboard = new KeyboardPulse(source,OnGlobalKey,
                delegate { return floatingEnabled && desktopTyping!=null && desktopTyping.Current()!=null; });
        }

        private IntPtr WindowMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (message == 0x21)
            {
                handled = true;
                return new IntPtr(3); // MA_NOACTIVATE
            }
            return IntPtr.Zero;
        }

        private void Begin(object sender, RoutedEventArgs args)
        {
            if (renderStarted) return;
            renderStarted = true;
            if (audit!=null) { audit.Attach(this,KeyPulse); work=audit.Bounds; Native.RaiseOverlay(handle); }
            Native.Rect current; Native.GetWindowRect(handle, out current);
            x=work.Right+2;
            stride=(377*VisualTreeHelper.GetDpi(this).DpiScaleX*PetScale)/5;
            y=work.Bottom-current.Height+14*VisualTreeHelper.GetDpi(this).DpiScaleY*PetScale;
            Reposition();
            if (smokePath == null && capture == null && settingsShot == null && audit == null &&
                previewProbe==null && floatingAudit==null) CreateTray();
            if (smokePath != null)
                rawInputOptInPassed = !keyboard.Enabled && !keyboard.Registered() &&
                                      keyboard.SetEnabled(true) && keyboard.Registered() &&
                                      keyboard.SetEnabled(false) && !keyboard.Registered();
            lastRender = clock.Elapsed.TotalSeconds;
            SetRenderMode();
            if (floatingStartup || floatingAudit!=null) SetFloatingKeys(true);
            if (smokePath != null) BeginInputProbe();
            if (previewProbe!=null)
                Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(delegate {
                    ShowPreview();
                    previewProbe.Attach(preview);
                }));
            else if (openPreview) Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(ShowPreview));
            if (settingsShot != null)
                Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(delegate {
                    ShowSettings();
                    Verification.CheckSettings(settings, this, settingsShot);
                    Close();
                }));
        }

        private void Stop(object sender, EventArgs args)
        {
            CompositionTarget.Rendering -= Tick;
            if (renderClock != null) renderClock.Dispose();
            if (keyboard != null) keyboard.Dispose();
            if (desktopTyping!=null) desktopTyping.Dispose();
            if (tray != null) tray.Dispose();
            sounds.Dispose();
            if (saveSettings != null) saveSettings.Stop();
            if (inputProbe != null) inputProbe.Stop();
            if (preferencesDirty) Preferences.Save();
            if (settings != null) settings.Close();
            if (audit != null) audit.Finish(stats.Summary()+"Busy bitmap submissions skipped: "+mesh.SkippedUpdates+"\n"+
                (danceStats.HasSamples ? "\nDance\n"+danceStats.Summary() : ""));
        }

        private void BeginInputProbe()
        {
            inputProbe = new DispatcherTimer(DispatcherPriority.Input) { Interval=TimeSpan.FromMilliseconds(145) };
            inputProbe.Tick += delegate {
                double now=clock.Elapsed.TotalSeconds;
                if (now < 4.0 || now > 8.1) return;
                probeSequence++;
                probeEyeAtInput=eyeX;
                probeTarget=new Point(probeSequence%2 == 1 ? 465 : -125,144);
                probePointer=now;
                probeKey=now;
                KeyPulse("敲击");
            };
            inputProbe.Start();
        }

        private void SetRenderMode()
        {
            CompositionTarget.Rendering -= Tick;
            if (renderClock != null) { renderClock.Dispose(); renderClock = null; }
            if (displaySync) CompositionTarget.Rendering += Tick;
            else renderClock = new RenderClock(Dispatcher, delegate { Tick(this, EventArgs.Empty); });
        }

        private ContextMenu BuildMenu()
        {
            var menu = new ContextMenu();
            Add(menu, "桌面设置…", ShowSettings);
            Add(menu, "全局键盘联动", delegate { SetKeyboard(!KeyboardEnabled); }, KeyboardEnabled);
            Add(menu, "键盘飘字", delegate { SetFloatingKeys(!floatingEnabled); }, floatingEnabled);
            Add(menu, "按键预览", ShowPreview);
            Add(menu, "伸个懒腰", pet.RequestStretch);
            Add(menu, "跳舞", delegate { Express("dance"); });
            Add(menu, "重置位置", ResetPosition);
            menu.Items.Add(new Separator());
            Add(menu, "退出西瓜猫", pet.RequestExit);
            return menu;
        }

        private static void Add(ContextMenu menu, string caption, Action action, bool? selected = null)
        {
            var item = new MenuItem { Header = caption, IsCheckable = selected.HasValue, IsChecked = selected.GetValueOrDefault() };
            item.Click += delegate { action(); };
            menu.Items.Add(item);
        }

        private void CreateTray()
        {
            using (var stream = typeof(Program).Assembly.GetManifestResourceStream("WatermelonCat.Icon"))
            using (var icon = new System.Drawing.Icon(stream))
                tray = new Forms.NotifyIcon { Icon = (System.Drawing.Icon)icon.Clone(), Text = "西瓜猫", Visible = true };
            tray.MouseUp += delegate(object sender, Forms.MouseEventArgs args) {
                if (args.Button == Forms.MouseButtons.Left) { Dispatcher.BeginInvoke(new Action(ShowSettings)); return; }
                if (args.Button != Forms.MouseButtons.Right) return;
                Dispatcher.BeginInvoke(new Action(delegate {
                    var menu = BuildMenu();
                    menu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
                    menu.IsOpen = true;
                }));
            };
        }

        internal void SetKeyboard(bool enable)
        {
            if (keyboard == null || KeyboardEnabled == enable) return;
            if (!keyboard.SetEnabled(enable))
            {
                MessageBox.Show("Windows 未能切换敲击联动。", "西瓜猫", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (!enable)
            {
                SetFloatingKeys(false);
                pet.DisableKeys();
                keyLabel = null;
            }
            if (settings != null) settings.Refresh();
        }

        internal void SetFloatingKeys(bool enable)
        {
            if (enable && !KeyboardEnabled) SetKeyboard(true);
            if (enable && !KeyboardEnabled) return;
            if (floatingEnabled==enable) return;
            floatingEnabled=enable;
            if (enable && desktopTyping==null)
                desktopTyping=new DesktopTypingPermission(Dispatcher,OnApprovedKey);
            if (desktopTyping!=null) desktopTyping.SetEnabled(enable);
            surface.FloatingKeys.Clear();
            glyphScope=null;
            if (settings!=null) settings.Refresh();
        }

        private void OnApprovedKey(int key)
        {
            if (pet.ExitRequested || desktopTyping==null) return;
            var scope=desktopTyping.Current();
            if (scope==null) return;
            if (scope!=glyphScope) surface.FloatingKeys.Clear();
            glyphScope=scope;
            surface.FloatingKeys.Add(key,clock.Elapsed.TotalSeconds);
            if (floatingAudit!=null) floatingAudit.Approved++;
            if (renderClock!=null) renderClock.RequestFrame();
        }

        private void ShowSettings()
        {
            if (settings == null)
            {
                settings = new SettingsWindow(this, portrait);
                settings.Closed += delegate { settings = null; };
                settings.Show();
            }
            if (settings.WindowState == WindowState.Minimized) settings.WindowState = WindowState.Normal;
            settings.Activate();
        }

        internal void ApplyPreferences()
        {
            Topmost=Preferences.Top;
            sound=Preferences.Sound;
            if (handle != IntPtr.Zero)
            {
                if (Preferences.Through && mouseDown) EndDrag();
                Native.SetClickThrough(handle,Preferences.Through);
            }
            if (displaySync != Preferences.Sync)
            {
                displaySync=Preferences.Sync;
                if (renderStarted) SetRenderMode();
            }
            double next=ArtFrame.Size*PetScale;
            if (Math.Abs(next-Width) > .001)
            {
                var dpi=VisualTreeHelper.GetDpi(this);
                x+=(Width-next)*dpi.DpiScaleX*(170.0/ArtFrame.Size);
                y+=(Height-next)*dpi.DpiScaleY*(315.0/ArtFrame.Size);
                Width=Height=next;
                if (renderStarted && !pet.Entering) Reposition();
            }
            if (smokePath != null || settingsShot != null || capture != null || audit != null) return;
            if (saveSettings == null)
            {
                saveSettings = new DispatcherTimer(DispatcherPriority.ApplicationIdle) { Interval=TimeSpan.FromMilliseconds(280) };
                saveSettings.Tick += delegate { saveSettings.Stop(); preferencesDirty=!Preferences.Save(); };
            }
            preferencesDirty=true;
            saveSettings.Stop();
            saveSettings.Start();
        }

        internal void ResetPosition()
        {
            Native.Point pointer;
            Native.GetCursorPos(out pointer);
            work=Native.WorkArea(pointer);
            var dpi=VisualTreeHelper.GetDpi(this);
            pet.Arrived();
            x=work.Right-375*dpi.DpiScaleX*PetScale;
            y=work.Bottom-(ArtFrame.Size-14)*dpi.DpiScaleY*PetScale;
            Reposition();
        }

        internal void Express(string action)
        {
            pet.Express(action,clock.Elapsed.TotalSeconds);
            if (renderClock != null) renderClock.RequestFrame();
        }

        private void OnGlobalKey(int key)
        {
            if (preview != null && preview.IsActive) return;
            if (floatingAudit!=null) floatingAudit.Pulses++;
            KeyPulse(null);
            if (key!=0 && desktopTyping!=null) desktopTyping.Offer(key);
        }

        private void KeyPulse(string label)
        {
            if (pet.ExitRequested) return;
            if (sound && clock.Elapsed.TotalSeconds-keyTime > .058) sounds.Play("key");
            keyTime = clock.Elapsed.TotalSeconds;
            keyLabel = label;
            pet.Key(keyTime);
            if (renderClock != null) renderClock.RequestFrame();
        }

        internal void ShowPreview()
        {
            if (preview != null) { preview.Activate(); return; }
            preview = new KeyPreviewWindow(this,KeyPulse,delegate { keyLabel=null; });
            preview.Closed += delegate { preview = null; if (previewProbe!=null) Close(); };
            preview.Show();
            preview.Activate();
        }

        internal static string Label(Key key)
        {
            if (key >= Key.A && key <= Key.Z) return key.ToString();
            if (key >= Key.D0 && key <= Key.D9) return ((int)key-(int)Key.D0).ToString(CultureInfo.InvariantCulture);
            if (key >= Key.NumPad0 && key <= Key.NumPad9) return ((int)key-(int)Key.NumPad0).ToString(CultureInfo.InvariantCulture);
            switch (key)
            {
                case Key.Space: return "Space";
                case Key.Enter: return "Enter";
                case Key.Tab: return "Tab";
                case Key.Back: return "Back";
                case Key.Delete: return "Del";
                case Key.Left: return "←";
                case Key.Right: return "→";
                case Key.Up: return "↑";
                case Key.Down: return "↓";
                default: return null;
            }
        }

        private void Press(object sender, MouseButtonEventArgs args)
        {
            if (pet.Entering || pet.ExitRequested || lastArt == null) return;
            Point p = args.GetPosition(surface);
            if (!lastArt.Hit(p.X-headX*5,p.Y+pet.Jump)) return;
            Native.GetCursorPos(out pressAt);
            Native.GetWindowRect(handle, out dragOrigin);
            headPress = IsHead(p);
            mouseDown = surface.CaptureMouse();
            args.Handled = mouseDown;
        }

        private bool IsHead(Point p)
        {
            if (lastArt == null || !lastArt.Hit(p.X-headX*5, p.Y+pet.Jump)) return false;
            if (pet.Asleep) return p.X >= 72 && p.X <= 225;
            return p.Y+pet.Jump < lastArt.Rig.Neck+7;
        }

        private void Release(object sender, MouseButtonEventArgs args)
        {
            if (!mouseDown) return;
            bool tap = !dragging && (headPress || pet.Asleep);
            EndDrag();
            if (tap)
            {
                pet.Tap(clock.Elapsed.TotalSeconds);
                if (sound) sounds.Play("tap");
            }
            args.Handled = true;
        }

        private void EndDrag()
        {
            mouseDown = false;
            if (surface.IsMouseCaptured) surface.ReleaseMouseCapture();
            if (!dragging) return;
            dragging = false;
            landAt=clock.Elapsed.TotalSeconds;
            Native.GetCursorPos(out lastPointer);
            work = audit == null ? Native.WorkArea(lastPointer) : audit.Bounds;
            Native.Rect current; Native.GetWindowRect(handle, out current);
            x = Math.Max(work.Left-current.Width*.19, Math.Min(x, work.Right-current.Width*.81));
            y = Math.Max(work.Top-current.Height*.08, Math.Min(y, work.Bottom-current.Height*.925));
            Reposition();
        }

        private void FollowPointer(Native.Point pointer, Point local, double now, double dt)
        {
            if (mouseDown)
            {
                int dx=pointer.X-pressAt.X, dy=pointer.Y-pressAt.Y;
                dragging |= dx*dx+dy*dy > 25;
                if (dragging)
                {
                    x=dragOrigin.Left+dx; y=dragOrigin.Top+dy;
                    Reposition();
                }
            }
            else if (pointer.X != lastPointer.X || pointer.Y != lastPointer.Y)
            {
                if (now-lastRubAt > 1.15 || !IsHead(local))
                {
                    reversals = 0; rubTravel = 0; lastRubDirection = 0; lastRub = local;
                }
                else
                {
                    double dx = local.X-lastRub.X;
                    if (Math.Abs(dx) >= 3)
                    {
                        int direction = Math.Sign(dx);
                        if (direction != lastRubDirection)
                        {
                            if (rubTravel >= 13) reversals++;
                            rubTravel = 0;
                            lastRubDirection = direction;
                        }
                        rubTravel += Math.Abs(dx);
                        if (reversals >= 2)
                        {
                            reversals = 0;
                            pet.Pet(now);
                            if (sound) sounds.Play("pet");
                        }
                        lastRub = local;
                    }
                }
                lastRubAt = now;
            }
            lastPointer = pointer;
            double gazeDx = local.X-170, gazeDy = local.Y-156;
            double targetX = Preferences.Follow ? gazeDx/(Math.Abs(gazeDx)+95) : 0;
            double targetY = Preferences.Follow ? gazeDy/(Math.Abs(gazeDy)+125) : 0;
            if (dragging) { targetX *= .45; targetY *= .45; }
            eyeX = Soften(eyeX, targetX, dt, .012);
            eyeY = Soften(eyeY, targetY, dt, .015);
            Spring(ref headX, ref vx, targetX*.79, dt, 19, .95);
            Spring(ref headY, ref vy, targetY*.75, dt, 17, .95);
            Spring(ref cap, ref capVelocity, headX-targetX, dt, 10, .77);
            Spring(ref stem, ref stemVelocity, cap*1.8-vx*.08, dt, 10, .48);
            dragged = Soften(dragged, dragging ? 1 : 0, dt, .105);
        }

        private void Tick(object sender, EventArgs args)
        {
            double now = clock.Elapsed.TotalSeconds;
            if (now-lastRender < .002) return;
            long begin = Stopwatch.GetTimestamp();
            double dt = Math.Min(now-lastRender, .085);
            Native.Point pointer;
            Native.GetCursorPos(out pointer);
            if (pointer.X!=lastPointer.X || pointer.Y!=lastPointer.Y) lastPointerActivity=now;
            Point local = surface.PointFromScreen(new Point(pointer.X,pointer.Y));
            if (probeSequence > 0) local=probeTarget;
            double idle = Preferences.Sleep ? Math.Min(Native.IdleSeconds(),now-lastPointerActivity) : 0;
            double behaviorTime = now;
            if (capture != null)
                capture.Stimulate(now, ref behaviorTime, ref idle, ref local, KeyPulse, pet.Tap);
            FollowPointer(pointer, local, now, dt);
            const double simulationStep = 1.0/120;
            simulationDebt += dt;
            while (simulationDebt >= simulationStep)
            {
                simulationDebt -= simulationStep;
                pet.Update(behaviorTime-simulationDebt, simulationStep, idle, dragging);
            }
            MoveWalking(dt);
            if (closing) return;
            sounds.FollowDance(pet.Action == "dance");

            lastArt = pet.Frame;
            if (now >= nextBlink)
            {
                blinkStart = now;
                nextBlink = now+2.8+random.NextDouble()*4.5;
            }
            if (now >= nextEar)
            {
                earStart = now;
                nextEar = now+5+random.NextDouble()*6;
            }
            double blink = lastArt.Rig.Keyboard*Pulse(now-blinkStart, .165);
            double ear = Pulse(now-earStart, .22)*Math.Sin((now-earStart)*34);
            breathingPhase = (breathingPhase+dt*(2.42-pet.Drowsiness*.68))%(Math.PI*2);
            double breath = Math.Sin(breathingPhase)*(1.23+pet.Drowsiness*.67+.32*Math.Sin(now*.51));
            if (pet.Walking) breath+=Math.Sin(pet.WalkPhase*Math.PI*4)*1.3;
            if (now >= twitchAt)
            {
                twitchStart=now;
                twitchAt=now+3.5+random.NextDouble()*6;
            }
            double landAge=now-landAt;
            var joints=new BodyMotion {
                Lean=pet.WeightShift,Shoulder=pet.Shoulder,
                Landing=landAge<.65 ? Math.Exp(-landAge*8.8)*Math.Sin(landAge*22) : 0,
                SleepTwitch=Pulse(now-twitchStart,.26)*Math.Sin((now-twitchStart)*35),
                Lifting=pet.Board*(1-pet.Board)*3.5,
                Irritation=pet.WakeIrritation+pet.Anger*.28
            };
            double bodyNoise = pet.Anger>.65 ? Math.Sin(now*53)*(pet.Anger-.65)*2.8 : 0;
            double live=1-lastArt.Rig.RecordedMotion;
            joints.Shoulder*=live;
            joints.Landing*=live;
            joints.Irritation*=live;
            var warped = mesh.Draw(lastArt, headX, headY, eyeX, eyeY, (breath+bodyNoise)*live,
                                   dragged*live, pet.Twist, pet.Stretch, pet.LeftStrike, pet.RightStrike, blink,
                                   cap, stem, ear, Math.Sin(now*19),joints);
            if (pet.Entering || pet.Leaving)
            {
                Point left = surface.PointFromScreen(new Point(work.Left,work.Top));
                Point right = surface.PointFromScreen(new Point(work.Right,work.Bottom));
                clip = new Rect(left, right);
            }
            else clip = new Rect(0, 0, ArtFrame.Size, ArtFrame.Size);
            bool safePointer=preview!=null && preview.Listening || audit!=null && audit.SafePointer;
            if (glyphScope!=null && desktopTyping.Current()!=glyphScope)
            {
                surface.FloatingKeys.Clear();
                glyphScope=null;
            }
            string renderedKey=surface.Render(warped, pet.Jump, pet.Mirror, clip, keyLabel, now-keyTime,
                                            Preferences.Effects ? pet.Fury*live : 0, pet.Drool, now, lastArt.Rig, headX, breath,
                                            safePointer,pet.Board,pet.BoardShake,eyeX);
            if (now-keyTime > KeyPreviewWindow.HoldSeconds) keyLabel = null;
            if (previewProbe!=null && preview!=null) previewProbe.Observe(preview,renderedKey,now);
            if (floatingAudit!=null) floatingAudit.Observe(desktopTyping.Current()!=null,surface.FloatingVisible,
                !pet.Entering && pet.Anchor=="idle",pet.Board);
            if (audit!=null)
            {
                if (!safePointer) keyLabel=null;
                audit.Observe(handle,now,pet,dragging,Preferences.Through,eyeX,headX);
                double draw=(Stopwatch.GetTimestamp()-begin)/(double)Stopwatch.Frequency;
                if (now>1.4) stats.Sample(now-lastRender,draw);
                if (pet.Action=="dance" && lastAction=="dance") danceStats.Sample(now-lastRender,draw);
            }
            if (sound && pet.Action != lastAction && (pet.Action == "stomp" || pet.Action == "sleepWake" || pet.Action == "deepWake"))
                sounds.Play(pet.Action == "stomp" ? "stomp" : "wake");
            lastAction = pet.Action;
            if (smokePath != null)
            {
                double finished=clock.Elapsed.TotalSeconds;
                if (now > 2) stats.Sample(now-lastRender, (Stopwatch.GetTimestamp()-begin)/(double)Stopwatch.Frequency);
                if (probeKey >= 0 && (probeSequence%2 == 1 ? pet.LeftStrike : pet.RightStrike) > .12)
                {
                    stats.Paw(finished-probeKey);
                    probeKey=-1;
                }
                if (probePointer >= 0 && Math.Abs(eyeX-probeEyeAtInput) > .10)
                {
                    stats.Gaze(finished-probePointer);
                    probePointer=-1;
                }
                if (now > 5 && now < 7)
                {
                    Point opaque = surface.PointToScreen(new Point(170,241));
                    Point clear = surface.PointToScreen(new Point(9,9));
                    opaqueHit |= Native.WindowFromPoint(new Native.Point { X=(int)opaque.X, Y=(int)opaque.Y }) == handle;
                    transparentPass |= Native.WindowFromPoint(new Native.Point { X=(int)clear.X, Y=(int)clear.Y }) != handle;
                }
                if (now >= 7 && now < 7.5)
                {
                    if (!testFullThrough) { testFullThrough=true; Native.SetClickThrough(handle,true); }
                    else
                    {
                        Point center=surface.PointToScreen(new Point(170,219));
                        fullThroughVerified |= Native.WindowFromPoint(new Native.Point { X=(int)center.X, Y=(int)center.Y }) != handle;
                    }
                }
                else if (now >= 7.5 && testFullThrough) { testFullThrough=false; Native.SetClickThrough(handle,false); }
                if (now >= 9)
                {
                    File.WriteAllText(smokePath, stats.Summary()+stats.ResponseSummary()+
                        "Busy bitmap submissions skipped: "+mesh.SkippedUpdates+"\n"+
                        "Windows Raw Input opt-in/off registration: "+(rawInputOptInPassed ? "PASS" : "FAIL")+"\n"+
                        "Layered-window hit test and transparent pass-through: "+(opaqueHit && transparentPass ? "PASS" : "FAIL")+"\n"+
                        "Whole-pet click-through toggle: "+(fullThroughVerified ? "PASS" : "FAIL")+"\n");
                    Close();
                }
            }
            if (capture != null && capture.Save(surface, now, x-(work.Right-375*VisualTreeHelper.GetDpi(this).DpiScaleX), pet.Action))
                Close();
            lastRender = now;
        }

        private void MoveWalking(double dt)
        {
            double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
            double target = work.Right-375*scale*PetScale;
            if (pet.Entering)
            {
                if (audit!=null && clock.Elapsed.TotalSeconds<2.0) return;
                double before=x;
                double speed=Math.Min(228*scale*PetScale, Math.Sqrt(Math.Max(0,x-target)*770*scale)+23*scale);
                x=Math.Max(target,x-speed*dt);
                pet.AdvanceWalk((before-x)/Math.Max(1,stride));
                Reposition();
                if (x <= target+.01) pet.Arrived();
                else return;
            }
            if (pet.Leaving)
            {
                double step=212*scale*PetScale*dt;
                x += step;
                pet.AdvanceWalk(step/Math.Max(1,stride));
                Reposition();
                if (x >= work.Right)
                {
                    closing = true;
                    Close();
                }
            }
        }

        private void Reposition() { Native.Move(handle, (int)Math.Round(x), (int)Math.Round(y)); }

        private static double Pulse(double t, double duration)
        {
            return t < 0 || t >= duration ? 0 : Math.Pow(Math.Sin(t/duration*Math.PI), 1.7);
        }

        private static double Soften(double value, double target, double dt, double time)
        {
            return target+(value-target)*Math.Exp(-dt/time);
        }

        private static void Spring(ref double value, ref double velocity, double target, double dt, double frequency, double damping)
        {
            int steps = Math.Max(1, (int)Math.Ceiling(dt/.008));
            double step = dt/steps;
            for (int i=0; i<steps; i++)
            {
                velocity += ((target-value)*frequency*frequency-2*damping*frequency*velocity)*step;
                value += velocity*step;
            }
        }
    }

    internal sealed class PetSounds : IDisposable
    {
        private readonly System.Collections.Generic.Dictionary<string, SoundPlayer> players =
            new System.Collections.Generic.Dictionary<string, SoundPlayer>();
        private readonly Stream danceTrack;
        private readonly SoundPlayer dance;
        private bool dancing;

        public PetSounds()
        {
            danceTrack = typeof(PetSounds).Assembly.GetManifestResourceStream("WatermelonCat.DanceMusic");
            dance = new SoundPlayer(danceTrack);
            dance.Load();
        }

        public void FollowDance(bool active)
        {
            if (active == dancing) return;
            dancing = active;
            if (dancing) dance.Play();
            else dance.Stop();
        }

        public void Play(string action)
        {
            // SoundPlayer shares a playback channel. Short cues must not cut off the dance track.
            if (dancing) return;
            SoundPlayer player;
            if (!players.TryGetValue(action, out player))
            {
                int frequency = action == "key" ? 710 : action == "tap" ? 260 : action == "stomp" ? 102 : action == "pet" ? 820 : 430;
                double duration = action == "key" ? .043 : action == "stomp" ? .19 : .115;
                player = new SoundPlayer(Tone(frequency, duration, action == "wake" || action == "pet"));
                players.Add(action, player);
            }
            player.Play();
        }

        private static Stream Tone(int frequency, double duration, bool rise)
        {
            const int sampleRate = 22050;
            int count=(int)(sampleRate*duration);
            var stream=new MemoryStream();
            var writer=new BinaryWriter(stream);
            writer.Write(0x46464952); writer.Write(36+count*2); writer.Write(0x45564157);
            writer.Write(0x20746D66); writer.Write(16); writer.Write((short)1); writer.Write((short)1);
            writer.Write(sampleRate); writer.Write(sampleRate*2); writer.Write((short)2); writer.Write((short)16);
            writer.Write(0x61746164); writer.Write(count*2);
            for (int i=0; i<count; i++)
            {
                double t=(double)i/sampleRate, fraction=t/duration;
                double envelope=Math.Min(1,fraction*44)*Math.Pow(1-fraction,3);
                double phase=Math.PI*2*t*frequency*(1+(rise ? .48 : -.28)*fraction);
                writer.Write((short)((Math.Sin(phase)+Math.Sin(phase*1.83)*.24)*envelope*2650));
            }
            writer.Flush();
            stream.Position=0;
            return stream;
        }

        public void Dispose()
        {
            FollowDance(false);
            dance.Dispose();
            danceTrack.Dispose();
            foreach (var player in players.Values) player.Dispose();
        }
    }
}
