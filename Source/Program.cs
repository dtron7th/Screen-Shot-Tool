// Sozin - X · Snippet Tool — entry point
//   Snippet Tool.exe           → asks to take over Print Screen (until it has), then opens the capture panel
//   Snippet Tool.exe --tray    → starts quietly in the tray (used when Windows starts)
using System;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace Sozin
{
    static class Program
    {
        public static Icon AppIcon;
        public static bool JustUpdated;   // started by the updater after installing a new version

        [STAThread]
        static void Main(string[] args)
        {
            bool tray = Array.IndexOf(args, "--tray") >= 0;
            JustUpdated = Array.IndexOf(args, "--updated") >= 0;
            bool created;
            using (EventWaitHandle wake = new EventWaitHandle(false, EventResetMode.AutoReset, "Sozin-Snippet-Tool-wake"))
            using (Mutex single = new Mutex(true, "Sozin-Snippet-Tool-single", out created))
            {
                if (!created)
                {
                    if (!tray) wake.Set();   // already running: just bring it up
                    return;
                }
                try { Native.MakeDpiAware(); } catch { }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.ThreadException += delegate(object s, ThreadExceptionEventArgs e) { Report(e.Exception); };
                AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e) { Report(e.ExceptionObject as Exception); };

                using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) Theme.Scale = g.DpiX / 96f;
                try { AppIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { AppIcon = SystemIcons.Application; }
                Sui.LoadFonts(Theme.AppName);
                Store.Load();

                App app = new App(tray);
                app.ListenForLaunches(wake);
                Application.Run(app);
            }
        }

        static void Report(Exception ex)
        {
            if (ex == null) return;
            try
            {
                Directory.CreateDirectory(Store.Dir);
                File.AppendAllText(Path.Combine(Store.Dir, "error.log"), DateTime.Now + "\r\n" + ex + "\r\n\r\n");
            }
            catch { }
            MessageBox.Show("Something went wrong:\r\n\r\n" + ex.Message + "\r\n\r\nDetails were saved to error.log in %APPDATA%\\" + Theme.AppName + ".",
                Theme.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}
