using System;
using System.IO;
using System.Diagnostics;
using System.Linq;
using System.Windows.Media.Imaging;
using System.Windows;
using System.Windows.Media;

namespace Shizhen
{

    static partial class Smoke
    {
        static byte[] DecodeFixture(string path,string options)
        {
            var spec=new ProcessStartInfo(Movie.FindTool(),"-v error -nostdin -i \""+path+"\" "+options+" pipe:1")
            { UseShellExecute=false,RedirectStandardOutput=true,CreateNoWindow=true };
            using(var decoder=Process.Start(spec))
            using(var data=new MemoryStream())
            {
                var drain=decoder.StandardOutput.BaseStream.CopyToAsync(data);
                if(!decoder.WaitForExit(15000))
                {
                    EncoderInfo.Stop(decoder); throw new TimeoutException("Test decode timed out");
                }
                drain.GetAwaiter().GetResult();
                Check(decoder.ExitCode==0,"fixture decode");
                return data.ToArray();
            }
        }

        static void CheckSilentTrack(string path,int frames,int rate=24)
        {
            var pcm=DecodeFixture(path,"-map 0:a:0 -codec:a pcm_s16le -f s16le");
            int samples=pcm.Length/4;
            int target=frames*SoundMix.Rate/rate;
            Check(samples>=target && samples<target+1024,"stereo audio duration including AAC padding");
            Check(pcm.All(v=>v==0),"no live audio in fixture");
        }

        static void TestAudioSync()
        {
            // Two gated calibration signals have separate channels and matching white panels.
            // Each edge must survive the mixer, AVI transport, AAC priming and MP4 mux.
            const int rate=30,frames=90,block=SoundMix.Rate/rate;
            var starts=new[]{9,34}; var ends=new[]{45,81};
            string path=Path.Combine(Out,"sync-calibration.mp4");
            if(File.Exists(path)) File.Delete(path);
            var levels=new Recording();
            levels.SetGain(Sound.System,50);
            levels.SetGain(Sound.Microphone,125);
            using(var file=new Movie(path,128,64,rate,true))
            using(var mixer=new SoundMix(file.WriteSound,levels))
            {
                var picture=new byte[128*64*4];
                for(int t=0;t<frames;t++)
                {
                    for(int ch=0;ch<2;ch++)
                    {
                        bool on=t>=starts[ch] && t<ends[ch];
                        var signal=new short[block*2];
                        if(on)
                            for(int i=0;i<block;i++)
                                signal[2*i+ch]=(short)(8000*Math.Sin(2*Math.PI*(997+ch*706)*(t*block+i)/SoundMix.Rate));
                        mixer.Put(ch==0?Sound.System:Sound.Microphone,signal,block,t*block);
                        for(int y=0;y<64;y++)
                        for(int x=ch*64;x<(ch+1)*64;x++)
                        for(int c=0;c<3;c++) picture[(y*128+x)*4+c]=(byte)(on?255:0);
                    }
                    file.Write(picture);
                    mixer.Flush((t+1)*block);
                }
                mixer.Flush(frames*block,true);
                file.Finish();
            }
            var visual=DecodeFixture(path,"-map 0:v:0 -vf scale=2:1:flags=area -pix_fmt gray -fps_mode passthrough -f rawvideo");
            var pcm=DecodeFixture(path,"-map 0:a:0 -codec:a pcm_s16le -f s16le");
            Check(visual.Length==2*frames && pcm.Length>=4*block*frames,"complete calibration timeline");
            for(int ch=0;ch<2;ch++)
            {
                var white=Enumerable.Range(0,frames).Where(t=>visual[2*t+ch]>128).ToArray();
                Check(white.SequenceEqual(Enumerable.Range(starts[ch],ends[ch]-starts[ch])),"visual sync panels");
                int first=-1,last=-1;
                double power=0;
                for(int i=0;i<block*frames;i++)
                {
                    int sample=BitConverter.ToInt16(pcm,4*i+2*ch);
                    if(Math.Abs(sample)>1900)
                    {
                        if(first<0) first=i;
                        last=i;
                    }
                    power+=(double)sample*sample;
                }
                int lead=first-white.First()*block,tail=last+1-(white.Last()+1)*block;
                double peak=Math.Sqrt(2*power/(white.Length*block));
                Check(Math.Abs(lead)<SoundMix.Rate/500 && Math.Abs(tail)<SoundMix.Rate/500,"picture/audio edges aligned within two milliseconds");
                Check(Math.Abs(peak/(ch==0?4000:10000)-1)<.08,"independent source gains in decoded file");
                Console.WriteLine("Calibration channel {0}: edges {1}/{2} samples, sine peak {3:F0}.",ch+1,lead,tail,peak);
            }
        }

