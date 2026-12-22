using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;

namespace AGYPulse
{
    public static class Program
    {
        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [STAThread]
        public static void Main(string[] args)
        {
            bool createdNew;
            using (var mutex = new Mutex(true, @"Global\AGY_PULSE_NATIVE_SINGLETON_V1", out createdNew))
            {
                if (!createdNew) return;

                try { SetProcessDPIAware(); } catch { }

                var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                app.DispatcherUnhandledException += (s, e) =>
                {
                    try
                    {
                        Directory.CreateDirectory(ConfigStore.DataDir);
                        File.AppendAllText(Path.Combine(ConfigStore.DataDir, "crash.log"),
                            DateTime.Now.ToString("s") + " " + e.Exception + Environment.NewLine);
                    }
                    catch { }
                    e.Handled = true;
                };

                var win = new HudWindow();
                app.MainWindow = win;
                win.Show();
                app.Run();
            }
        }
    }
}
