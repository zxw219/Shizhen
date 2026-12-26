using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Shizhen
{
    static partial class Smoke
    {
        static BitmapSource Strip(int row,int height=240,bool fixedBars=false,bool stripe=false)
        {
            const int w=147;
            byte[] data=new byte[height*w*4];
            for(int y=0;y<height;y++)
            for(int x=0;x<w;x++)
            {
                int p=(y*w+x)*4;
                int n=row+y;
                if (stripe) n%=22;
                if (fixedBars && (y<18 || y>=height-18)) n=y<18?-1:-2;
                data[p]=(byte)(n%256); data[p+1]=(byte)(n/256); data[p+2]=(byte)(x+n*19);
            }
            return BitmapSource.Create(w,height,96,96,PixelFormats.Bgr32,null,data,w*4);
        }

        static byte[] ReadPixels(BitmapSource image)
        {
            var bytes=new byte[image.PixelWidth*image.PixelHeight*4];
            image.CopyPixels(bytes,image.PixelWidth*4,0);
            return bytes;
        }

        // A document with asymmetric pinned bars, a scrolling gutter and a changing sidebar.
        static BitmapSource Document(int position,int height=368,bool dense=false,int seed=0)
        {
            const int w=520;
            var pixels=new byte[w*height*4];
            for(int y=0;y<height;y++)
            for(int x=0;x<w;x++)
            {
                int p=(y*w+x)*4,n=y+position+seed;
                int v=245;
                if(y<72 || y>=height-39) v=y<72?y+17:height-y+63;
                else if(x<43) v=20+y%15;
                else if(x>=463) v=45+(y+position*13)%164;
                else if(dense || n%30>=5 && n%30<=21 && x%10!=0 && x%79<72)
                    v=(n*7+x*n/13+(n/30)*19)%220;
                pixels[p]=(byte)v;
                pixels[p+1]=(byte)(v/3);
                pixels[p+2]=(byte)(255-v);
            }
            return BitmapSource.Create(w,height,96,96,PixelFormats.Bgr32,null,pixels,w*4);
        }

        static void CheckScrollPreview(LongShot shot)
        {
            var final=shot.Result();
            var original=ReadPixels(final);
            var full=shot.Preview(final.PixelWidth,final.PixelHeight,true);
            Check(System.Linq.Enumerable.SequenceEqual(ReadPixels(full),original),"detail uses the exact confirmed strips");
            var small=shot.Preview(103,92,false);
            var sampled=ReadPixels(small);
            Check(small.PixelWidth<=103 && small.PixelHeight<=92,"bounded long screenshot overview");
            for(int y=0;y<small.PixelHeight;y++)
            for(int x=0;x<small.PixelWidth;x++)
            {
                int a=(int)((x+.5)*final.PixelWidth/small.PixelWidth);
                int b=(int)((y+.5)*final.PixelHeight/small.PixelHeight);
                if(BitConverter.ToInt32(original,4*(b*final.PixelWidth+a))!=BitConverter.ToInt32(sampled,4*(y*small.PixelWidth+x)))
                    throw new InvalidOperationException("overview does not reflect the saved pixels");
            }
        }

        static void TestDocuments()
        {
            foreach(bool dense in new[]{true,false})
            {
                var shot=new LongShot(Document(0,368,dense));
                int at=0;
                foreach(int d in new[]{2,33,109,14,157,23,116,4,81,39,150})
                {
                    at+=d;
                    var raw=ReadPixels(Document(at,368,dense));
                    Check(shot.Append(raw)==Joined.Added,"dynamic page appended at "+at+" / "+dense);
                    Array.Clear(raw,0,raw.Length);
                    Check(shot.Append(Document(at,368,dense))==Joined.Still,"input buffer may be reused");
                }
                var before=ReadPixels(shot.Result());
                Check(shot.Append(Document(at-45,368,dense))==Joined.Backward,"reverse scroll identified");
                Check(shot.Append(Document(at+330,368,dense))==Joined.Uncertain,"missing content not joined");
                Check(shot.Append(Document(at+37,368,dense))==Joined.Added && shot.CanUndo,"resume after reverse or missed frame");
                Check(shot.Undo() && !shot.CanUndo && shot.Extent==368+at && !shot.Undo(),"one bounded undo snapshot");
                Check(System.Linq.Enumerable.SequenceEqual(before,ReadPixels(shot.Result())),"undo restores exact pixels");
                Check(shot.Append(Document(at+27,368,dense))==Joined.Added,"rejoin after undo");
                int h=368+at+27;
                var wanted=ReadPixels(Document(0,h,dense));
                var actual=ReadPixels(shot.Result());
                int wrong=0;
                for(int y=0;y<h;y++)
                    for(int i=(y*520+43)*4;i<(y*520+463)*4;i++)
                        if(actual[i]!=wanted[i]) wrong++;
                Check(wrong==0,"exact moving content and single header/footer on dynamic page: "+wrong);
            }
            var large=new LongShot(Strip(0));
            Check(large.Append(Strip(187))==Joined.Added,"fast scroll with sufficient overlap");
            Check(large.Append(Strip(188))==Joined.Added && large.Extent==428,"one pixel advance");
            bool rejected=false;
            try { large.Append(new byte[2]); } catch(ArgumentException) { rejected=true; }
            Check(rejected && large.Extent==428,"buffer length change is non-destructive");
            var stripes=new LongShot(Strip(0,240,true,true));
            Check(stripes.Append(Strip(17,240,true,true))==Joined.Uncertain,"periodic content beneath pinned bars rejected");
        }

        static BitmapSource Sheet(int position,int width=268,int height=131)
        {
            var data=new byte[width*height*4];
            for(int y=0;y<height;y++)
            for(int x=0;x<width;x++)
            {
                int p=(y*width+x)*4;
                int column=x<35?x:x>=width-15?width-x:x+position;
                data[p]=(byte)column;
                data[p+1]=(byte)(column/256+y);
                data[p+2]=(byte)(column*31+y*7);
            }
            return BitmapSource.Create(width,height,96,96,PixelFormats.Bgr32,null,data,width*4);
        }

        static void TestWideShots()
        {
            var first=Sheet(0);
            var shot=new LongShot(first);
            Check(shot.CanSwitch && !shot.Across,"default vertical direction");
            shot.SwitchDirection();
            Check(shot.Across && shot.Extent==268,"horizontal alignment enabled");
            foreach(int position in new[]{18,76,140,269,270,326,421})
                Check(shot.Append(Sheet(position))==Joined.Added,"spreadsheet append at "+position);
            shot.SwitchDirection();
            Check(shot.Across && !shot.CanSwitch,"cannot change axes midway");
            Check(shot.Append(Sheet(404))==Joined.Backward,"horizontal reverse motion");
            Check(shot.Undo() && shot.Extent==268+326,"undo horizontal pane");
            Check(shot.Append(Sheet(416))==Joined.Added,"resume wide sheet");
            CheckScrollPreview(shot);
            var final=shot.Result();
            Check(final.PixelWidth==684 && final.PixelHeight==131,"native output orientation");
            Check(System.Linq.Enumerable.SequenceEqual(ReadPixels(final),ReadPixels(Sheet(0,684))),
                "all horizontal pixels and both fixed columns preserved");
            var thin=new LongShot(Sheet(0,268,64));
            Check(thin.Across && !thin.CanSwitch && thin.Append(Sheet(77,268,64))==Joined.Added,"low selection auto chooses right scroll");
            var control=new CaptureStrip(new Rect(0,0,268,131),null);
            control.BeginScroll(first);
            control.axis.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Preview(new Border {Background=Ui.Dark,Child=Detach(control)},"scroll-right",670,56);
            control.AppendScroll(ReadPixels(Sheet(27)));
            Check(control.axis.Visibility==Visibility.Collapsed,"direction locked after first success");
            control.Finish();
            Check(control.Result.PixelWidth==295 && control.Result.PixelHeight==131,"horizontal controller output");
        }

        static void Caption(DrawingContext dc,string text,double x,double y,double size,Brush brush,bool bold=false)
        {
            var type=new Typeface(Ui.Face,FontStyles.Normal,bold?FontWeights.SemiBold:FontWeights.Normal,FontStretches.Normal);
            var label=new FormattedText(text,System.Globalization.CultureInfo.GetCultureInfo("zh-CN"),
                FlowDirection.LeftToRight,type,size,brush,1.0);
            dc.DrawText(label,new Point(x,y));
        }

        static void TestReadingPage()
        {
            const int width=560,total=1280;
            var logo=Scenery.Logo(32);
            var landscape=Scenery.Landscape(false,510);
            var sheet=Photos.Render(width,total,dc=>{
                dc.DrawRectangle(Ui.White,null,new Rect(0,0,width,total));
                var area=new Rect(25,86,510,306);
                dc.PushClip(new RectangleGeometry(area,14,14));
                dc.DrawImage(landscape,area); dc.Pop();
                Caption(dc,"从一张截图到一段演示",25,418,27,Ui.Ink,true);
                Caption(dc,"用这四个动作，把想说的重点讲清楚。",26,466,16,Ui.Muted);
                string[] title={"把范围选准","给关键位置画个圈","放一张参考图在旁边","边操作，边讲解"};
                string[] keys={"Ctrl + Shift + F1","O   /   E","Ctrl + T","Ctrl + Shift + F4"};
                string[] words={
                    "拖出选区，或滚动鼠标切换重叠窗口。\n按住 Alt 查看像素，方向键能一次移动一个像素。",
                    "按住 Shift 拖动可以画出正圆。画错了就按 E，\n用橡皮擦划过那一笔，按 Ctrl + Z 可以撤销。",
                    "在图片上滚动鼠标调大小，按住 Ctrl 能调透明度。\n按 F 看完整张图，双击回到原始像素。",
                    "选择 MP4 和需要的音源。先用画笔标出第一步，\n再点「操作」回到下面的窗口，标记会留在画面上。"};
                for(int i=0;i<title.Length;i++)
                {
                    int y=524+i*172;
                    dc.DrawRectangle(Ui.Line,null,new Rect(25,y-12,510,1));
                    dc.DrawRoundedRectangle(Ui.Soft,null,new Rect(25,y+10,42,42),12,12);
                    Caption(dc,"0"+(i+1),36,y+20,16,Ui.Accent,true);
                    Caption(dc,title[i],84,y+14,21,Ui.Ink,true);
                    Caption(dc,words[i],85,y+54,16,Ui.Muted);
                    Caption(dc,keys[i],85,y+112,14,Ui.Accent,true);
                }
            });
            Func<int,int,BitmapSource> page=(pos,h)=>{
                var picture=Photos.Render(width,h,dc=>{
                    dc.DrawImage(sheet,new Rect(0,-pos,width,total));
                    dc.DrawRectangle(Ui.White,null,new Rect(0,0,width,64));
                    dc.DrawImage(logo,new Rect(25,16,32,32));
                    Caption(dc,"拾帧   /   操作笔记",69,19,18,Ui.Ink,true);
                    Caption(dc,"本地示例",474,22,14,Ui.Muted);
                    dc.DrawRectangle(Ui.Line,null,new Rect(0,63,width,1));
                    dc.DrawRectangle(Ui.Paper,null,new Rect(0,h-46,width,46));
                    Caption(dc,"合成页面  ·  长截图拼接测试",25,h-32,13,Ui.Muted);
                });
                return new FormatConvertedBitmap(picture,PixelFormats.Bgr32,null,0);
            };
            var controller=new CaptureStrip(new Rect(0,0,width,540),null);
            controller.BeginScroll(page(0,540));
            controller.inspect.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            foreach(int pos in new[]{72,198,341,469,561,630,740}) controller.AppendScroll(ReadPixels(page(pos,540)));
            Check(controller.Height==270 && controller.undoScroll.IsEnabled,"inline preview stays open over successful joins");
            Preview(new Border {Background=Ui.Dark,Child=Detach(controller)},"scroll-preview",670,270);
            controller.undoScroll.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            controller.inspect.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(controller.Height==56 && !controller.undoScroll.IsEnabled,"preview collapses after undo");
            controller.Finish();
            Check(controller.Result.PixelHeight==1170,"preview cannot change the confirmed scroll result");
            var expected=ReadPixels(page(0,total));
            foreach(var series in new[]{new[]{72,198,341,469,561,630,740},new[]{140,291,478,610,740}})
            {
                var capture=new LongShot(page(0,540));
                foreach(int pos in series)
                {
                    var state=capture.Append(page(pos,540));
                    Check(state==Joined.Added,"reading page at "+pos+" returned "+state);
                }
                CheckScrollPreview(capture);
                var joined=capture.Result();
                Check(System.Linq.Enumerable.SequenceEqual(ReadPixels(joined),expected),"Chinese page, illustration and sticky title match exactly");
                Photos.Save(joined,System.IO.Path.Combine(Out,"scroll-example.png"));
            }
        }

        static void TestLongShots()
        {
            TestDocuments(); TestWideShots(); TestReadingPage();
            var limit=new LongShot(Strip(0,32720));
            Check(limit.Append(Strip(60,32720))==Joined.Limit && limit.Extent==32720 && limit.Count==1,"stop before crossing the image dimension limit");
            var controller=new CaptureStrip(new Rect(0,0,147,240),null);
            controller.BeginScroll(Strip(0));
            controller.AppendScroll(ReadPixels(Strip(71)));
            Check(controller.undoScroll.IsEnabled,"undo visible after scroll");
            Preview(new Border {Background=Ui.Dark,Child=Detach(controller)},"scroll-bar",670,56);
            controller.undoScroll.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            controller.AppendScroll(ReadPixels(Strip(71)));
            Check(!controller.undoScroll.IsEnabled,"controller pauses after reverting");
            controller.pause.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            controller.AppendScroll(ReadPixels(Strip(52)));
            controller.Finish();
            Check(controller.Result.PixelHeight==292 && controller.Failure==null,"resume after undo keeps only accepted rows");
            var shot=new LongShot(Strip(0));
            Check(shot.Append(Strip(0))==Joined.Still,"still frame skipped");
            foreach(var position in new[]{12,75,111,244,312,421,499})
                Check(shot.Append(Strip(position))==Joined.Added,"valid scroll");
            Check(shot.Append(Strip(723))==Joined.Uncertain && shot.Extent==739,"missed portion cannot corrupt output");
            var img=shot.Result(); var wanted=Strip(0,739);
            Check(img.PixelHeight==wanted.PixelHeight,"length");
            byte[] result=new byte[147*739*4], expect=new byte[result.Length];
            img.CopyPixels(result,147*4,0); wanted.CopyPixels(expect,147*4,0);
            Check(System.Linq.Enumerable.SequenceEqual(expect,result),"pixel exact seam");
            var bars=new LongShot(Strip(0,240,true));
            foreach(int pos in new[]{72,133,257})
                Check(bars.Append(Strip(pos,240,true))==Joined.Added,"fixed header and footer");
            var joined=bars.Result();
            for(int row=18;row<joined.PixelHeight-18;row+=7)
                Check(Photos.Pixel(joined,54,row).B==row%256,"fixed bars appear only once");
            var pattern=new LongShot(Strip(0,240,false,true));
            Check(pattern.Append(Strip(6,240,false,true))==Joined.Uncertain,"repetition must not attach");
        }
    }
}
