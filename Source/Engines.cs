// Sozin - X · Snippet Tool — engines: ffmpeg screen recorder, Windows OCR text extractor
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace Sozin
{
    // ---------------- ffmpeg (shared with the other Sozin apps when they already downloaded it) ----------------
    static class FF
    {
        static readonly string Local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        public static readonly string BinDir = Path.Combine(Local, Theme.AppName, "bin");
        const string Url = "https://github.com/yt-dlp/FFmpeg-Builds/releases/download/latest/ffmpeg-master-latest-win64-gpl.zip";
        public static string Exe = Path.Combine(BinDir, "ffmpeg.exe");

        public static bool Find()
        {
            foreach (string p in new[] { Exe,
                Path.Combine(Local, "Sozin Streamer", "bin", "ffmpeg.exe"),
                Path.Combine(Local, "Sozin Youtube Downloader", "bin", "ffmpeg.exe") })
                if (File.Exists(p)) { Exe = p; return true; }
            return false;
        }

        public static void Ensure(Action<string> status)
        {
            if (Find()) return;
            Directory.CreateDirectory(BinDir);
            ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072;
            string zip = Path.Combine(BinDir, "ffmpeg.zip");
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(Url);
            req.UserAgent = "Sozin-Snippet-Tool";
            using (HttpWebResponse res = (HttpWebResponse)req.GetResponse())
            using (Stream s = res.GetResponseStream())
            using (FileStream f = File.Create(zip))
            {
                long total = res.ContentLength, got = 0, last = 0;
                byte[] buf = new byte[1 << 16];
                int n;
                while ((n = s.Read(buf, 0, buf.Length)) > 0)
                {
                    f.Write(buf, 0, n); got += n;
                    if (total > 0 && got - last > (2 << 20)) { last = got; status("Downloading the video engine (one time)… " + (got * 100 / total) + "%"); }
                }
            }
            status("Unpacking the video engine…");
            using (ZipArchive za = ZipFile.OpenRead(zip))
                foreach (ZipArchiveEntry en in za.Entries)
                    if (en.FullName.EndsWith("/bin/ffmpeg.exe", StringComparison.OrdinalIgnoreCase)) en.ExtractToFile(Exe, true);
            try { File.Delete(zip); } catch { }
            if (!File.Exists(Exe)) throw new Exception("ffmpeg.exe was not found in the download.");
        }

        // ffmpeg has no DPI manifest. Without this, on a scaled display (125%, 150%…) Windows would hand it a
        // shrunken desktop and the recorded area would be off. Same as ticking "Override high DPI scaling → Application".
        public static void MakeDpiAware()
        {
            try
            {
                using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers"))
                {
                    string cur = k.GetValue(Exe) as string ?? "";
                    if (cur.IndexOf("HIGHDPIAWARE", StringComparison.OrdinalIgnoreCase) >= 0) return;
                    string v = cur.Trim().Length == 0 ? "~ HIGHDPIAWARE" : (cur.StartsWith("~") ? cur.Trim() + " HIGHDPIAWARE" : "~ " + cur.Trim() + " HIGHDPIAWARE");
                    k.SetValue(Exe, v);
                }
            }
            catch { }
        }

        public static string Q(string a)
        {
            if (a == null) return "\"\"";
            if (a.Length > 0 && a.IndexOfAny(new[] { ' ', '\t', '"' }) < 0) return a;
            StringBuilder sb = new StringBuilder("\"");
            int bs = 0;
            foreach (char c in a)
            {
                if (c == '\\') { bs++; continue; }
                if (c == '"') { sb.Append('\\', bs * 2 + 1); sb.Append('"'); bs = 0; continue; }
                sb.Append('\\', bs); bs = 0; sb.Append(c);
            }
            sb.Append('\\', bs * 2);
            sb.Append('"');
            return sb.ToString();
        }

        public static Process Start(string args, bool stdin)
        {
            ProcessStartInfo psi = new ProcessStartInfo(Exe, args);
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardError = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardInput = stdin;
            psi.StandardErrorEncoding = Encoding.UTF8;
            return Process.Start(psi);
        }

        public static string RunText(string args, int timeoutMs)
        {
            try
            {
                using (Process p = Start(args, false))
                {
                    StringBuilder sb = new StringBuilder();
                    p.OutputDataReceived += delegate(object s, DataReceivedEventArgs e) { if (e.Data != null) lock (sb) sb.AppendLine(e.Data); };
                    p.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e) { if (e.Data != null) lock (sb) sb.AppendLine(e.Data); };
                    p.BeginOutputReadLine(); p.BeginErrorReadLine();
                    if (!p.WaitForExit(timeoutMs)) { try { p.Kill(); } catch { } }
                    p.WaitForExit(500);
                    lock (sb) return sb.ToString();
                }
            }
            catch (Exception ex) { return ex.Message; }
        }

        // DirectShow microphones
        public static List<string> Mics()
        {
            List<string> list = new List<string>();
            string txt = RunText("-hide_banner -list_devices true -f dshow -i dummy", 8000);
            foreach (Match m in Regex.Matches(txt, "\"([^\"]+)\"\\s*\\(audio\\)")) if (!list.Contains(m.Groups[1].Value)) list.Add(m.Groups[1].Value);
            if (list.Count == 0)
            {
                bool inAudio = false;
                foreach (string line in txt.Split('\n'))
                {
                    if (line.Contains("DirectShow audio devices")) { inAudio = true; continue; }
                    if (line.Contains("DirectShow video devices")) inAudio = false;
                    Match m = Regex.Match(line, "\\]\\s+\"([^\"]+)\"");
                    if (inAudio && m.Success && !line.Contains("Alternative name")) list.Add(m.Groups[1].Value);
                }
            }
            return list;
        }
    }

    // ---------------- screen recorder (a chosen area of the screen, optional microphone) → MP4 ----------------
    //   Pause works in segments: pausing finishes the current piece, resuming starts a new one, and Stop
    //   joins the pieces into one MP4 (no re-encoding).
    sealed class Recorder
    {
        Process proc;
        readonly StringBuilder log = new StringBuilder();
        readonly List<string> segments = new List<string>();
        readonly object gate = new object();
        string micName, segDir;
        TimeSpan done;              // length of the finished pieces
        DateTime segStart;
        public string File_;
        public Rectangle Area;      // what is being recorded, in physical screen pixels
        public bool WithMic;
        public bool Active;         // a recording is in progress (running or paused)
        public bool Paused;
        public bool Running { get { return Active; } }
        public event Action<string> Failed;

        public void Start(bool mic, Rectangle area)
        {
            Directory.CreateDirectory(Store.VideosDir);
            File_ = Path.Combine(Store.VideosDir, "Recording " + DateTime.Now.ToString("yyyy-MM-dd HHmmss") + ".mp4");
            micName = null;
            if (mic)
            {
                List<string> mics = FF.Mics();
                string pref = Store.Get("Mic", "");
                micName = mics.Contains(pref) ? pref : (mics.Count > 0 ? mics[0] : null);
            }
            WithMic = micName != null;
            // x264 needs an even width and height
            Rectangle vs = Native.VirtualScreen;
            area.Intersect(vs);
            area.Width &= ~1; area.Height &= ~1;
            if (area.Width < 16 || area.Height < 16) throw new Exception("That area is too small to record.");
            Area = area;
            FF.MakeDpiAware();
            segDir = Path.Combine(Path.GetTempPath(), "SozinSnippetRec", DateTime.Now.Ticks.ToString());
            Directory.CreateDirectory(segDir);
            segments.Clear();
            done = TimeSpan.Zero;
            Paused = false;
            Active = true;
            StartSegment();
        }

        void StartSegment()
        {
            string seg = Path.Combine(segDir, "part" + segments.Count.ToString("000") + ".mp4");
            int fps = Store.GetInt("Fps", 30);
            StringBuilder a = new StringBuilder("-hide_banner -loglevel error -y ");
            a.Append("-rtbufsize 256M -f gdigrab -framerate " + fps + " -draw_mouse 1 ");
            a.Append("-offset_x " + Area.X + " -offset_y " + Area.Y + " -video_size " + Area.Width + "x" + Area.Height + " -i desktop ");
            if (WithMic) a.Append("-f dshow -audio_buffer_size 50 -i " + FF.Q("audio=" + micName) + " ");
            a.Append("-map 0:v ");
            if (WithMic) a.Append("-map 1:a ");
            a.Append("-c:v libx264 -preset ultrafast -tune zerolatency -crf 22 -pix_fmt yuv420p -r " + fps + " ");
            if (WithMic) a.Append("-c:a aac -b:a 160k -ar 48000 ");
            a.Append("-movflags +faststart " + FF.Q(seg));
            lock (log) log.Length = 0;
            Process p = FF.Start(a.ToString(), true);
            p.EnableRaisingEvents = true;
            p.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e) { if (e.Data != null) lock (log) { log.AppendLine(e.Data); } };
            p.BeginErrorReadLine();
            p.BeginOutputReadLine();
            lock (gate) { proc = p; segments.Add(seg); }
            segStart = DateTime.Now;
            p.Exited += delegate
            {
                lock (gate) { if (p != proc) return; proc = null; }   // a normal pause/stop clears proc first
                string msg;
                lock (log) msg = log.ToString().Trim();
                Active = false;
                if (Failed != null) Failed(msg.Length > 0 ? msg : "The recorder stopped unexpectedly.");
            };
        }

        // Asks ffmpeg to finish the current piece cleanly
        void EndSegment()
        {
            Process p;
            lock (gate) { p = proc; proc = null; }
            if (p == null) return;
            done += DateTime.Now - segStart;
            try { p.StandardInput.Write("q"); p.StandardInput.Flush(); } catch { }
            if (!p.WaitForExit(10000)) { try { p.Kill(); } catch { } }
            try { p.Dispose(); } catch { }
        }

        // Pause / resume take a moment (the piece is finished on disk): call them off the UI thread
        public void Pause()
        {
            if (!Active || Paused) return;
            Paused = true;
            EndSegment();
        }

        public void Resume()
        {
            if (!Active || !Paused) return;
            StartSegment();
            Paused = false;
        }

        // Finishes the recording; returns the saved MP4 or null
        public string Stop()
        {
            if (!Active) return null;
            EndSegment();
            Active = false; Paused = false;
            List<string> parts = new List<string>();
            foreach (string sg in segments) if (File.Exists(sg) && new FileInfo(sg).Length > 2048) parts.Add(sg);
            string result = null;
            try
            {
                if (parts.Count == 1) { File.Copy(parts[0], File_, true); result = File_; }
                else if (parts.Count > 1)
                {
                    string list = Path.Combine(segDir, "parts.txt");
                    StringBuilder sb = new StringBuilder();
                    foreach (string pt in parts) sb.Append("file '" + pt.Replace("\\", "/").Replace("'", "'\\''") + "'\n");
                    File.WriteAllText(list, sb.ToString(), new UTF8Encoding(false));
                    FF.RunText("-hide_banner -loglevel error -y -f concat -safe 0 -i " + FF.Q(list) + " -c copy -movflags +faststart " + FF.Q(File_), 120000);
                    if (File.Exists(File_) && new FileInfo(File_).Length > 0) result = File_;
                    else { File.Copy(parts[0], File_, true); result = File_; }   // joining failed: keep at least the first piece
                }
            }
            catch { }
            try { Directory.Delete(segDir, true); } catch { }
            return result != null && File.Exists(result) && new FileInfo(result).Length > 0 ? result : null;
        }

        public TimeSpan Length { get { return Active && !Paused ? done + (DateTime.Now - segStart) : done; } }

        public string Elapsed
        {
            get
            {
                TimeSpan t = Length;
                return t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"mm\:ss");
            }
        }
    }

    // ---------------- text extractor: the OCR engine built into Windows 10/11 (Windows.Media.Ocr) ----------------
    static class Ocr
    {
        // Reads every image given (separated by |) and writes one row per word:
        // image index, line number, x, y, width, height, text. Images over the engine's size limit are scaled down first.
        const string Script = @"param([string]$In, [string]$Out)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Runtime.WindowsRuntime
$null = [Windows.Storage.StorageFile, Windows.Storage, ContentType = WindowsRuntime]
$null = [Windows.Storage.Streams.RandomAccessStream, Windows.Storage.Streams, ContentType = WindowsRuntime]
$null = [Windows.Graphics.Imaging.BitmapDecoder, Windows.Graphics, ContentType = WindowsRuntime]
$null = [Windows.Graphics.Imaging.BitmapTransform, Windows.Graphics, ContentType = WindowsRuntime]
$null = [Windows.Media.Ocr.OcrEngine, Windows.Foundation, ContentType = WindowsRuntime]
$asTask = ([System.WindowsRuntimeSystemExtensions].GetMethods() | Where-Object { $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1' })[0]
function Await($op, [Type]$t) { $task = $asTask.MakeGenericMethod($t).Invoke($null, @($op)); $null = $task.Wait(-1); $task.Result }
$engine = [Windows.Media.Ocr.OcrEngine]::TryCreateFromUserProfileLanguages()
if ($engine -eq $null) { throw 'No OCR language is installed in Windows (Settings > Time & language > Language).' }
$max = [double][Windows.Media.Ocr.OcrEngine]::MaxImageDimension
$inv = [System.Globalization.CultureInfo]::InvariantCulture
$rows = New-Object System.Collections.Generic.List[string]
$errors = New-Object System.Collections.Generic.List[string]
$paths = $In.Split('|')
for ($p = 0; $p -lt $paths.Length; $p++) {
  try {
    $file = Await ([Windows.Storage.StorageFile]::GetFileFromPathAsync($paths[$p])) ([Windows.Storage.StorageFile])
    $stream = Await ($file.OpenAsync([Windows.Storage.FileAccessMode]::Read)) ([Windows.Storage.Streams.IRandomAccessStream])
    $decoder = Await ([Windows.Graphics.Imaging.BitmapDecoder]::CreateAsync($stream)) ([Windows.Graphics.Imaging.BitmapDecoder])
    $k = 1.0
    if ($max -gt 0 -and ($decoder.PixelWidth -gt $max -or $decoder.PixelHeight -gt $max)) { $k = [Math]::Min($max / $decoder.PixelWidth, $max / $decoder.PixelHeight) }
    if ($k -lt 1.0) {
      $t = New-Object Windows.Graphics.Imaging.BitmapTransform
      $t.ScaledWidth = [uint32][Math]::Floor($decoder.PixelWidth * $k)
      $t.ScaledHeight = [uint32][Math]::Floor($decoder.PixelHeight * $k)
      $t.InterpolationMode = [Windows.Graphics.Imaging.BitmapInterpolationMode]::Fant
      $bitmap = Await ($decoder.GetSoftwareBitmapAsync([Windows.Graphics.Imaging.BitmapPixelFormat]::Bgra8, [Windows.Graphics.Imaging.BitmapAlphaMode]::Premultiplied, $t, [Windows.Graphics.Imaging.ExifOrientationMode]::IgnoreExifOrientation, [Windows.Graphics.Imaging.ColorManagementMode]::DoNotColorManage)) ([Windows.Graphics.Imaging.SoftwareBitmap])
    } else {
      $bitmap = Await ($decoder.GetSoftwareBitmapAsync()) ([Windows.Graphics.Imaging.SoftwareBitmap])
    }
    $result = Await ($engine.RecognizeAsync($bitmap)) ([Windows.Media.Ocr.OcrResult])
    $li = 0
    foreach ($line in $result.Lines) {
      foreach ($w in $line.Words) {
        $r = $w.BoundingRect
        $rows.Add([string]::Format($inv, ""{0}`t{1}`t{2}`t{3}`t{4}`t{5}`t{6}"", $p, $li, $r.X / $k, $r.Y / $k, $r.Width / $k, $r.Height / $k, $w.Text))
      }
      $li++
    }
    $stream.Dispose()
  } catch { $errors.Add($_.Exception.Message) }
}
if ($rows.Count -eq 0 -and $errors.Count -eq $paths.Length) { throw $errors[0] }
[System.IO.File]::WriteAllLines($Out, $rows, (New-Object System.Text.UTF8Encoding $false))
";

        public sealed class Word { public RectangleF R; public string Text; public int Line; }

        // Plain text: words joined by spaces, one line per OCR line
        public static string Join(List<Word> words)
        {
            StringBuilder sb = new StringBuilder();
            int line = -1;
            foreach (Word w in words)
            {
                if (line >= 0) sb.Append(w.Line != line ? "\r\n" : " ");
                sb.Append(w.Text);
                line = w.Line;
            }
            return sb.ToString();
        }

        public static string Read(Bitmap img) { return Join(ReadWords(img)); }

        // One picture handed to Windows OCR: a prepared variant (or a tile of one) and how its pixels map back to the snip
        sealed class Job { public string File; public int Pass; public double Scale; public float OffX, OffY; public int Pad; public int W, H; public bool EdgeL, EdgeT, EdgeR, EdgeB; }

        const int TileMax = 2200, TileOverlap = 260;

        // Runs on a worker thread. Returns every word with its box in the snip's own pixels, in reading order;
        // throws with a readable message on failure.
        //   To find every word, the snip is read several ways and the results are combined:
        //   • two sizes (small UI text needs enlarging; big headings read better smaller)
        //   • as captured, high contrast, high contrast reversed (light text on dark)
        //   • local contrast, both ways round — text on coloured buttons, bars and panels stands out from its own surroundings
        //   • big pictures are cut into overlapping tiles
        //   Where passes disagree on a word, the reading most of them agree on wins.
        public static List<Word> ReadWords(Bitmap img)
        {
            string dir = Path.Combine(Path.GetTempPath(), "SozinSnippetOcr");
            Directory.CreateDirectory(dir);
            foreach (string old in Directory.GetFiles(dir, "snip*.png")) { try { File.Delete(old); } catch { } }
            string ps1 = Path.Combine(dir, "ocr.ps1"), txt = Path.Combine(dir, "snip.txt");
            File.WriteAllText(ps1, Script, new UTF8Encoding(true));
            try { File.Delete(txt); } catch { }

            int big = Math.Max(img.Width, img.Height);
            double sA = big < 600 ? 3.0 : big < 1400 ? 2.5 : 2.0;      // main size: small text becomes ~25–40 px tall
            if (big * sA > 9000) sA = Math.Max(1.0, 9000.0 / big);
            double sB = Math.Max(1.0, sA / 2.0);                         // second size for large text
            const int pad = 24;

            List<Job> jobs = new List<Job>();
            int pass = 0;
            using (Bitmap a = Prepare(img, sA, pad))
            {
                AddJobs(jobs, dir, a, pass++, sA, pad);
                using (Bitmap v = Contrast(a, false)) AddJobs(jobs, dir, v, pass++, sA, pad);
                using (Bitmap v = Contrast(a, true)) AddJobs(jobs, dir, v, pass++, sA, pad);
                using (Bitmap v = LocalContrast(a, sA, false)) AddJobs(jobs, dir, v, pass++, sA, pad);
                using (Bitmap v = LocalContrast(a, sA, true)) AddJobs(jobs, dir, v, pass++, sA, pad);
            }
            if (sB < sA - 0.4)
                using (Bitmap b = Prepare(img, sB, pad))
                {
                    AddJobs(jobs, dir, b, pass++, sB, pad);
                    using (Bitmap v = LocalContrast(b, sB, false)) AddJobs(jobs, dir, v, pass++, sB, pad);
                    using (Bitmap v = LocalContrast(b, sB, true)) AddJobs(jobs, dir, v, pass++, sB, pad);
                }

            List<string> files = new List<string>();
            foreach (Job jb in jobs) files.Add(jb.File);
            string sysPs = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), @"WindowsPowerShell\v1.0\powershell.exe");
            ProcessStartInfo psi = new ProcessStartInfo(File.Exists(sysPs) ? sysPs : "powershell.exe",
                "-NoProfile -NonInteractive -ExecutionPolicy Bypass -File " + FF.Q(ps1) + " -In " + FF.Q(string.Join("|", files.ToArray())) + " -Out " + FF.Q(txt));
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardError = true;
            psi.RedirectStandardOutput = true;
            using (Process p = Process.Start(psi))
            {
                string err = p.StandardError.ReadToEnd();
                p.StandardOutput.ReadToEnd();
                if (!p.WaitForExit(180000)) { try { p.Kill(); } catch { } throw new Exception("Reading the text took too long."); }
                if (!File.Exists(txt))
                {
                    Match m = Regex.Match(err ?? "", "(?m)^(.*?)\\r?$");
                    string first = m.Success ? m.Groups[1].Value.Trim() : "";
                    throw new Exception(first.Length > 0 ? first : "Windows OCR is not available on this PC.");
                }
            }
            bool[] plain = new bool[pass];
            for (int i = 0; i < pass; i++) plain[i] = i <= 2 || i == 5;   // as captured / high contrast / reversed, and as captured at the second size
            return Combine(ParseRows(File.ReadAllLines(txt, Encoding.UTF8), jobs), pass, plain);
        }

        // Saves a prepared picture, cut into overlapping tiles if it's big
        static void AddJobs(List<Job> jobs, string dir, Bitmap b, int pass, double scale, int pad)
        {
            int nx = b.Width <= TileMax ? 1 : (int)Math.Ceiling((b.Width - TileOverlap) / (double)(TileMax - TileOverlap));
            int ny = b.Height <= TileMax ? 1 : (int)Math.Ceiling((b.Height - TileOverlap) / (double)(TileMax - TileOverlap));
            int tw = nx == 1 ? b.Width : (int)Math.Ceiling((b.Width + (nx - 1) * TileOverlap) / (double)nx);
            int th = ny == 1 ? b.Height : (int)Math.Ceiling((b.Height + (ny - 1) * TileOverlap) / (double)ny);
            for (int ty = 0; ty < ny; ty++)
                for (int tx = 0; tx < nx; tx++)
                {
                    int x0 = nx == 1 ? 0 : Math.Min(b.Width - tw, tx * (tw - TileOverlap));
                    int y0 = ny == 1 ? 0 : Math.Min(b.Height - th, ty * (th - TileOverlap));
                    Job jb = new Job();
                    jb.Pass = pass; jb.Scale = scale; jb.Pad = pad;
                    jb.OffX = x0; jb.OffY = y0; jb.W = Math.Min(tw, b.Width); jb.H = Math.Min(th, b.Height);
                    jb.EdgeL = tx > 0; jb.EdgeT = ty > 0; jb.EdgeR = tx < nx - 1; jb.EdgeB = ty < ny - 1;   // inner edges shared with a neighbour tile
                    jb.File = Path.Combine(dir, "snip" + jobs.Count.ToString("00") + ".png");
                    if (nx == 1 && ny == 1) b.Save(jb.File, ImageFormat.Png);
                    else using (Bitmap t = b.Clone(new Rectangle(x0, y0, jb.W, jb.H), b.PixelFormat)) t.Save(jb.File, ImageFormat.Png);
                    jobs.Add(jb);
                }
        }

        // OCR rows → words in snip pixels, grouped by pass
        static List<List<Word>> ParseRows(string[] rows, List<Job> jobs)
        {
            int passes = 0;
            foreach (Job jb in jobs) passes = Math.Max(passes, jb.Pass + 1);
            List<List<Word>> byPass = new List<List<Word>>();
            for (int i = 0; i < passes; i++) byPass.Add(new List<Word>());
            System.Globalization.CultureInfo inv = System.Globalization.CultureInfo.InvariantCulture;
            System.Globalization.NumberStyles fl = System.Globalization.NumberStyles.Float;
            foreach (string row in rows)
            {
                string[] f = row.Split(new[] { '\t' }, 7);
                if (f.Length < 7 || f[6].Trim().Length == 0) continue;
                int ji, line; float x, y, ww, hh;
                if (!int.TryParse(f[0], out ji) || ji < 0 || ji >= jobs.Count || !int.TryParse(f[1], out line)
                    || !float.TryParse(f[2], fl, inv, out x) || !float.TryParse(f[3], fl, inv, out y)
                    || !float.TryParse(f[4], fl, inv, out ww) || !float.TryParse(f[5], fl, inv, out hh)) continue;
                Job jb = jobs[ji];
                // a word cut by a tile's inner edge is read whole by the neighbouring tile: skip the cut copy
                const float m = 3;
                if ((jb.EdgeL && x < m) || (jb.EdgeT && y < m) || (jb.EdgeR && x + ww > jb.W - m) || (jb.EdgeB && y + hh > jb.H - m)) continue;
                Word wd = new Word();
                wd.Line = ji * 100000 + line;   // unique per picture; lines are rebuilt later
                wd.Text = f[6].Trim();
                wd.R = new RectangleF((float)((jb.OffX + x - jb.Pad) / jb.Scale), (float)((jb.OffY + y - jb.Pad) / jb.Scale), (float)(ww / jb.Scale), (float)(hh / jb.Scale));
                byPass[jb.Pass].Add(wd);
            }
            // tiles of one pass overlap: keep one copy of each word
            for (int i = 0; i < byPass.Count; i++) byPass[i] = Dedupe(byPass[i]);
            return byPass;
        }

        static float Cover(RectangleF a, RectangleF b)
        {
            RectangleF i = RectangleF.Intersect(a, b);
            if (i.Width <= 0 || i.Height <= 0) return 0;
            float small = Math.Min(a.Width * a.Height, b.Width * b.Height);
            return small > 0 ? i.Width * i.Height / small : 0;
        }

        static List<Word> Dedupe(List<Word> ws)
        {
            ws.Sort(delegate(Word a, Word b) { return a.R.Top.CompareTo(b.R.Top); });
            List<Word> keep = new List<Word>();
            bool[] gone = new bool[ws.Count];
            for (int i = 0; i < ws.Count; i++)
            {
                if (gone[i]) continue;
                for (int j = i + 1; j < ws.Count && ws[j].R.Top < ws[i].R.Bottom; j++)
                    if (!gone[j] && Cover(ws[i].R, ws[j].R) > 0.6f)
                    {
                        // keep the longer reading (a whole word beats a piece of it)
                        if (ws[j].Text.Length > ws[i].Text.Length) { gone[i] = true; break; }
                        gone[j] = true;
                    }
                if (!gone[i]) keep.Add(ws[i]);
            }
            return keep;
        }

        // Combine all passes. Words from different passes that cover the same spot form a group; inside a group each pass
        // offers its reading (one or more words), and the reading most passes agree on wins. Words only one pass saw are kept.
        static List<Word> Combine(List<List<Word>> passes, int passCount) { return Combine(passes, passCount, null); }

        // plain: which passes are ordinary readings (as captured / high contrast). Text found only by a single local-contrast
        // pass needs a second pass to agree, because those passes also pick up texture in photos and 3D scenes.
        static List<Word> Combine(List<List<Word>> passes, int passCount, bool[] plain)
        {
            List<Word> all = new List<Word>();
            List<int> from = new List<int>();
            for (int p = 0; p < passes.Count; p++) foreach (Word w in passes[p]) { all.Add(w); from.Add(p); }
            int n = all.Count;
            int[] idx = new int[n];
            for (int i = 0; i < n; i++) idx[i] = i;
            Array.Sort(idx, delegate(int a, int b) { return all[a].R.Top.CompareTo(all[b].R.Top); });
            int[] parent = new int[n];
            for (int i = 0; i < n; i++) parent[i] = i;
            Func<int, int> find = null;
            find = delegate(int x) { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; };
            for (int a = 0; a < n; a++)
            {
                Word wa = all[idx[a]];
                for (int b = a + 1; b < n; b++)
                {
                    Word wb = all[idx[b]];
                    if (wb.R.Top >= wa.R.Bottom) break;
                    if (from[idx[a]] == from[idx[b]]) continue;
                    if (Cover(wa.R, wb.R) > 0.35f) { int ra = find(idx[a]), rb = find(idx[b]); if (ra != rb) parent[ra] = rb; }
                }
            }
            Dictionary<int, List<int>> groups = new Dictionary<int, List<int>>();
            for (int i = 0; i < n; i++) { int r = find(i); List<int> g; if (!groups.TryGetValue(r, out g)) groups[r] = g = new List<int>(); g.Add(i); }
            int[] passTotal = new int[Math.Max(1, passCount)];
            for (int p = 0; p < passes.Count; p++) passTotal[p] = passes[p].Count;

            List<Word> outp = new List<Word>();
            foreach (List<int> g in groups.Values)
            {
                // each pass's reading of this spot, left to right
                Dictionary<int, List<Word>> perPass = new Dictionary<int, List<Word>>();
                foreach (int i in g) { List<Word> l; if (!perPass.TryGetValue(from[i], out l)) perPass[from[i]] = l = new List<Word>(); l.Add(all[i]); }
                Dictionary<string, int> votes = new Dictionary<string, int>();
                Dictionary<int, string> reading = new Dictionary<int, string>();
                foreach (KeyValuePair<int, List<Word>> kv in perPass)
                {
                    kv.Value.Sort(delegate(Word a, Word b) { return a.R.X.CompareTo(b.R.X); });
                    StringBuilder sb = new StringBuilder();
                    foreach (Word w in kv.Value) { if (sb.Length > 0) sb.Append(' '); sb.Append(w.Text); }
                    string key = sb.ToString();
                    reading[kv.Key] = key;
                    int c; votes.TryGetValue(key, out c); votes[key] = c + 1;
                }
                int bestPass = -1; int bestVotes = -1; int bestLen = -1; int bestTotal = -1;
                foreach (KeyValuePair<int, string> kv in reading)
                {
                    int v = votes[kv.Value], len = Regex.Replace(kv.Value, @"\W", "").Length, tot = passTotal[kv.Key];
                    // most votes; then the reading with more letters/digits (a full word beats a fragment); then the pass that found most overall
                    if (v > bestVotes || (v == bestVotes && (len > bestLen || (len == bestLen && tot > bestTotal))))
                    { bestPass = kv.Key; bestVotes = v; bestLen = len; bestTotal = tot; }
                }
                if (perPass.Count == 1 && plain != null && bestPass < plain.Length && !plain[bestPass] && !LooksLikeText(reading[bestPass])) continue;   // texture, not text
                outp.AddRange(perPass[bestPass]);
            }
            // a lone speck of punctuation seen by only one pass, nowhere near other words, is noise from the contrast passes
            List<Word> clean = new List<Word>();
            foreach (Word w in outp)
            {
                bool speck = w.Text.Length == 1 && !char.IsLetterOrDigit(w.Text[0]);
                if (speck)
                {
                    bool near = false;
                    RectangleF zone = RectangleF.Inflate(w.R, w.R.Height * 3 + 4, w.R.Height * 0.5f + 2);
                    foreach (Word o in outp) if (o != w && o.Text.Length > 1 && zone.IntersectsWith(o.R)) { near = true; break; }
                    if (!near) continue;
                }
                clean.Add(w);
            }
            return Relines(clean);
        }

        // Text found by just one local-contrast pass is kept when it reads like words: a vowel or a digit somewhere, and
        // mostly letters/digits. Texture in photos tends to come out as runs like "SSS", "|||" or "~-".
        static bool LooksLikeText(string t)
        {
            int good = 0, total = 0; bool vowelOrDigit = false;
            foreach (char c in t)
            {
                if (c == ' ') continue;
                total++;
                if (char.IsLetterOrDigit(c)) good++;
                if (char.IsDigit(c) || "aeiouyAEIOUYàáâäèéêëìíîïòóôöùúûüÀÁÂÄÈÉÊËÌÍÎÏÒÓÔÖÙÚÛÜ".IndexOf(c) >= 0) vowelOrDigit = true;
            }
            return total > 0 && vowelOrDigit && good * 10 >= total * 6;
        }

        // Kept for callers that merge their own passes
        public static List<Word> Merge(List<List<Word>> passes) { List<List<Word>> d = new List<List<Word>>(); foreach (List<Word> p in passes) d.Add(Dedupe(new List<Word>(p))); return Combine(d, passes.Count); }

        // Upscaled copy with a border in the snip's own corner colour (text touching the edge is still found)
        static Bitmap Prepare(Bitmap img, double scale, int pad)
        {
            int w = Math.Max(1, (int)(img.Width * scale)), h = Math.Max(1, (int)(img.Height * scale));
            Bitmap b = new Bitmap(w + pad * 2, h + pad * 2, PixelFormat.Format32bppRgb);
            using (Graphics g = Graphics.FromImage(b))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                using (SolidBrush bg = new SolidBrush(img.GetPixel(0, 0))) g.FillRectangle(bg, 0, 0, b.Width, b.Height);
                g.DrawImage(img, new Rectangle(pad, pad, w, h));
            }
            return b;
        }

        static byte[] Luma(Bitmap src, out int w, out int h)
        {
            w = src.Width; h = src.Height;
            System.Drawing.Imaging.BitmapData sd = src.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
            int[] px = new int[w * h];
            for (int y = 0; y < h; y++) System.Runtime.InteropServices.Marshal.Copy(sd.Scan0 + y * sd.Stride, px, y * w, w);
            src.UnlockBits(sd);
            byte[] lum = new byte[px.Length];
            for (int i = 0; i < px.Length; i++)
            {
                int c = px[i];
                lum[i] = (byte)((((c >> 16) & 255) * 299 + ((c >> 8) & 255) * 587 + (c & 255) * 114) / 1000);
            }
            return lum;
        }

        static Bitmap FromLuma(byte[] v, int w, int h)
        {
            Bitmap dst = new Bitmap(w, h, PixelFormat.Format32bppRgb);
            System.Drawing.Imaging.BitmapData dd = dst.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
            int[] px = new int[w];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++) { int g = v[y * w + x]; px[x] = unchecked((int)0xFF000000) | (g << 16) | (g << 8) | g; }
                System.Runtime.InteropServices.Marshal.Copy(px, 0, dd.Scan0 + y * dd.Stride, w);
            }
            dst.UnlockBits(dd);
            return dst;
        }

        // Grey-scale, stretched to full contrast. Not inverted: whichever is darker on average becomes the text colour.
        // Inverted: the opposite, so text drawn the other way round is read too.
        static Bitmap Contrast(Bitmap src, bool invert)
        {
            int w, h;
            byte[] lum = Luma(src, out w, out h);
            int[] hist = new int[256];
            long sum = 0;
            for (int i = 0; i < lum.Length; i++) { hist[lum[i]]++; sum += lum[i]; }
            int lo = 0, hi = 255, acc = 0, cut = lum.Length / 50;    // ignore the darkest / brightest 2 %
            for (int i = 0; i < 256; i++) { acc += hist[i]; if (acc > cut) { lo = i; break; } }
            acc = 0;
            for (int i = 255; i >= 0; i--) { acc += hist[i]; if (acc > cut) { hi = i; break; } }
            if (hi - lo < 16) { lo = Math.Max(0, lo - 8); hi = Math.Min(255, hi + 8); }
            bool darkBackground = sum / Math.Max(1, lum.Length) < 128;
            bool flip = darkBackground ^ invert;
            byte[] o = new byte[lum.Length];
            for (int i = 0; i < lum.Length; i++)
            {
                int v = (lum[i] - lo) * 255 / Math.Max(1, hi - lo);
                v = v < 0 ? 0 : v > 255 ? 255 : v;
                o[i] = (byte)(flip ? 255 - v : v);
            }
            return FromLuma(o, w, h);
        }

        // Local contrast: each pixel is compared with the average of its own neighbourhood (about two text-heights wide),
        // so text stands out from whatever it sits on — a coloured button, a toolbar, a photo. lighter=false finds text darker
        // than its surroundings, lighter=true text lighter than its surroundings. Either way the result is dark text on white.
        static Bitmap LocalContrast(Bitmap src, double scale, bool lighter)
        {
            int w, h;
            byte[] lum = Luma(src, out w, out h);
            int r = Math.Max(10, (int)(14 * scale));                 // window radius in prepared pixels
            long[] integ = new long[(w + 1) * (h + 1)];
            for (int y = 0; y < h; y++)
            {
                long row = 0;
                for (int x = 0; x < w; x++)
                {
                    row += lum[y * w + x];
                    integ[(y + 1) * (w + 1) + x + 1] = integ[y * (w + 1) + x + 1] + row;
                }
            }
            byte[] o = new byte[lum.Length];
            for (int y = 0; y < h; y++)
            {
                int y0 = Math.Max(0, y - r), y1 = Math.Min(h, y + r + 1);
                for (int x = 0; x < w; x++)
                {
                    int x0 = Math.Max(0, x - r), x1 = Math.Min(w, x + r + 1);
                    long s = integ[y1 * (w + 1) + x1] - integ[y0 * (w + 1) + x1] - integ[y1 * (w + 1) + x0] + integ[y0 * (w + 1) + x0];
                    int mean = (int)(s / ((y1 - y0) * (x1 - x0)));
                    int d = lighter ? lum[y * w + x] - mean : mean - lum[y * w + x];   // how much this pixel stands out the chosen way
                    // a soft ramp instead of a hard threshold keeps letter edges smooth for the OCR
                    int v = 255 - (d - 6) * 255 / 34;
                    o[y * w + x] = (byte)(v < 0 ? 0 : v > 255 ? 255 : v);
                }
            }
            return FromLuma(o, w, h);
        }

        // Group words into lines and put them in reading order. A word joins a line when its middle is level with the
        // line's middle and it's a similar height (so one tall box can't swallow several lines); lines top to bottom,
        // words left to right.
        public static List<Word> Relines(List<Word> words)
        {
            // 1. keep together the words the OCR itself put on one line (Line holds a per-picture line id at this point)
            Dictionary<int, List<Word>> segs = new Dictionary<int, List<Word>>();
            foreach (Word w in words) { List<Word> l; if (!segs.TryGetValue(w.Line, out l)) segs[w.Line] = l = new List<Word>(); l.Add(w); }
            // each piece's middle and height = medians of its words (letters with tails don't throw it off)
            List<List<Word>> pieces = new List<List<Word>>(segs.Values);
            List<float> pc = new List<float>(), ph = new List<float>();
            foreach (List<Word> pcw in pieces)
            {
                List<float> cs = new List<float>(), hs = new List<float>();
                foreach (Word w in pcw) { cs.Add(w.R.Y + w.R.Height / 2); hs.Add(Math.Max(1f, w.R.Height)); }
                cs.Sort(); hs.Sort();
                pc.Add(cs[cs.Count / 2]); ph.Add(hs[hs.Count / 2]);
            }
            // 2. pieces that sit level with each other and are a similar height form one line
            List<int> order = new List<int>();
            for (int i = 0; i < pieces.Count; i++) order.Add(i);
            order.Sort(delegate(int a, int b) { return pc[a].CompareTo(pc[b]); });
            List<List<Word>> lines = new List<List<Word>>();
            List<float> lc = new List<float>(), lh = new List<float>();
            foreach (int k in order)
            {
                int best = -1; float bestD = float.MaxValue;
                for (int i = 0; i < lines.Count; i++)
                {
                    float d = Math.Abs(pc[k] - lc[i]);
                    float ratio = Math.Max(ph[k], lh[i]) / Math.Min(ph[k], lh[i]);
                    if (d < 0.6f * Math.Min(ph[k], lh[i]) && ratio < 2.6f && d < bestD) { bestD = d; best = i; }
                }
                if (best < 0) { lines.Add(new List<Word>(pieces[k])); lc.Add(pc[k]); lh.Add(ph[k]); }
                else
                {
                    float n0 = lines[best].Count, n1 = pieces[k].Count;
                    lc[best] = (lc[best] * n0 + pc[k] * n1) / (n0 + n1);
                    lh[best] = (lh[best] * n0 + ph[k] * n1) / (n0 + n1);
                    lines[best].AddRange(pieces[k]);
                }
            }
            List<int> idx = new List<int>();
            for (int i = 0; i < lines.Count; i++) idx.Add(i);
            idx.Sort(delegate(int a, int b) { return lc[a].CompareTo(lc[b]); });
            List<Word> outp = new List<Word>();
            int ln = 0;
            foreach (int i in idx)
            {
                lines[i].Sort(delegate(Word a, Word b) { return a.R.X.CompareTo(b.R.X); });
                foreach (Word w in lines[i]) { w.Line = ln; outp.Add(w); }
                ln++;
            }
            return outp;
        }
    }
}