        static void TestTrim()
        {
            string source=Path.Combine(Out,"sync-calibration.mp4");
            var before=File.ReadAllBytes(source);
            string clip=Path.Combine(Out,"selected-clip.mp4");
            if(File.Exists(clip)) File.Delete(clip);
            double reported=0;
            var token=System.Threading.CancellationToken.None;
            Movie.Trim(source,clip,.30,1.50,30,token,seconds=>reported=seconds);
            Check(reported>.9 && File.ReadAllBytes(source).SequenceEqual(before),"trim progress, original file retained");
            var visual=DecodeFixture(clip,"-map 0:v:0 -vf scale=2:1:flags=area -pix_fmt gray -fps_mode passthrough -f rawvideo");
            Check(visual.Length==72 && Enumerable.Range(0,36).All(n=>visual[n*2]>220 && (visual[n*2+1]>128)==(n>=25)),
                "trim keeps exactly the selected frames");
            var pcm=DecodeFixture(clip,"-map 0:a:0 -codec:a pcm_s16le -f s16le");
            int second=Enumerable.Range(0,pcm.Length/4).First(i=>Math.Abs((int)BitConverter.ToInt16(pcm,4*i+2))>1800);
            Check(Math.Abs(second-25*1600)<96 && pcm.Length/4>=57600 && pcm.Length/4<58624,
                "selected audio starts at the selected frame");
            bool collision=false;
            try { Movie.Trim(source,clip,0,.3,24,token); } catch(IOException) { collision=true; }
            Check(collision,"trim cannot overwrite an old export");
            string silent=Path.Combine(Out,"held-source.mp4");
            string tail=Path.Combine(Out,"held-selection.mp4");
            if(File.Exists(silent)) File.Delete(silent);
            if(File.Exists(tail)) File.Delete(tail);
            using(var movie=new Movie(silent,160,128,30))
            {
                var frame=new byte[160*128*4];
                for(int t=0;t<150;t++) movie.Write(frame);
                for(int i=0;i<frame.Length;i++) frame[i]=255;
                movie.Write(frame);
                Array.Clear(frame,0,frame.Length);
                movie.Write(frame,29);
                movie.Finish();
            }
            using(var cancel=new System.Threading.CancellationTokenSource())
            {
                cancel.Cancel();
                bool stopped=false;
                try { Movie.Trim(silent,tail,5.2,5.9,30,cancel.Token); } catch(OperationCanceledException) { stopped=true; }
                Check(stopped && !File.Exists(tail),"cancelled trim leaves no output");
            }
            var temporary=Directory.GetFiles(Out,"Shizhen-*.recover.mp4");
            foreach(double stopAt in new[]{0.0,.7,1.9})
            using(var cancel=new System.Threading.CancellationTokenSource())
            {
                bool stopped=false;
                try { Movie.Trim(source,tail,0,2.5,30,cancel.Token,seconds=>{ if(seconds>=stopAt) cancel.Cancel(); }); }
                catch(OperationCanceledException) { stopped=true; }
                Check(stopped && !File.Exists(tail) && !Directory.GetFiles(Out,"Shizhen-*.recover.mp4").Except(temporary).Any() &&
                    before.SequenceEqual(File.ReadAllBytes(source)),"cancel active or finishing trim without changing original at "+stopAt);
            }
            bool raced=false;
            try
            {
                try { Movie.Trim(source,tail,0,1.8,30,token,seconds=>{
                    if(!File.Exists(tail)) File.WriteAllText(tail,"other recording");
                }); }
                catch(IOException) { raced=true; }
                Check(raced && File.ReadAllText(tail)=="other recording" &&
                    !Directory.GetFiles(Out,"Shizhen-*.recover.mp4").Except(temporary).Any(),"late trim collision keeps both original files");
            }
            finally { if(File.Exists(tail)) File.Delete(tail); }
            Movie.Trim(silent,tail,5.2,5.9,30,token);
            var white=DecodeFixture(tail,"-map 0:v:0 -vf crop=2:2:8:8 -pix_fmt gray -fps_mode passthrough -f rawvideo");
            Check(white.Length==4*21 && white.All(x=>x>225),"a trim entirely inside a held frame retains the visible still image");
        }

