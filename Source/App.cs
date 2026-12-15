// Sozin - X · Snippet Tool — the app: tray icon, Print Screen hook, capture flow, settings
using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace Sozin
{
    sealed class App : ApplicationContext
    {
        readonly CapturePanel panel;
        readonly NotifyIcon tray = new NotifyIcon();
        readonly ContextMenuStrip trayMenu;
        readonly Native.KeyboardHook kb;
        readonly Toast toast = new Toast();
        readonly Recorder rec = new Recorder();
        readonly RecFrame recFrame = new RecFrame();
        ColorWindow colorWin;
        TextWindow textWin;
        Overlay overlay;
        bool starting, prtDown;
        public bool MenuOpen;

        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);

        public App(bool startInTray)
        {
            panel = new CapturePanel(this);
            IntPtr force = panel.Handle;   // so hooks and threads can BeginInvoke onto the UI thread
            rec.Failed += delegate(string msg)
            {
                panel.BeginInvoke((MethodInvoker)delegate
                {
                    EndRecordingUi();
                    string first = msg.Split('\n')[0].Trim();
                    toast.Pop("Recording stopped", first, null, "record", null, 8000);
                });
            };

            trayMenu = DarkMenu.Create();
            trayMenu.Opening += delegate { FillMenu(trayMenu, true); };
            trayMenu.Opened += delegate { MenuOpen = true; };
            trayMenu.Closed += delegate { MenuOpen = false; };
            FillMenu(trayMenu, true);
            tray.Icon = Program.AppIcon;
            tray.Text = Theme.AppName + " — Print Screen to capture";
            tray.ContextMenuStrip = trayMenu;
            tray.MouseClick += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) TogglePanel(); };
            tray.Visible = true;

            // Print Screen now goes straight to a snip with your current area (once, for existing settings too)
            if (!Store.GetBool("PrtScV2", false))
            {
                if (Store.Get("PrtScAction", "") != "screenshot") Store.Set("PrtScAction", "snip");
                Store.Set("PrtScV2", true);
            }

            kb = new Native.KeyboardHook();
            kb.OnKey = OnKey;

            if (!startInTray)
                panel.BeginInvoke((MethodInvoker)delegate { Launched(); });

            // every start: look for a newer version on GitHub
            if (Program.JustUpdated)
                panel.BeginInvoke((MethodInvoker)delegate { toast.Pop("Snippet Tool updated", "You're now on version " + Updater.Version + ".", null, "logo", null, 5000); });
            else
                Updater.Check(panel, ShowUpdate);
        }

        UpdateWindow updateWin;
        string pendingVer, pendingNotes;   // found while a snip was on screen: shown once it's finished
        bool prtChecking, capturing;

        // Every Print Screen press also asks GitHub for a newer version (in the background, never slowing the capture)
        void CheckOnPrintScreen()
        {
            if (prtChecking) return;
            prtChecking = true;
            Updater.Check(panel, delegate(string v, string notes)
            {
                prtChecking = false;
                pendingVer = v; pendingNotes = notes;
                ShowPendingUpdate();
            }, delegate(string why) { prtChecking = false; });
        }

        void ShowPendingUpdate()
        {
            if (pendingVer == null) return;
            if (overlay != null || capturing) return;   // still snipping: wait until it's done
            string v = pendingVer, n = pendingNotes;
            pendingVer = null; pendingNotes = null;
            panel.BeginInvoke((MethodInvoker)delegate { ShowUpdate(v, n); });
        }

        void ShowUpdate(string version, string notes)
        {
            if (updateWin != null && !updateWin.IsDisposed) { updateWin.ShowFront(); return; }
            updateWin = new UpdateWindow(version, notes, delegate { Exit(); });
            updateWin.ShowCentered();
        }

        void CheckForUpdates()
        {
            toast.Pop("Checking for updates…", "Version " + Updater.Version, null, "logo", null, 2500);
            Updater.Check(panel, ShowUpdate, delegate(string why)
            {
                if (why == "latest") toast.Pop("You're up to date", "Snippet Tool " + Updater.Version + " is the newest version.", null, "logo", null, 4000);
                else toast.Pop("Couldn't check for updates", "No connection to GitHub right now. It checks again next start.", null, "logo", null, 5000);
            });
        }

        // ---------------- state shown by the UI ----------------
        public string Mode
        {
            get { string m = Store.Get("Mode", "rect"); return Array.IndexOf(Theme.Modes, m) >= 0 ? m : "rect"; }
            set { Store.Set("Mode", value); }
        }
        public bool MicOn { get { return Store.GetBool("MicOn", true); } set { Store.Set("MicOn", value); } }
        public bool Recording { get { return rec.Active; } }
        public bool RecordPaused { get { return rec.Paused; } }
        public bool RecordingMic { get { return rec.WithMic; } }
        public string RecordTime { get { return rec.Active ? rec.Elapsed : "00:00"; } }
        public Rectangle RecordArea { get { return rec.Area; } }
        public string RecordAreaName = "";
        public bool Busy { get { return overlay != null; } }

        public void RefreshPanel()
        {
            if (panel.Visible) { panel.UpdateTips(); panel.Invalidate(); }
        }

        // The exe was double-clicked (first start, or again while already running)
        public void Launched()
        {
            if (!PrintScreen.Replaced) AskReplace();
            ShowPanel();
        }

        void AskReplace()
        {
            using (ReplacePrompt dlg = new ReplacePrompt())
            {
                Rectangle wa = Screen.FromPoint(Cursor.Position).WorkingArea;
                dlg.Location = new Point(wa.X + (wa.Width - dlg.Width) / 2, wa.Y + (wa.Height - dlg.Height) / 2);
                dlg.Shown += delegate { Native.ForceForeground(dlg.Handle); dlg.Activate(); };
                if (dlg.ShowDialog() == DialogResult.Yes) SetReplaced(true);
            }
        }

        void SetReplaced(bool on)
        {
            try
            {
                if (on)
                {
                    PrintScreen.Replace();
                    toast.Pop("Print Screen now opens Sozin Snippet Tool", "The app starts with Windows and lives in the tray.", null, "keyboard", null, 6000);
                }
                else
                {
                    PrintScreen.Restore();
                    toast.Pop("Print Screen gave back to Windows", "The Windows Snipping Tool opens on Print Screen again.", null, "keyboard", null, 6000);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("Could not change the Print Screen setting:\r\n\r\n" + ex.Message, Theme.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        // ---------------- keyboard hook ----------------
        bool OnKey(int vk, bool down)
        {
            if (overlay != null) return overlay.HandleKey(vk, down);
            if (vk == 0x09 && rec.Active)                                         // Tab while recording: hide / show the recording ribbon
            {
                foreach (int m in new[] { 0x10, 0x11, 0x12, 0x5B, 0x5C })        // Shift/Ctrl/Alt/Win+Tab stay Windows' own
                    if ((GetAsyncKeyState(m) & 0x8000) != 0) return false;
                if (down) { if (!tabDown) { tabDown = true; panel.BeginInvoke((MethodInvoker)ToggleRecordRibbon); } }
                else tabDown = false;
                return true;
            }
            if (vk != 0x2C || !PrintScreen.Replaced) return false;              // VK_SNAPSHOT
            foreach (int m in new[] { 0x10, 0x11, 0x12, 0x5B, 0x5C })            // Shift, Ctrl, Alt, Win: leave Windows' own combos alone
                if ((GetAsyncKeyState(m) & 0x8000) != 0) return false;
            if (down)
            {
                if (!prtDown) { prtDown = true; panel.BeginInvoke((MethodInvoker)OnPrintScreen); }
            }
            else
            {
                if (!prtDown) panel.BeginInvoke((MethodInvoker)OnPrintScreen);   // some keyboards only send the release
                prtDown = false;
            }
            return true;
        }

        void OnPrintScreen()
        {
            CheckOnPrintScreen();
            switch (Store.Get("PrtScAction", "snip"))
            {
                case "snip": Snip(Mode); break;
                case "screenshot": Screenshot(); break;
                default: TogglePanel(); break;
            }
        }

        // ---------------- panel ----------------
        public void ShowPanel() { ShowPanel(true); }

        public void ShowPanel(bool activate)
        {
            if (overlay != null) return;
            if (panel.Thin)
            {
                panel.PlaceTopCenter(Theme.D(4));   // thin bar docks along the top of the screen
                panel.UpdateTips();
                if (activate) panel.ShowFront(); else panel.ShowQuiet();
                return;
            }
            panel.FinishAnim();
            int x = Store.GetInt("PanelX", int.MinValue), y = Store.GetInt("PanelY", int.MinValue);
            bool placed = false;
            if (x != int.MinValue)
                foreach (Screen s in Screen.AllScreens)
                    if (s.WorkingArea.IntersectsWith(new Rectangle(x, y, panel.Width, panel.Height)) && s.Bounds.Contains(Cursor.Position))
                    { panel.Location = new Point(x, y); placed = true; }
            if (!placed) panel.PlaceTopCenter(Theme.D(90));
            panel.UpdateTips();
            if (activate) panel.ShowFront(); else panel.ShowQuiet();
        }

        bool tabDown;

        void ToggleRecordRibbon()
        {
            if (!rec.Active) return;
            if (panel.Visible && !panel.Leaving) panel.Hide();
            else ShowPanel(false);   // comes back without taking the keyboard from what you're recording
        }

        void TogglePanel()
        {
            if (panel.Visible && Form.ActiveForm == panel) panel.Hide();
            else ShowPanel();
        }

        // ---------------- captures ----------------
        public void Screenshot() { Snip("screenshot"); }

        // mode: screenshot | full | window | toolbar | rect | color | text
        public void Snip(string mode) { Snip(mode, false); }

        // forRecord: pick the area to record (Full screen / Window / UI / Free select) instead of taking a picture
        public void Snip(string mode, bool forRecord)
        {
            if (overlay != null) return;
            bool reshow = panel.Visible && panel.Pinned;
            panel.HideNow();                 // gone straight away, so the snip never detects our own panel
            toast.HideNow();
            capturing = true;                // an update window found now must not land in the picture
            System.Windows.Forms.Timer t = new System.Windows.Forms.Timer();
            t.Interval = 220;   // let the panel fade out first
            t.Tick += delegate
            {
                t.Stop(); t.Dispose();
                Rectangle vs = Native.VirtualScreen;
                Bitmap frozen;
                try { frozen = Native.CaptureScreen(vs); }
                catch (Exception ex) { capturing = false; toast.Pop("Capture failed", ex.Message, null, "camera", null, 6000); ShowPendingUpdate(); return; }
                capturing = false;

                if (forRecord && mode == "full" && Screen.AllScreens.Length == 1)
                {
                    frozen.Dispose();
                    StartRecording(Screen.PrimaryScreen.Bounds, mode);
                    return;
                }
                if (!forRecord && (mode == "screenshot" || (mode == "full" && Screen.AllScreens.Length == 1)))
                {
                    HandleImage(frozen, mode == "screenshot" ? "Screenshot" : "Snip");
                    if (reshow) ShowPanel();
                    ShowPendingUpdate();
                    return;
                }
                OpenOverlay(frozen, vs, mode, reshow, forRecord);
            };
            t.Start();
        }

        // Shows the snip screen on a frozen picture. Keys 1-4 reopen it with another area on the same picture; Tab goes back to the ribbon.
        void OpenOverlay(Bitmap frozen, Rectangle vs, string mode, bool reshow) { OpenOverlay(frozen, vs, mode, reshow, false); }

        void OpenOverlay(Bitmap frozen, Rectangle vs, string mode, bool reshow, bool forRecord)
        {
            Overlay o = new Overlay(frozen, vs, mode);
            o.ForRecord = forRecord;
            overlay = o;
            o.Done += delegate(SnipResult r)
            {
                overlay = null;
                if (r.SwitchTo != null)
                {
                    Mode = r.SwitchTo;                 // the key also changes the ribbon's snipping area
                    RefreshPanel();
                    if (r.SwitchTo == "full" && Screen.AllScreens.Length == 1)
                    {
                        if (forRecord) { frozen.Dispose(); StartRecording(Screen.PrimaryScreen.Bounds, "full"); return; }
                        HandleImage(frozen, "Snip"); if (reshow) ShowPanel(); return;
                    }
                    OpenOverlay(frozen, vs, r.SwitchTo, reshow, forRecord);
                    return;
                }
                frozen.Dispose();
                if (forRecord)
                {
                    if (r.Back || r.Cancelled || r.Area.IsEmpty) { if (r.Back || reshow) ShowPanel(); ShowPendingUpdate(); return; }
                    StartRecording(r.Area, r.Mode);
                    return;
                }
                if (r.Back) { ShowPanel(); ShowPendingUpdate(); return; }
                OnSnip(r);
                if (reshow) ShowPanel();
                ShowPendingUpdate();
            };
            o.Show();
        }

        void OnSnip(SnipResult r)
        {
            if (r.Cancelled) return;
            if (r.Mode == "color") { ShowColor(r.Color); return; }
            if (r.Mode == "text")
            {
                if (r.OpenText) ShowText(r.Text);
                else if (r.Text != null)
                {
                    string first = r.Text.Split('\n')[0].Trim();
                    if (first.Length > 60) first = first.Substring(0, 57) + "…";
                    int words = r.Text.Split(new[] { ' ', '\r', '\n', '\t' }, StringSplitOptions.RemoveEmptyEntries).Length;
                    toast.Pop("Text copied — " + words + (words == 1 ? " word" : " words"), first, null, "textscan", delegate { ShowText(r.Text); }, 3500);
                }
                return;
            }
            HandleImage(r.Image, "Snip");
        }

        void HandleImage(Bitmap bmp, string prefix)
        {
            string path = null;
            bool copy = Store.GetBool("Copy", true), save = Store.GetBool("AutoSave", true);
            try { if (save) { path = Store.NewShotPath(prefix); bmp.Save(path, ImageFormat.Png); } }
            catch (Exception ex) { toast.Pop("Could not save the picture", ex.Message, null, "camera", null, 8000); }
            try { if (copy) Clipboard.SetImage(bmp); } catch { }

            Image thumb = Toast.MakeThumb(bmp, Theme.D(240), Theme.D(140));
            string title = prefix + (copy ? " copied to clipboard" : " captured");
            string sub = (path != null ? "Saved to Sozin Snippets" : "Not saved yet") + "  ·  Edit to mark it up";
            if (lastShot != null) lastShot.Dispose();
            lastShot = bmp;   // kept so "Edit" can open it (replaced by the next capture)
            lastShotPath = path;
            Bitmap keep = bmp;
            // Like Android: tapping the preview or "Edit" opens the editor straight away
            Action edit = delegate { OpenEditor(keep, path); };
            toast.PopAsk(title, sub, thumb, "camera", edit, edit, 8000);
        }

        Bitmap lastShot;
        string lastShotPath;

        // Ctrl+V on the ribbon (or the tray menu): open the copied image in the editor
        public void PasteToEditor()
        {
            Bitmap pic = ClipImage.Get();
            if (pic == null) { toast.Pop("Nothing to paste", "Copy an image first — in Chrome: right-click › Copy image", null, "pen", null, 5000); return; }
            try { OpenEditor(pic, null); }
            finally { pic.Dispose(); }   // the editor keeps its own copy
        }

        // Ribbon "Editor" button: the latest capture; if none yet, the newest picture in Sozin Snippets; otherwise pick a file
        public void OpenSnippetEditor()
        {
            if (lastShot != null) { OpenEditor(lastShot, lastShotPath); return; }
            string file = null;
            try
            {
                DateTime best = DateTime.MinValue;
                foreach (string f in Directory.GetFiles(Store.ShotsDir))
                {
                    string ext = Path.GetExtension(f).ToLowerInvariant();
                    if (ext != ".png" && ext != ".jpg" && ext != ".jpeg" && ext != ".bmp") continue;
                    DateTime t = File.GetLastWriteTime(f);
                    if (t > best) { best = t; file = f; }
                }
            }
            catch { }
            if (file == null)
            {
                using (OpenFileDialog d = new OpenFileDialog())
                {
                    d.Title = "Open a screenshot to edit";
                    d.Filter = "Pictures (*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif)|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff|All files (*.*)|*.*";
                    try { d.InitialDirectory = Store.ShotsDir; } catch { }
                    if (d.ShowDialog() != DialogResult.OK) return;
                    file = d.FileName;
                }
            }
            try
            {
                using (FileStream fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (Image im = Image.FromStream(fs))
                using (Bitmap bmp = new Bitmap(im))
                    OpenEditor(bmp, file);
            }
            catch (Exception ex) { toast.Pop("Could not open the editor", ex.Message, null, "pen", null, 8000); }
        }

        void OpenEditor(Bitmap shot, string path)
        {
            Bitmap copy = null;
            try
            {
                try { copy = new Bitmap(shot); }   // the editor owns its own copy
                catch
                {
                    if (path == null || !File.Exists(path)) throw new Exception("That capture is no longer available — take it again.");
                    using (Bitmap fromFile = new Bitmap(path)) copy = new Bitmap(fromFile);   // fall back to the saved file
                }
                Editor ed = new Editor(this, copy, path);
                ed.Show();
                ed.BringUp();
            }
            catch (Exception ex)
            {
                if (copy != null) copy.Dispose();
                toast.Pop("Could not open the editor", ex.Message, null, "pen", null, 8000);
            }
        }

        // Called by the editor after "Save"
        public void EditorSaved(string path, Bitmap result)
        {
            Image thumb = Toast.MakeThumb(result, Theme.D(240), Theme.D(140));
            result.Dispose();
            toast.Pop("Edited snip saved", Path.GetFileName(path) + "  ·  copied  ·  click to open", thumb, "camera", delegate { Open(path); }, 6000);
        }

        void ShowColor(Color c)
        {
            bool fresh = colorWin == null || colorWin.IsDisposed;
            if (fresh) colorWin = new ColorWindow(this);
            colorWin.SetColor(c, true);
            if (fresh || !colorWin.Visible) colorWin.PlaceTopCenter(Theme.D(90));
            colorWin.ShowFront();
            toast.Pop("Color copied", string.Format("#{0:X2}{1:X2}{2:X2}", c.R, c.G, c.B), null, "picker", null, 2500);
        }

        void ShowText(string text)
        {
            bool fresh = textWin == null || textWin.IsDisposed;
            if (fresh) textWin = new TextWindow(this);
            textWin.SetText(text ?? "", null);
            if (fresh || !textWin.Visible) textWin.PlaceTopCenter(Theme.D(90));
            textWin.ShowFront();
        }

        void ExtractText(Bitmap img)
        {
            bool fresh = textWin == null || textWin.IsDisposed;
            if (fresh) textWin = new TextWindow(this);
            textWin.SetBusy();
            if (fresh || !textWin.Visible) textWin.PlaceTopCenter(Theme.D(90));
            textWin.ShowFront();
            TextWindow w = textWin;
            Thread th = new Thread(delegate()
            {
                string text = null, err = null;
                try { text = Ocr.Read(img); }
                catch (Exception ex) { err = ex.Message; }
                finally { img.Dispose(); }
                try { w.BeginInvoke((MethodInvoker)delegate { if (!w.IsDisposed) w.SetText(text ?? "", err); }); } catch { }
            });
            th.IsBackground = true;
            th.Start();
        }

        // ---------------- recording ----------------
        public void ToggleRecord()
        {
            if (rec.Active) { StopRecording(); return; }
            if (starting || overlay != null) return;
            Snip(IsAreaMode(Mode) ? Mode : "full", true);   // choose what to record first
        }

        static bool IsAreaMode(string m) { return m == "full" || m == "window" || m == "ui" || m == "rect"; }

        void StartRecording(Rectangle area, string mode)
        {
            if (starting || rec.Active) return;
            starting = true;
            bool mic = MicOn;
            RecordAreaName = Theme.ModeName(mode).Replace("Free rectangle", "Free select");
            toast.Pop("Starting recording…", RecordAreaName + "  ·  " + area.Width + " × " + area.Height + (mic ? "  ·  with microphone" : ""), null, "record", null, 0);
            Thread t = new Thread(delegate()
            {
                string err = null;
                try
                {
                    FF.Ensure(delegate(string s) { panel.BeginInvoke((MethodInvoker)delegate { toast.Pop("Getting ready to record", s, null, "record", null, 0); }); });
                    rec.Start(mic, area);
                }
                catch (Exception ex) { err = ex.Message; }
                panel.BeginInvoke((MethodInvoker)delegate
                {
                    starting = false;
                    if (err != null) { toast.Pop("Could not start recording", err, null, "record", null, 8000); ShowPanel(); return; }
                    if (!rec.Active) return;   // ffmpeg already quit; its Failed message explains why
                    if (!FillsAScreen(rec.Area)) recFrame.ShowAround(rec.Area);   // outline what's being recorded
                    LiveGlass.Calm = true;   // the recorder needs the machine more than the glass does
                    panel.SetRecording(true);
                    ShowPanel();
                    string sub = mic && !rec.WithMic ? "No microphone found — recording the screen only" : "Stop or pause from the recording ribbon  ·  Tab hides or shows it";
                    toast.Pop("Recording " + RecordAreaName.ToLower(), sub, null, "record", null, 3000);
                });
            });
            t.IsBackground = true;
            t.Start();
        }

        static bool FillsAScreen(Rectangle a)
        {
            foreach (Screen sc in Screen.AllScreens) if (sc.Bounds == a || (Math.Abs(sc.Bounds.Width - a.Width) <= 1 && Math.Abs(sc.Bounds.Height - a.Height) <= 1 && sc.Bounds.Location == a.Location)) return true;
            return false;
        }

        bool pausing;

        public void PauseResumeRecording()
        {
            if (!rec.Active || pausing) return;
            pausing = true;
            bool toPause = !rec.Paused;
            RefreshPanel();
            Thread t = new Thread(delegate()
            {
                string err = null;
                try { if (toPause) rec.Pause(); else rec.Resume(); }
                catch (Exception ex) { err = ex.Message; }
                panel.BeginInvoke((MethodInvoker)delegate
                {
                    pausing = false;
                    recFrame.SetPaused(rec.Paused);
                    RefreshPanel();
                    if (err != null) toast.Pop("Couldn't " + (toPause ? "pause" : "resume"), err, null, "record", null, 6000);
                });
            });
            t.IsBackground = true;
            t.Start();
        }

        public bool RecordBusy { get { return pausing || stopping; } }
        bool stopping;

        void StopRecording()
        {
            if (stopping) return;
            stopping = true;
            EndRecordingUi();
            toast.Pop("Saving recording…", "Finishing the video file", null, "record", null, 0);
            Thread th = new Thread(delegate()
            {
                string file = rec.Stop();
                panel.BeginInvoke((MethodInvoker)delegate
                {
                    stopping = false;
                    RefreshPanel();
                    if (file == null) { toast.Pop("Recording was not saved", "The recorder did not produce a file.", null, "record", null, 8000); return; }
                    AskWhereToSave(file);
                });
            });
            th.IsBackground = true;
            th.Start();
        }

        // After Stop: Windows' Save As window picks where the video goes. Cancel keeps it in Sozin Snippets › Recordings.
        void AskWhereToSave(string file) { AskWhereToSave(file, null); }

        void AskWhereToSave(string file, string problem)
        {
            toast.HideNow();
            string target = null;
            using (Form owner = new Form())
            using (SaveFileDialog d = new SaveFileDialog())
            {
                // a tiny invisible top-most owner, so the dialog opens in front of whatever you were recording
                owner.FormBorderStyle = FormBorderStyle.None; owner.ShowInTaskbar = false; owner.TopMost = true;
                owner.StartPosition = FormStartPosition.Manual; owner.Size = new Size(1, 1); owner.Opacity = 0;
                Rectangle wa = Screen.FromPoint(Cursor.Position).WorkingArea;
                owner.Location = new Point(wa.X + wa.Width / 2, wa.Y + wa.Height / 3);
                owner.Show();
                Native.ForceForeground(owner.Handle);
                d.Title = problem == null ? "Save recording" : "Couldn't save there (" + problem + ") — choose another folder";
                d.Filter = "MP4 video (*.mp4)|*.mp4";
                d.DefaultExt = "mp4";
                d.AddExtension = true;
                d.OverwritePrompt = true;
                d.FileName = Path.GetFileName(file);
                string dir = Store.Get("RecSaveDir", "");
                if (dir.Length == 0 || !Directory.Exists(dir)) dir = Path.GetDirectoryName(file);
                d.InitialDirectory = dir;
                if (d.ShowDialog(owner) == DialogResult.OK) target = d.FileName;
            }
            if (target == null || string.Equals(Path.GetFullPath(target), Path.GetFullPath(file), StringComparison.OrdinalIgnoreCase))
            {
                toast.Pop("Recording saved", (target == null ? "Kept in Sozin Snippets › Recordings  ·  " : "") + Path.GetFileName(file) + "  ·  click to open", null, "record", delegate { Open(file); }, 8000);
                return;
            }
            toast.Pop("Saving recording…", target, null, "record", null, 0);
            Thread mv = new Thread(delegate()
            {
                string err = SaveRecordingAs(file, target);
                panel.BeginInvoke((MethodInvoker)delegate
                {
                    if (err == null)
                    {
                        Store.Set("RecSaveDir", Path.GetDirectoryName(target));
                        toast.Pop("Recording saved", target + "  ·  click to open", null, "record", delegate { Open(target); }, 8000);
                    }
                    else AskWhereToSave(file, err);   // still safe in Recordings; let them pick another folder
                });
            });
            mv.IsBackground = true;
            mv.Start();
        }

        // Puts the finished video at 'target'. A brand-new file is often held for a moment by antivirus or the
        // search indexer, so keep trying for a while; if moving won't work, copy it. Returns null, or why it failed.
        static string SaveRecordingAs(string file, string target)
        {
            Exception last = null;
            for (int attempt = 0; attempt < 40; attempt++)          // up to ~12 seconds
            {
                try
                {
                    string dir = Path.GetDirectoryName(target);
                    if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                    if (File.Exists(target)) File.Delete(target);   // Save As already asked before replacing it
                    if (attempt < 20) File.Move(file, target);      // fast, works across drives too
                    else
                    {
                        File.Copy(file, target, true);
                        try { File.Delete(file); } catch { }        // the copy is what matters
                    }
                    return null;
                }
                catch (Exception ex) { last = ex; }   // busy or denied for now: wait a moment and try again (copying after ~6 s)
                Thread.Sleep(300);
            }
            string why = last == null ? "unknown error" : last.Message;
            if (last is UnauthorizedAccessException)
                why = "Windows won't let Snippet Tool write to that folder. If Windows Security's Controlled folder access is on, allow Snippet Tool there or pick another folder";
            try
            {
                Directory.CreateDirectory(Store.Dir);
                File.AppendAllText(Path.Combine(Store.Dir, "error.log"), DateTime.Now + "  Saving a recording to " + target + " failed:\r\n" + last + "\r\n\r\n");
            }
            catch { }
            return why;
        }

        // Back to the normal ribbon, and take the outline away
        void EndRecordingUi()
        {
            LiveGlass.Calm = false;
            recFrame.Hide();
            panel.SetRecording(false);
            RefreshPanel();
        }

        // ---------------- menus ----------------
        public ContextMenuStrip BuildSettingsMenu(bool forTray)
        {
            ContextMenuStrip m = DarkMenu.Create();
            FillMenu(m, forTray);
            m.Opened += delegate { MenuOpen = true; };
            m.Closed += delegate { MenuOpen = false; panel.BeginInvoke((MethodInvoker)delegate { m.Dispose(); }); };
            m.CreateControl();
            return m;
        }

        void FillMenu(ContextMenuStrip m, bool forTray)
        {
            m.Items.Clear();
            if (forTray)
            {
                DarkMenu.Item(m, "Open capture panel", "camera", delegate { ShowPanel(); }).Font = new Font("Segoe UI Semibold", 10f);
                DarkMenu.Item(m, "Screenshot (whole screen)", "monitor", delegate { Screenshot(); });
                DarkMenu.Item(m, "Snip — " + Theme.ModeName(Mode), Theme.ModeIcon(Mode), delegate { Snip(Mode); });
                if (rec.Active) DarkMenu.Item(m, rec.Paused ? "Resume recording" : "Pause recording", rec.Paused ? "record" : "stop", delegate { PauseResumeRecording(); });
            DarkMenu.Item(m, rec.Active ? "Stop recording" : "Record the screen", rec.Active ? "stop" : "record", delegate { ToggleRecord(); });
                DarkMenu.Item(m, "Color picker", "picker", delegate { Snip("color"); });
                DarkMenu.Item(m, "Text extractor", "textscan", delegate { Snip("text"); });
                DarkMenu.Item(m, "See my captures", "gallery", delegate { OpenCaptures(); });
                m.Items.Add(new ToolStripSeparator());
            }
            ToolStripMenuItem rep = DarkMenu.Item(m, "Use the Print Screen key", null, delegate { SetReplaced(!PrintScreen.Replaced); });
            rep.Checked = PrintScreen.Replaced;

            ToolStripMenuItem opens = DarkMenu.Item(m, "Print Screen opens", "keyboard", null);
            opens.DropDown.Renderer = new DarkMenu();
            opens.DropDown.BackColor = Theme.Header;
            opens.DropDown.HandleCreated += delegate { Native.RoundCorners(opens.DropDown.Handle); Native.ExcludeFromCapture(opens.DropDown.Handle); };
            GlassMenu.Attach(opens.DropDown);
            string cur = Store.Get("PrtScAction", "snip");
            foreach (string[] o in new[] { new[] { "panel", "The capture panel" }, new[] { "snip", "A snip (current snipping area)" }, new[] { "screenshot", "A whole-screen screenshot" } })
            {
                string key = o[0];
                ToolStripMenuItem it = new ToolStripMenuItem(o[1]);
                it.ForeColor = Theme.Text;
                it.Padding = new Padding(0, Theme.D(3), 0, Theme.D(3));
                it.Checked = cur == key;
                it.Click += delegate { Store.Set("PrtScAction", key); };
                opens.DropDownItems.Add(it);
            }

            ToolStripMenuItem thin = DarkMenu.Item(m, "Thin bar at the top of the screen", null, delegate { SetThin(!panel.Thin); });
            thin.Checked = panel.Thin;

            ToolStripMenuItem an = DarkMenu.Item(m, "Window animations", null, delegate { Store.Set("Animations", !Anim.Enabled); });
            an.Checked = Anim.Enabled;

            ToolStripMenuItem auto = DarkMenu.Item(m, "Start with Windows", null, delegate { try { PrintScreen.SetAutoStart(!PrintScreen.AutoStart); } catch { } });
            try { auto.Checked = PrintScreen.AutoStart; } catch { }
            ToolStripMenuItem cp = DarkMenu.Item(m, "Copy captures to the clipboard", null, delegate { Store.Set("Copy", !Store.GetBool("Copy", true)); });
            cp.Checked = Store.GetBool("Copy", true);
            ToolStripMenuItem sv = DarkMenu.Item(m, "Save captures automatically", null, delegate { Store.Set("AutoSave", !Store.GetBool("AutoSave", true)); });
            sv.Checked = Store.GetBool("AutoSave", true);
            m.Items.Add(new ToolStripSeparator());
            if (!forTray) DarkMenu.Item(m, "See my captures", "gallery", delegate { OpenCaptures(); });
            DarkMenu.Item(m, "Paste image to edit  (Ctrl+V)", "pen", delegate { PasteToEditor(); });
            DarkMenu.Item(m, "Check for updates  (v" + Updater.Version + ")", "logo", delegate { CheckForUpdates(); });
            DarkMenu.Item(m, "Exit " + Theme.AppName, "x", delegate { Exit(); });
        }

        void SetThin(bool on)
        {
            Store.Set("ThinBar", on);
            bool wasVisible = panel.Visible;
            panel.SetThin(on);
            if (wasVisible || on) ShowPanel();
        }

        public void OpenCaptures() { Open(Store.ShotsDir); }

        static void Open(string path)
        {
            try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); } catch { }
        }

        void Exit()
        {
            if (overlay != null) overlay.Cancel();
            if (rec.Active) { EndRecordingUi(); rec.Stop(); }
            tray.Visible = false;
            kb.Dispose();
            ExitThread();
        }

        protected override void ExitThreadCore()
        {
            try { tray.Visible = false; tray.Dispose(); } catch { }
            try { kb.Dispose(); } catch { }
            base.ExitThreadCore();
        }

        // A second launch (double-click while running) wakes this instance
        public void ListenForLaunches(EventWaitHandle ev)
        {
            ThreadPool.RegisterWaitForSingleObject(ev, delegate
            {
                try { panel.BeginInvoke((MethodInvoker)Launched); } catch { }
            }, null, -1, false);
        }
    }
}
