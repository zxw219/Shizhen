using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Shizhen
{
    internal sealed class Movie : IDisposable
    {
        readonly string output,temp;
        readonly bool remux;
        internal string Partial { get { return temp; } }
        readonly Process encoder;
        readonly BinaryWriter feed;
        readonly bool sound;
        readonly int bytes;
        readonly byte[] planar;
        readonly int w,h;
        readonly StringBuilder errors=new StringBuilder();
        Task pending;
        List<byte[]> audio;
        bool complete, keep, hasFrames;

        public static string FindTool()
        {
            // Only use installed, absolute PATH entries. Do not search the current folder.
            foreach (string part in (Environment.GetEnvironmentVariable("PATH")??"").Split(';'))
            {
                string dir=part.Trim().Trim('"');
                if (dir.Length<3 || dir[1]!=':' || dir[2]!='\\' || dir.IndexOfAny(Path.GetInvalidPathChars())>=0) continue;
                string exe=Path.Combine(dir,"ffmpeg.exe");
                if (File.Exists(exe)) return exe;
            }
            return null;
        }

        internal static bool CheckDestination(string destination,int rate,bool sound,int width=96,int height=96,bool hardware=false)
        {
            string path=Path.GetFullPath(destination);
            string folder=Path.GetDirectoryName(path);
            if(!Directory.Exists(folder) || File.Exists(path) || Directory.Exists(path))
                throw new IOException("保存位置不可用或已有同名文件，请选择新文件名。");
            // Check the selected filename exclusively, and the real encoder, with no live input.
            using(var check=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None,1,FileOptions.DeleteOnClose))
                check.WriteByte(0);
            var codecs=EncoderInfo.Get();
            if(hardware && codecs.Nvenc)
            {
                try { Probe(path,rate,sound,width,height,true); return true; }
                catch(IOException) { if(!codecs.Software) throw; }
                catch(TimeoutException) { if(!codecs.Software) throw; }
            }
            Probe(path,rate,sound,width,height,false);
            return false;
        }

        static void Probe(string path,int rate,bool sound,int width,int height,bool hardware)
        {
            string sample=Path.Combine(Path.GetDirectoryName(path),"Shizhen-"+Guid.NewGuid().ToString("N")+".check"+Path.GetExtension(path));
            using(var movie=new Movie(sample,width,height,rate,sound,null,hardware))
            {
                try
                {
                    movie.Write(new byte[checked(width*height*4)]);
                    if(sound) movie.WriteSound(new byte[SoundMix.Rate/rate*4]);
                    movie.Finish();
                }
                finally { Discard(movie.Partial); }
            }
            File.Delete(sample);
        }

        public Movie(string path,int width,int height,int rate,bool withSound=false,EncoderInfo capabilities=null,bool hardware=false)
        {
            Photos.Check(width,height);
            string ext=Path.GetExtension(path).ToLowerInvariant();
            if (ext!=".gif" && ext!=".mp4") throw new ArgumentException("请选择 GIF 或 MP4 格式。");
            if (withSound && ext!=".mp4") throw new ArgumentException("GIF 不能保存声音，请改用 MP4。");
            if (rate<1 || rate>60) throw new ArgumentOutOfRangeException("rate");
            capabilities=capabilities??EncoderInfo.Get();
            capabilities.Check(ext==".gif",withSound);
            if(ext==".mp4" && !(hardware?capabilities.Nvenc:capabilities.Software))
                throw new InvalidOperationException("所选的 H.264 编码器不可用。");
            string tool=capabilities.Tool;
            remux=ext==".mp4" && !capabilities.Hybrid;
            bytes=checked(width*height*4);
            w=width; h=height;
            // Keep FFmpeg's padding path for odd sizes. Small captures cost less to pass through.
            if(ext==".mp4" && (width&1)==0 && (height&1)==0 && Environment.ProcessorCount>=8 &&
                (long)width*height*rate>=160000000 && width*height<=16000000)
                planar=new byte[width*height*3/2];
            output=Path.GetFullPath(path);
            temp=Path.Combine(Path.GetDirectoryName(output),"Shizhen-"+Guid.NewGuid().ToString("N")+".partial"+ext);
            string preset=rate>30 || (long)width*height*rate>100000000?"ultrafast":"veryfast";
            string codec=hardware?"-c:v h264_nvenc -preset p4 -tune ll -zerolatency 1 -rc vbr -b:v 0 -cq 18 -bf 0":
                "-c:v libx264 -threads 4 -preset "+preset+(planar==null?" -tune zerolatency":" -bf 0")+" -crf 18";
            string settings=ext==".gif"
                ? "-filter_complex \"[0:v]format=bgr24,split[a][b];[a]palettegen=stats_mode=single[p];[b][p]paletteuse=new=1:dither=bayer:bayer_scale=3\" -loop 0 -final_delay "+(int)Math.Round(100.0/rate)
                : (planar==null?"-vf \"pad=ceil(iw/2)*2:ceil(ih/2)*2\" ":"-colorspace smpte170m -color_range tv ")+codec+" -pix_fmt yuv420p"+
                  " -g "+rate+" -frag_duration 1000000 -flush_packets 1 -avoid_negative_ts disabled"+
                  " -movflags +frag_keyframe+delay_moov+default_base_moof"+(remux?"":"+hybrid_fragmented");
            encoder=new Process();
            try
            {
                sound=withSound;
                string input="-f avi -i pipe:0 "+(capabilities.LegacySync?"-vsync 0":"-fps_mode passthrough")+
                    (withSound?" -map 0:v:0 -map 0:a:0 -c:a aac -b:a 160k":" -an");
                string args="-hide_banner -loglevel error -nostdin -n -probesize 32 -analyzeduration 1 "+input+" "+settings+" \""+temp+"\"";
                encoder.StartInfo=new ProcessStartInfo(tool,args) { UseShellExecute=false,CreateNoWindow=true,
                    RedirectStandardInput=true,RedirectStandardError=true,WorkingDirectory=Path.GetDirectoryName(tool) };
                encoder.ErrorDataReceived += (s,e) => {
                    if(e.Data!=null) lock(errors) { if (errors.Length<1000) errors.AppendLine(e.Data); }
                };
                encoder.Start();
                encoder.BeginErrorReadLine();
                feed=new BinaryWriter(encoder.StandardInput.BaseStream);
                AviFeed.Header(feed,width,height,rate,sound,planar!=null);
            }
            catch { Dispose(); throw; }
        }

        public void Write(byte[] pixels,int held=0,bool pipelined=false)
        {
            if (pixels.Length!=bytes) throw new ArgumentException("画面尺寸发生变化。");
            Send(pixels,true,held,pipelined);
            hasFrames=true;
        }

        public void WriteSound(byte[] pcm)
        {
            if(!sound || pcm.Length%4!=0) throw new InvalidOperationException("音频格式或通道数错误。");
            if(pending==null) Send(pcm,false);
            else
            {
                if(audio==null) audio=new List<byte[]>();
                audio.Add(pcm);
            }
        }

        void Send(byte[] data,bool video,int held=0,bool pipelined=false)
        {
            // Live capture alternates two buffers. Finish reading one before it can be reused.
            Wait();
            var packets=audio;
            audio=null;
            pending=Task.Run(()=>{
                if(packets!=null)
                    foreach(var pcm in packets) { AviFeed.Chunk(feed,false,pcm.Length); feed.Write(pcm); }
                if(data==null) return;
                // The writer owns the single conversion buffer while the next frame is captured.
                if(video && planar!=null)
                {
                    AviFeed.ToI420(data,planar,w,h);
                    data=planar;
                }
                // Each empty AVI chunk advances PTS without copying or encoding another raw frame.
                for(int i=0;i<held;i++) AviFeed.Chunk(feed,true,0);
                AviFeed.Chunk(feed,video,data.Length);
                feed.Write(data);
            });
            if(!pipelined) Wait();
        }

        void Wait()
        {
            if(pending==null) return;
            try
            {
                if(!pending.Wait(15000))
                {
                    EncoderInfo.Stop(encoder);
                    throw new TimeoutException("编码器长时间未读取数据，请检查 FFmpeg 或缩小选区。");
                }
            }
            catch(AggregateException) { throw Failure(); }
            finally { pending=null; }
        }

        Exception Failure()
        {
            lock(errors) return new IOException("录制编码失败。请检查磁盘空间和 FFmpeg 编码器。\n"+errors);
        }

        internal Exception Preserve(Exception failure)
        {
            if(!hasFrames || complete || encoder.HasExited && !File.Exists(temp)) return failure;
            keep=true;
            string action=temp.EndsWith(".mp4",StringComparison.OrdinalIgnoreCase)?"可从首页「恢复录屏」尝试修复。":"";
            return new IOException(failure.Message+"\n已保留临时文件。"+action+"\n"+temp,failure);
        }

        // Never scan directories or replace the original. A truncated last fragment may be unreadable.
        internal static void Recover(string source,string destination)
        {
            CopyRecording(source,destination,"-fflags +discardcorrupt","-c copy",300000,default(CancellationToken),null);
        }

        internal static void Trim(string source,string destination,double from,double to,int rate,CancellationToken cancel,
            Action<double> progress=null)
        {
            if(!(from>=0 && to-from>=.0999 && to<=TimeSpan.MaxValue.TotalSeconds) || (rate!=24 && rate!=30 && rate!=60))
                throw new ArgumentOutOfRangeException("from","请选取至少 0.1 秒的片段。");
            cancel.ThrowIfCancellationRequested();
            var codecs=EncoderInfo.Get();
            if(!codecs.Software) throw new InvalidOperationException("裁剪导出需要 FFmpeg 的 libx264 编码器。");
            // Decode a little before the cut so a held frame is available when the selection starts.
            double seek=Math.Max(0,Math.Floor(from)-3);
            var culture=System.Globalization.CultureInfo.InvariantCulture;
            string before=String.Format(culture,"-ss {0:F6} -t {1:F6}",seek,to-seek+.15);
            // Anchor the output grid to the cut before resampling. Rounding on the old
            // grid can otherwise pull a discarded frame into the first output frame.
            long frames=(long)Math.Ceiling((to-from-.000001)*rate);
            string video=String.Format(culture,"settb=AVTB,trim=end_pts={0:F0},setpts=PTS-{1:F0},"+
                "fps={2}:start_time=0:round=up,trim=end_frame={3}",(to-seek)*1000000,(from-seek)*1000000,rate,frames);
            string audio=String.Format(culture,"start={0:F6}:end={1:F6}",from-seek,to-seek);
            string encode="-vf \""+video+",pad=ceil(iw/2)*2:ceil(ih/2)*2\" -af \"atrim="+audio+",asetpts=PTS-STARTPTS\""+
                " -c:v libx264 -threads 4 -preset veryfast -crf 18 -pix_fmt yuv420p -c:a aac -b:a 160k -progress pipe:1 -nostats";
            CopyRecording(source,destination,before,encode,Int32.MaxValue,cancel,progress);
        }

        static void CopyRecording(string source,string destination,string before,string encode,int timeout,
            CancellationToken cancel,Action<double> progress)
        {
            string input=Path.GetFullPath(source),target=Path.GetFullPath(destination);
            if(!String.Equals(Path.GetExtension(input),".mp4",StringComparison.OrdinalIgnoreCase) ||
                !String.Equals(Path.GetExtension(target),".mp4",StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("请选择 MP4 文件。");
            if(!File.Exists(input) || new FileInfo(input).Length==0) throw new IOException("找不到录屏片段或文件为空。");
            if(File.Exists(target) || Directory.Exists(target)) throw new IOException("目标已存在，请换一个文件名。");
            string scratch=Path.Combine(Path.GetDirectoryName(target),"Shizhen-"+Guid.NewGuid().ToString("N")+".recover.mp4");
            string tool=EncoderInfo.Get().Tool;
            try
            {
                EncoderInfo.Run(tool,"-n "+before+" -protocol_whitelist file -enable_drefs 0 -use_absolute_path 0"+
                    " -f mov -i \""+input+"\" -map 0:v:0 -map 0:a:0? -map_metadata -1 -map_chapters -1 "+encode+
                    " -abort_on empty_output -movflags +faststart \""+scratch+"\"",timeout,cancel,progress);
                EncoderInfo.Run(tool,"-xerror -protocol_whitelist file -f mov -i \""+scratch+
                    "\" -map 0:v:0 -frames:v 1 -abort_on empty_output -f null -",30000,cancel);
                cancel.ThrowIfCancellationRequested();
                File.Move(scratch,target);
            }
            finally { Discard(scratch); }
        }

        static void Discard(string path)
        {
            try { File.Delete(path); } catch(IOException) { } catch(UnauthorizedAccessException) { }
        }

        public void Finish()
        {
            if(audio!=null) Send(null,false);
            else Wait();
            feed.Close();
            if (!encoder.WaitForExit(60000)) throw new TimeoutException("导出超时。");
            encoder.WaitForExit();
            if (encoder.ExitCode!=0 || !File.Exists(temp) || new FileInfo(temp).Length==0) throw Failure();
            keep=true;
            if(remux)
            {
                Recover(temp,output);
                Discard(temp);
            }
            else File.Move(temp,output);
            complete=true;
        }

        public void Dispose()
        {
            try
            {
                if(pending!=null)
                {
                    if(!keep) EncoderInfo.Stop(encoder);
                    try { Wait(); } catch(IOException) { } catch(TimeoutException) { }
                }
                if (feed!=null)
                    try { feed.Dispose(); } catch(IOException) { }
                if(!complete && !encoder.WaitForExit(2000)) EncoderInfo.Stop(encoder);
            }
            catch (InvalidOperationException) { }
            finally
            {
                encoder.Dispose();
                if(!keep) Discard(temp);
            }
        }
    }
}