        static void TestTrimRates()
        {
            string id=Guid.NewGuid().ToString("N");
            string input=Path.Combine(Out,"rates-"+id+".mp4"),output=Path.Combine(Out,"cut-"+id+".mp4");
            int[] rates={24,30,60};
            foreach(int source in rates)
            {
                int start=4*source+1,end=4*source+source/3+3;
                try
                {
                    using(var movie=new Movie(input,96,96,source))
                    {
                        var black=new byte[96*96*4];
                        var white=Enumerable.Repeat((byte)255,black.Length).ToArray();
                        for(int i=0;i<source*5;i++) movie.Write(i>=start && i<end?black:white);
                        movie.Finish();
                    }
                    foreach(int rate in rates)
                    {
                        Movie.Trim(input,output,(double)start/source,(double)end/source,rate,System.Threading.CancellationToken.None);
                        var pixels=DecodeFixture(output,"-vf crop=2:2:8:8 -pix_fmt gray -fps_mode passthrough -f rawvideo");
                        int count=((end-start)*rate+source-1)/source;
                        Check(pixels.Length==4*count && pixels.All(value=>value<15),
                            "rate change excludes both sides of the selection "+source+" to "+rate);
                        File.Delete(output);
                    }
                }
                finally
                {
                    if(File.Exists(output)) File.Delete(output);
                    if(File.Exists(input)) File.Delete(input);
                }
            }
        }

        static void TestCaptureTiming(int rate)
        {
            string output=Path.Combine(Out,"timing-"+rate+".mp4");
            if(File.Exists(output)) File.Delete(output);
            var bounds=new Rect(0,0,320,180);
            var settings=new Recording(PreparedInk()) { Path=output,Sources=Sound.System|Sound.Microphone,Rate=rate };
            var strip=new CaptureStrip(bounds,settings);
            var ink=new Page(bounds);
            ink.Items.Add(new Mark(Tool.Pen,new[]{new Point(24,62),new Point(190,62)},Colors.Red,13));
            var painted=InkFrame.From(ink);
            var buffers=new[]{new byte[320*180*4],new byte[320*180*4]};
            int samples=0;
            using(var pause=new System.Threading.ManualResetEventSlim())
            {
                var worker=System.Threading.Tasks.Task.Run(()=>strip.RecordFrames(slot=>{
                    var frame=buffers[slot];
                    Array.Clear(frame,0,frame.Length);
                    for(int i=320*108*4;i<320*164*4;i++) frame[i]=255;
                    int tick=++samples;
                    if(tick==3) System.Threading.Thread.Sleep(190);
                    if(tick==6 || tick==12 || tick==17)
                        for(int i=0;i<320*30*4;i++) frame[i]=255; // In-flight data which must never be encoded.
                    if(tick==6) { strip.SetPaused(true); pause.Set(); }
                    if(tick==12) { strip.SetPaused(true); strip.SetPaused(false); }
                    if(tick==17)
                    {
                        if(rate==24) { strip.RequestStop(); return frame; }
                        if(rate==30) return null;
                        throw new System.ComponentModel.Win32Exception(5);
                    }
                    // Change both the subject and the mark at the END of the slow grab.
                    if(tick>=3 && tick<11)
                        for(int y=45;y<73;y++)
                        for(int x=226;x<264;x++)
                            for(int c=0;c<3;c++) frame[4*(y*320+x)+c]=255;
                    strip.tools.Ink.Frame=tick>=3 && tick<11?painted:null;
                    return frame;
                }));
                try
                {
                    Check(pause.Wait(8000),"synthetic controller reached pause");
                    System.Threading.Thread.Sleep(210);
                    Check(System.Threading.Volatile.Read(ref samples)==6,"paused worker cannot sample another frame");
                }
                finally { strip.SetPaused(false); }
                worker.GetAwaiter().GetResult();
            }
            Check(samples==17 && (strip.Warning!=null)==(rate!=24) && File.Exists(output),"interruption retains playable clip");
            var discarded=DecodeFixture(output,"-map 0:v:0 -vf crop=2:2:222:14 -pix_fmt gray -fps_mode passthrough -f rawvideo");
            Check(discarded.Length>0 && discarded.All(sample=>sample<16),"frame that crosses pause or stop was not discarded");
            string timeline="-map 0:v:0 -vf fps="+rate+",";
            var raw=DecodeFixture(output,timeline+"crop=2:2:86:62 -pix_fmt bgr24 -fps_mode passthrough -f rawvideo");
            int frames=raw.Length/12;
            Check(strip.Timeline==frames && strip.Captured==14 && discarded.Length/4<=strip.Captured+1 &&
                frames>discarded.Length/4,"stalled frames extend timestamps without resending the same pixels");
            var colored=Enumerable.Range(0,frames).Where(i=>raw[i*12+2]>175 && raw[i*12]<90).ToArray();
            Check(colored.Length>=6 && colored.First()>=(int)(rate*.18)+1 && colored.Last()<frames-1,
                "a capture stall never backdates new ink at "+rate+" fps");
            Check(colored.Last()-colored.First()+1==colored.Length,"live ink persists until the clear action");
            var subject=DecodeFixture(output,timeline+"crop=2:2:240:52 -pix_fmt gray -fps_mode passthrough -f rawvideo");
            Check(subject.Length==frames*4 && Enumerable.Range(0,frames).Where(i=>subject[i*4]>160).SequenceEqual(colored),
                "new subject pixels and late ink have matching timing");
            var masks=DecodeFixture(output,timeline+"crop=162:2:80:130 -pix_fmt gray -fps_mode passthrough -f rawvideo");
            Check(masks.Length==frames*324,"all shield frames decoded");
            Check(Enumerable.Range(0,frames).All(i=>masks[i*324+5]<16 && masks[i*324+70]>235 && masks[i*324+120]<16),
                "both redactions present in the first, repeated and final video frames");
            CheckSilentTrack(output,frames,rate);
            Console.WriteLine("Controller at "+rate+" fps: "+frames+" decoded, ink from "+colored.First()+" to "+colored.Last()+", pause and salvage passed.");
            strip.Finish();
        }

