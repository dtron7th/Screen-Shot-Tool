// Sozin - X · Snippet Tool — pop-ups: replace prompt, color result, extracted text, toast, recording bar
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Sozin
{
    // ---------------- "Replace the Windows screen capture tool?" ----------------
    sealed class ReplacePrompt : WidgetForm
    {
        public ReplacePrompt()
        {
            Title = Theme.AppName;
            TitleIcon = "logo";
            ClientSize = new Size(Theme.D(470), HeaderH + Theme.D(268));
            RebuildHits();
        }

        protected override void LayoutBody()
        {
            int bw = Theme.D(120), bh = Theme.D(38), y = ClientSize.Height - Theme.D(20) - bh;
            Hits.Add(new Hit("replace", new Rectangle(ClientSize.Width - Theme.D(20) - bw, y, bw, bh), "Use Print Screen for Sozin Snippet Tool"));
            Hits.Add(new Hit("later", new Rectangle(ClientSize.Width - Theme.D(30) - bw * 2, y, bw, bh), "Keep the Windows tool for now"));
        }

        protected override void OnHit(string id)
        {
            if (id == "replace") { DialogResult = DialogResult.Yes; Close(); }
            else if (id == "later" || id == "close") { DialogResult = DialogResult.No; Close(); }
        }

        protected override void PaintBody(Graphics g)
        {
            int pad = Theme.D(24), y = HeaderH + Theme.D(22);
            float ks = Theme.D(44);
            Theme.FillRound(g, new RectangleF(pad, y, Theme.D(64), Theme.D(64)), Theme.D(12), Theme.Circle, Color.Empty);
            Theme.Icon(g, "keyboard", new RectangleF(pad + Theme.D(10), y + Theme.D(10), ks, ks), Theme.Text, 1.4f);
            using (SolidBrush o = new SolidBrush(Theme.Accent)) g.FillEllipse(o, pad + Theme.D(50), y + Theme.D(48), Theme.D(12), Theme.D(12));
            int tx = pad + Theme.D(84), tw = ClientSize.Width - tx - pad;
            using (SolidBrush b = new SolidBrush(Theme.Text))
                g.DrawString("Replace the Windows screen capture tool?", Theme.UiSemi(13f), b, new RectangleF(tx, y - Theme.D(2), tw, Theme.D(60)));
            using (SolidBrush b = new SolidBrush(Theme.Muted))
                g.DrawString("Pressing the Print Screen key will open Sozin Snippet Tool instead of the built-in Windows Snipping Tool.\r\n\r\n"
                    + "The app starts with Windows and waits in the system tray. You can switch back any time from the ⚙ settings menu.",
                    Theme.Ui(9.5f), b, new RectangleF(tx, y + Theme.D(54), tw, Theme.D(120)));
            PaintButton(g, Find("later"), null, "Not now", false);
            PaintButton(g, Find("replace"), "check", "Replace", true);
        }
    }

    // ---------------- Generic yes / no question in the widget style ----------------
    sealed class ConfirmBox : WidgetForm
    {
        readonly string head, body, yes, no;
        public ConfirmBox(string head, string body, string yes, string no)
        {
            this.head = head; this.body = body; this.yes = yes; this.no = no;
            Title = Theme.AppName;
            TitleIcon = "logo";
            ClientSize = new Size(Theme.D(400), HeaderH + Theme.D(150));
            RebuildHits();
        }
        protected override void LayoutBody()
        {
            int bw = Theme.D(124), bh = Theme.D(38), y = ClientSize.Height - Theme.D(18) - bh;
            Hits.Add(new Hit("yes", new Rectangle(ClientSize.Width - Theme.D(18) - bw, y, bw, bh), ""));
            Hits.Add(new Hit("no", new Rectangle(ClientSize.Width - Theme.D(28) - bw * 2, y, bw, bh), ""));
        }
        protected override void OnHit(string id)
        {
            DialogResult = id == "yes" ? DialogResult.Yes : DialogResult.No;
            Close();
        }
        protected override void PaintBody(Graphics g)
        {
            int pad = Theme.D(22), y = HeaderH + Theme.D(16), w = ClientSize.Width - pad * 2;
            using (SolidBrush b = new SolidBrush(Theme.Text)) g.DrawString(head, Theme.UiSemi(12.5f), b, new RectangleF(pad, y, w, Theme.D(30)));
            using (SolidBrush b = new SolidBrush(Theme.Muted)) g.DrawString(body, Theme.Ui(9.5f), b, new RectangleF(pad, y + Theme.D(32), w, Theme.D(44)));
            PaintButton(g, Find("no"), null, no, false);
            PaintButton(g, Find("yes"), null, yes, true);
        }
    }

    // ---------------- Color picker result ----------------
    sealed class ColorWindow : WidgetForm
    {
        readonly App app;
        Color color;
        readonly List<Color> recent = new List<Color>();
        string copied;
        readonly Timer copiedTimer = new Timer();

        public ColorWindow(App app)
        {
            this.app = app;
            Title = "Color picker";
            TitleIcon = "picker";
            ShowPin = false;
            ClientSize = new Size(Theme.D(360), HeaderH + Theme.D(236));
            copiedTimer.Interval = 1300;
            copiedTimer.Tick += delegate { copiedTimer.Stop(); copied = null; Invalidate(); };
            foreach (string s in Store.Get("RecentColors", "").Split(','))
            {
                try { if (s.Length == 6) recent.Add(Color.FromArgb(255, Convert.ToInt32(s.Substring(0, 2), 16), Convert.ToInt32(s.Substring(2, 2), 16), Convert.ToInt32(s.Substring(4, 2), 16))); } catch { }
            }
            RebuildHits();
        }

        public void SetColor(Color c, bool remember)
        {
            color = c;
            if (remember)
            {
                recent.Remove(c);
                recent.Insert(0, c);
                while (recent.Count > 10) recent.RemoveAt(recent.Count - 1);
                List<string> s = new List<string>();
                foreach (Color r in recent) s.Add(string.Format("{0:X2}{1:X2}{2:X2}", r.R, r.G, r.B));
                Store.Set("RecentColors", string.Join(",", s.ToArray()));
            }
            Copy("hex");
            RebuildHits();
            Invalidate();
        }

        string Hex { get { return string.Format("#{0:X2}{1:X2}{2:X2}", color.R, color.G, color.B); } }
        string Rgb { get { return "rgb(" + color.R + ", " + color.G + ", " + color.B + ")"; } }
        string Hsl
        {
            get
            {
                return "hsl(" + Math.Round(color.GetHue()) + ", " + Math.Round(color.GetSaturation() * 100) + "%, " + Math.Round(color.GetBrightness() * 100) + "%)";
            }
        }

        void Copy(string what)
        {
            string v = what == "hex" ? Hex : what == "rgb" ? Rgb : Hsl;
            try { Clipboard.SetText(v); } catch { }
            copied = what;
            copiedTimer.Stop(); copiedTimer.Start();
            Invalidate();
        }

        int rowX, rowY0, rowH;
        protected override void LayoutBody()
        {
            int pad = Theme.D(18);
            rowX = pad + Theme.D(96) + Theme.D(14);
            rowY0 = HeaderH + Theme.D(16);
            rowH = Theme.D(32);
            int cs = Theme.D(30);
            string[] ids = { "hex", "rgb", "hsl" };
            for (int i = 0; i < 3; i++)
                Hits.Add(new Hit(ids[i], new Rectangle(ClientSize.Width - pad - cs, rowY0 + i * rowH + (rowH - cs) / 2, cs, cs), "Copy"));
            int sy = rowY0 + Theme.D(96) + Theme.D(30), ss = Theme.D(24);
            for (int i = 0; i < recent.Count; i++)
                Hits.Add(new Hit("recent" + i, new Rectangle(pad + i * (ss + Theme.D(7)), sy, ss, ss), string.Format("#{0:X2}{1:X2}{2:X2}", recent[i].R, recent[i].G, recent[i].B)));
            int bh = Theme.D(38);
            Hits.Add(new Hit("again", new Rectangle(pad, ClientSize.Height - pad - bh, ClientSize.Width - pad * 2, bh), "Pick another color from the screen"));
        }

        protected override void OnHit(string id)
        {
            if (id == "hex" || id == "rgb" || id == "hsl") { Copy(id); return; }
            if (id.StartsWith("recent")) { int i = int.Parse(id.Substring(6)); if (i < recent.Count) SetColor(recent[i], false); return; }
            if (id == "again") { HideNow(); app.Snip("color"); return; }
            base.OnHit(id);
        }

        protected override void PaintBody(Graphics g)
        {
            int pad = Theme.D(18);
            RectangleF sw = new RectangleF(pad, rowY0, Theme.D(96), Theme.D(96));
            Theme.FillRound(g, sw, Theme.D(10), color, Color.FromArgb(70, 255, 255, 255));
            string[] ids = { "hex", "rgb", "hsl" }, names = { "HEX", "RGB", "HSL" }, vals = { Hex, Rgb, Hsl };
            for (int i = 0; i < 3; i++)
            {
                int y = rowY0 + i * rowH;
                Theme.Text_(g, names[i], Theme.Ui(8.5f), Theme.Faint, new RectangleF(rowX, y, Theme.D(40), rowH), StringAlignment.Near);
                Theme.Text_(g, vals[i], i == 0 ? Theme.UiSemi(11f) : Theme.Ui(10f), Theme.Text, new RectangleF(rowX + Theme.D(38), y, Theme.D(150), rowH), StringAlignment.Near);
                Hit h = Find(ids[i]);
                if (IsHover(ids[i])) Theme.FillRound(g, h.R, Theme.D(4), Theme.Hover, Color.Empty);
                float s = Theme.D(16);
                bool done = copied == ids[i];
                Theme.Icon(g, done ? "check" : "copy", new RectangleF(h.R.X + (h.R.Width - s) / 2f, h.R.Y + (h.R.Height - s) / 2f, s, s), done ? Theme.Accent : Theme.Muted, done ? 2f : 1.6f);
            }
            int sy = rowY0 + Theme.D(96) + Theme.D(10);
            Theme.Text_(g, recent.Count > 0 ? "Recent" : "", Theme.Ui(8.5f), Theme.Faint, new RectangleF(pad, sy, Theme.D(120), Theme.D(16)), StringAlignment.Near);
            for (int i = 0; i < recent.Count; i++)
            {
                Hit h = Find("recent" + i);
                if (h == null) continue;
                Theme.FillRound(g, h.R, Theme.D(5), recent[i], IsHover(h.Id) ? Color.White : Color.FromArgb(60, 255, 255, 255));
            }
            PaintButton(g, Find("again"), "picker", "Pick another color", false);
            if (copied != null)
                Theme.Text_(g, "Copied", Theme.Ui(8.5f), Theme.Accent, new RectangleF(rowX + Theme.D(38), rowY0 + Theme.D(96) - Theme.D(2), Theme.D(150), Theme.D(16)), StringAlignment.Near);
        }
    }

    // ---------------- Text extractor result ----------------
    sealed class TextWindow : WidgetForm
    {
        readonly App app;
        readonly SpellBox box = new SpellBox();   // spell-checked
        string status = "";
        bool justCopied;

        public TextWindow(App app)
        {
            this.app = app;
            Title = "Text extractor";
            TitleIcon = "textscan";
            ClientSize = new Size(Theme.D(500), HeaderH + Theme.D(330));
            box.Multiline = true;
            box.ScrollBars = RichTextBoxScrollBars.Vertical;
            box.BorderStyle = BorderStyle.None;
            box.BackColor = Theme.Header;
            box.ForeColor = Theme.Text;
            box.Font = Theme.Ui(10.5f);
            box.WordWrap = true;
            box.TextChanged += delegate { if (justCopied) { justCopied = false; status = "Edited — press Copy to copy your changes"; Invalidate(); } };
            Controls.Add(box);
            RebuildHits();
        }

        protected override void LayoutBody()
        {
            int pad = Theme.D(18), bh = Theme.D(36), bw = Theme.D(110);
            box.Bounds = new Rectangle(pad + Theme.D(10), HeaderH + pad + Theme.D(8), ClientSize.Width - pad * 2 - Theme.D(20), ClientSize.Height - HeaderH - pad * 2 - bh - Theme.D(30));
            int y = ClientSize.Height - pad - bh;
            Hits.Add(new Hit("copy", new Rectangle(ClientSize.Width - pad - bw, y, bw, bh), "Copy the text"));
            Hits.Add(new Hit("again", new Rectangle(ClientSize.Width - pad - bw * 2 - Theme.D(10), y, bw, bh), "Extract text from another area"));
        }

        public void SetBusy()
        {
            box.Text = "";
            box.ReadOnly = true;
            status = "Reading text…";
            Invalidate();
        }

        public void SetText(string text, string error)
        {
            box.ReadOnly = false;
            if (error != null) { box.Text = ""; status = "Could not read text: " + error; Invalidate(); return; }
            box.Text = text.Replace("\r\n", "\n").Replace("\n", "\r\n");
            box.SelectionStart = 0; box.SelectionLength = 0;
            if (text.Length == 0) status = "No text was found in that area.";
            else
            {
                try { Clipboard.SetText(box.Text); } catch { }
                int lines = box.Lines.Length;
                status = "Copied to clipboard  ·  " + lines + (lines == 1 ? " line" : " lines");
                justCopied = true;
            }
            Invalidate();
        }

        protected override void OnHit(string id)
        {
            if (id == "copy")
            {
                if (box.Text.Length > 0)
                {
                    string t = box.SelectionLength > 0 ? box.SelectedText : box.Text;
                    try { Clipboard.SetText(t); } catch { }
                    status = box.SelectionLength > 0 ? "Selection copied to clipboard" : "Copied to clipboard";
                    justCopied = true;
                    Invalidate();
                }
                return;
            }
            if (id == "again") { HideNow(); app.Snip("text"); return; }
            base.OnHit(id);
        }

        protected override void PaintBody(Graphics g)
        {
            int pad = Theme.D(18);
            Rectangle area = Rectangle.Inflate(box.Bounds, Theme.D(10), Theme.D(8));
            Theme.FillRound(g, area, Theme.D(8), Theme.Header, Theme.Line);
            Hit copy = Find("copy");
            Theme.Text_(g, status, Theme.Ui(9f), status.StartsWith("Could not") ? Color.FromArgb(255, 120, 120) : Theme.Muted,
                new RectangleF(pad, copy.R.Y, Find("again").R.X - pad - Theme.D(8), copy.R.Height), StringAlignment.Near);
            PaintButton(g, Find("again"), "textscan", "Again", false);
            PaintButton(g, copy, "copy", "Copy", true);
        }
    }

    // ---------------- Toast (bottom-right notification with a thumbnail) ----------------
    sealed class Toast : AnimForm
    {
        Image thumb;
        string title = "", sub = "";
        string icon = "camera";
        Action click, edit;
        readonly Timer life = new Timer();
        bool hover;
        Rectangle editR, closeR;
        string hoverBtn;

        public Toast()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            DoubleBuffered = true;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Theme.Header;
            Cursor = Cursors.Hand;
            SlideFrom = new Point(Theme.D(150), 0);   // slides in from the right edge
            life.Tick += delegate { if (!hover) { life.Stop(); Hide(); } };
        }

        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get { CreateParams cp = base.CreateParams; cp.ExStyle |= 0x80 | 0x8 | 0x08000000; cp.ClassStyle |= 0x20000; return cp; }   // tool, topmost, no-activate, shadow
        }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Native.RoundCorners(Handle); Native.ExcludeFromCapture(Handle); }

        public void Pop(string title, string sub, Image thumb, string icon, Action click, int ms)
        {
            PopAsk(title, sub, thumb, icon, click, null, ms);
        }

        // With an edit action the toast shows "Edit" and "Close" buttons (Android-style screenshot preview)
        public void PopAsk(string title, string sub, Image thumb, string icon, Action click, Action edit, int ms)
        {
            if (this.thumb != null && this.thumb != thumb) { this.thumb.Dispose(); }
            this.title = title; this.sub = sub; this.thumb = thumb; this.icon = icon; this.click = click; this.edit = edit;
            hoverBtn = null;
            int w = Theme.D(380), h = edit != null ? Theme.D(118) : thumb != null ? Theme.D(96) : Theme.D(68);
            int bw = Theme.D(86), bh = Theme.D(32), by = h - Theme.D(14) - bh;
            editR = edit != null ? new Rectangle(w - Theme.D(14) - bw, by, bw, bh) : Rectangle.Empty;
            closeR = edit != null ? new Rectangle(w - Theme.D(22) - bw * 2, by, bw, bh) : Rectangle.Empty;
            FinishAnim();
            Rectangle wa = Screen.FromPoint(Cursor.Position).WorkingArea;
            Bounds = new Rectangle(wa.Right - w - Theme.D(16), wa.Bottom - h - Theme.D(16), w, h);
            life.Stop();
            if (ms > 0) { life.Interval = ms; life.Start(); }
            EnsureShown();
            Invalidate();
        }

        public static Image MakeThumb(Image src, int maxW, int maxH)
        {
            double s = Math.Min(maxW / (double)src.Width, maxH / (double)src.Height);
            s = Math.Min(1, s);
            int w = Math.Max(1, (int)(src.Width * s)), h = Math.Max(1, (int)(src.Height * s));
            Bitmap b = new Bitmap(w, h);
            using (Graphics g = Graphics.FromImage(b)) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.DrawImage(src, 0, 0, w, h); }
            return b;
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; hoverBtn = null; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            string hb = editR.Contains(e.Location) ? "edit" : closeR.Contains(e.Location) ? "close" : null;
            if (hb != hoverBtn) { hoverBtn = hb; Invalidate(); }
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            Hide();
            if (e.Button != MouseButtons.Left) return;
            if (editR.Contains(e.Location)) { if (edit != null) edit(); return; }
            if (closeR.Contains(e.Location)) return;
            if (click != null) click();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Theme.Hq(g);
            if (hover) using (SolidBrush b = new SolidBrush(Color.FromArgb(38, 38, 38))) g.FillRectangle(b, ClientRectangle);
            using (Pen p = new Pen(Theme.Line)) g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
            int pad = Theme.D(14), x = pad;
            if (thumb != null)
            {
                Rectangle box = new Rectangle(pad, pad, Theme.D(120), Height - pad * 2);
                if (edit != null) box = new Rectangle(pad, pad, Theme.D(112), Height - pad * 2);
                using (SolidBrush b = new SolidBrush(Color.Black)) g.FillRectangle(b, box);
                int tw = thumb.Width, th = thumb.Height;
                double s = Math.Min(box.Width / (double)tw, box.Height / (double)th);
                int dw = (int)(tw * s), dh = (int)(th * s);
                g.DrawImage(thumb, box.X + (box.Width - dw) / 2, box.Y + (box.Height - dh) / 2, dw, dh);
                using (Pen p = new Pen(Theme.Line)) g.DrawRectangle(p, box);
                x = box.Right + Theme.D(14);
            }
            else
            {
                float s = Theme.D(26);
                Theme.Icon(g, icon, new RectangleF(pad + Theme.D(2), (Height - s) / 2f, s, s), Theme.Accent, 1.6f);
                x = pad + Theme.D(42);
            }
            float mid = edit != null ? Theme.D(40) : Height / 2f;
            if (edit != null)
            {
                Color ef = hoverBtn == "edit" ? Color.FromArgb(255, 170, 40) : Theme.Accent;
                Theme.FillRound(g, editR, editR.Height / 2f, ef, Color.Empty);
                float es = Theme.D(16);
                Theme.Icon(g, "pen", new RectangleF(editR.X + Theme.D(16), editR.Y + (editR.Height - es) / 2f, es, es), Color.Black, 1.8f);
                Theme.Text_(g, "Edit", Theme.UiSemi(10f), Color.Black, new RectangleF(editR.X + Theme.D(36), editR.Y, editR.Width - Theme.D(40), editR.Height), StringAlignment.Near);
                Theme.FillRound(g, closeR, closeR.Height / 2f, hoverBtn == "close" ? Theme.CircleHover : Theme.Circle, Color.Empty);
                Theme.Text_(g, "Close", Theme.Ui(10f), Theme.Text, closeR, StringAlignment.Center);
            }
            Theme.Text_(g, title, Theme.UiSemi(10.5f), Theme.Text, new RectangleF(x, mid - Theme.D(22), Width - x - pad, Theme.D(22)), StringAlignment.Near);
            Theme.Text_(g, sub, Theme.Ui(9f), Theme.Muted, new RectangleF(x, mid + Theme.D(1), Width - x - pad, Theme.D(20)), StringAlignment.Near);
        }
    }

    // ---------------- Recording bar (shows while recording; not captured in the video) ----------------
    sealed class RecordBar : AnimForm
    {
        readonly App app;
        readonly Timer tick = new Timer();
        bool blink, hoverStop;
        Rectangle stopR;

        public RecordBar(App app)
        {
            this.app = app;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            DoubleBuffered = true;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Theme.Header;
            ClientSize = new Size(Theme.D(210), Theme.D(44));
            SlideFrom = new Point(0, -Theme.D(64));
            stopR = new Rectangle(ClientSize.Width - Theme.D(40), Theme.D(6), Theme.D(32), Theme.D(32));
            tick.Interval = 500;
            tick.Tick += delegate { if (!app.Recording) { End(); app.RefreshPanel(); return; } blink = !blink; Invalidate(); app.RefreshPanel(); };
        }

        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get { CreateParams cp = base.CreateParams; cp.ExStyle |= 0x80 | 0x8 | 0x08000000; cp.ClassStyle |= 0x20000; return cp; }
        }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Native.RoundCorners(Handle); Native.ExcludeFromCapture(Handle); }

        public void Begin()
        {
            FinishAnim();
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            int top = Store.GetBool("ThinBar", false) ? Theme.D(58) : Theme.D(10);   // stay clear of the thin bar
            Location = new Point(wa.X + (wa.Width - Width) / 2, wa.Y + top);
            tick.Start();
            Show();
        }

        public void End() { tick.Stop(); Hide(); }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            bool h = stopR.Contains(e.Location);
            if (h != hoverStop) { hoverStop = h; Invalidate(); }
            Cursor = h ? Cursors.Hand : Cursors.SizeAll;
            base.OnMouseMove(e);
        }
        protected override void OnMouseLeave(EventArgs e) { hoverStop = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && !stopR.Contains(e.Location)) Native.DragWindow(Handle);
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Left && stopR.Contains(e.Location)) app.ToggleRecord();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Theme.Hq(g);
            using (Pen p = new Pen(Theme.Line)) g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
            int d = Theme.D(12);
            using (SolidBrush b = new SolidBrush(blink ? Theme.Rec : Color.FromArgb(120, 20, 28))) g.FillEllipse(b, Theme.D(16), (Height - d) / 2, d, d);
            Theme.Text_(g, "REC  " + app.RecordTime, Theme.UiSemi(10.5f), Theme.Text, new RectangleF(Theme.D(36), 0, Theme.D(110), Height), StringAlignment.Near);
            float ms = Theme.D(16);
            Theme.Icon(g, app.RecordingMic ? "mic" : "mic-off", new RectangleF(stopR.X - Theme.D(28), (Height - ms) / 2f, ms, ms), app.RecordingMic ? Theme.Accent : Theme.Faint, 1.6f);
            using (SolidBrush b = new SolidBrush(hoverStop ? Color.FromArgb(248, 40, 56) : Theme.Rec)) g.FillEllipse(b, stopR);
            float s = Theme.D(18);
            Theme.Icon(g, "stop", new RectangleF(stopR.X + (stopR.Width - s) / 2f, stopR.Y + (stopR.Height - s) / 2f, s, s), Color.White, 1.5f);
        }
    }
}
