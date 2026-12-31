using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Shizhen
{
    static partial class Smoke
    {
        static int checks;
        static void Check(bool ok,string description)
        {
            if (!ok) throw new InvalidOperationException(description);
            checks++;
        }

        static BitmapSource Single(Color color, int w, int h)
        {
            return Photos.Render(w,h,dc=>dc.DrawRectangle(new SolidColorBrush(color),null,new Rect(0,0,w,h)));
        }

        static void TestSettings()
        {
            TestHotkeys();
            string file=Path.Combine(Out,"prefs-"+Guid.NewGuid().ToString("N")+".txt");
            var options=Options.Read(file);
            Check(options.Label(2)=="Ctrl + Shift + F3" && options.Label(0)=="F1" && options.Code(0)==112 &&
                options.Flags(0)==0x4000,"default hotkey");
            Check(options.Label((int)Job.Record)=="Ctrl + Shift + F4" && options.Label((int)Job.Long)=="Ctrl + Shift + F5","direct capture modes");
            options.Prefix[4]=Options.Single;
            Check(options.Valid() && options.Label(4)=="F5" && options.Flags(4)==0x4000,"opt-in unmodified key");
            options.Key[4]=11; Check(!options.Valid(),"never bind an unmodified character");
            options.Key[4]=0; Check(!options.Valid(),"do not bind F1 twice");
            options.Key[4]=10;
            options.Key[2]=1;
            Check(!options.Valid(),"reject duplicate hotkeys");
            options.Prefix[2]=3;
            Check(options.Valid() && !options.Enabled(2),"disable one hotkey");
            options.Key[0]=16; options.Prefix[0]=1;
            Check(options.Code(0)=='F' && options.Label(0)=="Ctrl + Alt + F","letter binding");
            try
            {
                options.Write(file);
                options.Private=true; options.Write(file);
                var loaded=Options.Read(file);
                Check(loaded.Private && loaded.Label(0)==options.Label(0) && !loaded.StayHidden,"saved preference");
                Check(loaded.Label(4)=="F11" && loaded.Enabled(4),"bare function key round trip");
                options.Prefix[1]=Options.Single; options.Key[1]=Options.PrintScreen;
                options.Write(file);
                var print=Options.Read(file);
                Check(print.Label(1)=="Print Screen" && print.Code(1)==0x2C && print.Flags(1)==0x4000 &&
                    print.Private && print.Label(0)=="Ctrl + Alt + F","Print Screen coexists with legacy saved bindings");
                File.WriteAllLines(file,new[]{"0","3","3","1","1","6","true","true"});
                var legacy=Options.Read(file);
                Check(legacy.Private && legacy.StayHidden && legacy.Label(0)=="F1" && !legacy.Enabled(1) &&
                    legacy.Label(2)=="Ctrl + Alt + F7" && !legacy.Enabled(3) && !legacy.Enabled(4),"upgrade to F1 preserves other shortcuts and privacy");
                legacy.Write(file);
                Check(Options.Read(file).Private && !Options.Read(file).Enabled(3),"upgrade saved settings");
                var old=new[]{"4","47","4","1","0","2","0","3","0","4","true","false"};
                File.WriteAllLines(file,old);
                var upgraded=Options.Read(file);
                Check(upgraded.Label(0)=="F1" && upgraded.Label(1)=="F2" && upgraded.Private && !upgraded.StayHidden &&
                    System.Linq.Enumerable.SequenceEqual(File.ReadAllLines(file),old),"read old preferences without overwriting the file");
                old[0]="3"; File.WriteAllLines(file,old);
                Check(!Options.Read(file).Enabled(0),"a disabled capture stays disabled after upgrade");
                upgraded.Prefix[0]=0;
                upgraded.Write(file);
                Check(Options.Read(file).Label(0)=="Ctrl + Shift + F1","new custom shortcut is not remapped on restart");
                File.WriteAllText(file,"invalid");
                bool rejected=false;
                try { Options.Read(file); } catch(InvalidDataException) { rejected=true; }
                Check(rejected,"reject invalid settings");
            }
            finally { if(File.Exists(file)) File.Delete(file); }
        }

        static void TestLayout()
        {
            var room=new Rect(-1920,-80,1920,1080);
            var bar=new Size(950,44);
            Check(Layout.Dock(new Rect(-1680,40,1380,900),bar,room,8)==new Point(-1250,948),"align below lower right");
            Check(Layout.Dock(new Rect(-1680,40,1380,950),bar,room,8)==new Point(-1250,-12),"near bottom dock above");
            Check(Layout.Dock(new Rect(-1910,-80,710,1080),bar,room,8)==new Point(-1192,956),"prefer clear area on right");
            Check(Layout.Dock(new Rect(-700,-80,700,1080),bar,room,8)==new Point(-1658,956),"prefer clear area on left");
            Check(Layout.Dock(room,bar,room,8)==new Point(-950,956),"keep full-screen copy at lower right");
            foreach(var monitor in new [] {new Rect(0,0,1920,1080),new Rect(-1280,-800,1280,800),new Rect(3600,192,770,500),new Rect(0,0,640,480),new Rect(0,-2160,3840,2160)})
            foreach(double width in new [] {180,316,530,610})
            foreach(double height in new [] {46,92,138})
            for(int left=0;left<5;left++)
            for(int right=left+1;right<=5;right++)
            for(int top=0;top<5;top++)
            for(int bot=top+1;bot<=5;bot++)
            {
                Rect sel=new Rect(monitor.X+left*monitor.Width/5, monitor.Y+top*monitor.Height/5,
                    (right-left)*monitor.Width/5,(bot-top)*monitor.Height/5);
                var size=new Size(width,height);
                Check(monitor.Contains(new Rect(Layout.Dock(sel,size,monitor,10),size)),"toolbar outside monitor");
            }
            var area=new Rect(0,0,180,110);
            Rect box=new Rect(5,20,100,40);
            Check(Layout.Hit(box,new Point(50,30),5)==Grip.Move,"center");
            Check(Layout.Hit(box,box.TopLeft,4)==(Grip.North|Grip.West),"corner");
            Check(Layout.Move(box,new Vector(-90,900),area)==new Rect(0,70,100,40),"move within bounds");
            Check(Layout.Resize(box,Grip.South|Grip.West,new Vector(-50,100),area)==new Rect(0,20,105,90),"resize");
            Check(Layout.Resize(box,Grip.North,new Vector(0,100),area).Height==1,"prevent inversion");
        }

        static void TestHistory()
        {
            Page initial=new Page(new Rect(0,0,120,90));
            History history=new History(initial);
            Page next=initial.Copy();
            next.Items.Add(new Mark(Tool.Box,new [] {new Point(10,10),new Point(32,32)}, Colors.Red,2));
            history.Commit(next);
            Check(history.CanUndo && !history.CanRedo && initial.Items.Count==0,"independent snapshots");
            Check(history.Undo().Items.Count==0 && history.CanRedo,"undo");
            Check(history.Redo().Items.Count==1,"redo");
            history.Undo(); history.Commit(initial.Copy());
            Check(history.CanRedo && !history.CanUndo,"no-op preserves redo");
            history.Commit(new Page(new Rect(0,0,75,40)));
            Check(!history.CanRedo,"redo invalidated");
            for(int i=0;i<500;i++) history.Commit(new Page(new Rect(0,0,50+i,40)));
            int n=0;
            while(history.CanUndo) {history.Undo(); n++;}
            Check(n==99,"bounded undo");
        }

        static void TestOrientation()
        {
            // Four solid quadrants keep the expected corners unambiguous after JPEG compression.
            var source=Photos.Render(96,64,dc=>{
                var colors=new[]{Brushes.Red,Brushes.Lime,Brushes.Blue,Brushes.White};
                for(int i=0;i<4;i++) dc.DrawRectangle(colors[i],null,new Rect(i%2*48,i/2*32,48,32));
            });
            string[] order={"RGBW","GRWB","WBGR","BWRG","RBGW","BRWG","WGBR","GWRB"};
            foreach(bool tiff in new[]{false,true})
            for(ushort value=1;value<=8;value++)
            using(var buffer=new MemoryStream())
            {
                var metadata=new BitmapMetadata(tiff?"tiff":"jpg");
                metadata.SetQuery(tiff?"/ifd/{ushort=274}":"/app1/ifd/{ushort=274}",value);
                BitmapEncoder encoder=tiff?(BitmapEncoder)new TiffBitmapEncoder():new JpegBitmapEncoder { QualityLevel=100 };
                encoder.Frames.Add(BitmapFrame.Create(source,null,metadata,null));
                encoder.Save(buffer);
                buffer.Position=0;
                var decoded=Photos.Decode(buffer);
                Check(decoded.PixelWidth==(value<5?96:64) && decoded.PixelHeight==(value<5?64:96),
                    "phone photo dimensions match orientation "+value);
                string corners="";
                for(int i=0;i<4;i++)
                {
                    var c=Photos.Pixel(decoded,i%2==0?12:decoded.PixelWidth-12,i<2?12:decoded.PixelHeight-12);
                    corners+=c.R>210 && c.G>210 && c.B>210?"W":c.R>210?"R":c.G>210?"G":c.B>210?"B":"?";
                }
                Check(corners==order[value-1],(tiff?"TIFF":"JPEG")+" orientation "+value+": "+corners);
                Check(decoded.IsFrozen && decoded.Metadata==null,"orientation normalized without retaining metadata");
            }
        }

        static void TestRendering()
        {
            TestOrientation();
            var raw=Strip(108);
            raw.Freeze();
            Check(Photos.Flatten(raw,new Page(Photos.Bounds(raw)))==raw,"reuse frozen native frame");
            var part=Photos.Flatten(raw,new Page(new Rect(77,23,65,117)));
            Check(part.IsFrozen && part.PixelWidth==65 && part.PixelHeight==117 &&
                Photos.Pixel(part,64,116)==Photos.Pixel(raw,141,139),"detached native crop");
            var nativePage=new Page(new Rect(11,12,111,152));
            nativePage.Items.Add(new Mark(Tool.Pen,new[]{new Point(33,87),new Point(97,27)},Colors.Orange,7));
            nativePage.Items.Add(new Mark(Tool.Highlighter,new[]{new Point(52,29),new Point(78,92)},Colors.Yellow,4));
            nativePage.Items.Add(new Mark(Tool.Cover,new[]{new Point(70,38),new Point(92,80)},Colors.Blue,4));
            var opaque=Photos.Flatten(raw,nativePage);
            Check(opaque.IsFrozen && opaque.Format==PixelFormats.Bgr32,"opaque annotated capture stays opaque");
            var oldStyle=Photos.Render(111,152,dc=>{
                dc.PushTransform(new TranslateTransform(-11,-12));
                Photos.Draw(dc,raw,nativePage); dc.Pop();
            });
            var roundtrip=Local.PastedImage(Local.ImageData(opaque));
            Check(System.Linq.Enumerable.SequenceEqual(ReadPixels(roundtrip),ReadPixels(oldStyle)),
                "every exported pixel including edge antialiasing and opaque masks matches reference");
            var nativePayload=Local.PastedImage(Local.ImageData(part));
            Check(Photos.Pixel(nativePayload,34,102)==Photos.Pixel(raw,111,125),"native clipboard roundtrip");
            BitmapSource left=Single(Colors.Red,110,60);
            BitmapSource right=Single(Colors.Blue,110,60);
            var alpha=Single(Color.FromArgb(128,255,0,0),5,5);
            var alphaPage=new Page(Photos.Bounds(alpha));
            alphaPage.Items.Add(new Mark(Tool.Cover,new[]{new Point(1,1),new Point(3,3)},Colors.Black,1));
            var alphaCopy=Local.PastedImage(Local.ImageData(Photos.Flatten(alpha,alphaPage)));
            Check(Photos.Pixel(alphaCopy,4,4).A==128 && Photos.Pixel(alphaCopy,1,1).A==255,"editing transparent PNG preserves exterior alpha");
            var payload=Local.ImageData(alpha);
            var mime=new DataObject();
            mime.SetData("image/png",payload.GetData("image/png",false));
            Check(payload.GetDataPresent(DataFormats.Bitmap,false) && payload.GetDataPresent("PNG",false) &&
                Photos.Pixel(Local.PastedImage(mime),1,1).A==128,"standard bitmap and both PNG formats");
            Check(((Stream)payload.GetData("PNG",false)).Position==0,"independent PNG streams");
            mime.SetData("PNG",new MemoryStream(new byte[]{0,1,2,3}));
            Check(Photos.Pixel(Local.PastedImage(mime),1,1).A==128,"a valid alternative PNG is preferred to a damaged PNG");
            Check(Photos.Pixel(Local.PastedImage(payload),2,2)==Color.FromArgb(128,255,0,0),"clipboard alpha via PNG");
            Check(Photos.Pixel(Local.PastedImage(payload),0,0).A==128,"repeated clipboard paste");
            var fallback=new DataObject();
            Check(Local.PastedImage(fallback)==null, "non-image clipboard");
            fallback.SetImage(right);
            Check(Photos.Pixel(Local.PastedImage(fallback),0,0)==Colors.Blue, "bitmap clipboard fallback");
            fallback.SetData("PNG",new MemoryStream(new byte[]{1,2,3,4}));
            Check(Photos.Pixel(Local.PastedImage(fallback),0,0)==Colors.Blue,"damaged clipboard PNG uses bitmap alternative");
            var encoded=((MemoryStream)payload.GetData("PNG",false)).ToArray();
            fallback.SetData("PNG",encoded);
            Check(Photos.Pixel(Local.PastedImage(fallback),0,0).A==128,"clipboard byte array restores preferred alpha");
            var broken=new DataObject();
            broken.SetData("PNG",new byte[]{1,2,3});
            bool invalid=false;
            try { Local.PastedImage(broken); } catch(NotSupportedException) {invalid=true;} catch(FileFormatException) {invalid=true;}
            Check(invalid,"bad PNG without a fallback fails visibly");
            var rgb=BitmapSource.Create(3,1,144,144,PixelFormats.Rgb24,null,new byte[]{255,0,0,0,255,0,0,0,255},9);
            var copy=Photos.Copy(rgb);
            Check(copy.Format==PixelFormats.Bgr32 && copy.DpiX==96 && Photos.Pixel(copy,2,0)==Colors.Blue,
                "opaque RGB import remains opaque with normalized density");
            var croppedAlpha=Photos.Flatten(alpha,new Page(new Rect(1,1,3,2)));
            Check(croppedAlpha.PixelWidth==3 && croppedAlpha.PixelHeight==2 && Photos.Pixel(croppedAlpha,1,1).A==128,
                "transparent crop preserves original pixels");
            var slice=new CroppedBitmap(raw,new Int32Rect(1,1,40,48)); slice.Freeze();
            Check(Photos.Flatten(slice,new Page(Photos.Bounds(slice)))!=slice,"cropped decoder must detach surrounding pixels");
            Check(MontageWindow.CanCompare(new [] {left,right}),"compare equal images");
            Check(!MontageWindow.CanCompare(new [] {alpha,right}),"reject incompatible comparison");
            Check(!MontageWindow.CanCompare(new [] {left,right,left}),"compare pairs only");
            var cover = new Page(new Rect(3,4,100,50));
            cover.Items.Add(new Mark(Tool.Cover,new [] {new Point(13.8,14.9),new Point(33.25,34.1)},Colors.White,1));
            var flat=Photos.Flatten(left,cover);
            var second=Photos.MatchCovers(right,cover.Covers());
            Check(Photos.Pixel(second,11,11)==Photos.Pixel(flat,11,11),"redaction survives retake");
            Check(Photos.Pixel(second,9,9)==Colors.Blue,"exterior is new image");
            Check(flat.PixelWidth==100 && flat.PixelHeight==50,"crop pixels");
            var file=System.IO.Path.Combine(Out,"privacy-test.png");
            Photos.Save(right,file); Photos.Save(flat,file);
            BitmapSource loaded=Photos.Open(file);
            var shellFiles=new DataObject();
            shellFiles.SetText(file);
            Check(Local.PastedFiles(shellFiles)==null,"path-looking text is never opened");
            shellFiles.SetFileDropList(new System.Collections.Specialized.StringCollection {file,file});
            var fromFiles=Photos.OpenMany(Local.PastedFiles(shellFiles));
            Check(Local.PastedImage(shellFiles)==null && fromFiles.Count==2 && fromFiles[1].PixelWidth==100 &&
                Photos.Pixel(fromFiles[0],12,12)==Color.FromRgb(23,26,37),"file list clipboard imports the original pixels without clipboard access");
            foreach(var bad in new[]{@"\\server\share\a.png",@"D:relative.png","fake.exe",file+":info.png",file+".lnk"})
            {
                shellFiles.SetData(DataFormats.FileDrop,new[]{file,bad});
                bool refused=false;
                try { Local.PastedFiles(shellFiles); } catch(ArgumentException) { refused=true; }
                Check(refused,"mixed or invalid clipboard paths are refused before any import");
            }
            bool tooLarge=false,tooMany=false;
            try { Photos.Open(file,4999); } catch(ArgumentException) { tooLarge=true; }
            try { Photos.OpenMany(new string[23],fromFiles); } catch(ArgumentException) { tooMany=true; }
            Check(tooLarge && tooMany && fromFiles.Count==2,"composite file limits checked before full decoding or changing the prior list");
            for(int x=10;x<31;x++)
            for(int y=10;y<31;y++)
                Check(Photos.Pixel(loaded,x,y)==Color.FromRgb(23,26,37),"solid concealment lost");
            Check(Photos.Pixel(loaded,9,10)==Colors.Red,"unexpected mask expansion");
            var stripes=Photos.Render(120,96,dc=>{
                for(int x=0;x<120;x+=3) dc.DrawRectangle((x/3)%2==0?Brushes.Red:Brushes.Blue,null,new Rect(x,0,3,96));
            });
            var mixed=new Page(Photos.Bounds(stripes));
            mixed.Items.Add(new Mark(Tool.Cover,new[]{new Point(22,22),new Point(33,33)},Colors.Red,1));
            mixed.Items.Add(new Mark(Tool.Mosaic,new[]{new Point(12,12),new Point(96,72)},Colors.Red,4));
            var mosaic=Photos.Flatten(stripes,mixed);
            Check(Photos.Pixel(mosaic,14,15)==Photos.Pixel(mosaic,17,15),"uniform mosaic block");
            Check(Photos.Pixel(mosaic,23,27)==Color.FromRgb(23,26,37),"cover stays opaque above mosaic");
            Check(Photos.Pixel(mosaic,5,40)==Colors.Blue,"mosaic clipping");
            Check(mixed.Covers().Count==2,"remask both regions on retake");
            var line=new Mark(Tool.Line,new[]{new Point(5,10),new Point(100,10)},Colors.Blue,4);
            Check(line.Hits(new Point(30,10),2) && line.Stretch(Grip.East,new Vector(3,0),mixed.Frame).Points[1].X==103,"straight line editing");
            var list = new [] {left,right};
            var side=Photos.Stitch(list,true,10);
            Check(side.PixelWidth==230 && Photos.Pixel(side,111,40)==Colors.White && Photos.Pixel(side,120,40)==Colors.Blue,"horizontal");
            var stack=Photos.Stitch(list,false,1);
            Check(stack.PixelHeight==121 && Photos.Pixel(stack,0,61)==Colors.Blue,"vertical");
            var compare=new ImageView(left,right);
            compare.Set(.3); var split=compare.Output();
            Check(Photos.Pixel(split,32,20)==Colors.Red && Photos.Pixel(split,33,20)==Colors.Blue,"clean comparison");
            compare.Set(-1); Check(compare.Ratio==0,"slider limited");
            long changed; Rect affected;
            var diff=Photos.Difference(left,split,out changed,out affected);
            Check(changed==77*60 && affected==new Rect(33,0,77,60),"difference count and bounding region");
            Check(Photos.Pixel(diff,32,20).R==Photos.Pixel(diff,32,20).G,"unchanged comparison pixels");
            Check(Photos.Pixel(diff,33,20)==Color.FromRgb(238,54,62),"difference visible");
            compare.ShowSingle(diff);
            Check(compare.Output()==diff,"export diff");
            Photos.Difference(Single(Colors.White,8,66),Single(Colors.Transparent,8,66),out changed,out affected);
            Check(changed==0 && affected.IsEmpty,"compare visible alpha");
            var near=Single(Color.FromRgb(247,255,255),8,66);
            Photos.Difference(Single(Colors.White,8,66),near,out changed,out affected);
            Check(changed==0,"difference noise threshold");
            Photos.Difference(Single(Colors.Black,8,66),near,out changed,out affected);
            Check(changed==8*66 && affected==new Rect(0,0,8,66),"last partial row group");
            var original=Single(Colors.DimGray,1200,840);
            var dot=new Page(Photos.Bounds(original));
            dot.Items.Add(new Mark(Tool.Pen,new[]{new Point(1005,772)},Colors.Orange,8));
            var next=Photos.Flatten(original,dot);
            var difference=Photos.Difference(original,next,out changed,out affected);
            Check(affected.Contains(new Point(1005,772)) && affected.Width<=10 && affected.Height<=10,"isolated change detected");
            var closeup=new ImageView(original,next);
            closeup.Measure(new Size(560,400)); closeup.Arrange(new Rect(0,0,560,400));
            closeup.ShowSingle(difference);
            closeup.Locate(affected);
            var window=closeup.ImageArea;
            Check(closeup.Zoomed && window.Width>1200 && Math.Abs(window.X+1005*window.Width/1200-280)<1 &&
                Math.Abs(window.Y+772*window.Height/840-200)<1,"focus on isolated difference");
            Check(closeup.Output()==difference && closeup.Output().PixelWidth==1200,"zoom does not crop output");
            closeup.Reset();
            closeup.ZoomAt(new Point(160,175),2);
            Check(Math.Abs(closeup.ImageArea.X+160)<.001,"comparison zoom remains on pointer");
            closeup.Reset();
            Check(!closeup.Zoomed && closeup.ImageArea.Width==560,"restore entire comparison");
            var regions=new List<Rect>();
            var scattered=dot.Copy();
            scattered.Items.Add(new Mark(Tool.Box,new[]{new Point(55,24),new Point(140,153)},Colors.Blue,5));
            scattered.Items.Add(new Mark(Tool.Line,new[]{new Point(591,307),new Point(718,441)},Colors.Red,7));
            var smallEdits=Photos.Flatten(original,scattered);
            var grouped=Photos.Difference(original,smallEdits,out changed,out affected,regions);
            long plainCount; Rect all;
            var plain=Photos.Difference(original,smallEdits,out plainCount,out all);
            Check(all==affected && changed==plainCount && System.Linq.Enumerable.SequenceEqual(ReadPixels(grouped),ReadPixels(plain)),
                "navigation cannot change exact output or pixel counts");
            Check(regions.Count==3 && regions[0].Contains(scattered.Items[1].Bounds) && regions[1].Contains(scattered.Items[2].Bounds) &&
                regions[2].Contains(scattered.Items[0].Bounds),"changes grouped in visual order");
            closeup.ShowSingle(grouped,regions,changed);
            closeup.Visit(-1);
            Check(closeup.Region==2 && closeup.Zoomed && closeup.Output()==grouped,"reverse navigation from overview");
            closeup.Visit(1);
            Check(closeup.Region==0 && closeup.Zoomed,"wrap to first area");
            closeup.Visit(1);
            Check(closeup.Region==1 && closeup.CanLocate,"next region");
            closeup.Reset();
            Check(!closeup.Zoomed && closeup.Region<0,"reset comparison and navigator");
            closeup.ShowSingle(null);
            Check(!closeup.CanLocate && closeup.RegionCount==0,"divider mode drops region controls");
            Photos.Difference(original,original,out changed,out affected,regions);
            Check(regions.Count==0 && changed==0 && affected.IsEmpty,"identical images have no targets");
            bool rejected=false;
            try {Photos.Check(20000,20000);} catch(ArgumentException){rejected=true;}
            Check(rejected,"oversize rejected");
        }

        static readonly string Out=System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"review");
        public static void Preview(FrameworkElement view,string name,int w,int h)
        {
            Size size=new Size(w,h);
            view.Measure(size); view.Arrange(new Rect(size)); view.UpdateLayout();
            Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(()=>{}));
            view.Measure(size); view.Arrange(new Rect(size)); view.UpdateLayout();
            var result=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
            result.Render(view);
            Photos.Save(result,System.IO.Path.Combine(Out,name+".png"));
        }

        static FrameworkElement Detach(Window window)
        {
            var content=(FrameworkElement)window.Content;
            window.Content=null;
            return content;
        }

        static void TestExportPreview()
        {
            var landscape=Scenery.Landscape(false,640);
            var ticket=Photos.Render(1016,608,dc=>{
                dc.DrawRectangle(Brushes.Lime,null,new Rect(0,0,1016,608));
                dc.DrawRectangle(Ui.Paper,null,new Rect(32,32,952,544));
                dc.DrawRoundedRectangle(Ui.White,new Pen(Ui.Line,1),new Rect(72,72,872,464),18,18);
                dc.PushClip(new RectangleGeometry(new Rect(96,96,338,416),12,12));
                dc.DrawImage(landscape,new Rect(-194,96,694,416));
                dc.Pop();
                Caption(dc,"山谷徒步   /   日落场",474,118,28,Ui.Ink,true);
                Caption(dc,"演示订单    ·    仅供检查遮挡效果",476,169,15,Ui.Muted);
                dc.DrawRectangle(Ui.Line,null,new Rect(476,224,423,1));
                Caption(dc,"出发时间",476,255,17,Ui.Muted);
                Caption(dc,"10 月 18 日     16:30",640,254,19,Ui.Ink,true);
                Caption(dc,"参加人",476,321,17,Ui.Muted);
                Caption(dc,"示例旅客",640,320,19,Ui.Ink,true);
                Caption(dc,"入场码",476,387,17,Ui.Muted);
                Caption(dc,"TEST-2468",640,386,19,Ui.Ink,true);
                Caption(dc,"集合地点     山谷游客中心",476,469,17,Ui.Accent,true);
            });
            var editor=new Editor(ticket,Rect.Empty);
            var grid=(Grid)editor.Content;
            var board=(Board)grid.Children[0];
            board.Frame(new Rect(32,32,952,544));
            board.Use(Tool.Cover);
            var size=new Size(1060,684);
            grid.Measure(size); grid.Arrange(new Rect(size)); grid.UpdateLayout();
            Draw(board,new Point(632,314),new Point(759,351));
            Draw(board,new Point(632,380),new Point(803,417));
            var original=board.Current;
            editor.TogglePreview();
            var view=editor.Preview;
            Preview(grid,"check-ready",1060,684);
            var image=view.Output();
            Check(view.RegionCount==2 && image.PixelWidth==952 && image.PixelHeight==544 &&
                  board.Visibility==Visibility.Hidden && grid.Children[1].Visibility==Visibility.Hidden,"review hides original and editing controls");
            Check(Photos.Pixel(image,0,0)==((SolidColorBrush)Ui.Paper).Color &&
                  Photos.Pixel(image,670,300)==Color.FromRgb(23,26,37) &&
                  Photos.Pixel(image,677,354)==Color.FromRgb(23,26,37),"only the confirmed crop with both redactions is visible");
            view.Visit(-1);
            Preview(grid,"check-detail",540,385);
            Check(view.Region==1 && view.Zoomed && view.Output()==image,"magnifying a cover keeps the whole export");
            view.ActualPixels();
            Check(Math.Abs(view.PixelScale-1)<.0001,"native pixel review");
            view.Visit(1); Check(view.Region==0,"review wraps to first cover");
            editor.TogglePreview();
            Check(editor.Preview==null && board.Current==original && grid.Children.Count==2 &&
                board.Visibility==Visibility.Visible && board.CanUndo,"back to same editable image and undo history");
            board.Rewind(false); Check(board.Current.Items.Count==1,"undo after review");
            board.Use(Tool.Mosaic);
            Draw(board,new Point(632,380),new Point(803,417));
            editor.TogglePreview();
            Preview(grid,"check-mosaic",540,385);
            Check(editor.Preview.RegionCount==2 && editor.Preview.Output()!=image,"preview refreshed after edits with both types of shield");
            var footer=(DockPanel)((DockPanel)editor.Preview.Parent).Children[1];
            var solid=(Button)footer.Children[2];
            solid.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(Photos.Pixel(editor.Preview.Output(),677,354)==Color.FromRgb(23,26,37) &&
                board.Current.Items[1].Tool==Tool.Cover && solid.Visibility==Visibility.Collapsed,"one-click solid cover updates active export");
            editor.TogglePreview();
            board.Rewind(false);
            Check(board.Current.Items[1].Tool==Tool.Mosaic,"undo cover conversion");
            board.Rewind(true);
            Check(board.Current.Items[1].Tool==Tool.Cover,"redo cover conversion");
            var transparent=Single(Colors.Transparent,60,40);
            var alphaView=new ImageView(transparent,new List<Rect>());
            alphaView.Measure(new Size(60,40)); alphaView.Arrange(new Rect(0,0,60,40)); alphaView.UpdateLayout();
            var rendered=new RenderTargetBitmap(60,40,96,96,PixelFormats.Pbgra32);
            rendered.Render(alphaView);
            Check(Photos.Pixel(rendered,5,5)!=Photos.Pixel(rendered,15,5) &&
                Photos.Pixel(alphaView.Output(),5,5).A==0,"checkerboard visible in preview only");
        }

        static void Review()
        {
            TestExportPreview();
            PreviewRecorder();
            var options=new OptionsWindow(new Options(),false);
            var rootPanel=(DockPanel)Detach(options);
            var scroller=(ScrollViewer)rootPanel.Children[1];
            var form=new Border{Background=Ui.White,Child=rootPanel};
            Preview(form,"settings",522,565);
            if(!SystemParameters.HighContrast) Check(scroller.ScrollableHeight==0,"normal settings fit without scroll");
            options.Assign(0,Options.Single,Options.PrintScreen);
            options.Assign(1,Options.Single,1);
            options.Listen(2);
            Preview(form,"settings-record",522,565);
            options.RecordExisting(Options.Single,1);
            Preview(form,"settings-conflict",522,565);
            Preview(form,"settings-compact",424,385);
            var fields=(StackPanel)scroller.Content;
            for(int i=0;i<Options.Commands.Length;i++)
            {
                var row=(DockPanel)fields.Children[i+3];
                var toggle=(Button)row.Children[1]; var record=(Button)row.Children[3];
                Check(record.ActualWidth>=145 && toggle.TranslatePoint(new Point(toggle.ActualWidth,0),fields).X<=fields.ActualWidth+.01,
                    "hotkey controls inside narrow settings");
            }
            Check(scroller.ScrollableHeight>0 && rootPanel.Children[0].RenderSize.Height>=44,"small screen keeps save bar visible");
            var left=Scenery.Landscape(false);
            var right=Scenery.Landscape(true);
            var editor=new Editor(left,Rect.Empty);
            var root=(Grid)editor.Content;
            var board=(Board)root.Children[0];
            board.Frame(new Rect(97,76,1008,567));
            var page=board.Current;
            var vermilion=Ui.Paint("#F14645").Color;
            page.Items.Add(new Mark(Tool.Oval,new []{new Point(711,109),new Point(933,331)},Colors.White,4));
            page.Items.Add(new Mark(Tool.Arrow,new []{new Point(465,457),new Point(724,289)},vermilion,7));
            page.Items.Add(new Mark(Tool.Step,new []{new Point(183,457)},vermilion,10,"1"));
            page.Items.Add(new Mark(Tool.Text,new []{new Point(218,434)},Colors.White,10,"日落前的暖光"));
            board.SetStyle(vermilion,7);
            board.Use(Tool.Arrow);
            Preview(root,"editor",1176,760);
            Preview(root,"editor-small",540,385);
            Photos.Save(left,Path.Combine(Out,"day.png"));
            Photos.Save(right,Path.Combine(Out,"dusk.png"));
            var full=page.Copy(); full.Frame=Photos.Bounds(left);
            var marked=Photos.Flatten(left,full);
            Photos.Save(marked,Path.Combine(Out,"marked.png"));
            long changed; Rect affected;
            var regions=new List<Rect>();
            var differences=Photos.Difference(left,marked,out changed,out affected,regions);
            Check(changed>5000 && changed<left.PixelWidth*left.PixelHeight/5,"offline diff sample");
            Photos.Save(differences,Path.Combine(Out,"changes.png"));
            var compare = new CompareWindow(left,right);
            Preview((FrameworkElement)compare.Content,"compare",1032,692);
            var markedCompare=new CompareWindow(left,marked);
            markedCompare.View.ShowSingle(differences,regions,changed);
            Preview((FrameworkElement)markedCompare.Content,"compare-areas",1032,692);
            markedCompare.View.Visit(-1);
            Preview((FrameworkElement)markedCompare.Content,"compare-detail",620,370);
            Check(regions.Count>=2 && markedCompare.View.Zoomed,"annotation example has multiple locations");
            var montage = new MontageWindow(new List<BitmapSource>{left,right},false);
            Preview(new Border{Background=Ui.White,Child=Detach(montage)},"montage",820,548);
        }

        [STAThread]
        public static int Main()
        {
            try
            {
                var args=Environment.GetCommandLineArgs();
                if(Array.IndexOf(args,"--response")>=0)
                {
                    if(Array.IndexOf(args,"--ready")>=0) Response(editor=>editor.PrepareTools());
                    else Response();
                    return 0;
                }
                Directory.CreateDirectory(Out);
                Program.Prepare();
                var app=Program.CreateApp(ShutdownMode.OnExplicitShutdown);
                var home=Program.FirstHome(true);
                Check(home.Dispatcher==app.Dispatcher && home.Icon.IsFrozen,"first home owns controls and loads embedded artwork");
                Preview((FrameworkElement)home.Content,"home",932,648);
                Preview((FrameworkElement)home.Content,"home-small",760,555);
                home.Close();
                if(Array.IndexOf(args,"--benchmark")>=0) Benchmark();
                TestBackground(); TestSettings(); TestAudio(); TestInk(); TestWindows(); TestInput(); TestSelectionLayer(); TestLongShots(); TestLayout(); TestHistory();
                TestRendering(); TestSealedMosaics(); TestUnsavedImages(); TestTextBounds(); TestVideo(); Review();
                Console.WriteLine("PASS: {0} assertions. WPF review images in {1}",checks,Out);
                GC.KeepAlive(app);
                return 0;
            }
            catch(Exception e) {Console.Error.WriteLine(e);return 1;}
        }
    }
}