        static void TestBlockedStop(int rate,int delay)
        {
            string path=Path.Combine(Out,"stop-"+rate+".mp4");
            if(File.Exists(path)) File.Delete(path);
            var options=new Recording { Path=path,Sources=Sound.System|Sound.Microphone,Rate=rate };
            var strip=new CaptureStrip(new Rect(0,0,160,128),options);
            var black=new byte[160*128*4];
            int calls=0;
            using(var started=new System.Threading.ManualResetEventSlim())
            using(var release=new System.Threading.ManualResetEventSlim())
            {
                var worker=System.Threading.Tasks.Task.Run(()=>strip.RecordFrames(slot=>{
                    if(++calls<=5) return black;
                    started.Set();
                    if(!release.Wait(5000)) throw new TimeoutException("blocked fixture");
                    return Enumerable.Repeat((byte)255,black.Length).ToArray();
                }));
                try
                {
                    Check(started.Wait(6000),"reached blocked grab");
                    System.Threading.Thread.Sleep(delay);
                    strip.RequestStop();
                    System.Threading.Thread.Sleep(90);
                }
                finally { release.Set(); }
                worker.GetAwaiter().GetResult();
            }
            var video=DecodeFixture(path,"-map 0:v:0 -vf fps="+rate+",crop=2:2:8:8 -pix_fmt gray -fps_mode passthrough -f rawvideo");
            int frames=video.Length/4;
            Check(video.All(v=>v<16) && calls==6 && strip.Captured==5 && strip.Warning==null,
                "never emit the white frame that returned after Stop");
            Check(frames==strip.Timeline && frames==Math.Ceiling(strip.Duration*rate),"tail ends on the first frame boundary after Stop");
            CheckSilentTrack(path,frames,rate);
            Console.WriteLine("Blocked Stop at {0} fps: active {1:F3} s, output {2:F3} s",rate,strip.Duration,(double)frames/rate);
        }

