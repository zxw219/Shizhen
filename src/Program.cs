using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using System.Reflection;
using System.Runtime.Versioning;

[assembly: AssemblyTitle("拾帧")]
[assembly: AssemblyProduct("拾帧 Shizhen")]
[assembly: AssemblyCopyright("© 2026 Shizhen contributors · MIT")]
[assembly: AssemblyDescription("本地截图、标注、对比和有声录屏")]
[assembly: AssemblyVersion("0.6.0.0")]
[assembly: TargetFramework(".NETFramework,Version=v4.8")]

namespace Shizhen
{
    internal static class Program
    {
        public static void Prepare()
        {
            // shortcut: hardware rendering produced blank frames at 150% here. Retest per driver before enabling it.
            System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
        }

        public static Application CreateApp(ShutdownMode mode)
        {
            var app=new Application {ShutdownMode=mode};
            var theme=(ResourceDictionary)Application.LoadComponent(new Uri("src/Controls.xaml",UriKind.Relative));
            if(!SystemParameters.HighContrast) app.Resources=theme;
            else
            {
                // Keep the original button chrome, but leave standard controls to the system.
                app.Resources["ActionButton"]=theme["ActionButton"];
                app.Resources["HeroButton"]=theme["HeroButton"];
            }
            return app;
        }

        internal static Home FirstHome(bool preview=false)
        {
            // Overlap WPF's first renderer startup with building Home. Keep the temporary
            // dispatcher until Home has its own render context, or WPF can start twice.
            var built=new TaskCompletionSource<bool>();
            var worker=new Thread(()=>{
                try
                {
                    var dispatcher=Dispatcher.CurrentDispatcher;
                    try
                    {
                        GC.KeepAlive(RenderCapability.Tier);
                        built.Task.Wait();
                    }
                    finally { dispatcher.InvokeShutdown(); }
                }
                // Warming is optional. The UI thread always initializes its own context.
                catch(Exception ex) { System.Diagnostics.Debug.WriteLine(ex); }
            }) { IsBackground=true, Name="Shizhen WPF startup" };
            worker.SetApartmentState(ApartmentState.STA);
            worker.Start();
            try { return new Home(preview); }
            finally { built.SetResult(true); }
        }

        [STAThread]
        static void Main()
        {
            Prepare();
            bool first;
            using (var open = new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\Shizhen.App.Open.0f36283e",out first))
            {
                if (!first) { open.Set(); return; }
                var app=CreateApp(ShutdownMode.OnMainWindowClose);
                var home = FirstHome();
                var registration=ThreadPool.RegisterWaitForSingleObject(open,(state,timeout) =>
                    home.Dispatcher.BeginInvoke(new Action(home.Wake)),null,Timeout.Infinite,false);
                try { app.Run(home); }
                finally { registration.Unregister(null); }
            }
        }
    }
}
