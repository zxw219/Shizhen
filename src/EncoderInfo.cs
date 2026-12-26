using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;

namespace Shizhen
{
    // No encoder or audio device is started at application launch.
    internal sealed class EncoderInfo
    {
        internal readonly bool Mp4,Gif,Audio,Hybrid,LegacySync,Nvenc,Software;
        internal readonly string Tool;
        static EncoderInfo current;
        static readonly object gate=new object();

        internal EncoderInfo(string tool,string encoders,string muxer,bool legacySync=false)
        {
            Tool=tool;
            var names=encoders.Split('\n').Select(s=>s.Split((char[])null,StringSplitOptions.RemoveEmptyEntries))
                .Where(parts=>parts.Length>=2 && parts[0].Length==6).Select(parts=>parts[1]).ToArray();
            Software=names.Contains("libx264") && muxer.Contains("Muxer mp4");
            Nvenc=names.Contains("h264_nvenc") && muxer.Contains("Muxer mp4");
            Mp4=Software || Nvenc;
            Gif=names.Contains("gif");
            Audio=names.Contains("aac");
            Hybrid=muxer.Contains("hybrid_fragmented");
            LegacySync=legacySync;
        }

        internal static EncoderInfo Get()
        {
            string tool=Movie.FindTool();
            if(tool==null) throw new InvalidOperationException("录屏需要 FFmpeg。请把可信的 FFmpeg 安装目录加入 PATH 后重启拾帧。截图与标注可继续使用。");
            lock(gate)
            {
                if(current==null || current.Tool!=tool)
                {
                    string muxer=Run(tool,"-h muxer=mp4");
                    bool legacy=!muxer.Contains("hybrid_fragmented") && !Run(tool,"-h long").Contains("-fps_mode");
                    current=new EncoderInfo(tool,Run(tool,"-encoders"),muxer,legacy);
                }
                return current;
            }
        }

        internal void Check(bool gif,bool audio)
        {
            if(gif && !Gif) throw new InvalidOperationException("FFmpeg 缺少 GIF 编码器，请选择 MP4 或更换完整版本。");
            if(!gif && !Mp4) throw new InvalidOperationException("FFmpeg 缺少 libx264 或 MP4 封装支持。"+(Gif?"可选择无声 GIF。":"请更换完整版本。"));
            if(audio && !Audio) throw new InvalidOperationException("FFmpeg 缺少 AAC 编码器。请取消勾选声音或更换完整版本。");
        }

        internal static void Stop(Process process)
        {
            if(!process.HasExited)
            {
                try { process.Kill(); }
                catch(InvalidOperationException) { if(!process.HasExited) throw; }
                // Windows can report access denied when the encoder exits between the check and Kill.
                catch(System.ComponentModel.Win32Exception) { if(!process.WaitForExit(2000)) throw; }
                if(!process.WaitForExit(2000)) throw new TimeoutException("等待编码器退出超时。");
            }
            process.WaitForExit(); // Drain any final progress callback before releasing its owner.
        }

        internal static string Run(string tool,string arguments,int timeout=6000,
            CancellationToken cancel=default(CancellationToken),Action<double> progress=null)
        {
            cancel.ThrowIfCancellationRequested();
            var spec=new ProcessStartInfo(tool,"-hide_banner -nostdin -v error "+arguments)
            {
                UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,
                RedirectStandardError=true,WorkingDirectory=Path.GetDirectoryName(tool)
            };
            using(var process=Process.Start(spec))
            {
                if(progress!=null)
                {
                    process.OutputDataReceived+=(s,e)=>{
                        const string key="out_time_us=";
                        long us;
                        if(e.Data!=null && e.Data.StartsWith(key,StringComparison.Ordinal) &&
                            Int64.TryParse(e.Data.Substring(key.Length),out us)) progress(us/1000000.0);
                    };
                    process.BeginOutputReadLine();
                }
                var output=progress==null?process.StandardOutput.ReadToEndAsync():null;
                var errors=process.StandardError.ReadToEndAsync();
                var watch=Stopwatch.StartNew();
                while(!process.WaitForExit(100))
                {
                    if(!cancel.IsCancellationRequested && watch.ElapsedMilliseconds<timeout) continue;
                    Stop(process);
                    cancel.ThrowIfCancellationRequested();
                    throw new TimeoutException("FFmpeg 未能按时完成。请检查工具和磁盘空间。");
                }
                process.WaitForExit();
                cancel.ThrowIfCancellationRequested();
                var detail=errors.GetAwaiter().GetResult();
                if(process.ExitCode!=0)
                    throw new IOException("FFmpeg 处理失败。"+detail.Substring(0,Math.Min(detail.Length,600)));
                return output==null?null:output.GetAwaiter().GetResult();
            }
        }
    }
}
