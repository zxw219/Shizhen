using System;

namespace Shizhen
{
    // All positions are stereo sample frames on the video's active clock, excluding pauses.
    // Empty ranges stay silent, including when a loopback endpoint stops sending packets.
    internal sealed partial class SoundMix : IDisposable
    {
        public const int Rate=48000;
        const int Capacity=Rate*2, Block=Rate/50;
        sealed class Channel
        {
            public readonly int[] Data=new int[Capacity*2];
            public long Next=-1,High=-1;
            public AudioInput Input;
            public int Peak,Breaks;
        }
        readonly Channel system=new Channel(),mic=new Channel();
        readonly Action<byte[]> send;
        readonly Recording settings;
        long sent;
        public volatile Sound Lost;
        public Sound Uncertain;

        public SoundMix(Action<byte[]> sink,Recording options=null) { send=sink; settings=options??new Recording(); }

        Channel Get(Sound source) { return source==Sound.System?system:mic; }

        // The test assembly replaces live endpoints with a silent timeline.
        partial void LimitTestDevices(ref Sound sources);

        public void Open(bool paused)
        {
            Sound sources=settings.Sources;
            LimitTestDevices(ref sources);
            if ((sources&Sound.System)!=0) system.Input=new AudioInput(Sound.System,settings.PlaybackId);
            if ((sources&Sound.Microphone)!=0) mic.Input=new AudioInput(Sound.Microphone,settings.MicrophoneId);
            Poll(0,paused,true);
        }

        public void Poll(long now,bool paused=false,bool starting=false,long anchor=0)
        {
            if(!paused && anchor==0) anchor=System.Diagnostics.Stopwatch.GetTimestamp();
            Read(Sound.System,system,paused,now,starting,anchor);
            Read(Sound.Microphone,mic,paused,now,starting,anchor);
        }

        void Read(Sound source,Channel track,bool paused,long now,bool starting,long anchor)
        {
            if(track.Input==null) return;
            try
            {
                int breaks=settings.Breaks(source);
                bool enabled=!paused && (settings.Audible&source)!=0;
                if(!enabled || track.Breaks!=breaks)
                {
                    if(paused && anchor!=0 && track.Breaks==breaks && (settings.Audible&source)!=0)
                        track.Input.Read(this,now,breaks,anchor,true);
                    track.Input.SetRunning(false,now);
                    Cut(source,now);
                    track.Breaks=breaks;
                }
                if(!enabled) return;
                track.Input.SetRunning(true,now);
                track.Input.Read(this,now,breaks,anchor);
            }
            catch(Exception ex)
            {
                if(starting) throw AudioInput.Unavailable(source,ex);
                track.Input.Dispose();
                track.Input=null;
                Cut(source,now);
                Lost|=source;
            }
        }

        internal void Cut(Sound source,long now)
        {
            // Discard any packet tail timestamped beyond mute/pause, leaving earlier audio intact.
            var channel=Get(source);
            long end=channel.High;
            for(long i=Math.Max(sent,now);i<end;i++)
            {
                int at=(int)(i%Capacity)*2;
                channel.Data[at]=channel.Data[at+1]=0;
            }
            channel.Next=channel.High=-1;
        }

        internal void Put(Sound source,short[] data,int frames,long start,long since=0,bool gap=false,bool timestamp=true,int? breaks=null)
        {
            int gain=settings.Gain(source);
            if(breaks.HasValue && breaks.Value!=settings.Breaks(source)) return;
            var channel=Get(source);
            // A few samples of timestamp jitter shouldn't split a continuous packet sequence.
            if (!gap && channel.Next>=since && Math.Abs(start-channel.Next)<(timestamp?Rate/500:Rate/5))
                start=channel.Next;
            channel.Next=start+frames;
            long first=Math.Max(Math.Max(start,since),sent),last=Math.Min(start+frames,sent+Capacity);
            if(first>=last) return;
            channel.High=Math.Max(channel.High,last);
            // Apply the gain on arrival. A later unmute must never revive buffered samples.
            int offset=(int)(first%Capacity)*2, size=(int)(last-first)*2, from=(int)(first-start)*2;
            for(int i=0;i<size;i++)
            {
                channel.Data[offset++]=data==null?0:data[from+i]*gain/100;
                if(offset==channel.Data.Length) offset=0;
            }
        }

        internal static short Mix(int first,int second)
        {
            int value=first+second;
            return (short)Math.Max(short.MinValue,Math.Min(short.MaxValue,value));
        }

        public int Peak(Sound source) { return System.Threading.Interlocked.Exchange(ref Get(source).Peak,0); }

        public void Flush(long until,bool final=false)
        {
            // Leave 100 ms for delayed hardware packets, then pad any gap up to the video clock.
            if (!final) until-=Rate/10;
            while(until-sent>=(final?1:Block))
            {
                int frames=(int)Math.Min(until-sent,Block);
                var data=new byte[frames*4];
                int speaker=0,voice=0;
                for(int i=0;i<frames*2;i++)
                {
                    int pos=(int)((sent*2+i)%(Capacity*2));
                    // Keep headroom until both channels have been added, then saturate once.
                    int a=system.Data[pos],b=mic.Data[pos];
                    speaker=Math.Max(speaker,Math.Abs(a));
                    voice=Math.Max(voice,Math.Abs(b));
                    int sample=Mix(a,b);
                    data[2*i]=unchecked((byte)sample);
                    data[2*i+1]=unchecked((byte)(sample>>8));
                    system.Data[pos]=mic.Data[pos]=0;
                }
                if(speaker>system.Peak) system.Peak=Math.Min(32768,speaker);
                if(voice>mic.Peak) mic.Peak=Math.Min(32768,voice);
                send(data);
                sent+=frames;
            }
        }

        public void Dispose()
        {
            if(system.Input!=null) system.Input.Dispose();
            if(mic.Input!=null) mic.Input.Dispose();
        }
    }
}
