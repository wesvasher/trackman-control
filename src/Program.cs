using System;
using System.IO;
using System.Threading;
using System.Windows;

[assembly: System.Reflection.AssemblyTitle("Trackman Control")]
[assembly: System.Reflection.AssemblyVersion("0.2.0.0")]

namespace TrackmanControl
{
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "settings.ini");
            Application app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };

            // Look at the window without touching the mouse or any settings.
            if (args.Length > 0 && args[0] == "--preview")
            {
                bool? dark = args.Length > 1 ? args[1] == "dark" : (bool?)null;
                new MainWindow(path, Config.Load(path), null, null, dark).ShowWindow();
                app.Run();
                return;
            }

            bool first;
            // Launching a second copy just brings up the first one's window.
            using (EventWaitHandle show = new EventWaitHandle(false, EventResetMode.AutoReset,
                @"Local\TrackmanControl.Show", out first))
            {
                if (!first) { show.Set(); return; }

                Config config = Config.Load(path);
                using (SendInputOutput output = new SendInputOutput())
                {
                    Engine engine = new Engine(output, config);
                    using (InputHost host = new InputHost(engine))
                    {
                        MainWindow window = new MainWindow(path, config, engine, host, null);
                        if (Array.IndexOf(args, "--tray") < 0) window.ShowWindow();
                        RegisteredWaitHandle wait = ThreadPool.RegisterWaitForSingleObject(show,
                            delegate { window.ShowFromOtherThread(); }, null, Timeout.Infinite, false);
                        app.Run();
                        wait.Unregister(null);
                        window.CleanUp();
                    }
                    engine.ReleaseAll();
                }
            }
        }
    }
}
