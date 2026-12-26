using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace Shizhen
{
    internal sealed class Movie : IDisposable
    {
        readonly string output,temp;
        readonly Process encoder;
        readonly BinaryWriter feed;
        readonly bool sound;
        readonly int bytes;
        readonly StringBuilder errors=new StringBuilder();
        bool complete, encoded;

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

        public Movie(string path,int width,int height,int rate,bool withSound=false)
        {
            string tool=FindTool();
            if (tool==null) throw new InvalidOperationException("找不到 FFmpeg。请将可信的 FFmpeg 安装目录添加到 PATH，重启拾帧后再录制。");
            Photos.Check(width,height);
            string ext=Path.GetExtension(path).ToLowerInvariant();
            if (ext!=".gif" && ext!=".mp4") throw new ArgumentException("请选择 GIF 或 MP4 格式。");
            if (withSound && ext!=".mp4") throw new ArgumentException("GIF 不能保存声音，请改用 MP4。");
            if (rate<1 || rate>60) throw new ArgumentOutOfRangeException("rate");
            bytes=checked(width*height*4);
            output=Path.GetFullPath(path);
            temp=Path.Combine(Path.GetDirectoryName(output),"Shizhen-"+Guid.NewGuid().ToString("N")+ext);
            string preset=rate>30 || (long)width*height*rate>100000000?"ultrafast":"veryfast";
            string settings=ext==".gif"
                ? "-filter_complex \"[0:v]split[a][b];[a]palettegen=stats_mode=single[p];[b][p]paletteuse=new=1:dither=bayer:bayer_scale=3\" -loop 0"
                : "-vf \"pad=ceil(iw/2)*2:ceil(ih/2)*2\" -c:v libx264 -threads 4 -preset "+preset+" -tune zerolatency -crf 18 -pix_fmt yuv420p -movflags +faststart";
            encoder=new Process();
            try
            {
                sound=withSound;
                string input=withSound
                    ? "-f avi -i pipe:0 -map 0:v:0 -map 0:a:0 -c:a aac -b:a 160k"
                    : "-f rawvideo -pix_fmt bgr0 -s "+width+"x"+height+" -framerate "+rate+" -i pipe:0 -an";
                string args="-hide_banner -loglevel error -nostdin -n -probesize 32 -analyzeduration 1 "+input+" "+settings+" \""+temp+"\"";
                encoder.StartInfo=new ProcessStartInfo(tool,args) { UseShellExecute=false,CreateNoWindow=true,
                    RedirectStandardInput=true,RedirectStandardError=true,WorkingDirectory=Path.GetDirectoryName(tool) };
                encoder.ErrorDataReceived += (s,e) => {
                    if(e.Data!=null) lock(errors) { if (errors.Length<1000) errors.AppendLine(e.Data); }
                };
                encoder.Start();
                encoder.BeginErrorReadLine();
                feed=new BinaryWriter(encoder.StandardInput.BaseStream);
                if(sound) AviFeed.Header(feed,width,height,rate);
            }
            catch { Dispose(); throw; }
        }

        public void Write(byte[] pixels)
        {
            if (pixels.Length!=bytes) throw new ArgumentException("画面尺寸发生变化。");
            Send(pixels,true);
        }

        public void WriteSound(byte[] pcm)
        {
            if(!sound || pcm.Length%4!=0) throw new InvalidOperationException("音频格式或通道数错误。");
            Send(pcm,false);
        }

        void Send(byte[] data,bool video)
        {
            try
            {
                var sent=Task.Run(()=>{
                    if(sound) AviFeed.Chunk(feed,video,data.Length);
                    feed.Write(data);
                });
                if(!sent.Wait(15000))
                {
                    encoder.Kill();
                    encoder.WaitForExit(2000);
                    throw new TimeoutException("编码器长时间未读取数据，请检查 FFmpeg 或缩小选区。");
                }
            }
            catch(AggregateException) { throw Failure(); }
        }

        Exception Failure()
        {
            lock(errors) return new IOException("录制编码失败。请检查磁盘空间和 FFmpeg 编码器。\n"+errors);
        }

        public void Finish()
        {
            feed.Close();
            if (!encoder.WaitForExit(60000)) throw new TimeoutException("导出超时。");
            encoder.WaitForExit();
            if (encoder.ExitCode!=0 || !File.Exists(temp) || new FileInfo(temp).Length==0) throw Failure();
            encoded=true;
            try
            {
                // Never replace a recording which appeared while this one was running.
                File.Move(temp,output);
                complete=true;
            }
            catch(IOException ex) { throw new IOException("目标已存在或不能写入，录制已保留在 "+temp,ex); }
            catch(UnauthorizedAccessException ex) { throw new IOException("目标不可写，录制已保留在 "+temp,ex); }
        }

        public void Dispose()
        {
            try
            {
                if (feed!=null)
                    try { feed.Dispose(); } catch(IOException) { }
                if (!complete && !encoder.HasExited && !encoder.WaitForExit(2000))
                {
                    encoder.Kill();
                    encoder.WaitForExit(2000);
                }
            }
            catch (InvalidOperationException) { }
            finally
            {
                encoder.Dispose();
                if (!encoded && File.Exists(temp))
                    try { File.Delete(temp); } catch(IOException) { } catch(UnauthorizedAccessException) { }
            }
        }
    }
}
