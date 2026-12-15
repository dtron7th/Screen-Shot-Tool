// Sozin - X · Snippet Tool — editor helpers: imported fonts, font list popup, hex colour picker popup
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Sozin
{
    // ---------------- fonts: installed + imported (.ttf / .otf / .ttc kept in %APPDATA%\Sozin Snippet Tool\Fonts) ----------------
    static class EditorFonts
    {
        static readonly PrivateFontCollection pfc = new PrivateFontCollection();
        static bool loaded;
        static List<string> installed;
        public static readonly string Dir = Path.Combine(Store.Dir, "Fonts");

        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] static extern int AddFontResourceEx(string file, uint flags, IntPtr reserved);

        public static void Load()
        {
            if (loaded) return;
            loaded = true;
            try
            {
                if (!Directory.Exists(Dir)) return;
                foreach (string f in Directory.GetFiles(Dir))
                {
                    string ext = Path.GetExtension(f).ToLowerInvariant();
                    if (ext == ".ttf" || ext == ".otf" || ext == ".ttc") { try { AddFile(f); } catch { } }
                }
            }
            catch { }
        }

        static void AddFile(string path)
        {
            pfc.AddFontFile(path);
            try { AddFontResourceEx(path, 0x10 /*FR_PRIVATE*/, IntPtr.Zero); } catch { }   // so the live text box can show it too
        }

        public static List<string> Imported
        {
            get
            {
                Load();
                List<string> l = new List<string>();
                foreach (FontFamily f in pfc.Families) if (!l.Contains(f.Name)) l.Add(f.Name);
                return l;
            }
        }

        public static List<string> Installed
        {
            get
            {
                if (installed != null) return installed;
                installed = new List<string>();
                using (InstalledFontCollection ifc = new InstalledFontCollection())
                    foreach (FontFamily f in ifc.Families)
                        if (f.IsStyleAvailable(FontStyle.Regular) || f.IsStyleAvailable(FontStyle.Bold)) installed.Add(f.Name);
                return installed;
            }
        }

        // Copies the file into the app's font folder and loads it. Returns the font family name.
        public static string Import(string src)
        {
            Load();
            List<string> before = Imported;
            Directory.CreateDirectory(Dir);
            string dst = Path.Combine(Dir, Path.GetFileName(src));
            int n = 2;
            while (File.Exists(dst))
            {
                if (new FileInfo(dst).Length == new FileInfo(src).Length) break;   // same file imported again
                dst = Path.Combine(Dir, Path.GetFileNameWithoutExtension(src) + " (" + (n++) + ")" + Path.GetExtension(src));
            }
            if (!File.Exists(dst)) File.Copy(src, dst);
            try { AddFile(dst); }
            catch (Exception ex) { throw new Exception("Windows could not read this font file (" + ex.Message + ")."); }
            List<string> after = Imported;
            foreach (string name in after) if (!before.Contains(name)) return name;
            // Same family as one already imported (e.g. its Bold file): find it by file name
            string stem = Path.GetFileNameWithoutExtension(src).Replace("-", " ").Replace("_", " ");
            foreach (string name in after) if (stem.StartsWith(name, StringComparison.OrdinalIgnoreCase)) return name;
            if (after.Count > 0) return after[after.Count - 1];
            throw new Exception("This font type is not supported. Try a TrueType (.ttf) version of the font.");
        }

        public static bool IsImported(string name) { return Imported.Contains(name); }

        public static FontFamily Family(string name)
        {
            Load();
            foreach (FontFamily f in pfc.Families) if (f.Name == name) return f;
            try { return new FontFamily(name); } catch { return FontFamily.GenericSansSerif; }
        }

        // Builds the font, falling back to the nearest style the font actually has
        public static Font Make(string name, float px, FontStyle style)
        {
            FontFamily fam = Family(name);
            FontStyle deco = style & (FontStyle.Underline | FontStyle.Strikeout);
            FontStyle b = style & (FontStyle.Bold | FontStyle.Italic);
            FontStyle[] tries = { b, b & ~FontStyle.Italic, b & ~FontStyle.Bold, FontStyle.Regular, FontStyle.Bold, FontStyle.Italic, FontStyle.Bold | FontStyle.Italic };
            foreach (FontStyle t in tries)
                if (fam.IsStyleAvailable(t)) return new Font(fam, Math.Max(1, px), t | deco, GraphicsUnit.Pixel);
            return new Font(FontFamily.GenericSansSerif, Math.Max(1, px), style, GraphicsUnit.Pixel);
        }

        public static bool HasStyle(string name, FontStyle s)
        {
            FontFamily fam = Family(name);
            return fam.IsStyleAvailable(s) || fam.IsStyleAvailable(s | FontStyle.Regular);
        }
    }

    // ---------------- searchable font list (each name shown in its own font) ----------------
    sealed class FontPopup : AnimForm
    {
        readonly LiveGlass glass;
        protected override void BeforeShow() { glass.BeforeShow(); }
        protected override void OnPaintBackground(PaintEventArgs e) { glass.Paint(e.Graphics, e.ClipRectangle); }
        public event Action<string> Picked;
        public event Action ImportClicked;
        readonly TextBox search = new TextBox();
        readonly ListBox list = new ListBox();
        readonly List<string> all = new List<string>();
        readonly List<string> imported;
        readonly Dictionary<string, Font> previews = new Dictionary<string, Font>();
        Rectangle importR;
        bool hoverImport;

        public FontPopup(string current)
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            DoubleBuffered = true;
            AutoScaleMode = AutoScaleMode.None;
            glass = new LiveGlass(this, 110);
            BackColor = Theme.Header;
            KeyPreview = true;
            ClientSize = new Size(Theme.D(320), Theme.D(440));
            SlideFrom = new Point(0, Theme.D(48));

            imported = EditorFonts.Imported;
            all.AddRange(imported);
            foreach (string f in EditorFonts.Installed) if (!all.Contains(f)) all.Add(f);

            int pad = Theme.D(12);
            search.BorderStyle = BorderStyle.None;
            search.BackColor = Sui.Well;
            search.ForeColor = Theme.Text;
            search.Font = Theme.Box(10.5f);
            search.Bounds = new Rectangle(pad + Theme.D(34), pad + Theme.D(9), ClientSize.Width - pad * 2 - Theme.D(44), Theme.D(22));
            search.TextChanged += delegate { Filter(); };
            search.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Down && list.Items.Count > 0) { list.Focus(); list.SelectedIndex = Math.Min(list.Items.Count - 1, list.SelectedIndex + 1); e.Handled = true; }
                if (e.KeyCode == Keys.Enter && list.Items.Count > 0) { Pick((string)list.Items[Math.Max(0, list.SelectedIndex)]); e.SuppressKeyPress = true; }
            };
            Controls.Add(search);

            list.BorderStyle = BorderStyle.None;
            list.BackColor = Theme.Header;
            list.ForeColor = Theme.Text;
            list.DrawMode = DrawMode.OwnerDrawFixed;
            list.ItemHeight = Theme.D(34);
            list.IntegralHeight = false;
            list.Bounds = new Rectangle(Theme.D(6), pad * 2 + Theme.D(40), ClientSize.Width - Theme.D(12), ClientSize.Height - pad * 3 - Theme.D(40) - Theme.D(46));
            list.DrawItem += DrawFont;
            list.MouseClick += delegate { if (list.SelectedIndex >= 0) Pick((string)list.Items[list.SelectedIndex]); };
            list.KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter && list.SelectedIndex >= 0) Pick((string)list.Items[list.SelectedIndex]); };
            Controls.Add(list);

            importR = new Rectangle(pad, ClientSize.Height - pad - Theme.D(38), ClientSize.Width - pad * 2, Theme.D(38));
            Filter();
            int i = list.Items.IndexOf(current);
            if (i >= 0) { list.SelectedIndex = i; list.TopIndex = Math.Max(0, i - 3); }
        }

        protected override CreateParams CreateParams
        {
            get { CreateParams cp = base.CreateParams; cp.ExStyle |= 0x80; cp.ClassStyle |= 0x20000; return cp; }
        }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Native.RoundCorners(Handle); }
        protected override void OnShown(EventArgs e) { base.OnShown(e); search.Focus(); }
        protected override void OnDeactivate(EventArgs e) { base.OnDeactivate(e); if (!Leaving) Close(); }
        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Escape) { Close(); e.Handled = true; } base.OnKeyDown(e); }

        void Filter()
        {
            string q = search.Text.Trim();
            list.BeginUpdate();
            list.Items.Clear();
            foreach (string f in all) if (q.Length == 0 || f.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) list.Items.Add(f);
            list.EndUpdate();
        }

        void Pick(string name)
        {
            Action<string> p = Picked;
            Close();
            if (p != null) p(name);
        }

        Font Preview(string name)
        {
            Font f;
            if (previews.TryGetValue(name, out f)) return f;
            try { f = EditorFonts.Make(name, Theme.D(17), FontStyle.Regular); } catch { f = Theme.Ui(11f); }
            previews[name] = f;
            return f;
        }

        void DrawFont(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0) return;
            string name = (string)list.Items[e.Index];
            bool sel = (e.State & DrawItemState.Selected) != 0;
            Graphics g = e.Graphics;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            using (SolidBrush b = new SolidBrush(sel ? Sui.SolidHi : list.BackColor)) g.FillRectangle(b, e.Bounds);
            Rectangle r = new Rectangle(e.Bounds.X + Theme.D(12), e.Bounds.Y, e.Bounds.Width - Theme.D(24), e.Bounds.Height);
            bool imp = imported.Contains(name);
            if (imp)
            {
                Size ts = Theme.TextSize("Imported", Theme.Ui(7.5f));
                Theme.Text_(g, "Imported", Theme.Ui(7.5f), Theme.Accent, new RectangleF(r.Right - ts.Width, r.Y, ts.Width, r.Height), StringAlignment.Far);
                r.Width -= ts.Width + Theme.D(6);
            }
            Theme.Text_(g, name, Preview(name), Theme.Text, r, StringAlignment.Near);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            bool h = importR.Contains(e.Location);
            if (h != hoverImport) { hoverImport = h; Invalidate(); Cursor = h ? Cursors.Hand : Cursors.Default; }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Left && importR.Contains(e.Location))
            {
                Action a = ImportClicked;
                Close();
                if (a != null) a();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Theme.Hq(g);
            int pad = Theme.D(12);
            using (Pen p = new Pen(Theme.Line)) g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
            glass.Match(list);
            Rectangle sr = new Rectangle(pad, pad, ClientSize.Width - pad * 2, Theme.D(40));
            Theme.FillRound(g, sr, Theme.D(10), glass.Match(search), Sui.LineHi);
            float s = Theme.D(18);
            using (Pen p = new Pen(Theme.Muted, 1.6f))
            {
                g.DrawEllipse(p, sr.X + Theme.D(14), sr.Y + Theme.D(11), Theme.D(12), Theme.D(12));
                g.DrawLine(p, sr.X + Theme.D(24), sr.Y + Theme.D(21), sr.X + Theme.D(29), sr.Y + Theme.D(26));
            }
            Theme.FillRound(g, importR, Theme.D(9), hoverImport ? Theme.AccentHover : Theme.AccentFill, Color.Empty);
            float ic = Theme.D(18);
            string label = "Import font…";
            Size ts = Theme.TextSize(label, Theme.UiSemi(10f));
            float x = importR.X + (importR.Width - ic - Theme.D(8) - ts.Width) / 2f;
            Theme.Icon(g, "folder", new RectangleF(x, importR.Y + (importR.Height - ic) / 2f, ic, ic), Color.White, 1.8f);
            Theme.Text_(g, label, Theme.UiSemi(10f), Color.White, new RectangleF(x + ic + Theme.D(8), importR.Y, ts.Width + Theme.D(4), importR.Height), StringAlignment.Near);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            base.OnFormClosed(e);
            foreach (Font f in previews.Values) if (f != Theme.Ui(11f)) f.Dispose();
        }
    }

    // ---------------- hex colour picker (saturation / brightness square, hue bar, #hex) ----------------
    sealed class ColorPopup : AnimForm
    {
        readonly LiveGlass glass;
        protected override void BeforeShow() { glass.BeforeShow(); }
        protected override void OnPaintBackground(PaintEventArgs e) { glass.Paint(e.Graphics, e.ClipRectangle); }
        public event Action<Color> Changed;     // live, while dragging or typing
        public event Action<Color> Done;        // OK
        readonly Color original;
        double hue, sat, val;
        readonly TextBox hex = new TextBox();
        Rectangle svR, hueR, prevR, okR, cancelR;
        Bitmap svBmp, hueBmp;
        double svHue = -1;
        string drag, hoverBtn;
        bool settingHex, finished;

        public ColorPopup(Color start)
        {
            original = start;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            DoubleBuffered = true;
            AutoScaleMode = AutoScaleMode.None;
            glass = new LiveGlass(this, 110);
            BackColor = Theme.Header;
            KeyPreview = true;
            ClientSize = new Size(Theme.D(300), Theme.D(330));
            SlideFrom = new Point(0, Theme.D(48));
            ToHsv(start, out hue, out sat, out val);

            int pad = Theme.D(16), w = ClientSize.Width - pad * 2;
            svR = new Rectangle(pad, pad, w, Theme.D(170));
            hueR = new Rectangle(pad, svR.Bottom + Theme.D(14), w, Theme.D(16));
            prevR = new Rectangle(pad, hueR.Bottom + Theme.D(16), Theme.D(44), Theme.D(36));
            hex.BorderStyle = BorderStyle.None;
            hex.BackColor = Sui.Well;
            hex.ForeColor = Theme.Text;
            hex.Font = Theme.BoxMono;
            hex.MaxLength = 9;
            hex.CharacterCasing = CharacterCasing.Upper;
            hex.Bounds = new Rectangle(prevR.Right + Theme.D(22), prevR.Y + Theme.D(8), w - prevR.Width - Theme.D(36), Theme.D(22));
            hex.TextChanged += delegate { if (!settingHex) FromHex(); };
            hex.KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Finish(true); } };
            Controls.Add(hex);
            int bw = (w - Theme.D(10)) / 2, by = ClientSize.Height - pad - Theme.D(36);
            cancelR = new Rectangle(pad, by, bw, Theme.D(36));
            okR = new Rectangle(pad + bw + Theme.D(10), by, bw, Theme.D(36));
            UpdateHex();
        }

        protected override CreateParams CreateParams
        {
            get { CreateParams cp = base.CreateParams; cp.ExStyle |= 0x80; cp.ClassStyle |= 0x20000; return cp; }
        }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Native.RoundCorners(Handle); }
        protected override void OnDeactivate(EventArgs e) { base.OnDeactivate(e); if (!finished && !Leaving) Finish(true); }
        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Escape) { Finish(false); e.Handled = true; } base.OnKeyDown(e); }

        public Color Value { get { return FromHsv(hue, sat, val); } }

        void Finish(bool ok)
        {
            if (finished) return;
            finished = true;
            if (ok) { if (Done != null) Done(Value); }
            else if (Changed != null) Changed(original);
            Close();
        }

        void Emit() { if (Changed != null) Changed(Value); }

        void UpdateHex()
        {
            Color c = Value;
            settingHex = true;
            hex.Text = string.Format("#{0:X2}{1:X2}{2:X2}", c.R, c.G, c.B);
            settingHex = false;
        }

        void FromHex()
        {
            Color c;
            if (!TryHex(hex.Text, out c)) return;
            ToHsv(c, out hue, out sat, out val);
            Invalidate();
            Emit();
        }

        public static bool TryHex(string text, out Color c)
        {
            c = Color.Empty;
            string t = (text ?? "").Trim().TrimStart('#');
            if (t.Length == 3) t = new string(new[] { t[0], t[0], t[1], t[1], t[2], t[2] });
            if (t.Length != 6) return false;
            int v;
            if (!int.TryParse(t, System.Globalization.NumberStyles.HexNumber, null, out v)) return false;
            c = Color.FromArgb(255, (v >> 16) & 255, (v >> 8) & 255, v & 255);
            return true;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            if (svR.Contains(e.Location)) { drag = "sv"; Track(e.Location); }
            else if (Rectangle.Inflate(hueR, 0, Theme.D(6)).Contains(e.Location)) { drag = "hue"; Track(e.Location); }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (drag != null) { Track(e.Location); return; }
            string h = okR.Contains(e.Location) ? "ok" : cancelR.Contains(e.Location) ? "cancel" : null;
            if (h != hoverBtn) { hoverBtn = h; Invalidate(); }
            Cursor = h != null ? Cursors.Hand : svR.Contains(e.Location) || hueR.Contains(e.Location) ? Cursors.Cross : Cursors.Default;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (drag != null) { drag = null; return; }
            if (okR.Contains(e.Location)) Finish(true);
            else if (cancelR.Contains(e.Location)) Finish(false);
        }

        void Track(Point p)
        {
            if (drag == "sv")
            {
                sat = Math.Max(0, Math.Min(1, (p.X - svR.X) / (double)(svR.Width - 1)));
                val = 1 - Math.Max(0, Math.Min(1, (p.Y - svR.Y) / (double)(svR.Height - 1)));
            }
            else hue = Math.Max(0, Math.Min(359.9, (p.X - hueR.X) / (double)(hueR.Width - 1) * 360));
            UpdateHex();
            Invalidate();
            Emit();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            using (Pen p = new Pen(Theme.Line)) g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
            if (svBmp == null || svHue != hue) { if (svBmp != null) svBmp.Dispose(); svBmp = MakeSv(svR.Size, hue); svHue = hue; }
            if (hueBmp == null) hueBmp = MakeHue(hueR.Size);
            g.DrawImageUnscaled(svBmp, svR.Location);
            Theme.Hq(g);
            using (GraphicsPath hp = Theme.Round(hueR, hueR.Height / 2f))
            {
                GraphicsState st = g.Save();
                g.SetClip(hp);
                g.DrawImageUnscaled(hueBmp, hueR.Location);
                g.Restore(st);
            }
            // markers
            float sx = svR.X + (float)sat * (svR.Width - 1), sy = svR.Y + (float)(1 - val) * (svR.Height - 1), r = Theme.D(7);
            using (Pen p = new Pen(Color.White, 2)) g.DrawEllipse(p, sx - r, sy - r, r * 2, r * 2);
            using (Pen p = new Pen(Color.FromArgb(120, 0, 0, 0), 1)) g.DrawEllipse(p, sx - r - 1.5f, sy - r - 1.5f, r * 2 + 3, r * 2 + 3);
            float hx = hueR.X + (float)(hue / 360) * (hueR.Width - 1), hr = hueR.Height / 2f + Theme.D(3);
            using (SolidBrush b = new SolidBrush(FromHsv(hue, 1, 1))) g.FillEllipse(b, hx - hr, hueR.Y + hueR.Height / 2f - hr, hr * 2, hr * 2);
            using (Pen p = new Pen(Color.White, 2.5f)) g.DrawEllipse(p, hx - hr, hueR.Y + hueR.Height / 2f - hr, hr * 2, hr * 2);
            // preview + hex field
            Theme.FillRound(g, prevR, Theme.D(8), Value, Color.FromArgb(80, 255, 255, 255));
            Rectangle hf = Rectangle.Inflate(hex.Bounds, Theme.D(10), Theme.D(7));
            Theme.FillRound(g, hf, Theme.D(8), glass.Match(hex), Sui.LineHi);
            // buttons
            Theme.FillRound(g, cancelR, Theme.D(9), hoverBtn == "cancel" ? Theme.CircleHover : Theme.Circle, Color.Empty);
            Theme.Text_(g, "Cancel", Theme.Ui(10f), Theme.Text, cancelR, StringAlignment.Center);
            Theme.FillRound(g, okR, Theme.D(9), hoverBtn == "ok" ? Theme.AccentHover : Theme.AccentFill, Color.Empty);
            Theme.Text_(g, "OK", Theme.UiSemi(10f), Color.White, okR, StringAlignment.Center);
        }

        static Bitmap MakeSv(Size sz, double h)
        {
            Bitmap b = new Bitmap(sz.Width, sz.Height, PixelFormat.Format32bppRgb);
            BitmapData d = b.LockBits(new Rectangle(Point.Empty, sz), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
            int[] row = new int[sz.Width];
            for (int y = 0; y < sz.Height; y++)
            {
                double v = 1 - y / (double)(sz.Height - 1);
                for (int x = 0; x < sz.Width; x++) row[x] = FromHsv(h, x / (double)(sz.Width - 1), v).ToArgb();
                Marshal.Copy(row, 0, d.Scan0 + y * d.Stride, sz.Width);
            }
            b.UnlockBits(d);
            return b;
        }

        static Bitmap MakeHue(Size sz)
        {
            Bitmap b = new Bitmap(sz.Width, sz.Height);
            using (Graphics g = Graphics.FromImage(b))
                for (int x = 0; x < sz.Width; x++)
                    using (Pen p = new Pen(FromHsv(x / (double)(sz.Width - 1) * 360, 1, 1))) g.DrawLine(p, x, 0, x, sz.Height);
            return b;
        }

        public static void ToHsv(Color c, out double h, out double s, out double v)
        {
            double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
            double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), d = max - min;
            h = 0;
            if (d > 0)
            {
                if (max == r) h = 60 * (((g - b) / d) % 6);
                else if (max == g) h = 60 * ((b - r) / d + 2);
                else h = 60 * ((r - g) / d + 4);
            }
            if (h < 0) h += 360;
            s = max == 0 ? 0 : d / max;
            v = max;
        }

        public static Color FromHsv(double h, double s, double v)
        {
            double c = v * s, x = c * (1 - Math.Abs((h / 60) % 2 - 1)), m = v - c;
            double r = 0, g = 0, b = 0;
            if (h < 60) { r = c; g = x; } else if (h < 120) { r = x; g = c; } else if (h < 180) { g = c; b = x; }
            else if (h < 240) { g = x; b = c; } else if (h < 300) { r = x; b = c; } else { r = c; b = x; }
            return Color.FromArgb(255, (int)Math.Round((r + m) * 255), (int)Math.Round((g + m) * 255), (int)Math.Round((b + m) * 255));
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            base.OnFormClosed(e);
            if (svBmp != null) svBmp.Dispose();
            if (hueBmp != null) hueBmp.Dispose();
        }
    }
}