        static void TestCaptureRecovery()
        {
            var area=new Rect(0,0,160,128);
            var buffers=new[]{new byte[160*128*4],new byte[160*128*4]};
            var before=Directory.GetFiles(Out,"Shizhen-*.mp4");
            foreach(string failure in new[]{"empty","device","unexpected","overload"})
            {
                string path=Path.Combine(Out,"recovery-"+failure+".mp4");
                if(File.Exists(path)) File.Delete(path);
                var settings=new Recording {Path=path,Sources=Sound.System,Rate=30};
                var strip=new CaptureStrip(area,settings);
                int calls=0;
                bool firstFailed=false;
                try
                {
                    strip.RecordFrames(slot=>{
                        calls++;
                        if(calls==1 && failure!="empty") return buffers[slot];
                        if(failure=="unexpected") throw new InvalidOperationException("synthetic source failure");
                        if(failure!="overload") throw new System.Runtime.InteropServices.ExternalException("synthetic loss");
                        if(calls>2) throw new InvalidOperationException("controller failed to stop on overload");
                        System.Threading.Thread.Sleep(2050);
                        for(int i=0;i<buffers[slot].Length;i++) buffers[slot][i]=255;
                        return buffers[slot];
                    });
                }
                catch(System.Runtime.InteropServices.ExternalException) { firstFailed=true; }
                if(failure=="empty")
                    Check(firstFailed && calls==1 && !File.Exists(path),"no empty file after first-frame failure");
                else
                {
                    Check(!firstFailed && calls==2 && File.Exists(path) && !String.IsNullOrEmpty(strip.Warning),
                        "partial video retained after "+failure);
                    var frames=DecodeFixture(path,"-map 0:v:0 -vf crop=2:2:8:8 -pix_fmt gray -fps_mode passthrough -f rawvideo");
                    Check(frames.Length==4 && frames.All(x=>x<16),"keep only the last confirmed frame on "+failure);
                    CheckSilentTrack(path,1,30);
                }
                Check(!Directory.GetFiles(Out,"Shizhen-*.mp4").Except(before).Any(),"no dangling temporary file after "+failure);
            }
            Console.WriteLine("Recovery: empty capture, device loss and over 2 seconds of backpressure passed.");
        }

        static void TestGifTiming()
        {
            string path=Path.Combine(Out,"gif-timing.gif");
            if(File.Exists(path)) File.Delete(path);
            var frame=new byte[160*96*4];
            using(var movie=new Movie(path,160,96,12))
            {
                movie.Write(frame);
                for(int i=0;i<frame.Length;i++) frame[i]=255;
                movie.Write(frame,10);
                movie.Finish();
            }
            using(var stream=File.OpenRead(path))
            {
                var gif=new GifBitmapDecoder(stream,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);
                Check(gif.Frames.Count==2,"GIF holds a single frame over a capture gap");
                int delay=gif.Frames.Sum(frameInfo=>(int)(ushort)((BitmapMetadata)frameInfo.Metadata).GetQuery("/grctlext/Delay"));
                Check(Math.Abs(delay-100)<=1,"one-second GIF does not repeat a long penultimate delay");
            }
        }

        static void TestFineDetail()
        {
            const int w=2304,h=1280,crop=256;
            string path=Path.Combine(Out,"video-detail.mp4");
            if(File.Exists(path)) File.Delete(path);
            var page=new Page(new Rect(0,0,w,h));
            page.Items.Add(new Mark(Tool.Cover,new[]{new Point(32,88),new Point(224,118)},Colors.Blue,2));
            var layout=new Recording(page);
            var bars=new[]{Colors.Red,Colors.Lime,Colors.Blue,Colors.White};
            var source=Photos.Render(w,h,dc=>{
                dc.DrawRectangle(Brushes.White,null,page.Frame);
                for(int i=0;i<4;i++) dc.DrawRectangle(new SolidColorBrush(bars[i]),null,new Rect(i*64,0,64,32));
                for(int i=0;i<256;i+=2) dc.DrawRectangle(Brushes.Black,null,new Rect(i,32,1,18));
                new Mark(Tool.Text,new[]{new Point(4,54)},Colors.DarkBlue,1,"小字 2026 · 拾帧 1234").Draw(dc);
                new Mark(Tool.Text,new[]{new Point(46,90)},Colors.Red,1,"不应出现在视频里").Draw(dc);
            });
            var pixels=new byte[w*h*4];
            source.CopyPixels(pixels,w*4,0);
            layout.Blackout(pixels);
            using(var movie=new Movie(path,w,h,60))
            {
                movie.Write(pixels);
                movie.Write(pixels,4);
                movie.Finish();
            }
            var raw=DecodeFixture(path,"-map 0:v:0 -vf fps=60,crop=256:128:0:0 -pix_fmt bgr24 -fps_mode passthrough -f rawvideo");
            Check(raw.Length==crop*128*3*6,"silent MP4 holds exactly four missing ticks");
            for(int i=0;i<4;i++)
            {
                int at=(crop*16+i*64+32)*3;
                Check(Math.Abs(raw[at]-bars[i].B)<7 && Math.Abs(raw[at+1]-bars[i].G)<7 &&
                    Math.Abs(raw[at+2]-bars[i].R)<7,"decoded primary and neutral colors");
            }
            for(int x=0;x<crop;x++)
                Check(Math.Abs(raw[(crop*42+x)*3]-(x%2)*255)<25,"single-pixel luma stripes");
            int dark=0,missed=0;
            for(int y=54;y<84;y++)
            for(int x=0;x<crop;x++)
                if(pixels[(w*y+x)*4+1]<90)
                {
                    dark++;
                    if(raw[(crop*y+x)*3+1]>140) missed++;
                }
            Check(dark>90 && missed*100<dark,"small dark-blue text retains over 99% of strong strokes");
            int brightest=0;
            for(int f=0;f<6;f++)
            for(int y=92;y<114;y++)
            for(int x=40;x<216;x+=4)
                brightest=Math.Max(brightest,raw[((f*128+y)*crop+x)*3+2]);
            Check(brightest<15,"no red letters in the covered region");
            Console.WriteLine("Detail: {0} strong text pixels, {1} missed. Colors, 1px lines and fixed mask passed.",dark,missed);
        }

