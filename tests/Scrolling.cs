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
            foreach(var at in new[]{new Point(-1,-1),new Point(400,0),new Point(0,400),new Point(160,257),new Point(9999,9999)})
            {
                var box=shot.DetailBounds(121,91,at);
                var detail=shot.Preview(121,91,true,at);
                var region=new Int32Rect((int)box.Left,(int)box.Top,(int)box.Width,(int)box.Height);
                var actual=new CroppedBitmap(final,region);
                Check(System.Linq.Enumerable.SequenceEqual(ReadPixels(detail),ReadPixels(actual)),
                    "arbitrary zoom follows saved pixels "+shot.Across+" / "+at);
            }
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
            var host=new Border {Background=Ui.Dark,Child=Detach(controller)};
            Preview(host,"scroll-preview",670,270);
            controller.ShowDetail(new Point(0,520));
            Preview(host,"scroll-inspect",670,270);
            controller.ShowDetail(null);
            controller.undoScroll.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            controller.inspect.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(controller.Height==56 && !controller.undoScroll.IsEnabled,"preview collapses after undo");
            controller.Finish();
            Check(controller.Result.PixelHeight==1170,"preview cannot change the confirmed scroll result");
            var uncertain=new CaptureStrip(new Rect(0,0,width,540),null);
            uncertain.BeginScroll(page(0,540));
            uncertain.AppendScroll(ReadPixels(page(120,540)));
            uncertain.AppendScroll(ReadPixels(Single(Colors.LightBlue,width,540)));
            uncertain.Finish();
            Check(uncertain.Result==null,"unmatched tail must be acknowledged before finishing");
            uncertain.Finish();
            Check(uncertain.Result!=null && uncertain.Result.PixelHeight==660,"explicit finish keeps only confirmed pixels");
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

        static void TestGradientRows()
        {
            const int width=192,height=2160,shift=160;
            byte[] data=new byte[width*(height+shift)*4];
            for(int i=0;i<width*(height+shift);i++)
            {
                data[4*i]=(byte)(i/width);
                data[4*i+1]=(byte)(i%width);
                data[4*i+2]=(byte)((i/width)/16+(i%width)/32);
            }
            var full=BitmapSource.Create(width,height+shift,96,96,PixelFormats.Bgr32,null,data,width*4);
            var shot=new LongShot(new CroppedBitmap(full,new Int32Rect(0,0,width,height)));
            Check(shot.Append(new CroppedBitmap(full,new Int32Rect(0,shift,width,height)))==Joined.Added &&
                System.Linq.Enumerable.SequenceEqual(data,ReadPixels(shot.Result())),"unique gradient rows do not alias after 1024 lines");
        }

        static void TestRepeatedOrders()
        {
            // Every five rows look identical except for the order number in the first column.
            string[] action={"核对发货数量","补录物流编号","打印发货清单","检查收货地址","确认到货时间"};
            string[] state={"待处理","处理中","已完成","需复核","待确认"};
            string[] route={"仓库一组","运输二组","制单小组","收货小组","物流专线"};
            var sheet=Photos.Render(480,960,dc=>{
                for(int j=0;j<24;j++)
                {
                    int id=j%5,y=40*j;
                    dc.DrawRectangle(id%2==0?Ui.White:Ui.Paper,null,new Rect(0,y,480,40));
                    dc.DrawRectangle(Ui.Line,null,new Rect(0,y+39,480,1));
                    Caption(dc,"X"+(1100+j),12,y+9,15,Ui.Muted);
                    Caption(dc,action[id],100,y+9,15,Ui.Ink);
                    Caption(dc,route[id],259,y+9,15,Ui.Muted);
                    Caption(dc,state[id],400,y+9,15,Ui.Accent);
                }
            });
            Func<int,int,BitmapSource> part=(y,h)=>new FormatConvertedBitmap(
                new CroppedBitmap(sheet,new Int32Rect(0,y,480,h)),PixelFormats.Bgr32,null,0);
            foreach(int step in new[]{30,64,90,120,150,175,190,205,210,215,220,225,230,235,240,245,250,255,260,280,300,330,430})
            {
                var shot=new LongShot(part(0,320));
                var result=shot.Append(part(step,320));
                if(step==230 || step==30) Check(result==Joined.Added,"order table joined at "+step);
                if(result==Joined.Added)
                    Check(step<320 && shot.Extent==320+step &&
                        System.Linq.Enumerable.SequenceEqual(ReadPixels(shot.Result()),ReadPixels(part(0,320+step))),
                        "order IDs must never skip rows at "+step);
                else Check(shot.Extent==320 && shot.Count==1,"uncertain order join preserves last image");
                if(step==230) Photos.Save(shot.Result(),System.IO.Path.Combine(Out,"order-join.png"));
            }
            LongShot periodic=null;
            var shorter=new byte[147*320*4];
            var period=ReadPixels(Strip(0,240));
            foreach(int pos in new[]{0,270})
            {
                for(int y=0;y<320;y++) Buffer.BlockCopy(period,147*4*((pos+y)%240),shorter,y*147*4,147*4);
                if(pos==0) periodic=new LongShot(BitmapSource.Create(147,320,96,96,PixelFormats.Bgr32,null,shorter,147*4));
                else Check(periodic.Append(shorter)==Joined.Uncertain && periodic.Extent==320,"ambiguous long repeat");
            }
        }

        static BitmapSource Table(int shift,int period,int ids,int header,int bar)
        {
            var pixels=new int[480*320];
            for(int y=0;y<320;y++)
            for(int x=0;x<480;x++)
            {
                int n=y+shift;
                int color=y<header?y*655+x:
                    bar==1 && x>475 && y>40+shift/5 && y<105+shift/5?0x777777:
                    bar==2 && x>475?shift*432+y*253:
                    n%40<2?0xE9EAF2:
                    n%40<11 || n%40>29 || x%120<9 || x%120>107?0xffffff:
                    ((x<ids?n:n%period)*23791+x*61)&0xffffff;
                pixels[y*480+x]=color;
            }
            return BitmapSource.Create(480,320,96,96,PixelFormats.Bgr32,null,pixels,480*4);
        }

        static void TestTableBands()
        {
            bool full=Array.IndexOf(Environment.GetCommandLineArgs(),"--benchmark")>=0;
            int total=0,accepted=0,clear=0,matched=0;
            foreach(int bar in new[]{0,1,2})
            foreach(int header in full?new[]{0,40,64}:new[]{40})
            foreach(int ids in full?new[]{0,14,50,90,120,300,480}:new[]{0,14,480})
            foreach(int period in full?new[]{120,160,200,240,280,320}:new[]{200})
            {
                var first=Table(0,period,ids,header,bar);
                foreach(int shift in full?new[]{20,35,64,105,118,140,160,170,185,200,215,230,240,250,270,290,300}:new[]{20,230,240})
                {
                    if(shift>=320-header) continue;
                    var shot=new LongShot(first);
                    bool added=shot.Append(Table(shift,period,ids,header,bar))==Joined.Added;
                    Check(shot.Extent==320+(added?shift:0),"repeated table under a fixed header, shift "+shift+
                        ", period "+period+", ID width "+ids+", bar "+bar+", header "+header);
                    total++;
                    if(added) accepted++;
                    if(ids==0 || shift>(320-header)/2) continue;
                    clear++;
                    if(added) matched++;
                }
            }
            Check(matched*10>=clear*9,"accept distinct table rows with ample overlap");
            if(full) Console.WriteLine("Tables: {0}/{1} correct joins, {2}/{3} with IDs and >=50% overlap. No wrong joins.",
                accepted,total,matched,clear);
        }

        static void TestLongShots()
        {
            TestTableBands();
            TestDocuments(); TestWideShots(); TestReadingPage(); TestRepeatedOrders(); TestGradientRows();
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
