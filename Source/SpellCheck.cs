// Sozin - X · Snippet Tool — spell checking with the checker built into Windows 8/10/11 (the same one Edge and Word use).
//   SpellCheck  : finds mistakes, suggestions, add to dictionary, ignore (cached; quietly off if Windows has none)
//   SpellBox    : a typing box with Windows' red squiggles and a right-click menu of suggestions
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Windows.Forms;

namespace Sozin
{
    // ---------------- Windows Spell Checking API (COM) ----------------
    [ComImport, Guid("8E018A9D-2415-4677-BF08-794EA61F94BB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISpellCheckerFactory
    {
        IEnumString SupportedLanguages { get; }
        [return: MarshalAs(UnmanagedType.Bool)] bool IsSupported([MarshalAs(UnmanagedType.LPWStr)] string languageTag);
        ISpellChecker CreateSpellChecker([MarshalAs(UnmanagedType.LPWStr)] string languageTag);
    }

    [ComImport, Guid("B6FD0B71-E2BC-4653-8D05-F197E412770B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISpellChecker
    {
        string LanguageTag { [return: MarshalAs(UnmanagedType.LPWStr)] get; }
        IEnumSpellingError Check([MarshalAs(UnmanagedType.LPWStr)] string text);
        IEnumString Suggest([MarshalAs(UnmanagedType.LPWStr)] string word);
        void Add([MarshalAs(UnmanagedType.LPWStr)] string word);
        void Ignore([MarshalAs(UnmanagedType.LPWStr)] string word);
    }

    [ComImport, Guid("803E3BD4-2828-4410-8290-418D1D73C762"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IEnumSpellingError
    {
        ISpellingError Next();   // null when there are no more
    }

    [ComImport, Guid("B7C82D61-FBE8-4B47-9B27-6C0D2E0DE0A3"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISpellingError
    {
        uint StartIndex { get; }
        uint Length { get; }
        int CorrectiveAction { get; }   // 0 none, 1 get suggestions, 2 replace, 3 delete (repeated word)
        string Replacement { [return: MarshalAs(UnmanagedType.LPWStr)] get; }
    }

    static class SpellCheck
    {
        public struct Mistake { public int Start, Length; public string Replacement; }

        static ISpellChecker checker;
        static bool tried;
        static readonly Dictionary<string, List<Mistake>> cache = new Dictionary<string, List<Mistake>>();

        public static bool Available { get { Init(); return checker != null; } }

        static void Init()
        {
            if (tried) return;
            tried = true;
            try
            {
                Type t = Type.GetTypeFromCLSID(new Guid("7AB36653-1796-484B-BDFA-E74F1DB7C1DC"), false);
                if (t == null) return;
                ISpellCheckerFactory f = (ISpellCheckerFactory)Activator.CreateInstance(t);
                foreach (string lang in new[] { CultureInfo.CurrentUICulture.Name, CultureInfo.CurrentCulture.Name, "en-US", "en-GB" })
                    if (!string.IsNullOrEmpty(lang) && f.IsSupported(lang)) { checker = f.CreateSpellChecker(lang); break; }
            }
            catch { checker = null; }
        }

        // Misspelled words in the text (positions are character indexes)
        public static List<Mistake> Mistakes(string text)
        {
            List<Mistake> list;
            if (string.IsNullOrEmpty(text) || !Available) return new List<Mistake>();
            if (cache.TryGetValue(text, out list)) return list;
            list = new List<Mistake>();
            try
            {
                IEnumSpellingError errs = checker.Check(text);
                for (int guard = 0; guard < 500; guard++)
                {
                    ISpellingError e = errs.Next();
                    if (e == null) break;
                    if (e.CorrectiveAction != 0)
                    {
                        Mistake m = new Mistake();
                        m.Start = (int)e.StartIndex; m.Length = (int)e.Length;
                        try { m.Replacement = e.Replacement; } catch { }
                        if (m.Start >= 0 && m.Length > 0 && m.Start + m.Length <= text.Length) list.Add(m);
                    }
                    Release(e);
                }
                Release(errs);
            }
            catch { }
            if (cache.Count > 400) cache.Clear();
            cache[text] = list;
            return list;
        }

        public static List<string> Suggest(string word, int max)
        {
            List<string> outp = new List<string>();
            if (!Available || string.IsNullOrEmpty(word)) return outp;
            try
            {
                IEnumString en = checker.Suggest(word);
                string[] one = new string[1];
                while (outp.Count < max && en.Next(1, one, IntPtr.Zero) == 0) outp.Add(one[0]);
                Release(en);
            }
            catch { }
            return outp;
        }

        static void Release(object o) { try { if (o != null && Marshal.IsComObject(o)) Marshal.ReleaseComObject(o); } catch { } }

        public static void Add(string word) { try { if (Available) checker.Add(word); } catch { } cache.Clear(); }
        public static void Ignore(string word) { try { if (Available) checker.Ignore(word); } catch { } cache.Clear(); }

        // The mistake that covers a character position, if any
        public static bool MistakeAt(string text, int index, out Mistake hit)
        {
            foreach (Mistake m in Mistakes(text))
                if (index >= m.Start && index <= m.Start + m.Length) { hit = m; return true; }
            hit = new Mistake();
            return false;
        }
    }

    // ---------------- typing box with Windows' red squiggles ----------------
    class SpellBox : RichTextBox
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr LoadLibrary(string name);
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        static bool triedLib, haveRichEdit5;

        public SpellBox()
        {
            DetectUrls = false;
            WordWrap = false;
            ScrollBars = RichTextBoxScrollBars.None;
            BorderStyle = BorderStyle.None;
            ShortcutsEnabled = true;
        }

        // The newer RichEdit (msftedit.dll) is the one that can spell check
        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                if (!triedLib)
                {
                    triedLib = true;
                    try { haveRichEdit5 = LoadLibrary("msftedit.dll") != IntPtr.Zero; } catch { haveRichEdit5 = false; }
                }
                if (haveRichEdit5) cp.ClassName = "RICHEDIT50W";
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                const int EM_SETLANGOPTIONS = 0x0400 + 120, EM_GETLANGOPTIONS = 0x0400 + 121, EM_SETEDITSTYLE = 0x0400 + 204;
                const int IMF_SPELLCHECKING = 0x0800, SES_USECTF = 0x00010000;
                int opts = SendMessage(Handle, EM_GETLANGOPTIONS, IntPtr.Zero, IntPtr.Zero).ToInt32();
                SendMessage(Handle, EM_SETLANGOPTIONS, IntPtr.Zero, (IntPtr)(opts | IMF_SPELLCHECKING));
                SendMessage(Handle, EM_SETEDITSTYLE, (IntPtr)SES_USECTF, (IntPtr)SES_USECTF);
            }
            catch { }
        }

        // Paste as plain text (no fonts or colours from other apps)
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == (Keys.Control | Keys.V) || keyData == (Keys.Shift | Keys.Insert))
            {
                if (Clipboard.ContainsText()) SelectedText = Clipboard.GetText().Replace("\r\n", "\n").Replace("\n", Multiline ? "\n" : " ");
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Right) ShowMenu(e.Location);
        }

        void ShowMenu(Point at)
        {
            ContextMenuStrip m = DarkMenu.Create();
            int idx = GetCharIndexFromPosition(at);
            string text = Text;
            SpellCheck.Mistake hit;
            if (SpellCheck.MistakeAt(text, idx, out hit))
            {
                string word = text.Substring(hit.Start, hit.Length);
                List<string> sug = SpellCheck.Suggest(word, 6);
                if (!string.IsNullOrEmpty(hit.Replacement) && !sug.Contains(hit.Replacement)) sug.Insert(0, hit.Replacement);
                if (sug.Count == 0) { ToolStripMenuItem none = DarkMenu.Item(m, "No suggestions", null, null); none.Enabled = false; }
                foreach (string s in sug)
                {
                    string rep = s;
                    ToolStripMenuItem it = DarkMenu.Item(m, rep, null, delegate { Replace(hit.Start, hit.Length, rep); });
                    it.Font = new Font("Segoe UI Semibold", 10f);
                }
                m.Items.Add(new ToolStripSeparator());
                DarkMenu.Item(m, "Add \"" + word + "\" to dictionary", "check", delegate { SpellCheck.Add(word); Refresh_(); });
                DarkMenu.Item(m, "Ignore", null, delegate { SpellCheck.Ignore(word); Refresh_(); });
                m.Items.Add(new ToolStripSeparator());
            }
            DarkMenu.Item(m, "Cut", null, delegate { Cut(); }).Enabled = SelectionLength > 0;
            DarkMenu.Item(m, "Copy", "copy", delegate { Copy(); }).Enabled = SelectionLength > 0;
            DarkMenu.Item(m, "Paste", null, delegate { if (Clipboard.ContainsText()) SelectedText = Clipboard.GetText(); }).Enabled = Clipboard.ContainsText();
            DarkMenu.Item(m, "Select all", null, delegate { SelectAll(); });
            m.Closed += delegate { BeginInvoke((MethodInvoker)delegate { m.Dispose(); }); };
            m.Show(this, at);
        }

        void Replace(int start, int length, string with)
        {
            if (start < 0 || start + length > Text.Length) return;
            Select(start, length);
            SelectedText = with;
            Focus();
        }

        // Re-check after adding or ignoring a word (RichEdit re-scans on edit)
        void Refresh_()
        {
            int s = SelectionStart, l = SelectionLength;
            string t = Text;
            Text = t;
            Select(s, l);
            Invalidate();
            Focus();
        }
    }
}
