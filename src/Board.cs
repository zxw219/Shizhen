using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Shizhen
{
    // Frame and marks are always stored in original image pixels, independent of monitor DPI.
    internal sealed class Board : FrameworkElement
    {
        enum Gesture { None, Select, Resize, Paint, Erase, Move, Reshape, Pan }
        readonly BitmapSource image;
        readonly bool desktop;
        readonly Rect area;
        readonly SelectionLayer selection;
        Rect background=Rect.Empty;
        bool frameChanged;
        History history;
        Page pending;
        Gesture gesture;
        Grip grip;
        Point anchor;
        readonly List<Point> path = new List<Point>();
        Vector offset;
        Vector oldOffset;
        double zoom = 1;
        double scale = 1;
        Point origin;
        public Action Changed = delegate { };
        public Action Selected = delegate { };
        public Action DoubleClick = delegate { };
        public Action<Point, string> TypeHere = delegate { };
        public Action<Point> Picked = delegate { };
        public Tool Tool;
        public Color Color = Color.FromRgb(241, 70, 69);
        public double Weight = 4;
        public double ToolbarWidth;
        public bool Pick, Crop;
        public readonly List<Rect> Windows = new List<Rect>();
        internal Rect[] Masks=new Rect[0];
        Rect hover = Rect.Empty;
        Point? cycledAt;
        public int Active = -1;
        public bool Busy { get { return gesture != Gesture.None; } }
        public bool Marking { get { return gesture==Gesture.Paint || gesture==Gesture.Erase || gesture==Gesture.Move || gesture==Gesture.Reshape; } }
        public Tool StyledTool { get { return Active>=0?Current.Items[Active].Tool:Tool; } }
        public bool HasWidth { get { var t=StyledTool; return t!=Tool.Pointer && t!=Tool.Highlighter && t!=Tool.Cover && t!=Tool.Eraser; } }
        public bool CanUndo { get { return history.CanUndo; } }
        public bool CanRedo { get { return history.CanRedo; } }
        public Page Current { get { return pending ?? history.Now; } }
        public bool Ready { get { return !Current.Frame.IsEmpty; } }
        public double Scale { get { return scale; } }
        public bool Desktop { get { return desktop; } }
        public BitmapSource Image { get { return image; } }

        public Board(BitmapSource pixels,bool desktop) : this(pixels,desktop,Photos.Bounds(pixels)) { }

        // A recording board has no still image. Only its marks appear over the live region.
        public Board(Size extent) : this(null,true,new Rect(extent)) { Tool=Tool.Pen; }

        Board(BitmapSource pixels,bool desktop,Rect extent)
        {
            image = pixels;
            this.desktop = desktop;
            area = extent;
            if(desktop && pixels!=null)
            {
                // Desktop placement already maps one capture pixel to one display pixel.
                RenderOptions.SetBitmapScalingMode(this,BitmapScalingMode.NearestNeighbor);
                AddVisualChild(selection=new SelectionLayer());
            }
            history = new History(new Page(desktop && pixels!=null ? Rect.Empty : area));
            Focusable = true;
            Cursor = desktop ? Cursors.Cross : Cursors.Arrow;
            SizeChanged += (s, e) => UpdateView();
            LostMouseCapture += (s, e) => { if (Busy) Cancel(); };
        }

        public Point View(Point point) { return origin + (point - new Point()) * scale; }
        public Rect View(Rect rect) { return new Rect(View(rect.TopLeft), View(rect.BottomRight)); }

        public Point ImagePoint(Point p)
        {
            Vector v = (p - origin) / scale;
            var pixel=new Point(Math.Round(v.X),Math.Round(v.Y));
            return area.Contains(pixel)?pixel:Layout.Limit(pixel,area);
        }

        void UpdateView()
        {
            if (ActualWidth <= 0 || ActualHeight <= 0) return;
            double pad = desktop ? 0 : 64;
            double topSpace = desktop ? 0 : 46;
            double bottomSpace = desktop ? 0 : (ActualWidth < ToolbarWidth+20 ? 145 : 103);
            double fit = Math.Min(Math.Max(1, ActualWidth - pad) / area.Width,
                                  Math.Max(1, ActualHeight - topSpace - bottomSpace) / area.Height);
            scale = desktop ? fit : Math.Min(1, fit) * zoom;
            double dx = (ActualWidth - area.Width * scale) / 2;
            double dy = (ActualHeight - area.Height * scale) / 2;
            if (dy >= 0 && !desktop) dy = Math.Max(0, dy + (topSpace-bottomSpace)*.5);
            offset.X = Layout.Clamp(offset.X, Math.Min(0, dx), Math.Max(0, -dx));
            offset.Y = Layout.Clamp(offset.Y, Math.Min(0, dy), Math.Max(0, -dy));
            origin = new Point(dx + offset.X, dy + offset.Y);
            Refresh();
        }

        protected override int VisualChildrenCount { get { return selection==null?0:1; } }
        protected override Visual GetVisualChild(int index)
        {
            if(index!=0 || selection==null) throw new ArgumentOutOfRangeException("index");
            return selection;
        }

        bool Bare { get { return selection!=null && Current.Items.Count==0; } }
        bool ShowGrips { get { return Ready && !Busy && !Pick && !Crop && Tool==Tool.Pointer; } }
        Rect VisibleFrame { get { return !Ready && !Busy?hover:Current.Frame; } }

        protected override Size ArrangeOverride(Size size)
        {
            if(Bare)
            {
                var frame=VisibleFrame;
                selection.Update(View(area),frame.IsEmpty?frame:View(frame),ShowGrips);
            }
            else if(selection!=null) selection.Clear();
            if(frameChanged) { frameChanged=false; Changed(); }
            return size;
        }

        void Redraw()
        {
            if(Bare && background==View(area)) InvalidateArrange();
            else InvalidateVisual();
        }

        public void Refresh() { frameChanged=false; Redraw(); Changed(); }

        public void ResetView()
        {
            zoom = 1; offset = new Vector(); UpdateView();
        }

        public double PixelScale
        {
            get
            {
                var source=PresentationSource.FromVisual(this);
                return scale*(source==null?1:source.CompositionTarget.TransformToDevice.M11);
            }
        }

        public void ActualPixels()
        {
            if (desktop || Busy) return;
            ZoomAt(new Point(ActualWidth/2,ActualHeight/2),zoom/PixelScale);
        }

        internal void ZoomAt(Point cursor,double target)
        {
            if (desktop || Busy) return;
            // A 30,000 px scroll can require much more than 16x to reach native pixels.
            double next=Layout.Clamp(target,Math.Min(1,zoom/PixelScale),Math.Max(16,4*zoom/PixelScale));
            double ratio=next/zoom;
            var centered=new Point((ActualWidth-area.Width*scale*ratio)/2,(ActualHeight-area.Height*scale*ratio)/2);
            offset=cursor-(cursor-origin)*ratio-centered;
            zoom=next;
            UpdateView();
        }

        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            if (Busy) return;
            if(desktop && !Ready && Windows.Count!=0)
            {
                CycleWindow(e.GetPosition(this),e.Delta<0?1:-1);
                e.Handled=true; return;
            }
            if (Ready && HasWidth && Keyboard.Modifiers==ModifierKeys.Control)
            {
                ChangeWeight(e.Delta>0?1:-1); e.Handled=true; return;
            }
            if (desktop) return;
            ZoomAt(e.GetPosition(this),zoom*(e.Delta>0?1.2:1/1.2));
            e.Handled=true;
        }

        protected override void OnRender(DrawingContext dc)
        {
            if(Bare)
            {
                background=View(area);
                if(image.Format!=PixelFormats.Bgr32 || background!=new Rect(RenderSize))
                    dc.DrawRectangle(Ui.Dark,null,new Rect(RenderSize));
                dc.DrawImage(image,background);
                return;
            }
            background=Rect.Empty;
            dc.DrawRectangle(image==null ? Brushes.Transparent : Ui.Dark, null, new Rect(RenderSize));
            dc.PushTransform(new TranslateTransform(origin.X, origin.Y));
            dc.PushTransform(new ScaleTransform(scale, scale));
            dc.PushClip(new RectangleGeometry(area));
            var page = Current;
            if(image==null)
            {
                page.DrawShade(dc);
                foreach(var item in page.Items) item.Draw(dc);
                foreach(var region in Masks) dc.DrawRectangle(Brushes.Black,null,region);
                dc.Pop(); dc.Pop(); dc.Pop();
                DrawSelection(dc,page);
                return;
            }
            Photos.Draw(dc, image, page);
            Rect frame = VisibleFrame;
            SelectionLayer.Dim(dc,area,frame);
            dc.Pop(); dc.Pop(); dc.Pop();
            if (frame.IsEmpty) return;
            Rect box = View(frame);
            dc.DrawRectangle(null,SelectionLayer.Rim,box);
            dc.DrawRectangle(null,SelectionLayer.Edge,box);
            if(ShowGrips) SelectionLayer.Handles(dc,box);
            DrawSelection(dc,page);
        }

        void DrawSelection(DrawingContext dc,Page page)
        {
            if (Active >= 0 && Active < page.Items.Count)
            {
                var active = page.Items[Active];
                var r = Rect.Inflate(View(active.Bounds), 5, 5);
                dc.DrawRectangle(null, new Pen(Brushes.White, 2), r);
                dc.DrawRectangle(null, new Pen(Ui.Ink, 1) { DashStyle = DashStyles.Dash }, r);
                if(active.Segment || active.Scalable)
                {
                    var grips=active.Segment ? active.Points : new[] {active.Bounds.TopLeft,active.Bounds.BottomRight,active.Bounds.TopRight,active.Bounds.BottomLeft};
                    foreach(var pt in grips) dc.DrawEllipse(Ui.White,new Pen(Ui.Accent,1.5),View(pt),4,4);
                }
            }
        }

        void Start(Gesture type, Point p)
        {
            gesture = type; anchor = p;
            pending = history.Now.Copy();
            if (IsVisible) CaptureMouse();
            Refresh();
        }

        protected override void OnMouseDown(MouseButtonEventArgs e)
        {
            if (Busy) return;
            Focus();
            PointerDown(e.GetPosition(this),e.ChangedButton,e.ClickCount,Keyboard.IsKeyDown(Key.Space));
        }

        internal void PointerDown(Point screen,MouseButton button,int clicks,bool space)
        {
            if (!desktop && (button == MouseButton.Middle || space))
            {
                oldOffset = offset; Start(Gesture.Pan, screen); return;
            }
            if (button != MouseButton.Left || !View(area).Contains(screen)) return;
            Point p = ImagePoint(screen);
            if (Pick) { Picked(p); return; }
            if (Crop) { Start(Gesture.Select,p); return; }
            if(!Ready) HoverWindow(p);
            var frame = Current.Frame;
            if (Ready && Tool != Tool.Pointer)
            {
                if (!frame.Contains(p)) return;
                Active = -1;
                if (Tool == Tool.Text) { TypeHere(p, ""); return; }
                if(Tool==Tool.Eraser)
                {
                    Start(Gesture.Erase,p);
                    if(pending.Erase(p,p,8/scale)) Refresh();
                    return;
                }
                path.Clear(); path.Add(p);
                Start(Gesture.Paint, p);
                if(Tool==Tool.Pen) Drag(screen,false);
                return;
            }
            if(Active>=0)
            {
                grip=Current.Items[Active].Handle(p,7/scale);
                if(grip!=Grip.None) { Start(Gesture.Reshape,p); return; }
            }
            grip = image==null?Grip.Move:Layout.Hit(frame, p, 6 / scale);
            int index = grip == Grip.Move ? Current.Hit(p, 5 / scale) : -1;
            Active = index;
            if (index >= 0)
            {
                var item = Current.Items[index];
                if (item.Tool != Tool.Cover) Color = item.Color;
                Weight = item.Weight;
                if (item.Tool == Tool.Text && clicks > 1)
                {
                    TypeHere(item.Points[0], item.Text); return;
                }
                Start(Gesture.Move, p);
            }
            else if (image==null) Refresh(); // Live annotations can move, the recording frame cannot.
            else if (grip == Grip.None) Start(Gesture.Select, p);
            else if (clicks > 1 && grip == Grip.Move) DoubleClick();
            else Start(Gesture.Resize, p);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            PointerMove(e.GetPosition(this), (Keyboard.Modifiers & ModifierKeys.Shift)!=0);
        }

        void HoverWindow(Point p)
        {
            if(cycledAt.HasValue && (p-cycledAt.Value).Length*scale<12 && hover.Contains(p)) return;
            cycledAt=null;
            Rect target=Rect.Empty;
            foreach(Rect window in Windows)
                if(window.Contains(p)) { target=window; break; }
            if(target!=hover) { hover=target; Redraw(); }
        }

        internal void CycleWindow(Point screen,int step)
        {
            if(Busy || Ready) return;
            var p=ImagePoint(screen);
            HoverWindow(p);
            var candidates=Windows.Where(r=>r.Contains(p)).Distinct().ToArray();
            if(candidates.Length<2) return;
            int index=Array.IndexOf(candidates,hover);
            hover=candidates[(index+candidates.Length+Math.Sign(step))%candidates.Length];
            cycledAt=p;
            Redraw();
        }

        internal void PointerMove(Point screen,bool shift=false)
        {
            if (Busy) { Drag(screen,shift); return; }
            var p = ImagePoint(screen);
            if(!Ready && Windows.Count>0) HoverWindow(p);
            var hit = image==null?Grip.Move:Layout.Hit(Current.Frame, p, 6 / scale);
            if (Active>=0)
            {
                var handle=Current.Items[Active].Handle(p,7/scale);
                if(handle!=Grip.None) hit=handle;
            }
            if (Crop || Pick || Tool != Tool.Pointer) Cursor = Cursors.Cross;
            else switch (hit)
            {
                case Grip.None: Cursor = Cursors.Cross; break;
                case Grip.Move: Cursor = image==null && Current.Hit(p,5/scale)<0 ? Cursors.Arrow : Cursors.SizeAll; break;
                case Grip.North: case Grip.South: Cursor = Cursors.SizeNS; break;
                case Grip.East: case Grip.West: Cursor = Cursors.SizeWE; break;
                case Grip.West | Grip.North: case Grip.East | Grip.South: Cursor = Cursors.SizeNWSE; break;
                default: Cursor = Cursors.SizeNESW; break;
            }
        }

        void Drag(Point screen,bool shift)
        {
            Point p = ImagePoint(screen);
            if (gesture == Gesture.Pan)
            {
                offset = oldOffset + (screen - anchor);
                UpdateView(); return;
            }
            if (gesture==Gesture.Select || gesture==Gesture.Resize)
            {
                if(gesture==Gesture.Select && shift) p=Layout.Constrain(Tool.Box,anchor,p,area);
                var rect=gesture==Gesture.Select?new Rect(anchor,p):Layout.Resize(history.Now.Frame,grip,p-anchor,area);
                if(rect.Width<1 || rect.Height<1) rect=Rect.Empty;
                if(rect==pending.Frame) return;
                pending.Frame=rect;
                // Keep the exact latest rectangle for release, but lay out the badge only once per frame.
                if(!frameChanged) { frameChanged=true; Redraw(); }
                return;
            }
            var before=history.Now;
            if (gesture==Gesture.Reshape)
            {
                Mark old=before.Items[Active];
                pending.Items[Active]=p==anchor?old:old.Stretch(grip,p-anchor,before.Frame);
            }
            if (gesture == Gesture.Move)
            {
                Mark old = before.Items[Active];
                var delta = Layout.Limit(p,before.Frame) - anchor;
                if (delta.LengthSquared < 1) pending.Items[Active] = old;
                else pending.Items[Active]=old.Move(delta,before.Frame);
            }
            if(gesture==Gesture.Erase)
            {
                p=Layout.Limit(p,before.Frame);
                if(anchor!=p && pending.Erase(anchor,p,8/scale)) Refresh();
                anchor=p;
                return;
            }
            if (gesture == Gesture.Paint)
            {
                p = Layout.Limit(p, before.Frame);
                if (shift) p=Layout.Constrain(Tool,anchor,p,before.Frame);
                Point[] points;
                string label = null;
                if (Tool == Tool.Pen)
                {
                    int last=path.Count-1;
                    if(p==path[last] && pending.Items.Count>before.Items.Count) return;
                    if(p!=path[last])
                    {
                        // Discard only redundant straight-line samples, preserving corners and reversals.
                        if(last>0 && Vector.CrossProduct(path[last]-path[last-1],p-path[last])==0 &&
                           (path[last]-path[last-1])*(p-path[last])>0) path[last]=p;
                        else path.Add(p);
                    }
                    points=path.ToArray();
                }
                else if (Tool == Tool.Step)
                {
                    points = new[] {p};
                    label = (1 + before.Items.Count(m => m.Tool == Tool.Step)).ToString();
                }
                else points=new[] {anchor,p};
                if(pending.Items.Count>before.Items.Count) pending.Items.RemoveAt(pending.Items.Count-1);
                if (Tool == Tool.Step || Tool==Tool.Pen || ((Tool == Tool.Arrow || Tool==Tool.Line) && p != anchor) ||
                    (p.X != anchor.X && p.Y != anchor.Y))
                    pending.Items.Add(new Mark(Tool, points, Color, Weight, label).FitLabel(before.Frame));
            }
            Refresh();
        }

        protected override void OnMouseUp(MouseButtonEventArgs e)
        {
            if (!Busy || (gesture != Gesture.Pan && e.ChangedButton != MouseButton.Left)) return;
            PointerUp(e.GetPosition(this),(Keyboard.Modifiers & ModifierKeys.Shift)!=0);
        }

        internal void PointerUp(Point screen,bool shift=false)
        {
            if (!Busy) return;
            Drag(screen,shift);
            var next = pending;
            var action = gesture;
            var old = history.Now;
            if (action==Gesture.Select && old.Frame.IsEmpty && !hover.IsEmpty &&
                (ImagePoint(screen)-anchor).Length<4 && hover.Contains(anchor))
                next.Frame=hover;
            Crop=false;
            End();
            if (!next.Frame.IsEmpty && (next.Frame != old.Frame || !next.Items.SequenceEqual(old.Items)))
            {
                var previous = old.Frame.IsEmpty;
                if (previous) history = new History(next);
                else history.Commit(next);
                if (action == Gesture.Select && previous) Selected();
            }
            Refresh();
        }

        void End()
        {
            gesture = Gesture.None; pending = null;
            if (IsMouseCaptured) ReleaseMouseCapture();
        }

        public void Cancel()
        {
            if (gesture == Gesture.Pan) { offset = oldOffset; UpdateView(); }
            End();
            Active = -1; Pick = Crop = false; Tool = Tool.Pointer; Refresh();
        }

        public void Use(Tool tool)
        {
            if (Busy) return;
            Tool = tool; Pick = Crop = false; Active = -1; Refresh();
        }

        public bool EnterText(Point point, string value,double width=0,bool fit=false)
        {
            if (Busy || !Ready || String.IsNullOrWhiteSpace(value)) return false;
            if(Active>=0 && history.Now.Items[Active].Tool!=Tool.Text) return false;
            var page = history.Now.Copy();
            double wrap=!fit && width>0?Math.Min(width,page.Frame.Width):page.Frame.Width;
            double size=Weight;
            Mark mark;
            do
            {
                mark=new Mark(Tool.Text,new[]{point},Color,size,value,wrap).FitLabel(page.Frame);
                if(page.Frame.Contains(mark.Bounds)) break;
                if(!fit || size<=1) return false;
                size--;
            } while(true);
            if (Active >= 0)
            {
                if(page.Items[Active].Text==value && !fit) { Use(Tool.Pointer); return true; }
                page.Items[Active] = mark;
            }
            else page.Items.Add(mark);
            history.Commit(page); Use(Tool.Pointer);
            return true;
        }

        public void ChangeWeight(int by)
        {
            if(HasWidth) SetStyle(Color,Layout.Clamp(Weight+by,1,24));
        }

        public void SetStyle(Color color, double width)
        {
            if(Busy || Color==color && Weight==width || Active>=0 && StyledTool==Tool.Cover) return;
            if (Active >= 0)
            {
                var page = history.Now.Copy();
                Mark old = page.Items[Active];
                var updated=new Mark(old.Tool, old.Points, color, width, old.Text,old.WrapWidth).FitLabel(page.Frame);
                if(old.Tool==Tool.Text && !page.Frame.Contains(updated.Bounds)) return;
                page.Items[Active]=updated;
                history.Commit(page);
            }
            Color = color; Weight = width;
            Refresh();
        }

        public void Remove()
        {
            if (Active < 0 || Busy) return;
            var page = history.Now.Copy();
            bool renumber=page.Items[Active].Tool==Tool.Step;
            page.Items.RemoveAt(Active);
            if (renumber) page.Renumber();
            history.Commit(page);
            Active = -1; Refresh();
        }

        public void Duplicate()
        {
            if (Busy || Active<0) return;
            var page=history.Now.Copy();
            Mark item=page.Items[Active];
            double step=12;
            Vector offset = new Vector(item.Bounds.Right+step>page.Frame.Right?-step:step,
                item.Bounds.Bottom+step>page.Frame.Bottom?-step:step);
            page.Items.Add(item.Move(offset,page.Frame));
            if(item.Tool==Tool.Step) page.Renumber();
            Active=page.Items.Count-1;
            history.Commit(page); Refresh();
        }

        public void Nudge(Vector delta)
        {
            if (Busy || !Ready) return;
            var page = history.Now.Copy();
            if (Active >= 0) page.Items[Active] = page.Items[Active].Move(delta,page.Frame);
            else page.Frame = Layout.Move(page.Frame, delta, area);
            history.Commit(page); Refresh();
        }

        public void Edge(Grip edge, bool expand)
        {
            if (!Ready || Busy) return;
            Vector delta = edge==Grip.North ? new Vector(0,-1) : edge==Grip.South ? new Vector(0,1) :
                edge==Grip.West ? new Vector(-1,0) : new Vector(1,0);
            Frame(Layout.Resize(Current.Frame,edge,expand?delta:-delta,area));
        }

        public void Frame(Rect r)
        {
            if (Busy || r.IsEmpty || !area.Contains(r) || r.Width < 1 || r.Height < 1) return;
            var next = history.Now.Copy(); next.Frame = r;
            if (!Ready) history = new History(next);
            else if(r!=history.Now.Frame) history.Commit(next);
            Use(Tool.Pointer);
        }

        public void Solidify()
        {
            if(Busy || !Ready) return;
            var page=history.Now.Copy();
            for(int i=0;i<page.Items.Count;i++)
            {
                var item=page.Items[i];
                if(item.Tool==Tool.Mosaic && item.Bounds.IntersectsWith(page.Frame))
                    page.Items[i]=new Mark(Tool.Cover,item.Points,Colors.Black,item.Weight);
            }
            history.Commit(page);
            Use(Tool.Pointer);
        }

        public void ClearMarks()
        {
            if(Busy || Current.Items.Count==0) return;
            history.Commit(new Page(Current.Frame));
            Active=-1; Refresh();
        }

        public void Rewind(bool redo)
        {
            if (Busy) return;
            if (redo) history.Redo(); else history.Undo();
            Active = -1; Refresh();
        }
    }
}
