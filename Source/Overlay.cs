// Sozin - X · Snippet Tool — the snipping overlay. One frozen picture of every monitor, then:
//   rect / text : drag a free rectangle
//   window      : hover a window, click it
//   panes       : hover a panel inside an app (its own window or UI pane), mouse wheel to grow / shrink, click it
//   toolbar     : hover a toolbar or control (UI Automation), mouse wheel to grow / shrink, click it
//   ui          : hover the single smallest UI element (button, icon, field), mouse wheel to grow / shrink
//   full        : click a monitor (only shown when there is more than one)
//   color       : magnifier loupe, click a pixel
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Threading;
using System.Windows.Forms;

namespace Sozin
{
    sealed class SnipResult
    {
        public string Mode;
        public Bitmap Image;       // cropped picture (null when cancelled or for colors)
        public Color Color;
        public bool Cancelled;
        public string Text;        // text extractor: the text that was copied
        public bool OpenText;      // text extractor: show the text in a window
        public bool Back;          // Tab: go back to the ribbon
        public string SwitchTo;    // 1-4: reopen with another snipping area
        public Rectangle Area;     // the chosen area in screen pixels (for recordings)
    }

    sealed class Overlay : AnimForm
    {
        public event Action<SnipResult> Done;
        public bool ForRecord;     // choosing an area to record: returns the area, not a picture
        readonly string mode;
        readonly Bitmap shot, dim;
        readonly Rectangle vs;               // virtual screen in physical pixels
        readonly bool clickThrough;          // window/toolbar modes: real windows under us are hit-tested
        Native.MouseHook mouse;
        Point cursor;                        // screen coords
        Rectangle sel = Rectangle.Empty;     // screen coords
        Point dragStart; bool dragging;
        bool pressed, autoWin;               // Free rectangle: mouse is down / the selection is the detected window
        readonly IntPtr startWindow;         // the app you were in when the snip started (picked when the mouse is over the desktop or taskbar)
        bool firstHover = true;
        string label = "";
        Rectangle lastDirty = Rectangle.Empty;
        bool finished;

        // toolbar mode
        List<Uia.Element> chain = new List<Uia.Element>();
        int level;
        Thread uiaThread;
        readonly AutoResetEvent uiaWake = new AutoResetEvent(false);
        volatile bool uiaStop;
        Point uiaPoint;

        public Overlay(Bitmap frozen, Rectangle virtualScreen, string mode)
        {
            this.mode = mode;
            vs = virtualScreen;
            shot = new Bitmap(frozen.Width, frozen.Height, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(shot)) g.DrawImageUnscaled(frozen, 0, 0);
            dim = new Bitmap(shot.Width, shot.Height, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(dim))
            {
                g.DrawImageUnscaled(shot, 0, 0);
                if (mode != "color") using (SolidBrush b = new SolidBrush(Color.FromArgb(115, 0, 0, 0))) g.FillRectangle(b, 0, 0, dim.Width, dim.Height);
            }
            clickThrough = mode == "window" || IsUiaMode(mode);
            try { startWindow = Native.GetForegroundWindow(); if (!Native.IsSnippable(startWindow)) startWindow = IntPtr.Zero; } catch { startWindow = IntPtr.Zero; }
            SlideFrom = Point.Empty;   // the frozen screen only fades its dimming in
            InMs = 420;
            AnimateOut = false;        // the result must appear straight away

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            TopMost = true;
            DoubleBuffered = true;
            Bounds = vs;
            Cursor = Cursors.Cross;
            BackColor = Color.Black;
            Text = "Sozin snip";

            Point cp = Cursor.Position;
            cursor = cp;
            if (clickThrough)
            {
                mouse = new Native.MouseHook();
                mouse.OnMouse = OnHookMouse;
            }
            if (IsUiaMode(mode))
            {
                uiaThread = new Thread(UiaLoop);
                uiaThread.IsBackground = true;
                uiaThread.SetApartmentState(ApartmentState.MTA);
                uiaThread.Start();
            }
            UpdateHover(cp);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x80 | 0x8;                                     // tool window, topmost
                if (mode == "window" || IsUiaMode(mode)) cp.ExStyle |= 0x80000 | 0x20;   // layered + transparent to the mouse
                return cp;
            }
        }

        protected override void ApplyAlpha(double a)
        {
            if (clickThrough && IsHandleCreated) Native.SetLayeredWindowAttributes(Handle, 0, (byte)Math.Round(Math.Max(0, Math.Min(1, a)) * 255), 2);
            else if (!clickThrough) base.ApplyAlpha(a);
        }