        static void TestPreflight()
        {
            string name=Path.Combine(Out,"preflight-"+Guid.NewGuid().ToString("N"));
            string occupied=name+".mp4";
            var existing=Directory.GetFiles(Out,"Shizhen-*");
            Movie.CheckDestination(occupied,60,true);
            Movie.CheckDestination(name+".gif",12,false);
            Check(!File.Exists(occupied) && !File.Exists(name+".gif") && !Directory.GetFiles(Out,"Shizhen-*").Except(existing).Any(),
                "silent encoder probes leave no files");
            try
            {
                File.WriteAllText(occupied,"do not replace");
                int blocked=0;
                foreach(var path in new[]{occupied,Path.Combine(occupied,"unwritable.mp4"),Path.Combine(name,"missing.mp4")})
                {
                    try { Movie.CheckDestination(path,30,false); } catch(IOException) { blocked++; }
                }
                Check(blocked==3 && File.ReadAllText(occupied)=="do not replace","destination check cannot clobber data");
            }
            finally { if(File.Exists(occupied)) File.Delete(occupied); }
            int count=0;
            var trial=SoundTrial.Record(new Recording {Sources=Sound.System|Sound.Microphone},
                System.Threading.CancellationToken.None,(now,sys,mic)=>{
                    Check(sys==0 && mic==0 && now>=count,"only synthetic silence in trial");
                    count=now;
                });
            Check(count==SoundTrial.Seconds*SoundMix.Rate && trial.Length==44+count*4 &&
                System.Text.Encoding.ASCII.GetString(trial,0,4)=="RIFF" && BitConverter.ToInt32(trial,4)==trial.Length-8 &&
                BitConverter.ToInt16(trial,22)==2 && BitConverter.ToInt32(trial,24)==SoundMix.Rate &&
                BitConverter.ToInt32(trial,40)==trial.Length-44 && trial.Skip(44).All(x=>x==0),
                "three-second trial WAV stays in memory, without playback or live devices");
        }

