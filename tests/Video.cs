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
                    decoder.Kill(); throw new TimeoutException("Test decode timed out");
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
            var raw=DecodeFixture(output,"-map 0:v:0 -vf crop=2:2:86:62 -pix_fmt bgr24 -fps_mode passthrough -f rawvideo");
            int frames=raw.Length/12;
            var colored=Enumerable.Range(0,frames).Where(i=>raw[i*12+2]>175 && raw[i*12]<90).ToArray();
            Check(colored.Length>=6 && colored.First()>=(int)(rate*.18)+1 && colored.Last()<frames-1,
                "a capture stall never backdates new ink at "+rate+" fps");
            Check(colored.Last()-colored.First()+1==colored.Length,"live ink persists until the clear action");
            var subject=DecodeFixture(output,"-map 0:v:0 -vf crop=2:2:240:52 -pix_fmt gray -fps_mode passthrough -f rawvideo");
            Check(subject.Length==frames*4 && Enumerable.Range(0,frames).Where(i=>subject[i*4]>160).SequenceEqual(colored),
                "new subject pixels and late ink have matching timing");
            var masks=DecodeFixture(output,"-map 0:v:0 -vf crop=162:2:80:130 -pix_fmt gray -fps_mode passthrough -f rawvideo");
            Check(masks.Length==frames*324,"all shield frames decoded");
            Check(Enumerable.Range(0,frames).All(i=>masks[i*324+5]<16 && masks[i*324+70]>235 && masks[i*324+120]<16),
                "both redactions present in the first, repeated and final video frames");
            CheckSilentTrack(output,frames,rate);
            Console.WriteLine("Controller at "+rate+" fps: "+frames+" decoded, ink from "+colored.First()+" to "+colored.Last()+", pause and salvage passed.");
            strip.Finish();
        }

        static void TestCaptureRecovery()
        {
            var area=new Rect(0,0,160,128);
            var buffers=new[]{new byte[160*128*4],new byte[160*128*4]};
            var before=Directory.GetFiles(Out,"Shizhen-*.mp4");
            foreach(string failure in new[]{"empty","device","overload"})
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

        static void TestVideo()
        {
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"--video")<0) return;
            bool invalid=false;
            try { using(new Movie(Path.Combine(Out,"invalid.gif"),321,181,12,true)) { } }
            catch(ArgumentException) { invalid=true; }
            Check(invalid && !File.Exists(Path.Combine(Out,"invalid.gif")),"GIF audio refused before launch");
            TestAudioSync();
            TestCaptureTiming(24); TestCaptureTiming(30); TestCaptureTiming(60);
            TestCaptureRecovery();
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
