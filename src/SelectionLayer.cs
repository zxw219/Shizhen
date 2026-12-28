using System;
using System.Windows;
using System.Windows.Media;

namespace Shizhen
{
    // Keep the captured bitmap untouched. Replacing one drawing covering the entire
    // display would also dirty every pixel of the software-rendered background.
    internal sealed class SelectionLayer : ContainerVisual
    {
        internal static readonly Brush Shade=Ui.Paint("#870C0F23");
        internal static readonly Pen Edge=Stroke(Ui.Paint("#655EFF"),2), Rim=Stroke(Brushes.White,3);
        const int Tile=192;
        readonly DrawingVisual[] sides=new DrawingVisual[4];
        readonly DrawingVisual handles=new DrawingVisual();
        Rect viewport=Rect.Empty,previous=Rect.Empty;
        bool grips;

        static Pen Stroke(Brush brush,int width)
        {
            var pen=new Pen(brush,width) {StartLineCap=PenLineCap.Square,EndLineCap=PenLineCap.Square};
            pen.Freeze();
            return pen;
        }

        public void Clear()
        {
            if(viewport.IsEmpty) return;
            Children.Clear();
            previous=viewport=Rect.Empty;
            grips=false;
        }

        public void Update(Rect area,Rect box,bool showGrips)
        {
            bool rebuild=area!=viewport;
            if(!rebuild && box==previous && grips==showGrips) return;
            if(rebuild) Clear();
            if(rebuild || box!=previous)
            {
                int index=0;
                for(double y=area.Top;y<area.Bottom;y+=Tile)
                for(double x=area.Left;x<area.Right;x+=Tile)
                {
                    var tile=new Rect(x,y,Math.Min(Tile,area.Right-x),Math.Min(Tile,area.Bottom-y));
                    var cut=Rect.Intersect(tile,box);
                    if(rebuild)
                    {
                        var part=new DrawingVisual();
                        // Adjacent translucent tiles must meet without hairlines at fractional DPI.
                        RenderOptions.SetEdgeMode(part,EdgeMode.Aliased);
                        Children.Add(part);
                    }
                    var visual=(DrawingVisual)Children[index++];
                    if(!rebuild && cut==Rect.Intersect(tile,previous)) continue;
                    using(var dc=visual.RenderOpen()) Dim(dc,tile,cut);
                }
                if(rebuild)
                {
                    for(int i=0;i<sides.Length;i++) Children.Add(sides[i]=new DrawingVisual());
                    Children.Add(handles);
                    viewport=area;
                }
                Line(0,box.TopLeft,box.TopRight,box.IsEmpty);
                Line(1,box.TopRight,box.BottomRight,box.IsEmpty);
                Line(2,box.BottomRight,box.BottomLeft,box.IsEmpty);
                Line(3,box.BottomLeft,box.TopLeft,box.IsEmpty);
            }
            if(rebuild || grips || showGrips)
                using(var dc=handles.RenderOpen()) if(showGrips) Handles(dc,box);
            previous=box;
            grips=showGrips;
        }

        void Line(int index,Point start,Point end,bool empty)
        {
            using(var dc=sides[index].RenderOpen())
            {
                if(empty) return;
                dc.DrawLine(Rim,start,end);
                dc.DrawLine(Edge,start,end);
            }
        }

        internal static void Dim(DrawingContext dc,Rect area,Rect cut)
        {
            if(cut.IsEmpty || cut.Width<=0 || cut.Height<=0) { dc.DrawRectangle(Shade,null,area); return; }
            if(cut.Top>area.Top) dc.DrawRectangle(Shade,null,new Rect(area.TopLeft,new Point(area.Right,cut.Top)));
            if(cut.Bottom<area.Bottom) dc.DrawRectangle(Shade,null,new Rect(new Point(area.Left,cut.Bottom),area.BottomRight));
            if(cut.Left>area.Left) dc.DrawRectangle(Shade,null,new Rect(area.Left,cut.Top,cut.Left-area.Left,cut.Height));
            if(cut.Right<area.Right) dc.DrawRectangle(Shade,null,new Rect(cut.Right,cut.Top,area.Right-cut.Right,cut.Height));
        }

        internal static void Handles(DrawingContext dc,Rect box)
        {
            for(int x=0;x<=2;x++)
            for(int y=0;y<=2;y++)
            {
                if(x==1 && y==1 || x==1 && box.Width<40 || y==1 && box.Height<40) continue;
                dc.DrawRoundedRectangle(Brushes.White,Edge,
                    new Rect(box.X+x*box.Width/2-3.5,box.Y+y*box.Height/2-3.5,7,7),2,2);
            }
        }
    }
}
