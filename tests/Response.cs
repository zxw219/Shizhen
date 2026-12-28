using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Shizhen
{
    static partial class Smoke
    {
        static Grid ArrangeOverlay(Editor editor,Rect viewport)
        {
            var root=(Grid)editor.Content;
            root.Measure(viewport.Size);
            root.Arrange(viewport);
            root.UpdateLayout();
            return root;
        }

        // For 0.4 the corresponding startup path is new Home(true).
        // No visible windows, screen reads, hotkeys or live input.
        static void Response(Action<Editor> idle=null)
        {
            var watch=Stopwatch.StartNew();
            Program.Prepare();
            var app=Program.CreateApp(ShutdownMode.OnExplicitShutdown);
            double theme=watch.Elapsed.TotalMilliseconds;
            var home=Program.FirstHome(true);
            double build=watch.Elapsed.TotalMilliseconds;
            Check(home.Dispatcher==app.Dispatcher && home.CheckAccess(),"only the application thread owns Home");
            var content=(FrameworkElement)home.Content;
            var small=new Rect(0,0,932,648);
            content.Measure(small.Size); content.Arrange(small); content.UpdateLayout();
            new RenderTargetBitmap(932,648,96,96,PixelFormats.Pbgra32).Render(content);
            double first=watch.Elapsed.TotalMilliseconds;
            home.Close();

            const int w=3840,h=2160;
            var screen=new Rect(-w,0,w,h);
            var viewport=new Rect(0,0,w,h);
            var data=new byte[(w+1)*h*4];
            for(int i=0;i<(w+1)*h;i++) { data[i*4]=(byte)(i/(w+1)); data[4*i+2]=(byte)i; }
            var fixture=BitmapSource.Create(w+1,h,96,96,PixelFormats.Bgr32,null,data,(w+1)*4);
            fixture.Freeze();
            var source=Photos.Flatten(fixture,new Page(viewport));
            var target=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
            watch.Restart();
            var editor=new Editor(source,screen);
            var root=ArrangeOverlay(editor,viewport);
            double layout=watch.Elapsed.TotalMilliseconds;
            target.Render(root);
            double rendered=watch.Elapsed.TotalMilliseconds;
            Console.WriteLine("Offscreen only. Home first render {0:F2} ms (app {1:F2}, built at {2:F2}).",first,theme,build);
            Console.WriteLine("First 4K overlay {0:F2} ms (layout at {1:F2}). Excludes OS capture and presentation.",rendered,layout);
            if(idle!=null)
            {
                watch.Restart();
                idle(editor);
                root.UpdateLayout();
                Console.WriteLine("After first frame, prepare tools {0,10:F3} ms",watch.Elapsed.TotalMilliseconds);
            }
            var board=(Board)root.Children[0];
            var start=new Point(150,100);
            board.PointerDown(start,MouseButton.Left,1,false);
            int n=0;
            Func<Point> step=()=>new Point(1000+(n++%1800),850+n%900);
            Measure("256 selection moves, no paint",1,()=>{
                for(int i=0;i<256;i++) board.PointerMove(step());
            });
            Measure("Selection, 16 moves + layout",24,()=>{
                for(int i=0;i<16;i++) board.PointerMove(step());
                root.UpdateLayout();
            });
            Measure("4K drag + full software render",2,()=>{
                board.PointerMove(step()); root.UpdateLayout(); target.Render(root);
            });
            var end=new Point(2700,1490);
            watch.Restart();
            board.PointerUp(end);
            root.UpdateLayout();
            Console.WriteLine("First release + toolbar layout    {0,10:F3} ms",watch.Elapsed.TotalMilliseconds);
            Check(board.Current.Frame==new Rect(start,end) && !board.Busy,"last input committed before release");
            editor.Close();
            Measure("Create, drag, release + layout",3,()=>{
                var next=new Editor(source,screen);
                var view=ArrangeOverlay(next,viewport);
                var area=(Board)view.Children[0];
                area.PointerDown(start,MouseButton.Left,1,false);
                for(int i=0;i<16;i++) area.PointerMove(step());
                view.UpdateLayout();
                area.PointerUp(end);
                view.UpdateLayout();
                Check(area.Current.Frame==new Rect(start,end),"warm drag final rectangle");
                next.Close();
            });
            Measure("Warm overlay constructor + close",4,()=>new Editor(source,screen).Close());
            Measure("Warm 4K overlay + layout",3,()=>{
                var next=new Editor(source,screen);
                ArrangeOverlay(next,viewport);
                next.Close();
            });
            Measure("Warm home + layout",2,()=>{
                var next=new Home(true);
                var view=(FrameworkElement)next.Content;
                view.Measure(small.Size); view.Arrange(small); view.UpdateLayout();
                next.Close();
            });
            var gallery=new Home(true);
            var panel=(FrameworkElement)gallery.Content;
            panel.Measure(small.Size); panel.Arrange(small); panel.UpdateLayout();
            var pictures=new BitmapSource[13];
            for(int i=0;i<pictures.Length;i++)
            {
                pictures[i]=Photos.Flatten(source,new Page(new Rect(32+i,13,640,360)));
                if(i<12) gallery.Remember(pictures[i]);
            }
            panel.UpdateLayout();
            int current=12;
            Measure("Add capture to 12-card history",3,()=>{
                gallery.Remember(pictures[current++%pictures.Length]); panel.UpdateLayout();
            });
            gallery.Close();
            Measure("Detach 4K opaque pixels",1,()=>Photos.Flatten(fixture,new Page(viewport)));
            var crop=new Page(new Rect(150,100,1920,1080));
            Measure("1080p crop + clipboard formats",1,()=>Local.ImageData(Photos.Flatten(source,crop)));
            crop.Items.Add(new Mark(Tool.Pen,new[]{new Point(361,479),new Point(732,121)},Colors.Red,5));
            Measure("1080p marked + clipboard formats",1,()=>Local.ImageData(Photos.Flatten(source,crop)));
            GC.KeepAlive(app);
        }
    }
}
