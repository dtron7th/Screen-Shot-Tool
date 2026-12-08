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

        // Runs on a worker thread. Returns every word with its box in the snip's own pixels, in reading order;
        // throws with a readable message on failure.
        public static List<Word> ReadWords(Bitmap img)
        {
            string dir = Path.Combine(Path.GetTempPath(), "SozinSnippetOcr");
            Directory.CreateDirectory(dir);
            string ps1 = Path.Combine(dir, "ocr.ps1"), txt = Path.Combine(dir, "snip.txt");
            File.WriteAllText(ps1, Script, new UTF8Encoding(true));
            try { File.Delete(txt); } catch { }

            // Windows OCR reads best at roughly double size; tiny snips get more, huge ones are capped.
            int big = Math.Max(img.Width, img.Height);
            double scale = big < 600 ? 3.0 : big < 1400 ? 2.5 : 2.0;
            if (big * scale > 5000) scale = Math.Max(1.0, 5000.0 / big);
            const int pad = 20;

            // Three versions of the same picture: as captured, dark-text-on-light (high contrast), and its inverse.
            // Windows OCR often skips light text on dark backgrounds, so between them every region gets read.
            List<string> files = new List<string>();
            using (Bitmap color = Prepare(img, scale, pad))
            {
                string a = Path.Combine(dir, "snip0.png");
                color.Save(a, ImageFormat.Png);
                files.Add(a);
                using (Bitmap gray = Contrast(color, false))
                {
                    string b = Path.Combine(dir, "snip1.png");
                    gray.Save(b, ImageFormat.Png);
                    files.Add(b);
                }
                using (Bitmap gray = Contrast(color, true))
                {
                    string c = Path.Combine(dir, "snip2.png");
                    gray.Save(c, ImageFormat.Png);
                    files.Add(c);
                }
            }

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
                if (!p.WaitForExit(60000)) { try { p.Kill(); } catch { } throw new Exception("Reading the text took too long."); }
                if (!File.Exists(txt))
                {
                    Match m = Regex.Match(err ?? "", "(?m)^(.*?)\\r?$");
                    string first = m.Success ? m.Groups[1].Value.Trim() : "";
                    throw new Exception(first.Length > 0 ? first : "Windows OCR is not available on this PC.");
                }
            }

            // Collect each pass's words
            List<List<Word>> passes = new List<List<Word>>();
            for (int i = 0; i < files.Count; i++) passes.Add(new List<Word>());
            System.Globalization.CultureInfo inv = System.Globalization.CultureInfo.InvariantCulture;
            System.Globalization.NumberStyles fl = System.Globalization.NumberStyles.Float;
            foreach (string row in File.ReadAllLines(txt, Encoding.UTF8))
            {
                string[] f = row.Split(new[] { '\t' }, 7);
                if (f.Length < 7 || f[6].Trim().Length == 0) continue;
                int pass, line; float x, y, ww, hh;
                if (!int.TryParse(f[0], out pass) || pass < 0 || pass >= passes.Count || !int.TryParse(f[1], out line)
                    || !float.TryParse(f[2], fl, inv, out x) || !float.TryParse(f[3], fl, inv, out y)
                    || !float.TryParse(f[4], fl, inv, out ww) || !float.TryParse(f[5], fl, inv, out hh)) continue;
                Word wd = new Word();
                wd.Line = line;
                wd.Text = f[6].Trim();
                wd.R = new RectangleF((float)((x - pad) / scale), (float)((y - pad) / scale), (float)(ww / scale), (float)(hh / scale));   // back to snip pixels
                passes[pass].Add(wd);
            }
            return Merge(passes);
        }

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

        // Grey-scale, stretched to full contrast. Not inverted: whichever is darker on average becomes the text colour.
        // Inverted: the opposite, so text drawn the other way round is read too.
        static Bitmap Contrast(Bitmap src, bool invert)
        {
            int w = src.Width, h = src.Height;
            Bitmap dst = new Bitmap(w, h, PixelFormat.Format32bppRgb);
            System.Drawing.Imaging.BitmapData sd = src.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
            System.Drawing.Imaging.BitmapData dd = dst.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
            int[] px = new int[w * h];
            for (int y = 0; y < h; y++) System.Runtime.InteropServices.Marshal.Copy(sd.Scan0 + y * sd.Stride, px, y * w, w);
            src.UnlockBits(sd);
            byte[] lum = new byte[px.Length];
            int[] hist = new int[256];
            long sum = 0;
            for (int i = 0; i < px.Length; i++)
            {
                int c = px[i];
                int l = (((c >> 16) & 255) * 299 + ((c >> 8) & 255) * 587 + (c & 255) * 114) / 1000;
                lum[i] = (byte)l; hist[l]++; sum += l;
            }
            int lo = 0, hi = 255, acc = 0, cut = px.Length / 50;    // ignore the darkest / brightest 2 %
            for (int i = 0; i < 256; i++) { acc += hist[i]; if (acc > cut) { lo = i; break; } }
            acc = 0;
            for (int i = 255; i >= 0; i--) { acc += hist[i]; if (acc > cut) { hi = i; break; } }
            if (hi - lo < 16) { lo = Math.Max(0, lo - 8); hi = Math.Min(255, hi + 8); }
            bool darkBackground = sum / Math.Max(1, px.Length) < 128;
            bool flip = darkBackground ^ invert;   // make the page light and the text dark (or the reverse for the second pass)
            for (int i = 0; i < px.Length; i++)
            {
                int v = (lum[i] - lo) * 255 / Math.Max(1, hi - lo);
                v = v < 0 ? 0 : v > 255 ? 255 : v;
                if (flip) v = 255 - v;
                px[i] = unchecked((int)0xFF000000) | (v << 16) | (v << 8) | v;
            }
            for (int y = 0; y < h; y++) System.Runtime.InteropServices.Marshal.Copy(px, y * w, dd.Scan0 + y * dd.Stride, w);
            dst.UnlockBits(dd);
            return dst;
        }

        // Union of all passes: start from the pass that found the most, add any word the others found in empty spots,
        // then rebuild lines and put everything in reading order.
        public static List<Word> Merge(List<List<Word>> passes)
        {
            List<Word> all = new List<Word>();
            List<List<Word>> order = new List<List<Word>>(passes);
            order.Sort(delegate(List<Word> a, List<Word> b) { return b.Count.CompareTo(a.Count); });
            foreach (List<Word> pass in order)
                foreach (Word w in pass)
                {
                    bool covered = false;
                    foreach (Word e in all)
                    {
                        RectangleF i = RectangleF.Intersect(e.R, w.R);
                        if (i.Width <= 0 || i.Height <= 0) continue;
                        float small = Math.Min(e.R.Width * e.R.Height, w.R.Width * w.R.Height);
                        if (small > 0 && i.Width * i.Height / small > 0.35f) { covered = true; break; }
                    }
                    if (!covered) all.Add(w);
                }
            return Relines(all);
        }

        // Group words into lines by vertical overlap, sort lines top to bottom and words left to right
        public static List<Word> Relines(List<Word> words)
        {
            List<Word> sorted = new List<Word>(words);
            sorted.Sort(delegate(Word a, Word b) { return (a.R.Y + a.R.Height / 2).CompareTo(b.R.Y + b.R.Height / 2); });
            List<List<Word>> lines = new List<List<Word>>();
            List<RectangleF> bands = new List<RectangleF>();
            foreach (Word w in sorted)
            {
                int best = -1; float bestOverlap = 0;
                for (int i = 0; i < lines.Count; i++)
                {
                    float top = Math.Max(bands[i].Top, w.R.Top), bottom = Math.Min(bands[i].Bottom, w.R.Bottom);
                    float overlap = (bottom - top) / Math.Max(1f, Math.Min(bands[i].Height, w.R.Height));
                    // same line only if the vertical overlap is large and the word isn't far away sideways from a different column
                    if (overlap > 0.5f && overlap > bestOverlap) { bestOverlap = overlap; best = i; }
                }
                if (best < 0) { lines.Add(new List<Word>()); bands.Add(w.R); best = lines.Count - 1; }
                lines[best].Add(w);
                bands[best] = RectangleF.Union(bands[best], w.R);
            }
            List<int> idx = new List<int>();
            for (int i = 0; i < lines.Count; i++) idx.Add(i);
            idx.Sort(delegate(int a, int b) { return bands[a].Top.CompareTo(bands[b].Top); });
            List<Word> outp = new List<Word>();
            int n = 0;
            foreach (int i in idx)
            {
                lines[i].Sort(delegate(Word a, Word b) { return a.R.X.CompareTo(b.R.X); });
                foreach (Word w in lines[i]) { w.Line = n; outp.Add(w); }
                n++;
            }
            return outp;
        }
    }
}