        protected override bool ShowWithoutActivation { get { return clickThrough; } }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (clickThrough) Native.SetLayeredWindowAttributes(Handle, 0, 255, 2 /*LWA_ALPHA*/);
            Native.ExcludeFromCapture(Handle);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Bounds = vs;
            if (!clickThrough) Native.ForceForeground(Handle);
            firstHover = true;
            UpdateHover(Cursor.Position);        // pick the target under the mouse straight away, before it moves
            firstHover = false;
            Invalidate();
        }

        Point ToClient(Point screen) { return new Point(screen.X - vs.X, screen.Y - vs.Y); }
        Rectangle ToClient(Rectangle r) { return new Rectangle(r.X - vs.X, r.Y - vs.Y, r.Width, r.Height); }

        // ---------------- input ----------------
        bool OnHookMouse(int msg, Point p, int delta)
        {
            if (finished) return false;
            switch (msg)
            {
                case Native.WM_MOUSEMOVE:
                    BeginInvoke((MethodInvoker)delegate { UpdateHover(p); });
                    return false;
                case Native.WM_LBUTTONDOWN: return true;
                case Native.WM_LBUTTONUP: BeginInvoke((MethodInvoker)delegate { UpdateHover(p); Commit(); }); return true;
                case Native.WM_RBUTTONDOWN: return true;
                case Native.WM_RBUTTONUP: BeginInvoke((MethodInvoker)Cancel); return true;
                case Native.WM_MOUSEWHEEL:
                    if (IsUiaMode(mode)) BeginInvoke((MethodInvoker)delegate { Grow(delta > 0 ? 1 : -1); });
                    return true;
            }
            return false;
        }

        // Called by the app's keyboard hook while this overlay is open; true = key was used
        public bool HandleKey(int vk, bool down)
        {
            if (finished) return false;
            if (textPhase) return TextKey(vk, down);
            if (vk == 0x09) { if (down) BeginInvoke((MethodInvoker)GoBack); return true; }      // Tab: back to the ribbon
            string to = AreaKey(vk);
            if (to != null && IsArea(mode))
            {
                if (down && to != mode) BeginInvoke((MethodInvoker)delegate { SwitchArea(to); });
                return true;
            }
            switch (vk)
            {
                case 0x2C: return true;                                                         // Print Screen: already snipping
                case 0x1B: if (down) BeginInvoke((MethodInvoker)Cancel); return true;           // Esc
                case 0x0D: if (down) BeginInvoke((MethodInvoker)Commit); return true;           // Enter
                case 0x25: case 0x26: case 0x27: case 0x28:                                     // arrows nudge the pointer
                    if (mode == "rect" || mode == "text") return false;
                    if (down)
                    {
                        Point c = Cursor.Position;
                        int step = (Control.ModifierKeys & Keys.Shift) != 0 ? 10 : 1;
                        if (vk == 0x25) c.X -= step; else if (vk == 0x27) c.X += step; else if (vk == 0x26) c.Y -= step; else c.Y += step;
                        Cursor.Position = c;
                        BeginInvoke((MethodInvoker)delegate { UpdateHover(c); });
                    }
                    return true;
                case 0x21: if (down && IsUiaMode(mode)) BeginInvoke((MethodInvoker)delegate { Grow(1); }); return IsUiaMode(mode);    // PgUp
                case 0x22: if (down && IsUiaMode(mode)) BeginInvoke((MethodInvoker)delegate { Grow(-1); }); return IsUiaMode(mode);   // PgDn
            }
            return false;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (clickThrough) return;
            if (textPhase) { TextDown(e); return; }
            Point p = PointToScreen(e.Location);
            if (e.Button == MouseButtons.Right) { Cancel(); return; }
            if (e.Button != MouseButtons.Left) return;
            if (mode == "rect") { pressed = true; dragging = false; dragStart = p; return; }   // click = highlighted window, drag = rectangle
            if (mode == "text") { dragging = true; dragStart = p; sel = new Rectangle(p, Size.Empty); Refresh_(); }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (clickThrough) return;
            if (textPhase) { TextMove(e); return; }
            Point p = PointToScreen(e.Location);
            if (pressed && !dragging && Math.Abs(p.X - dragStart.X) + Math.Abs(p.Y - dragStart.Y) > 4) { dragging = true; autoWin = false; }
            if (pressed && !dragging) return;
            if (dragging)
            {
                sel = Rectangle.FromLTRB(Math.Min(dragStart.X, p.X), Math.Min(dragStart.Y, p.Y), Math.Max(dragStart.X, p.X) + 1, Math.Max(dragStart.Y, p.Y) + 1);
                cursor = p;
                label = sel.Width + " × " + sel.Height;
                Refresh_();
            }
            else UpdateHover(p);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (clickThrough) return;
            if (textPhase) { TextUp(e); return; }
            if (e.Button != MouseButtons.Left) return;
            if (mode == "rect" && pressed && !dragging)
            {
                pressed = false;
                if (autoWin && sel.Width >= 4 && sel.Height >= 4) Commit();   // a click snips the highlighted window
                return;
            }
            pressed = false;
            if (mode == "rect" || mode == "text")
            {
                if (!dragging) return;
                dragging = false;
                if (sel.Width < 4 || sel.Height < 4) { sel = Rectangle.Empty; Refresh_(); return; }
                Commit();
            }
            else Commit();
        }

        // ---------------- hover / selection ----------------
        void UpdateHover(Point p)
        {
            if (finished) return;
            cursor = p;
            switch (mode)
            {
                case "full":
                    foreach (Screen s in Screen.AllScreens)
                        if (s.Bounds.Contains(p)) { sel = s.Bounds; label = (s.Primary ? "Main display" : "Display") + "  ·  " + s.Bounds.Width + " × " + s.Bounds.Height; }
                    break;
                case "rect":
                    {
                        // Free rectangle also finds the window under the mouse: click to take it, or drag your own box
                        if (pressed || dragging) break;
                        IntPtr h = IntPtr.Zero;
                        try { h = PickWindow(p); } catch { }
                        if (h == IntPtr.Zero || Native.IsTaskbar(h)) { sel = Rectangle.Empty; autoWin = false; label = ""; break; }
                        Rectangle r = Native.WindowArea(h);   // never includes the taskbar
                        r.Intersect(vs);
                        sel = r; autoWin = true;
                        string t = WindowTitle(h);
                        label = (t.Length > 0 ? t + "  ·  " : "") + r.Width + " × " + r.Height + "  ·  click to snip, or drag a box";
                        break;
                    }
                case "window":
                    {
                        IntPtr h = IntPtr.Zero;
                        try { h = PickWindow(p); } catch { }
                        if (h != IntPtr.Zero && Native.IsTaskbar(h)) { sel = Rectangle.Empty; label = ""; }   // the taskbar itself is never a window to snip
                        else if (h != IntPtr.Zero)
                        {
                            Rectangle r = Native.WindowArea(h);   // never includes the taskbar
                            r.Intersect(vs);
                            sel = r;
                            string t = Native.IsDesktop(h) ? "Desktop" : WindowTitle(h);
                            label = (t.Length > 0 ? t + "  ·  " : "") + r.Width + " × " + r.Height;
                        }
                        break;
                    }
                case "toolbar":
                case "ui":
                case "panes":
                    uiaPoint = p;
                    uiaWake.Set();
                    break;
            }
            Refresh_();
        }

        // Window under the mouse. Right when the snip opens (e.g. from Print Screen), if the mouse is over the desktop or
        // taskbar, the app you were using is selected instead, so it is ready to snip at once.
        IntPtr PickWindow(Point p)
        {
            IntPtr h = Native.TopWindowAt(p);
            if (firstHover && startWindow != IntPtr.Zero && Native.IsShell(h)) return startWindow;
            return h;
        }

        static string WindowTitle(IntPtr h)
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder(256);
            GetWindowText(h, sb, 256);
            string t = sb.ToString();
            return t.Length > 60 ? t.Substring(0, 57) + "…" : t;
        }
        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern int GetWindowText(IntPtr h, System.Text.StringBuilder sb, int max);

        void UiaLoop()
        {
            Point last = new Point(int.MinValue, 0);
            while (!uiaStop)
            {
                uiaWake.WaitOne(200);
                if (uiaStop) break;
                Point p = uiaPoint;
                if (p == last) continue;
                last = p;
                List<Uia.Element> c;
                try { c = mode == "panes" ? PanesAt(p) : Uia.ChainAt(p); } catch { c = new List<Uia.Element>(); }
                if (uiaStop) break;
                try { BeginInvoke((MethodInvoker)delegate { SetChain(c); }); } catch { }
            }
        }

        static bool IsUiaMode(string m) { return m == "toolbar" || m == "ui" || m == "panes"; }

        static readonly string[] PaneKinds = { "Pane", "Window", "Document", "Group", "Custom", "Tab", "List", "Tree", "Table", "DataGrid" };

        // Panels inside the app under the mouse: real child windows plus UI Automation panes, smallest first,
        // ending with the whole app window so you can always scroll out to it.
        static List<Uia.Element> PanesAt(Point p)
        {
            List<Uia.Element> all = new List<Uia.Element>();
            try { all.AddRange(Native.ChildWindowsAt(p)); } catch { }
            List<Uia.Element> chain = new List<Uia.Element>();
            try { chain = Uia.ChainAt(p); } catch { }
            for (int i = 0; i < chain.Count; i++)
                if (i == chain.Count - 1 || Array.IndexOf(PaneKinds, chain[i].Kind) >= 0) all.Add(chain[i]);
            IntPtr top = Native.TopWindowAt(p);
            if (top != IntPtr.Zero)
            {
                Uia.Element w = new Uia.Element();
                w.Bounds = Native.WindowArea(top); w.Kind = "Window"; w.Name = WindowTitle(top);
                all.Add(w);
            }
            // keep panels big enough to be a "window", drop near-duplicates, order by size
            List<Uia.Element> res = new List<Uia.Element>();
            all.Sort(delegate(Uia.Element a, Uia.Element b) { return ((long)a.Bounds.Width * a.Bounds.Height).CompareTo((long)b.Bounds.Width * b.Bounds.Height); });
            foreach (Uia.Element e in all)
            {
                if (e.Bounds.Width < 80 || e.Bounds.Height < 50 || !e.Bounds.Contains(p)) continue;
                bool dup = false;
                foreach (Uia.Element r in res)
                    if (Math.Abs(r.Bounds.Left - e.Bounds.Left) <= 3 && Math.Abs(r.Bounds.Top - e.Bounds.Top) <= 3 &&
                        Math.Abs(r.Bounds.Right - e.Bounds.Right) <= 3 && Math.Abs(r.Bounds.Bottom - e.Bounds.Bottom) <= 3)
                    {
                        if (r.Name.Length == 0 && e.Name.Length > 0) r.Name = e.Name;
                        dup = true; break;
                    }
                if (!dup) res.Add(e);
            }
            return res;
        }

        static readonly string[] BarKinds = { "ToolBar", "MenuBar", "StatusBar", "TitleBar", "AppBar", "Tab", "Header" };

        void SetChain(List<Uia.Element> c)
        {
            if (finished) return;
            bool same = c.Count == chain.Count && c.Count > 0 && c[0].Bounds == chain[0].Bounds;
            chain = c;
            if (!same)
            {
                level = 0;
                if (mode == "toolbar")
                for (int i = 0; i < c.Count; i++)
                    if (Array.IndexOf(BarKinds, c[i].Kind) >= 0) { level = i; break; }
            }
            ApplyLevel();
        }

        void Grow(int d)
        {
            if (chain.Count == 0) return;
            level = Math.Max(0, Math.Min(chain.Count - 1, level + d));
            ApplyLevel();
        }

        void ApplyLevel()
        {
            if (chain.Count == 0) { sel = Rectangle.Empty; label = ""; Refresh_(); return; }
            level = Math.Max(0, Math.Min(chain.Count - 1, level));
            Uia.Element el = chain[level];
            Rectangle r = el.Bounds;
            r.Intersect(vs);
            sel = r;
            string kind = el.Kind.Length > 0 ? el.Kind : "Element";
            string name = el.Name.Length > 40 ? el.Name.Substring(0, 37) + "…" : el.Name;
            label = kind + (name.Length > 0 ? " · " + name : "") + "  ·  " + r.Width + " × " + r.Height + "   (" + (level + 1) + "/" + chain.Count + ")";
            Refresh_();
        }

        // ---------------- finish ----------------
        void Commit()
        {
            if (finished) return;
            SnipResult res = new SnipResult();
            res.Mode = mode;
            if (mode == "color")
            {
                Point c = ToClient(cursor);
                if (c.X < 0 || c.Y < 0 || c.X >= shot.Width || c.Y >= shot.Height) return;
                res.Color = Color.FromArgb(255, shot.GetPixel(c.X, c.Y));
                Finish(res);
                return;
            }
            if (sel.Width < 2 || sel.Height < 2) return;
            if (ForRecord)
            {
                Rectangle a = sel;
                a.Intersect(vs);
                if (a.Width < 16 || a.Height < 16) return;
                res.Area = a;
                Finish(res);
                return;
            }
            Rectangle r = ToClient(sel);
            r.Intersect(new Rectangle(0, 0, shot.Width, shot.Height));
            if (r.Width < 2 || r.Height < 2) return;
            Bitmap crop = new Bitmap(r.Width, r.Height, PixelFormat.Format32bppRgb);
            using (Graphics g = Graphics.FromImage(crop)) g.DrawImage(shot, new Rectangle(0, 0, r.Width, r.Height), r, GraphicsUnit.Pixel);
            if (mode == "text") { StartText(crop); return; }
            res.Image = crop;
            Finish(res);
        }

        // 1 Full screen · 2 Window · 3 Individual UI · 4 Free rectangle (top row or number pad)
        static string AreaKey(int vk)
        {
            switch (vk)
            {
                case 0x31: case 0x61: return "full";
                case 0x32: case 0x62: return "window";
                case 0x33: case 0x63: return "ui";
                case 0x34: case 0x64: return "rect";
            }
            return null;
        }

        static bool IsArea(string m) { return m == "full" || m == "window" || m == "ui" || m == "rect" || m == "toolbar" || m == "panes"; }

        void SwitchArea(string to)
        {
            if (finished) return;
            SnipResult r = new SnipResult();
            r.Mode = mode; r.Cancelled = true; r.SwitchTo = to;
            Finish(r);
        }

        void GoBack()
        {
            if (finished) return;
            if (spin != null) spin.Stop();
            SnipResult r = new SnipResult();
            r.Mode = mode; r.Cancelled = true; r.Back = true;
            Finish(r);
        }

        public void Cancel()
        {
            if (finished) return;
            SnipResult r = new SnipResult();
            r.Mode = mode; r.Cancelled = true;
            Finish(r);
        }

        void Finish(SnipResult r)
        {
            finished = true;
            if (spin != null) spin.Stop();
            uiaStop = true; uiaWake.Set();
            if (mouse != null) { mouse.Dispose(); mouse = null; }
            Hide();
            Action<SnipResult> d = Done;
            BeginInvoke((MethodInvoker)delegate
            {
                Close();
                if (d != null) d(r);
            });
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            uiaStop = true; uiaWake.Set();
            if (mouse != null) { mouse.Dispose(); mouse = null; }
            base.OnFormClosed(e);
            shot.Dispose(); dim.Dispose();
        }

        // ---------------- text extractor: read the box, highlight every word, select and copy in place ----------------
        bool textPhase, ocrBusy;
        TextPick pick;                   // the words found and which are highlighted (shared with the editor's Extract tab)
        string ocrError, hoverBtn, pressBtn, flashText;
        System.Windows.Forms.Timer spin;
        int spinTick;

        void StartText(Bitmap snip)
        {
            textPhase = true;
            ocrBusy = true;
            pick = null; ocrError = null; flashText = null;
            Cursor = Cursors.WaitCursor;
            if (spin == null)
            {
                spin = new System.Windows.Forms.Timer();
                spin.Interval = 300;
                spin.Tick += delegate { spinTick++; if (ocrBusy) Invalidate(); else spin.Stop(); };
            }
            spin.Start();
            Invalidate();
            System.Threading.Thread t = new System.Threading.Thread(delegate()
            {
                List<Ocr.Word> found = null; string err = null;
                try { found = Ocr.ReadWords(snip); }
                catch (Exception ex) { err = ex.Message; }
                finally { snip.Dispose(); }
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        if (finished) return;
                        ocrBusy = false;
                        pick = new TextPick(found, delegate(RectangleF r)
                        {
                            Rectangle s0 = ToClient(sel);
                            return Rectangle.Round(new RectangleF(s0.X + r.X, s0.Y + r.Y, r.Width, r.Height));
                        });
                        ocrError = err;
                        Cursor = Cursors.IBeam;
                        Invalidate();
                    });
                }
                catch { }
            });
            t.IsBackground = true;
            t.Start();
        }

        bool HasWords { get { return !ocrBusy && pick != null && pick.Any; } }
        int ChosenCount { get { return pick == null ? 0 : pick.ChosenCount; } }
        string SelectedText(bool all) { return HasWords ? pick.Text(all) : ""; }

        // ---- toolbar under the box ----
        List<KeyValuePair<string, Rectangle>> TextButtons()
        {
            List<KeyValuePair<string, Rectangle>> l = new List<KeyValuePair<string, Rectangle>>();
            Rectangle bar = TextBar();
            if (bar.IsEmpty || ocrBusy) return l;
            string[] ids = HasWords ? new[] { "copyall", "copysel", "open", "close" } : new[] { "again", "close" };
            int x = bar.X + Theme.D(8) + StatusWidth() + Theme.D(6), h = Theme.D(32), y = bar.Y + (bar.Height - h) / 2;
            foreach (string id in ids)
            {
                int w = id == "close" ? h : TextRenderer.MeasureText(BtnLabel(id), Theme.Ui(9.5f)).Width + Theme.D(30);
                l.Add(new KeyValuePair<string, Rectangle>(id, new Rectangle(x, y, w, h)));
                x += w + Theme.D(6);
            }
            return l;
        }

        static string BtnLabel(string id)
        {
            switch (id) { case "copyall": return "Copy all text"; case "copysel": return "Copy selected"; case "open": return "Open as text"; case "again": return "Try again"; }
            return "";
        }

        string Status()
        {
            if (flashText != null) return flashText;
            if (ocrBusy) return "Reading text" + new string('.', 1 + spinTick % 3);
            if (ocrError != null) return "Could not read text";
            if (!HasWords) return "No text found";
            return pick.Status(0);
        }

        int StatusWidth() { return Math.Max(Theme.D(140), TextRenderer.MeasureText("All 9999 words selected", Theme.Ui(9f)).Width + Theme.D(8)); }

        Rectangle TextBar()
        {
            if (!textPhase || sel.IsEmpty) return Rectangle.Empty;
            Rectangle s0 = ToClient(sel), scr = CurrentScreenOf(sel);
            int w = Theme.D(16) + StatusWidth();
            if (!ocrBusy)
            {
                string[] ids = HasWords ? new[] { "copyall", "copysel", "open" } : new[] { "again" };
                foreach (string id in ids) w += TextRenderer.MeasureText(BtnLabel(id), Theme.Ui(9.5f)).Width + Theme.D(36);
                w += Theme.D(38);
            }
            int h = Theme.D(46), x = s0.X, y = s0.Bottom + Theme.D(10);
            if (y + h > scr.Bottom - 6) y = s0.Y - h - Theme.D(10);
            if (y < scr.Y + 6) y = s0.Bottom - h - Theme.D(8);
            x = Math.Max(scr.X + 6, Math.Min(x, scr.Right - w - 6));
            return new Rectangle(x, y, w, h);
        }

        Rectangle CurrentScreenOf(Rectangle screenRect)
        {
            foreach (Screen sc in Screen.AllScreens) if (sc.Bounds.IntersectsWith(screenRect) && sc.Bounds.Contains(screenRect.Location)) return ToClient(sc.Bounds);
            return ToClient(Screen.PrimaryScreen.Bounds);
        }

        string ButtonAt(Point client)
        {
            foreach (KeyValuePair<string, Rectangle> b in TextButtons()) if (b.Value.Contains(client)) return b.Key;
            return null;
        }

        void TextDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right) { CloseText(null, false); return; }
            if (e.Button != MouseButtons.Left) return;
            string b = ButtonAt(e.Location);
            if (b != null) { pressBtn = b; return; }
            if (!HasWords || !Rectangle.Inflate(ToClient(sel), Theme.D(24), Theme.D(24)).Contains(e.Location)) return;
            pick.Down(e.Location, (Control.ModifierKeys & Keys.Control) != 0, (Control.ModifierKeys & Keys.Shift) != 0);
            Invalidate();
        }

        void TextMove(MouseEventArgs e)
        {
            string b = ButtonAt(e.Location);
            if (b != hoverBtn) { hoverBtn = b; Invalidate(); }
            if (pick != null && pick.Dragging) { if (pick.Move(e.Location)) Invalidate(); return; }
            Cursor = b != null ? Cursors.Hand : ocrBusy ? Cursors.WaitCursor : ToClient(sel).Contains(e.Location) ? Cursors.IBeam : Cursors.Default;
        }

        void TextUp(MouseEventArgs e)
        {
            if (pressBtn != null)
            {
                string b = pressBtn; pressBtn = null;
                if (ButtonAt(e.Location) == b) TextButton(b);
                return;
            }
            if (pick == null || !pick.Dragging) return;
            pick.Up();
            Invalidate();
        }

        void TextButton(string id)
        {
            switch (id)
            {
                case "copyall": CopyText(true); break;
                case "copysel": if (ChosenCount > 0) CopyText(false); break;
                case "open": CloseText(SelectedText(true), true); break;
                case "again":
                    textPhase = false; pick = null; sel = Rectangle.Empty; flashText = null;
                    Cursor = Cursors.Cross; Invalidate();
                    break;
                case "close": CloseText(null, false); break;
            }
        }

        bool TextKey(int vk, bool down)
        {
            bool ctrl = (GetAsyncKeyState(0x11) & 0x8000) != 0;
            switch (vk)
            {
                case 0x2C: return true;
                case 0x09: if (down) BeginInvoke((MethodInvoker)GoBack); return true;           // Tab: back to the ribbon
                case 0x1B: if (down) BeginInvoke((MethodInvoker)delegate { CloseText(null, false); }); return true;
                case 0x43: if (!ctrl) return false; if (down) BeginInvoke((MethodInvoker)delegate { if (HasWords) CopyText(ChosenCount == 0); }); return true;   // Ctrl+C
                case 0x41: if (!ctrl) return false; if (down) BeginInvoke((MethodInvoker)delegate { if (HasWords) { pick.SelectAll(true); Invalidate(); } }); return true;   // Ctrl+A
                case 0x0D: if (down) BeginInvoke((MethodInvoker)delegate { if (HasWords) CopyText(ChosenCount == 0); }); return true;
            }
            return false;
        }
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);

        void CopyText(bool all)
        {
            string text = SelectedText(all);
            if (text.Length == 0) return;
            try { Clipboard.SetText(text); } catch { }
            flashText = "Copied ✓";
            Invalidate();
            System.Windows.Forms.Timer t = new System.Windows.Forms.Timer();
            t.Interval = 380;
            t.Tick += delegate { t.Stop(); t.Dispose(); CloseText(text, false); };
            t.Start();
        }

        void CloseText(string text, bool open)
        {
            if (finished) return;
            if (spin != null) spin.Stop();
            SnipResult r = new SnipResult();
            r.Mode = "text";
            r.Text = text;
            r.OpenText = open;
            r.Cancelled = text == null && !open;
            Finish(r);
        }

        void PaintText(Graphics g)
        {
            Theme.Hq(g);
            if (HasWords) pick.Paint(g);
            else if (ocrBusy)
            {
                // a soft sweeping band while the text is being read
                Rectangle s0 = ToClient(sel);
                int bandH = Math.Max(6, s0.Height / 6), y = s0.Y + (spinTick * Math.Max(4, s0.Height / 8)) % Math.Max(1, s0.Height);
                using (SolidBrush b = new SolidBrush(Color.FromArgb(45, 255, 153, 0))) g.FillRectangle(b, s0.X, Math.Min(y, s0.Bottom - bandH), s0.Width, bandH);
            }

            Rectangle bar = TextBar();
            if (bar.IsEmpty) return;
            Theme.FillRound(g, bar, Theme.D(10), Color.FromArgb(245, 31, 31, 31), Theme.Line);
            float iz = Theme.D(18);
            Theme.Icon(g, "textscan", new RectangleF(bar.X + Theme.D(12), bar.Y + (bar.Height - iz) / 2f, iz, iz), Theme.Accent, 1.7f);
            Color sc = ocrError != null ? Color.FromArgb(255, 120, 120) : flashText != null ? Theme.Accent : Theme.Text;
            Theme.Text_(g, Status(), Theme.Ui(9f), sc, new RectangleF(bar.X + Theme.D(38), bar.Y, StatusWidth() - Theme.D(26), bar.Height), StringAlignment.Near);
            foreach (KeyValuePair<string, Rectangle> b in TextButtons())
            {
                Rectangle r = b.Value;
                bool primary = b.Key == "copyall" || b.Key == "again", enabled = b.Key != "copysel" || ChosenCount > 0;
                bool hov = hoverBtn == b.Key && enabled;
                Color fill = primary ? (hov ? Color.FromArgb(255, 170, 40) : Theme.Accent) : !enabled ? Color.FromArgb(44, 44, 44) : hov ? Theme.CircleHover : Theme.Circle;
                Theme.FillRound(g, r, r.Height / 2f, fill, Color.Empty);
                if (b.Key == "close")
                {
                    float xs = Theme.D(14);
                    Theme.Icon(g, "x", new RectangleF(r.X + (r.Width - xs) / 2f, r.Y + (r.Height - xs) / 2f, xs, xs), Theme.Text, 1.8f);
                }
                else Theme.Text_(g, BtnLabel(b.Key), primary ? Theme.UiSemi(9.5f) : Theme.Ui(9.5f), primary ? Color.Black : enabled ? Theme.Text : Theme.Faint, r, StringAlignment.Center);
            }
        }

        // ---------------- painting ----------------
        void Refresh_()
        {
            if (textPhase) { Invalidate(); return; }
            Rectangle dirty = Rectangle.Empty;
            if (!sel.IsEmpty) dirty = Rectangle.Inflate(ToClient(sel), 8, 8);
            Rectangle lr = LabelRect(), hr = HintRect(), loupe = LoupeRect();
            foreach (Rectangle x in new[] { lr, hr, loupe }) if (!x.IsEmpty) dirty = dirty.IsEmpty ? x : Rectangle.Union(dirty, x);
            Rectangle inv = lastDirty.IsEmpty ? dirty : (dirty.IsEmpty ? lastDirty : Rectangle.Union(lastDirty, dirty));
            lastDirty = dirty;
            if (!inv.IsEmpty) Invalidate(Rectangle.Inflate(inv, 4, 4)); else Invalidate();
        }

        Rectangle CurrentScreen()
        {
            foreach (Screen s in Screen.AllScreens) if (s.Bounds.Contains(cursor)) return ToClient(s.Bounds);
            return ToClient(Screen.PrimaryScreen.Bounds);
        }

        string HintText()
        {
            string h = HintCore();
            if (ForRecord) h = "Record  ·  " + h.Replace("Free rectangle", "Free select").Replace("click to snip", "click to record");
            if (textPhase) return h + "  ·  Tab ribbon";
            return IsArea(mode) ? h + "  ·  1 Full  2 Window  3 UI  4 Rect  ·  Tab ribbon" : h + "  ·  Tab ribbon";
        }

        string HintCore()
        {
            if (textPhase) return "Drag across words or draw a box  ·  Ctrl+click adds  ·  Ctrl+C copies  ·  Ctrl+A all  ·  Esc closes";
            switch (mode)
            {
                case "full": return "Full screen  ·  click a display  ·  Esc cancels";
                case "window": return "Window  ·  click a window  ·  Esc cancels";
                case "toolbar": return "Individual toolbar  ·  click to snip  ·  scroll to grow  ·  Esc cancels";
                case "panes": return "Individual windows  ·  click a panel  ·  scroll to grow  ·  Esc cancels";
                case "ui": return "Individual UI  ·  click an element  ·  scroll to grow  ·  Esc cancels";
                case "color": return "Color picker  ·  click a pixel  ·  arrow keys nudge  ·  Esc cancels";
                case "text": return "Text extractor  ·  drag around the text  ·  Esc cancels";
                default: return "Free rectangle  ·  drag an area or click a window  ·  Esc cancels";
            }
        }

        Rectangle HintRect()
        {
            Rectangle s = CurrentScreen();
            Size ts = TextRenderer.MeasureText(HintText(), Theme.Ui(10f));
            int w = ts.Width + Theme.D(58), h = Theme.D(40);
            return new Rectangle(s.X + (s.Width - w) / 2, s.Y + Theme.D(18), w, h);
        }

        Rectangle LabelRect()
        {
            if (sel.IsEmpty || label.Length == 0 || mode == "color" || textPhase) return Rectangle.Empty;
            Rectangle r = ToClient(sel);
            Size ts = TextRenderer.MeasureText(label, Theme.Ui(9f));
            int w = ts.Width + Theme.D(18), h = Theme.D(26);
            int x = r.X, y = r.Bottom + Theme.D(8);
            Rectangle scr = CurrentScreen();
            if (y + h > scr.Bottom - 4) y = r.Y - h - Theme.D(8);
            if (y < scr.Y + 4) y = r.Y + Theme.D(8);
            x = Math.Max(scr.X + 4, Math.Min(x, scr.Right - w - 4));
            return new Rectangle(x, y, w, h);
        }

        const int LoupePx = 15, Zoom = 9;
        Rectangle LoupeRect()
        {
            if (mode != "color") return Rectangle.Empty;
            int box = LoupePx * Zoom, w = box + 8, h = box + 8 + Theme.D(50);
            Point c = ToClient(cursor);
            Rectangle scr = CurrentScreen();
            int x = c.X + 24, y = c.Y + 24;
            if (x + w > scr.Right) x = c.X - 24 - w;
            if (y + h > scr.Bottom) y = c.Y - 24 - h;
            return new Rectangle(x, y, w, h);
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Rectangle clip = e.ClipRectangle;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.DrawImage(dim, clip, clip, GraphicsUnit.Pixel);

            if (!sel.IsEmpty && mode != "color")
            {
                Rectangle r = ToClient(sel);
                Rectangle bright = Rectangle.Intersect(r, clip);
                if (!bright.IsEmpty) g.DrawImage(shot, bright, bright, GraphicsUnit.Pixel);
                g.SmoothingMode = SmoothingMode.None;
                using (Pen p = new Pen(Theme.Accent, 2)) { p.Alignment = PenAlignment.Inset; g.DrawRectangle(p, r.X, r.Y, r.Width - 1, r.Height - 1); }
            }

            Theme.Hq(g);
            Rectangle lr = LabelRect();
            if (!lr.IsEmpty)
            {
                Theme.FillRound(g, lr, Theme.D(5), Color.FromArgb(235, 31, 31, 31), Theme.Line);
                Theme.Text_(g, label, Theme.Ui(9f), Theme.Text, lr, StringAlignment.Center);
            }

            // hint banner
            Rectangle hr = HintRect();
            Theme.FillRound(g, hr, hr.Height / 2f, Color.FromArgb(240, 31, 31, 31), Theme.Line);
            string icon = ForRecord ? "record" : mode == "color" ? "picker" : mode == "text" ? "textscan" : Theme.ModeIcon(mode);
            float isz = Theme.D(18);
            Theme.Icon(g, icon, new RectangleF(hr.X + Theme.D(16), hr.Y + (hr.Height - isz) / 2f, isz, isz), Theme.Accent, 1.7f);
            Theme.Text_(g, HintText(), Theme.Ui(10f), Theme.Text, new RectangleF(hr.X + Theme.D(42), hr.Y, hr.Width - Theme.D(50), hr.Height), StringAlignment.Near);

            if (mode == "color") PaintLoupe(g);
            if (textPhase) PaintText(g);
        }

        void PaintLoupe(Graphics g)
        {
            Rectangle lr = LoupeRect();
            Point c = ToClient(cursor);
            int box = LoupePx * Zoom;
            Theme.FillRound(g, lr, Theme.D(8), Color.FromArgb(245, 31, 31, 31), Theme.Line);
            Rectangle zr = new Rectangle(lr.X + 4, lr.Y + 4, box, box);
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            Rectangle src = new Rectangle(c.X - LoupePx / 2, c.Y - LoupePx / 2, LoupePx, LoupePx);
            using (SolidBrush b = new SolidBrush(Color.Black)) g.FillRectangle(b, zr);
            g.DrawImage(shot, zr, src, GraphicsUnit.Pixel);
            g.SmoothingMode = SmoothingMode.None;
            using (Pen grid = new Pen(Color.FromArgb(40, 255, 255, 255)))
                for (int i = 1; i < LoupePx; i++)
                {
                    g.DrawLine(grid, zr.X + i * Zoom, zr.Y, zr.X + i * Zoom, zr.Bottom);
                    g.DrawLine(grid, zr.X, zr.Y + i * Zoom, zr.Right, zr.Y + i * Zoom);
                }
            Rectangle center = new Rectangle(zr.X + (LoupePx / 2) * Zoom, zr.Y + (LoupePx / 2) * Zoom, Zoom, Zoom);
            using (Pen p = new Pen(Color.White, 2)) g.DrawRectangle(p, center);
            using (Pen p = new Pen(Color.Black, 1)) g.DrawRectangle(p, Rectangle.Inflate(center, 2, 2));
            Theme.Hq(g);
            Color px = (c.X >= 0 && c.Y >= 0 && c.X < shot.Width && c.Y < shot.Height) ? shot.GetPixel(c.X, c.Y) : Color.Black;
            Rectangle sw = new Rectangle(lr.X + Theme.D(10), zr.Bottom + Theme.D(12), Theme.D(26), Theme.D(26));
            Theme.FillRound(g, sw, Theme.D(4), Color.FromArgb(255, px), Color.FromArgb(120, 255, 255, 255));
            string hex = string.Format("#{0:X2}{1:X2}{2:X2}", px.R, px.G, px.B);
            Theme.Text_(g, hex, Theme.UiSemi(10.5f), Theme.Text, new RectangleF(sw.Right + Theme.D(8), sw.Y - Theme.D(4), Theme.D(100), Theme.D(18)), StringAlignment.Near);
            Theme.Text_(g, px.R + ", " + px.G + ", " + px.B, Theme.Ui(8.5f), Theme.Muted, new RectangleF(sw.Right + Theme.D(8), sw.Y + Theme.D(13), Theme.D(100), Theme.D(16)), StringAlignment.Near);
        }
    }
}
