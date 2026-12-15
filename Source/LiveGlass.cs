// Sozin UI — real glass: a window shows what is behind it, blurred and tinted. Shared by every Sozin desktop app.
//   live  – small windows that stay out of screen captures look at the screen "through" themselves several times a second
//   still – big windows take a picture of the screen just before they open, and a new one whenever they are moved,
//           resized or brought to the front (they step out of screen captures for that moment only)
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Sozin
{
    sealed class LiveGlass : IDisposable
    {
        const int K = 6;          // the screen is read at 1/6 size: that is most of the blur, and it's cheap
        const int M = 5;          // extra small pixels around the window, so the blur is right up to its edges

        public static bool Calm;  // set while recording: look less often

        readonly Control host;
        readonly Timer timer = new Timer();
        readonly int baseTint;
        bool live, stepsOut;
        public event Action Changed;   // the glass looks different now
        int[] raw;                // last look at the screen, to notice when nothing changed
        Bitmap sample; Rectangle area;   // blurred small picture, and the part of the screen it covers
        Bitmap pane; Point paneAt;       // ready to paint
        int lastGrab, still;
        bool settling;            // still glass: the window is being moved
        float lum = -1;
        public Color Average = Color.FromArgb(24, 28, 40);

        // Typing boxes can't be see-through in Windows: they get one flat colour taken from the glass around them.
        // Rounded to steps, so it stays put unless the background really changes.
        public Color Well
        {
            get { return Color.FromArgb((Average.R / 2 + 6) / 8 * 8, (Average.G / 2 + 7) / 8 * 8, (Average.B / 2 + 10) / 8 * 8); }
        }
        public Color Match(Control c) { Color w = Well; if (c.BackColor != w) c.BackColor = w; return w; }

        [DllImport("user32.dll")] static extern bool GetWindowDisplayAffinity(IntPtr hwnd, out uint affinity);
        [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr hwnd, uint affinity);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hwnd);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hwnd, IntPtr hdc);
        [DllImport("dwmapi.dll")] static extern int DwmFlush();
        [DllImport("gdi32.dll")] static extern bool StretchBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, int sw, int sh, int rop);
        [DllImport("gdi32.dll")] static extern int SetStretchBltMode(IntPtr hdc, int mode);

        // baseTint: how smoky the glass is over a black screen (0-255). Over bright things it darkens by itself so text stays readable.
        public LiveGlass(Control host, int baseTint)
        {
            this.host = host; this.baseTint = baseTint;
            timer.Interval = 150;
            timer.Tick += delegate { Tick(); };
            host.VisibleChanged += delegate { if (host.Visible && live) { still = 0; timer.Interval = 150; timer.Start(); } else timer.Stop(); };
            host.LocationChanged += delegate { if (host.Visible) Moved(); };
            host.SizeChanged += delegate { if (host.Visible) { if (live) Grab(false); else Moved(); } };
            Form f = host as Form;
            if (f != null) f.Activated += delegate { if (!live) StepOut(); };
        }

        // For windows that are part of normal screenshots: first picture when the window is made (nothing on screen yet)
        public LiveGlass Still()
        {
            host.HandleCreated += delegate { if (!host.Visible || sample == null) BeforeShow(); stepsOut = Environment.OSVersion.Platform == PlatformID.Win32NT; };
            return this;
        }

        int steppedOut;
        // Leave screen captures for two screen refreshes, look at what is behind, come back
        void StepOut()
        {
            if (!stepsOut || Calm || !host.IsHandleCreated || !host.Visible || host.Width < 60 || host.Left < -30000) return;
            if (steppedOut != 0 && Environment.TickCount - steppedOut < 250) return;
            steppedOut = Environment.TickCount;
            uint a = 0;
            try
            {
                if (!SetWindowDisplayAffinity(host.Handle, 0x11)) { stepsOut = false; return; }   // Windows before 2004
                try
                {
                    if (!GetWindowDisplayAffinity(host.Handle, out a) || a != 0x11) { stepsOut = false; return; }
                    DwmFlush(); DwmFlush();
                    Grab(true);
                }
                finally { SetWindowDisplayAffinity(host.Handle, 0); }
            }
            catch { stepsOut = false; }
        }

        // Call once the window has its handle and has been excluded from captures
        public void Start(IntPtr handle)
        {
            uint a = 0;
            try { live = GetWindowDisplayAffinity(handle, out a) && a == 0x11; } catch { live = false; }
        }

        // Call just before the window appears
        public void BeforeShow() { raw = null; lum = -1; Grab(true); }

        public void Dispose() { timer.Dispose(); if (sample != null) sample.Dispose(); if (pane != null) pane.Dispose(); sample = pane = null; }

        void Tick()
        {
            if (!host.Visible) { timer.Stop(); return; }
            if (!live) { timer.Stop(); settling = false; if (host.Left > -30000) { StepOut(); Repaint(); } return; }
            still = Grab(false) ? 0 : still + 1;
            int want = Calm ? 700 : still > 12 ? 450 : 150;   // nothing moving behind us: slow down
            if (timer.Interval != want) timer.Interval = want;
        }

        void Moved()
        {
            if (live && Environment.TickCount - lastGrab > 30) Grab(false);
            if (!live) { settling = true; timer.Interval = 120; timer.Stop(); timer.Start(); return; }
            if (pane == null || paneAt != Origin()) host.Invalidate();
        }

        void Repaint()
        {
            host.Invalidate(!live);   // in big windows every control paints the glass behind itself
            if (Changed != null) Changed();
        }

        Point Origin() { return host.IsHandleCreated ? host.PointToScreen(Point.Empty) : host.Location; }

        bool Grab(bool force)
        {
            lastGrab = Environment.TickCount;
            Rectangle vs = SystemInformation.VirtualScreen, want;
            if (live)
            {
                Point o = Origin();
                Size s = host.ClientSize;
                want = new Rectangle(o.X - M * K, o.Y - M * K, (s.Width + K - 1) / K * K + M * K * 2, (s.Height + K - 1) / K * K + M * K * 2);
            }
            else if (force) want = new Rectangle(vs.X, vs.Y, vs.Width / K * K, vs.Height / K * K);
            else return false;

            int w = want.Width / K, h = want.Height / K;
            if (w < 2 || h < 2) return false;
            int[] px;
            try { px = Read(want, w, h); } catch { return false; }
            Extend(px, w, h, want, vs);
            if (raw != null && raw.Length == px.Length && area == want && Same(raw, px)) return false;
            raw = (int[])px.Clone();
            Blur(px, w, h); Blur(px, w, h); Richer(px);
            if (sample == null || sample.Width != w || sample.Height != h) { if (sample != null) sample.Dispose(); sample = new Bitmap(w, h, PixelFormat.Format32bppRgb); }
            BitmapData d = sample.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
            for (int y = 0; y < h; y++) Marshal.Copy(px, y * w, new IntPtr(d.Scan0.ToInt64() + (long)y * d.Stride), w);
            sample.UnlockBits(d);
            area = want;
            if (pane != null) { pane.Dispose(); pane = null; }
            Repaint();
            return true;
        }

        static int[] Read(Rectangle r, int w, int h)
        {
            int[] px = new int[w * h];
            using (Bitmap b = new Bitmap(w, h, PixelFormat.Format32bppRgb))
            {
                if (Environment.OSVersion.Platform == PlatformID.Win32NT)
                {
                    using (Graphics g = Graphics.FromImage(b))
                    {
                        IntPtr src = GetDC(IntPtr.Zero), dst = g.GetHdc();
                        try { SetStretchBltMode(dst, 4 /*HALFTONE: averages*/); StretchBlt(dst, 0, 0, w, h, src, r.X, r.Y, r.Width, r.Height, 0x00CC0020); }
                        finally { g.ReleaseHdc(dst); ReleaseDC(IntPtr.Zero, src); }
                    }
                }
                else
                {
                    using (Bitmap full = new Bitmap(r.Width, r.Height, PixelFormat.Format32bppRgb))
                    {
                        using (Graphics g = Graphics.FromImage(full)) g.CopyFromScreen(r.X, r.Y, 0, 0, r.Size);
                        using (Graphics g = Graphics.FromImage(b)) { g.InterpolationMode = InterpolationMode.HighQualityBilinear; g.DrawImage(full, new Rectangle(0, 0, w, h)); }
                    }
                }
                BitmapData d = b.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
                for (int y = 0; y < h; y++) Marshal.Copy(new IntPtr(d.Scan0.ToInt64() + (long)y * d.Stride), px, y * w, w);
                b.UnlockBits(d);
            }
            return px;
        }

        // Beyond the edge of the desktop there is only black: carry the last real pixels outwards instead
        static void Extend(int[] p, int w, int h, Rectangle r, Rectangle vs)
        {
            int x0 = Math.Max(0, (vs.X - r.X + K - 1) / K), x1 = Math.Min(w - 1, (vs.Right - r.X) / K - 1);
            int y0 = Math.Max(0, (vs.Y - r.Y + K - 1) / K), y1 = Math.Min(h - 1, (vs.Bottom - r.Y) / K - 1);
            if (x0 == 0 && y0 == 0 && x1 == w - 1 && y1 == h - 1 || x1 < x0 || y1 < y0) return;
            for (int y = 0; y < h; y++)
            {
                int sy = y < y0 ? y0 : y > y1 ? y1 : y;
                for (int x = 0; x < w; x++)
                {
                    int sx = x < x0 ? x0 : x > x1 ? x1 : x;
                    if (sx != x || sy != y) p[y * w + x] = p[sy * w + sx];
                }
            }
        }

        static bool Same(int[] a, int[] b)
        {
            long d = 0;
            for (int i = 0; i < a.Length; i++)
                d += Math.Abs((a[i] >> 16 & 255) - (b[i] >> 16 & 255)) + Math.Abs((a[i] >> 8 & 255) - (b[i] >> 8 & 255)) + Math.Abs((a[i] & 255) - (b[i] & 255));
            return d < a.Length;   // under a third of a level per channel
        }

        // a little more colour, like thick glass
        static void Richer(int[] p)
        {
            for (int i = 0; i < p.Length; i++)
            {
                int c = p[i], r = c >> 16 & 255, g = c >> 8 & 255, b = c & 255, l = (r * 54 + g * 183 + b * 19) >> 8;
                p[i] = Clamp(l + (r - l) * 11 / 8) << 16 | Clamp(l + (g - l) * 11 / 8) << 8 | Clamp(l + (b - l) * 11 / 8);
            }
        }
        static int Clamp(int v) { return v < 0 ? 0 : v > 255 ? 255 : v; }

        // box blur, 5 wide, across then down
        static void Blur(int[] p, int w, int h)
        {
            int[] t = new int[p.Length];
            Pass(p, t, w, h, 1, w);
            Pass(t, p, h, w, w, 1);
        }
        static void Pass(int[] s, int[] d, int len, int lines, int step, int line)
        {
            for (int l = 0; l < lines; l++)
                for (int i = 0; i < len; i++)
                {
                    int r = 0, g = 0, b = 0;
                    for (int k = -2; k <= 2; k++)
                    {
                        int j = i + k; if (j < 0) j = 0; else if (j >= len) j = len - 1;
                        int c = s[l * line + j * step];
                        r += c >> 16 & 255; g += c >> 8 & 255; b += c & 255;
                    }
                    d[l * line + i * step] = (r + 2) / 5 << 16 | (g + 2) / 5 << 8 | (b + 2) / 5;
                }
        }

        void Build(Size s, Point o)
        {
            if (pane != null) pane.Dispose();
            pane = new Bitmap(s.Width, s.Height, PixelFormat.Format32bppPArgb);
            paneAt = o;
            // how bright is it behind this window? the brightest quarter decides, so text is readable everywhere on the pane
            int tint = baseTint;
            List<int> l = new List<int>();
            long ar = 0, ag = 0, ab = 0;
            for (int y = Math.Max(0, (o.Y - area.Y) / K); y < Math.Min(sample.Height, (o.Y - area.Y + s.Height) / K); y += 2)
                for (int x = Math.Max(0, (o.X - area.X) / K); x < Math.Min(sample.Width, (o.X - area.X + s.Width) / K); x += 2)
                {
                    int c = raw[y * sample.Width + x];
                    int r = c >> 16 & 255, g = c >> 8 & 255, b = c & 255;
                    l.Add((r * 54 + g * 183 + b * 19) >> 8); ar += r; ag += g; ab += b;
                }
            if (l.Count > 0)
            {
                l.Sort();
                float now = l[l.Count * 4 / 5] / 255f;
                lum = lum < 0 ? now : lum + (now - lum) * 0.5f;   // ease, so the pane doesn't flicker
                tint = (int)(baseTint + (Math.Max(baseTint, 196) - baseTint) * Math.Min(1, lum * 1.15f));
                float k = tint / 255f;
                Average = Color.FromArgb((int)(ar / l.Count * (1 - k) + 10 * k), (int)(ag / l.Count * (1 - k) + 13 * k), (int)(ab / l.Count * (1 - k) + 24 * k));
            }
            using (Graphics g = Graphics.FromImage(pane))
            {
                g.Clear(Sui.Ink);
                g.InterpolationMode = InterpolationMode.Bilinear;
                g.PixelOffsetMode = PixelOffsetMode.HighSpeed;
                using (ImageAttributes ia = new ImageAttributes())
                {
                    ia.SetWrapMode(WrapMode.TileFlipXY);
                    g.DrawImage(sample, new Rectangle(area.X - o.X, area.Y - o.Y, area.Width, area.Height), 0, 0, sample.Width, sample.Height, GraphicsUnit.Pixel, ia);
                }
                g.PixelOffsetMode = PixelOffsetMode.Default;
                using (SolidBrush b = new SolidBrush(Color.FromArgb(tint, 10, 13, 24))) g.FillRectangle(b, 0, 0, s.Width, s.Height);
                // light falling on the top of the pane
                int top = Math.Min(s.Height, Theme.D(120));
                using (LinearGradientBrush b = new LinearGradientBrush(new Rectangle(0, -1, s.Width, top + 2), Color.FromArgb(34, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), LinearGradientMode.Vertical)) g.FillRectangle(b, 0, 0, s.Width, top);
            }
        }

        public void Paint(Graphics g, Rectangle clip) { Paint(g, 0, 0, clip); }

        // dx, dy: where the window's corner is in this drawing (controls pass minus their own position)
        public void Paint(Graphics g, int dx, int dy, Rectangle clip)
        {
            Size s = host.ClientSize;
            if (s.Width < 1 || s.Height < 1) return;
            if (sample == null) { using (SolidBrush b = new SolidBrush(Sui.Solid)) g.FillRectangle(b, clip); return; }
            Point o = Origin();
            if (pane == null || pane.Width != s.Width || pane.Height != s.Height || paneAt != o && !settling) Build(s, o);
            GraphicsState st = g.Save();
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.DrawImage(pane, clip, clip.X - dx, clip.Y - dy, clip.Width, clip.Height, GraphicsUnit.Pixel);
            g.Restore(st);
        }
    }

    // ---------------- menus ----------------
    static class GlassMenu
    {
        static readonly Dictionary<ToolStrip, LiveGlass> panes = new Dictionary<ToolStrip, LiveGlass>();

        public static void Attach(ToolStripDropDown m)
        {
            if (panes.ContainsKey(m)) return;
            LiveGlass gl = new LiveGlass(m, 120);
            panes[m] = gl;
            m.Opening += delegate { IntPtr h = m.Handle; gl.Start(h); gl.BeforeShow(); };
            m.Disposed += delegate { panes.Remove(m); gl.Dispose(); };
        }

        public static bool Has(ToolStrip t) { return panes.ContainsKey(t); }

        public static bool Paint(ToolStripRenderEventArgs e)
        {
            LiveGlass gl;
            if (!panes.TryGetValue(e.ToolStrip, out gl)) return false;
            gl.Paint(e.Graphics, new Rectangle(Point.Empty, e.ToolStrip.Size));
            return true;
        }

        public static void Highlight(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected || !e.Item.Enabled) return;   // the glass shows through
            Sui.Hq(e.Graphics);
            Sui.Fill(e.Graphics, new RectangleF(Theme.D(4), 1, e.Item.Width - Theme.D(8), e.Item.Height - 2), Theme.D(6), Color.FromArgb(130, 99, 91, 255), Color.Empty);
        }

        public static void Separator(ToolStripSeparatorRenderEventArgs e)
        {
            int y = e.Item.Height / 2;
            using (Pen p = new Pen(Sui.LineHi)) e.Graphics.DrawLine(p, Theme.D(10), y, e.Item.Width - Theme.D(10), y);
        }
    }
}
