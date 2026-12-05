using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace WatermelonCat
{
    internal sealed class TypingGlyphs
    {
        private const double Life=.88;
        private const double SeatBudget=.55;
        private readonly List<Particle> active=new List<Particle>(9);
        private static readonly Brush Cream=PetSurface.Paint(255,250,207);
        private static readonly Brush Forest=PetSurface.Paint(27,57,44);
        private static readonly Brush Glow=PetSurface.Paint(174,225,128);
        private static readonly Brush Gold=PetSurface.Paint(249,205,94);
        private static readonly IDictionary<int,Drawing> glyphs=BuildGlyphs();

        private sealed class Particle
        {
            internal Drawing Shape;
            internal Point Key, Origin;
            internal double Queued, Start=-1, Drift;
        }

        public void Add(int key,double now)
        {
            Drawing glyph;
            if (!glyphs.TryGetValue(key,out glyph)) return;
            if (active.Count==9) active.RemoveAt(0);
            Point position=Locate(key);
            active.Add(new Particle { Shape=glyph,Key=position,Queued=now,Drift=(position.X-173)*.27 });
        }

        public void Clear() { active.Clear(); }

        public int Draw(DrawingContext draw,double now,double board,double shake)
        {
            int visible=0;
            for (int i=active.Count-1;i>=0;i--)
            {
                Particle p=active[i];
                if (p.Start<0)
                {
                    if (now-p.Queued>SeatBudget) { active.RemoveAt(i); continue; }
                    if (board<.84) continue;
                    double lift=1-board;
                    p.Origin=new Point(p.Key.X+lift*22+shake*.85,p.Key.Y+lift*51+Math.Abs(shake)*.72);
                    p.Start=now;
                }
                double t=(now-p.Start)/Life;
                if (t>=1) { active.RemoveAt(i); continue; }
                double rise=1-Math.Pow(1-t,1.45);
                double opacity=(t<.54 ? 1 : Math.Pow((1-t)/.46,1.48));
                double scale=.81+.26*Math.Sin(Math.Min(1,t*4)*Math.PI*.5)-.12*t;
                double x=p.Origin.X+p.Drift*rise;
                double y=p.Origin.Y-61*rise;
                draw.PushOpacity(opacity);
                draw.PushTransform(new MatrixTransform(scale,0,0,scale,x,y));
                draw.DrawDrawing(p.Shape);
                if (t<.43)
                {
                    draw.PushOpacity(1-t/.43);
                    draw.DrawEllipse(Glow,null,new Point(-8-t*12,6-t*7),1.8,1.8);
                    draw.DrawEllipse(Gold,null,new Point(9+t*12,2-t*13),1.35,1.35);
                    draw.Pop();
                }
                draw.Pop();
                draw.Pop();
                visible++;
            }
            return visible;
        }

        private static Point Locate(int key)
        {
            if (key==32) return new Point(170,283);
            string[] rows={ "1234567890","QWERTYUIOP","ASDFGHJKL","ZXCVBNM" };
            for (int row=0;row<rows.Length;row++)
            {
                int col=rows[row].IndexOf((char)key);
                if (col>=0) return new Point(170+(col-(rows[row].Length-1)*.5)*10.7,268+row*4.3);
            }
            return new Point(170,277);
        }

        private static IDictionary<int,Drawing> BuildGlyphs()
        {
            var map=new Dictionary<int,Drawing>();
            foreach(char c in "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789 ") map[c]=Make(c==' ' ? "Space" : c.ToString());
            return map;
        }

        private static Drawing Make(string text)
        {
            var typeface=new Typeface(new FontFamily("Segoe UI"),FontStyles.Normal,FontWeights.Bold,FontStretches.Normal);
            var label=new FormattedText(text,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,typeface,
                                         text.Length>1 ? 13 : 19,Cream,1);
            Geometry outline=label.BuildGeometry(new Point(-label.Width*.5,-label.Height*.8));
            var drawing=new DrawingGroup();
            using (DrawingContext draw=drawing.Open())
                draw.DrawGeometry(Cream,new Pen(Forest,1.8) { LineJoin=PenLineJoin.Round },outline);
            drawing.Freeze();
            return drawing;
        }
    }
}
