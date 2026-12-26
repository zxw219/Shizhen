using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Shizhen
{
    internal enum Tool { Pointer, Box, Oval, Arrow, Line, Pen, Highlighter, Eraser, Step, Text, Mosaic, Cover, Spotlight }

    internal sealed class Mark
    {
        public readonly Tool Tool;
        public readonly Point[] Points, StrokePath;
        public readonly Color Color;
        public readonly double Weight;
        public readonly string Text;
        public readonly double WrapWidth;
        public readonly Rect Bounds;
        bool Dot { get { return Tool==Tool.Pen && Points.Length==1; } }
        readonly Geometry shape;
        readonly FormattedText formatted;
        readonly Brush brush;

        public Mark(Tool tool, Point[] points, Color color, double weight, string text = null,double wrapWidth=0)
        {
            Tool = tool;
            Points = points;
            Color = color;
            Weight = weight;
            Text = text;
            WrapWidth=wrapWidth;
            Point a = points[0], b = points[points.Length - 1];
            Rect r = new Rect(a, b);
            brush = new SolidColorBrush(tool == Tool.Cover ? Color.FromRgb(23, 26, 37) : color);
            if (tool == Tool.Highlighter) brush.Opacity = .38;
            brush.Freeze();

            switch (tool)
            {
                case Tool.Line:
                case Tool.Pen:
                    StrokePath=points;
                    shape = Dot ? new EllipseGeometry(a,weight/2,weight/2) : Stroke(points);
                    break;
                case Tool.Arrow:
                    Vector along = b - a;
                    double size = Math.Min(along.Length * .42, 6 + Weight * 3);
                    if (size > 0) along.Normalize();
                    Vector across = new Vector(-along.Y, along.X) * size * .46;
                    Point tail = b - along * size;
                    StrokePath=new [] { a, b, tail + across, b, tail - across };
                    shape=Stroke(StrokePath);
                    break;
                case Tool.Step:
                    bool light=Color.R*.213+Color.G*.715+Color.B*.072>155;
                    formatted = Typeset(text, 13 + weight, light?Ui.Ink:Ui.White);
                    double radius = Math.Max(10 + weight, formatted.Width / 2 + 5);
                    shape = new EllipseGeometry(a, radius, radius);
                    break;
                case Tool.Text:
                    formatted = Typeset(text, 14 + 2 * weight, brush);
                    if (WrapWidth>0) formatted.MaxTextWidth=WrapWidth;
                    shape = new RectangleGeometry(new Rect(a.X, a.Y, formatted.WidthIncludingTrailingWhitespace, formatted.Height));
                    break;
                case Tool.Oval:
                    shape = new EllipseGeometry(r);
                    break;
                default:
                    if (tool == Tool.Cover || tool==Tool.Spotlight)
                        r = new Rect(new Point(Math.Floor(r.X), Math.Floor(r.Y)), new Point(Math.Ceiling(r.Right), Math.Ceiling(r.Bottom)));
                    shape = new RectangleGeometry(r);
                    break;
            }
            shape.Freeze();
            Bounds = shape.Bounds;
        }

        static FormattedText Typeset(string value, double size, Brush brush)
        {
            return new FormattedText(value, System.Globalization.CultureInfo.CurrentUICulture,
                FlowDirection.LeftToRight, new Typeface(new FontFamily("Microsoft YaHei UI, Segoe UI"),
                FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), size, brush, 1.0);
        }

        static Geometry Stroke(Point[] points)
        {
            var path = new StreamGeometry();
            using (var c = path.Open())
            {
                c.BeginFigure(points[0], false, false);
                for (int i = 1; i < points.Length; ++i)
                    c.LineTo(points[i], true, true);
            }
            return path;
        }

        public Mark Shift(Vector delta)
        {
            return new Mark(Tool, Points.Select(p => p + delta).ToArray(), Color, Weight, Text,WrapWidth);
        }

        public Mark Move(Vector delta,Rect frame)
        {
            if(frame.Contains(Bounds))
                delta=Layout.Move(Bounds,delta,frame).TopLeft-Bounds.TopLeft;
            return delta.LengthSquared==0?this:Shift(delta).FitLabel(frame);
        }

        public Mark FitLabel(Rect frame)
        {
            if ((Tool!=Tool.Text && Tool!=Tool.Step) || frame.Contains(Bounds)) return this;
            var fit=Layout.Move(Bounds,new Vector(),frame);
            return Shift(fit.TopLeft-Bounds.TopLeft);
        }

        public bool Segment { get { return Tool==Tool.Arrow || Tool==Tool.Line; } }
        public bool Scalable { get { return Tool==Tool.Box || Tool==Tool.Oval || Tool==Tool.Cover || Tool==Tool.Mosaic || Tool==Tool.Highlighter || Tool==Tool.Spotlight; } }

        public Grip Handle(Point p, double radius)
        {
            if (Segment)
            {
                if ((p-Points[0]).Length<=radius) return Grip.West;
                if ((p-Points[1]).Length<=radius) return Grip.East;
            }
            if (!Scalable) return Grip.None;
            var where=Layout.Hit(Bounds,p,radius);
            return where==Grip.Move?Grip.None:where;
        }

        public Mark Stretch(Grip grip,Vector delta,Rect limits)
        {
            if (Segment)
            {
                int i=grip==Grip.West?0:1;
                Point[] ends=(Point[])Points.Clone();
                ends[i]=Layout.Limit(ends[i]+delta,limits);
                return ends[0]==ends[1]?this:new Mark(Tool,ends,Color,Weight);
            }
            if(!Scalable) return this;
            var r=Layout.Resize(Bounds,grip,delta,limits);
            return new Mark(Tool,new[]{ r.TopLeft,r.BottomRight },Color,Weight);
        }

        public bool Hits(Point p, double reach)
        {
            if (Dot) return (p-Points[0]).Length<=Weight/2+reach;
            if (Tool==Tool.Text || Tool==Tool.Step || Tool==Tool.Cover || Tool==Tool.Mosaic || Tool==Tool.Highlighter)
                return Rect.Inflate(Bounds, reach, reach).Contains(p);
            if(!Rect.Inflate(Bounds,reach+Weight/2,reach+Weight/2).Contains(p)) return false;
            return shape.StrokeContains(new Pen(brush, Weight + 2 * reach) { StartLineCap=PenLineCap.Round, EndLineCap=PenLineCap.Round },p);
        }

        BitmapSource sampled;
        DrawingGroup patch;
        Rect sampleArea;
        Mark[] sampleCovers;

        public void Pixelate(DrawingContext dc,BitmapSource source,Page page)
        {
            var box=Rect.Intersect(Bounds,page.Frame);
            if (box.IsEmpty || box.Width<1 || box.Height<1) return;
            var covers=page.Items.Where(m=>m.Tool==Tool.Cover && m.Bounds.IntersectsWith(box)).ToArray();
            if (source!=sampled || sampleArea!=box || !covers.SequenceEqual(sampleCovers))
            {
                int w=(int)Math.Max(1,Math.Round(box.Width/(Weight*3)));
                int h=(int)Math.Max(1,Math.Round(box.Height/(Weight*3)));
                var region=new Int32Rect((int)box.X,(int)box.Y,(int)box.Width,(int)box.Height);
                BitmapSource crop=new CroppedBitmap(source,region);
                // Seal the source at native resolution before a mosaic can sample across a cover edge.
                if(covers.Length!=0)
                {
                    var original=crop;
                    crop=Photos.Render(region.Width,region.Height,ctx=>{
                        ctx.DrawImage(original,Photos.Bounds(original));
                        ctx.PushTransform(new TranslateTransform(-region.X,-region.Y));
                        foreach(var cover in covers) cover.Draw(ctx);
                        ctx.Pop();
                    });
                }
                var small=Photos.Render(w,h,ctx=>{
                    var dst=new Rect(0,0,w,h);
                    ctx.DrawRectangle(Brushes.White,null,dst);
                    ctx.DrawImage(crop,dst);
                });
                patch=new DrawingGroup();
                RenderOptions.SetBitmapScalingMode(patch,BitmapScalingMode.NearestNeighbor);
                patch.Children.Add(new ImageDrawing(small,box));
                patch.Freeze();
                sampled=source; sampleArea=box; sampleCovers=covers;
            }
            dc.DrawDrawing(patch);
        }

        public void Draw(DrawingContext dc)
        {
            if(Dot) { dc.DrawGeometry(brush,null,shape); return; }
            switch (Tool)
            {
                case Tool.Text:
                    dc.DrawText(formatted, Points[0]);
                    break;
                case Tool.Step:
                    dc.DrawGeometry(brush, new Pen(Color==Colors.White?Ui.Ink:Ui.White, 1.5), shape);
                    dc.DrawText(formatted, Points[0] - new Vector(formatted.Width * .5, formatted.Height * .5));
                    break;
                case Tool.Highlighter:
                case Tool.Cover:
                    dc.DrawGeometry(brush, null, shape);
                    break;
                default:
                    dc.DrawGeometry(null, new Pen(brush, Weight) {
                        LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round
                    }, shape);
                    break;
            }
        }
    }

    internal sealed class Page
    {
        public Rect Frame;
        public readonly List<Mark> Items = new List<Mark>();

        public Page(Rect frame) { Frame = frame; }

        public Page Copy()
        {
            var page = new Page(Frame);
            page.Items.AddRange(Items);
            return page;
        }

        // Split the exterior into disjoint rectangles so overlapping spotlights never
        // shade a pixel twice. The image renderer and video compositor share this geometry.
        internal List<Rect> Shade()
        {
            if(Frame.IsEmpty || !Items.Any(m=>m.Tool==Tool.Spotlight)) return null;
            var holes=Items.Where(m=>m.Tool==Tool.Spotlight).Select(m=>Rect.Intersect(m.Bounds,Frame))
                .Where(r=>!r.IsEmpty && r.Width>0 && r.Height>0).OrderBy(r=>r.Left).ToList();
            if(holes.Count==0) return null;
            var rows=new SortedSet<double> { Frame.Top,Frame.Bottom };
            foreach(var hole in holes) { rows.Add(hole.Top); rows.Add(hole.Bottom); }
            var result=new List<Rect>();
            double top=Frame.Top;
            foreach(double bottom in rows)
            {
                if(bottom==top) continue;
                double x=Frame.Left;
                foreach(var hole in holes)
                {
                    if(hole.Top>top || hole.Bottom<=top || hole.Right<=x) continue;
                    if(hole.Left>x) result.Add(new Rect(x,top,hole.Left-x,bottom-top));
                    x=hole.Right;
                }
                if(x<Frame.Right) result.Add(new Rect(x,top,Frame.Right-x,bottom-top));
                top=bottom;
            }
            return result;
        }

        public void DrawShade(DrawingContext dc)
        {
            var shade=Shade();
            if(shade==null) return;
            var mask=new GeometryGroup {FillRule=FillRule.Nonzero};
            foreach(var box in shade) mask.Children.Add(new RectangleGeometry(box));
            dc.DrawGeometry(Ui.Paint("#80000000"),null,mask);
        }

        public void Renumber()
        {
            int next=1;
            for(int i=0;i<Items.Count;i++)
            {
                var item=Items[i];
                if(item.Tool!=Tool.Step) continue;
                string label=(next++).ToString();
                if(item.Text!=label) Items[i]=new Mark(Tool.Step,item.Points,item.Color,item.Weight,label);
            }
        }

        public List<Rect> Covers()
        {
            var result=new List<Rect>();
            foreach(var item in Items)
            {
                if(item.Tool!=Tool.Cover && item.Tool!=Tool.Mosaic) continue;
                var bounds=Rect.Intersect(item.Bounds,Frame);
                if(bounds.IsEmpty || bounds.Width<1 || bounds.Height<1) continue;
                bounds.Offset(-Frame.X,-Frame.Y);
                result.Add(bounds);
            }
            return result;
        }

        // Sweep between delivered pointer samples so a fast drag still catches thin lines.
        public bool Erase(Point from,Point to,double radius)
        {
            Vector delta=to-from;
            var path=Rect.Inflate(new Rect(from,to),radius,radius);
            int samples=Math.Max(1,(int)Math.Ceiling(delta.Length/radius));
            bool erased=false,renumber=false;
            for(int i=Items.Count-1;i>=0;i--)
            {
                Mark mark=Items[i];
                if(mark.Tool==Tool.Cover || mark.Tool==Tool.Mosaic ||
                    !path.IntersectsWith(Rect.Inflate(mark.Bounds,mark.Weight,mark.Weight))) continue;
                for(int j=0;j<=samples;j++)
                {
                    if(!mark.Hits(from+delta*((double)j/samples),radius)) continue;
                    Items.RemoveAt(i); erased=true;
                    if(mark.Tool==Tool.Step) renumber=true;
                    break;
                }
            }
            if(renumber) Renumber();
            return erased;
        }

        public int Hit(Point point, double radius)
        {
            for (int i = Items.Count - 1; i >= 0; --i)
                if (Items[i].Hits(point, radius)) return i;
            return -1;
        }
    }

    // Each committed change stores only the selection and immutable mark references.
    internal sealed class History
    {
        readonly List<Page> steps = new List<Page>();
        int current;
        public History(Page initial) { steps.Add(initial); }
        public Page Now { get { return steps[current]; } }
        public bool CanUndo { get { return current > 0; } }
        public bool CanRedo { get { return current + 1 < steps.Count; } }

        public void Commit(Page page)
        {
            if(page.Frame==Now.Frame && page.Items.SequenceEqual(Now.Items)) return;
            if (CanRedo) steps.RemoveRange(current + 1, steps.Count - current - 1);
            steps.Add(page);
            if (steps.Count > 100) steps.RemoveAt(0);
            current = steps.Count - 1;
        }

        public Page Undo() { if (CanUndo) --current; return Now; }
        public Page Redo() { if (CanRedo) ++current; return Now; }
    }
}
