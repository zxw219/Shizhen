using System;
using System.Runtime.InteropServices;

namespace Shizhen
{
    // NotifyIcon.Visible cannot tell us whether Explorer actually accepted the icon.
    internal sealed class TrayIcon
    {
        const int Add=0, Modify=1, Delete=2, SetVersion=4;
        const uint Message=1, Icon=2, Tip=4, Info=16, ShowTip=128;
        public const int Callback=0x8000+71;
        const int Id=1;

        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
        internal struct Data
        {
            public int Size;
            public IntPtr Window;
            public uint Id,Flags,Callback;
            public IntPtr Icon;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string Tip;
            public uint State,StateMask;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=256)] public string Message;
            public uint Version;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=64)] public string Title;
            public uint InfoFlags;
            public Guid Guid;
            public IntPtr Balloon;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct Identifier
        {
            public int Size;
            public IntPtr Window;
            public uint Id;
            public Guid Guid;
        }
        [DllImport("shell32.dll",ExactSpelling=true)]
        static extern int Shell_NotifyIconGetRect(ref Identifier icon,[Out] int[] rect);
        [DllImport("shell32.dll",CharSet=CharSet.Unicode)]
        static extern bool Shell_NotifyIcon(int command,ref Data data);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]
        public static extern int RegisterWindowMessage(string name);
        [DllImport("user32.dll")]
        public static extern bool SetForegroundWindow(IntPtr window);

        internal delegate bool Notify(int command,ref Data data);
        readonly Notify notify;
        readonly Data identity;
        public bool Present { get; private set; }

        public TrayIcon(IntPtr window,IntPtr icon,Notify send=null)
        {
            notify=send ?? Shell_NotifyIcon;
            identity=new Data {Size=Marshal.SizeOf(typeof(Data)),Window=window,Id=Id,Icon=icon,Callback=Callback};
        }

        public void TaskbarCreated() { Present=false; }

        public bool Located()
        {
            var id=new Identifier {Size=Marshal.SizeOf(typeof(Identifier)),Window=identity.Window,Id=Id};
            return Present && Shell_NotifyIconGetRect(ref id,new int[4])==0;
        }

        public bool Ensure(string tip)
        {
            var data=identity;
            data.Tip=tip;
            // Probe by updating only the tooltip, avoiding a periodic icon redraw.
            data.Flags=Tip|ShowTip;
            if(Present && notify(Modify,ref data)) return true;
            data.Flags|=Message|Icon;
            // Explorer may still have our icon following a transient error.
            Present=notify(Add,ref data) || notify(Modify,ref data);
            if(!Present) return false;
            data.Version=4;
            notify(SetVersion,ref data);
            return true;
        }

        public void Balloon(string message)
        {
            if(!Present) return;
            var data=identity;
            data.Flags=Info;
            data.Title="拾帧";
            data.Message=message;
            data.InfoFlags=1;
            notify(Modify,ref data);
        }

        internal enum Click { None, Open, Menu }
        public static Click Decode(long w,long l)
        {
            // Version 4 packs the id into HIWORD(lParam). Older shells put it in wParam.
            int id=(int)(l>>16)&0xffff;
            if(id==0 ? w!=Id : id!=Id) return Click.None;
            switch((int)l&0xffff)
            {
                case 0x400: case 0x401: return Click.Open; // NIN_SELECT / NIN_KEYSELECT
                case 0x7b: return Click.Menu; // WM_CONTEXTMENU
                case 0x202: return id==0?Click.Open:Click.None;
                case 0x205: return id==0?Click.Menu:Click.None;
                default: return Click.None;
            }
        }

        public void Remove()
        {
            var data=identity;
            notify(Delete,ref data);
            Present=false;
        }
    }
}
