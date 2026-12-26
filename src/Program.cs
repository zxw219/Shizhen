using System;
using System.Threading;
using System.Windows;
using System.Reflection;
using System.Runtime.Versioning;

[assembly: AssemblyTitle("拾帧")]
[assembly: AssemblyProduct("拾帧 Shizhen")]
[assembly: AssemblyCopyright("© 2026 Shizhen contributors · MIT")]
[assembly: AssemblyDescription("本地截图、标注、对比和有声录屏")]
[assembly: AssemblyVersion("0.4.0.0")]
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
            if(!SystemParameters.HighContrast)
                using(var theme=typeof(Program).Assembly.GetManifestResourceStream("Shizhen.Controls.xaml"))
                    app.Resources=(ResourceDictionary)System.Windows.Markup.XamlReader.Load(theme);
            return app;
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
                var home = new Home();
                var registration=ThreadPool.RegisterWaitForSingleObject(open,(state,timeout) =>
                    home.Dispatcher.BeginInvoke(new Action(home.Wake)),null,Timeout.Infinite,false);
                try { app.Run(home); }
                finally { registration.Unregister(null); }
            }
        }
    }
}
