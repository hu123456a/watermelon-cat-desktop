using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WatermelonCat
{
    internal sealed class KeyPreviewProbe
    {
        private readonly string directory;
        private readonly string[] expected = { "H","A","Space","H" };
        private string prior;
        private int count;
        private double nextPoll;
        private Window neutral;

        public KeyPreviewProbe(string directory)
        {
            this.directory=directory;
            Directory.CreateDirectory(directory);
        }

        public void Attach(KeyPreviewWindow window)
        {
            window.UpdateLayout();
            Point point=window.EnablePoint;
            long handle=new System.Windows.Interop.WindowInteropHelper(window).Handle.ToInt64();
            File.WriteAllText(Path.Combine(directory,"layout.tsv"),String.Format(CultureInfo.InvariantCulture,
                "{0}\t{1:0}\t{2:0}",handle,point.X,point.Y));
        }

        public void Observe(KeyPreviewWindow window,string rendered,double now)
        {
            if (count<expected.Length && rendered==expected[count] && rendered==window.Displayed) count++;
            string line=String.Format(CultureInfo.InvariantCulture,"{0}\t{1}\t{2}\t{3}\t{4}",
                count,window.Listening?1:0,window.Displayed!=null?1:0,rendered!=null?1:0,
                neutral!=null && neutral.IsActive ? 1 : 0);
            if (line!=prior)
            {
                prior=line;
                // Booleans and a pass count only. The preview never writes entered key names.
                File.WriteAllText(Path.Combine(directory,"status.tsv"),line);
            }
            if (now<nextPoll || count!=expected.Length || neutral!=null) return;
            nextPoll=now+.1;
            if (!File.Exists(Path.Combine(directory,"switch-focus"))) return;
            neutral=new Window { Owner=window,Title="按键预览失焦测试",Width=270,Height=130,Topmost=true,
                WindowStartupLocation=WindowStartupLocation.CenterOwner };
            neutral.Show();
            neutral.Activate();
        }
    }

    internal sealed class PresentationStats
    {
        private readonly List<double> intervals = new List<double>(), processing = new List<double>();
        private readonly List<double> paws = new List<double>(), gaze = new List<double>();
        public bool HasSamples { get { return intervals.Count>0; } }
        public void Sample(double interval, double draw)
        {
            intervals.Add(interval*1000);
            processing.Add(draw*1000);
        }

        public void Paw(double elapsed) { paws.Add(elapsed*1000); }
        public void Gaze(double elapsed) { gaze.Add(elapsed*1000); }

        public string ResponseSummary()
        {
            return Latency("Keyboard pulse to paw",paws)+Latency("Pointer target to gaze",gaze);
        }

        private static string Latency(string subject, List<double> samples)
        {
            if (samples.Count == 0) return subject+": no samples\n";
            return String.Format(CultureInfo.InvariantCulture,"{0}: {1} samples, P50 {2:F2} ms, P95 {3:F2} ms\n",
                                 subject,samples.Count,Percentile(samples,.5),Percentile(samples,.95));
        }

        public string Summary()
        {
            if (intervals.Count == 0) return "No presentation callbacks";
            return Formattable(1000/intervals.Average(), Percentile(intervals,.95), Percentile(processing,.50),
                               Percentile(processing,.95), processing.Max(), intervals.Count);
        }

        private static double Percentile(List<double> values, double p)
        {
            values.Sort();
            return values[(int)Math.Round((values.Count-1)*p)];
        }

        private static string Formattable(double fps, double interval, double median, double p95, double peak, int count)
        {
            return String.Format(CultureInfo.InvariantCulture,
                "Render callbacks: {0}\nMean refresh: {1:F2} fps\nP95 callback interval: {2:F2} ms\n"+
                "Update and draw median: {3:F2} ms\nUpdate and draw P95: {4:F2} ms\nPeak update and draw: {5:F2} ms\n",
                count, fps, interval, median, p95, peak);
        }
    }

    internal static class Verification
    {
        public static void CheckSettings(SettingsWindow window, PetWindow pet, string output)
        {
            window.UpdateLayout();
            var visual = (FrameworkElement)window.Content;
            var image = new RenderTargetBitmap((int)Math.Ceiling(visual.ActualWidth),(int)Math.Ceiling(visual.ActualHeight),96,96,PixelFormats.Pbgra32);
            image.Render(visual);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            using (var file = File.Create(output)) encoder.Save(file);

            var controls = Descendants(visual).ToList();
            foreach (string name in new[] { "逗一下","摸摸头","眨个眼","吓一跳","打哈欠","跳舞","重置位置","按键预览" })
                Require(controls.OfType<Button>().Any(b=>Equals(b.Content,name)), "missing action "+name);
            var slider = controls.OfType<Slider>().First();
            slider.Value=145;
            Require(pet.Preferences.Size == 145 && Math.Abs(pet.Width-ArtFrame.Size*1.45) < 1.2,
                    "live resize at "+pet.Preferences.Size+"%, width "+pet.Width);
            ClickToggle(controls, "全局键盘联动", true);
            Require(pet.KeyboardEnabled, "keyboard opt-in control");
            ClickToggle(controls, "全局键盘联动", false);
            Require(!pet.KeyboardEnabled, "keyboard disable control");
            ClickToggle(controls, "始终置顶", false);
            Require(!pet.Topmost, "topmost control");
            ClickToggle(controls, "鼠标穿透", true);
            Require(pet.Preferences.Through, "click-through control");
            ClickToggle(controls, "鼠标穿透", false);
            controls.OfType<Button>().First(b=>Equals(b.Content,"重置位置")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            File.WriteAllText(Path.ChangeExtension(output,".txt"),"PASS: settings window, eight action buttons, live size, keyboard opt-in, topmost, click-through and reset.");
        }

        private static void ClickToggle(IEnumerable<DependencyObject> controls, string label, bool value)
        {
            var box=controls.OfType<CheckBox>().First(b=>Equals(b.Content,label));
            box.IsChecked=value;
            box.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
        }

        private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
        {
            yield return parent;
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++)
                foreach(var child in Descendants(VisualTreeHelper.GetChild(parent,i))) yield return child;
        }

        public static void Run(Artwork art, string output)
        {
            var seen = new HashSet<string>();
            Behavior pet = new Behavior(art);
            double now = 0, input = 0;
            double maxAnger = 0;
            Action<double> tick = seconds => {
                for (int i=0; i<(int)Math.Round(seconds*120); i++)
                {
                    now += 1.0/120;
                    pet.Update(now, 1.0/120, now-input, false);
                    seen.Add(pet.Action);
                    maxAnger = Math.Max(maxAnger, pet.Anger);
                }
            };
            pet.Arrived(); tick(1.5);
            Require(seen.Contains("turn") && pet.Anchor == "idle", "entrance turns and settles");
            Clip dance = art.Clips["dance"];
            pet.Express("dance",now);
            Require(pet.Action == "dance", "dance starts from idle");
            tick(.8);
            Require(pet.Frame.Rig.RecordedMotion == 1 && pet.Board == 0, "dance keeps the original motion without a keyboard");
            pet.Express("dance",now);
            tick(dance.Duration-.5);
            Require(pet.Action != "dance" && pet.Anchor == "idle", "dance settles after one play despite repeat click");
            pet.Express("dance",now);
            tick(1.1);
            Require(pet.Action == "dance", "dance can be replayed");
            tick(dance.Duration+.2);
            for (int k=0; k<5; k++) { input=now; pet.Key(now); tick(.42); }
            Require(seen.Contains("typeA") && seen.Contains("typeB") && maxAnger < .35, "regular cadence alternates paws");
            tick(.55);
            Require(pet.Anchor == "type1" && pet.LeftStrike == 0 && pet.RightStrike == 0,
                    "short pauses keep the keyboard out with resting paws");
            for (int k=0; k<32; k++) { input=now; pet.Key(now); tick(.078); }
            Require(seen.Contains("rageA") && seen.Contains("rageB") && maxAnger >= .80, "fast typing reaches anger");
            tick(2.85);
            Require(pet.Anchor == "idle", "typing releases naturally from " + pet.Action);
            input=now; pet.Tap(now); tick(2.1);
            input=now; pet.Tap(now); tick(4);
            Require(seen.Contains("tap") && seen.Contains("stomp"), "repeat taps cause stomp");
            tick(125);
            Require(seen.Contains("bored") && seen.Contains("drowse") && seen.Contains("lie") &&
                    pet.Anchor == "sleep8" && pet.Drool > .95, "idle progresses to deep sleep");
            input=now; pet.Key(now); tick(1.25);
            Require(seen.Contains("deepWake"), "activity wakes sleeping pet");
            tick(1.8); pet.RequestStretch(); tick(.82);
            Require(seen.Contains("stretch"), "stretch clip");
            pet.RequestExit(); tick(1.7);
            Require(pet.Leaving && pet.Mirror, "exit turn and departure");
            Require(PetWindow.Label(Key.H) == "H" && PetWindow.Label(Key.A) == "A" &&
                    PetWindow.Label(Key.Space) == "Space" && PetWindow.Label(Key.LeftCtrl) == null, "preview labels");

            int samples = 0;
            foreach (Clip clip in art.Clips.Values)
            {
                if (clip == dance) continue;
                for (double time=0; time<=clip.Duration; time+=1.0/60)
                {
                    ArtFrame pose = clip.Sample(art, time);
                    Require(pose.Bounds.Width > 100 && pose.Bounds.Height > 128 &&
                            pose.Bounds.Y+pose.Bounds.Height >= 309 && pose.Bounds.Y+pose.Bounds.Height <= 323,
                            "decoded frame and foot anchor");
                    samples++;
                }
            }
            Require(art.DanceRate == 60 && art.DanceFrames >= 400 &&
                    dance.Sample(art,0) == art.Frame("idle") && dance.Sample(art,dance.Duration) == art.Frame("idle"),
                    "60 fps source dance, with idle at both ends");
            for (int i=0;i<art.DanceFrames;i++)
            {
                double seconds=(i+.1)/art.DanceRate;
                var frameAtTime=art.DanceFrame(seconds);
                var bounds=frameAtTime.Bounds;
                Require(dance.Sample(art,dance.EndTimes[0]+seconds) == frameAtTime &&
                        (i == 0 || !frameAtTime.Pixels.SequenceEqual(art.DanceFrame(seconds-1.0/art.DanceRate).Pixels)) &&
                        bounds.X >= 4 && bounds.Y >= 4 && bounds.Width > 110 && bounds.Height > 190 &&
                        bounds.X+bounds.Width < ArtFrame.Size && bounds.Y+bounds.Height < ArtFrame.Size,
                        "distinct dance sample follows the film clock and stays inside the window");
            }
            var mesh = new Mesh();
            var frame = art.Frame("idle");
            var reference = new int[ArtFrame.Size*ArtFrame.Size];
            mesh.Draw(frame, 0,0,0,0,0,0,0,0,0,0,0,0,0,0).CopyPixels(reference, ArtFrame.Size*4,0);
            var turned = new int[reference.Length];
            mesh.Draw(frame, .9,-.76,1,-1,0,0,0,0,0,0,0,.1,.3,0).CopyPixels(turned, ArtFrame.Size*4,0);
            Require(reference.Skip(ArtFrame.Size*246).SequenceEqual(turned.Skip(ArtFrame.Size*246)), "stationary body during head tracking");
            Require(!reference.SequenceEqual(turned), "head and eyes deform");
            var glance = new int[reference.Length];
            mesh.Draw(frame, 0,0,1,-1,0,0,0,0,0,0,0,0,0,0).CopyPixels(glance, ArtFrame.Size*4,0);
            int firstEyeRow = (int)(frame.Rig.LeftY-14)*ArtFrame.Size;
            int lastEyeRow = (int)(frame.Rig.LeftY+14)*ArtFrame.Size;
            Require(!reference.SequenceEqual(glance) && reference.Take(firstEyeRow).SequenceEqual(glance.Take(firstEyeRow)) &&
                    reference.Skip(lastEyeRow).SequenceEqual(glance.Skip(lastEyeRow)), "gaze changes only the eye aperture");
            var rub=art.Frame("eyeRub");
            var rubStill=new int[reference.Length];
            var rubMoving=new int[reference.Length];
            mesh.Draw(rub,0,0,0,0,0,0,0,0,0,0,0,0,0,0).CopyPixels(rubStill,ArtFrame.Size*4,0);
            mesh.Draw(rub,1,-1,1,-1,1.5,0,.4,0,0,0,0,.4,.2,.2).CopyPixels(rubMoving,ArtFrame.Size*4,0);
            int contactRows=(int)(rub.Rig.Neck+6)*ArtFrame.Size;
            Require(rubStill.Take(contactRows).SequenceEqual(rubMoving.Take(contactRows)) &&
                    !rubStill.SequenceEqual(rubMoving), "rubbing paw remains fixed to cheek while lower torso breathes");
            var blink = new int[reference.Length];
            mesh.Draw(frame, 0,0,0,0,0,0,0,0,0,0,1,0,0,0).CopyPixels(blink, ArtFrame.Size*4,0);
            int eyelidRow = (int)(frame.Rig.LeftY-18)*ArtFrame.Size;
            Require(!reference.SequenceEqual(blink) && reference.Take(eyelidRow).SequenceEqual(blink.Take(eyelidRow)),
                    "blink remains local to eye area");
            var dragA = new int[reference.Length];
            var dragB = new int[reference.Length];
            mesh.Draw(frame, 0,0,0,0,0,1,0,0,0,0,0,0,0,0,1).CopyPixels(dragA, ArtFrame.Size*4,0);
            mesh.Draw(frame, 0,0,0,0,0,1,0,0,0,0,0,0,0,0,-1).CopyPixels(dragB, ArtFrame.Size*4,0);
            Require(dragA.Take(150*ArtFrame.Size).SequenceEqual(dragB.Take(150*ArtFrame.Size)) &&
                    !dragA.Skip(280*ArtFrame.Size).SequenceEqual(dragB.Skip(280*ArtFrame.Size)), "limbs keep moving during a drag");
            var filmed=art.DanceFrame(4.35);
            var direct=new int[reference.Length];
            mesh.Draw(filmed, .9,-.76,1,-1,1,0,0,0,0,0,0,0,0,0).CopyPixels(direct,ArtFrame.Size*4,0);
            var exact=new int[reference.Length];
            var filmedBounds=filmed.Bounds;
            for(int y=0;y<filmedBounds.Height;y++)
                Array.Copy(filmed.Pixels,y*filmedBounds.Width,exact,(filmedBounds.Y+y)*ArtFrame.Size+filmedBounds.X,filmedBounds.Width);
            Require(direct.SequenceEqual(exact), "dance blits its exact pixels and clears the previous pose");
            var costs = new PresentationStats();
            for (int i=0; i<500; i++)
            {
                double t = (double)i/60, phase = Math.Sin(t*2.2);
                long start = Stopwatch.GetTimestamp();
                mesh.Draw(i%2 == 0 ? frame : art.Frame("type6"), phase, -.72*phase, -phase, .63,
                          .9, .2, 0, .02, i%2*.8, (i+1)%2*.8, i%7*.1, -.27, .34, .72);
                costs.Sample(1.0/60, (Stopwatch.GetTimestamp()-start)/(double)Stopwatch.Frequency);
            }
            File.WriteAllText(output, "PASS: behavior, key labels, anchor range, localized gaze, blink and drag limbs\n"+
                samples+" timeline samples decoded\n"+art.DanceFrames+" distinct dance samples at 60 fps; starts, settles and replays\n"+
                costs.Summary());
        }

        private static void Require(bool test, string description)
        {
            if (!test) throw new InvalidOperationException("Verification failed: "+description);
        }
    }

    internal sealed class CaptureRun
    {
        private readonly string directory;
        private double nextKey = 5.6, nextFrame;
        private int stroke, frames;
        private bool tap1, tap2, wake;
        private string lastAction;
        private readonly Brush backdrop = PetSurface.Paint(38, 48, 45);

        public CaptureRun(string directory)
        {
            this.directory = directory;
            Directory.CreateDirectory(directory);
        }

        public void Stimulate(double time, ref double behaviorTime, ref double idle, ref Point target,
                              Action<string> key, Action<double> tap)
        {
            idle=0;
            target = time < 2.8 ? new Point(276,135) :
                     time < 3.5 ? new Point(-170,142) :
                     time < 4.25 ? new Point(161,-340) :
                     time < 4.9 ? new Point(510,155) :
                     time < 5.6 ? new Point(175,520) : new Point(248,150);
            if (time >= nextKey && time < 10.85 && (time < 7.5 || time >= 8.1))
            {
                key(PetWindow.Label(new[] { Key.H, Key.A, Key.Space }[stroke++%3]));
                nextKey = time+(time < 7.5 ? .48 : .072);
            }
            if (time >= 11.6 && !tap1) { tap(time); tap1 = true; }
            if (time >= 11.9 && !tap2) { tap(time); tap2 = true; }
            if (time >= 15 && time < 18.9)
            {
                double offset = time < 15.95 ? 31 : time < 17.75 ? 62 : 123;
                behaviorTime = time+offset;
                idle = offset;
            }
            else if (time >= 18.9)
            {
                behaviorTime = time+123;
                if (!wake) { tap(behaviorTime); wake = true; }
            }
        }

        public bool Save(Visual visual, double now, double entranceOffset, string action)
        {
            if (lastAction != action)
            {
                File.AppendAllText(Path.Combine(directory,"actions.tsv"),
                    now.ToString("F3",CultureInfo.InvariantCulture)+"\t"+action+"\n");
                lastAction = action;
            }
            if (now < nextFrame) return false;
            int index = (int)Math.Floor(now*24);
            nextFrame=(index+1)/24.0;
            var stage = new DrawingVisual();
            using (var draw = stage.RenderOpen())
            {
                draw.DrawRectangle(backdrop,null,new Rect(0,0,432,352));
                var brush = new VisualBrush(visual) {
                    ViewboxUnits=BrushMappingMode.Absolute, Viewbox=new Rect(0,0,344,344), Stretch=Stretch.None
                };
                draw.DrawRectangle(brush,null,new Rect(44+entranceOffset,0,344,344));
            }
            var bmp = new RenderTargetBitmap(432,352,96,96,PixelFormats.Pbgra32);
            bmp.Render(stage);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bmp));
            string file = Path.Combine(directory,index.ToString("0000")+".png");
            using (Stream stream=File.Create(file)) encoder.Save(stream);
            frames++;
            if (now < 21.2) return false;
            File.WriteAllText(Path.Combine(directory,"done.txt"), frames+" frames");
            return true;
        }
    }
}
