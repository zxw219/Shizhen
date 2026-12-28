using System;
using System.Linq;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Shizhen
{
    internal sealed partial class FrameGrabber
    {
        static partial void CheckTestSurface(Rect bounds) { Smoke.GuardSample(bounds); }
    }

    static partial class Smoke
    {
        static IntPtr owner;
        static Rect allowed=Rect.Empty;
        static int samples;
        static volatile int failAfter;

        internal static void GuardSample(Rect bounds)
        {
            if (owner==IntPtr.Zero || !allowed.Contains(bounds))
                throw new InvalidOperationException("Tests may only grab the synthetic test window.");
            CheckFixture(owner,bounds);
            int number=System.Threading.Interlocked.Increment(ref samples);
            if(failAfter!=0 && number>failAfter)
                throw new System.ComponentModel.Win32Exception(31,"Injected capture device loss");
        }
        [StructLayout(LayoutKind.Sequential)]
        struct NativePoint { public int X,Y; }
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(NativePoint point);

        [StructLayout(LayoutKind.Sequential)]
        struct WinBounds { public int Left,Top,Right,Bottom; }
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h,out WinBounds result);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h,int index);

        static void CheckFixture(IntPtr hwnd,Rect region)
        {
            for(int x=0;x<region.Width;x+=4)
            for(int y=0;y<region.Height;y+=4)
                if (WindowFromPoint(new NativePoint {X=(int)region.Left+x,Y=(int)region.Top+y})!=hwnd)
                    throw new InvalidOperationException("Fixture partially hidden, skipping capture.");
        }

        static async Task WaitForCapture(CaptureStrip strip,Func<bool> ready)
        {
            for(int i=0;i<130 && !ready() && strip.IsVisible;i++) await Task.Delay(50);
            if (strip.Failure!=null) throw strip.Failure;
            Check(ready(),"capture strip did not reach expected state");
        }

        static async Task TestControls(Image scene,int fullHeight,Rect bounds,bool movie)
        {
            string file=movie?Path.Combine(Out,"run-"+Guid.NewGuid().ToString("N")+".mp4"):null;
            var strip=new CaptureStrip(bounds,movie?new Recording { Path=file,Sources=Sound.System|Sound.Microphone,Pointer=false }:null);
            var pause=strip.pause;
            var finish=strip.finish;
            scene.Source=Strip(0,fullHeight);
            samples=0;
            strip.Show();
            Exception failure=null;
            try
            {
                if(movie) ((Button)strip.tools.Actions.Children[0]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await WaitForCapture(strip,()=>System.Threading.Volatile.Read(ref samples)>=(movie?4:1) && pause.IsEnabled);
                if(movie) ((Button)strip.tools.Actions.Children[0]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                pause.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Task.Delay(140);
                int frozen=System.Threading.Volatile.Read(ref samples);
                if (movie)
                {
                    strip.tools.Toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await Task.Delay(160);
                    Check(strip.tools.Painting && strip.tools.Ink.IsVisible,"live palette opens over fixture");
                    var board=strip.tools.Ink.Canvas;
                    board.Use(Tool.Box);
                    board.SetStyle(Colors.Magenta,11);
                    Draw(board,new Point(24,24),new Point(165,110));
                    Check(strip.tools.Ink.Frame!=null,"committed pen published before resuming");
                    board.ClearMarks();
                    Check(strip.tools.Ink.Frame==null,"clearing while paused has no stale frame");
                    board.Rewind(false);
                    Check(strip.tools.Ink.Frame!=null,"undo immediately visible on resume");
                    strip.tools.SetPainting(false);
                    await Task.Delay(100);
                    Check(strip.tools.Ink.Frame!=null && !strip.tools.Painting,"annotation retained in pointer mode");
                    CheckFixture(owner,bounds);
                }
                scene.Source=Strip(60,fullHeight);
                await Task.Delay(410);
                Check(frozen==System.Threading.Volatile.Read(ref samples),"pause must stop new samples");
                pause.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await WaitForCapture(strip,()=>System.Threading.Volatile.Read(ref samples)>=frozen+(movie?4:1));
                await Task.Delay(160);
                if(movie)
                {
                    strip.tools.Ink.Canvas.ClearMarks();
                    Check(strip.tools.Ink.Frame==null,"no stale frame after live clear");
                    await Task.Delay(250);
                }
                finish.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await WaitForCapture(strip,()=>!strip.IsVisible);
                if (movie)
                {
                    Check(strip.Saved && new FileInfo(file).Length>512,"recording completed");
                    var probe=DecodeFixture(file,"-map 0:v:0 -vf crop=2:2:24:60 -pix_fmt bgr24 -f rawvideo");
                    int frames=probe.Length/12,painted=0;
                    for(int frame=0;frame<frames;frame++)
                    {
                        int i=frame*12;
                        bool magenta=probe[i]>195 && probe[i+1]<45 && probe[i+2]>195;
                        if(magenta) painted++;
                        if(frame==0 || frame==frames-1) Check(!magenta,"no marks before drawing or after clearing");
                    }
                    Check(painted>=3 && frames>=12 && frames<45,"live pen on resumed frames, pause excluded");
                    CheckSilentTrack(file,frames);
                    Console.WriteLine("Decoded MP4: "+painted+" of "+frames+" frames marked, silent test track in sync.");
                    using(var input=File.OpenRead(file))
                    {
                        byte[] data=new byte[8];
                        Check(input.Read(data,0,8)==8 && System.Text.Encoding.ASCII.GetString(data,4,4)=="ftyp","MP4 file header");
                    }
                }
                else Check(strip.Result!=null && strip.Result.PixelHeight==230,"controller scroll captured new rows");
                Console.WriteLine((movie?"MP4":"Scroll")+" controller: pause, resume and finish passed.");
            }
            catch(Exception ex) { failure=ex; }
            try
            {
                if (strip.IsVisible) { strip.Finish(); await WaitForCapture(strip,()=>!strip.IsVisible); }
                if(failure!=null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
            }
            finally { if (movie && File.Exists(file)) File.Delete(file); }
        }

        static async Task TestInterruptedRecording(Rect bounds)
        {
            string path=Path.Combine(Out,Guid.NewGuid().ToString("N")+".mp4");
            var strip=new CaptureStrip(bounds,new Recording {Path=path,Sources=Sound.System,Pointer=false});
            try
            {
                samples=0;
                failAfter=6;
                strip.Show();
                await WaitForCapture(strip,()=>!strip.IsVisible);
                Check(strip.Saved && !String.IsNullOrEmpty(strip.Warning) && File.Exists(path),"capture loss salvaged the available clip");
                var data=DecodeFixture(path,"-map 0:v:0 -vf crop=2:2:30:60 -pix_fmt bgr24 -f rawvideo");
                Check(data.Length>=6*12,"previous frames preserved after injected loss");
                CheckSilentTrack(path,data.Length/12);
                Console.WriteLine("Injected capture interruption: existing audio and video finalized.");
            }
            finally
            {
                failAfter=0;
                if(strip.IsVisible) strip.Finish();
                if(File.Exists(path)) File.Delete(path);
            }
        }

        // Strictly limit the captured rectangle to our own synthetic surface.
        static void TestWindows()
        {
            if (Array.IndexOf(Environment.GetCommandLineArgs(),"--windows-test")<0) return;
            Console.WriteLine("Default endpoint metadata only. Speaker="+AudioInput.Available(Sound.System)+", microphone="+AudioInput.Available(Sound.Microphone));
            using(var bitmap=new System.Drawing.Bitmap(110,110,System.Drawing.Imaging.PixelFormat.Format32bppRgb))
            using(var surface=System.Drawing.Graphics.FromImage(bitmap))
            {
                surface.Clear(System.Drawing.Color.MediumBlue);
                FrameGrabber.DrawPointer(surface,System.Windows.Forms.Cursors.Arrow.Handle,25,25);
                surface.Flush();
                int different=0;
                for(int y=0;y<110;y++)
                for(int x=0;x<110;x++)
                    if (bitmap.GetPixel(x,y).ToArgb()!=System.Drawing.Color.MediumBlue.ToArgb()) different++;
                Check(different>12 && different<10000,"visible pointer on a synthetic frame");
            }
            var color=Color.FromRgb(30,74,197);
            var fixture=new Window { Title="拾帧测试画布",WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,
                ShowActivated=false, ShowInTaskbar=false, Topmost=true, WindowStartupLocation=WindowStartupLocation.CenterScreen,
                Width=412,Height=286,Background=new SolidColorBrush(color),
                Content=Ui.Box(new SolidColorBrush(color),0,Ui.Label("    拾帧   /   本地取色测试",18,Ui.White,true)) };
            Exception problem=null;
            var loop=new DispatcherFrame();
            fixture.Loaded+=async (s,e)=>{
                try
                {
                    fixture.UpdateLayout();
                    await Task.Delay(500);
                    IntPtr hwnd=new WindowInteropHelper(fixture).Handle;
                    owner=hwnd;
                    var p=fixture.PointToScreen(new Point(24,24));
                    var bounds=new Rect(Math.Round(p.X),Math.Round(p.Y),140,98);
                    allowed=bounds;
                    var captured=Local.Capture(bounds);
                    Check(captured.PixelWidth==140 && captured.PixelHeight==98,"physical dimensions");
                    var measured=Photos.Pixel(captured,65,15);
                    Check(measured==color,"GDI color mismatch "+measured);
                    Console.WriteLine("Own-window pixel match: "+measured);
                    var reference=new Pin(captured) {ShowActivated=false,Opacity=.8};
                    reference.Show();
                    try
                    {
                        reference.Align(bounds);
                        await Task.Delay(180);
                        var h=new WindowInteropHelper(reference).Handle;
                        WinBounds box;
                        Check(GetWindowRect(h,out box) && box.Left==bounds.X && box.Top==bounds.Y &&
                            box.Right-box.Left==bounds.Width && box.Bottom-box.Top==bounds.Height,"physical pin alignment");
                        Check(reference.Opacity==.5 && (GetWindowLong(h,-20)&0x20)!=0,"click-through enabled");
                        CheckFixture(hwnd,bounds);
                        reference.Pass(false);
                        Check(reference.Opacity==.8 && (GetWindowLong(h,-20)&0x20)==0,"opacity and interaction restored");
                    }
                    finally { reference.Close(); }
                    Console.WriteLine("Pin alignment and hit testing passed.");
                    var ink=new InkLayer(bounds);
                    try
                    {
                        ink.Paint(true);
                        await Task.Delay(200);
                        var h=new WindowInteropHelper(ink).Handle;
                        WinBounds box;
                        Check(GetWindowRect(h,out box) && box.Left==bounds.X && box.Top==bounds.Y &&
                            box.Right-box.Left==bounds.Width && box.Bottom-box.Top==bounds.Height,"physical ink alignment");
                        Check((GetWindowLong(h,-20)&0x20)==0,"paint accepts input");
                        Check(WindowFromPoint(new NativePoint{X=(int)bounds.X+20,Y=(int)bounds.Y+20})==h,"transparent area takes pointer when drawing");
                        Draw(ink.Canvas,new Point(4,40),new Point(130,40));
                        ink.Paint(false);
                        await Task.Delay(200);
                        Check(!ink.Canvas.Busy && ink.Frame!=null && (GetWindowLong(h,-20)&0x20)!=0,"ink ready and click-through");
                        CheckFixture(hwnd,bounds);
                        using(var pixels=new FrameGrabber(bounds))
                        {
                            var before=Photos.Pixel(pixels.NextImage(),130,40);
                            Console.WriteLine("Ink layer excluded="+ink.Excluded+", base pixel="+before);
                            var raw=pixels.NextPixels();
                            ink.Frame.Blend(raw);
                            int pixel=((int)bounds.Width*40+130)*4;
                            Check(raw[pixel+2]>225 && raw[pixel]<90,"opaque ink in recorded pixels");
                            Check(before==color,"recording sees clean base through overlay");
                        }
                    }
                    finally { ink.Close(); }
                    var scene=new Image { Stretch=Stretch.Fill };
                    RenderOptions.SetBitmapScalingMode(scene,BitmapScalingMode.NearestNeighbor);
                    fixture.Content=scene;
                    var full=fixture.PointToScreen(new Point(fixture.ActualWidth,fixture.ActualHeight))-fixture.PointToScreen(new Point(0,0));
                    bounds.Width=221; bounds.Height=170;
                    allowed=bounds;
                    LongShot scroll=null;
                    var animate=Array.IndexOf(Environment.GetCommandLineArgs(),"--video")>=0;
                    string moviePath=Path.Combine(Out,"native-"+Guid.NewGuid().ToString("N")+".gif");
                    using(var video=animate?new Movie(moviePath,221,170,12):null)
                    using(var source=new FrameGrabber(bounds))
                    {
                        foreach(int row in new[]{0,56,107,137})
                        {
                            scene.Source=Strip(row,(int)Math.Round(full.Y));
                            fixture.UpdateLayout();
                            await Task.Delay(220);
                            var screen=source.NextImage();
                            if(video!=null)
                            {
                                var data=new byte[221*170*4];
                                screen.CopyPixels(data,221*4,0);
                                video.Write(data);
                            }
                            if (row==0) scroll=new LongShot(screen);
                            else Check(scroll.Append(screen)==Joined.Added,"live sampled scroll at row "+row);
                        }
                        if(video!=null) video.Finish();
                    }
                    if(animate)
                    {
                        try
                        {
                            using(var input=File.OpenRead(moviePath))
                            {
                                var gif=new GifBitmapDecoder(input,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);
                                Check(gif.Frames.Count==4 && gif.Frames[0].PixelWidth==221,"native motion frame count");
                                Check(Photos.Pixel(gif.Frames[0],100,105)!=Photos.Pixel(gif.Frames[3],100,105),"native motion decoded");
                                Console.WriteLine("GIF round trip: 4 different native samples.");
                            }
                        }
                        finally { File.Delete(moviePath); }
                    }
                    Check(scroll.Result().PixelHeight==307,"real window scroll seam");
                    Console.WriteLine("Native scroll: 4 samples, 170 -> 307 rows.");
                    var origin=Local.Capture(bounds);
                    var editor=new Editor(origin,bounds,Job.Compare);
                    var canvas=(Board)((Grid)editor.Content).Children[0];
                    Rect reported=Rect.Empty;
                    BitmapSource clipped=null;
                    editor.Output=(img,mode,area)=>{ if (mode==Finish.Compare) { reported=area; clipped=img; } };
                    editor.Show();
                    try
                    {
                        await Task.Delay(120);
                        Check(Math.Abs(canvas.PixelScale-1)<.01,"on-screen pixel scaling "+canvas.PixelScale);
                        Draw(canvas,new Point(30,22),new Point(184,131));
                        Check(reported==new Rect(bounds.X+30,bounds.Y+22,154,109),"native crop coordinates");
                        Check(!editor.IsVisible && Photos.Pixel(clipped,4,4)==Photos.Pixel(origin,34,26),"native overlay finish");
                        Console.WriteLine("Overlay selection: 154 x 109 with correct source pixel.");
                    }
                    finally { if(editor.IsVisible) editor.Close(); }
                    await TestControls(scene,(int)Math.Round(full.Y),bounds,false);
                    if (animate)
                    {
                        await TestControls(scene,(int)Math.Round(full.Y),bounds,true);
                        await TestInterruptedRecording(bounds);
                    }
                }
                catch(Exception ex){ problem=ex; }
                finally { owner=IntPtr.Zero; allowed=Rect.Empty; fixture.Close(); loop.Continue=false; }
            };
            fixture.Show();
            Dispatcher.PushFrame(loop);
            if(problem!=null) throw problem;
            var home = new Home(true);
            var handle=new WindowInteropHelper(home).EnsureHandle();
            Check(handle!=IntPtr.Zero,"native host");
            var defaults=new Options();
            bool registered=Local.RegisterHotKey(handle,344,defaults.Flags(0),defaults.Code(0));
            try { Check(!Local.RegisterHotKey(handle,345,defaults.Flags(0),defaults.Code(0)),"hotkey clash"); }
            finally { if(registered) Local.UnregisterHotKey(handle,344); home.Close(); }
        }
    }
}
