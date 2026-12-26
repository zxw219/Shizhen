using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Shizhen
{
    [Flags]
    internal enum Sound { None=0, System=1, Microphone=2 }

    internal sealed class AudioDevice
    {
        internal readonly string Id,Name;
        internal readonly bool Default;
        internal AudioDevice(string id,string name,bool preferred)
        { Id=id; Name=name; Default=preferred; }
        public override string ToString() { return (Default?"默认 · ":"")+Name; }
    }

    // Keep the endpoint, client, packet reader and their release on the recording thread.
    internal sealed partial class AudioInput : IDisposable
    {
        [ComImport,Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        class DeviceEnumerator { }

        // Unused COM slots are parameterless declarations solely to preserve vtable order.
        [ComImport,Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDevices
        {
            void EnumAudioEndpoints(int flow,uint state,out IDeviceCollection all);
            void GetDefaultAudioEndpoint(int flow,int role,out IDevice device);
            void GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id,out IDevice device);
        }

        [ComImport,Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDeviceCollection
        {
            void GetCount(out uint count);
            void Item(uint index,out IDevice device);
        }

        [ComImport,Guid("D666063F-1587-4E43-81F1-B948E807363F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDevice
        {
            void Activate(ref Guid iid,int context,IntPtr parameters,[MarshalAs(UnmanagedType.IUnknown)] out object result);
            void OpenPropertyStore(uint mode,out IProperties store);
            void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        }

        [ComImport,Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IProperties
        {
            void GetCount();
            void GetAt();
            void GetValue(ref PropertyKey key,out Variant value);
        }

        [StructLayout(LayoutKind.Sequential)]
        struct PropertyKey { public Guid Format; public uint Id; }
        [StructLayout(LayoutKind.Explicit,Size=24)]
        struct Variant
        {
            [FieldOffset(0)] public ushort Type;
            [FieldOffset(8)] public IntPtr Text;
        }
        [DllImport("ole32.dll")]
        static extern int PropVariantClear(ref Variant value);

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

        static IDevice Device(Sound input,string id=null)
        {
            var devices=(IDevices)new DeviceEnumerator();
            try
            {
                IDevice device;
                if(id==null) devices.GetDefaultAudioEndpoint(input==Sound.System?0:1,1,out device);
                else devices.GetDevice(id,out device);
                return device;
            }
            finally { Marshal.ReleaseComObject(devices); }
        }

        public static bool Available(Sound input)
        {
            try { Marshal.ReleaseComObject(Device(input)); return true; }
            catch(COMException) { return false; }
            catch(UnauthorizedAccessException) { return false; }
        }

        static string FriendlyName(IDevice device)
        {
            IProperties store;
            device.OpenPropertyStore(0,out store);
            try
            {
                var key=new PropertyKey { Format=new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"),Id=14 };
                Variant value;
                store.GetValue(ref key,out value);
                try { return value.Type==31?Marshal.PtrToStringUni(value.Text):null; }
                finally { PropVariantClear(ref value); }
            }
            finally { Marshal.ReleaseComObject(store); }
        }

        // Only query active endpoint metadata. Activation requires Record or an explicit sound test.
        internal static AudioDevice[] Devices(Sound source)
        {
            var result=new List<AudioDevice>();
            IDevices devices=null;
            IDeviceCollection all=null;
            try
            {
                devices=(IDevices)new DeviceEnumerator();
                int flow=source==Sound.System?0:1;
                string selected=null;
                try
                {
                    IDevice preferred;
                    devices.GetDefaultAudioEndpoint(flow,1,out preferred);
                    try { preferred.GetId(out selected); }
                    finally { Marshal.ReleaseComObject(preferred); }
                }
                catch(COMException) { }
                devices.EnumAudioEndpoints(flow,1,out all);
                uint count;
                all.GetCount(out count);
                for(uint i=0;i<count;i++)
                {
                    IDevice device=null;
                    try
                    {
                        all.Item(i,out device);
                        string id;
                        device.GetId(out id);
                        string name;
                        try { name=FriendlyName(device); }
                        catch(COMException) { name=null; }
                        if(String.IsNullOrWhiteSpace(name)) name=Label(source)+" "+(i+1);
                        var entry=new AudioDevice(id,name,id==selected);
                        result.Insert(entry.Default?0:result.Count,entry);
                    }
                    catch(COMException) { }
                    catch(UnauthorizedAccessException) { }
                    finally { if(device!=null) Marshal.ReleaseComObject(device); }
                }
            }
            catch(COMException) { }
            catch(UnauthorizedAccessException) { }
            finally
            {
                if(all!=null) Marshal.ReleaseComObject(all);
                if(devices!=null) Marshal.ReleaseComObject(devices);
            }
            return result.ToArray();
        }

        public AudioInput(Sound input,string deviceId=null)
        {
            source=input;
            try
            {
                object active;
                Guid iid=typeof(IClient).GUID;
                var device=Device(input,deviceId);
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
            string help=input==Sound.Microphone?"检查所选输入设备，以及 Windows 隐私设置中桌面应用的麦克风权限。":
                "检查所选播放设备，或取消勾选系统声音。";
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

        public void Read(SoundMix mix,long now,int breaks=0,long anchor=0,bool final=false)
        {
            if (!running) return;
            uint count;
            double wall=(anchor==0?Stopwatch.GetTimestamp():anchor)/(double)Stopwatch.Frequency;
            while(true)
            {
                packets.GetNextPacketSize(out count);
                if(count==0) break;
                IntPtr data;
                uint flags;
                ulong position,stamp;
                int result=packets.GetBuffer(out data,out count,out flags,out position,out stamp);
                if(result<0) Marshal.ThrowExceptionForHR(result);
                if(count==0) break;
                try
                {
                    int frames=checked((int)count);
                    // On a delayed stop, accept only audio timestamped before the click.
                    double age=wall-stamp/10000000.0;
                    bool valid=(flags&4)==0 && age>=-.05 && age<2;
                    long start=now-(valid?(long)Math.Round(age*SoundMix.Rate):frames);
                    if(final)
                    {
                        if(!valid)
                        {
                            if((flags&4)!=0 || age>=2) mix.Uncertain|=source;
                            continue;
                        }
                        if(start>=now) continue;
                        frames=(int)Math.Min(frames,now-start);
                    }
                    int samples=checked(frames*2);
                    bool silent=(flags&2)!=0 || data==IntPtr.Zero;
                    if(!silent)
                    {
                        if(buffer.Length<samples) buffer=new short[samples];
                        Marshal.Copy(data,buffer,0,samples);
                    }
                    mix.Put(source,silent?null:buffer,frames,start,since,final || (flags&1)!=0,valid,breaks);
                }
                finally { packets.ReleaseBuffer(count); }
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
