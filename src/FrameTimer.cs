using System;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace Shizhen
{
    // A per-recording waitable timer avoids rounding a short wait up to a full scheduler tick.
    internal sealed class FrameTimer : WaitHandle
    {
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]
        static extern SafeWaitHandle CreateWaitableTimerEx(IntPtr attributes,string name,uint flags,uint access);
        [DllImport("kernel32.dll")]
        static extern bool SetWaitableTimer(SafeWaitHandle timer,ref long due,int period,IntPtr callback,IntPtr arg,bool resume);

        public FrameTimer()
        {
            const uint highResolution=2,modifyAndWait=0x100002;
            SafeWaitHandle=CreateWaitableTimerEx(IntPtr.Zero,null,highResolution,modifyAndWait);
        }

        public void Wait(double seconds)
        {
            // Wake at least every 10 ms to drain the two audio streams and handle pause.
            long due=-Math.Max(1,(long)(Math.Min(.010,seconds)*10000000));
            if(!SafeWaitHandle.IsInvalid && SetWaitableTimer(SafeWaitHandle,ref due,0,IntPtr.Zero,IntPtr.Zero,false))
                WaitOne(25);
            else Thread.Sleep(1);
        }
    }
}
