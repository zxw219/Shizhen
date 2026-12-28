using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Shizhen
{
    static partial class Smoke
    {
        static void Measure(string title,int iterations,Action operation)
        {
            operation();
            var samples=new double[7];
            for(int i=0;i<samples.Length;i++)
            {
                var watch=Stopwatch.StartNew();
                for(int j=0;j<iterations;j++) operation();
                samples[i]=watch.Elapsed.TotalMilliseconds/iterations;
            }
            Array.Sort(samples);
            Console.WriteLine("{0,-34} {1,11:F5} ms   median of 7 warm runs",title,samples[3]);
        }

        // Benchmark the actual audio/video pipe, separate from screen acquisition.
        // The 4K run intentionally passes more than 4 GiB through the streaming AVI header.
        static void EncodeBenchmark(int w,int h,int rate,int frames)
        {
            var path=Path.Combine(Out,"pipeline-"+h+"p"+rate+".mp4");
            if(File.Exists(path)) File.Delete(path);
            var pixels=new byte[w*h*4];
            for(int y=0;y<h;y++)
            for(int x=0;x<w;x++)
            {
                int p=(w*y+x)*4;
                pixels[p]=(byte)(x/13); pixels[p+1]=(byte)(y/8);
                pixels[p+2]=(byte)((x+y)/20);
            }
            var panel=new byte[256*4];
            var watch=Stopwatch.StartNew();
            using(var recorder=new Movie(path,w,h,rate,true))
            using(var mix=new SoundMix(recorder.WriteSound))
            {
                for(int t=0;t<frames;t++)
                {
                    for(int i=0;i<panel.Length;i++) panel[i]=(byte)(t%2==0?255:0);
                    for(int y=48;y<176;y++) Buffer.BlockCopy(panel,0,pixels,(y*w+64)*4,panel.Length);
                    recorder.Write(pixels);
                    mix.Flush((t+1)*SoundMix.Rate/rate);
                }
                mix.Flush(frames*SoundMix.Rate/rate,true);
                recorder.Finish();
            }
            watch.Stop();
            var gray=DecodeFixture(path,"-map 0:v:0 -vf crop=2:2:112:112 -pix_fmt gray -fps_mode passthrough -f rawvideo");
            Check(gray.Length==frames*4,"all synthetic stress frames decoded");
            for(int i=0;i<frames;i++)
                Check(i%2==0?gray[i*4]>230:gray[i*4]<25,"no dropped or repeated benchmark frames");
            CheckSilentTrack(path,frames,rate);
            Console.WriteLine("{0}x{1} target {2} fps: {3} frames ({4:F2} GiB raw) in {5:F2}s; {6:F1} fps incl. startup and finish.",
                w,h,rate,frames,(long)pixels.Length*frames/1073741824d,watch.Elapsed.TotalSeconds,frames/watch.Elapsed.TotalSeconds);
        }

        // Thirty minutes in media time. Small synthetic frames let us test drift and long
        // sample indices without spending half an hour recording or using a live endpoint.
        static void LongTimeline()
        {
            const int rate=30,block=SoundMix.Rate/rate,minute=rate*60,minutes=30;
            const int width=160,height=128,length=minute*minutes,checkRate=4800;
            string path=Path.Combine(Out,"timeline-30min.mp4");
            if(File.Exists(path)) File.Delete(path);
            var pixels=new byte[width*height*4];
            var signal=new[]{new short[block*2],new short[block*2]};
            for(int i=0;i<block;i++)
                signal[0][2*i]=signal[1][2*i+1]=(short)(9000*Math.Sin(2*Math.PI*900*i/SoundMix.Rate));
            var starts=new[]{6,minute-12};
            using(var film=new Movie(path,width,height,rate,true))
            using(var mix=new SoundMix(film.WriteSound))
            {
                for(int frame=0;frame<length;frame++)
                {
                    int local=frame%minute;
                    for(int channel=0;channel<2;channel++)
                    {
                        int offset=local-starts[channel];
                        if(offset==0 || offset==6)
                            for(int y=0;y<32;y++)
                            for(int x=0;x<32*4;x++)
                                pixels[width*4*y+x]=(byte)(offset==0?255:0);
                        if(offset>=0 && offset<6)
                            mix.Put(channel==0?Sound.System:Sound.Microphone,signal[channel],block,(long)frame*block);
                    }
                    film.Write(pixels);
                    mix.Flush((long)(frame+1)*block);
                }
                mix.Flush((long)length*block,true);
                film.Finish();
            }

            var video=DecodeFixture(path,"-map 0:v:0 -vf crop=2:2:14:14 -pix_fmt gray -fps_mode passthrough -f rawvideo");
            // 1/10 of the PCM rate keeps verification memory bounded. One sample is 0.21 ms.
            var audio=DecodeFixture(path,"-map 0:a:0 -ar 4800 -ac 2 -codec:a pcm_s16le -f s16le");
            const int samples=checkRate*60;
            Check(video.Length==4*length && audio.Length>=4*samples*minutes && audio.Length<4*(samples*minutes+128),
                "all 30 minutes decoded without losing a frame or audio block");
            int worst=0;
            for(int m=0;m<minutes;m++)
            {
                int lights=0;
                for(int i=0;i<minute;i++)
                    if(video[4*(m*minute+i)]>180) lights++;
                Check(lights==12,"two visual pulses per minute");
                for(int channel=0;channel<2;channel++)
                {
                    int first=-1,last=-1;
                    for(int i=0;i<samples;i++)
                    {
                        int value=BitConverter.ToInt16(audio,4*(m*samples+i)+2*channel);
                        if(Math.Abs(value)<=2000) continue;
                        if(first<0) first=i;
                        last=i;
                    }
                    int frame=m*minute+starts[channel];
                    Check(video[frame*4]>180 && video[(frame+5)*4]>180 && video[(frame-1)*4]<25 && video[(frame+6)*4]<25,
                        "visual marker decoded at the expected frame");
                    int begin=starts[channel]*checkRate/rate;
                    int error=Math.Max(Math.Abs(first-begin),Math.Abs(last+1-begin-6*checkRate/rate));
                    Check(error<=checkRate/500,"long-run audio/video drift at minute "+(m+1)+" channel "+channel);
                    worst=Math.Max(worst,error);
                }
            }
            Console.WriteLine("30 min timeline: {0} frames, 60 pulse pairs, worst decoded edge difference {1:F3} ms (4800 Hz verification).",length,worst*1000d/checkRate);
        }

        static void CaptureBenchmark(bool hardware)
        {
            const int w=3840,h=2160,rate=60;
            string path=Path.Combine(Out,"live-pipeline-"+(hardware?"nvenc":"software")+".mp4");
            if(File.Exists(path)) File.Delete(path);
            if(hardware && (!EncoderInfo.Get().Nvenc || !Movie.CheckDestination(path,rate,true,w,h,true)))
            {
                Console.WriteLine("NVENC unavailable. Software benchmark only.");
                return;
            }
            var region=new Rect(0,0,w,h);
            var page=new Page(region);
            page.Items.Add(new Mark(Tool.Spotlight,new[]{new Point(w*.2,h*.25),new Point(w*.8,h*.75)},Colors.Orange,4));
            page.Items.Add(new Mark(Tool.Arrow,new[]{new Point(82,h-55),new Point(w-95,70)},Colors.Red,7));
            page.Items.Add(new Mark(Tool.Cover,new[]{new Point(20,20),new Point(196,80)},Colors.Black,7));
            var options=new Recording(page) { Path=path,Rate=rate,Pointer=false,Hardware=hardware,Sources=Sound.System|Sound.Microphone };
            var strip=new CaptureStrip(region,options);
            var baseline=new byte[w*h*4];
            for(int y=0;y<h;y++)
            for(int x=0;x<w;x++)
            {
                int i=4*(y*w+x);
                baseline[i]=(byte)(x/16); baseline[i+1]=(byte)(y/9); baseline[i+2]=(byte)((x+y)/24);
            }
            var buffers=new[]{new byte[baseline.Length],new byte[baseline.Length]};
            int samples=0;
            strip.RecordFrames(slot=>{
                if(strip.Duration>=3.4) { strip.RequestStop(); return buffers[slot]; }
                var data=buffers[slot];
                Buffer.BlockCopy(baseline,0,data,0,data.Length);
                byte value=(byte)(++samples%2==0?0:255);
                for(int y=330;y<380;y++)
                for(int x=420;x<520;x++)
                {
                    int p=(y*w+x)*4;
                    data[p]=data[p+1]=data[p+2]=value;
                }
                return data;
            });
            var marker=DecodeFixture(path,"-map 0:v:0 -vf crop=2:2:436:358 -pix_fmt gray -fps_mode passthrough -f rawvideo");
            int distinct=1;
            for(int i=4;i<marker.Length;i+=4) if(Math.Abs(marker[i]-marker[i-4])>90) distinct++;
            Check(strip.Warning==null && samples==strip.Captured && samples==distinct,"every new frame survives the pipeline");
            Check(Math.Abs(strip.Duration*rate-strip.Timeline)<1,"controller clock and encoded timeline");
            CheckSilentTrack(path,strip.Timeline,rate);
            Console.WriteLine("4K target 60, {0}: {1} independent samples in {2:F3} s, {3:F1} unique fps, held {4:P1}.",
                hardware?"NVENC":"CPU",distinct,(double)strip.Timeline/rate,strip.AverageRate,1.0-distinct/(double)strip.Timeline);
        }

        static void Benchmark()
        {
            Console.WriteLine("Synthetic data only, no display capture, live clipboard or audio endpoints.");
            const int w=3840,h=2160;
            var data=new byte[w*h*4];
            for(int i=0;i<w*h;i++)
            {
                data[i*4]=(byte)(i/w);
                data[i*4+1]=(byte)(i%w);
                data[i*4+2]=(byte)((i/w)/16+(i%w)/32);
            }
            var source=BitmapSource.Create(w,h,96,96,PixelFormats.Bgr32,null,data,w*4);
            source.Freeze();
            var area=Photos.Bounds(source);
            Measure("Construct start view",1,()=>{
                var home=new Home(true);
                home.Close();
            });
            Measure("Construct selection overlay",4,()=>{
                var overlay=new Editor(source,area);
                overlay.Close();
            });
            var editor=new Editor(source,area);
            int n=0;
            Measure("Loupe update",50,()=>{
                editor.Sample(new Point(301+n++%1900,516),true);
            });
            editor.Close();
            var cropped=new Page(new Rect(327,217,1680,1050));
            Measure("Crop 1680x1050 from 4K",1,()=>Photos.Flatten(source,cropped));
            Measure("4K clipboard data (in memory)",1,()=>Local.ImageData(source));
            var marked=new Page(area);
            marked.Items.Add(new Mark(Tool.Arrow,new[]{new Point(600,400),new Point(2100,1800)},Colors.Red,7));
            var converted=Photos.Render(w,h,dc=>Photos.Draw(dc,source,marked));
            var exported=Photos.Flatten(source,marked);
            Measure("4K marked (alpha path)",1,()=>Local.ImageData(converted));
            Measure("4K marked clipboard (in memory)",1,()=>Local.ImageData(exported));
            var diagonal=new Page(area);
            diagonal.Items.Add(new Mark(Tool.Arrow,new[]{new Point(18,40),new Point(w-50,h-40)},Colors.Orange,7));
            Measure("4K live diagonal drag",1,()=>InkFrame.From(diagonal));
            var largeBox=new Page(area);
            largeBox.Items.Add(new Mark(Tool.Box,new[]{new Point(16,40),new Point(w-35,h-53)},Colors.White,4));
            Measure("4K live rectangle drag",1,()=>InkFrame.From(largeBox));
            var focus=new Page(area);
            focus.Items.Add(new Mark(Tool.Spotlight,new[]{new Point(1350,800),new Point(2450,1500)},Colors.White,3));
            var ink=InkFrame.From(focus);
            var pixels=new byte[w*h*4];
            Measure("4K live spotlight composite",3,()=>ink.Blend(pixels));
            var scroll=new LongShot(source);
            Measure("4K unchanged scroll sample",4,()=>Check(scroll.Append(data)==Joined.Still,"stationary"));
            Buffer.BlockCopy(data,w*160*4,data,0,w*(h-160)*4);
            Measure("4K scroll preview pair",10,()=>{
                scroll.Preview(156,170,false); scroll.Preview(450,170,true);
            });
            Measure("4K scroll join + undo",1,()=>{
                Check(scroll.Append(data)==Joined.Added && scroll.Undo(),"append 4K sample");
            });
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"--video")>=0)
            {
                EncodeBenchmark(1920,1080,60,180);
                EncodeBenchmark(3840,2160,24,354);
                CaptureBenchmark(false);
                CaptureBenchmark(true);
                LongTimeline();
            }
        }
    }
}
