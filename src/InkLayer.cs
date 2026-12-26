using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Shizhen
{
    // A frozen set of pre-multiplied pixels, independent of monitor DPI and mouse hit testing.
    // Rebuilt only on a drawing change. The recording thread never touches the WPF visual.
    internal sealed class InkFrame
    {
        readonly Stamp[] strokes;
        readonly List<Rect> shade;
        readonly Rect frame;

        public static InkFrame From(Page page,InkFrame previous=null)
        {
            if(page.Items.Count==0) return null;
            return new InkFrame(page,previous);
        }

        InkFrame(Page page,InkFrame previous)
        {
            frame=page.Frame;
            shade=page.Shade();
            strokes=new Stamp[page.Items.Count];
            for(int i=0;i<strokes.Length;i++)
            {
                var mark=page.Items[i];
                var former=previous!=null && previous.frame==frame && previous.strokes.Length>i?
                    previous.strokes[i]:null;
                strokes[i]=former!=null && former.Mark==mark?former:new Stamp(mark,frame);
            }
        }

        public void Blend(byte[] destination)
        {
            if(shade!=null)
            {
                int h=(int)frame.Height;
                if(destination.Length>=8000000 && Environment.ProcessorCount>=4)
                    System.Threading.Tasks.Parallel.For(0,4,i=>Darken(destination,i*h/4,(i+1)*h/4));
                else Darken(destination,0,h);
            }
            foreach(var stroke in strokes) stroke.Blend(destination);
        }

        void Darken(byte[] destination,int top,int bottom)
        {
            foreach(var box in shade)
            {
                int last=Math.Min(bottom,(int)Math.Ceiling(box.Bottom));
                for(int y=Math.Max(top,(int)box.Top);y<last;y++)
                {
                    int start=(y*(int)frame.Width+(int)box.Left)*4;
                    int end=start+(int)box.Width*4;
                    for(int p=start;p<end;p+=4)
                    {
                        destination[p]>>=1; destination[p+1]>>=1; destination[p+2]>>=1;
                    }
                }
            }
        }

        sealed class Stamp
        {
            public readonly Mark Mark;
            readonly int left,top,width,height,stride;
            readonly byte[] pixels;
            readonly List<Run> runs;
            struct Run { public int At,Length; }

            public Stamp(Mark mark,Rect frame)
            {
                Mark=mark;
                bool tint=mark.Tool==Tool.Highlighter;
                var box=Rect.Intersect(frame,tint?mark.Bounds:Rect.Inflate(mark.Bounds,mark.Weight+2,mark.Weight+2));
                if(box.IsEmpty || box.Width<=0 || box.Height<=0) return;
                left=(int)Math.Floor(box.X); top=(int)Math.Floor(box.Y);
                width=(int)Math.Ceiling(box.Right)-left;
                height=(int)Math.Ceiling(box.Bottom)-top;
                stride=(int)frame.Width*4;
                // A live highlighter is an integer-aligned rectangle of a single translucent color.
                tint=tint && box==new Rect(left,top,width,height);
                if(tint)
                {
                    var bgra=new byte[4];
                    Render(new Int32Rect(left,top,1,1)).CopyPixels(bgra,4,0);
                    pixels=new byte[768];
                    for(int c=0;c<3;c++)
                        for(int value=0;value<256;value++) pixels[c*256+value]=Over(bgra[c],bgra[3],value);
                    return;
                }
                // A diagonal line crossing a 4K screen only needs its visible runs in memory.
                runs=new List<Run>();
                var scratch=new byte[Math.Min(16,height)*width*4];
                using(var packed=new System.IO.MemoryStream())
                {
                    // A single raster origin keeps antialiasing stable on long diagonals.
                    // Axis-aligned frames can be rendered as four narrow edges.
                    var full=Mark.StrokePath==null?null:Render(new Int32Rect(left,top,width,height));
                    foreach(var part in Pieces())
                    {
                        var image=full??Render(part);
                        int x=full==null?0:part.X-left,offset=full==null?0:part.Y-top;
                        int pitch=part.Width*4;
                        for(int y=0;y<part.Height;y+=16)
                        {
                            int rows=Math.Min(16,part.Height-y);
                            image.CopyPixels(new Int32Rect(x,offset+y,part.Width,rows),scratch,pitch,0);
                            for(int j=0;j<rows;j++)
                            {
                                int row=j*pitch,end=row+pitch,i=row;
                                while(i<end)
                                {
                                    while(i<end && scratch[i+3]==0) i+=4;
                                    if(i==end) break;
                                    int from=i;
                                    while(i<end && scratch[i+3]!=0) i+=4;
                                    runs.Add(new Run { At=(part.Y+y+j)*stride+part.X*4+from-row,Length=i-from });
                                    packed.Write(scratch,from,i-from);
                                }
                            }
                        }
                    }
                    pixels=packed.ToArray();
                }
            }

            System.Windows.Media.Imaging.BitmapSource Render(Int32Rect part)
            {
                return Photos.Render(part.Width,part.Height,dc=>{
                    dc.PushTransform(new TranslateTransform(-part.X,-part.Y));
                    Mark.Draw(dc);
                    dc.Pop();
                });
            }

            // Do not allocate a full 4K surface just to paint a few rows along a border.
            IEnumerable<Int32Rect> Pieces()
            {
                int pad=(int)Math.Ceiling(Mark.Weight)+2;
                int edge=2*pad;
                if(width*height<400000 || Math.Min(width,height)<=edge*2 ||
                   (Mark.Tool!=Tool.Box && Mark.Tool!=Tool.Spotlight && Mark.StrokePath==null))
                {
                    yield return new Int32Rect(left,top,width,height);
                    yield break;
                }
                if(Mark.StrokePath==null)
                {
                    yield return new Int32Rect(left,top,width,edge);
                    yield return new Int32Rect(left,top+height-edge,width,edge);
                    yield return new Int32Rect(left,top+edge,edge,height-2*edge);
                    yield return new Int32Rect(left+width-edge,top+edge,edge,height-2*edge);
                    yield break;
                }

                // Clip each segment to the band, including the arrowhead and round caps.
                var path=Mark.StrokePath;
                int band=Math.Max(160,(height+15)/16);
                for(int y=top;y<top+height;y+=band)
                {
                    int end=Math.Min(y+band,top+height);
                    double x1=left+width,x2=left;
                    for(int i=1;i<path.Length;i++)
                    {
                        Point a=path[i-1],b=path[i];
                        if(a.Y>b.Y) { var swap=a; a=b; b=swap; }
                        if(b.Y<y-pad || a.Y>end+pad) continue;
                        double slope=b.Y==a.Y?0:(b.X-a.X)/(b.Y-a.Y);
                        double start=a.X+Math.Max(0,y-pad-a.Y)*slope;
                        double finish=b.X-Math.Max(0,b.Y-end-pad)*slope;
                        x1=Math.Min(x1,Math.Min(start,finish)-pad);
                        x2=Math.Max(x2,Math.Max(start,finish)+pad);
                    }
                    int l=Math.Max(left,(int)Math.Floor(x1)),r=Math.Min(left+width,(int)Math.Ceiling(x2));
                    if(l<r) yield return new Int32Rect(l,y,r-l,end-y);
                }
            }

            static byte Over(int value,int alpha,int background)
            {
                return (byte)Math.Min(255,value+(background*(255-alpha)+127)/255);
            }

            public void Blend(byte[] destination)
            {
                if(pixels==null) return;
                if(runs==null)
                {
                    for(int y=0;y<height;y++)
                    {
                        int start=(top+y)*stride+left*4;
                        for(int d=start;d<start+width*4;d+=4)
                        {
                            destination[d]=pixels[destination[d]];
                            destination[d+1]=pixels[256+destination[d+1]];
                            destination[d+2]=pixels[512+destination[d+2]];
                        }
                    }
                    return;
                }
                int i=0;
                foreach(var run in runs)
                    for(int d=run.At;d<run.At+run.Length;d+=4,i+=4)
                    {
                        int alpha=pixels[i+3];
                        for(int c=0;c<3;c++) destination[d+c]=Over(pixels[i+c],alpha,destination[d+c]);
                    }
            }
        }
    }

    internal sealed class InkLayer : Window
    {
        readonly Rect bounds;
        readonly DispatcherTimer render=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(28) };
        readonly Border outline=new Border {BorderThickness=new Thickness(1.4),IsHitTestVisible=false};
        public readonly Board Canvas;
        public volatile InkFrame Frame;
        public bool Excluded { get; private set; }
        public Action LeavePen=delegate { };
        public Action<Exception> Failed=delegate { };

        public InkLayer(Rect area,Recording settings=null)
        {
            bounds=area;
            Title="拾帧 · 录制画笔";
            WindowStyle=WindowStyle.None; ResizeMode=ResizeMode.NoResize;
            AllowsTransparency=true; ShowInTaskbar=false; Topmost=true; ShowActivated=false;
            WindowStartupLocation=WindowStartupLocation.Manual;
            Background=Brushes.Transparent;
            Canvas=new Board(bounds.Size) { Focusable=false,Weight=7 };
            if(settings!=null)
            {
                settings.CheckExtent(area.Size);
                Canvas.Masks=settings.Masks;
                Canvas.Current.Items.AddRange(settings.InitialMarks);
                Frame=InkFrame.From(Canvas.Current);
            }
            var surface=new Grid();
            surface.Children.Add(Canvas);
            surface.Children.Add(outline);
            Content=surface;
            Canvas.Changed+=()=>{
                if(!Canvas.Busy) Publish();
                else if(!render.IsEnabled) render.Start();
            };
            render.Tick+=(s,e)=>Publish();
            SourceInitialized+=(s,e)=>{
                Local.Place(this,bounds);
                Excluded=Local.Exclude(this);
            };
            MouseRightButtonUp+=(s,e)=>LeavePen();
            PreviewKeyDown+=(s,e)=>{ if(e.Key==Key.Escape) LeavePen(); };
            Closed+=(s,e)=>{ render.Stop(); Frame=null; };
        }

        void Publish()
        {
            render.Stop();
            try { Frame=InkFrame.From(Canvas.Current,Frame); }
            catch(Exception ex) { Failed(ex); }
        }

        public void Indicate(bool paused)
        {
            if(!IsVisible)
            {
                Show();
                Paint(false);
            }
            if(Excluded) outline.BorderBrush=paused?Ui.Paint("#FFC452"):Ui.Paint("#FA465E");
        }

        public void Paint(bool active)
        {
            if(active && !IsVisible) Show();
            if(!IsVisible) return;
            if(Canvas.Busy)
            {
                var tool=Canvas.Tool;
                Canvas.Cancel();
                Canvas.Use(tool);
            }
            // A fully transparent layered window won't receive mouse input on empty pixels.
            Background=active ? Ui.Paint("#01000000") : Brushes.Transparent;
            Local.PassThrough(this,!active,true);
        }
    }
}
