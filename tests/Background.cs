using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Shizhen
{
    static partial class Smoke
    {
        static void TestBackground()
        {
            Check(Program.TrayStart(new[]{"--tray"}) && Program.TrayStart(new[]{"--TRAY"}) &&
                Program.TrayStart(new[]{"--tray","--check"}) && !Program.TrayStart(new[]{"--check"}) &&
                !Program.TrayStart(new string[0]) && !Program.TrayStart(new[]{"image.png"}) &&
                !Program.TrayStart(new[]{"--tray","file"}),"only explicit tray startup stays hidden");
            Check(Marshal.SizeOf(typeof(TrayIcon.Data))==976 && Marshal.SizeOf(typeof(TrayIcon.Identifier))==40 &&
                Marshal.OffsetOf(typeof(TrayIcon.Data),"Tip").ToInt32()==40 &&
                Marshal.OffsetOf(typeof(TrayIcon.Data),"Version").ToInt32()==816,
                "x64 NOTIFYICONDATAW layout");
            Check(TrayIcon.Decode(0,0x10400)==TrayIcon.Click.Open && TrayIcon.Decode(0,0x10401)==TrayIcon.Click.Open &&
                TrayIcon.Decode(0,0x1007b)==TrayIcon.Click.Menu,"modern mouse and keyboard tray events");
            Check(TrayIcon.Decode(1,0x202)==TrayIcon.Click.Open && TrayIcon.Decode(1,0x205)==TrayIcon.Click.Menu &&
                TrayIcon.Decode(0,0x10205)==TrayIcon.Click.None && TrayIcon.Decode(1,0x20400)==TrayIcon.Click.None &&
                TrayIcon.Decode(0,0x10200)==TrayIcon.Click.None,"legacy clicks and unrelated messages");
            var folder=Path.Combine(Out,"login-"+Guid.NewGuid().ToString("N"));
            var profile=Path.Combine(folder,"profile");
            var old=Options.SettingsFile("",folder);
            var normal=Options.SettingsFile(profile,folder);
            Check(normal!=old && Path.IsPathRooted(old) && normal.StartsWith(profile),"prefer user settings for new installs");
            try
            {
                new Options { StayHidden=true }.Write(old);
                var restored=Options.Read(Options.SettingsFile(profile,folder));
                Check(restored.StayHidden && restored.Label(0)=="F1" && !File.Exists(normal),
                    "keep a portable login preference without copying it into the user profile");
                new Options { Private=true }.Write(normal);
                Check(Options.Read(Options.SettingsFile(profile,folder)).Private,"profile takes precedence over legacy copy");
            }
            finally
            {
                foreach(var path in new[]{old,normal})
                    if(File.Exists(path)) { File.Delete(path); Directory.Delete(Path.GetDirectoryName(path)); }
                if(Directory.Exists(profile)) Directory.Delete(profile);
                if(Directory.Exists(folder)) Directory.Delete(folder);
            }
            new Home().CheckBackground(Check);
        }
    }

    // Exercise the real Home lifetime handlers with no native handle, shell or key registration.
    partial class Home
    {
        internal void CheckBackground(Action<bool,string> check)
        {
            bool shell=false,present=false,occupied=true;
            int adds=0,versions=0,removes=0,notices=0;
            string tip=null;
            tray=new TrayIcon(new IntPtr(13),new IntPtr(19),delegate(int op,ref TrayIcon.Data data) {
                if(data.Window.ToInt64()!=13 || data.Id!=1) throw new InvalidOperationException("wrong icon target");
                if(!shell) return false;
                switch(op)
                {
                    case 0:
                        if(present || data.Icon.ToInt64()!=19 || data.Callback!=TrayIcon.Callback) return false;
                        adds++; tip=data.Tip; present=true; return true;
                    case 1:
                        if(!present) return false;
                        if(data.Flags==16) notices++; else tip=data.Tip;
                        return true;
                    case 2: removes++; present=false; return true;
                    case 4: if(data.Version==4) versions++; return true;
                    default: throw new InvalidOperationException("unknown tray operation");
                }
            });
            var registered=new Dictionary<int,uint>();
            hotkeys=new Hotkeys((id,flags,key)=>{
                if(occupied && key==112) return false;
                registered.Add(id,key);
                return true;
            },id=>registered.Remove(id));
            RegisterShortcuts();
            check(StartupStatus().Contains("hidden=True tray=False located=False key=112 modifiers=0 bound=False"),
                "startup report distinguishes a missing icon and unavailable F1 without touching the desktop");
            check(!tray.Present && !IsVisible && registered.Count==4 && trayFailures==1 &&
                maintenance.Interval==TimeSpan.FromSeconds(2),"login before shell and partial key conflict");
            shell=true;
            Maintain();
            check(present && tray.Present && tip.Contains("F1 已占用") && adds==versions && adds==1 &&
                maintenance.Interval==TimeSpan.FromSeconds(5),"recover tray before F1 is available");
            Maintain();
            check(registered.Count==4 && notices==0 && adds==1,"no repeated notifications or duplicate icon");
            occupied=false;
            Maintain();
            int editId=registered.Single(k=>k.Value==112).Key;
            check(!IsVisible && CanLaunch && registered.Count==5 && tip.Contains("F1 截图") &&
                hotkeys.Command(editId,112L<<16)==(int)Job.Edit && maintenance.Interval==TimeSpan.FromSeconds(60),
                "background F1 recovers without activating the main window");
            present=false;
            taskbarCreated=0xc007;
            bool handled=false;
            Hotkey(IntPtr.Zero,taskbarCreated,IntPtr.Zero,IntPtr.Zero,ref handled);
            check(!tray.Present,"taskbar recreation invalidates the registration immediately");
            Dispatcher.Invoke(DispatcherPriority.Background,new Action(delegate{}));
            check(present && adds==2 && versions==2 && !IsVisible,"Explorer restart restores the same icon");
            present=false;
            Maintain();
            check(present && adds==3 && versions==3,"lost icon recovers even without a shell broadcast");
            var unsaved=new CaptureRecord(Scenery.Logo(32));
            Remember(unsaved);
            var controls=(StackPanel)((DockPanel)((Border)root.Children[0]).Child).Children[0];
            var actions=controls.Children.OfType<Button>().ToList();
            var minimize=actions.Single(b=>b.ToolTip.ToString().Contains("最小化到任务栏"));
            var hide=actions.Single(b=>b.ToolTip.ToString().Contains("收起到托盘"));
            // Feed registration results to our dispatcher only. Never post a Windows key or capture a screen.
            int captures=0;
            captureByKey=job=>{if(job==Job.Edit) captures++;};
            Action requestCapture=()=>{
                bool consumed=false;
                Hotkey(IntPtr.Zero,0x312,new IntPtr(editId),new IntPtr(112<<16),ref consumed);
                Dispatcher.Invoke(DispatcherPriority.Background,new Action(delegate{}));
                check(consumed,"background hotkey routed to the app");
            };
            minimize.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            requestCapture();
            check(captures==1 && WindowState==WindowState.Minimized && ShowInTaskbar && CanLaunch && registered.Count==5,
                "minimize keeps the taskbar and global shortcuts");
            WindowState=WindowState.Normal;
            for(int i=0;i<10;i++)
            {
                hide.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                requestCapture();
            }
            check(captures==11,"repeated hidden captures need no activation or restart");
            var cancel=new CancelEventArgs();
            OnClosing(cancel);
            Dispatcher.Invoke(DispatcherPriority.Background,new Action(delegate{}));
            check(cancel.Cancel && !closing && !IsVisible && present && adds==3 && removes==0 &&
                hotkeys.Command(editId,112L<<16)==(int)Job.Edit,"close and Alt+F4 keep F1 and tray active");
            check(recent.Count==1 && recent[0]==unsaved,"hide and minimize preserve unsaved history");
            busy=true;
            requestCapture();
            check(captures==11,"do not re-enter an active editor");
            ExitApp();
            check(!closing && present && registered.Count==5,"an active editor blocks explicit exit");
            busy=false;
            Forget();
            shell=false;
            hide.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            check(WindowState==WindowState.Minimized && !tray.Present && CanLaunch && registered.Count==5,
                "missing tray falls back to taskbar without losing shortcuts");
            shell=true;
            Maintain();
            check(tray.Present && adds==3 && new WindowInteropHelper(this).Handle==IntPtr.Zero,
                "recover a transient failure without duplication or a native window");
            preferences=preferences.Copy();
            preferences.Prefix[0]=Options.Off;
            RegisterShortcuts();
            Maintain();
            check(!hotkeys.Bound(0) && registered.Count==4 && tip.Contains("快捷键已关闭"),
                "background recovery respects an explicitly disabled F1");
            ExitApp();
            Maintain();
            check(closing && !present && !CanLaunch && registered.Count==0 && removes==1 && !maintenance.IsEnabled,
                "explicit exit releases tray and keys once, even with queued maintenance");
        }
    }
}
