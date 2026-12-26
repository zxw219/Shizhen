using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;

namespace Shizhen
{
    // A short in-memory WAV, using the same gain, mix and mute rules as the encoder.
    internal static class SoundTrial
    {
        internal const int Seconds=3;

        internal static byte[] Record(Recording settings,CancellationToken cancel,Action<int,int,int> report)
        {
            const int frames=SoundMix.Rate*Seconds;
            if(settings.Audible==Sound.None) throw new InvalidOperationException("请先勾选音源并调高音量。");
            cancel.ThrowIfCancellationRequested();
            var wave=new byte[44+frames*4];
            try
            {
                using(var stream=new MemoryStream(wave))
                using(var writer=new BinaryWriter(stream))
                using(var mix=new SoundMix(block=>writer.Write(block),settings))
                {
                    writer.Write(Encoding.ASCII.GetBytes("RIFF"));
                    writer.Write(wave.Length-8);
                    writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
                    writer.Write(16); writer.Write((short)1); writer.Write((short)2);
                    writer.Write(SoundMix.Rate); writer.Write(SoundMix.Rate*4);
                    writer.Write((short)4); writer.Write((short)16);
                    writer.Write(Encoding.ASCII.GetBytes("data"));
                    writer.Write(frames*4);
                    mix.Open(false);
                    long start=Stopwatch.GetTimestamp();
                    int next=0;
                    while(true)
                    {
                        cancel.ThrowIfCancellationRequested();
                        int now=(int)((Stopwatch.GetTimestamp()-start)*SoundMix.Rate/Stopwatch.Frequency);
                        if(now>=frames) break;
                        mix.Poll(now); mix.Flush(now);
                        if(now>=next)
                        {
                            report(now,mix.Peak(Sound.System),mix.Peak(Sound.Microphone));
                            next=now+SoundMix.Rate/10;
                        }
                        cancel.WaitHandle.WaitOne(10);
                    }
                    mix.Poll(frames,true,false,start+Seconds*Stopwatch.Frequency);
                    mix.Flush(frames,true);
                    if(mix.Lost!=Sound.None) throw new IOException("试音时设备断开，请检查所选设备后再试。");
                    report(frames,mix.Peak(Sound.System),mix.Peak(Sound.Microphone));
                }
                return wave;
            }
            catch { Array.Clear(wave,0,wave.Length); throw; }
        }
    }
}
