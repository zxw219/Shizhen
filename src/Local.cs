using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Collections.Generic;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Forms = System.Windows.Forms;
using Drawing = System.Drawing;

namespace Shizhen
{
    internal static class Local
    {
        [DllImport("user32.dll", SetLastError = true)]
        static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int w, int h, uint flags);
        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);
        [DllImport("user32.dll")]
        public static extern bool UnregisterHotKey(IntPtr window, int id);
        public const int PenKeyId=303;
        public static bool RegisterPenKey(IntPtr window)
        {
            return RegisterHotKey(window,PenKeyId,0x4006,0x75); // Ctrl + Shift + F6, no repeat
        }

        [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr h, uint affinity);
        [DllImport("user32.dll")] static extern bool EnumWindows(WindowVisitor visitor, IntPtr data);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr window);
        [DllImport("dwmapi.dll")] public static extern int DwmFlush();
        [DllImport("dwmapi.dll", EntryPoint="DwmGetWindowAttribute")]
        static extern int WindowFrame(IntPtr window, int id, out NativeRect rect, int size);
        [DllImport("dwmapi.dll", EntryPoint="DwmGetWindowAttribute")]
        static extern int WindowFlag(IntPtr window, int id, out int value, int size);
        delegate bool WindowVisitor(IntPtr window,IntPtr data);
        struct NativeRect {public int Left,Top,Right,Bottom;}

        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr window,int index);
        [DllImport("user32.dll",SetLastError=true)] static extern int SetWindowLong(IntPtr window,int index,int value);

        public static void PassThrough(Window window,bool pass,bool keepInactive=false)
        {
            const int flags=-20,transparent=0x20;
            IntPtr h=new WindowInteropHelper(window).Handle;
            int old=GetWindowLong(h,flags);
            int next=pass?old|transparent:old&~transparent;
            if(keepInactive) next|=0x08000000; // WS_EX_NOACTIVATE keeps the controls above the pen.
            if(next!=old && SetWindowLong(h,flags,next)==0 && Marshal.GetLastWin32Error()!=0)
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        }

        public static bool Exclude(Window window)
        {
            return Environment.OSVersion.Version.Build>=19041 &&
                   SetWindowDisplayAffinity(new WindowInteropHelper(window).Handle,17);
        }

        // Bounds only. Window titles and process names are not collected.
        public static List<Rect> Candidates(Rect screen)
        {
            var windows=new List<Rect>();
            EnumWindows((h,unused) => {
                int cloaked;
                NativeRect pos;
                if (IsWindowVisible(h) && !IsIconic(h)
                   && (WindowFlag(h,14,out cloaked,4)!=0 || cloaked==0)
                   && WindowFrame(h,9,out pos,16)==0 && pos.Right>pos.Left && pos.Bottom>pos.Top)
                {
                    Rect r=Rect.Intersect(screen,new Rect(pos.Left,pos.Top,pos.Right-pos.Left,pos.Bottom-pos.Top));
                    if (r.Width>=48 && r.Height>=36 && r!=screen)
                    {
                        r.Offset(-screen.X,-screen.Y);
                        windows.Add(r);
                    }
                }
                return true;
            },IntPtr.Zero);
            return windows;
        }

        public static Rect Desktop
        {
            get
            {
                Drawing.Rectangle b = Forms.SystemInformation.VirtualScreen;
                return new Rect(b.Left, b.Top, b.Width, b.Height);
            }
        }

        public static Rect DisplayFor(Rect area)
        {
            var d = Forms.Screen.FromPoint(new Drawing.Point((int)Math.Floor(area.X + area.Width * .5),
                                                             (int)Math.Floor(area.Y + area.Height * .5))).Bounds;
            return new Rect(d.Left, d.Top, d.Width, d.Height);
        }

        public static void Place(Window window, Rect bounds)
        {
            if (!SetWindowPos(new WindowInteropHelper(window).Handle, new IntPtr(-1), (int)bounds.X,
                    (int)bounds.Y, (int)bounds.Width, (int)bounds.Height, 0x0010))
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        }

        public static BitmapSource Capture(Rect bounds)
        {
            if (bounds.IsEmpty || !Desktop.Contains(bounds))
                throw new InvalidOperationException("显示器布局已变化，请重新框选。");
            int w=(int)bounds.Width,h=(int)bounds.Height;
            if(Photos.LargeSurface(w,h))
                return FrameGrabber.Still(w,h,g=>FrameGrabber.CopyScreen(g,bounds));
            using (var frames=new FrameGrabber(bounds)) return frames.NextImage();
        }

        internal static DataObject ImageData(BitmapSource image)
        {
            // Publish both PNG and a white-backed bitmap for older clipboard receivers.
            BitmapSource plain=image;
            if (image.Format!=PixelFormats.Bgr32)
            {
                var bmp = Photos.Render(image.PixelWidth, image.PixelHeight, dc => {
                    dc.DrawRectangle(Brushes.White, null, Photos.Bounds(image));
                    dc.DrawImage(image, Photos.Bounds(image));
                });
                plain = new FormatConvertedBitmap(bmp, PixelFormats.Bgr32, null, 0);
            }
            var content = new DataObject();
            content.SetImage(plain);
            var stream = new MemoryStream();
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(image));
            png.Save(stream);
            stream.Position = 0;
            content.SetData("PNG", stream);
            // The two formats share bytes but each reader gets its own position.
            content.SetData("image/png",new MemoryStream(stream.GetBuffer(),0,(int)stream.Length,false,true));
            return content;
        }

        public static void Copy(BitmapSource image)
        {
            Clipboard.SetDataObject(ImageData(image), true);
        }

        internal static string[] PastedFiles(IDataObject content)
        {
            if(content==null || !content.GetDataPresent(DataFormats.FileDrop,false)) return null;
            var files=content.GetData(DataFormats.FileDrop,false) as string[];
            if(files==null || files.Length==0) return null;
            if(files.Length>Photos.MaxFiles) throw new ArgumentException("一次最多打开 24 张图。");
            // Inspect the full list before opening any file. Only allow drive-qualified
            // image paths, with no UNC prefix or alternate stream.
            foreach(string path in files)
            {
                if(String.IsNullOrEmpty(path) || path.Length<4 || path[1]!=':' || path[2]!='\\' ||
                    Char.ToUpperInvariant(path[0])<'A' || Char.ToUpperInvariant(path[0])>'Z' ||
                    path.IndexOf(':',2)>=0 || !Photos.Extensions.Contains(Path.GetExtension(path),StringComparer.OrdinalIgnoreCase))
                    throw new ArgumentException("请只复制本地图片文件，或在拾帧中使用「打开图片」。");
            }
            return files;
        }

        internal static BitmapSource PastedImage(IDataObject content)
        {
            if (content==null) return null;
            // Prefer real PNG alpha over the opaque fallback for old Windows applications.
            foreach(var format in new[]{"PNG","image/png"})
            {
                if(!content.GetDataPresent(format,false)) continue;
                try
                {
                    object raw=content.GetData(format,false);
                    var bytes=raw as byte[];
                    if(bytes!=null)
                        using(var encoded=new MemoryStream(bytes,false)) return Photos.Decode(encoded);
                    var png=raw as Stream;
                    if (png!=null && png.CanRead)
                    {
                        if (png.CanSeek) png.Position=0;
                        return Photos.Decode(png);
                    }
                }
                catch(Exception ex)
                {
                    // Some applications publish a damaged PNG alongside a valid Windows bitmap.
                    // Dimension checks and allocation failures must never be bypassed here.
                    if(!(ex is FileFormatException || ex is NotSupportedException || ex is IOException || ex is COMException) ||
                        !(format=="PNG" && content.GetDataPresent("image/png",false)) &&
                        !content.GetDataPresent(DataFormats.Bitmap,true)) throw;
                }
            }
            if (!content.GetDataPresent(DataFormats.Bitmap,true)) return null;
            var bitmap=content.GetData(DataFormats.Bitmap,true) as BitmapSource;
            return bitmap==null ? null : Photos.Copy(bitmap);
        }

        public static bool Save(Window owner, BitmapSource image)
        {
            var dialog = new Microsoft.Win32.SaveFileDialog {
                Filter = "PNG 图像|*.png", AddExtension = true, OverwritePrompt = true,
                DefaultExt = ".png", FileName = "拾帧 " + DateTime.Now.ToString("yyyy-MM-dd HHmmss-fff")
            };
            if (dialog.ShowDialog(owner) != true) return false;
            if (!String.Equals(Path.GetExtension(dialog.FileName), ".png", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("请选择 PNG 文件名。");
            Photos.Save(image, dialog.FileName);
            return true;
        }

        public static void Error(Window owner, Exception error)
        {
            string message = error is COMException
                ? "系统正在使用剪贴板或图片组件，请稍后重试。\n" + error.Message : error.Message;
            if (owner.IsVisible) MessageBox.Show(owner, message, "拾帧", MessageBoxButton.OK, MessageBoxImage.Warning);
            else MessageBox.Show(message, "拾帧", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    // Each grabber owns one reusable 32-bit surface for the selected rectangle.
    internal sealed partial class FrameGrabber : IDisposable
    {
        readonly Drawing.Bitmap raw;
        readonly Drawing.Graphics graphics;
        readonly Rect bounds;
        readonly byte[] pixels;
        GCHandle pinned;

        public FrameGrabber(Rect region)
        {
            if (region.IsEmpty || !Local.Desktop.Contains(region))
                throw new InvalidOperationException("显示器布局已变化，请重新选择。");
            int w=(int)region.Width, h=(int)region.Height;
            Photos.Check(w,h);
            bounds=region;
            pixels=new byte[w*h*4]; pinned=GCHandle.Alloc(pixels,GCHandleType.Pinned);
            try
            {
                raw=new Drawing.Bitmap(w,h,4*w,Drawing.Imaging.PixelFormat.Format32bppRgb,pinned.AddrOfPinnedObject());
                graphics=Drawing.Graphics.FromImage(raw);
            }
            catch { Dispose(); throw; }
        }

        [StructLayout(LayoutKind.Sequential)]
        struct CursorInfo { public int Size,Flags; public IntPtr Handle; public Drawing.Point Position; }
        [StructLayout(LayoutKind.Sequential)]
        struct IconInfo { public int Icon,HotX,HotY; public IntPtr Mask,Color; }
        [DllImport("user32.dll")] static extern bool GetCursorInfo(ref CursorInfo cursor);
        [DllImport("user32.dll")] static extern bool GetIconInfo(IntPtr icon,out IconInfo info);
        [DllImport("user32.dll")] static extern bool DrawIconEx(IntPtr dc,int x,int y,IntPtr cursor,int w,int h,int step,IntPtr background,int flags);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr value);

        internal static void DrawPointer(Drawing.Graphics surface,IntPtr handle,int x,int y)
        {
            IconInfo info;
            if (handle==IntPtr.Zero || !GetIconInfo(handle,out info)) return;
            try
            {
                var dc=surface.GetHdc();
                try { DrawIconEx(dc,x-info.HotX,y-info.HotY,handle,0,0,0,IntPtr.Zero,3); }
                finally { surface.ReleaseHdc(dc); }
            }
            finally
            {
                // GetIconInfo allocates both bitmaps. The returned cursor handle belongs to Windows.
                if (info.Mask!=IntPtr.Zero) DeleteObject(info.Mask);
                if (info.Color!=IntPtr.Zero) DeleteObject(info.Color);
            }
        }

        // The test assembly supplies a guard that refuses to sample outside its own window.
        static partial void CheckTestSurface(Rect bounds);

        internal static void CopyScreen(Drawing.Graphics graphics,Rect bounds)
        {
            CheckTestSurface(bounds);
            graphics.CopyFromScreen((int)bounds.X,(int)bounds.Y,0,0,
                new Drawing.Size((int)bounds.Width,(int)bounds.Height),Drawing.CopyPixelOperation.SourceCopy);
        }

        internal static BitmapSource Still(int w,int h,Action<Drawing.Graphics> paint)
        {
            return Photos.OpaqueSurface(w,h,(address,stride)=>{
                using(var bitmap=new Drawing.Bitmap(w,h,stride,Drawing.Imaging.PixelFormat.Format32bppRgb,address))
                using(var g=Drawing.Graphics.FromImage(bitmap))
                {
                    paint(g);
                    g.Flush();
                }
            });
        }

        internal static void DrawHalo(Drawing.Graphics surface,int x,int y)
        {
            var mode=surface.SmoothingMode;
            surface.SmoothingMode=Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using(var fill=new Drawing.SolidBrush(Drawing.Color.FromArgb(72,255,204,56)))
            using(var edge=new Drawing.Pen(Drawing.Color.FromArgb(235,255,167,20),2))
            {
                surface.FillEllipse(fill,x-20,y-20,40,40);
                surface.DrawEllipse(edge,x-20,y-20,40,40);
            }
            surface.SmoothingMode=mode;
        }

        public byte[] NextPixels(bool includeCursor=false,bool halo=false)
        {
            CopyScreen(graphics,bounds);
            if (includeCursor)
            {
                var c=new CursorInfo { Size=Marshal.SizeOf(typeof(CursorInfo)) };
                if (GetCursorInfo(ref c) && c.Flags==1)
                {
                    int x=c.Position.X-(int)bounds.X,y=c.Position.Y-(int)bounds.Y;
                    if(x>=0 && y>=0 && x<raw.Width && y<raw.Height)
                    {
                        if(halo) DrawHalo(graphics,x,y);
                        DrawPointer(graphics,c.Handle,x,y);
                    }
                }
            }
            graphics.Flush();
            return pixels;
        }

        public BitmapSource NextImage()
        {
            var image=BitmapSource.Create(raw.Width,raw.Height,96,96,PixelFormats.Bgr32,null,NextPixels(),raw.Width*4);
            image.Freeze();
            return image;
        }

        public void Dispose()
        {
            if (graphics!=null) graphics.Dispose();
            if (raw!=null) raw.Dispose();
            if (pinned.IsAllocated) pinned.Free();
        }
    }
}
