// Sozin - X · Snippet Tool — settings, save folders, and the Print Screen takeover (registry)
using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Win32;

namespace Sozin
{
    static class Store
    {
        public static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Theme.AppName);
        static readonly string File_ = Path.Combine(Dir, "settings.ini");
        static readonly Dictionary<string, string> values = new Dictionary<string, string>();

        public static string ShotsDir
        {
            get { string d = Get("ShotsDir", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Sozin Snippets")); Directory.CreateDirectory(d); return d; }
        }
        public static string VideosDir
        {
            get { string d = Path.Combine(ShotsDir, "Recordings"); Directory.CreateDirectory(d); return d; }
        }

        public static void Load()
        {
            try
            {
                if (!File.Exists(File_)) return;
                foreach (string line in File.ReadAllLines(File_))
                {
                    int i = line.IndexOf('=');
                    if (i > 0) values[line.Substring(0, i).Trim()] = line.Substring(i + 1);
                }
            }
            catch { }
        }

        public static void Save()
        {
            try
            {
                Directory.CreateDirectory(Dir);
                List<string> lines = new List<string>();
                foreach (KeyValuePair<string, string> kv in values) lines.Add(kv.Key + "=" + kv.Value);
                File.WriteAllLines(File_, lines.ToArray());
            }
            catch { }
        }

        public static string Get(string key, string def) { string v; return values.TryGetValue(key, out v) ? v : def; }
        public static bool GetBool(string key, bool def) { string v = Get(key, null); return v == null ? def : v == "1"; }
        public static int GetInt(string key, int def) { int v; return int.TryParse(Get(key, ""), out v) ? v : def; }
        public static void Set(string key, string v) { values[key] = v; Save(); }
        public static void Set(string key, bool v) { Set(key, v ? "1" : "0"); }
        public static void Set(string key, int v) { Set(key, v.ToString()); }

        public static string NewShotPath(string prefix)
        {
            string name = prefix + " " + DateTime.Now.ToString("yyyy-MM-dd HHmmss");
            string p = Path.Combine(ShotsDir, name + ".png");
            int n = 2;
            while (File.Exists(p)) p = Path.Combine(ShotsDir, name + " (" + (n++) + ").png");
            return p;
        }
    }

    // Takes over (or gives back) the Print Screen key from the Windows Snipping Tool.
    static class PrintScreen
    {
        const string KbKey = @"Control Panel\Keyboard";
        const string KbValue = "PrintScreenKeyForSnippingEnabled";
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        public static bool Replaced { get { return Store.GetBool("Replaced", false); } }

        public static void Replace()
        {
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(KbKey))
            {
                object prev = k.GetValue(KbValue);
                if (!Replaced) Store.Set("PrevSnippingKey", prev == null ? "" : prev.ToString());
                k.SetValue(KbValue, 0, RegistryValueKind.DWord);   // Windows stops opening its own capture tool on Print Screen
            }
            SetAutoStart(true);
            Store.Set("Replaced", true);
        }

        public static void Restore()
        {
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(KbKey))
            {
                string prev = Store.Get("PrevSnippingKey", "1");
                int v;
                if (prev == "") k.DeleteValue(KbValue, false);
                else k.SetValue(KbValue, int.TryParse(prev, out v) ? v : 1, RegistryValueKind.DWord);
            }
            SetAutoStart(false);
            Store.Set("Replaced", false);
        }

        public static bool AutoStart
        {
            get
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey))
                    return k != null && k.GetValue(Theme.AppName) != null;
            }
        }

        public static void SetAutoStart(bool on)
        {
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (on) k.SetValue(Theme.AppName, "\"" + System.Windows.Forms.Application.ExecutablePath + "\" --tray");
                else k.DeleteValue(Theme.AppName, false);
            }
        }
    }
}
