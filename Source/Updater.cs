// Sozin - X · Snippet Tool — self-updater
//   Each start, the app reads version.txt from the GitHub repo. If that version is newer than this one,
//   a window in the middle of the screen asks to update. "Update" downloads the new Snippet Tool.exe from
//   the repo, a tiny script swaps it in once this copy has closed, and the new version starts.
//
//   version.txt (in the repo root):  first line = version, e.g. 1.0.1; any further lines = what's new
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyVersion(Sozin.Updater.Version)]   // lets the updater check a downloaded exe's version

namespace Sozin
{
    static class Updater
    {
        public const string Version = "1.0.6";
        public const string Repo = "dtron7th/Screen-Shot-Tool";
        const string Raw = "https://raw.githubusercontent.com/" + Repo + "/main/";
        // GitHub's API serves the file as it is right now; the raw site can lag a few minutes behind a push
        const string Api = "https://api.github.com/repos/" + Repo + "/contents/";

        static string Fetch(string name)
        {
            try
            {
                using (WebClient wc = Client())
                {
                    wc.Headers[HttpRequestHeader.Accept] = "application/vnd.github.raw";
                    return wc.DownloadString(Api + name + "?ref=main");
                }
            }
            catch { }   // API limit reached or blocked: fall back to the raw site
            using (WebClient wc = Client()) return wc.DownloadString(Raw + name + Bust());
        }

        static string Bust() { return "?t=" + DateTime.UtcNow.Ticks; }   // skip cached copies

        static WebClient Client()
        {
            try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch { }   // TLS 1.2 for GitHub
            WebClient wc = new WebClient();
            wc.Headers[HttpRequestHeader.UserAgent] = "Sozin-Snippet-Tool/" + Version;
            wc.Headers[HttpRequestHeader.CacheControl] = "no-cache";
            wc.Encoding = Encoding.UTF8;
            return wc;
        }

        public static bool Newer(string remote, string local)
        {
            try { return new Version(remote.Trim()) > new Version(local.Trim()); } catch { return false; }
        }

        // Checks in the background; calls found(version, notes) on the UI thread only when there is a newer version
        public static void Check(Control ui, Action<string, string> found) { Check(ui, found, null); }