        static void TestInterruptedMovie()
        {
            string id=Guid.NewGuid().ToString("N");
            string path=Path.Combine(Out,"interrupted-"+id+".mp4");
            string fragment=Path.Combine(Out,"snapshot-"+id+".partial.mp4");
            string recovered=Path.Combine(Out,"repaired-"+id+".mp4");
            string legacy=Path.Combine(Out,"fallback-"+id+".mp4");
            string failed=null;
            const int frames=180;
            var pixels=new byte[320*180*4];
            try
            {
                using(var recorder=new Movie(path,320,180,30,true))
                {
                    failed=recorder.Partial;
                    for(int tick=0;tick<frames;tick++)
                    {
                        for(int y=0;y<80;y++)
                            for(int p=y*320*4;p<y*320*4+200;p++) pixels[p]=(byte)(tick%2==0?255:0);
                        recorder.Write(pixels);
                        recorder.WriteSound(new byte[6400]);
                    }
                    using(var source=new FileStream(failed,FileMode.Open,FileAccess.Read,FileShare.ReadWrite))
                    using(var copy=new FileStream(fragment,FileMode.CreateNew,FileAccess.Write)) source.CopyTo(copy);
                    var problem=recorder.Preserve(new IOException("simulated disk error"));
                    Check(problem.Message.Contains(failed),"failure identifies the retained file");
                }
                Check(!File.Exists(path) && File.Exists(failed),"unexpected interruption leaves a repairable source");
                long size=new FileInfo(fragment).Length;
                Movie.Recover(fragment,recovered);
                var video=DecodeFixture(recovered,"-map 0:v:0 -vf crop=2:2:8:8 -pix_fmt gray -fps_mode passthrough -f rawvideo");
                int recoveredFrames=video.Length/4;
                Check(recoveredFrames>=frames-75 && recoveredFrames<=frames && new FileInfo(fragment).Length==size,
                    "recover a growing MP4 without altering the source");
                for(int n=0;n<recoveredFrames;n++)
                    Check(n%2==0?video[n*4]>230:video[n*4]<25,"recovered video sequence");
                var audio=DecodeFixture(recovered,"-map 0:a:0 -codec:a pcm_s16le -f s16le");
                Check(Math.Abs(audio.Length/4-recoveredFrames*1600)<3200 && audio.All(b=>b==0),"recovered audio stays aligned");
                long repairedSize=new FileInfo(recovered).Length;
                bool blocked=false;
                try { Movie.Recover(fragment,recovered); } catch(IOException) { blocked=true; }
                Check(blocked && new FileInfo(recovered).Length==repairedSize,"recovery never replaces an existing file");
                Console.WriteLine("Recovered {0} of {1} frames from a still-growing MP4 with audio.",recoveredFrames,frames);
                var older=new EncoderInfo(Movie.FindTool()," V..... libx264\n A..... aac","Muxer mp4");
                using(var recorder=new Movie(legacy,320,180,30,true,older))
                {
                    for(int tick=0;tick<61;tick++)
                    {
                        recorder.Write(pixels);
                        recorder.WriteSound(new byte[6400]);
                    }
                    recorder.Finish();
                }
                CheckSilentTrack(legacy,61,30);
                // Truncate inside a live fragment, before the encoder has written its final index.
                long cut=size-size/5-7;
                using(var broken=new FileStream(fragment,FileMode.Open,FileAccess.Write)) broken.SetLength(cut);
                Movie.Recover(fragment,path);
                EncoderInfo.Run(Movie.FindTool(),"-xerror -i \""+path+"\" -map 0:v:0 -map 0:a:0 -f null -");
                var earlier=DecodeFixture(path,"-map 0:v:0 -vf crop=2:2:8:8 -pix_fmt gray -fps_mode passthrough -f rawvideo");
                Check(earlier.Length>=4*60 && earlier.Length<=video.Length && earlier.SequenceEqual(video.Take(earlier.Length)) &&
                    new FileInfo(fragment).Length==cut,"truncation keeps a decodable prefix and the damaged original");
                File.Delete(path);
                using(var broken=new FileStream(fragment,FileMode.Open,FileAccess.Write)) broken.SetLength(32);
                blocked=false;
                try { Movie.Recover(fragment,path); } catch(IOException) { blocked=true; }
                Check(blocked && !File.Exists(path) && new FileInfo(fragment).Length==32,"fragment without video cannot claim success");
            }
            finally
            {
                foreach(var test in new[]{path,fragment,recovered,failed,legacy})
                    if(test!=null && File.Exists(test)) File.Delete(test);
            }
        }

