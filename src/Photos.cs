using System;
using System.Collections.Generic;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Shizhen
{
    // Only the cropped background of an ordinary annotation can be kept for re-editing.
    internal sealed class CaptureRecord
    {
        public readonly BitmapSource Picture, Background;
        public readonly Mark[] Marks=new Mark[0];
        public readonly long Pixels;

        public CaptureRecord(BitmapSource result,Board board=null)
        {
            Picture=Background=result;
            Pixels=(long)result.PixelWidth*result.PixelHeight;
            if (board==null || Pixels>16000000) return;
            var page=board.Current;
            Rect frame=page.Frame;
            // Never restore a layer underneath a mask or keep off-selection text and coordinates.
            if (page.Items.Count==0 || page.Items.Any(m=>m.Tool==Tool.Mosaic || m.Tool==Tool.Cover ||
                !frame.Contains(m.Bounds))) return;
            Background=Photos.Flatten(board.Image,new Page(frame));
            var offset=new Vector(-frame.X,-frame.Y);
            Marks=page.Items.Select(m=>m.Shift(offset)).ToArray();
            Pixels*=2;
        }
    }

    internal static class Photos
    {
        public const long MaxPixels = 64000000;
        public static bool CanFit(int width,int height)
        {
            return width>0 && height>0 && width<=32767 && height<=32767 && (long)width*height<=MaxPixels;
        }

        public static void Check(int width, int height)
        {
            if (!CanFit(width,height))
                throw new ArgumentException("图片过大或尺寸无效。请把单边缩至 32767 像素以内，总像素控制在 6400 万以内。");
        }

        public static Rect Bounds(BitmapSource image)
        {
            return new Rect(0, 0, image.PixelWidth, image.PixelHeight);
        }

        public const int MaxFiles=24;
        public static readonly string[] Extensions={".png",".jpeg",".jpg",".bmp",".gif",".tif",".tiff"};
        public static List<BitmapSource> OpenMany(string[] paths,IList<BitmapSource> existing=null)
        {
            if(paths.Length+(existing==null?0:existing.Count)>MaxFiles) throw new ArgumentException("一次最多打开 24 张图。");
            long remaining=MaxPixels-(existing==null?0:existing.Sum(item=>(long)item.PixelWidth*item.PixelHeight));
            var loaded=new List<BitmapSource>();
            foreach(var path in paths)
            {
                var image=Open(path,remaining);
                remaining-=(long)image.PixelWidth*image.PixelHeight;
                loaded.Add(image);
            }
            return loaded;
        }

        public static BitmapSource Open(string path,long remaining=MaxPixels)
        {
            using (var stream=File.OpenRead(path)) return Decode(stream,remaining);
        }

        public static BitmapSource Decode(Stream stream,long remaining=MaxPixels)
        {
            var frame=BitmapFrame.Create(stream,BitmapCreateOptions.DelayCreation,BitmapCacheOption.OnDemand);
            Check(frame.PixelWidth,frame.PixelHeight);
            if((long)frame.PixelWidth*frame.PixelHeight>remaining)
                throw new ArgumentException("选中图片总像素超过 6400 万。请分批处理。");
            return Copy(Orient(frame));
        }

        // Apply the camera orientation before detaching pixels and discarding metadata.
        static BitmapSource Orient(BitmapFrame frame)
        {
            string query=frame.Decoder is JpegBitmapDecoder?"/app1/ifd/{ushort=274}":
                frame.Decoder is TiffBitmapDecoder?"/ifd/{ushort=274}":null;
            if(query==null) return frame;
            object value;
            try
            {
                var metadata=frame.Metadata as BitmapMetadata;
                value=metadata==null?null:metadata.GetQuery(query);
            }
            catch(NotSupportedException) { return frame; }
            catch(FileFormatException) { return frame; }
            catch(System.Runtime.InteropServices.COMException) { return frame; }
            if(!(value is ushort)) return frame;
            var matrix=Matrix.Identity;
            switch((ushort)value)
            {
                case 2: matrix.Scale(-1,1); break;
                case 3: matrix.Scale(-1,-1); break;
                case 4: matrix.Scale(1,-1); break;
                case 5: matrix.Rotate(90); matrix.Scale(-1,1); break;
                case 6: matrix.Rotate(90); break;
                case 7: matrix.Rotate(90); matrix.Scale(1,-1); break;
                case 8: matrix.Rotate(-90); break;
                default: return frame;
            }
            return new TransformedBitmap(frame,new MatrixTransform(matrix));
        }

        // Detach clipboard and file-backed images from their original decoder and metadata.
        public static BitmapSource Copy(BitmapSource image)
        {
            int w = image.PixelWidth, h = image.PixelHeight;
            Check(w, h);
            bool opaque=image.Format==PixelFormats.Bgr32 || image.Format==PixelFormats.Bgr24 || image.Format==PixelFormats.Rgb24;
            var format=opaque?PixelFormats.Bgr32:PixelFormats.Pbgra32;
            if(image.Format!=format) image=new FormatConvertedBitmap(image,format,null,0);
            return Detached(image,new Int32Rect(0,0,w,h));
        }

        // A CroppedBitmap would keep surrounding pixels and the decoder alive in history.
        static BitmapSource Detached(BitmapSource source,Int32Rect region)
        {
            int stride=region.Width*4;
            if(source.Format==PixelFormats.Bgr32 && LargeSurface(region.Width,region.Height))
                return OpaqueSurface(region.Width,region.Height,(p,row)=>source.CopyPixels(region,p,row*region.Height,row));
            var data=new byte[stride*region.Height];
            source.CopyPixels(region,data,stride,0);
            var clean=BitmapSource.Create(region.Width,region.Height,96,96,source.Format,null,data,stride);
            clean.Freeze();
            return clean;
        }

        // Small images are cheaper to copy. A 4K capture otherwise needs a second 32 MiB
        // array on the large object heap just to transfer the same pixels to WPF.
        internal static bool LargeSurface(int w,int h) { return (long)w*h>=512*512; }

        internal static BitmapSource OpaqueSurface(int w,int h,Action<IntPtr,int> write)
        {
            Check(w,h);
            int stride=w*4;
            using(var section=MemoryMappedFile.CreateNew(null,stride*h))
            {
                // The mapping has no name or file. End the only writable view before WPF
                // takes its own read-only view. Both handles stay alive through their calls.
                using(var view=section.CreateViewAccessor())
                    write(view.SafeMemoryMappedViewHandle.DangerousGetHandle(),stride);
                var image=System.Windows.Interop.Imaging.CreateBitmapSourceFromMemorySection(
                    section.SafeMemoryMappedFileHandle.DangerousGetHandle(),w,h,PixelFormats.Bgr32,stride,0);
                image.Freeze();
                return image;
            }
        }

        public static BitmapSource Render(int w, int h, Action<DrawingContext> paint)
        {
            Check(w, h);
            var visual = new DrawingVisual();
            using (DrawingContext dc = visual.RenderOpen()) paint(dc);
            var result = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            result.Render(visual);
            result.Freeze();
            return result;
        }

        public static void Draw(DrawingContext dc, BitmapSource source, Page page)
        {
            dc.DrawImage(source, Bounds(source));
            foreach (Mark item in page.Items)
                if (item.Tool==Tool.Mosaic) item.Pixelate(dc,source,page);
            page.DrawShade(dc);
            foreach (Mark item in page.Items)
                if (item.Tool!=Tool.Cover && item.Tool!=Tool.Mosaic) item.Draw(dc);
            // Opaque redactions have the final say, including where a mosaic overlaps.
            foreach (Mark item in page.Items)
                if (item.Tool==Tool.Cover) item.Draw(dc);
        }

        public static BitmapSource Flatten(BitmapSource source, Page page)
        {
            var frame = page.Frame;
            if (frame.IsEmpty || !Bounds(source).Contains(frame) || frame.Width < 1 || frame.Height < 1)
                throw new ArgumentException("请先选择截图区域。");
            if (page.Items.Count==0 && (source.Format==PixelFormats.Bgr32 || source.Format==PixelFormats.Pbgra32))
            {
                if (frame==Bounds(source) && source.IsFrozen && !(source is BitmapFrame) &&
                    !(source is CroppedBitmap) && source.DpiX==96 && source.DpiY==96) return source;
                return Detached(source,new Int32Rect((int)frame.X,(int)frame.Y,(int)frame.Width,(int)frame.Height));
            }
            var flat=Render((int)frame.Width, (int)frame.Height, dc => {
                dc.PushTransform(new TranslateTransform(-frame.X, -frame.Y));
                Draw(dc, source, page);
                dc.Pop();
            });
            // Source-over annotations on a desktop capture cannot introduce transparency.
            // Keep that fact so clipboard export skips a second full-size white composite.
            if(source.Format!=PixelFormats.Bgr32) return flat;
            var opaque=new FormatConvertedBitmap(flat,PixelFormats.Bgr32,null,0);
            opaque.Freeze();
            return opaque;
        }

        public static BitmapSource MatchCovers(BitmapSource value, IList<Rect> covers)
        {
            if (covers.Count==0) return value;
            var page=new Page(Bounds(value));
            foreach(var rect in covers)
                page.Items.Add(new Mark(Tool.Cover,new [] {rect.TopLeft,rect.BottomRight}, Colors.Black,1));
            return Flatten(value,page);
        }

        // Composite premultiplied pixels on white before comparing them, just like the split view.
        const int Tile=16;
        // Only navigation uses this coarse grid. The pixel count and output remain exact.
        static void FindRegions(bool[] cells,int columns,int rows,Rect image,Rect affected,List<Rect> regions)
        {
            regions.Clear();
            var pending=new Queue<int>();
            for(int i=0;i<cells.Length;i++)
            {
                if(!cells[i]) continue;
                cells[i]=false; pending.Enqueue(i);
                var area=Rect.Empty;
                while(pending.Count!=0)
                {
                    int cell=pending.Dequeue(),x=cell%columns,y=cell/columns;
                    area.Union(new Rect(x*Tile,y*Tile,Tile,Tile));
                    for(int v=Math.Max(0,y-1);v<=Math.Min(rows-1,y+1);v++)
                    for(int u=Math.Max(0,x-1);u<=Math.Min(columns-1,x+1);u++)
                    {
                        int neighbor=v*columns+u;
                        if(!cells[neighbor]) continue;
                        cells[neighbor]=false; pending.Enqueue(neighbor);
                    }
                }
                regions.Add(Rect.Intersect(area,image));
            }
            if(regions.Count==1) regions[0]=affected;
        }

        public static BitmapSource Difference(BitmapSource first,BitmapSource second,out long changed,out Rect affected,
            List<Rect> regions=null)
        {
            int w=first.PixelWidth, h=first.PixelHeight;
            if (Bounds(first)!=Bounds(second)) throw new ArgumentException("对比需要两张尺寸相同的图片。");
            Check(w,h);
            if (first.Format!=PixelFormats.Pbgra32) first=new FormatConvertedBitmap(first,PixelFormats.Pbgra32,null,0);
            if (second.Format!=PixelFormats.Pbgra32) second=new FormatConvertedBitmap(second,PixelFormats.Pbgra32,null,0);
            var result=new WriteableBitmap(w,h,96,96,PixelFormats.Bgr32,null);
            int stride=w*4;
            var a=new byte[stride*Math.Min(64,h)];
            var b=new byte[a.Length];
            int columns=(w+Tile-1)/Tile,rows=(h+Tile-1)/Tile;
            var cells=regions==null?null:new bool[columns*rows];
            changed=0;
            int left=w,right=0,upper=h,bottom=0;
            for(int top=0;top<h;top+=64)
            {
                var box=new Int32Rect(0,top,w,Math.Min(64,h-top));
                first.CopyPixels(box,a,stride,0);
                second.CopyPixels(box,b,stride,0);
                for(int y=0;y<box.Height;y++)
                for(int x=0;x<w;x++)
                {
                    int i=y*stride+4*x;
                    int da=b[i+3]-a[i+3];
                    if (Math.Abs(a[i]-b[i]+da)>8 || Math.Abs(a[i+1]-b[i+1]+da)>8 || Math.Abs(a[i+2]-b[i+2]+da)>8)
                    {
                        changed++;
                        if(cells!=null) cells[(top+y)/Tile*columns+x/Tile]=true;
                        left=Math.Min(left,x); right=Math.Max(right,x+1);
                        upper=Math.Min(upper,top+y); bottom=top+y+1;
                        a[i]=62; a[i+1]=54; a[i+2]=238;
                    }
                    else
                    {
                        int gray=(b[i]+2*b[i+1]+b[i+2])/4+255-b[i+3];
                        a[i]=a[i+1]=a[i+2]=(byte)(150+gray*2/5);
                    }
                    a[i+3]=255;
                }
                result.WritePixels(box,a,stride,0);
            }
            affected=changed==0?Rect.Empty:new Rect(left,upper,right-left,bottom-upper);
            if(cells!=null) FindRegions(cells,columns,rows,Bounds(first),affected,regions);
            result.Freeze();
            return result;
        }

        public static BitmapSource Stitch(IList<BitmapSource> images, bool across, int gap)
        {
            if (images.Count < 2 || gap < 0) throw new ArgumentException("至少需要两张图片。");
            int w = across ? images.Sum(i => i.PixelWidth) + (images.Count - 1) * gap : images.Max(i => i.PixelWidth);
            int h = across ? images.Max(i => i.PixelHeight) : images.Sum(i => i.PixelHeight) + (images.Count - 1) * gap;
            return Render(w, h, dc => PaintMontage(dc,images,across,gap,w,h));
        }

        public static void PaintMontage(DrawingContext dc, IList<BitmapSource> images, bool across, int gap, int w, int h)
        {
                dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, w, h));
                int offset = 0;
                foreach (var image in images)
                {
                    int x = across ? offset : (w - image.PixelWidth) / 2;
                    int y = across ? (h - image.PixelHeight) / 2 : offset;
                    dc.DrawImage(image, new Rect(x, y, image.PixelWidth, image.PixelHeight));
                    offset += (across ? image.PixelWidth : image.PixelHeight) + gap;
                }
        }

        public static Color Pixel(BitmapSource source, int x, int y)
        {
            byte[] data = new byte[4];
            if (source.Format != PixelFormats.Bgra32 && source.Format != PixelFormats.Bgr32)
                source = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
            source.CopyPixels(new Int32Rect(x, y, 1, 1), data, 4, 0);
            return Color.FromArgb(source.Format == PixelFormats.Bgr32 ? (byte)255 : data[3], data[2], data[1], data[0]);
        }

        public static void Save(BitmapSource image, string path)
        {
            WriteFile(path,file=>{
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(image));
                encoder.Save(file);
            });
        }

        internal static void WriteFile(string path,Action<Stream> write)
        {
            // Finish writing before replacing a file the user agreed to overwrite.
            var temp = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path)), Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None)) write(file);
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
    }
}
