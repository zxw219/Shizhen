using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace Shizhen
{
    internal sealed partial class AudioInput
    {
        // Exercise the production packet reader without opening a live device.
        sealed class Packet : IPackets
        {
            public IntPtr Address;
            public uint Count,Flags;
            public ulong Stamp;
            public int Status,Released;
            public void GetNextPacketSize(out uint frames) { frames=Count; }
            public int GetBuffer(out IntPtr data,out uint frames,out uint flags,out ulong position,out ulong stamp)
            {
                data=Address; frames=Status==0?Count:0; flags=Flags; position=0;
                stamp=Stamp!=0?Stamp:(ulong)((Stopwatch.GetTimestamp()/(double)Stopwatch.Frequency-.30)*10000000);
                return Status;
            }
            public void ReleaseBuffer(uint frames)
            {
                if(frames!=Count) throw new InvalidOperationException("Skipped samples");
                Released++; Count=0;
            }
        }

        AudioInput(Packet fixture)
        {
            source=Sound.System;
            running=true;
            packets=fixture;
        }

        internal static void CheckPackets(Action<bool,string> check)
        {
            var memory=GCHandle.Alloc(new short[]{31,-31,62,-62,93,-93,124,-124},GCHandleType.Pinned);
            try
            {
                var cursor=new Packet { Address=memory.AddrOfPinnedObject(),Count=4,Flags=4 };
                var input=new AudioInput(cursor);
                using(var sink=new MemoryStream())
                using(var mix=new SoundMix(block=>sink.Write(block,0,block.Length)))
                {
                    input.Read(mix,8);
                    cursor.Count=4; cursor.Flags=6;
                    input.Read(mix,12);
                    mix.Flush(12,true);
                    check(cursor.Released==2 && BitConverter.ToInt16(sink.GetBuffer(),16)==31 &&
                        BitConverter.ToInt16(sink.GetBuffer(),30)==-124,"PCM packet fallback timing and channel order");
                    check(BitConverter.ToInt64(sink.GetBuffer(),32)==0 && BitConverter.ToInt64(sink.GetBuffer(),40)==0,
                        "WASAPI silent flag ignores stale sample bytes");
                    cursor.Count=4; cursor.Flags=1;
                    input.Read(mix,24000);
                    mix.Flush(24000,true);
                    int first=12;
                    while(first<24000 && BitConverter.ToInt16(sink.GetBuffer(),first*4)==0) first++;
                    check(first>=9550 && first<14400,"first-frame QPC time mapped to active timeline");
                    bool overflow=false;
                    cursor.Count=uint.MaxValue;
                    try { input.Read(mix,25000); }
                    catch(OverflowException) { overflow=true; }
                    check(overflow && cursor.Released==4,"release borrowed buffer even on packet error");
                    cursor.Count=1; cursor.Status=0x08890001;
                    input.Read(mix,25000);
                    check(cursor.Released==4,"empty packet is not a borrowed buffer");
                    bool disconnected=false;
                    cursor.Status=unchecked((int)0x88890004);
                    try { input.Read(mix,25000); }
                    catch(COMException) { disconnected=true; }
                    check(disconnected && cursor.Released==4,"endpoint invalidation reaches recorder");
                    long end=Stopwatch.GetTimestamp()-Stopwatch.Frequency/2;
                    cursor.Status=0; cursor.Flags=0; cursor.Count=4;
                    cursor.Stamp=(ulong)(end*1e7/Stopwatch.Frequency-2e7/SoundMix.Rate);
                    input.Read(mix,25000,0,end,true);
                    cursor.Stamp+=2000; cursor.Count=4;
                    input.Read(mix,25000,0,end,true);
                    cursor.Flags=4; cursor.Count=4;
                    input.Read(mix,25000,0,end,true);
                    mix.Flush(25020,true);
                    check(cursor.Released==7 && mix.Uncertain==Sound.System && BitConverter.ToInt16(sink.GetBuffer(),24998*4)==31 &&
                        BitConverter.ToInt16(sink.GetBuffer(),24999*4)==62 &&
                        BitConverter.ToInt64(sink.GetBuffer(),24996*4)==0 &&
                        BitConverter.ToInt64(sink.GetBuffer(),25000*4)==0 &&
                        BitConverter.ToInt64(sink.GetBuffer(),25008*4)==0,
                        "drain only the timestamped part before Stop even when polled half a second later");
                    mix.Put(Sound.System,new short[]{91,92,93,94},2,25028,0,true);
                    mix.Put(Sound.System,new short[]{51,52},1,25023,0,true);
                    mix.Cut(Sound.System,25025);
                    mix.Flush(25040,true);
                    check(BitConverter.ToInt16(sink.GetBuffer(),25023*4)==51 &&
                        BitConverter.ToInt64(sink.GetBuffer(),25028*4)==0,"out-of-order audio beyond the cutoff is cleared");
                }
            }
            finally { memory.Free(); }
        }
    }
}