        static void TestVideo()
        {
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"--video")<0) return;
            bool invalid=false;
            try { using(new Movie(Path.Combine(Out,"invalid.gif"),321,181,12,true)) { } }
            catch(ArgumentException) { invalid=true; }
            Check(invalid && !File.Exists(Path.Combine(Out,"invalid.gif")),"GIF audio refused before launch");
            TestPreflight();
            TestGifTiming();
            TestFineDetail();
            TestAudioSync();
            TestTrim();
            TestTrimRates();
            TestCaptureTiming(24); TestCaptureTiming(30); TestCaptureTiming(60);
            foreach(int rate in new[]{24,30,60})
                foreach(int delay in new[]{0,250,650}) TestBlockedStop(rate,delay);
            TestCaptureRecovery();
            TestInterruptedMovie();
            RecorderDemo();
            foreach(int rate in new[]{24,30,60})
            foreach(int length in rate==24?new[]{1,12,120,360}:new[]{1,rate*2+1})
            {
                var voiced=Path.Combine(Out,"silent-track-"+rate+"fps-"+length+".mp4");
                if(File.Exists(voiced)) File.Delete(voiced);
                using(var recorder=new Movie(voiced,321,181,rate,true))
                using(var audio=new SoundMix(recorder.WriteSound))
                {
                    var plane=new byte[321*181*4];
                    for(int tick=0;tick<length;tick++)
                    {
                        audio.Flush(tick*SoundMix.Rate/rate);
                        plane[0]=(byte)(tick&255);
                        recorder.Write(plane);
                    }
                    audio.Flush(length*SoundMix.Rate/rate,true);
                    recorder.Finish();
                }
                Check(new FileInfo(voiced).Length>128,"MP4 with digital silence");
                CheckSilentTrack(voiced,length,rate);
                var picture=DecodeFixture(voiced,"-map 0:v:0 -vf crop=2:2:50:50 -pix_fmt bgr24 -fps_mode passthrough -f rawvideo");
                Check(picture.Length==length*12,"decode all frames at "+rate+" fps");
                Console.WriteLine("PCM / H.264 encoded for "+length+" frames at "+rate+" fps");
            }
            foreach(string ext in new [] {".mp4",".gif"})
            {
                var path=Path.Combine(Out,"generated-motion"+ext);
                if (File.Exists(path)) File.Delete(path);
                const int w=321,h=181;
                var page=new Page(new Rect(0,0,w,h));
                page.Items.Add(new Mark(Tool.Pen,new[]{new Point(15,25),new Point(254,25)},Colors.Lime,11));
                var ink=InkFrame.From(page);
                using(var recording=new Movie(path,w,h,12))
                {
                    var frame=new byte[w*h*4];
                    for(int tick=0;tick<12;tick++)
                    {
                        for(int x=0;x<w;x++)
                        for(int y=0;y<h;y++)
                        {
                            int offset=(y*w+x)*4;
                            frame[offset]=(byte)(x*2);
                            frame[offset+1]=(byte)y;
                            frame[offset+2]=(byte)(Math.Abs(x-22*tick)<15?255:0);
                        }
                        if(tick>=3 && tick<9) ink.Blend(frame);
                        recording.Write(frame);
                    }
                    recording.Finish();
                }
                Check(new FileInfo(path).Length>128,"nonempty recording");
                if(ext==".gif")
                {
                    using(var input=File.OpenRead(path))
                    {
                        var decoder=new GifBitmapDecoder(input,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);
                        Check(decoder.Frames.Count==12,"GIF frames");
                        Check(decoder.Frames[0].PixelWidth==w,"GIF width");
                    }
                }
                var decoded=DecodeFixture(path,"-map 0:v:0 -vf crop=2:2:52:24 -pix_fmt bgr24 -fps_mode passthrough -f rawvideo");
                Check(decoded.Length==12*12,"decoded all video frames");
                for(int i=0;i<12;i++)
                    Check((decoded[i*12+1]>195)==(i>=3 && i<9),"pen timing in "+ext);
                string collision=null;
                long before=new FileInfo(path).Length;
                var existing=Directory.GetFiles(Out,"Shizhen-*"+ext);
                try
                {
                    using(var recording=new Movie(path,w,h,12,ext==".mp4"))
                    {
                        recording.Write(new byte[w*h*4]);
                        if(ext==".mp4") recording.WriteSound(new byte[16000]);
                        recording.Finish();
                    }
                }
                catch(IOException)
                {
                    var added=System.Linq.Enumerable.Except(Directory.GetFiles(Out,"Shizhen-*"+ext),existing);
                    collision=System.Linq.Enumerable.SingleOrDefault(added);
                }
                Check(collision!=null && new FileInfo(collision).Length>0 && new FileInfo(path).Length==before,"collision preserves both versions");
                File.Delete(collision);
                var cancelled=Path.Combine(Out,Guid.NewGuid().ToString("N")+ext);
                using(var recording=new Movie(cancelled,w,h,12,ext==".mp4"))
                {
                    recording.Write(new byte[w*h*4]);
                    if(ext==".mp4") recording.WriteSound(new byte[16000]);
                }
                Check(!File.Exists(cancelled) && Directory.GetFiles(Out,"Shizhen-*"+ext).Length==existing.Length,"abort removes partial file");
                Console.WriteLine("Encoded fixture, collision and cancel: "+ext);
            }
        }
    }
}
