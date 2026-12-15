// Sozin - X · Snippet Tool — the Capture panel (buttons grouped on panes of glass)
//   Group 1: Screenshot (whole screen) · Record video
//   Group 2: Snipping area drop-down (Full screen / Window / Individual toolbar / Free rectangle)
//   Group 3: Color picker · Text extractor
//   Footer:  See my captures · microphone for recordings · settings
using System;
using System.Drawing;
using System.Windows.Forms;

namespace Sozin
{
    sealed class CapturePanel : WidgetForm
    {
        readonly App app;
        static readonly int Circ = 58, Gap = 22, SepPad = 22, PillW = 214, Pad = 22;
        int bodyTop, circleY;
        bool recording, blink;          // recording: the ribbon becomes the recording ribbon (timer · pause · stop)
        readonly Timer recTick = new Timer();

        public CapturePanel(App app)
        {
            this.app = app;
            Title = "Capture";
            TitleIcon = "camera";
            ShowPin = true;
            Pinned = Store.GetBool("Pinned", false);
            Compact = Store.GetBool("ThinBar", false);
            recTick.Interval = 500;
            recTick.Tick += delegate { blink = !blink; if (Visible) Invalidate(); };
            ApplySize();
        }

        public bool InRecording { get { return recording; } }

        // Ctrl+V on the ribbon: open the copied image in the editor
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == (Keys.Control | Keys.V) && !recording) { if (!Pinned) Hide(); app.PasteToEditor(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        // Shown while recording without taking focus from the app being recorded
        bool quiet;
        protected override bool ShowWithoutActivation { get { return quiet; } }
        public void ShowQuiet()
        {
            quiet = true;
            try { EnsureShown(); } finally { quiet = false; }
        }

        // Swap between the capture ribbon and the recording ribbon
        public void SetRecording(bool on)
        {
            if (recording == on) return;
            recording = on;
            Title = on ? "Recording" : "Capture";
            TitleIcon = on ? "record" : "camera";
            if (on) recTick.Start(); else recTick.Stop();
            ApplySize();
        }

        public bool Thin { get { return Compact; } }

        // Switch between the full Game Bar panel and the thin bar along the top of the screen
        public void SetThin(bool thin)
        {
            Compact = thin;
            ApplySize();
        }

        void ApplySize()
        {
            SlideFrom = Compact ? new Point(0, -Theme.D(72)) : new Point(0, Theme.D(72));   // thin bar drops down, panel rises
            if (recording)
            {
                if (Compact) ClientSize = new Size(Theme.D(TPad + TBtn + TSep + 150 + TSep + TBtn * 2 + TGap + TSep + TBtn + 170 + TPad), Theme.D(TH));
                else ClientSize = new Size(Theme.D(Pad + RTimerW + SepPad * 2 + 1 + Circ * 2 + Gap + Pad), HeaderH + Theme.D(126));
            }
            else if (Compact)
            {
                int w = TPad + TBtn + TSep + TBtn * 2 + TGap + TSep + TPillW + TSep + TBtn * 3 + TGap * 2 + TSep + TBtn * 5 + TGap * 4 + TPad;
                ClientSize = new Size(Theme.D(w), Theme.D(TH));
            }
            else
            {
                int w = Pad + (Circ * 2 + Gap) + (SepPad * 2 + 1) + PillW + (SepPad * 2 + 1) + (Circ * 3 + Gap * 2) + Pad;
                ClientSize = new Size(Theme.D(w), HeaderH + Theme.D(126) + Theme.D(52));
            }
            RebuildHits();
            Invalidate();
        }

        // ---- thin bar metrics ----
        const int TH = 44, TBtn = 34, TGap = 4, TSep = 15, TPillW = 176, TPad = 6;
        readonly System.Collections.Generic.List<int> seps = new System.Collections.Generic.List<int>();

        const int RTimerW = 196;

        // ---- recording ribbon ----
        void LayoutRecThin()
        {
            seps.Clear();
            int b = Theme.D(TBtn), y = (ClientSize.Height - b) / 2, x = Theme.D(TPad);
            Hits.Add(new Hit("logo", new Rectangle(x, y, b, b), "Sozin Snippet Tool — drag to move"));
            Find("logo").Enabled = false;
            x += b; seps.Add(x + Theme.D(TSep) / 2); x += Theme.D(TSep);
            timerR = new Rectangle(x, y, Theme.D(150), b); x += Theme.D(150);
            seps.Add(x + Theme.D(TSep) / 2); x += Theme.D(TSep);
            Hits.Add(new Hit("rpause", new Rectangle(x, y, b, b), "")); x += b + Theme.D(TGap);
            Hits.Add(new Hit("rstop", new Rectangle(x, y, b, b), "Stop and save the recording")); x += b;
            seps.Add(x + Theme.D(TSep) / 2); x += Theme.D(TSep);
            infoR = new Rectangle(x, y, ClientSize.Width - x - Theme.D(TPad), b);
            UpdateTips();
        }

        void LayoutRec()
        {
            bodyTop = HeaderH;
            circleY = bodyTop + Theme.D(22);
            int c = Theme.D(Circ), x = Theme.D(Pad);
            timerR = new Rectangle(x, circleY - Theme.D(4), Theme.D(RTimerW), c + Theme.D(34));
            x += Theme.D(RTimerW) + Theme.D(SepPad * 2 + 1);
            Hits.Add(new Hit("rpause", new Rectangle(x, circleY, c, c), ""));
            x += c + Theme.D(Gap);
            Hits.Add(new Hit("rstop", new Rectangle(x, circleY, c, c), "Stop and save the recording"));
            UpdateTips();
        }

        Rectangle timerR, infoR;

        string RecInfo()
        {
            Rectangle a = app.RecordArea;
            return app.RecordAreaName + "  ·  " + a.Width + " × " + a.Height;
        }

        void PaintRecDot(Graphics g, float cx, float cy, float d)
        {
            bool on = app.RecordPaused || blink;
            Color c = app.RecordPaused ? Theme.Paused : (on ? Theme.Rec : Color.FromArgb(110, 222, 52, 70));
            using (SolidBrush b = new SolidBrush(c)) g.FillEllipse(b, cx - d / 2, cy - d / 2, d, d);
        }

        void PaintRecThin(Graphics g)
        {
            int w = ClientSize.Width, h = ClientSize.Height;
            using (Pen edge = new Pen(Sui.LineHi)) g.DrawRectangle(edge, 0, 0, w - 1, h - 1);
            using (Pen p = new Pen(Theme.Line))
                foreach (int sx in seps) g.DrawLine(p, sx, Theme.D(10), sx, h - Theme.D(10));
            Hit logo = Find("logo");
            float ls = Theme.D(20);
            Theme.Icon(g, "logo", new RectangleF(logo.R.X + (logo.R.Width - ls) / 2f, logo.R.Y + (logo.R.Height - ls) / 2f, ls, ls), Theme.Text, 2f);
            Theme.Hq(g);
            PaintRecDot(g, timerR.X + Theme.D(10), timerR.Y + timerR.Height / 2f, Theme.D(10));
            Theme.Text_(g, (app.RecordPaused ? "PAUSED " : "REC ") + app.RecordTime, Theme.Mono(9.5f), app.RecordPaused ? Theme.Paused : Theme.Text,
                new RectangleF(timerR.X + Theme.D(22), timerR.Y, timerR.Width - Theme.D(22), timerR.Height), StringAlignment.Near);
            foreach (string id in new[] { "rpause", "rstop" })
            {
                Hit hh = Find(id);
                bool stop = id == "rstop";
                Color fill = stop ? (IsHover(id) ? Theme.RecHover : Theme.Rec) : (IsDown(id) ? Theme.CirclePress : IsHover(id) ? Theme.CircleHover : Color.Empty);
                if (fill != Color.Empty) Theme.FillRound(g, hh.R, Theme.D(9), fill, Color.Empty);
                float s2 = Theme.D(18);
                string icon = stop ? "stop" : app.RecordPaused ? "play" : "pause";
                Color ic = app.RecordBusy && !stop ? Theme.Faint : (stop ? Color.White : Theme.Text);
                Theme.Icon(g, icon, new RectangleF(hh.R.X + (hh.R.Width - s2) / 2f, hh.R.Y + (hh.R.Height - s2) / 2f, s2, s2), ic, 1.5f);
            }
            float ms = Theme.D(16);
            Theme.Icon(g, app.RecordingMic ? "mic" : "mic-off", new RectangleF(infoR.X, infoR.Y + (infoR.Height - ms) / 2f, ms, ms), app.RecordingMic ? Theme.Accent : Theme.Faint, 1.6f);
            Theme.Text_(g, RecInfo(), Theme.Ui(9f), Theme.Muted, new RectangleF(infoR.X + Theme.D(22), infoR.Y, infoR.Width - Theme.D(22), infoR.Height), StringAlignment.Near);
        }

        void PaintRec(Graphics g)
        {
            int w = ClientSize.Width, h = ClientSize.Height;
            Hit pz = Find("rpause");
            Pane(g, timerR, timerR);
            Pane(g, pz.R, Find("rstop").R);
            Theme.Hq(g);
            // timer block: ● 00:12, then what is being recorded
            float d = Theme.D(14);
            PaintRecDot(g, timerR.X + d / 2 + Theme.D(2), timerR.Y + Theme.D(26), d);
            Theme.Text_(g, app.RecordTime, Theme.Mono(20f), app.RecordPaused ? Theme.Paused : Theme.Text,
                new RectangleF(timerR.X + d + Theme.D(10), timerR.Y, timerR.Width - d - Theme.D(10), Theme.D(52)), StringAlignment.Near);
            string state = app.RecordPaused ? "Paused" : "Recording";
            Theme.Text_(g, state + (app.RecordingMic ? "  ·  mic on" : "  ·  no mic"), Theme.Ui(9f), app.RecordPaused ? Theme.Paused : Theme.Soft,
                new RectangleF(timerR.X, timerR.Y + Theme.D(50), timerR.Width, Theme.D(18)), StringAlignment.Near);
            Theme.Text_(g, RecInfo(), Theme.Ui(8.5f), Theme.Muted, new RectangleF(timerR.X, timerR.Y + Theme.D(68), timerR.Width, Theme.D(18)), StringAlignment.Near);
            CircleButton(g, pz, app.RecordPaused ? "play" : "pause", app.RecordPaused ? "Resume" : "Pause", false);
            CircleButton(g, Find("rstop"), "stop", "Stop", true);
        }

        void LayoutThin()
        {
            seps.Clear();
            int b = Theme.D(TBtn), y = (ClientSize.Height - b) / 2, x = Theme.D(TPad);
            Hits.Add(new Hit("logo", new Rectangle(x, y, b, b), "Sozin Snippet Tool — drag to move"));
            Find("logo").Enabled = false;
            x += b; seps.Add(x + Theme.D(TSep) / 2); x += Theme.D(TSep);
            Hits.Add(new Hit("shot", new Rectangle(x, y, b, b), "Take a screenshot of the whole screen")); x += b + Theme.D(TGap);
            Hits.Add(new Hit("rec", new Rectangle(x, y, b, b), "Record the screen")); x += b;
            seps.Add(x + Theme.D(TSep) / 2); x += Theme.D(TSep);
            int pw = Theme.D(TPillW), chev = Theme.D(30);
            Hits.Add(new Hit("snip", new Rectangle(x, y, pw - chev, b), "Snip"));
            Hits.Add(new Hit("snipmenu", new Rectangle(x + pw - chev, y, chev, b), "Choose the snipping area"));
            x += pw; seps.Add(x + Theme.D(TSep) / 2); x += Theme.D(TSep);
            Hits.Add(new Hit("color", new Rectangle(x, y, b, b), "Color picker — click any pixel on screen")); x += b + Theme.D(TGap);
            Hits.Add(new Hit("text", new Rectangle(x, y, b, b), "Text extractor — copy text from anywhere on screen")); x += b + Theme.D(TGap);
            Hits.Add(new Hit("editor", new Rectangle(x, y, b, b), EditorTip)); x += b;
            seps.Add(x + Theme.D(TSep) / 2); x += Theme.D(TSep);
            Hits.Add(new Hit("captures", new Rectangle(x, y, b, b), "See my captures")); x += b + Theme.D(TGap);
            Hits.Add(new Hit("mic", new Rectangle(x, y, b, b), "Microphone in recordings")); x += b + Theme.D(TGap);
            Hits.Add(new Hit("gear", new Rectangle(x, y, b, b), "Settings")); x += b + Theme.D(TGap);
            Hits.Add(new Hit("pin", new Rectangle(x, y, b, b), "Pin (keep open)")); x += b + Theme.D(TGap);
            Hits.Add(new Hit("close", new Rectangle(x, y, b, b), "Close"));
            UpdateTips();
        }

        void PaintThin(Graphics g)
        {
            int w = ClientSize.Width, h = ClientSize.Height;
            using (Pen edge = new Pen(Sui.LineHi)) g.DrawRectangle(edge, 0, 0, w - 1, h - 1);
            using (Pen p = new Pen(Theme.Line))
                foreach (int sx in seps) g.DrawLine(p, sx, Theme.D(10), sx, h - Theme.D(10));
            Hit logo = Find("logo");
            float ls = Theme.D(20);
            Theme.Icon(g, "logo", new RectangleF(logo.R.X + (logo.R.Width - ls) / 2f, logo.R.Y + (logo.R.Height - ls) / 2f, ls, ls), Theme.Text, 2f);

            string[] ids = { "shot", "rec", "color", "text", "editor", "captures", "mic", "gear", "pin", "close" };
            foreach (string id in ids)
            {
                Hit hh = Find(id);
                bool live = id == "rec" && app.Recording;
                if (live) Theme.FillRound(g, hh.R, Theme.D(9), IsHover(id) ? Theme.RecHover : Theme.Rec, Color.Empty);
                else if (IsHover(id)) Theme.FillRound(g, hh.R, Theme.D(9), IsDown(id) ? Theme.CirclePress : Theme.CircleHover, Color.Empty);
                string icon; Color col = Theme.Text;
                switch (id)
                {
                    case "shot": icon = "camera"; break;
                    case "rec": icon = live ? "stop" : "record"; if (!live) col = Sui.Coral; break;
                    case "color": icon = "picker"; break;
                    case "text": icon = "textscan"; break;
                    case "editor": icon = "pen"; break;
                    case "captures": icon = "gallery"; break;
                    case "mic": icon = app.MicOn ? "mic" : "mic-off"; if (app.MicOn) col = Theme.Accent; break;
                    case "gear": icon = "gear"; break;
                    case "pin": icon = Pinned ? "pin-on" : "pin"; if (Pinned) col = Theme.Accent; break;
                    default: icon = "x"; break;
                }
                float s = Theme.D(icon == "record" ? 20 : 18);
                Theme.Icon(g, icon, new RectangleF(hh.R.X + (hh.R.Width - s) / 2f, hh.R.Y + (hh.R.Height - s) / 2f, s, s), col, 1.6f);
            }

            Hit main = Find("snip"), menu = Find("snipmenu");
            Rectangle all = Rectangle.Union(main.R, menu.R);
            Theme.FillRound(g, all, Theme.D(9), Theme.Circle, Color.Empty);
            foreach (Hit hh in new[] { main, menu })
            {
                if (!IsHover(hh.Id)) continue;
                System.Drawing.Drawing2D.GraphicsState st = g.Save();
                g.SetClip(hh.R);
                Theme.FillRound(g, all, Theme.D(9), IsDown(hh.Id) ? Theme.CirclePress : Theme.CircleHover, Color.Empty);
                g.Restore(st);
            }
            using (Pen p = new Pen(Theme.Line))
                g.DrawLine(p, menu.R.X, menu.R.Y + Theme.D(8), menu.R.X, menu.R.Bottom - Theme.D(8));
            float ms = Theme.D(18);
            Theme.Icon(g, Theme.ModeIcon(app.Mode), new RectangleF(main.R.X + Theme.D(10), main.R.Y + (main.R.Height - ms) / 2f, ms, ms), Theme.Text, 1.5f);
            Theme.Text_(g, Theme.ModeName(app.Mode), Theme.Ui(9f), Theme.Text,
                new RectangleF(main.R.X + Theme.D(34), main.R.Y, main.R.Width - Theme.D(36), main.R.Height), StringAlignment.Near);
            float cs = Theme.D(16);
            Theme.Icon(g, "chevron", new RectangleF(menu.R.X + (menu.R.Width - cs) / 2f, menu.R.Y + (menu.R.Height - cs) / 2f, cs, cs), Theme.Text, 1.8f);

            if (app.Recording)
            {
                Hit rec = Find("rec");
                // small timer badge under the record button
                Theme.Text_(g, app.RecordTime, Theme.Ui(6.5f), Theme.Soft, new RectangleF(rec.R.X - Theme.D(6), rec.R.Bottom - Theme.D(2), rec.R.Width + Theme.D(12), Theme.D(10)), StringAlignment.Center);
            }
        }

        protected override void LayoutBody()
        {
            if (recording) { if (Compact) LayoutRecThin(); else LayoutRec(); return; }
            if (Compact) { LayoutThin(); return; }
            bodyTop = HeaderH;
            circleY = bodyTop + Theme.D(22);
            int c = Theme.D(Circ), x = Theme.D(Pad);
            Hits.Add(new Hit("shot", new Rectangle(x, circleY, c, c), "Take a screenshot of the whole screen"));
            x += c + Theme.D(Gap);
            Hits.Add(new Hit("rec", new Rectangle(x, circleY, c, c), "Record the screen"));
            x += c + Theme.D(SepPad * 2 + 1);
            int pw = Theme.D(PillW), chev = Theme.D(46);
            Hits.Add(new Hit("snip", new Rectangle(x, circleY, pw - chev, c), "Snip"));
            Hits.Add(new Hit("snipmenu", new Rectangle(x + pw - chev, circleY, chev, c), "Choose the snipping area"));
            x += pw + Theme.D(SepPad * 2 + 1);
            Hits.Add(new Hit("color", new Rectangle(x, circleY, c, c), "Color picker — click any pixel on screen"));
            x += c + Theme.D(Gap);
            Hits.Add(new Hit("text", new Rectangle(x, circleY, c, c), "Text extractor — copy text from anywhere on screen"));
            x += c + Theme.D(Gap);
            Hits.Add(new Hit("editor", new Rectangle(x, circleY, c, c), EditorTip));

            int fy = ClientSize.Height - Theme.D(52), s = Theme.D(36), ry = fy + (Theme.D(52) - s) / 2;
            int gx = ClientSize.Width - Theme.D(10) - s;
            Hits.Add(new Hit("gear", new Rectangle(gx, ry, s, s), "Settings"));
            gx -= s + Theme.D(4);
            Hits.Add(new Hit("mic", new Rectangle(gx, ry, s, s), "Microphone in recordings"));
            Hits.Add(new Hit("captures", new Rectangle(Theme.D(8), ry, Theme.D(220), s), "Open the folder with your screenshots and recordings"));
            UpdateTips();
        }

        const string EditorTip = "Open the snippet editor — edits your latest capture (or pick a screenshot from a file)";

        public void UpdateTips()
        {
            Hit snip = Find("snip");
            if (snip != null) snip.Tip = "Snip: " + Theme.ModeName(app.Mode) + "   (use ▾ to change the area)";
            Hit mic = Find("mic");
            if (mic != null) mic.Tip = app.MicOn ? "Microphone is ON for recordings (click to turn off)" : "Microphone is OFF for recordings (click to turn on)";
            Hit rec = Find("rec");
            if (rec != null) rec.Tip = app.Recording ? "Stop recording" : "Record the screen — choose Full screen, Window, UI or Free select (the area menu sets which one opens first)";
            Hit pz = Find("rpause");
            if (pz != null) pz.Tip = (app.RecordPaused ? "Resume recording" : "Pause recording") + "   (Tab hides or shows this ribbon)";
        }

        protected override void OnHit(string id)
        {
            switch (id)
            {
                case "close": Hide(); return;
                case "pin": Pinned = !Pinned; Store.Set("Pinned", Pinned); Invalidate(); return;
                case "shot": app.Screenshot(); return;
                case "rec": app.ToggleRecord(); return;
                case "rpause": app.PauseResumeRecording(); return;
                case "rstop": app.ToggleRecord(); return;
                case "snip": app.Snip(app.Mode); return;
                case "snipmenu": ShowModeMenu(); return;
                case "color": app.Snip("color"); return;
                case "text": app.Snip("text"); return;
                case "editor": if (!Pinned) Hide(); app.OpenSnippetEditor(); return;
                case "captures": app.OpenCaptures(); return;
                case "mic": app.MicOn = !app.MicOn; UpdateTips(); Invalidate(); return;
                case "gear":
                    {
                        ContextMenuStrip m = app.BuildSettingsMenu(false);
                        Hit h = Find("gear");
                        m.Show(this, new Point(h.R.Right - m.Width, h.R.Bottom + Theme.D(4)));
                        return;
                    }
            }
        }

        void ShowModeMenu()
        {
            ContextMenuStrip m = DarkMenu.Create();
            foreach (string mode in Theme.Modes)
            {
                string md = mode;
                ToolStripMenuItem it = DarkMenu.Item(m, Theme.ModeName(md), Theme.ModeIcon(md), delegate { app.Mode = md; UpdateTips(); Invalidate(); app.Snip(md); });
                if (md == app.Mode) { it.Font = new Font("Segoe UI Semibold", 10f); it.ForeColor = Theme.Accent; }
            }
            m.Closed += delegate { BeginInvoke((MethodInvoker)delegate { m.Dispose(); }); };
            Rectangle a = Rectangle.Union(Find("snip").R, Find("snipmenu").R);
            m.Show(this, new Point(a.X, a.Bottom + Theme.D(6)));
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            // Like Game Bar: an unpinned panel tucks away when you click somewhere else
            if (!Pinned && Visible && !app.Busy && !recording)
                BeginInvoke((MethodInvoker)delegate
                {
                    if (!Pinned && Visible && Form.ActiveForm == null && !app.MenuOpen) Hide();
                });
        }

        protected override void OnLocationChanged(EventArgs e)
        {
            base.OnLocationChanged(e);
            if (Visible && !Compact && !Animating && !Leaving) { Store.Set("PanelX", Left); Store.Set("PanelY", Top); }
        }

        protected override void PaintBody(Graphics g)
        {
            if (recording) { if (Compact) PaintRecThin(g); else PaintRec(g); return; }
            if (Compact) { PaintThin(g); return; }
            int w = ClientSize.Width, h = ClientSize.Height;
            
            // one pane of glass per group
            Pane(g, Find("shot").R, Find("rec").R);
            Pane(g, Find("snip").R, Find("snipmenu").R);
            Pane(g, Find("color").R, Find("editor").R);

            CircleButton(g, Find("shot"), "camera", "Screenshot", false);
            CircleButton(g, Find("rec"), app.Recording ? "stop" : "record", app.Recording ? app.RecordTime : "Record", app.Recording);
            PaintPill(g);
            CircleButton(g, Find("color"), "picker", "Color picker", false);
            CircleButton(g, Find("text"), "textscan", "Text extractor", false);
            CircleButton(g, Find("editor"), "pen", "Editor", false);

            // footer
            Hit cap = Find("captures");
            if (IsHover("captures")) Theme.FillRound(g, cap.R, Theme.D(9), IsDown("captures") ? Theme.CirclePress : Theme.Hover, Color.Empty);
            float ic = Theme.D(22);
            Theme.Icon(g, "gallery", new RectangleF(cap.R.X + Theme.D(10), cap.R.Y + (cap.R.Height - ic) / 2f, ic, ic), Theme.Text, 1.5f);
            Theme.Text_(g, "See my captures", Theme.UiSemi(10f), Theme.Text, new RectangleF(cap.R.X + Theme.D(42), cap.R.Y, cap.R.Width - Theme.D(44), cap.R.Height), StringAlignment.Near);
            foreach (string id in new[] { "mic", "gear" })
            {
                Hit hh = Find(id);
                if (IsHover(id)) Theme.FillRound(g, hh.R, Theme.D(9), IsDown(id) ? Theme.CirclePress : Theme.Hover, Color.Empty);
                float s = Theme.D(20);
                string icon = id == "gear" ? "gear" : (app.MicOn ? "mic" : "mic-off");
                Color col = id == "mic" && app.MicOn ? Theme.Accent : Theme.Text;
                Theme.Icon(g, icon, new RectangleF(hh.R.X + (hh.R.Width - s) / 2f, hh.R.Y + (hh.R.Height - s) / 2f, s, s), col, 1.5f);
            }
        }

        // the glass behind a group of buttons, with room for their captions
        void Pane(Graphics g, Rectangle first, Rectangle last)
        {
            int m = Theme.D(13);
            RectangleF r = RectangleF.FromLTRB(first.X - m, circleY - m, last.Right + m, circleY + Theme.D(Circ) + Theme.D(34));
            Theme.FillRound(g, new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1), Theme.D(14), Color.FromArgb(22, 255, 255, 255), Color.FromArgb(40, 255, 255, 255));
        }

        void CircleButton(Graphics g, Hit h, string icon, string caption, bool live)
        {
            Color fill = live ? (IsHover(h.Id) ? Theme.RecHover : Theme.Rec)
                              : IsDown(h.Id) ? Theme.CirclePress : IsHover(h.Id) ? Theme.CircleHover : Theme.Circle;
            Theme.FillRound(g, new RectangleF(h.R.X + 0.5f, h.R.Y + 0.5f, h.R.Width - 1, h.R.Height - 1), Theme.D(13), fill, live ? Color.Empty : Theme.Line);
            float s = Theme.D(icon == "record" ? 26 : 24);
            Color ic = icon == "record" ? Sui.Coral : Theme.Text;
            Theme.Icon(g, icon, new RectangleF(h.R.X + (h.R.Width - s) / 2f, h.R.Y + (h.R.Height - s) / 2f, s, s), ic, 1.5f);
            RectangleF cr = new RectangleF(h.R.X - Theme.D(14), h.R.Bottom + Theme.D(8), h.R.Width + Theme.D(28), Theme.D(18));
            Theme.Text_(g, caption, Theme.Ui(8.5f), live ? Theme.Soft : Theme.Muted, cr, StringAlignment.Center);
        }

        void PaintPill(Graphics g)
        {
            Hit main = Find("snip"), menu = Find("snipmenu");
            Rectangle all = Rectangle.Union(main.R, menu.R);
            float rad = Theme.D(13);
            Theme.FillRound(g, all, rad, Theme.Circle, Theme.Line);
            // hover tint on just the part under the mouse
            foreach (Hit h in new[] { main, menu })
            {
                if (!IsHover(h.Id)) continue;
                System.Drawing.Drawing2D.GraphicsState st = g.Save();
                g.SetClip(h.R);
                Theme.FillRound(g, all, rad, IsDown(h.Id) ? Theme.CirclePress : Theme.CircleHover, Color.Empty);
                g.Restore(st);
            }
            using (Pen p = new Pen(Theme.Line))
                g.DrawLine(p, menu.R.X, menu.R.Y + Theme.D(14), menu.R.X, menu.R.Bottom - Theme.D(14));
            float s = Theme.D(22);
            Theme.Icon(g, Theme.ModeIcon(app.Mode), new RectangleF(main.R.X + Theme.D(18), main.R.Y + (main.R.Height - s) / 2f, s, s), Theme.Text, 1.5f);
            Theme.Text_(g, Theme.ModeName(app.Mode), Theme.Ui(10f), Theme.Text,
                new RectangleF(main.R.X + Theme.D(46), main.R.Y, main.R.Width - Theme.D(50), main.R.Height), StringAlignment.Near);
            float cs = Theme.D(18);
            Theme.Icon(g, "chevron", new RectangleF(menu.R.X + (menu.R.Width - cs) / 2f - Theme.D(2), menu.R.Y + (menu.R.Height - cs) / 2f, cs, cs), Theme.Text, 1.8f);
            RectangleF cr = new RectangleF(all.X, all.Bottom + Theme.D(8), all.Width, Theme.D(18));
            Theme.Text_(g, "Snipping area", Theme.Ui(8.5f), Theme.Muted, cr, StringAlignment.Center);
        }
    }
}
