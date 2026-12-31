using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Shizhen
{
    static partial class Smoke
    {
        static void TestCaptureSurface()
        {
            Check(!Photos.LargeSurface(511,512) && Photos.LargeSurface(512,512),"small captures skip section setup");
            bool rejected=false;
            try { Photos.OpaqueSurface(32768,2,(p,s)=>{ throw new InvalidOperationException(); }); }
            catch(ArgumentException) { rejected=true; }
            Check(rejected,"validate before allocating or exposing native memory");

            var original=FrameGrabber.Still(1031,583,g=>{
                g.Clear(System.Drawing.Color.Red);
                g.FillRectangle(System.Drawing.Brushes.MediumPurple,23,41,1001,509);
                g.FillRectangle(System.Drawing.Brushes.Blue,312,156,1,1);
            });
            var crop=Photos.Flatten(original,new Page(new Rect(23,41,1001,509)));
            var copy=System.Threading.Tasks.Task.Run(()=>Photos.Copy(crop)).GetAwaiter().GetResult();
            // The writer, mapping handle and temporary view must not be needed by frozen images.
            GC.Collect(); GC.WaitForPendingFinalizers();
            Check(Photos.Pixel(original,0,0)==Colors.Red && Photos.Pixel(original,1030,582)==Colors.Red,"surface stride and endpoints");
            foreach(var frame in new[]{copy,crop,Local.PastedImage(Local.ImageData(crop))})
            {
                Check(frame.IsFrozen && frame.PixelWidth==1001 && frame.PixelHeight==509 && frame.DpiX==96 &&
                    Photos.Pixel(frame,0,0)==Colors.MediumPurple && Photos.Pixel(frame,1000,508)==Colors.MediumPurple &&
                    Photos.Pixel(frame,289,115)==Colors.Blue,"independent, detached capture with no outside pixels");
            }
            var masked=new Page(Photos.Bounds(copy));
            masked.Items.Add(new Mark(Tool.Cover,new[]{new Point(280,109),new Point(311,151)},Colors.Black,4));
            Check(Photos.Pixel(Photos.Flatten(copy,masked),289,115)==Color.FromRgb(23,26,37),"capture composites normally");
        }

        static void CheckMask(Board board,Rect lit,int dpi)
        {
            board.UpdateLayout();
            int w=board.Image.PixelWidth,h=board.Image.PixelHeight;
            var render=new RenderTargetBitmap(w,h,dpi,dpi,PixelFormats.Pbgra32);
            render.Render(board);
            var pixels=new byte[w*h*4];
            render.CopyPixels(pixels,w*4,0);
            int inner=pixels[0];
            Check(inner>80 && inner<175,"shade visible at "+dpi);
            var margin=lit.IsEmpty?lit:Rect.Inflate(lit,10,10);
            var middle=lit.IsEmpty?lit:Rect.Inflate(lit,-10,-10);
            // Scan all tile joins, including the ones that land between physical pixels.
            for(int y=0;y<h;y++)
            for(int x=0;x<w;x++)
            {
                if(margin.Contains(x,y) && !middle.Contains(x,y)) continue;
                int b=pixels[(y*w+x)*4];
                if(b!=(middle.Contains(x,y)?255:inner))
                    throw new InvalidOperationException("seam or stale selection @ "+dpi+" DPI ("+x+", "+y+") "+b);
            }
        }

        static void TestCopyFlow()
        {
            var image=new FormatConvertedBitmap(Scenery.Landscape(false),PixelFormats.Bgr32,null,0);
            image.Freeze();
            byte[] keyboard=null;
            foreach(bool enter in new[]{true,false})
            {
                var editor=new Editor(image,new Rect(-1200,0,1200,720));
                var root=ArrangeOverlay(editor,Photos.Bounds(image));
                var board=(Board)root.Children[0];
                var chrome=(Canvas)root.Children[1];
                DataObject clipboard=null;
                BitmapSource result=null;
                int writes=0;
                Rect region=Rect.Empty;
                editor.WriteClipboard=pic=>{ writes++; clipboard=Local.ImageData(pic); };
                editor.Output=(pic,mode,area)=>{ if(mode==Finish.Copy) { result=pic; region=area; } };
                Check(!editor.CopyOnEnter(Key.Enter,ModifierKeys.None,false),"nothing to copy before selection");
                var targets=new System.Collections.Generic.List<Rect> {new Rect(60,50,1090,645)};
                if(enter) editor.SetWindows(targets);
                board.PointerDown(new Point(80,65),MouseButton.Left,1,false);
                board.PointerMove(new Point(780,505));
                if(!enter) editor.SetWindows(targets);
                Check(board.Busy && board.Current.Frame==new Rect(80,65,700,440),"late snap targets do not move an active selection");
                Check(editor.CopyOnEnter(Key.Enter,ModifierKeys.None,false) && writes==0,"cannot export a partial drag");
                board.PointerUp(new Point(1120,650));
                root.UpdateLayout();
                var dock=(Border)chrome.Children[0];
                Check(writes==0 && dock.Visibility==Visibility.Visible && dock.DesiredSize.Height<=50 &&
                    Math.Abs(Canvas.GetLeft(dock)+dock.DesiredSize.Width-1120)<1 && Canvas.GetTop(dock)==658,
                    "release shows one row below the bottom right even with only 60 px available");
                if(enter) Preview(root,"selection",1200,720);
                var row=((StackPanel)dock.Child).Children.OfType<StackPanel>().Single();
                var actions=(StackPanel)row.Children[row.Children.Count-1];
                var copy=(Button)actions.Children[actions.Children.Count-1];
                Check(copy.ToolTip.ToString().Contains("复制") && copy.ActualWidth>=90 &&
                    copy.TranslatePoint(new Point(copy.ActualWidth,0),root).X>1108,"copy target at right edge");
                var tools=(WrapPanel)row.Children[0];
                foreach(var name in new[]{"画笔","文字"})
                {
                    var button=tools.Children.OfType<Button>().Single(b=>b.ToolTip.ToString().StartsWith(name));
                    button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    if(name=="画笔") Draw(board,new Point(210,350),new Point(593,240));
                }
                board.PointerDown(new Point(315,405),MouseButton.Left,1,false);
                var input=chrome.Children.OfType<TextBox>().Single();
                input.Text=String.Join("\n",Enumerable.Repeat("过长的标注",45));
                if(enter) editor.CopyOnEnter(Key.Enter,ModifierKeys.None,false);
                else copy.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(writes==0 && input.Visibility==Visibility.Visible && input.Text.Contains("过长的标注") &&
                    board.Current.Items.Count==1,"overflow preserves the draft and never copies a truncated image");
                input.Text="日落";
                Check(!editor.CopyOnEnter(Key.Enter,ModifierKeys.Shift,false) &&
                    !editor.CopyOnEnter(Key.Enter,ModifierKeys.Control,false) &&
                    !editor.CopyOnEnter(Key.ImeProcessed,ModifierKeys.None,false) &&
                    editor.CopyOnEnter(Key.Enter,ModifierKeys.None,true) && writes==0 && input.Visibility==Visibility.Visible,
                    "keep newline, fit, composition and repeat out of the export path");
                if(enter) Check(editor.CopyOnEnter(Key.Enter,ModifierKeys.None,false),"plain Enter handled");
                else copy.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                editor.CopySelection();
                Check(writes==1 && result!=null && region==new Rect(-1120,65,1040,585) &&
                    result.PixelWidth==1040 && result.PixelHeight==585,"copy once with screen coordinates and exact crop");
                Check(board.Current.Items.Select(m=>m.Tool).SequenceEqual(new[]{Tool.Pen,Tool.Text}) &&
                    board.Current.Items[1].Text=="日落","copy commits pending text with existing marks");
                var pasted=Local.PastedImage(clipboard);
                var pixels=ReadPixels(new FormatConvertedBitmap(pasted,PixelFormats.Bgra32,null,0));
                var expected=ReadPixels(new FormatConvertedBitmap(Photos.Flatten(image,board.Current),PixelFormats.Bgra32,null,0));
                Check(pixels.SequenceEqual(expected),"pasted crop contains only composite pixels");
                if(enter) keyboard=pixels;
                else Check(pixels.SequenceEqual(keyboard),"Enter and copy button agree pixel for pixel");
            }
            var quick=new Editor(image,new Rect(0,0,1200,720),Job.Quick);
            var view=ArrangeOverlay(quick,Photos.Bounds(image));
            BitmapSource direct=null;
            quick.WriteClipboard=pic=>direct=pic;
            Draw((Board)view.Children[0],new Point(21,53),new Point(199,114));
            Check(direct!=null && direct.PixelWidth==178 && direct.PixelHeight==61 &&
                ((Canvas)view.Children[1]).Children.Count==2,"quick mode still copies on release without building a toolbar");
        }

        static void TestDesktopPixels()
        {
            const int w=640,h=360;
            var image=FrameGrabber.Still(w,h,g=>{
                g.Clear(System.Drawing.Color.White);
                for(int x=0;x<w;x+=2) g.FillRectangle(System.Drawing.Brushes.Navy,x,0,1,170);
                for(int y=170;y<h;y+=2) g.FillRectangle(System.Drawing.Brushes.OrangeRed,0,y,w,1);
                g.FillRectangle(System.Drawing.Brushes.White,65,120,400,100);
                g.DrawString("F1  |  x=103   1234567890   拾帧",System.Drawing.SystemFonts.DefaultFont,
                    System.Drawing.Brushes.Black,85,150);
            });
            var expected=new byte[w*h*4];
            image.CopyPixels(expected,w*4,0);
            foreach(int dpi in new[]{96,110,120,144,192})
            {
                var board=new Board(image,true);
                board.Current.Frame=Photos.Bounds(image);
                var size=new Size(w*96.0/dpi,h*96.0/dpi);
                board.Measure(size); board.Arrange(new Rect(size)); board.UpdateLayout();
                var target=new RenderTargetBitmap(w,h,dpi,dpi,PixelFormats.Pbgra32);
                target.Render(board);
                var pixels=new byte[expected.Length];
                target.CopyPixels(pixels,w*4,0);
                // Ignore the outline and resize handles, check every other displayed RGB byte.
                for(int y=12;y<h-12;y++)
                for(int x=12;x<w-12;x++)
                {
                    int i=(y*w+x)*4;
                    if(pixels[i]!=expected[i] || pixels[i+1]!=expected[i+1] || pixels[i+2]!=expected[i+2])
                        throw new InvalidOperationException("desktop resampled at "+x+","+y+" @ "+dpi);
                }
                Check(board.Image==image && board.Ready,"original 1px detail preserved at "+dpi);
            }
        }

        static void TestSelectionLayer()
        {
            TestCaptureSurface();
            TestDesktopPixels();
            TestCopyFlow();
            const int w=1200,h=720;
            byte[] data=new byte[4*w*h];
            for(int i=0;i<data.Length;i++) data[i]=255;
            var image=BitmapSource.Create(w,h,96,96,PixelFormats.Bgr32,null,data,w*4);
            image.Freeze();
            foreach(int dpi in new[]{96,110,120,144,192})
            {
                var board=new Board(image,true);
                var size=new Size(w*96.0/dpi,h*96.0/dpi);
                board.Measure(size); board.Arrange(new Rect(size)); board.UpdateLayout();
                var mask=(SelectionLayer)VisualTreeHelper.GetChild(board,0);
                Check(mask.Children.Count>5 && VisualTreeHelper.GetDrawing(board).Children.Count==1,
                    "background is a single image below independently retained shading");
                CheckMask(board,Rect.Empty,dpi);
                var window=new Rect(73,121,878,376);
                board.Windows.Add(window);
                board.PointerMove(board.View(new Point(200,190)));
                CheckMask(board,window,dpi);
                // InputHitTest skips disconnected visuals. Check the nearest input element for each hit.
                foreach(var at in new[]{board.View(new Point(10,10)),board.View(new Point(410,320))})
                {
                    var hit=VisualTreeHelper.HitTest(board,at);
                    var element=hit==null?null:hit.VisualHit;
                    while(element!=null && !(element is IInputElement)) element=VisualTreeHelper.GetParent(element);
                    Check(element==board && board.IsHitTestVisible,"selection and shade share the board's input surface");
                }
                var a=new Point(1094,622);
                board.PointerDown(board.View(a),MouseButton.Left,1,false);
                int updates=0; board.Changed+=()=>updates++;
                for(int n=0;n<512;n++) board.PointerMove(board.View(new Point(680-n,210+n%11)));
                Check(updates==0 && board.Current.Frame==new Rect(a,new Point(169,215)),
                    "pointer samples update the model without reflowing every sample");
                CheckMask(board,board.Current.Frame,dpi);
                Check(updates==1,"one update per layout pass");
                var b=new Point(94,163);
                board.PointerUp(board.View(b));
                Check(board.Current.Frame==new Rect(a,b),"release point supersedes last movement");
                CheckMask(board,new Rect(a,b),dpi);
                var mid=new Point(412,301);
                board.PointerDown(board.View(mid),MouseButton.Left,1,false);
                board.PointerMove(board.View(mid+new Vector(36,-72)));
                CheckMask(board,new Rect(130,91,1000,459),dpi);
                board.Cancel();
                CheckMask(board,new Rect(a,b),dpi);
                board.Use(Tool.Cover);
                Draw(board,new Point(175,271),new Point(390,401));
                board.UpdateLayout();
                Check(mask.Children.Count==0,"switch to normal renderer for redactions");
                var secured=new RenderTargetBitmap(w,h,dpi,dpi,PixelFormats.Pbgra32);
                secured.Render(board);
                Check(Photos.Pixel(secured,285,320)==Color.FromRgb(23,26,37),"no stale original on top of redaction");
                board.Rewind(false);
                CheckMask(board,new Rect(a,b),dpi);
                board.Crop=true;
                board.PointerDown(board.View(b),MouseButton.Left,1,false);
                board.PointerMove(board.View(new Point(555,509)),true);
                CheckMask(board,board.Current.Frame,dpi);
                board.Cancel();
                CheckMask(board,new Rect(a,b),dpi);
            }
            var editor=new Editor(image,new Rect(-w,0,w,h));
            var root=ArrangeOverlay(editor,Photos.Bounds(image));
            var surface=(Board)root.Children[0];
            var chrome=(Canvas)root.Children[1];
            Check(chrome.Children.Count==2,"initial selection does not construct hidden toolbar, text box or magnifier");
            editor.PrepareTools();
            editor.PrepareTools();
            Check(chrome.Children.Count==3 && chrome.Children[0].Visibility==Visibility.Hidden,
                "idle work prepares exactly one toolbar after the first frame");
            surface.PointerDown(new Point(90,45),MouseButton.Left,1,false);
            surface.PointerMove(new Point(791,427)); root.UpdateLayout();
            Check(chrome.Children.Count==3 && ((TextBlock)((Border)chrome.Children[1]).Child).Text.Contains("701 × 382"),
                "exact size shown during lightweight drag");
            Preview(root,"selection-drag",w,h);
            surface.PointerUp(new Point(805,430)); root.UpdateLayout();
            Check(chrome.Children.Count==3 && chrome.Children[0].Visibility==Visibility.Visible,"toolbar available on release");
            Check(((Border)chrome.Children[1]).Child is StackPanel,"interactive size controls restored");
            Check(editor.Sample(new Point(260,180),true)=="#FFFFFF" && chrome.Children.Count==4,"lazy magnifier available");
            surface.Use(Tool.Cover);
            Draw(surface,new Point(185,150),new Point(354,313));
            Check(editor.Sample(new Point(260,180),true)=="#171A25" && editor.Sample(new Point(260,180),false)=="#171A25",
                "fast sampling never bypasses a privacy cover");
            surface.Rewind(false);
            Check(editor.Sample(new Point(260,180),true)=="#FFFFFF","magnifier refreshes after undo");
            editor.Close();
            var tiny=BitmapSource.Create(2,1,96,96,PixelFormats.Bgr32,null,new byte[]{0,55,231,0,10,200,7,0},8);
            var sample=new Editor(tiny,new Rect(0,0,2,1));
            Check(sample.Sample(new Point(0,0),true)=="#E73700" && sample.Sample(new Point(2,1),false)=="#07C80A",
                "magnifier pads image edges and clamps the last pixel");
            sample.Close();
        }
    }
}