namespace Sozin
{
    // ---------------- arrow style dropdown: 20 styles in four labelled rows ----------------
    sealed class ArrowPopup : AnimForm
    {
        readonly LiveGlass glass;
        protected override void BeforeShow() { glass.BeforeShow(); }
        protected override void OnPaintBackground(PaintEventArgs e) { glass.Paint(e.Graphics, e.ClipRectangle); }
        public event Action<string> Picked;
        readonly string current;
        readonly Color ink;
        readonly System.Collections.Generic.List<KeyValuePair<string, Rectangle>> tiles = new System.Collections.Generic.List<KeyValuePair<string, Rectangle>>();
        string hover;
        static readonly int LabelW = 108, TileW = 88, TileH = 58, Gap = 6, Pad = 12, FootH = 30;

        public ArrowPopup(string current, Color ink)
        {
            this.current = current;
            this.ink = ink.GetBrightness() < 0.25f ? Color.White : ink;   // keep dark colours visible on the dark popup
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            DoubleBuffered = true;
            AutoScaleMode = AutoScaleMode.None;
            glass = new LiveGlass(this, 110);
            BackColor = Theme.Header;
            KeyPreview = true;
            SlideFrom = new Point(0, Theme.D(48));
            int cols = 5, rows = ArrowArt.Groups.Length;
            ClientSize = new Size(Theme.D(Pad * 2 + LabelW + cols * TileW + (cols - 1) * Gap), Theme.D(Pad * 2 + rows * TileH + (rows - 1) * Gap + FootH));
            for (int r = 0; r < rows; r++)
            {
                int c = 0;
                foreach (ArrowArt.Style s in ArrowArt.All)
                {
                    if (s.Group != ArrowArt.Groups[r]) continue;
                    tiles.Add(new KeyValuePair<string, Rectangle>(s.Id, new Rectangle(
                        Theme.D(Pad + LabelW + c * (TileW + Gap)), Theme.D(Pad + r * (TileH + Gap)), Theme.D(TileW), Theme.D(TileH))));
                    c++;
                }
            }
        }