        // other: called with "latest" (no newer version) or "offline" — for the manual "Check for updates"
        public static void Check(Control ui, Action<string, string> found, Action<string> other)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    string txt;
                    txt = Fetch("version.txt");
                    string[] lines = txt.Replace("\r", "").Split('\n');
                    string v = lines[0].Trim().TrimStart('v', 'V');
                    if (!Newer(v, Version)) { if (other != null && ui.IsHandleCreated) ui.BeginInvoke((MethodInvoker)delegate { other("latest"); }); return; }
                    StringBuilder notes = new StringBuilder();
                    for (int i = 1; i < lines.Length; i++) if (lines[i].Trim().Length > 0) notes.AppendLine(lines[i].Trim());
                    if (ui.IsHandleCreated) ui.BeginInvoke((MethodInvoker)delegate { found(v, notes.ToString().Trim()); });
                }
                catch { if (other != null && ui.IsHandleCreated) ui.BeginInvoke((MethodInvoker)delegate { other("offline"); }); }   // offline: try again next start
            });
        }

        // Downloads the new exe to the temp folder (API first, raw site if that fails); checks it really is version
        // 'expect' before handing it over. progress(0–100), then done(path) or failed(message), on the UI thread.
        public static WebClient Download(string expect, Action<int> progress, Action<string> done, Action<string> failed)
        {
            return DownloadFrom(true, expect, progress, done, failed);
        }

        static WebClient DownloadFrom(bool api, string expect, Action<int> progress, Action<string> done, Action<string> failed)
        {
            string tmp = Path.Combine(Path.GetTempPath(), "Sozin Snippet Tool update.exe");
            WebClient wc = Client();
            if (api) wc.Headers[HttpRequestHeader.Accept] = "application/vnd.github.raw";
            wc.DownloadProgressChanged += delegate(object s, DownloadProgressChangedEventArgs e) { progress(e.ProgressPercentage); };
            wc.DownloadFileCompleted += delegate(object s, System.ComponentModel.AsyncCompletedEventArgs e)
            {
                wc.Dispose();
                if (e.Cancelled) return;
                if (e.Error != null)
                {
                    if (api) { DownloadFrom(false, expect, progress, done, failed); return; }
                    failed(e.Error.Message); return;
                }
                try
                {
                    // make sure it really is a program, not an error page
                    FileInfo fi = new FileInfo(tmp);
                    byte[] head = new byte[2];
                    using (FileStream fs = File.OpenRead(tmp)) fs.Read(head, 0, 2);
                    if (fi.Length < 50 * 1024 || head[0] != 'M' || head[1] != 'Z')
                    {
                        if (api) { DownloadFrom(false, expect, progress, done, failed); return; }
                        failed("The download wasn't a valid Snippet Tool.exe."); return;
                    }
                    // and that it's the new version, not a copy GitHub hasn't refreshed yet
                    Version got = null;
                    try { got = System.Reflection.AssemblyName.GetAssemblyName(tmp).Version; } catch { }
                    Version want = null;
                    try { want = new Version(expect); } catch { }
                    if (got != null && want != null && got < want)
                    {
                        if (api) { DownloadFrom(false, expect, progress, done, failed); return; }
                        failed("GitHub is still publishing version " + expect + ". Try again in a few minutes.");
                        return;
                    }
                    done(tmp);
                }
                catch (Exception ex) { failed(ex.Message); }
            };
            string url = api ? Api + "Snippet%20Tool.exe?ref=main" : Raw + "Snippet%20Tool.exe" + Bust();
            wc.DownloadFileAsync(new Uri(url), tmp);
            return wc;
        }

        // Writes a small script that waits for this copy to close, puts the new exe in place and starts it
        public static void SwapAndRestart(string newExe)
        {
            string target = Application.ExecutablePath;
            int pid = Process.GetCurrentProcess().Id;
            string cmd = Path.Combine(Path.GetTempPath(), "sozin-snippet-update.cmd");
            string script =
                "@echo off\r\n" +
                "set tries=0\r\n" +
                ":wait\r\n" +
                "tasklist /FI \"PID eq " + pid + "\" 2>nul | find \"" + pid + "\" >nul && (timeout /t 1 /nobreak >nul & goto wait)\r\n" +
                ":copy\r\n" +
                "copy /y \"" + newExe + "\" \"" + target + "\" >nul 2>&1\r\n" +
                "if errorlevel 1 (set /a tries+=1 & if %tries% lss 30 (timeout /t 1 /nobreak >nul & goto copy))\r\n" +
                "del \"" + newExe + "\" >nul 2>&1\r\n" +
                "start \"\" \"" + target + "\" --updated\r\n" +
                "del \"%~f0\" >nul 2>&1\r\n";
            File.WriteAllText(cmd, script, Encoding.Default);
            ProcessStartInfo psi = new ProcessStartInfo("cmd.exe", "/c \"" + cmd + "\"");
            psi.CreateNoWindow = true;
            psi.UseShellExecute = false;
            psi.WindowStyle = ProcessWindowStyle.Hidden;
            Process.Start(psi);
        }
    }

    // ---------------- "Update available" window (middle of the screen) ----------------
    sealed class UpdateWindow : WidgetForm
    {
        readonly string version, notes;
        readonly Action restartNow;
        string state = "ask";   // ask → downloading → failed
        int pct;
        string error;
        WebClient dl;

        public UpdateWindow(string version, string notes, Action restartNow)
        {
            this.version = version; this.notes = notes; this.restartNow = restartNow;
            Title = Theme.AppName;
            TitleIcon = "logo";
            ShowPin = false;
            TopMost = true;
            int notesH = notes.Length > 0 ? Theme.D(Math.Min(6, notes.Split('\n').Length) * 18 + 14) : 0;
            ClientSize = new Size(Theme.D(430), HeaderH + Theme.D(174) + notesH);
            RebuildHits();
        }

        public void ShowCentered()
        {
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            try { wa = Screen.FromPoint(Cursor.Position).WorkingArea; } catch { }
            Location = new Point(wa.X + (wa.Width - Width) / 2, wa.Y + (wa.Height - Height) / 2);
            ShowFront();
        }

        protected override void LayoutBody()
        {
            int bw = Theme.D(124), bh = Theme.D(38), y = ClientSize.Height - Theme.D(18) - bh;
            Hits.Add(new Hit("yes", new Rectangle(ClientSize.Width - Theme.D(18) - bw, y, bw, bh), ""));
            Hits.Add(new Hit("no", new Rectangle(ClientSize.Width - Theme.D(28) - bw * 2, y, bw, bh), ""));
        }

        protected override void OnHit(string id)
        {
            if (id == "close" || id == "no")
            {
                if (dl != null) { try { dl.CancelAsync(); } catch { } dl = null; }
                Close();
                return;
            }
            if (id == "yes" && state != "downloading") StartDownload();
            else base.OnHit(id);
        }

        void StartDownload()
        {
            state = "downloading"; pct = 0; error = null; Invalidate();
            dl = Updater.Download(version,
                delegate(int p) { pct = p; Invalidate(); },
                delegate(string file)
                {
                    dl = null; state = "restarting"; Invalidate(); Update();
                    try { Updater.SwapAndRestart(file); restartNow(); }
                    catch (Exception ex) { state = "failed"; error = ex.Message; Invalidate(); }
                },
                delegate(string msg) { dl = null; state = "failed"; error = msg; Invalidate(); });
        }

        protected override void PaintBody(Graphics g)
        {
            int pad = Theme.D(22), y = HeaderH + Theme.D(16), w = ClientSize.Width - pad * 2;
            Theme.Hq(g);
            using (SolidBrush b = new SolidBrush(Theme.Text)) g.DrawString("Update available", Theme.UiSemi(12.5f), b, new RectangleF(pad, y, w, Theme.D(30)));
            string body = state == "downloading" ? "Downloading version " + version + "…  " + pct + "%"
                        : state == "restarting" ? "Installing — Snippet Tool will restart in a moment."
                        : state == "failed" ? "The update didn't download: " + error + "  Try again, or later."
                        : "Snippet Tool " + version + " is ready. You have " + Updater.Version + ". Update now?";
            using (SolidBrush b = new SolidBrush(state == "failed" ? Color.FromArgb(255, 130, 130) : Theme.Muted))
                g.DrawString(body, Theme.Ui(9.5f), b, new RectangleF(pad, y + Theme.D(32), w, Theme.D(40)));
            int ny = y + Theme.D(74);
            if (notes.Length > 0)
            {
                using (SolidBrush b = new SolidBrush(Theme.Text))
                    g.DrawString(notes, Theme.Ui(9f), b, new RectangleF(pad, ny, w, Theme.D(Math.Min(6, notes.Split('\n').Length) * 18 + 6)));
                ny += Theme.D(Math.Min(6, notes.Split('\n').Length) * 18 + 14);
            }
            if (state == "downloading" || state == "restarting")
            {
                Rectangle bar = new Rectangle(pad, ny, w, Theme.D(6));
                Theme.FillRound(g, bar, bar.Height / 2f, Color.FromArgb(60, 60, 60), Color.Empty);
                int fw = state == "restarting" ? w : Math.Max(bar.Height, w * pct / 100);
                Theme.FillRound(g, new Rectangle(bar.X, bar.Y, fw, bar.Height), bar.Height / 2f, Theme.Accent, Color.Empty);
            }
            PaintButton(g, Find("no"), null, state == "downloading" ? "Cancel" : "Later", false);
            PaintButton(g, Find("yes"), null, state == "failed" ? "Try again" : state == "ask" ? "Update" : "Updating…", true);
        }
    }
}
