using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Shizhen
{
    [Flags]
    internal enum Sound { None=0, System=1, Microphone=2 }

    // Keep the endpoint, client, packet reader and their release on the recording thread.
    internal sealed partial class AudioInput : IDisposable
    {
        [ComImport,Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        class DeviceEnumerator { }

        // Unused COM slots are parameterless declarations solely to preserve vtable order.
        [ComImport,Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDevices
        {
            void EnumAudioEndpoints();
            void GetDefaultAudioEndpoint(int flow,int role,out IDevice device);
        }

        [ComImport,Guid("D666063F-1587-4E43-81F1-B948E807363F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDevice
        {
            void Activate(ref Guid iid,int context,IntPtr parameters,[MarshalAs(UnmanagedType.IUnknown)] out object result);
        }

        [StructLayout(LayoutKind.Sequential,Pack=2)]
        struct WaveFormat
        {
            public ushort Format,Channels;
            public uint SampleRate,BytesPerSecond;
            public ushort BlockSize,Bits,Extra;
        }

        [ComImport,Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IClient
        {
            void Initialize(int mode,uint flags,long duration,long period,ref WaveFormat format,IntPtr session);
            void GetBufferSize();
            void GetStreamLatency();
            void GetCurrentPadding();
            void IsFormatSupported();
            void GetMixFormat();
            void GetDevicePeriod();
            void Start();
            void Stop();
            void Reset();
            void SetEventHandle();
            void GetService(ref Guid iid,[MarshalAs(UnmanagedType.IUnknown)] out object result);
        }

        [ComImport,Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPackets
        {
            [PreserveSig] int GetBuffer(out IntPtr data,out uint count,out uint flags,out ulong position,out ulong qpc);
            void ReleaseBuffer(uint frames);
            void GetNextPacketSize(out uint frames);
        }

        IClient client;
        IPackets packets;
        short[] buffer=new short[4096];
        bool running;
        long since;
        readonly Sound source;

        public static string Label(Sound input) { return input==Sound.System?"系统声音":"麦克风"; }

        // Metadata only. The settings dialog does not activate a device or start a stream.
        static IDevice DefaultDevice(Sound input)
        {
            var devices=(IDevices)new DeviceEnumerator();
            try
            {
                IDevice device;
                devices.GetDefaultAudioEndpoint(input==Sound.System?0:1,1,out device);
                return device;
            }
            finally { Marshal.ReleaseComObject(devices); }
        }

        public static bool Available(Sound input)
        {
            try { Marshal.ReleaseComObject(DefaultDevice(input)); return true; }
            catch(COMException) { return false; }
            catch(UnauthorizedAccessException) { return false; }
        }

        public AudioInput(Sound input)
        {
            source=input;
            try
            {
                object active;
                Guid iid=typeof(IClient).GUID;
                var device=DefaultDevice(input);
                try { device.Activate(ref iid,23,IntPtr.Zero,out active); }
                finally { Marshal.ReleaseComObject(device); }
                client=(IClient)active;
                var format=new WaveFormat { Format=1,Channels=2,SampleRate=SoundMix.Rate,
                    BytesPerSecond=SoundMix.Rate*4,BlockSize=4,Bits=16 };
                // Shared mode with Windows sample-rate conversion and channel mapping.
                const uint autoConvert=0x80000000,quality=0x08000000,loopback=0x00020000;
                client.Initialize(0,autoConvert|quality|(input==Sound.System?loopback:0),10000000,0,ref format,IntPtr.Zero);
                iid=typeof(IPackets).GUID;
                client.GetService(ref iid,out active);
                packets=(IPackets)active;
            }
            catch(Exception ex) { Dispose(); throw Unavailable(input,ex); }
        }

        public static Exception Unavailable(Sound input,Exception problem)
        {
            string help=input==Sound.Microphone?"检查默认输入设备，以及 Windows 隐私设置中桌面应用的麦克风权限。":
                "检查 Windows 默认播放设备，或取消勾选系统声音。";
            return new InvalidOperationException(Label(input)+"不可用。"+help+" (0x"+problem.HResult.ToString("X8")+")",problem);
        }

        public void SetRunning(bool enable,long now)
        {
            if (enable==running) return;
            if (enable)
            {
                since=now;
                client.Start();
            }
            else
            {
                client.Stop();
                client.Reset();
            }
            running=enable;
        }

        public void Read(SoundMix mix,long now,int breaks=0)
        {
            if (!running) return;
            uint count;
            double wall=Stopwatch.GetTimestamp()/(double)Stopwatch.Frequency;
            packets.GetNextPacketSize(out count);
            while(count>0)
            {
                IntPtr data;
                uint flags;
                ulong position,stamp;
                int result=packets.GetBuffer(out data,out count,out flags,out position,out stamp);
                if(result<0) Marshal.ThrowExceptionForHR(result);
                if(count==0) break;
                try
                {
                    int frames=checked((int)count);
                    int samples=checked(frames*2);
                    bool silent=(flags&2)!=0 || data==IntPtr.Zero;
                    if(!silent)
                    {
                        if(buffer.Length<samples) buffer=new short[samples];
                        Marshal.Copy(data,buffer,0,samples);
                    }
                    // WASAPI reports the first frame's QPC timestamp in 100 ns units.
                    double age=wall-stamp/10000000.0;
                    bool valid=(flags&4)==0 && age>=-.05 && age<2;
                    long start=now-(valid?(long)Math.Round(age*SoundMix.Rate):frames);
                    mix.Put(source,silent?null:buffer,frames,start,since,(flags&1)!=0,valid,breaks);
                }
                finally { packets.ReleaseBuffer(count); }
                packets.GetNextPacketSize(out count);
            }
        }

        public void Dispose()
        {
            if(running)
            {
                try { client.Stop(); } catch(COMException) { }
                running=false;
            }
            if(packets!=null) { Marshal.ReleaseComObject(packets); packets=null; }
            if(client!=null) { Marshal.ReleaseComObject(client); client=null; }
        }
    }
}