        protected override CreateParams CreateParams
        {
            get { CreateParams cp = base.CreateParams; cp.ExStyle |= 0x80; cp.ClassStyle |= 0x20000; return cp; }
        }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Native.RoundCorners(Handle); }
        protected override void OnDeactivate(EventArgs e) { base.OnDeactivate(e); if (!Leaving) Close(); }
        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Escape) { Close(); e.Handled = true; } base.OnKeyDown(e); }

        string At(Point p) { foreach (KeyValuePair<string, Rectangle> t in tiles) if (t.Value.Contains(p)) return t.Key; return null; }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            string h = At(e.Location);
            if (h != hover) { hover = h; Invalidate(); Cursor = h != null ? Cursors.Hand : Cursors.Default; }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            string id = At(e.Location);
            if (e.Button != MouseButtons.Left || id == null) return;
            Action<string> p = Picked;
            Close();
            if (p != null) p(id);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Theme.Hq(g);
            using (Pen p = new Pen(Theme.Line)) g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
            for (int r = 0; r < ArrowArt.Groups.Length; r++)
                Theme.Text_(g, ArrowArt.Groups[r], Theme.Ui(9f), Theme.Muted,
                    new RectangleF(Theme.D(Pad + 4), Theme.D(Pad + r * (TileH + Gap)), Theme.D(LabelW - 8), Theme.D(TileH)), StringAlignment.Near);
            foreach (KeyValuePair<string, Rectangle> t in tiles)
            {
                bool sel = t.Key == current, hov = t.Key == hover;
                Theme.FillRound(g, t.Value, Theme.D(8), sel ? Sui.AccentSoft : hov ? Theme.CircleHover : Theme.Circle, sel ? Theme.Accent : Color.Empty);
                Preview(g, t.Key, t.Value, sel ? Theme.Accent : ink);
            }
            string name = ArrowArt.Get(hover ?? current).Name;
            Theme.Text_(g, (hover != null ? "" : "Selected: ") + name, Theme.Ui(9.5f), Theme.Text,
                new RectangleF(Theme.D(Pad + 4), ClientSize.Height - Theme.D(Pad + FootH), ClientSize.Width - Theme.D(Pad * 2), Theme.D(FootH)), StringAlignment.Near);
        }

        public static void Preview(Graphics g, string id, RectangleF r, Color c)
        {
            float px = r.Width * 0.16f, py = r.Height * 0.2f;
            PointF a = new PointF(r.X + px, r.Bottom - py - r.Height * 0.12f), b = new PointF(r.Right - px, r.Y + py + r.Height * 0.12f);
            if (id == "elbow") { a = new PointF(r.X + px, r.Y + py + 2); b = new PointF(r.Right - px, r.Bottom - py); }
            if (id == "loop" || id == "coil" || id == "wavy" || id == "wavydot" || id == "zigzag" || id == "curve" || id == "curve2" || id == "curvedash" || id == "scurve")
            { a = new PointF(r.X + px, r.Y + r.Height * 0.62f); b = new PointF(r.Right - px, r.Y + r.Height * 0.5f); }
            if (id == "curve" || id == "curvedash") { a.Y += r.Height * 0.12f; b.Y += r.Height * 0.12f; }
            if (id == "curve2") { a.Y -= r.Height * 0.12f; b.Y -= r.Height * 0.12f; }
            if (id == "loop") { a.Y += r.Height * 0.1f; b.Y += r.Height * 0.1f; }
            if (id == "coil") { a.Y += r.Height * 0.12f; b.Y += r.Height * 0.12f; }
            GraphicsState st = g.Save();
            g.SetClip(r);
            ArrowArt.Draw(g, id, a, b, c, Theme.D(2) * 1.1f);
            g.Restore(st);
        }
    }
}
