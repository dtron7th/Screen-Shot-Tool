// Sozin - X · Snippet Tool — Win32 interop: screen capture, windows, low-level keyboard/mouse hooks, foreground tricks
using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Sozin
{
    static class Native
    {
        // ---- gdi32 / user32 ----
        [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr hwnd, IntPtr hdc);
        [DllImport("gdi32.dll")] public static extern bool BitBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, int rop);
        public const int SRCCOPY = 0x00CC0020, CAPTUREBLT = 0x40000000;

        [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(POINT p);
        [DllImport("user32.dll")] public static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hwnd, out RECT r);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint a, uint b, bool attach);
        [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
        [DllImport("user32.dll")] public static extern bool SetWindowDisplayAffinity(IntPtr hwnd, uint affinity);
        [DllImport("user32.dll")] public static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint key, byte alpha, uint flags);
        [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] public static extern bool ReleaseCapture();
        [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr ctx);
        [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out RECT value, int size);
        [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr hwnd, int index);

        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; public POINT(int x, int y) { X = x; Y = y; } }

        public static void MakeDpiAware()
        {
            try { if (SetProcessDpiAwarenessContext(new IntPtr(-4))) return; } catch { }   // per-monitor v2: real pixels everywhere
            try { SetProcessDPIAware(); } catch { }
        }

        // Rounded Windows 11 corners and a dark frame for borderless windows (ignored on Windows 10)
        public static void RoundCorners(IntPtr hwnd)
        {
            try { int v = 2; DwmSetWindowAttribute(hwnd, 33 /*DWMWA_WINDOW_CORNER_PREFERENCE*/, ref v, 4); } catch { }
            try { int c = 0x003A3A3A; DwmSetWindowAttribute(hwnd, 34 /*DWMWA_BORDER_COLOR*/, ref c, 4); } catch { }
        }

        // Keep our own UI out of screenshots and recordings (Windows 10 2004+)
        public static void ExcludeFromCapture(IntPtr hwnd)
        {
            try { SetWindowDisplayAffinity(hwnd, 0x11 /*WDA_EXCLUDEFROMCAPTURE*/); } catch { }
        }

        // Bring a window to the front even when another app owns the foreground
        public static void ForceForeground(IntPtr hwnd)
        {
            try
            {
                IntPtr fg = GetForegroundWindow();
                uint pid;
                uint fgThread = GetWindowThreadProcessId(fg, out pid);
                uint me = GetCurrentThreadId();
                if (fgThread != 0 && fgThread != me)
                {
                    AttachThreadInput(me, fgThread, true);
                    SetForegroundWindow(hwnd);
                    AttachThreadInput(me, fgThread, false);
                }
                else SetForegroundWindow(hwnd);
            }
            catch { }
        }

        public static void DragWindow(IntPtr hwnd)
        {
            ReleaseCapture();
            SendMessage(hwnd, 0xA1 /*WM_NCLBUTTONDOWN*/, (IntPtr)2 /*HTCAPTION*/, IntPtr.Zero);
        }

        public static Rectangle VirtualScreen { get { return SystemInformation.VirtualScreen; } }

        // Grab a screen rectangle (physical pixels) into a 32bpp bitmap
        public static Bitmap CaptureScreen(Rectangle r)
        {
            Bitmap bmp = new Bitmap(Math.Max(1, r.Width), Math.Max(1, r.Height), PixelFormat.Format32bppRgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                IntPtr dst = g.GetHdc();
                IntPtr src = GetDC(IntPtr.Zero);
                BitBlt(dst, 0, 0, r.Width, r.Height, src, r.X, r.Y, SRCCOPY | CAPTUREBLT);
                ReleaseDC(IntPtr.Zero, src);
                g.ReleaseHdc(dst);
            }
            return bmp;
        }

        // Visible bounds of a top-level window (without the invisible resize border)
        public static Rectangle WindowBounds(IntPtr hwnd)
        {
            RECT r;
            if (DwmGetWindowAttribute(hwnd, 9 /*DWMWA_EXTENDED_FRAME_BOUNDS*/, out r, Marshal.SizeOf(typeof(RECT))) == 0 && r.Right > r.Left)
                return Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
            GetWindowRect(hwnd, out r);
            return Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
        }

        [DllImport("user32.dll")] static extern IntPtr ChildWindowFromPointEx(IntPtr parent, POINT p, uint flags);
        [DllImport("user32.dll")] static extern bool ScreenToClient(IntPtr hwnd, ref POINT p);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr hwnd, System.Text.StringBuilder sb, int max);

        // Win32 child windows under a point, innermost first (panels that are real windows of their own)
        public static System.Collections.Generic.List<Uia.Element> ChildWindowsAt(Point p)
        {
            System.Collections.Generic.List<Uia.Element> list = new System.Collections.Generic.List<Uia.Element>();
            IntPtr h = TopWindowAt(p);
            int guard = 0;
            while (h != IntPtr.Zero && guard++ < 30)
            {
                POINT cp = new POINT(p.X, p.Y);
                ScreenToClient(h, ref cp);
                IntPtr c = ChildWindowFromPointEx(h, cp, 0x1 | 0x4);   // skip invisible + transparent
                if (c == IntPtr.Zero || c == h) break;
                RECT r;
                GetWindowRect(c, out r);
                Uia.Element e = new Uia.Element();
                e.Bounds = Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
                System.Text.StringBuilder sb = new System.Text.StringBuilder(128);
                GetClassName(c, sb, 128);
                e.Kind = "Window"; e.Name = sb.ToString();
                list.Insert(0, e);
                h = c;
            }
            return list;
        }

        [DllImport("user32.dll")] static extern IntPtr GetTopWindow(IntPtr parent);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr hwnd, uint cmd);
        [DllImport("dwmapi.dll", EntryPoint = "DwmGetWindowAttribute")] static extern int DwmGetInt(IntPtr hwnd, int attr, out int value, int size);
        static uint myPid;

        // The top-most real window under a point. Walks the windows front to back and skips the Snippet Tool's own windows
        // (panel, toasts, overlay), hidden or minimised ones, "cloaked" ones on other virtual desktops, and click-through layers.
        
        // The desktop wallpaper or the taskbar rather than an app window
        public static bool IsShell(IntPtr h)
        {
            if (h == IntPtr.Zero) return true;
            System.Text.StringBuilder sb = new System.Text.StringBuilder(64);
            GetClassName(h, sb, 64);
            string c = sb.ToString();
            return c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd" || c == "Shell_SecondaryTrayWnd";
        }

        static string ClassOf(IntPtr h)
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder(64);
            GetClassName(h, sb, 64);
            return sb.ToString();
        }

        public static bool IsTaskbar(IntPtr h)
        {
            if (h == IntPtr.Zero) return false;
            string c = ClassOf(h);
            return c == "Shell_TrayWnd" || c == "Shell_SecondaryTrayWnd";
        }

        public static bool IsDesktop(IntPtr h)
        {
            if (h == IntPtr.Zero) return false;
            string c = ClassOf(h);
            return c == "Progman" || c == "WorkerW";
        }

        // A window's area without the taskbar: trimmed to the usable area of the screen it's mostly on
        public static Rectangle WindowArea(IntPtr h)
        {
            Rectangle r = WindowBounds(h);
            Screen best = null; long most = -1;
            foreach (Screen sc in Screen.AllScreens)
            {
                Rectangle i = Rectangle.Intersect(r, sc.Bounds);
                long a = i.IsEmpty ? 0 : (long)i.Width * i.Height;
                if (a > most) { most = a; best = sc; }
            }
            if (best != null) r.Intersect(best.WorkingArea);
            return r;
        }

        // A window that can be snipped: visible, not minimised, not one of our temporary windows
        public static bool IsSnippable(IntPtr h)
        {
            if (h == IntPtr.Zero || !IsWindowVisible(h) || IsIconic(h) || IsShell(h)) return false;
            if (myPid == 0) using (Process me = Process.GetCurrentProcess()) myPid = (uint)me.Id;
            uint pid;
            GetWindowThreadProcessId(h, out pid);
            int ex = GetWindowLong(h, -20);
            if (pid == myPid && (ex & 0x80) != 0) return false;
            Rectangle r = WindowBounds(h);
            return r.Width >= 4 && r.Height >= 4;
        }

        public static IntPtr TopWindowAt(Point p)
        {
            if (myPid == 0) using (Process me = Process.GetCurrentProcess()) myPid = (uint)me.Id;
            for (IntPtr h = GetTopWindow(IntPtr.Zero); h != IntPtr.Zero; h = GetWindow(h, 2 /*GW_HWNDNEXT*/))
            {
                if (!IsWindowVisible(h) || IsIconic(h)) continue;
                uint pid;
                GetWindowThreadProcessId(h, out pid);
                int ex = GetWindowLong(h, -20 /*GWL_EXSTYLE*/);
                if (pid == myPid && (ex & 0x80 /*WS_EX_TOOLWINDOW*/) != 0) continue;   // our panel, previews, snip screen (the editor can still be snipped)
                if ((ex & 0x20) != 0 && (ex & 0x80000) != 0) continue;          // transparent layered overlays (other apps' too)
                int cloaked;
                if (DwmGetInt(h, 14 /*DWMWA_CLOAKED*/, out cloaked, 4) == 0 && cloaked != 0) continue;
                Rectangle r = WindowBounds(h);
                if (r.Width < 4 || r.Height < 4 || !r.Contains(p)) continue;
                return h;
            }
            IntPtr w = WindowFromPoint(new POINT(p.X, p.Y));   // fallback
            if (w == IntPtr.Zero) return w;
            IntPtr root = GetAncestor(w, 2 /*GA_ROOT*/);
            return root == IntPtr.Zero ? w : root;
        }

        // ---- low-level hooks ----
        public delegate IntPtr HookProc(int code, IntPtr w, IntPtr l);
        [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetWindowsHookEx(int id, HookProc proc, IntPtr mod, uint thread);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr w, IntPtr l);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);

        [StructLayout(LayoutKind.Sequential)] public struct KBDLLHOOKSTRUCT { public uint vkCode, scanCode, flags, time; public IntPtr extra; }
        [StructLayout(LayoutKind.Sequential)] public struct MSLLHOOKSTRUCT { public POINT pt; public int mouseData; public uint flags, time; public IntPtr extra; }

        public const int WM_KEYDOWN = 0x100, WM_KEYUP = 0x101, WM_SYSKEYDOWN = 0x104, WM_SYSKEYUP = 0x105;
        public const int WM_MOUSEMOVE = 0x200, WM_LBUTTONDOWN = 0x201, WM_LBUTTONUP = 0x202, WM_RBUTTONDOWN = 0x204, WM_RBUTTONUP = 0x205, WM_MOUSEWHEEL = 0x20A;

        // Keyboard: return true from the callback to swallow the key
        public sealed class KeyboardHook : IDisposable
        {
            IntPtr hook;
            readonly HookProc proc;
            public Func<int, bool, bool> OnKey;   // (vk, down) -> swallow?
            public KeyboardHook()
            {
                proc = Callback;
                using (Process p = Process.GetCurrentProcess())
                    hook = SetWindowsHookEx(13 /*WH_KEYBOARD_LL*/, proc, GetModuleHandle(p.MainModule.ModuleName), 0);
            }
            public bool Active { get { return hook != IntPtr.Zero; } }
            IntPtr Callback(int code, IntPtr w, IntPtr l)
            {
                if (code >= 0 && OnKey != null)
                {
                    KBDLLHOOKSTRUCT k = (KBDLLHOOKSTRUCT)Marshal.PtrToStructure(l, typeof(KBDLLHOOKSTRUCT));
                    bool injected = (k.flags & 0x10) != 0;
                    int msg = w.ToInt32();
                    bool down = msg == WM_KEYDOWN || msg == WM_SYSKEYDOWN;
                    try { if (!injected && OnKey((int)k.vkCode, down)) return (IntPtr)1; } catch { }
                }
                return CallNextHookEx(hook, code, w, l);
            }
            public void Dispose() { if (hook != IntPtr.Zero) { UnhookWindowsHookEx(hook); hook = IntPtr.Zero; } }
        }

        // Mouse: return true to swallow the event (used while picking a window or toolbar)
        public sealed class MouseHook : IDisposable
        {
            IntPtr hook;
            readonly HookProc proc;
            public Func<int, Point, int, bool> OnMouse;   // (msg, point, wheelDelta) -> swallow?
            public MouseHook()
            {
                proc = Callback;
                using (Process p = Process.GetCurrentProcess())
                    hook = SetWindowsHookEx(14 /*WH_MOUSE_LL*/, proc, GetModuleHandle(p.MainModule.ModuleName), 0);
            }
            IntPtr Callback(int code, IntPtr w, IntPtr l)
            {
                if (code >= 0 && OnMouse != null)
                {
                    MSLLHOOKSTRUCT m = (MSLLHOOKSTRUCT)Marshal.PtrToStructure(l, typeof(MSLLHOOKSTRUCT));
                    int delta = (short)((m.mouseData >> 16) & 0xffff);
                    try { if (OnMouse(w.ToInt32(), new Point(m.pt.X, m.pt.Y), delta)) return (IntPtr)1; } catch { }
                }
                return CallNextHookEx(hook, code, w, l);
            }
            public void Dispose() { if (hook != IntPtr.Zero) { UnhookWindowsHookEx(hook); hook = IntPtr.Zero; } }
        }
    }

    // UI Automation through reflection (UIAutomationClient ships with every .NET Framework 4 install).
    // Used by the "Individual toolbar" snip to find the toolbar / control under the mouse.
    static class Uia
    {
        static bool tried, ok;
        static Type tAE, tPoint, tWalker;
        static System.Reflection.MethodInfo fromPoint, getParent;
        static object walker, root;

        public class Element { public Rectangle Bounds; public string Kind; public string Name; }

        static bool Init()
        {
            if (tried) return ok;
            tried = true;
            try
            {
                const string tail = ", Version=4.0.0.0, Culture=neutral, PublicKeyToken=31bf3856ad364e35";
                System.Reflection.Assembly ua = System.Reflection.Assembly.Load("UIAutomationClient" + tail);
                System.Reflection.Assembly wb = System.Reflection.Assembly.Load("WindowsBase" + tail);
                tAE = ua.GetType("System.Windows.Automation.AutomationElement");
                tWalker = ua.GetType("System.Windows.Automation.TreeWalker");
                tPoint = wb.GetType("System.Windows.Point");
                fromPoint = tAE.GetMethod("FromPoint");
                walker = tWalker.GetField("ControlViewWalker").GetValue(null);
                getParent = tWalker.GetMethod("GetParent", new[] { tAE });
                root = tAE.GetProperty("RootElement").GetValue(null, null);
                ok = true;
            }
            catch { ok = false; }
            return ok;
        }

        // The chain of elements under a point, innermost first, up to (and including) the top-level window
        public static System.Collections.Generic.List<Element> ChainAt(Point p)
        {
            System.Collections.Generic.List<Element> list = new System.Collections.Generic.List<Element>();
            if (!Init()) return list;
            object el = fromPoint.Invoke(null, new[] { Activator.CreateInstance(tPoint, (double)p.X, (double)p.Y) });
            int guard = 0;
            while (el != null && guard++ < 40)
            {
                if (el.Equals(root)) break;
                object cur = tAE.GetProperty("Current").GetValue(el, null);
                Type ct = cur.GetType();
                object rect = ct.GetProperty("BoundingRectangle").GetValue(cur, null);
                Type rt = rect.GetType();
                bool empty = (bool)rt.GetProperty("IsEmpty").GetValue(rect, null);
                if (!empty)
                {
                    double x = (double)rt.GetProperty("X").GetValue(rect, null), y = (double)rt.GetProperty("Y").GetValue(rect, null);
                    double w = (double)rt.GetProperty("Width").GetValue(rect, null), h = (double)rt.GetProperty("Height").GetValue(rect, null);
                    if (w >= 2 && h >= 2 && !double.IsInfinity(w))
                    {
                        Element e = new Element();
                        e.Bounds = new Rectangle((int)Math.Round(x), (int)Math.Round(y), (int)Math.Round(w), (int)Math.Round(h));
                        object ctl = ct.GetProperty("ControlType").GetValue(cur, null);
                        string prog = ctl == null ? "" : (string)ctl.GetType().GetProperty("ProgrammaticName").GetValue(ctl, null);
                        e.Kind = prog.Replace("ControlType.", "");
                        e.Name = (string)ct.GetProperty("Name").GetValue(cur, null) ?? "";
                        if (list.Count == 0 || list[list.Count - 1].Bounds != e.Bounds) list.Add(e);
                    }
                }
                el = getParent.Invoke(walker, new[] { el });
            }
            return list;
        }
    }
}
