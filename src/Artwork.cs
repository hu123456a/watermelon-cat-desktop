using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WatermelonCat
{
    internal sealed class Rig
    {
        public readonly double X, Neck, LeftX, LeftY, RightX, RightY, EyeX, EyeY, Eyes, Head;
        public readonly double Keyboard;
        public readonly double Lying;
        public readonly double PawContact;
        public readonly double RecordedMotion;

        public Rig(double[] values, double keyboard, double lying,double pawContact,double recordedMotion)
        {
            X = values[0]; Neck = values[1];
            LeftX = values[2]; LeftY = values[3];
            RightX = values[4]; RightY = values[5];
            EyeX = values[6]; EyeY = values[7]; Eyes = values[8]; Head = values[9];
            Keyboard = keyboard;
            Lying = lying;
            PawContact=pawContact;
            RecordedMotion=recordedMotion;
        }

        public static Rig Between(Rig a, Rig b, double t)
        {
            return new Rig(new[] {
                Mix(a.X, b.X, t), Mix(a.Neck, b.Neck, t),
                Mix(a.LeftX, b.LeftX, t), Mix(a.LeftY, b.LeftY, t),
                Mix(a.RightX, b.RightX, t), Mix(a.RightY, b.RightY, t),
                Mix(a.EyeX, b.EyeX, t), Mix(a.EyeY, b.EyeY, t), Mix(a.Eyes, b.Eyes, t), Mix(a.Head, b.Head, t)
            }, Mix(a.Keyboard, b.Keyboard, t),Mix(a.Lying,b.Lying,t),Mix(a.PawContact,b.PawContact,t),
                Mix(a.RecordedMotion,b.RecordedMotion,t));
        }

        private static double Mix(double a, double b, double t) { return a + (b-a)*t; }
    }

    internal sealed class ArtFrame
    {
        public const int Size = 344;
        public readonly int[] Pixels;
        public readonly Int32Rect Bounds;
        public readonly Rig Rig;

        public ArtFrame(Stream stream, Rig rig, int left, int top)
        {
            var raw = new PngBitmapDecoder(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
            Bounds = new Int32Rect(left, top, raw.PixelWidth, raw.PixelHeight);
            Pixels = new int[Bounds.Width*Bounds.Height];
            new FormatConvertedBitmap(raw, PixelFormats.Pbgra32, null, 0).CopyPixels(Pixels, Bounds.Width*4, 0);
            Rig = rig;
        }

        public BitmapSource Preview()
        {
            var image = BitmapSource.Create(Bounds.Width, Bounds.Height, 96, 96, PixelFormats.Pbgra32,
                                            null, Pixels, Bounds.Width*4);
            image.Freeze();
            return image;
        }

        public bool Hit(double x, double y)
        {
            if (x < Bounds.X || y < Bounds.Y) return false;
            int ix = (int)x-Bounds.X, iy = (int)y-Bounds.Y;
            return ix < Bounds.Width && iy < Bounds.Height && ((uint)Pixels[iy*Bounds.Width+ix] >> 24) > 65;
        }
    }

    internal sealed class Clip
    {
        public readonly string[] Poses;
        public readonly double[] EndTimes;
        private readonly bool linear;
        private readonly bool recorded;
        public double Duration { get { return EndTimes[EndTimes.Length - 1]; } }

        public Clip(string[] row)
        {
            linear = row[0] == "walk";
            recorded = row[0] == "dance";
            Poses = new string[row.Length/2];
            EndTimes = new double[Poses.Length-1];
            double end = 0;
            for (int i = 0; i < Poses.Length; i++)
            {
                Poses[i] = row[2*i+1];
                if (i < EndTimes.Length)
                {
                    end += double.Parse(row[2*i+2], CultureInfo.InvariantCulture);
                    EndTimes[i] = end;
                }
            }
        }

        public ArtFrame Sample(Artwork art, double time)
        {
            for (int i = 0; i < EndTimes.Length; i++)
            {
                if (time >= EndTimes[i]) continue;
                double start = i == 0 ? 0 : EndTimes[i-1];
                if (recorded && i == 1) return art.DanceFrame(time-start);
                double phase = (time-start)/(EndTimes[i]-start);
                double eased = phase*phase*(3-2*phase);
                return art.Between(Poses[i], Poses[i+1], linear ? phase : .71*phase+.29*eased);
            }
            return art.Frame(Poses[Poses.Length-1]);
        }
    }

    internal sealed class Artwork
    {
        private readonly Dictionary<string, Rig> rigs = new Dictionary<string, Rig>();
        private readonly Dictionary<string, int> edges = new Dictionary<string, int>();
        private readonly Dictionary<string, ArtFrame> frames = new Dictionary<string, ArtFrame>();
        private readonly ArtFrame[] dance;
        internal readonly int DanceRate;
        internal int DanceFrames { get { return dance.Length; } }
        public readonly BitmapSource Keyboard;
        public readonly Dictionary<string, Clip> Clips = new Dictionary<string, Clip>();

        public Artwork(Stream source, Stream danceSource)
        {
            if (source == null) throw new InvalidDataException("Missing embedded artwork");
            using (var pack = new ZipArchive(source, ZipArchiveMode.Read))
            {
                Keyboard=LoadSprite(pack,"keyboard.png");
                ReadPack(pack);
            }
            if (danceSource == null) throw new InvalidDataException("Missing embedded dance");
            using (var pack = new ZipArchive(danceSource, ZipArchiveMode.Read))
            {
                ReadPack(pack);
                var timeline = new List<ArtFrame>();
                foreach (string[] row in Rows(pack,"dance.tsv"))
                {
                    DanceRate=int.Parse(row[0],CultureInfo.InvariantCulture);
                    for (int i=1;i<row.Length;i++) timeline.Add(Frame(row[i]));
                }
                dance=timeline.ToArray();
            }
        }

        internal ArtFrame DanceFrame(double seconds)
        {
            int index=(int)Math.Floor(seconds*DanceRate+1e-7);
            return dance[Math.Max(0,Math.Min(index,dance.Length-1))];
        }

        private void ReadPack(ZipArchive pack)
        {
            foreach (string[] row in Rows(pack, "rig.tsv"))
            {
                double[] values = new double[row.Length-1];
                for (int i = 0; i < values.Length; i++)
                    values[i] = double.Parse(row[i+1], CultureInfo.InvariantCulture);
                string name=row[0];
                bool lying=name=="sleep5" || name=="sleep6" || name=="sleep7" || name=="sleep8";
                double contact=name=="eyeRub" || name=="sleepyRub" ? 1 : name=="rubMid" || name=="sleepyMid" ? .5 : 0;
                bool recorded=name.StartsWith("dance",StringComparison.Ordinal);
                rigs.Add(name,new Rig(values,name.StartsWith("type",StringComparison.Ordinal) ? 1 : 0,
                    lying ? 1 : 0,contact,recorded ? 1 : 0));
            }
            foreach (string[] row in Rows(pack, "motions.tsv")) Clips.Add(row[0], new Clip(row));
            foreach (string[] row in Rows(pack, "edges.tsv")) edges.Add(row[0], int.Parse(row[1], CultureInfo.InvariantCulture));
            using (var buffer = new MemoryStream())
            {
                foreach (string[] row in Rows(pack, "frames.tsv"))
                {
                    string name = row[0];
                    Rig rig;
                    if (!rigs.TryGetValue(name, out rig))
                    {
                        string[] ends = name.Split('_');
                        double fraction = int.Parse(ends[2], CultureInfo.InvariantCulture)/(double)(edges[ends[0]+"_"+ends[1]]+1);
                        rig = Rig.Between(rigs[ends[0]], rigs[ends[1]], fraction);
                    }
                    buffer.SetLength(0);
                    using (var stream = pack.GetEntry("frames/"+name+".png").Open()) stream.CopyTo(buffer);
                    buffer.Position=0;
                    frames.Add(name, new ArtFrame(buffer, rig, int.Parse(row[1], CultureInfo.InvariantCulture),
                                                              int.Parse(row[2], CultureInfo.InvariantCulture)));
                }
            }
        }

        private static BitmapSource LoadSprite(ZipArchive pack,string name)
        {
            using (var input=pack.GetEntry(name).Open())
            using (var copy=new MemoryStream())
            {
                input.CopyTo(copy);
                copy.Position=0;
                var image=new PngBitmapDecoder(copy,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad).Frames[0];
                image.Freeze();
                return image;
            }
        }

        private static IEnumerable<string[]> Rows(ZipArchive pack, string path)
        {
            using (var reader = new StreamReader(pack.GetEntry(path).Open()))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                    yield return line.Split('\t');
            }
        }

        public ArtFrame Frame(string name) { return frames[name]; }

        public ArtFrame Between(string a, string b, double phase)
        {
            if (a == b || phase <= 0) return Frame(a);
            if (phase >= 1) return Frame(b);
            if (String.CompareOrdinal(a, b) > 0)
            {
                string earlier = b; b = a; a = earlier; phase = 1-phase;
            }
            string edge = a+"_"+b;
            int divisions = edges[edge]+1;
            int step = (int)Math.Round(phase*divisions);
            if (step <= 0) return Frame(a);
            if (step >= divisions) return Frame(b);
            string key = edge+"_"+step;
            return frames[key];
        }
    }

    internal struct BodyMotion
    {
        public double Lean, Shoulder, Landing, SleepTwitch, Lifting, Irritation;
    }

    internal sealed class Mesh
    {
        private const int Size = ArtFrame.Size, Step = 4, Grid = Size/Step+1;
        private readonly WriteableBitmap[] bitmaps = {
            new WriteableBitmap(Size, Size, 96, 96, PixelFormats.Pbgra32, null),
            new WriteableBitmap(Size, Size, 96, 96, PixelFormats.Pbgra32, null)
        };
        private readonly int[] pixels = new int[Size*Size];
        private readonly float[] mapX = new float[Grid*Grid], mapY = new float[Grid*Grid];
        private readonly Int32Rect[] areas = new Int32Rect[2];
        private int shown;
        public int SkippedUpdates { get; private set; }

        public unsafe BitmapSource Draw(ArtFrame frame, double yaw, double pitch, double gazeX, double gazeY,
                                        double breath, double drag, double twist, double stretch, double leftStrike, double rightStrike,
                                        double blink, double cap, double stem, double ear, double limbPhase = 0,
                                        BodyMotion motion = default(BodyMotion))
        {
            int target = 1-shown;
            var bitmap = bitmaps[target];
            if (!bitmap.TryLock(new Duration(TimeSpan.Zero)))
            {
                target = shown;
                bitmap = bitmaps[target];
                if (!bitmap.TryLock(new Duration(TimeSpan.Zero)))
                {
                    SkippedUpdates++;
                    return bitmap;
                }
            }
            try
            {
                UpdatePixels(bitmap, target, frame, yaw, pitch, gazeX, gazeY, breath, drag, twist, stretch,
                             leftStrike, rightStrike, blink, cap, stem, ear, limbPhase,motion);
            }
            finally { bitmap.Unlock(); }
            shown = target;
            return bitmap;
        }

        private unsafe void UpdatePixels(WriteableBitmap bitmap, int target, ArtFrame frame, double yaw, double pitch,
                                         double gazeX, double gazeY, double breath, double drag, double twist,
                                         double stretch, double leftStrike, double rightStrike,
                                         double blink, double cap, double stem, double ear, double limbPhase, BodyMotion motion)
        {
            Rig rig = frame.Rig;
            var bounds = frame.Bounds;
            if (rig.RecordedMotion == 1)
            {
                // This pose already includes motion and turns from the video.
                // Transfer its original pixels without running the live-body warp.
                Int32Rect dirty=ClearDirtyArea(bounds,target);
                for (int y=0;y<bounds.Height;y++)
                    Array.Copy(frame.Pixels,y*bounds.Width,pixels,(bounds.Y+y)*Size+bounds.X,bounds.Width);
                Commit(bitmap,dirty);
                return;
            }
            int left = Math.Max(0, bounds.X-28), top = Math.Max(0, bounds.Y-23);
            int right = Math.Min(Size, bounds.X+bounds.Width+28), bottom = Math.Min(Size, bounds.Y+bounds.Height+24);
            int gx0 = left/Step, gy0 = top/Step;
            for (int gy = gy0; gy <= (bottom+Step-1)/Step; gy++)
            {
                int y = gy*Step;
                double head = Smooth((rig.Neck+17-y)/31) * rig.Head;
                double face = Smooth((y-(rig.Neck-118))/76);
                double spine = Smooth((315-y)/245);
                double hat = Smooth((rig.Neck-y-68)/48)*rig.Head;
                double lower = Smooth((y-rig.Neck+5)/80);
                double contact=rig.PawContact*Smooth((rig.Neck+48-y)/37);
                double dragX = drag*lower*(3+6*Math.Sin(y*.063));
                for (int gx = gx0; gx <= (right+Step-1)/Step; gx++)
                {
                    int x = gx*Step;
                    double side = (x-rig.X)/84;
                    double tilt = (yaw*.015+twist*.047) * head;
                    double px = x-(yaw*head*(7.5+2*face)*(1-.08*side*side)) + (y-rig.Neck)*tilt;
                    double pitchArc = pitch*(3.1+3.6*face)*(1-.09*side*side);
                    double py = y-head*(pitchArc+(x-rig.X)*(yaw*.011+twist*.036));
                    px-=motion.Lean*spine*4.9;
                    py-=motion.Landing*spine*6.5;
                    px+=(x-rig.X)*motion.Landing*spine*.022;
                    if (rig.Lying > .01)
                    {
                        double belly=Smooth((x-rig.X-20)/86)*rig.Lying;
                        double asleepHead=(1-belly)*rig.Lying;
                        double feet=Smooth((315-y)/43);
                        px-=belly*feet*(motion.SleepTwitch*2.1+breath*side*.55);
                        py+=feet*(belly*breath*1.9+asleepHead*breath*.72);
                        double softStem=asleepHead*Smooth((178-y)/41)*Smooth(1-Math.Abs(x-rig.X)/45);
                        px-=softStem*(stem*3+breath*.44);
                    }
                    px -= cap*hat*(3-1.5*side*side);
                    py -= cap*hat*side*2;
                    double stalk = hat*Smooth((rig.Neck-y-125)/28)*Smooth(1-Math.Abs(x-rig.X-12)/40);
                    px -= stem*stalk*8;
                    double ears = hat*Smooth((Math.Abs(side)-.44)*3.6);
                    py -= ears*ear*3.5;
                    px -= dragX + (x-rig.X)*stretch*.015*spine;
                    py += breath*spine + stretch*spine*5;
                    if (drag > .001) py += drag*lower*(1.4+2.1*Math.Cos(side*4));
                    if (drag > .01 && y > rig.Neck+7)
                    {
                        double alternation = side < 0 ? 1 : -1;
                        double legs = Smooth((y-rig.Neck-54)/47)*Smooth((Math.Abs(side)-.1)*7);
                        double shoulders = lower*Smooth((rig.Neck+69-y)/39)*Smooth((Math.Abs(side)-.38)*4.3);
                        px -= drag*alternation*(legs*limbPhase*7+shoulders*limbPhase*4);
                        py -= drag*alternation*limbPhase*(legs*5-shoulders*3);
                    }
                    double strike = x < rig.X ? leftStrike : rightStrike;
                    if ((strike > .01 || motion.Lifting > .01 || Math.Abs(motion.Shoulder) > .01) && y > rig.Neck)
                    {
                        double sideOfPaw = x < rig.X ? -1 : 1;
                        double pawX = rig.X + sideOfPaw*46;
                        double pawY = rig.Neck + 46;
                        double u = (x-pawX)/34, v = (y-pawY)/34;
                        double paw = Smooth(1-u*u-v*v);
                        px += sideOfPaw*strike*2*paw;
                        py -= strike*8*paw*Smooth((rig.Neck+81-y)/28);
                        double shoulderY=rig.Neck+19;
                        double rotation=(sideOfPaw*motion.Shoulder*.052+motion.Lifting*sideOfPaw*.065)*paw;
                        px+=(y-shoulderY)*rotation;
                        py-=(x-pawX)*rotation;
                        py-=motion.Lifting*paw*5.0;
                    }

                    if ((blink > .01 || motion.Irritation > .01) && rig.Eyes > .01 && Math.Abs(py-rig.LeftY) < rig.EyeY+4)
                    {
                        double eyeX = px < rig.X ? rig.LeftX : rig.RightX;
                        double eyeY = px < rig.X ? rig.LeftY : rig.RightY;
                        double eyelid = Math.Min(1,blink+motion.Irritation*.43)*rig.Eyes*
                                        Smooth((1-Math.Abs(px-eyeX)/rig.EyeX)*4);
                        if (eyelid > 0)
                        {
                            double row = (py-eyeY)/rig.EyeY;
                            double compressed = Math.Max(-1.17, Math.Min(1.17, (row-.18*eyelid)/(1-.9*eyelid)));
                            py += (compressed-row)*rig.EyeY*Smooth((1.15-Math.Abs(row))*4);
                        }
                    }
                    // The raised paw, muzzle and shoulder share a pose while
                    // touching. Torso breathing can continue below the joint.
                    px=x+(px-x)*(1-contact);
                    py=y+(py-y)*(1-contact);
                    mapX[gy*Grid+gx]=(float)px;
                    mapY[gy*Grid+gx]=(float)py;
                }
            }
            Int32Rect changed=ClearDirtyArea(new Int32Rect(left,top,right-left,bottom-top),target);
            Raster(frame, left, top, right, bottom,
                   (gazeX*3.3-yaw*.8)*(1-blink),
                   (gazeY*2.1-pitch*.25)*(1-blink));
            Commit(bitmap,changed);
        }

        private Int32Rect ClearDirtyArea(Int32Rect area,int target)
        {
            Int32Rect previous = areas[target];
            areas[target]=area;
            int left=previous.IsEmpty ? area.X : Math.Min(area.X,previous.X);
            int top=previous.IsEmpty ? area.Y : Math.Min(area.Y,previous.Y);
            int right=Math.Max(area.X+area.Width,previous.X+previous.Width);
            int bottom=Math.Max(area.Y+area.Height,previous.Y+previous.Height);
            for (int y=top;y<bottom;y++) Array.Clear(pixels,y*Size+left,right-left);
            return new Int32Rect(left,top,right-left,bottom-top);
        }

        private unsafe void Commit(WriteableBitmap bitmap,Int32Rect dirty)
        {
            fixed (int* start = pixels)
            {
                int rowBytes=dirty.Width*4;
                for (int y=dirty.Y;y<dirty.Y+dirty.Height;y++)
                {
                    byte* destination=(byte*)bitmap.BackBuffer+y*bitmap.BackBufferStride+dirty.X*4;
                    Buffer.MemoryCopy(start+y*Size+dirty.X,destination,rowBytes,rowBytes);
                }
            }
            bitmap.AddDirtyRect(dirty);
        }

        private void Raster(ArtFrame frame, int left, int top, int right, int bottom, double gazeX, double gazeY)
        {
            int[] source = frame.Pixels;
            Int32Rect bounds = frame.Bounds;
            Rig rig = frame.Rig;
            bool gaze = rig.Eyes > .01 && (Math.Abs(gazeX)+Math.Abs(gazeY)) > .045;
            double eyeWidth = rig.EyeX*.92, eyeHeight = rig.EyeY*.78;
            double nearEye = Math.Min(rig.LeftY, rig.RightY)-eyeHeight-2.1;
            double farEye = Math.Max(rig.LeftY, rig.RightY)+eyeHeight+2.1;
            for (int y = top; y < bottom; y++)
            {
                int gridY = y/Step*Grid;
                float v = (y%Step)/(float)Step;
                for (int start = left; start < right;)
                {
                    int column = start/Step;
                    int i = gridY+column;
                    float sx = mapX[i]+(mapX[i+Grid]-mapX[i])*v;
                    float sy = mapY[i]+(mapY[i+Grid]-mapY[i])*v;
                    float dx = (mapX[i+1]+(mapX[i+Grid+1]-mapX[i+1])*v-sx)/Step;
                    float dy = (mapY[i+1]+(mapY[i+Grid+1]-mapY[i+1])*v-sy)/Step;
                    sx += dx*(start%Step); sy += dy*(start%Step);
                    int end = Math.Min(right, (column+1)*Step);
                    for (int x = start; x < end; x++, sx += dx, sy += dy)
                    {
                        int color = TextureAt(source, bounds, sx, sy);
                        if (color == 0) continue;
                        if (gaze && sy > nearEye && sy < farEye)
                        {
                            bool leftEye = sx < rig.X;
                            double u = (sx-(leftEye ? rig.LeftX : rig.RightX))/eyeWidth;
                            if (Math.Abs(u) < 1)
                            {
                                double line = (leftEye ? rig.LeftY : rig.RightY)+(leftEye ? 1 : -1)*u*1.6;
                                double w = (sy-line)/eyeHeight;
                                double coverage = Smooth((1-u*u-w*w)*2.25)*rig.Eyes;
                                if (coverage > .01)
                                {
                                    // Sample the dark iris as its own layer. The stationary lid and socket
                                    // are protected by the aperture; only the exposed crescent is restored.
                                    double gx=gazeX*(leftEye ? .95 : 1.04), gy=gazeY;
                                    int moved=TextureAt(source,bounds,sx-gx,sy-gy);
                                    double iris=Darkness(moved), prior=Darkness(color);
                                    double exposed=Math.Max(0,prior-iris)*coverage;
                                    int sclera=TextureAt(source,bounds,(leftEye ? rig.LeftX : rig.RightX)+
                                                         (gx > 0 ? -1 : 1)*eyeWidth*.84,line);
                                    int restored=Blend(color,sclera,(int)(exposed*158));
                                    color=Blend(restored,moved,(int)(iris*coverage*224));
                                }
                            }
                        }
                        pixels[y*Size+x] = color;
                    }
                    start = end;
                }
            }
        }

        private static double Darkness(int color)
        {
            int luma=((color>>16&255)*54+(color>>8&255)*183+(color&255)*19)>>8;
            return Math.Max(0,Math.Min(1,(142-luma)/72.0));
        }

        private static int Blend(int a, int b, int weight)
        {
            uint x=(uint)a, y=(uint)b, w=(uint)weight, z=256-w;
            uint rb=(((x&0x00FF00FF)*z+(y&0x00FF00FF)*w)>>8)&0x00FF00FF;
            uint ag=(((x>>8&0x00FF00FF)*z+(y>>8&0x00FF00FF)*w))&0xFF00FF00;
            return (int)(ag|rb);
        }

        private static int TextureAt(int[] pixels, Int32Rect bounds, double x, double y)
        {
            double localX=x-bounds.X+1, localY=y-bounds.Y+1;
            if (localX < 0 || localY < 0 || localX >= bounds.Width+1 || localY >= bounds.Height+1) return 0;
            int ix=(int)localX-1, iy=(int)localY-1, width=bounds.Width, height=bounds.Height;
            int index=iy*width+ix;
            if (ix >= 0 && iy >= 0 && ix < width-1 && iy < height-1)
                return Bilinear(pixels[index],pixels[index+1],pixels[index+width],pixels[index+width+1],localX-(ix+1),localY-(iy+1));
            int a = ix >= 0 && iy >= 0 ? pixels[index] : 0;
            int b = ix+1 < width && iy >= 0 ? pixels[index+1] : 0;
            int c = ix >= 0 && iy+1 < height ? pixels[index+width] : 0;
            int d = ix+1 < width && iy+1 < height ? pixels[index+width+1] : 0;
            return Bilinear(a,b,c,d,localX-(ix+1),localY-(iy+1));
        }

        private static int Bilinear(int a, int b, int c, int d, double x, double y)
        {
            int u=(int)(x*256), w=(int)(y*256);
            return Blend(Blend(a,b,u), Blend(c,d,u), w);
        }

        private static double Smooth(double x)
        {
            x = Math.Max(0, Math.Min(1, x));
            return x*x*(3-2*x);
        }
    }
}
