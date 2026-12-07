// DemoInk: live screen annotation for Windows demos.
// Draws on a transparent, click-through overlay on top of the live desktop.
// No screenshot, no keyboard or mouse hooks, no network, no registry, no admin.
// Build with the csc.exe that ships with Windows (see build.cmd). Keep source C# 5.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace DemoInk
{
    static class Native
    {
        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X; public int Y; }
        [StructLayout(LayoutKind.Sequential)] public struct SIZE { public int W; public int H; }
        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L; public int T; public int R; public int B; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        public struct BLENDFUNCTION { public byte Op; public byte Flags; public byte Alpha; public byte Format; }
        [StructLayout(LayoutKind.Sequential)]
        public struct BITMAPINFO
        {
            public int Size; public int Width; public int Height; public short Planes; public short BitCount;
            public int Compression; public int SizeImage; public int XPpm; public int YPpm; public int ClrUsed; public int ClrImportant;
            public uint Colors;
        }
        [StructLayout(LayoutKind.Sequential)]
        public struct ULWINFO
        {
            public int cbSize; public IntPtr hdcDst; public IntPtr pptDst; public IntPtr psize; public IntPtr hdcSrc;
            public IntPtr pptSrc; public int crKey; public IntPtr pblend; public int dwFlags; public IntPtr prcDirty;
        }

        [DllImport("user32.dll", SetLastError = true)] public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint mods, uint vk);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr hWnd, int id);
        [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vk);
        [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr hWnd, int index);
        [DllImport("user32.dll")] public static extern int SetWindowLong(IntPtr hWnd, int index, int value);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int cmd);
        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UpdateLayeredWindow(IntPtr hWnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize, IntPtr hdcSrc, ref POINT pptSrc, int crKey, ref BLENDFUNCTION blend, int flags);
        [DllImport("user32.dll", SetLastError = true)] public static extern bool UpdateLayeredWindowIndirect(IntPtr hWnd, ref ULWINFO info);
        [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr hWnd, IntPtr hdc);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr hdc);
        [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr hdc);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFO bmi, uint usage, out IntPtr bits, IntPtr section, uint offset);
        [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
        [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr obj);
        [DllImport("user32.dll")] public static extern IntPtr SetCapture(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern bool ReleaseCapture();
        [DllImport("user32.dll")] public static extern IntPtr SetCursor(IntPtr cursor);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr hWnd);
        [StructLayout(LayoutKind.Sequential)] public struct MSG { public IntPtr hwnd; public int message; public IntPtr wParam; public IntPtr lParam; public int time; public int ptX; public int ptY; }
        [DllImport("user32.dll")] public static extern bool TranslateMessage(ref MSG msg);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int RegisterWindowMessage(string name);
        [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hWnd, int msg, IntPtr w, IntPtr l);
        public static readonly int ShowSettingsMsg = RegisterWindowMessage("DemoInk.ShowSettings");
        [DllImport("user32.dll")] public static extern bool AllowSetForegroundWindow(int pid);
        [DllImport("user32.dll")] public static extern IntPtr GetFocus();
        [DllImport("user32.dll")] public static extern IntPtr SetFocus(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr icon);
        [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT pt);
        [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr ctx);
        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();

        public const int GWL_EXSTYLE = -20;
        public const int WS_POPUP = unchecked((int)0x80000000);
        public const int WS_EX_TOPMOST = 0x8, WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_LAYERED = 0x80000, WS_EX_NOACTIVATE = 0x8000000;
        public const uint SWP_NOSIZE = 1, SWP_NOMOVE = 2, SWP_NOACTIVATE = 0x10, SWP_FRAMECHANGED = 0x20;
        public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        public const uint MOD_ALT = 1, MOD_CONTROL = 2, MOD_SHIFT = 4, MOD_WIN = 8, MOD_NOREPEAT = 0x4000;
        public const int VK_SHIFT = 0x10, VK_CONTROL = 0x11, VK_ESCAPE = 0x1B, VK_UP = 0x26, VK_DOWN = 0x28;

        public static bool IsDown(int vk) { return (GetAsyncKeyState(vk) & 0x8000) != 0; }
    }

    // The end-of-timer sounds are generated here, so there are no audio files to ship.
    static class Sounds
    {
        static System.Media.SoundPlayer player;
        static MemoryStream stream;

        public static void Play(string kind)
        {
            try
            {
                if (kind == "none") return;
                if (kind == "windows") { System.Media.SystemSounds.Asterisk.Play(); return; }
                byte[] wav = Build(kind);
                if (player != null) { player.Stop(); player.Dispose(); }
                if (stream != null) stream.Dispose();
                stream = new MemoryStream(wav);
                player = new System.Media.SoundPlayer(stream);
                player.Play();
            }
            catch (Exception ex) { Log.Write("Sound: " + ex.Message); }
        }

        // One struck note: a fundamental plus a few quieter partials, fading out.
        static void Note(double[] buf, int rate, double start, double freq, double length, double gain, double[] partials, double[] weights)
        {
            int from = (int)(start * rate), n = (int)(length * rate);
            for (int i = 0; i < n && from + i < buf.Length; i++)
            {
                double t = i / (double)rate;
                double env = Math.Exp(-t * 4.2 / length) * Math.Min(1.0, t / 0.006);
                double v = 0;
                for (int k = 0; k < partials.Length; k++) v += weights[k] * Math.Sin(2 * Math.PI * freq * partials[k] * t) * Math.Exp(-t * k * 1.6);
                buf[from + i] += v * env * gain;
            }
        }

        static byte[] Build(string kind)
        {
            const int rate = 44100;
            double seconds = kind == "beeps" ? 1.1 : kind == "bell" ? 2.6 : 2.4;
            double[] buf = new double[(int)(seconds * rate)];
            if (kind == "bell")
            {
                Note(buf, rate, 0, 587.33, 2.6, 0.5, new double[] { 1, 2.0, 2.76, 5.4 }, new double[] { 1, 0.45, 0.3, 0.12 });
            }
            else if (kind == "beeps")
            {
                for (int i = 0; i < 3; i++) Note(buf, rate, i * 0.3, 880, 0.22, 0.45, new double[] { 1, 2 }, new double[] { 1, 0.2 });
            }
            else
            {
                // A soft three-note rise: E, G sharp, B, then the E above.
                double[] freqs = { 659.25, 830.61, 987.77, 1318.51 };
                for (int i = 0; i < freqs.Length; i++)
                    Note(buf, rate, i * 0.17, freqs[i], 1.7, 0.34, new double[] { 1, 2, 3 }, new double[] { 1, 0.28, 0.08 });
            }
            double peak = 0.0001;
            for (int i = 0; i < buf.Length; i++) if (Math.Abs(buf[i]) > peak) peak = Math.Abs(buf[i]);
            double scale = 0.8 / Math.Max(peak, 0.8);
            int bytes = buf.Length * 2;
            MemoryStream ms = new MemoryStream(44 + bytes);
            BinaryWriter w = new BinaryWriter(ms);
            w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + bytes); w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
            w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
            w.Write(Encoding.ASCII.GetBytes("data")); w.Write(bytes);
            for (int i = 0; i < buf.Length; i++) w.Write((short)(Math.Max(-1.0, Math.Min(1.0, buf[i] * scale)) * 32000));
            w.Flush();
            return ms.ToArray();
        }
    }

    // Where settings, timer image and log live: %AppData%\DemoInk, or next to the exe if that is not writable.
    static class Paths
    {
        static string dir;
        public static string Dir { get { if (dir == null) dir = Resolve(); return dir; } }

        static string Resolve()
        {
            string exe = AppDomain.CurrentDomain.BaseDirectory;
            try
            {
                string d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DemoInk");
                Directory.CreateDirectory(d);
                string probe = Path.Combine(d, "write-test.tmp");
                File.WriteAllText(probe, "x");
                File.Delete(probe);
                Migrate(exe, d);
                return d;
            }
            catch { return exe; }
        }

        // First run from the new location: pick up what the older versions kept next to the exe (copied, not moved).
        static void Migrate(string from, string to)
        {
            try
            {
                if (string.Compare(Path.GetFullPath(from).TrimEnd('\\'), Path.GetFullPath(to).TrimEnd('\\'), true) == 0) return;
                if (File.Exists(Path.Combine(to, "DemoInk.ini"))) return;
                List<string> names = new List<string>();
                names.Add("DemoInk.ini");
                foreach (string f in Directory.GetFiles(from, "DemoInk-timer-image.*")) names.Add(Path.GetFileName(f));
                for (int i = 0; i < names.Count; i++)
                {
                    string src = Path.Combine(from, names[i]), dst = Path.Combine(to, names[i]);
                    if (File.Exists(src) && !File.Exists(dst)) File.Copy(src, dst);
                }
            }
            catch { }
        }

        public static string File_(string name) { return Path.Combine(Dir, name); }

        // Write a temp file, then swap it in, so a crash mid-write cannot leave a truncated file.
        public static void WriteAtomic(string path, string text)
        {
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, text);
            if (File.Exists(path)) File.Replace(tmp, path, null); else File.Move(tmp, path);
        }
    }

    static class Log
    {
        static string path = MakePath();

        static string MakePath()
        {
            string p = Paths.File_("DemoInk-log.txt");
            try
            {
                FileInfo fi = new FileInfo(p);
                if (fi.Exists && fi.Length > 256 * 1024)
                {
                    string old = p + ".old";
                    if (File.Exists(old)) File.Delete(old);
                    File.Move(p, old);
                }
            }
            catch { }
            return p;
        }

        public static void Write(string msg)
        {
            try { File.AppendAllText(path, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + msg + Environment.NewLine); }
            catch { }
        }
    }

    enum Tool { Pen, Line, Arrow, Rect, Ellipse, Text, Eraser }
    enum Board { None, White, Black }
    // Off: not drawing. On: draw mode stays on until Esc or right-click. Hold: a draw hotkey is still physically down.
    enum DrawMode { Off, On, Hold }

    class Shape
    {
        public Tool Kind;
        public Color Color;
        public float Width;
        public List<Point> Pts = new List<Point>();
        public string Text = "";
        public float FontSize;
        public long FadeAt;          // ms timestamp when fade starts, 0 = never
        public float Alpha = 1f;
        public int FadeMs;           // length of the fade, 0 = the usual
        public Shape Raw;            // the hand-drawn stroke this clean shape replaced, for undo

        // Bounds and the point array are cached. The cache key is what can change after creation:
        // point count, first and last point (a dragged shape moves its second point), width, text, font.
        Rectangle bCache; bool bValid; Tool bKind; int bCount; Point bFirst, bLast; float bWidth, bFont; string bText, bFontName;
        Point[] arr; int arrCount;

        public Point[] PtArray()
        {
            if (arr == null || arrCount != Pts.Count) { arr = Pts.ToArray(); arrCount = Pts.Count; }
            return arr;
        }

        public Rectangle Bounds(Overlay o)
        {
            int n = Pts.Count;
            Point first = n > 0 ? Pts[0] : Point.Empty, last = n > 0 ? Pts[n - 1] : Point.Empty;
            string fn = Kind == Tool.Text ? o.Cfg.FontName : null;
            if (bValid && bKind == Kind && bCount == n && bFirst == first && bLast == last && bWidth == Width && bFont == FontSize && bText == Text && bFontName == fn)
                return bCache;
            Rectangle r = Compute(o);
            bCache = r; bValid = true; bKind = Kind; bCount = n; bFirst = first; bLast = last; bWidth = Width; bFont = FontSize; bText = Text; bFontName = fn;
            return r;
        }

        Rectangle Compute(Overlay o)
        {
            if (Kind == Tool.Text) return o.TextBounds(this);
            if (Pts.Count == 0) return Rectangle.Empty;
            int l = int.MaxValue, t = int.MaxValue, r = int.MinValue, b = int.MinValue;
            for (int i = 0; i < Pts.Count; i++)
            {
                Point p = Pts[i];
                if (p.X < l) l = p.X; if (p.X > r) r = p.X;
                if (p.Y < t) t = p.Y; if (p.Y > b) b = p.Y;
            }
            // Half the pen width plus room for anti-aliasing. Arrows keep the large pad for their heads.
            int pad = Kind == Tool.Arrow ? (int)(Width * 5) + 8 : (int)Math.Ceiling(Width / 2f) + 2;
            return Rectangle.FromLTRB(l - pad, t - pad, r + pad, b + pad);
        }
    }

    // Turns a rough hand-drawn stroke into a clean line, arrow, rectangle or ellipse.
    // Fit returns false when the stroke does not look enough like any of them, so it stays as drawn.
    static class ShapeFit
    {
        const int N = 64;

        public static bool Fit(List<Point> raw, out Tool kind, out Point a, out Point b)
        {
            kind = Tool.Pen; a = Point.Empty; b = Point.Empty;
            if (raw.Count < 4) return false;
            PointF[] p = Resample(raw, N);
            if (p == null) return false;
            float l, t, r, bt;
            Box(p, 0, p.Length - 1, out l, out t, out r, out bt);
            float w = r - l, h = bt - t, size = Math.Max(w, h);
            if (size < 30) return false;                       // dots, ticks and handwriting stay as drawn

            if (IsLine(p, 0, p.Length - 1)) { kind = Tool.Line; LineEnds(p[0], p[p.Length - 1], out a, out b); return true; }
            if (FitArrow(p, out a, out b)) { kind = Tool.Arrow; return true; }
            if (FitClosed(p, l, t, w, h, out kind, out a, out b)) return true;
            return false;
        }

        // A short V drawn after a line, with its point at one end of the line, turns the line into an arrow.
        // tip is the end of the line the V points at.
        public static bool IsHeadFor(List<Point> raw, Point lineA, Point lineB, out Point tip)
        {
            tip = Point.Empty;
            if (raw.Count < 3) return false;
            PointF[] p = Resample(raw, 32);
            if (p == null) return false;
            float len = Dist(lineA, lineB);
            if (len < 40) return false;
            // The point of the V: the point farthest from the line joining the two ends of the stroke.
            int v = 0; float best = -1;
            for (int i = 0; i < p.Length; i++)
            {
                float d = DistToLine(p[i], p[0], p[p.Length - 1]);
                if (d > best) { best = d; v = i; }
            }
            if (v < 3 || v > p.Length - 4) return false;
            PointF vx = p[v];
            float da = Dist(vx, lineA), db = Dist(vx, lineB);
            Point end = da < db ? lineA : lineB, other = da < db ? lineB : lineA;
            float near = Math.Min(da, db), head = Math.Max(Dist(vx, p[0]), Dist(vx, p[p.Length - 1]));
            if (near > Math.Max(24f, len * 0.2f)) return false;
            if (head > len * 0.7f || head < 8) return false;
            // Both arms point back along the line, one on each side of it.
            float a1 = Angle(Sub(p[0], vx), Sub(other, end)), a2 = Angle(Sub(p[p.Length - 1], vx), Sub(other, end));
            if (a1 > 80 || a2 > 80) return false;
            float s1 = Cross(Sub(other, end), Sub(p[0], end)), s2 = Cross(Sub(other, end), Sub(p[p.Length - 1], end));
            if (s1 * s2 >= 0) return false;
            tip = end;
            return true;
        }

        // ---- lines and arrows ----

        static bool IsLine(PointF[] p, int from, int to)
        {
            float chord = Dist(p[from], p[to]);
            if (chord < 30) return false;
            float path = 0, dev = 0;
            for (int i = from + 1; i <= to; i++) path += Dist(p[i - 1], p[i]);
            for (int i = from; i <= to; i++) dev = Math.Max(dev, DistToLine(p[i], p[from], p[to]));
            return chord / path > 0.92f && dev <= Math.Max(7f, chord * 0.055f);
        }

        // Nearly level or upright lines are made exactly level or upright.
        static void LineEnds(PointF s, PointF e, out Point a, out Point b)
        {
            float dx = e.X - s.X, dy = e.Y - s.Y;
            double ang = Math.Abs(Math.Atan2(dy, dx) * 180 / Math.PI);
            if (ang < 6 || ang > 174) { float y = (s.Y + e.Y) / 2; s.Y = y; e.Y = y; }
            else if (Math.Abs(ang - 90) < 6) { float x = (s.X + e.X) / 2; s.X = x; e.X = x; }
            a = Pt(s); b = Pt(e);
        }

        // One stroke: the shaft, then a flick back for the head. The tip is the point farthest from the start.
        static bool FitArrow(PointF[] p, out Point a, out Point b)
        {
            a = Point.Empty; b = Point.Empty;
            int k = 0; float far = -1;
            for (int i = 0; i < p.Length; i++) far = Math.Max(far, Dist(p[0], p[i]));
            // The first time the stroke gets there: a head drawn as two flicks returns to the tip a second time.
            while (Dist(p[0], p[k]) < far - Math.Max(4f, far * 0.03f)) k++;
            if (k < p.Length / 3 || k > p.Length - 3) return false;
            if (!IsLine(p, 0, k)) return false;
            float shaft = Dist(p[0], p[k]);
            if (shaft < 50) return false;
            float tail = 0, reach = 0;
            for (int i = k + 1; i < p.Length; i++) { tail += Dist(p[i - 1], p[i]); reach = Math.Max(reach, Dist(p[i], p[k])); }
            if (tail < shaft * 0.08f || tail > shaft * 1.1f || reach > shaft * 0.5f || reach < 8) return false;
            // The head leaves the shaft at an angle and points back toward the start.
            int barb = k; float bd = -1;
            for (int i = k + 1; i < p.Length; i++) { float d = Dist(p[i], p[k]); if (d > bd) { bd = d; barb = i; } }
            float ang = Angle(Sub(p[barb], p[k]), Sub(p[0], p[k]));
            if (ang < 12 || ang > 75) return false;
            LineEnds(p[0], p[k], out a, out b);
            return true;
        }

        // ---- rectangles and ellipses ----

        static bool FitClosed(PointF[] p, float l, float t, float w, float h, out Tool kind, out Point a, out Point b)
        {
            kind = Tool.Pen; a = Point.Empty; b = Point.Empty;
            if (Math.Min(w, h) < 20) return false;
            float size = Math.Max(w, h);
            PointF last = p[p.Length - 1];
            // Closed: the end comes back near the start, or crosses back over the first part of the stroke.
            float gap = Dist(p[0], last);
            if (gap > size * 0.35f)
            {
                float g = float.MaxValue;
                for (int i = 0; i < p.Length / 4; i++) g = Math.Min(g, Dist(p[i], last));
                if (g > size * 0.12f) return false;
            }
            float path = 0;
            for (int i = 1; i < p.Length; i++) path += Dist(p[i - 1], p[i]);
            float rx = w / 2, ry = h / 2, cx = l + rx, cy = t + ry, scale = (float)Math.Sqrt(rx * ry);
            float eErr = 0, rErr = 0;
            for (int i = 0; i < p.Length; i++)
            {
                float dx = p[i].X - cx, dy = p[i].Y - cy;
                float rho = (float)Math.Sqrt((dx / rx) * (dx / rx) + (dy / ry) * (dy / ry));
                float dc = (float)Math.Sqrt(dx * dx + dy * dy);
                eErr += rho < 1e-3f ? scale : Math.Abs(1 - 1 / rho) * dc;
                rErr += Math.Min(Math.Min(Math.Abs(p[i].X - l), Math.Abs(p[i].X - (l + w))), Math.Min(Math.Abs(p[i].Y - t), Math.Abs(p[i].Y - (t + h))));
            }
            eErr /= p.Length * scale; rErr /= p.Length * scale;
            bool ellipse = eErr < rErr;
            float err = ellipse ? eErr : rErr;
            if (err > 0.085f || Math.Abs(eErr - rErr) < 0.025f) return false;
            // It has to go most of the way round.
            float perim = ellipse ? (float)(Math.PI * (3 * (rx + ry) - Math.Sqrt((3 * rx + ry) * (rx + 3 * ry)))) : 2 * (w + h);
            if (path < perim * 0.75f) return false;
            kind = ellipse ? Tool.Ellipse : Tool.Rect;
            if (!ellipse)
            {
                // Each side of a box holds many points, so a corner that overshoots should not move the edge.
                float[] xs = new float[p.Length], ys = new float[p.Length];
                for (int i = 0; i < p.Length; i++) { xs[i] = p[i].X; ys[i] = p[i].Y; }
                Array.Sort(xs); Array.Sort(ys);
                int q = p.Length / 16;
                l = xs[q]; t = ys[q]; w = xs[p.Length - 1 - q] - l; h = ys[p.Length - 1 - q] - t;
                cx = l + w / 2; cy = t + h / 2;
            }
            // Nearly round circles and nearly square boxes come out exact.
            if (Math.Abs(w - h) < Math.Max(w, h) * (ellipse ? 0.12f : 0.06f)) { float s = (w + h) / 2; l = cx - s / 2; t = cy - s / 2; w = s; h = s; }
            a = new Point((int)Math.Round(l), (int)Math.Round(t));
            b = new Point((int)Math.Round(l + w), (int)Math.Round(t + h));
            return true;
        }

        // ---- helpers ----

        // Evenly spaced points along the stroke, so a slow part of the stroke does not count for more.
        static PointF[] Resample(List<Point> raw, int n)
        {
            float total = 0;
            for (int i = 1; i < raw.Count; i++) total += Dist(raw[i - 1], raw[i]);
            if (total < 1) return null;
            float step = total / (n - 1), acc = 0;
            PointF[] o = new PointF[n];
            o[0] = raw[0];
            int k = 1;
            PointF prev = raw[0];
            for (int i = 1; i < raw.Count && k < n - 1; i++)
            {
                PointF cur = raw[i];
                float d = Dist(prev, cur);
                while (acc + d >= step && k < n - 1)
                {
                    float f = (step - acc) / d;
                    PointF q = new PointF(prev.X + (cur.X - prev.X) * f, prev.Y + (cur.Y - prev.Y) * f);
                    o[k++] = q;
                    d = Dist(q, cur); prev = q; acc = 0;
                }
                acc += d; prev = cur;
            }
            while (k < n) o[k++] = raw[raw.Count - 1];
            return o;
        }

        static void Box(PointF[] p, int from, int to, out float l, out float t, out float r, out float b)
        {
            l = float.MaxValue; t = float.MaxValue; r = float.MinValue; b = float.MinValue;
            for (int i = from; i <= to; i++)
            {
                if (p[i].X < l) l = p[i].X; if (p[i].X > r) r = p[i].X;
                if (p[i].Y < t) t = p[i].Y; if (p[i].Y > b) b = p[i].Y;
            }
        }

        static Point Pt(PointF p) { return new Point((int)Math.Round(p.X), (int)Math.Round(p.Y)); }
        static PointF Sub(PointF a, PointF b) { return new PointF(a.X - b.X, a.Y - b.Y); }
        static float Cross(PointF a, PointF b) { return a.X * b.Y - a.Y * b.X; }
        static float Dist(PointF a, PointF b) { float dx = a.X - b.X, dy = a.Y - b.Y; return (float)Math.Sqrt(dx * dx + dy * dy); }
        static float Angle(PointF u, PointF v)
        {
            double lu = Math.Sqrt(u.X * u.X + u.Y * u.Y), lv = Math.Sqrt(v.X * v.X + v.Y * v.Y);
            if (lu < 1e-6 || lv < 1e-6) return 180;
            double c = (u.X * v.X + u.Y * v.Y) / (lu * lv);
            return (float)(Math.Acos(Math.Max(-1, Math.Min(1, c))) * 180 / Math.PI);
        }
        static float DistToLine(PointF p, PointF a, PointF b)
        {
            float len = Dist(a, b);
            if (len < 1e-3f) return Dist(p, a);
            return Math.Abs(Cross(Sub(b, a), Sub(p, a))) / len;
        }
    }

    class HotKey
    {
        public uint Mods; public uint Vk; public string Label = "";
        public bool Valid { get { return Vk != 0; } }

        public static HotKey Parse(string s)
        {
            HotKey h = new HotKey();
            if (s == null) return h;
            s = s.Trim();
            if (s.Length == 0 || s.ToLowerInvariant() == "none") return h;
            string[] parts = s.Split('+');
            for (int i = 0; i < parts.Length; i++)
            {
                string p = parts[i].Trim().ToLowerInvariant();
                if (p == "ctrl" || p == "control") h.Mods |= Native.MOD_CONTROL;
                else if (p == "alt") h.Mods |= Native.MOD_ALT;
                else if (p == "shift") h.Mods |= Native.MOD_SHIFT;
                else if (p == "win") h.Mods |= Native.MOD_WIN;
                else h.Vk = KeyToVk(p);
            }
            h.Label = s;
            return h;
        }

        public static string VkName(uint vk)
        {
            if ((vk >= 'A' && vk <= 'Z') || (vk >= '0' && vk <= '9')) return ((char)vk).ToString();
            if (vk >= 0x70 && vk <= 0x87) return "F" + (vk - 0x70 + 1);
            string[] names = { "Space", "Tab", "Insert", "Home", "End", "PageUp", "PageDown", "Pause", "`", "-", "=", "[", "]", "\\", ";", "'", ",", ".", "/" };
            for (int i = 0; i < names.Length; i++) if (KeyToVk(names[i]) == vk) return names[i];
            return null;
        }

        public static uint KeyToVk(string p)
        {
            p = p.Trim().ToLowerInvariant();
            if (p.Length == 1)
            {
                char c = char.ToUpperInvariant(p[0]);
                if ((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9')) return (uint)c;
                if (c == '`') return 0xC0; if (c == '-') return 0xBD; if (c == '=') return 0xBB;
                if (c == '[') return 0xDB; if (c == ']') return 0xDD; if (c == '\\') return 0xDC;
                if (c == ';') return 0xBA; if (c == '\'') return 0xDE; if (c == ',') return 0xBC;
                if (c == '.') return 0xBE; if (c == '/') return 0xBF;
                return 0;
            }
            if (p.Length >= 2 && p[0] == 'f')
            {
                int n;
                if (int.TryParse(p.Substring(1), out n) && n >= 1 && n <= 24) return (uint)(0x70 + n - 1);
            }
            if (p == "space") return 0x20; if (p == "tab") return 0x09; if (p == "esc" || p == "escape") return 0x1B;
            if (p == "insert") return 0x2D; if (p == "home") return 0x24; if (p == "end") return 0x23;
            if (p == "pageup") return 0x21; if (p == "pagedown") return 0x22; if (p == "pause") return 0x13;
            return 0;
        }
    }

    class Settings
    {
        public string ActivationMode = "auto";
        public int HoldThresholdMs = 300;
        public Dictionary<string, HotKey> Keys = new Dictionary<string, HotKey>();
        public Dictionary<uint, Color> ColorKeys = new Dictionary<uint, Color>();
        public Color DefaultColor = Color.FromArgb(255, 59, 48);
        public float PenWidth = 5f;
        public float HighlighterWidth = 26f;
        public int HighlighterOpacity = 40;
        public float FontSize = 40f;
        public string FontName = "Segoe UI";
        public bool ClearOnExit = true;
        public float FadeAfterHoldSeconds = 3f;
        public float FadeInToggleSeconds = 0f;
        public bool ArrowHeadAtStart = false;
        public bool SmartShapes = true;             // rough circles, boxes, lines and arrows snap into clean shapes
        public bool ToolbarCollapsed = false;       // the toolbar is shrunk to a small tab
        public bool PerfLog = false;                // log any frame slower than 16 ms to DemoInk-log.txt
        // Working state from the last session; the start color and pen width above are only used until these exist.
        public Color? StateColor;
        public float StatePenWidth = 0;

        // Copy every setting from another instance, keeping this object (everything holds a reference to it).
        public void CopyFrom(Settings other)
        {
            foreach (System.Reflection.FieldInfo f in typeof(Settings).GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public))
                f.SetValue(this, f.GetValue(other));
        }
        public List<string> Problems = new List<string>();

        public static readonly string[] KeyNames = { "Draw", "Arrow", "Line", "Rectangle", "Ellipse", "Text", "Whiteboard", "Blackboard", "Clear", "Highlight", "Timer", "Eraser" };

        // Single keys that act while draw mode is on.
        public static readonly string[] DrawKeyNames = { "Text", "Erase", "Highlighter", "Whiteboard", "Blackboard", "Eraser", "Shapes", "Fade" };
        public Dictionary<string, uint> DrawKeyMap = new Dictionary<string, uint>();
        public uint DK(string name) { uint v; return DrawKeyMap.TryGetValue(name, out v) ? v : 0; }

        public string Indicator = "dot";            // dot | crosshair | arrow

        public bool CursorOn = false;
        public string CursorStyle = "ring";         // ring | disc | laser | spotlight
        // Size, color and strength are remembered separately for each highlight style.
        public static readonly string[] CursorStyles = { "ring", "disc", "laser", "spotlight" };
        public Dictionary<string, int> CSize = new Dictionary<string, int>();
        public Dictionary<string, int> COpacity = new Dictionary<string, int>();
        public Dictionary<string, Color> CColor = new Dictionary<string, Color>();
        public int CursorSize { get { return CSize[CursorStyle]; } set { CSize[CursorStyle] = value; } }
        public int CursorOpacity { get { return COpacity[CursorStyle]; } set { COpacity[CursorStyle] = value; } }
        public Color CursorColor { get { return CColor[CursorStyle]; } set { CColor[CursorStyle] = value; } }

        public Settings()
        {
            Color yellow = Color.FromArgb(255, 0xFF, 0xD6, 0x0A), red = Color.FromArgb(255, 0xFF, 0x3B, 0x30);
            CSize["ring"] = 70; COpacity["ring"] = 70; CColor["ring"] = yellow;
            CSize["disc"] = 60; COpacity["disc"] = 35; CColor["disc"] = yellow;
            CSize["laser"] = 44; COpacity["laser"] = 90; CColor["laser"] = red;
            CSize["spotlight"] = 240; COpacity["spotlight"] = 60; CColor["spotlight"] = yellow;
        }

        public string TimerSize = "medium";         // small | medium | large (floating card)
        public Color TimerBg = Color.FromArgb(255, 0x10, 0x12, 0x16);
        public Color TimerGradA = Color.FromArgb(255, 0x22, 0x30, 0x3F), TimerGradB = Color.FromArgb(255, 0x5A, 0x7C, 0x85);
        // solid uses TimerBg, gradient runs from TimerGradA to TimerGradB, image uses TimerImage, the rest are built in.
        public static readonly string[] TimerBgModes = { "solid", "gradient", "image", "charcoal", "slate", "softglow", "storm", "mist", "sand" };
        public string TimerBgMode = "gradient";
        bool sawBgMode;                              // the settings file named a background (older files do not)
        public Color TimerText = Color.White;
        public bool TimerAutoStart = true;
        public bool FirstRunDone = false;
        public bool CursorRipple = true;
        public string CursorShow = "always";        // always | moving | click

        public int TimerMinutes = 10;
        public string TimerMessage = "Back in";
        public string TimerStyle = "window";        // window | fullscreen
        public int TimerOpacity = 92;
        public string TimerImage = "";
        public bool TimerChime = true;               // older setting, read once and folded into TimerSound
        public string TimerSound = "chime";         // chime | bell | beeps | windows | none
        public bool TimerPlaced = false;            // the floating card has been moved or resized by hand
        public int TimerX, TimerY, TimerW, TimerH;
        public string ToolbarMode = "board";        // board | always | never
        // Optional hotkey per color that works from any app (for a Stream Deck, or to pick a color before drawing).
        public Dictionary<uint, HotKey> ColorHot = new Dictionary<uint, HotKey>();
        public string ColorHotLabel(uint vk) { HotKey h; return ColorHot.TryGetValue(vk, out h) && h.Valid ? h.Label : "None"; }

        public const string DefaultText =
@"# DemoInk settings. Normally you change these in the Settings window (double-click the tray icon).
# If you edit this file by hand, quit and restart DemoInk afterwards.
# Lines starting with # are comments. Delete this file to get the defaults back.

# ---- How the draw hotkeys behave ----
# auto   : tap the hotkey = stay in draw mode until Esc / right-click / hotkey again (tap to toggle)
#          hold the hotkey = draw only while it is held, release to go back to your demo
# toggle : always tap to toggle
# hold   : always press and hold
ActivationMode = auto
HoldThresholdMs = 300

# ---- Global hotkeys (work from any app). Use None to turn one off. ----
# Draw is the main one: freehand pen. In draw mode: Ctrl+drag = rectangle,
# Shift+drag = line, Ctrl+Shift+drag = arrow, T = type text.
Hotkey.Draw = Ctrl+Alt+S
Hotkey.Arrow = Ctrl+Alt+A
Hotkey.Line = Ctrl+Alt+Q
Hotkey.Rectangle = Ctrl+Alt+R
Hotkey.Ellipse = Ctrl+Alt+E
Hotkey.Text = Ctrl+Alt+T
Hotkey.Whiteboard = Ctrl+Alt+W
Hotkey.Blackboard = Ctrl+Alt+K
Hotkey.Clear = Ctrl+Alt+C
Hotkey.Highlight = Ctrl+Alt+H
Hotkey.Timer = Ctrl+Alt+B
Hotkey.Eraser = Ctrl+Alt+D

# ---- Single keys that work while draw mode is on ----
DrawKey.Text = T
DrawKey.Erase = E
DrawKey.Highlighter = H
DrawKey.Whiteboard = W
DrawKey.Blackboard = K
DrawKey.Eraser = D
# S: clean shapes on or off. F: fading ink on or off.
DrawKey.Shapes = S
DrawKey.Fade = F
# What the pointer looks like while drawing: dot, crosshair or arrow
Indicator = dot

# ---- Colors: press the key while in draw mode. Add as many as you like. ----
# Format: Color.<one letter or digit> = #RRGGBB
# Keys already used in draw mode and not available here: T E W K H D S F
Color.R = #FF3B30
Color.G = #34C759
Color.B = #0A84FF
Color.Y = #FFD60A
Color.O = #FF9500
Color.P = #FF2D92
Color.1 = #FFFFFF
Color.0 = #000000
DefaultColor = #FF3B30
# Optional: a hotkey per color that works from any app. Format: ColorHotkey.<color key> = Ctrl+Alt+1
ColorHotkey.R = Ctrl+Alt+1
ColorHotkey.G = Ctrl+Alt+2
ColorHotkey.B = Ctrl+Alt+3
ColorHotkey.Y = Ctrl+Alt+4
ColorHotkey.O = Ctrl+Alt+5
ColorHotkey.P = Ctrl+Alt+6
ColorHotkey.1 = Ctrl+Alt+7
ColorHotkey.0 = Ctrl+Alt+8

# Toolbar: board = only on the whiteboard, always = in every draw session, never
ToolbarMode = board

# ---- Pen ----
PenWidth = 5
HighlighterWidth = 26
# Highlighter see-through amount, 10 (faint) to 90 (strong)
HighlighterOpacity = 40
# Arrow head position: end (where you release) or start (where you click)
ArrowHead = end
# Rough circles, boxes, lines and arrows drawn with the pen snap into clean shapes
SmartShapes = true

# ---- Diagnostics ----
# true = write any drawing frame slower than 16 ms to DemoInk-log.txt (for finding slow spots)
PerfLog = false

# ---- Text ----
FontName = Segoe UI
FontSize = 40

# ---- When ink goes away ----
# Clear all ink when leaving toggle mode (Esc / right-click / hotkey)
ClearOnExit = true
# Ink drawn with press-and-hold fades this many seconds after you release. 0 = stays until Clear.
FadeAfterHoldSeconds = 3
# Ink drawn in toggle mode fades this many seconds after each stroke. 0 = stays.
FadeInToggleSeconds = 0

# ---- Cursor highlight ----
CursorOn = false
CursorStyle = ring
CursorRipple = true
CursorShow = always

# ---- Break timer ----
TimerMinutes = 10
TimerMessage = Back in
TimerStyle = window
TimerOpacity = 92
TimerImage =
TimerSound = chime
TimerSize = medium
# Background: solid, gradient, image, charcoal, slate, softglow, storm, mist or sand
# solid uses TimerBg. gradient runs from TimerGradFrom to TimerGradTo. image uses TimerImage.
TimerBgMode = gradient
TimerBg = #101216
TimerGradFrom = #22303F
TimerGradTo = #5A7C85
TimerText = #FFFFFF
TimerAutoStart = true
";

        public static bool TryColor(string v, out Color c)
        {
            c = Color.Black;
            try { c = ParseColor(v); return true; } catch { return false; }
        }

        public void Save()
        {
            StringBuilder b = new StringBuilder();
            b.AppendLine("# DemoInk settings. Change these in the Settings window (double-click the tray icon).");
            b.AppendLine("ActivationMode = " + ActivationMode);
            b.AppendLine("HoldThresholdMs = " + HoldThresholdMs);
            for (int i = 0; i < KeyNames.Length; i++)
            {
                HotKey h;
                b.AppendLine("Hotkey." + KeyNames[i] + " = " + (Keys.TryGetValue(KeyNames[i], out h) && h.Valid ? h.Label : "None"));
            }
            foreach (KeyValuePair<uint, Color> kv in ColorKeys) b.AppendLine("Color." + (char)kv.Key + " = " + HexOf(kv.Value));
            foreach (KeyValuePair<uint, Color> kv in ColorKeys) b.AppendLine("ColorHotkey." + (char)kv.Key + " = " + ColorHotLabel(kv.Key));
            b.AppendLine("DefaultColor = " + HexOf(DefaultColor));
            b.AppendLine("PenWidth = " + PenWidth.ToString(CultureInfo.InvariantCulture));
            b.AppendLine("HighlighterWidth = " + HighlighterWidth.ToString(CultureInfo.InvariantCulture));
            b.AppendLine("HighlighterOpacity = " + HighlighterOpacity);
            b.AppendLine("ArrowHead = " + (ArrowHeadAtStart ? "start" : "end"));
            b.AppendLine("SmartShapes = " + (SmartShapes ? "true" : "false"));
            b.AppendLine("ToolbarCollapsed = " + (ToolbarCollapsed ? "true" : "false"));
            b.AppendLine("PerfLog = " + (PerfLog ? "true" : "false"));
            if (StateColor.HasValue) b.AppendLine("State.Color = " + HexOf(StateColor.Value));
            if (StatePenWidth > 0) b.AppendLine("State.PenWidth = " + StatePenWidth.ToString(CultureInfo.InvariantCulture));
            b.AppendLine("FontName = " + FontName);
            b.AppendLine("FontSize = " + FontSize.ToString(CultureInfo.InvariantCulture));
            b.AppendLine("ClearOnExit = " + (ClearOnExit ? "true" : "false"));
            b.AppendLine("FadeAfterHoldSeconds = " + FadeAfterHoldSeconds.ToString(CultureInfo.InvariantCulture));
            b.AppendLine("FadeInToggleSeconds = " + FadeInToggleSeconds.ToString(CultureInfo.InvariantCulture));
            for (int i = 0; i < DrawKeyNames.Length; i++)
                if (DK(DrawKeyNames[i]) != 0) b.AppendLine("DrawKey." + DrawKeyNames[i] + " = " + (char)DK(DrawKeyNames[i]));
            b.AppendLine("Indicator = " + Indicator);
            b.AppendLine("CursorOn = " + (CursorOn ? "true" : "false"));
            b.AppendLine("CursorStyle = " + CursorStyle);
            for (int i = 0; i < CursorStyles.Length; i++)
            {
                string st = CursorStyles[i];
                b.AppendLine("Cursor." + st + ".Size = " + CSize[st]);
                b.AppendLine("Cursor." + st + ".Color = " + HexOf(CColor[st]));
                b.AppendLine("Cursor." + st + ".Opacity = " + COpacity[st]);
            }
            b.AppendLine("CursorRipple = " + (CursorRipple ? "true" : "false"));
            b.AppendLine("CursorShow = " + CursorShow);
            b.AppendLine("TimerMinutes = " + TimerMinutes);
            b.AppendLine("TimerMessage = " + TimerMessage);
            b.AppendLine("TimerStyle = " + TimerStyle);
            b.AppendLine("TimerOpacity = " + TimerOpacity);
            b.AppendLine("TimerImage = " + TimerImage);
            b.AppendLine("TimerSound = " + TimerSound);
            b.AppendLine("TimerPlaced = " + (TimerPlaced ? "true" : "false"));
            b.AppendLine("TimerBounds = " + TimerX + "," + TimerY + "," + TimerW + "," + TimerH);
            b.AppendLine("ToolbarMode = " + ToolbarMode);
            b.AppendLine("TimerSize = " + TimerSize);
            b.AppendLine("TimerBgMode = " + TimerBgMode);
            b.AppendLine("TimerBg = " + HexOf(TimerBg));
            b.AppendLine("TimerGradFrom = " + HexOf(TimerGradA));
            b.AppendLine("TimerGradTo = " + HexOf(TimerGradB));
            b.AppendLine("TimerText = " + HexOf(TimerText));
            b.AppendLine("TimerAutoStart = " + (TimerAutoStart ? "true" : "false"));
            b.AppendLine("FirstRunDone = " + (FirstRunDone ? "true" : "false"));
            Paths.WriteAtomic(FilePath, b.ToString());
        }

        static string HexOf(Color c) { return "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2"); }

        public static string FilePath { get { return Paths.File_("DemoInk.ini"); } }

        public static Settings Load()
        {
            Settings s = new Settings();
            string text = DefaultText;
            try
            {
                if (!File.Exists(FilePath)) Paths.WriteAtomic(FilePath, DefaultText.Replace("\r\n", "\n").Replace("\n", "\r\n"));
                else text = File.ReadAllText(FilePath);
            }
            catch (Exception ex) { Log.Write("Settings file: " + ex.Message); }
            s.Apply(DefaultText);   // defaults first so a missing line never breaks anything
            s.Problems.Clear();
            s.ColorKeys.Clear();
            s.sawBgMode = false;
            s.Apply(text);
            // A settings file from before the backgrounds existed keeps the look it had: its image, or its plain color.
            if (!s.sawBgMode) s.TimerBgMode = s.TimerImage.Length > 0 ? "image" : "solid";
            // A color cannot share a key with a draw-mode action.
            for (int i = 0; i < DrawKeyNames.Length; i++)
            {
                uint dk = s.DK(DrawKeyNames[i]);
                if (dk != 0 && s.ColorKeys.ContainsKey(dk))
                {
                    s.ColorKeys.Remove(dk);
                    s.Problems.Add("Key " + (char)dk + " is used for " + DrawKeyNames[i] + " while drawing, so the color on that key was dropped");
                }
            }
            if (s.ColorKeys.Count == 0) s.ColorKeys[(uint)'R'] = s.DefaultColor;
            List<uint> orphan = new List<uint>();
            foreach (uint vk in s.ColorHot.Keys) if (!s.ColorKeys.ContainsKey(vk)) orphan.Add(vk);
            for (int i = 0; i < orphan.Count; i++) s.ColorHot.Remove(orphan[i]);
            return s;
        }

        void Apply(string text)
        {
            string[] lines = text.Replace("\r", "").Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0 || line[0] == '#' || line[0] == ';') continue;
                int eq = line.IndexOf('=');
                if (eq < 1) continue;
                string k = line.Substring(0, eq).Trim();
                string v = line.Substring(eq + 1).Trim();
                string kl = k.ToLowerInvariant();
                try
                {
                    if (kl.StartsWith("hotkey."))
                    {
                        string name = Canon(k.Substring(7));
                        if (name == null) { Problems.Add("Unknown hotkey name: " + k); continue; }
                        HotKey h = HotKey.Parse(v);
                        if (!h.Valid && v.Length > 0 && v.ToLowerInvariant() != "none") Problems.Add("Could not read hotkey: " + line);
                        Keys[name] = h;
                    }
                    else if (kl.StartsWith("colorhotkey."))
                    {
                        string key = k.Substring(12).Trim();
                        uint vk = key.Length == 1 ? HotKey.KeyToVk(key) : 0;
                        if (vk == 0 || vk > 'Z') { Problems.Add("Could not read: " + line); continue; }
                        ColorHot[vk] = HotKey.Parse(v);
                    }
                    else if (kl.StartsWith("color."))
                    {
                        string key = k.Substring(6).Trim();
                        uint vk = key.Length == 1 ? HotKey.KeyToVk(key) : 0;
                        if (vk == 0 || vk > 'Z') { Problems.Add("Color key must be one letter or digit: " + line); continue; }
                        ColorKeys[vk] = ParseColor(v);
                    }
                    else if (kl == "activationmode")
                    {
                        string m = v.ToLowerInvariant();
                        if (m == "auto" || m == "toggle" || m == "hold") ActivationMode = m; else Problems.Add("ActivationMode must be auto, toggle or hold");
                    }
                    else if (kl == "holdthresholdms") HoldThresholdMs = Math.Max(100, Math.Min(1500, int.Parse(v)));
                    else if (kl == "defaultcolor") DefaultColor = ParseColor(v);
                    else if (kl == "penwidth") PenWidth = Clamp(Num(v), 1, 60);
                    else if (kl == "highlighterwidth") HighlighterWidth = Clamp(Num(v), 4, 120);
                    else if (kl == "highlighteropacity") HighlighterOpacity = (int)Clamp(Num(v), 10, 90);
                    else if (kl == "fontsize") FontSize = Clamp(Num(v), 10, 300);
                    else if (kl == "fontname") FontName = v;
                    else if (kl == "clearonexit") ClearOnExit = Bool(v);
                    else if (kl == "fadeafterholdseconds") FadeAfterHoldSeconds = Clamp(Num(v), 0, 600);
                    else if (kl == "fadeintoggleseconds") FadeInToggleSeconds = Clamp(Num(v), 0, 600);
                    else if (kl == "arrowhead") ArrowHeadAtStart = v.ToLowerInvariant() == "start";
                    else if (kl == "smartshapes") SmartShapes = Bool(v);
                    else if (kl == "toolbarcollapsed") ToolbarCollapsed = Bool(v);
                    else if (kl == "perflog") PerfLog = Bool(v);
                    else if (kl == "state.color") StateColor = ParseColor(v);
                    else if (kl == "state.penwidth") StatePenWidth = Clamp(Num(v), 1, 60);
                    else if (kl.StartsWith("drawkey."))
                    {
                        string name = null, want = k.Substring(8).Trim();
                        for (int j = 0; j < DrawKeyNames.Length; j++)
                            if (string.Compare(DrawKeyNames[j], want, true, CultureInfo.InvariantCulture) == 0) name = DrawKeyNames[j];
                        uint vk = v.Length == 1 ? HotKey.KeyToVk(v) : 0;
                        if (name == null || vk == 0 || vk > 'Z') { Problems.Add("Could not read: " + line); continue; }
                        DrawKeyMap[name] = vk;
                    }
                    else if (kl == "indicator") { string m = v.ToLowerInvariant(); if (m == "dot" || m == "crosshair" || m == "arrow") Indicator = m; }
                    else if (kl == "cursoron") CursorOn = Bool(v);
                    else if (kl == "cursorstyle") { string m = v.ToLowerInvariant(); if (m == "ring" || m == "disc" || m == "laser" || m == "spotlight") CursorStyle = m; }
                    else if (kl.StartsWith("cursor.") && kl.Split('.').Length == 3)
                    {
                        string[] part = kl.Split('.');
                        if (Array.IndexOf(CursorStyles, part[1]) < 0) { Problems.Add("Unknown setting: " + k); continue; }
                        if (part[2] == "size") CSize[part[1]] = (int)Clamp(Num(v), 20, 400);
                        else if (part[2] == "opacity") COpacity[part[1]] = (int)Clamp(Num(v), 10, 100);
                        else if (part[2] == "color") CColor[part[1]] = ParseColor(v);
                    }
                    else if (kl == "timersize") { string m = v.ToLowerInvariant(); if (m == "small" || m == "medium" || m == "large") TimerSize = m; }
                    else if (kl == "timerbg") TimerBg = ParseColor(v);
                    else if (kl == "timergradfrom") TimerGradA = ParseColor(v);
                    else if (kl == "timergradto") TimerGradB = ParseColor(v);
                    else if (kl == "timerbg2") { }   // written by a pre-release build; no longer used
                    else if (kl == "timerbgmode") { string m = v.ToLowerInvariant(); if (Array.IndexOf(TimerBgModes, m) >= 0) { TimerBgMode = m; sawBgMode = true; } }
                    else if (kl == "timertext") TimerText = ParseColor(v);
                    else if (kl == "timerautostart") TimerAutoStart = Bool(v);
                    else if (kl == "firstrundone") FirstRunDone = Bool(v);
                    else if (kl == "cursorsize") CursorSize = (int)Clamp(Num(v), 20, 400);
                    else if (kl == "cursorcolor") CursorColor = ParseColor(v);
                    else if (kl == "cursoropacity") CursorOpacity = (int)Clamp(Num(v), 10, 100);
                    else if (kl == "cursorripple") CursorRipple = Bool(v);
                    else if (kl == "cursorshow") { string m = v.ToLowerInvariant(); if (m == "always" || m == "moving" || m == "click") CursorShow = m; }
                    else if (kl == "timerminutes") TimerMinutes = (int)Clamp(Num(v), 1, 180);
                    else if (kl == "timermessage") TimerMessage = v;
                    else if (kl == "timerstyle") { string m = v.ToLowerInvariant(); if (m == "window" || m == "fullscreen") TimerStyle = m; }
                    else if (kl == "timeropacity") TimerOpacity = (int)Clamp(Num(v), 30, 100);
                    else if (kl == "timerimage") TimerImage = v;
                    else if (kl == "timerchime") { TimerChime = Bool(v); if (!TimerChime) TimerSound = "none"; }
                    else if (kl == "timersound") { string m = v.ToLowerInvariant(); if (m == "chime" || m == "bell" || m == "beeps" || m == "windows" || m == "none") TimerSound = m; }
                    else if (kl == "timerplaced") TimerPlaced = Bool(v);
                    else if (kl == "timerbounds")
                    {
                        string[] f = v.Split(',');
                        if (f.Length == 4) { TimerX = int.Parse(f[0]); TimerY = int.Parse(f[1]); TimerW = int.Parse(f[2]); TimerH = int.Parse(f[3]); }
                    }
                    else if (kl == "toolbarmode") { string m = v.ToLowerInvariant(); if (m == "board" || m == "always" || m == "never") ToolbarMode = m; }
                    else Problems.Add("Unknown setting: " + k);
                }
                catch { Problems.Add("Could not read: " + line); }
            }
        }

        static string Canon(string name)
        {
            name = name.Trim();
            for (int i = 0; i < KeyNames.Length; i++)
                if (string.Compare(KeyNames[i], name, true, CultureInfo.InvariantCulture) == 0) return KeyNames[i];
            return null;
        }
        static float Num(string v) { return float.Parse(v, CultureInfo.InvariantCulture); }
        static float Clamp(float v, float lo, float hi) { return v < lo ? lo : (v > hi ? hi : v); }
        static bool Bool(string v) { v = v.ToLowerInvariant(); return v == "true" || v == "yes" || v == "1" || v == "on"; }
        public static Color ParseColor(string v)
        {
            v = v.Trim().TrimStart('#');
            if (v.Length != 6) throw new FormatException();
            int n = int.Parse(v, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            return Color.FromArgb(255, (n >> 16) & 255, (n >> 8) & 255, n & 255);
        }
    }

    class Overlay : NativeWindow, IMessageFilter
    {
        const int WM_KILLFOCUS = 0x8, WM_SETCURSOR = 0x20, WM_MOUSEACTIVATE = 0x21, WM_DISPLAYCHANGE = 0x7E;
        const int WM_KEYDOWN = 0x100, WM_CHAR = 0x102, WM_HOTKEY = 0x312;
        const int WM_MOUSEMOVE = 0x200, WM_LBUTTONDOWN = 0x201, WM_LBUTTONUP = 0x202, WM_RBUTTONDOWN = 0x204, WM_RBUTTONUP = 0x205;
        const int TEMP_BASE = 100, HOLD_BASE = 300, IDLE_ESC_ID = 90, FADE_MS = 600;

        public Settings Cfg;

        Rectangle vs;                       // virtual screen, physical pixels
        IntPtr memDc, dib, oldObj, bits;
        Bitmap surface;
        bool pushedOnce, useIndirect = true;
        IntPtr pSrcPt, pBlend, pDirty, pDstPt, pSize;

        List<Shape> shapes;                                   // whichever of the two lists below is showing
        List<Shape> screenShapes = new List<Shape>();         // ink over the live screen
        List<Shape> boardShapes = new List<Shape>();          // the whiteboard, kept until DemoInk quits
        bool erasing, overBar;
        Rectangle barRect;
        List<BarItem> barItems = new List<BarItem>();
        class BarItem { public string Kind; public Tool Tool; public Color Color; public Rectangle R; }
        List<Shape> holdShapes = new List<Shape>();
        Shape cur;
        Shape lastLine; long lastLineAt;       // a line that a V drawn next can turn into an arrow
        float lastFadeSeconds = 3f;            // what the fade key turns fading back on with
        const int SNAP_MS = 250;               // how long the hand-drawn stroke lingers after it snaps
        DrawMode drawMode = DrawMode.Off;
        bool active { get { return drawMode != DrawMode.Off; } }
        bool keyDown { get { return drawMode == DrawMode.Hold; } }
        bool drawing, highlighter, textMode, endingText;
        Tool baseTool = Tool.Pen;
        Board board = Board.None;
        Color color;
        float penWidth;

        int holdVk; long activatedAt; bool drewWhileDown; string activeName;
        Point mouse, textAnchor;
        IntPtr prevFg;
        Shape textShape;

        Dictionary<int, string> globalIds = new Dictionary<int, string>();
        Dictionary<int, uint> tempIds = new Dictionary<int, uint>();
        bool tempRegistered;
        Dictionary<int, uint> holdIds = new Dictionary<int, uint>();
        bool idleEsc;
        uint holdMods;
        bool escFocus; IntPtr escPrev;
        System.Windows.Forms.Timer hlTimer = new System.Windows.Forms.Timer();
        Point hlPos; bool hlShown, hlDownWas, hlForce; long hlLastMove;
        List<Ripple> ripples = new List<Ripple>();
        bool escWait;                // Esc that closed the text box is still down: do not let it also leave draw mode
        int escHeldId = -1;          // Esc stays swallowed until released so a long press never reaches the slideshow

        System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        Stopwatch clock = Stopwatch.StartNew();
        Cursor dotCursor; IntPtr dotIcon;
        Bitmap scratchBmp = new Bitmap(1, 1);
        Graphics scratch;
        StringFormat textFmt;

        public Overlay(Settings cfg)
        {
            Cfg = cfg;
            shapes = screenShapes;
            DiscardSavedBoard();
            color = cfg.StateColor.HasValue ? cfg.StateColor.Value : cfg.DefaultColor;
            penWidth = cfg.StatePenWidth > 0 ? cfg.StatePenWidth : cfg.PenWidth;
            appliedDefault = cfg.DefaultColor; appliedPen = cfg.PenWidth;
            lastStateKey = StateKey();
            scratch = Graphics.FromImage(scratchBmp);
            textFmt = new StringFormat(StringFormat.GenericTypographic);
            textFmt.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoWrap;

            pSrcPt = Marshal.AllocHGlobal(8); Marshal.WriteInt32(pSrcPt, 0, 0); Marshal.WriteInt32(pSrcPt, 4, 0);
            pBlend = Marshal.AllocHGlobal(4);
            Marshal.WriteByte(pBlend, 0, 0); Marshal.WriteByte(pBlend, 1, 0); Marshal.WriteByte(pBlend, 2, 255); Marshal.WriteByte(pBlend, 3, 1);
            pDirty = Marshal.AllocHGlobal(16);
            pDstPt = Marshal.AllocHGlobal(8); pSize = Marshal.AllocHGlobal(8);

            vs = SystemInformation.VirtualScreen;
            CreateParams cp = new CreateParams();
            cp.Caption = "DemoInk";
            cp.Style = Native.WS_POPUP;
            cp.ExStyle = Native.WS_EX_LAYERED | Native.WS_EX_TOPMOST | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE | Native.WS_EX_TRANSPARENT;
            cp.X = vs.X; cp.Y = vs.Y; cp.Width = vs.Width; cp.Height = vs.Height;
            CreateHandle(cp);

            BuildSurface();
            RenderAll();    // the window stays hidden until there is something to show (see SyncVisible)

            timer.Interval = 15;
            timer.Tick += delegate { Tick(); };
            hlTimer.Interval = 16;
            hlTimer.Tick += delegate { try { HighlightTick(); } catch (Exception ex) { Log.Write("Error: " + ex); hlTimer.Stop(); } };
            SyncHighlight();
            RegisterGlobal();
            appliedSig = HotkeySig();
            Application.AddMessageFilter(this);
        }

        // ---------- surface ----------

        void BuildSurface()
        {
            FreeSurface();
            vs = SystemInformation.VirtualScreen;
            Native.SetWindowPos(Handle, Native.HWND_TOPMOST, vs.X, vs.Y, vs.Width, vs.Height, Native.SWP_NOACTIVATE);
            IntPtr screen = Native.GetDC(IntPtr.Zero);
            memDc = Native.CreateCompatibleDC(screen);
            Native.BITMAPINFO bmi = new Native.BITMAPINFO();
            bmi.Size = 40; bmi.Width = vs.Width; bmi.Height = -vs.Height; bmi.Planes = 1; bmi.BitCount = 32;
            dib = Native.CreateDIBSection(screen, ref bmi, 0, out bits, IntPtr.Zero, 0);
            Native.ReleaseDC(IntPtr.Zero, screen);
            if (dib == IntPtr.Zero || bits == IntPtr.Zero) throw new Exception("Could not create the drawing surface (" + vs.Width + "x" + vs.Height + ")");
            oldObj = Native.SelectObject(memDc, dib);
            surface = new Bitmap(vs.Width, vs.Height, vs.Width * 4, PixelFormat.Format32bppPArgb, bits);
            pushedOnce = false;
        }

        void FreeSurface()
        {
            if (surface != null) { surface.Dispose(); surface = null; }
            if (memDc != IntPtr.Zero) { Native.SelectObject(memDc, oldObj); Native.DeleteDC(memDc); memDc = IntPtr.Zero; }
            if (dib != IntPtr.Zero) { Native.DeleteObject(dib); dib = IntPtr.Zero; }
        }

        Color Background()
        {
            if (board == Board.White) return Color.White;
            if (board == Board.Black) return Color.Black;
            // Alpha 1 is invisible but makes the whole screen catch the mouse while drawing.
            return active ? Color.FromArgb(1, 0, 0, 0) : Color.FromArgb(0, 0, 0, 0);
        }

        void RenderAll() { Render(new Rectangle(0, 0, vs.Width, vs.Height)); }

        // The big window is only on screen while it has something to show: draw mode, ink, or the cursor highlight.
        // Hidden, it costs nothing and lets Windows use its direct path for video and full-screen apps.
        bool shown;

        bool NeedVisible()
        {
            return active || screenShapes.Count > 0 || Cfg.CursorOn || cur != null || textShape != null || ripples.Count > 0 || toast != null;
        }

        void SyncVisible()
        {
            bool need = NeedVisible();
            if (need == shown) return;
            shown = need;
            if (need)
            {
                Native.ShowWindow(Handle, 4); // SW_SHOWNOACTIVATE
                Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
            }
            else Native.ShowWindow(Handle, 0);   // SW_HIDE
        }

        bool perfOn { get { return Cfg.PerfLog; } }
        int perfLogged;
        long pushTicks;

        void PerfFrame(string what, long t0, Rectangle dirty)
        {
            long dt = Stopwatch.GetTimestamp() - t0;
            double ms = dt * 1000.0 / Stopwatch.Frequency;
            if (ms <= 16.0 || perfLogged >= 500) return;
            perfLogged++;
            Log.Write("Slow frame: " + what + " " + ms.ToString("0.0", CultureInfo.InvariantCulture) + " ms (push " + (pushTicks * 1000.0 / Stopwatch.Frequency).ToString("0.0", CultureInfo.InvariantCulture)
                + " ms), dirty " + dirty.Width + "x" + dirty.Height + ", shapes " + shapes.Count);
        }

        void Render(Rectangle dirty)
        {
            SyncVisible();
            long t0 = perfOn ? Stopwatch.GetTimestamp() : 0;
            RenderCore(dirty);
            if (perfOn) PerfFrame("render", t0, dirty);
            SyncVisible();
        }

        void RenderCore(Rectangle dirty)
        {
            dirty.Intersect(new Rectangle(0, 0, vs.Width, vs.Height));
            if (dirty.Width <= 0 || dirty.Height <= 0 || surface == null) return;
            using (Graphics g = Graphics.FromImage(surface))
            {
                g.SetClip(dirty);
                g.CompositingMode = CompositingMode.SourceCopy;
                using (SolidBrush b = new SolidBrush(Background())) g.FillRectangle(b, dirty);
                g.CompositingMode = CompositingMode.SourceOver;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAlias;
                DrawHighlight(g, dirty);
                for (int i = 0; i < shapes.Count; i++)
                    if (shapes[i].Bounds(this).IntersectsWith(dirty)) DrawShape(g, shapes[i], false);
                if (cur != null) DrawShape(g, cur, false);
                if (textShape != null) DrawShape(g, textShape, true);
                if (BarOn() && barRect.IntersectsWith(dirty)) DrawToolbar(g);
                DrawToast(g, dirty);
            }
            Push(dirty);
        }

        void Push(Rectangle dirty)
        {
            long t0 = perfOn ? Stopwatch.GetTimestamp() : 0;
            PushCore(dirty);
            if (perfOn) pushTicks = Stopwatch.GetTimestamp() - t0;
        }

        void PushCore(Rectangle dirty)
        {
            if (pushedOnce && useIndirect)
            {
                Marshal.WriteInt32(pDirty, 0, dirty.Left); Marshal.WriteInt32(pDirty, 4, dirty.Top);
                Marshal.WriteInt32(pDirty, 8, dirty.Right); Marshal.WriteInt32(pDirty, 12, dirty.Bottom);
                Native.ULWINFO info = new Native.ULWINFO();
                info.cbSize = Marshal.SizeOf(typeof(Native.ULWINFO));
                Marshal.WriteInt32(pDstPt, 0, vs.X); Marshal.WriteInt32(pDstPt, 4, vs.Y);
                Marshal.WriteInt32(pSize, 0, vs.Width); Marshal.WriteInt32(pSize, 4, vs.Height);
                info.pptDst = pDstPt; info.psize = pSize;
                info.hdcSrc = memDc; info.pptSrc = pSrcPt; info.pblend = pBlend; info.dwFlags = 2; info.prcDirty = pDirty;
                if (Native.UpdateLayeredWindowIndirect(Handle, ref info)) return;
                Log.Write("Fast update failed (error " + Marshal.GetLastWin32Error() + "), using full updates");
                useIndirect = false;
            }
            Native.POINT dst = new Native.POINT(); dst.X = vs.X; dst.Y = vs.Y;
            Native.SIZE size = new Native.SIZE(); size.W = vs.Width; size.H = vs.Height;
            Native.POINT src = new Native.POINT();
            Native.BLENDFUNCTION bf = new Native.BLENDFUNCTION(); bf.Alpha = 255; bf.Format = 1;
            if (!Native.UpdateLayeredWindow(Handle, IntPtr.Zero, ref dst, ref size, memDc, ref src, 0, ref bf, 2))
                Log.Write("Screen update failed, error " + Marshal.GetLastWin32Error());
            pushedOnce = true;
        }

        Pen MakePen(Shape s)
        {
            int a = (int)(s.Color.A * s.Alpha);
            if (a < 0) a = 0; if (a > 255) a = 255;
            Pen p = new Pen(Color.FromArgb(a, s.Color), s.Width);
            p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; p.LineJoin = LineJoin.Round;
            return p;
        }

        void DrawShape(Graphics g, Shape s, bool caret)
        {
            if (s.Kind == Tool.Text) { DrawText(g, s, caret); return; }
            if (s.Pts.Count == 0) return;
            using (Pen p = MakePen(s))
            {
                Point a = s.Pts[0], b = s.Pts[s.Pts.Count - 1];
                if (s.Kind == Tool.Pen)
                {
                    if (s.Pts.Count == 1)
                    {
                        using (SolidBrush br = new SolidBrush(p.Color))
                            g.FillEllipse(br, a.X - s.Width / 2, a.Y - s.Width / 2, s.Width, s.Width);
                    }
                    else g.DrawLines(p, s.PtArray());
                }
                else if (s.Kind == Tool.Line) g.DrawLine(p, a, b);
                else if (s.Kind == Tool.Arrow)
                {
                    if (a == b) return;
                    using (AdjustableArrowCap cap = new AdjustableArrowCap(3.4f, 3.4f, true))
                    {
                        if (Cfg.ArrowHeadAtStart) p.CustomStartCap = cap; else p.CustomEndCap = cap;
                        g.DrawLine(p, a, b);
                    }
                }
                else
                {
                    Rectangle r = Rectangle.FromLTRB(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));
                    if (r.Width < 1 || r.Height < 1) return;
                    if (s.Kind == Tool.Rect) g.DrawRectangle(p, r); else g.DrawEllipse(p, r);
                }
            }
        }

        // Fonts are cached by size and shared by every text shape. Callers must not dispose them.
        Dictionary<float, Font> fonts = new Dictionary<float, Font>();
        string fontsFor = "";

        Font MakeFont(float size)
        {
            if (fontsFor != Cfg.FontName) { FreeFonts(); fontsFor = Cfg.FontName; }
            Font f;
            if (fonts.TryGetValue(size, out f)) return f;
            try { f = new Font(Cfg.FontName, size, FontStyle.Bold, GraphicsUnit.Pixel); }
            catch { f = new Font("Segoe UI", size, FontStyle.Bold, GraphicsUnit.Pixel); }
            if (fonts.Count > 64) FreeFonts();
            fonts[size] = f;
            return f;
        }

        void FreeFonts()
        {
            foreach (Font f in fonts.Values) f.Dispose();
            fonts.Clear();
        }

        public Rectangle TextBounds(Shape s)
        {
            if (s.Pts.Count == 0) return Rectangle.Empty;
            Font f = MakeFont(s.FontSize);
            SizeF sz = scratch.MeasureString(s.Text.Length == 0 ? " " : s.Text + " ", f, new PointF(0, 0), textFmt);
            int lines = s.Text.Split('\n').Length;
            float h = Math.Max(sz.Height, lines * f.GetHeight(scratch));
            int pad = (int)(s.FontSize / 2) + 8;
            return new Rectangle(s.Pts[0].X - pad, s.Pts[0].Y - pad, (int)sz.Width + pad * 2, (int)h + pad * 2);
        }

        void DrawText(Graphics g, Shape s, bool caret)
        {
            if (s.Pts.Count == 0) return;
            int a = (int)(255 * s.Alpha); if (a < 0) a = 0; if (a > 255) a = 255;
            Font f = MakeFont(s.FontSize);
            using (SolidBrush br = new SolidBrush(Color.FromArgb(a, s.Color.R, s.Color.G, s.Color.B)))
            {
                PointF origin = new PointF(s.Pts[0].X, s.Pts[0].Y);
                if (s.Text.Length > 0) g.DrawString(s.Text, f, br, origin, textFmt);
                if (caret)
                {
                    string[] lines = s.Text.Split('\n');
                    string last = lines[lines.Length - 1];
                    float lh = f.GetHeight(g);
                    float w = last.Length == 0 ? 0 : g.MeasureString(last, f, new PointF(0, 0), textFmt).Width;
                    float cw = Math.Max(2f, s.FontSize / 16f);
                    g.FillRectangle(br, origin.X + w + 1, origin.Y + (lines.Length - 1) * lh + lh * 0.1f, cw, lh * 0.8f);
                }
            }
        }

        // ---------- hotkeys ----------

        public List<string> Failed = new List<string>();

        public void SuspendGlobal()
        {
            foreach (int id in globalIds.Keys) Native.UnregisterHotKey(Handle, id);
            globalIds.Clear();
        }

        public void RegisterGlobal()
        {
            SuspendGlobal();
            Failed.Clear();
            int next = 1;
            for (int i = 0; i < Settings.KeyNames.Length; i++)
            {
                string name = Settings.KeyNames[i];
                HotKey h;
                if (!Cfg.Keys.TryGetValue(name, out h) || !h.Valid) continue;
                int id = next++;
                if (Native.RegisterHotKey(Handle, id, h.Mods | Native.MOD_NOREPEAT, h.Vk)) globalIds[id] = name;
                else { Failed.Add(name); Log.Write("Hotkey in use by another app: " + name + " " + h.Label); }
            }
            foreach (KeyValuePair<uint, HotKey> kv in Cfg.ColorHot)
            {
                if (!kv.Value.Valid || !Cfg.ColorKeys.ContainsKey(kv.Key)) continue;
                int id = next++;
                string name = "Color:" + kv.Key;
                if (Native.RegisterHotKey(Handle, id, kv.Value.Mods | Native.MOD_NOREPEAT, kv.Value.Vk)) globalIds[id] = name;
                else { Failed.Add(name); Log.Write("Hotkey in use by another app: color " + (char)kv.Key + " " + kv.Value.Label); }
            }
        }

        void RegisterTemp()
        {
            if (tempRegistered) return;
            tempRegistered = true;
            if (escHeldId >= 0) { Native.UnregisterHotKey(Handle, escHeldId); escHeldId = -1; }
            tempIds.Clear();
            SetIdleEsc(false, true);
            int id = TEMP_BASE;
            List<uint> keys = DrawKeys();
            keys.Insert(0, Native.VK_ESCAPE);
            List<string> lost = new List<string>();
            for (int i = 0; i < keys.Count; i++)
            {
                if (Native.RegisterHotKey(Handle, id, 0, keys[i])) tempIds[id] = keys[i];
                else
                {
                    Log.Write("Draw-mode key not available (another app owns it): virtual key " + keys[i]);
                    string n = keys[i] == Native.VK_ESCAPE ? "Esc" : keys[i] == Native.VK_UP || keys[i] == Native.VK_DOWN ? "Up/Down" : HotKey.VkName(keys[i]);
                    if (n != null && !lost.Contains(n)) lost.Add(n);
                }
                id++;
            }
            if (Native.RegisterHotKey(Handle, id, Native.MOD_CONTROL, 'Z')) tempIds[id] = 0x1000 + 'Z';
            else { Log.Write("Draw-mode key not available (another app owns it): Ctrl+Z"); lost.Add("Ctrl+Z"); }
            tempLost = lost;
        }

        List<string> tempLost = new List<string>();

        // ---------- notice on screen ----------
        // The tray balloon is not reliable, so a problem with draw-mode keys is shown on the overlay itself.

        string toast; long toastUntil; Rectangle toastRect;

        void ShowToast(string msg)
        {
            Rectangle mon = Screen.FromPoint(Cursor.Position).Bounds;
            mon.Offset(-vs.X, -vs.Y);
            int w, h = 52;
            using (Font f = new Font("Segoe UI Semibold", 20f, FontStyle.Regular, GraphicsUnit.Pixel))
                w = Math.Min(mon.Width - 80, (int)scratch.MeasureString(msg, f).Width + 56);
            toast = msg;
            toastUntil = clock.ElapsedMilliseconds + 7000;
            toastRect = new Rectangle(mon.X + (mon.Width - w) / 2, mon.Y + 40, w, h);
            timer.Start();
            Render(toastRect);
        }

        void ExpireToast(long now)
        {
            if (toast == null || now < toastUntil) return;
            Rectangle r = toastRect;
            toast = null;
            Render(r);
        }

        void DrawToast(Graphics g, Rectangle dirty)
        {
            if (toast == null || !toastRect.IntersectsWith(dirty)) return;
            using (GraphicsPath p = Theme.Rounded(toastRect, toastRect.Height / 2f))
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(240, 0x24, 0x24, 0x27)))
            using (Pen edge = new Pen(Theme.Warn, 2f))
            using (Font f = new Font("Segoe UI Semibold", 20f, FontStyle.Regular, GraphicsUnit.Pixel))
            using (SolidBrush tb = new SolidBrush(Color.White))
            using (StringFormat sf = new StringFormat(StringFormatFlags.NoWrap))
            {
                sf.Alignment = StringAlignment.Center; sf.LineAlignment = StringAlignment.Center; sf.Trimming = StringTrimming.EllipsisCharacter;
                g.FillPath(bg, p); g.DrawPath(edge, p);
                g.DrawString(toast, f, tb, toastRect, sf);
            }
        }

        List<uint> DrawKeys()
        {
            List<uint> keys = new List<uint>();
            for (int i = 0; i < Settings.DrawKeyNames.Length; i++)
            {
                uint dk = Cfg.DK(Settings.DrawKeyNames[i]);
                if (dk != 0 && !keys.Contains(dk)) keys.Add(dk);
            }
            keys.Add(Native.VK_UP); keys.Add(Native.VK_DOWN);
            foreach (uint vk in Cfg.ColorKeys.Keys) keys.Add(vk);
            return keys;
        }

        // While a draw hotkey is held its modifiers are down too, so "R" arrives as "Ctrl+R".
        // Register the draw-mode keys with those modifiers so they still work, and so they
        // never reach the app underneath (Ctrl+R would reload a browser page).
        void RegisterHoldKeys(uint mods)
        {
            UnregisterHoldKeys();
            if (mods == 0) return;
            int id = HOLD_BASE;
            List<uint> keys = DrawKeys();
            for (int i = 0; i < keys.Count; i++)
            {
                if (Native.RegisterHotKey(Handle, id, mods, keys[i])) holdIds[id] = keys[i];
                id++;
            }
        }

        void UnregisterHoldKeys()
        {
            foreach (int id in holdIds.Keys) Native.UnregisterHotKey(Handle, id);
            holdIds.Clear();
        }

        // Ink left on screen after draw mode ends: Esc clears it instead of reaching the slideshow.
        void SetIdleEsc(bool want, bool force)
        {
            if (want == idleEsc) return;
            if (want)
            {
                if (Native.RegisterHotKey(Handle, IDLE_ESC_ID, 0, Native.VK_ESCAPE)) idleEsc = true;
                return;
            }
            if (!force && Native.IsDown(Native.VK_ESCAPE)) { timer.Start(); return; }   // release it once the key is up
            Native.UnregisterHotKey(Handle, IDLE_ESC_ID);
            idleEsc = false;
        }

        public void UpdateIdleEsc()
        {
            SetIdleEsc(!active && (screenShapes.Count > 0 || Program.TimerOpen) && escHeldId < 0, false);
        }

        // The toolbar shows on the whiteboard by default; a setting can show it in every draw session or never.
        bool BarOn()
        {
            if (Cfg.ToolbarMode == "never") return false;
            if (board != Board.None) return true;
            return Cfg.ToolbarMode == "always" && active && !keyDown;
        }

        void UnregisterTemp()
        {
            if (!tempRegistered) return;
            tempRegistered = false;
            foreach (KeyValuePair<int, uint> kv in tempIds)
            {
                if (kv.Value == Native.VK_ESCAPE && Native.IsDown(Native.VK_ESCAPE)) { escHeldId = kv.Key; timer.Start(); continue; }
                Native.UnregisterHotKey(Handle, kv.Key);
            }
            tempIds.Clear();
        }

        // While a draw hotkey is held, its modifiers are down, so pressing R arrives as (say) Ctrl+Alt+R,
        // which may also be a global hotkey. During a hold the plain draw-mode meaning of the key wins.
        bool HoldKeyWins(uint mods, uint vk)
        {
            if (!active || !keyDown || mods != holdMods) return false;
            if (!Cfg.ColorKeys.ContainsKey(vk) && !DrawKeys().Contains(vk)) return false;
            OnHoldKey(vk);
            return true;
        }

        void OnGlobal(string name)
        {
            if (name.StartsWith("Color:"))
            {
                HotKey ch;
                if (Cfg.ColorHot.TryGetValue(uint.Parse(name.Substring(6)), out ch) && HoldKeyWins(ch.Mods, ch.Vk)) return;
                // Picks the color from anywhere. It does not start draw mode by itself.
                Color c;
                if (Cfg.ColorKeys.TryGetValue(uint.Parse(name.Substring(6)), out c))
                {
                    color = c;
                    if (active) { UpdateCursor(); if (BarOn()) Render(barRect); }
                    else SaveState();
                }
                return;
            }
            HotKey h = Cfg.Keys[name];
            if (HoldKeyWins(h.Mods, h.Vk)) return;
            if (name == "Clear") { ClearInk(); return; }
            if (name == "Timer") { Program.ToggleTimer(); return; }
            if (name == "Highlight")
            {
                Cfg.CursorOn = !Cfg.CursorOn;
                try { Cfg.Save(); } catch { }
                SyncHighlight();
                Program.SettingsChangedOutside();
                return;
            }

            if (active)
            {
                if (keyDown)
                {
                    // Still holding the first hotkey: another tool hotkey switches tool.
                    if (name != "Text" && name != "Whiteboard" && name != "Blackboard") baseTool = ToolFor(name);
                    return;
                }
                bool wasText = textMode;
                if (textMode) EndText(true);
                if (name == "Text") { if (!wasText) StartText(); return; }
                if (name == activeName) { ExitDraw(Cfg.ClearOnExit); return; }
                if (name == "Whiteboard") { SetBoard(board == Board.White ? Board.None : Board.White); activeName = name; return; }
                if (name == "Blackboard") { SetBoard(board == Board.Black ? Board.None : Board.Black); activeName = name; return; }
                baseTool = ToolFor(name); activeName = name;
                UpdateCursor();
                if (BarOn()) Render(barRect);
                return;
            }

            activeName = name;
            baseTool = ToolFor(name);
            bool canHold = Cfg.ActivationMode != "toggle" && name != "Text" && name != "Whiteboard" && name != "Blackboard";
            EnterDraw();
            if (name == "Whiteboard") SetBoard(Board.White);
            else if (name == "Blackboard") SetBoard(Board.Black);
            else if (name == "Text") StartText();
            if (canHold)
            {
                drawMode = DrawMode.Hold; holdVk = (int)h.Vk; holdMods = h.Mods; activatedAt = clock.ElapsedMilliseconds; drewWhileDown = false;
                holdShapes.Clear();
                RegisterHoldKeys(h.Mods);
                timer.Start();
            }
        }

        // A draw-mode key pressed while the hotkey is still held.
        void OnHoldKey(uint key)
        {
            if (!active || !keyDown) return;
            if (key == Cfg.DK("Text") || key == Cfg.DK("Whiteboard") || key == Cfg.DK("Blackboard"))
            {
                // These need draw mode to stay on, so stop treating this as press-and-hold.
                drawMode = DrawMode.On;
                UnregisterHoldKeys();
            }
            OnTemp(key);
        }

        static Tool ToolFor(string name)
        {
            if (name == "Arrow") return Tool.Arrow;
            if (name == "Line") return Tool.Line;
            if (name == "Rectangle") return Tool.Rect;
            if (name == "Ellipse") return Tool.Ellipse;
            if (name == "Eraser") return Tool.Eraser;
            return Tool.Pen;
        }

        void OnTemp(uint key)
        {
            if (!active || textMode) return;
            if (key == 0x1000 + 'Z') { Undo(); return; }
            if (key == Native.VK_ESCAPE) { if (!escWait) { ExitDraw(Cfg.ClearOnExit); HoldEscFocus(); } return; }
            if (key == Cfg.DK("Text")) { StartText(); return; }
            if (key == Cfg.DK("Erase")) { ClearInk(); return; }
            if (key == Cfg.DK("Whiteboard")) { SetBoard(board == Board.White ? Board.None : Board.White); return; }
            if (key == Cfg.DK("Blackboard")) { SetBoard(board == Board.Black ? Board.None : Board.Black); return; }
            if (key == Cfg.DK("Highlighter")) { highlighter = !highlighter; UpdateCursor(); return; }
            if (key == Cfg.DK("Shapes")) { ToggleShapes(); return; }
            if (key == Cfg.DK("Fade")) { ToggleFade(); return; }
            if (key == Cfg.DK("Eraser"))
            {
                baseTool = baseTool == Tool.Eraser ? Tool.Pen : Tool.Eraser;
                UpdateCursor();
                if (BarOn()) Render(barRect);
                return;
            }
            if (key == Native.VK_UP || key == Native.VK_DOWN)
            {
                float d = key == Native.VK_UP ? 1 : -1;
                if (highlighter) Cfg.HighlighterWidth = Math.Max(4, Math.Min(120, Cfg.HighlighterWidth + d * 3));
                else penWidth = Math.Max(1, Math.Min(60, penWidth + d));
                UpdateCursor();
                return;
            }
            Color c;
            if (Cfg.ColorKeys.TryGetValue(key, out c)) { color = c; UpdateCursor(); }
        }

        // ---------- modes ----------

        // ---------- Esc key-up ----------
        // A registered hotkey swallows the key going DOWN, but the key coming UP still reaches the
        // focused app. Some web apps (Google Slides in present mode) leave on that. So while Esc is
        // physically held we take the keyboard, then hand it straight back.
        void HoldEscFocus()
        {
            if (escFocus || textMode || !Native.IsDown(Native.VK_ESCAPE)) return;
            IntPtr fg = Native.GetForegroundWindow();
            if (fg == IntPtr.Zero || fg == Handle) return;
            escPrev = fg; escFocus = true;
            SetNoActivate(false);
            Native.SetForegroundWindow(Handle);
            timer.Start();
        }

        void ReleaseEscFocus()
        {
            escFocus = false;
            SetNoActivate(true);
            if (escPrev != IntPtr.Zero && Native.IsWindow(escPrev) && Native.GetForegroundWindow() == Handle) Native.SetForegroundWindow(escPrev);
            escPrev = IntPtr.Zero;
        }

        void SetNoActivate(bool on)
        {
            int ex = Native.GetWindowLong(Handle, Native.GWL_EXSTYLE);
            if (on) ex |= Native.WS_EX_NOACTIVATE; else ex &= ~Native.WS_EX_NOACTIVATE;
            Native.SetWindowLong(Handle, Native.GWL_EXSTYLE, ex);
        }

        // ---------- cursor highlight ----------

        class Ripple { public Point At; public long Start; }

        public void SyncHighlight()
        {
            if (Cfg.CursorOn) { if (!hlTimer.Enabled) hlTimer.Start(); }
            else
            {
                hlTimer.Stop();
                ripples.Clear();
                if (hlShown) { hlShown = false; RenderAll(); }
            }
            if (Cfg.CursorOn) { hlForce = true; }
            SyncVisible();
        }

        Rectangle HighlightRect(Point p)
        {
            int r = Cfg.CursorSize / 2 + 12;
            return new Rectangle(p.X - r, p.Y - r, r * 2, r * 2);
        }

        Rectangle RippleRect(Ripple rp)
        {
            int r = (int)(Cfg.CursorSize * 1.2f) + 10;
            return new Rectangle(rp.At.X - r, rp.At.Y - r, r * 2, r * 2);
        }

        const int RIPPLE_MS = 420;

        void HighlightTick()
        {
            long now = clock.ElapsedMilliseconds;
            Native.POINT cp;
            if (!Native.GetCursorPos(out cp)) return;
            Point p = new Point(cp.X - vs.X, cp.Y - vs.Y);
            bool down = Native.IsDown(1);   // left mouse button
            bool moved = p != hlPos;
            if (moved) hlLastMove = now;

            bool show = !active && (Cfg.CursorShow == "always"
                || (Cfg.CursorShow == "moving" && now - hlLastMove < 1500)
                || (Cfg.CursorShow == "click" && down));
            bool spot = Cfg.CursorStyle == "spotlight";

            Rectangle dirty = Rectangle.Empty;
            for (int i = ripples.Count - 1; i >= 0; i--)
            {
                dirty = dirty.IsEmpty ? RippleRect(ripples[i]) : Rectangle.Union(dirty, RippleRect(ripples[i]));
                if (now - ripples[i].Start > RIPPLE_MS) ripples.RemoveAt(i);
            }
            if (Cfg.CursorRipple && down && !hlDownWas && !active)
            {
                Ripple rp = new Ripple(); rp.At = p; rp.Start = now;
                ripples.Add(rp);
                dirty = dirty.IsEmpty ? RippleRect(rp) : Rectangle.Union(dirty, RippleRect(rp));
            }
            hlDownWas = down;

            bool wholeScreen = hlForce || (spot && show != hlShown);
            if (show != hlShown || (show && moved) || hlForce)
            {
                Rectangle a = HighlightRect(hlPos), b = HighlightRect(p);
                dirty = dirty.IsEmpty ? Rectangle.Union(a, b) : Rectangle.Union(dirty, Rectangle.Union(a, b));
            }
            hlPos = p; hlShown = show; hlForce = false;
            if (wholeScreen) RenderAll();
            else if (!dirty.IsEmpty) Render(dirty);
        }

        void DrawHighlight(Graphics g, Rectangle dirty)
        {
            if (active) return;
            long now = clock.ElapsedMilliseconds;
            float d = Cfg.CursorSize;
            RectangleF circle = new RectangleF(hlPos.X - d / 2f, hlPos.Y - d / 2f, d, d);
            int a = Cfg.CursorOpacity * 255 / 100;
            if (hlShown && Cfg.CursorOn)
            {
                string st = Cfg.CursorStyle;
                if (st == "spotlight")
                {
                    using (GraphicsPath path = new GraphicsPath(FillMode.Alternate))
                    {
                        // Whole surface, trimmed by the clip. Filling only the dirty rectangle with anti-aliasing
                        // left soft edges that showed as thin outlines trailing the pointer.
                        path.AddRectangle(new Rectangle(-16, -16, vs.Width + 32, vs.Height + 32));
                        path.AddEllipse(circle);
                        using (SolidBrush b = new SolidBrush(Color.FromArgb(Math.Min(225, a), 0, 0, 0))) g.FillPath(b, path);
                    }
                }
                else if (st == "disc")
                {
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(a, Cfg.CursorColor))) g.FillEllipse(b, circle);
                }
                else if (st == "laser")
                {
                    using (GraphicsPath path = new GraphicsPath())
                    {
                        path.AddEllipse(circle);
                        using (PathGradientBrush pb = new PathGradientBrush(path))
                        {
                            pb.CenterColor = Color.FromArgb(a, Cfg.CursorColor);
                            pb.SurroundColors = new Color[] { Color.FromArgb(0, Cfg.CursorColor) };
                            g.FillPath(pb, path);
                        }
                    }
                    float core = Math.Max(6f, d * 0.22f);
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(Math.Max(a, 200), Cfg.CursorColor))) g.FillEllipse(b, hlPos.X - core / 2f, hlPos.Y - core / 2f, core, core);
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(220, 255, 255, 255))) g.FillEllipse(b, hlPos.X - core / 5f, hlPos.Y - core / 5f, core / 2.5f, core / 2.5f);
                }
                else
                {
                    float w = Math.Max(3f, d / 14f);
                    using (Pen pen = new Pen(Color.FromArgb(a, Cfg.CursorColor), w)) g.DrawEllipse(pen, RectangleF.Inflate(circle, -w / 2f, -w / 2f));
                }
            }
            for (int i = 0; i < ripples.Count; i++)
            {
                float t = (now - ripples[i].Start) / (float)RIPPLE_MS;
                if (t < 0 || t > 1) continue;
                float r = d * (0.35f + 0.8f * t);
                int ra = (int)(230 * (1f - t));
                using (Pen pen = new Pen(Color.FromArgb(ra, Cfg.CursorColor), Math.Max(2f, d / 22f)))
                    g.DrawEllipse(pen, ripples[i].At.X - r, ripples[i].At.Y - r, r * 2, r * 2);
            }
        }

        void SetClickThrough(bool through, bool noActivate)
        {
            int ex = Native.GetWindowLong(Handle, Native.GWL_EXSTYLE);
            if (through) ex |= Native.WS_EX_TRANSPARENT; else ex &= ~Native.WS_EX_TRANSPARENT;
            if (noActivate) ex |= Native.WS_EX_NOACTIVATE; else ex &= ~Native.WS_EX_NOACTIVATE;
            Native.SetWindowLong(Handle, Native.GWL_EXSTYLE, ex);
        }

        void EnterDraw()
        {
            drawMode = DrawMode.On;
            SetClickThrough(false, true);
            Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
            RegisterTemp();
            UpdateCursor();
            if (Cfg.ToolbarMode == "always") LayoutToolbar();
            RenderAll();
            if (tempLost.Count > 0)
            {
                bool esc = tempLost.Contains("Esc");
                ShowToast("Another app is using " + string.Join(", ", tempLost.ToArray()) + ", so " + (tempLost.Count == 1 ? "it" : "they") + " won't work while drawing."
                    + (esc ? " Right-click to leave draw mode." : ""));
            }
        }

        void ExitDraw(bool clear)
        {
            if (!active) return;
            if (textMode) EndText(true);
            CommitCurrent();
            drawMode = DrawMode.Off; erasing = false;
            if (board != Board.None) { board = Board.None; shapes = screenShapes; }
            if (baseTool == Tool.Eraser) baseTool = Tool.Pen;
            UnregisterTemp();
            UnregisterHoldKeys();
            SetClickThrough(true, true);
            if (clear) { shapes.Clear(); holdShapes.Clear(); }
            RenderAll();
            UpdateIdleEsc();
            SaveState();
        }

        void EndHold()
        {
            CommitCurrent();
            if (Cfg.FadeAfterHoldSeconds > 0)
            {
                long at = clock.ElapsedMilliseconds + (long)(Cfg.FadeAfterHoldSeconds * 1000);
                for (int i = 0; i < holdShapes.Count; i++) holdShapes[i].FadeAt = at;
            }
            holdShapes.Clear();
            ExitDraw(false);
            timer.Start();
        }

        void SetBoard(Board b)
        {
            if (textMode) EndText(true);
            CommitCurrent();
            bool was = board != Board.None, now = b != Board.None;
            board = b;
            if (now && !was) { shapes = boardShapes; LayoutToolbar(); }
            if (!now && was) { shapes = screenShapes; }
            RenderAll();
        }

        // The whiteboard is not kept on disk: it lasts until DemoInk quits. This removes a file left by older versions.
        void DiscardSavedBoard()
        {
            string[] files = { Paths.File_("DemoInk-whiteboard.txt"), Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "DemoInk-whiteboard.txt") };
            for (int i = 0; i < files.Length; i++)
            {
                try { if (File.Exists(files[i])) { File.Delete(files[i]); Log.Write("Removed old whiteboard file " + files[i]); } }
                catch (Exception ex) { Log.Write("Could not remove old whiteboard file: " + ex.Message); }
            }
        }

        // ---------- whiteboard toolbar ----------

        void LayoutToolbar()
        {
            Rectangle mon = Screen.FromPoint(Cursor.Position).Bounds;
            mon.Offset(-vs.X, -vs.Y);
            float k = Math.Max(1f, Math.Min(2.5f, mon.Height / 1080f));
            int bs = (int)(38 * k), gap = (int)(4 * k), sep = (int)(14 * k), pad = (int)(8 * k);
            List<BarItem> items = new List<BarItem>();
            if (Cfg.ToolbarCollapsed)
            {
                // Shrunk to a small tab: the current color and a button to open the toolbar again.
                BarItem ex = new BarItem(); ex.Kind = "expand"; items.Add(ex);
                int cw = bs * 2, ch = (int)(bs * 0.8f) + pad;
                barRect = new Rectangle(mon.X + (mon.Width - cw - pad * 2) / 2, mon.Bottom - ch - (int)(34 * k), cw + pad * 2, ch);
                ex.R = new Rectangle(barRect.X + pad, barRect.Y + pad / 2, cw, ch - pad);
                barItems = items;
                return;
            }
            Tool[] tools = { Tool.Pen, Tool.Line, Tool.Arrow, Tool.Rect, Tool.Ellipse, Tool.Text, Tool.Eraser };
            for (int i = 0; i < tools.Length; i++) { BarItem it = new BarItem(); it.Kind = "tool"; it.Tool = tools[i]; items.Add(it); }
            BarItem sp = new BarItem(); sp.Kind = "sep"; items.Add(sp);
            int n = 0;
            foreach (KeyValuePair<uint, Color> kv in Cfg.ColorKeys)
            {
                if (n++ >= 9) break;
                BarItem it = new BarItem(); it.Kind = "color"; it.Color = kv.Value; items.Add(it);
            }
            sp = new BarItem(); sp.Kind = "sep"; items.Add(sp);
            string[] acts = { "undo", "clear", "flip", "min", "close" };
            for (int i = 0; i < acts.Length; i++) { BarItem it = new BarItem(); it.Kind = acts[i]; items.Add(it); }

            int w = pad * 2;
            for (int i = 0; i < items.Count; i++) w += (items[i].Kind == "sep" ? sep : bs) + (i > 0 ? gap : 0);
            int h = bs + pad * 2;
            barRect = new Rectangle(mon.X + (mon.Width - w) / 2, mon.Bottom - h - (int)(34 * k), w, h);
            int x = barRect.X + pad;
            for (int i = 0; i < items.Count; i++)
            {
                int iw = items[i].Kind == "sep" ? sep : bs;
                items[i].R = new Rectangle(x, barRect.Y + pad, iw, bs);
                x += iw + gap;
            }
            barItems = items;
        }

        void ToolbarClick(Point p)
        {
            for (int i = 0; i < barItems.Count; i++)
            {
                BarItem it = barItems[i];
                if (!it.R.Contains(p) || it.Kind == "sep") continue;
                if (textMode) EndText(true);
                if (it.Kind == "tool")
                {
                    if (it.Tool == Tool.Text) { baseTool = Tool.Pen; StartText(); }
                    else baseTool = it.Tool;
                }
                else if (it.Kind == "color") color = it.Color;
                else if (it.Kind == "undo") Undo();
                else if (it.Kind == "clear") ClearInk();
                else if (it.Kind == "flip")
                {
                    if (board == Board.None) { SetBoard(Board.White); UpdateCursor(); return; }
                    board = board == Board.White ? Board.Black : Board.White;
                    RenderAll();
                }
                else if (it.Kind == "close") { ExitDraw(Cfg.ClearOnExit); return; }
                else if (it.Kind == "min" || it.Kind == "expand")
                {
                    Rectangle old = barRect;
                    Cfg.ToolbarCollapsed = it.Kind == "min";
                    LayoutToolbar();
                    overBar = barRect.Contains(p); ApplyCursor();
                    Render(Rectangle.Union(old, barRect));
                    SaveSettings();
                    return;
                }
                UpdateCursor();
                Render(barRect);
                return;
            }
        }

        static void PaintToolbar(Graphics g, Rectangle barRect, List<BarItem> barItems, bool light, Color color, Tool baseTool, bool textMode)
        {
            Color fill = light ? Color.FromArgb(252, 252, 253) : Color.FromArgb(0x24, 0x24, 0x27);
            Color edge = light ? Color.FromArgb(210, 212, 218) : Color.FromArgb(0x4A, 0x4A, 0x50);
            Color ink = light ? Color.FromArgb(40, 42, 48) : Color.FromArgb(0xF2, 0xF2, 0xF3);
            Color accent = Color.FromArgb(0x0A, 0x84, 0xFF);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            RectangleF br = barRect;
            for (int i = 6; i >= 1; i--)
                using (GraphicsPath sh = Rounded(RectangleF.Inflate(br, i, i), br.Height / 2f + i))
                using (SolidBrush sb = new SolidBrush(Color.FromArgb(light ? 5 : 9, 0, 0, 0))) g.FillPath(sb, sh);
            using (GraphicsPath p = Rounded(br, br.Height / 2f))
            {
                using (SolidBrush b = new SolidBrush(fill)) g.FillPath(b, p);
                using (Pen pen = new Pen(edge)) g.DrawPath(pen, p);
            }
            for (int i = 0; i < barItems.Count; i++)
            {
                BarItem it = barItems[i];
                RectangleF r = it.R;
                float u = r.Height;
                float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f;
                if (it.Kind == "sep")
                {
                    using (Pen pen = new Pen(edge)) g.DrawLine(pen, cx, r.Y + u * 0.2f, cx, r.Bottom - u * 0.2f);
                    continue;
                }
                if (it.Kind == "color")
                {
                    float d = u * 0.52f;
                    using (SolidBrush b = new SolidBrush(it.Color)) g.FillEllipse(b, cx - d / 2, cy - d / 2, d, d);
                    using (Pen pen = new Pen(Color.FromArgb(70, ink))) g.DrawEllipse(pen, cx - d / 2, cy - d / 2, d, d);
                    if (it.Color.ToArgb() == color.ToArgb())
                        using (Pen pen = new Pen(accent, Math.Max(2f, u * 0.06f))) g.DrawEllipse(pen, cx - d / 2 - u * 0.11f, cy - d / 2 - u * 0.11f, d + u * 0.22f, d + u * 0.22f);
                    continue;
                }
                bool selected = it.Kind == "tool" && ((it.Tool == Tool.Text && textMode) || (!textMode && it.Tool == baseTool));
                if (selected)
                    using (GraphicsPath sp = Rounded(RectangleF.Inflate(r, -u * 0.06f, -u * 0.06f), u * 0.24f))
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(light ? 46 : 80, accent))) g.FillPath(b, sp);
                Color c = selected ? accent : ink;
                float a = u * 0.22f;
                using (Pen pen = new Pen(c, Math.Max(1.6f, u * 0.055f)))
                using (SolidBrush fb = new SolidBrush(c))
                {
                    pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round; pen.LineJoin = LineJoin.Round;
                    if (it.Kind == "tool")
                    {
                        if (it.Tool == Tool.Pen) g.DrawBezier(pen, cx - a, cy + a * 0.5f, cx - a * 0.3f, cy - a * 1.6f, cx + a * 0.3f, cy + a * 1.6f, cx + a, cy - a * 0.5f);
                        else if (it.Tool == Tool.Line) g.DrawLine(pen, cx - a, cy + a, cx + a, cy - a);
                        else if (it.Tool == Tool.Arrow)
                        {
                            g.DrawLine(pen, cx - a, cy + a, cx + a, cy - a);
                            g.DrawLines(pen, new PointF[] { new PointF(cx + a * 0.05f, cy - a), new PointF(cx + a, cy - a), new PointF(cx + a, cy - a * 0.05f) });
                        }
                        else if (it.Tool == Tool.Rect) g.DrawRectangle(pen, cx - a, cy - a * 0.75f, a * 2, a * 1.5f);
                        else if (it.Tool == Tool.Ellipse) g.DrawEllipse(pen, cx - a * 1.05f, cy - a * 0.78f, a * 2.1f, a * 1.56f);
                        else if (it.Tool == Tool.Text)
                        {
                            g.DrawLine(pen, cx - a * 0.85f, cy - a, cx + a * 0.85f, cy - a);
                            g.DrawLine(pen, cx, cy - a, cx, cy + a);
                        }
                        else if (it.Tool == Tool.Eraser)
                        {
                            PointF[] body = { new PointF(cx - a * 1.05f, cy + a * 0.25f), new PointF(cx + a * 0.1f, cy - a * 0.9f), new PointF(cx + a * 1.05f, cy + a * 0.05f), new PointF(cx - a * 0.1f, cy + a * 1.0f) };
                            g.DrawPolygon(pen, body);
                            g.DrawLine(pen, cx - a * 0.5f, cy - a * 0.3f, cx + a * 0.45f, cy + a * 0.6f);
                        }
                    }
                    else if (it.Kind == "undo")
                    {
                        g.DrawArc(pen, cx - a, cy - a * 0.7f, a * 2f, a * 1.7f, 200, 250);
                        g.DrawLines(pen, new PointF[] { new PointF(cx - a * 1.25f, cy - a * 1.0f), new PointF(cx - a * 0.95f, cy - a * 0.25f), new PointF(cx - a * 0.2f, cy - a * 0.5f) });
                    }
                    else if (it.Kind == "clear")
                    {
                        g.DrawLine(pen, cx - a, cy - a * 0.75f, cx + a, cy - a * 0.75f);
                        g.DrawLine(pen, cx - a * 0.35f, cy - a * 1.1f, cx + a * 0.35f, cy - a * 1.1f);
                        g.DrawLines(pen, new PointF[] { new PointF(cx - a * 0.75f, cy - a * 0.75f), new PointF(cx - a * 0.6f, cy + a), new PointF(cx + a * 0.6f, cy + a), new PointF(cx + a * 0.75f, cy - a * 0.75f) });
                    }
                    else if (it.Kind == "flip")
                    {
                        g.DrawEllipse(pen, cx - a, cy - a, a * 2, a * 2);
                        g.FillPie(fb, cx - a, cy - a, a * 2, a * 2, 90, 180);
                    }
                    else if (it.Kind == "min")
                        g.DrawLines(pen, new PointF[] { new PointF(cx - a * 0.8f, cy - a * 0.35f), new PointF(cx, cy + a * 0.45f), new PointF(cx + a * 0.8f, cy - a * 0.35f) });
                    else if (it.Kind == "expand")
                    {
                        float d = u * 0.5f, dx = r.X + r.Width * 0.3f;
                        using (SolidBrush b = new SolidBrush(color)) g.FillEllipse(b, dx - d / 2, cy - d / 2, d, d);
                        using (Pen ep = new Pen(Color.FromArgb(70, ink))) g.DrawEllipse(ep, dx - d / 2, cy - d / 2, d, d);
                        float ex = r.X + r.Width * 0.7f, ea = u * 0.28f;
                        g.DrawLines(pen, new PointF[] { new PointF(ex - ea * 0.8f, cy + ea * 0.35f), new PointF(ex, cy - ea * 0.45f), new PointF(ex + ea * 0.8f, cy + ea * 0.35f) });
                    }
                    else if (it.Kind == "close")
                    {
                        g.DrawLine(pen, cx - a * 0.8f, cy - a * 0.8f, cx + a * 0.8f, cy + a * 0.8f);
                        g.DrawLine(pen, cx + a * 0.8f, cy - a * 0.8f, cx - a * 0.8f, cy + a * 0.8f);
                    }
                }
            }
        }

        void DrawToolbar(Graphics g) { PaintToolbar(g, barRect, barItems, board == Board.White, color, baseTool, textMode); }

        static GraphicsPath Rounded(RectangleF r, float radius)
        {
            GraphicsPath p = new GraphicsPath();
            float d = Math.Max(0.5f, Math.Min(radius * 2, Math.Min(r.Width, r.Height)));
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        // ---------- eraser ----------

        bool Hit(Shape s, Point p, float radius)
        {
            Rectangle hb = s.Bounds(this);
            if (s.Kind != Tool.Text) hb.Inflate((int)radius + 1, (int)radius + 1);   // bounds only cover the ink, the eraser reaches further
            if (!hb.Contains(p)) return false;
            if (s.Kind == Tool.Text) return true;
            if (s.Pts.Count == 0) return false;
            Point a = s.Pts[0], b = s.Pts[s.Pts.Count - 1];
            if (s.Pts.Count == 1 || (s.Kind != Tool.Pen && a == b))
            {
                float dx = p.X - a.X, dy = p.Y - a.Y;
                return dx * dx + dy * dy <= (radius + s.Width) * (radius + s.Width);
            }
            using (GraphicsPath path = new GraphicsPath())
            using (Pen pen = new Pen(Color.Black, s.Width + radius * 2))
            {
                if (s.Kind == Tool.Pen) path.AddLines(s.PtArray());
                else if (s.Kind == Tool.Line || s.Kind == Tool.Arrow) path.AddLine(a, b);
                else
                {
                    Rectangle r = Rectangle.FromLTRB(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));
                    if (r.Width < 1 || r.Height < 1) return true;
                    if (s.Kind == Tool.Rect) path.AddRectangle(r); else path.AddEllipse(r);
                }
                return path.IsOutlineVisible(p, pen);
            }
        }

        void EraseAt(Point p)
        {
            Rectangle dirty = Rectangle.Empty;
            for (int i = shapes.Count - 1; i >= 0; i--)
            {
                if (!Hit(shapes[i], p, 10f)) continue;
                Rectangle b = shapes[i].Bounds(this);
                dirty = dirty.IsEmpty ? b : Rectangle.Union(dirty, b);
                holdShapes.Remove(shapes[i]);
                shapes.RemoveAt(i);
            }
            if (!dirty.IsEmpty) Render(dirty);
        }


        public void ClearInk()
        {
            shapes.Clear(); holdShapes.Clear(); cur = null; drawing = false;
            if (textShape != null) textShape.Text = "";
            RenderAll();
            UpdateIdleEsc();
        }

        void Undo()
        {
            if (shapes.Count == 0) return;
            Shape s = shapes[shapes.Count - 1];
            shapes.RemoveAt(shapes.Count - 1);
            bool held = holdShapes.Remove(s);
            lastLine = null;
            if (s.Raw != null)
            {
                // A shape that snapped clean goes back to how it was drawn.
                Shape r = s.Raw;
                r.FadeAt = s.FadeAt; r.Alpha = s.Alpha;
                for (int i = shapes.Count - 1; i >= 0; i--) if (shapes[i].FadeMs > 0 && shapes[i].Pts == r.Pts) shapes.RemoveAt(i);
                shapes.Add(r);
                if (held) holdShapes.Add(r);
                Render(Rectangle.Union(s.Bounds(this), r.Bounds(this)));
                return;
            }
            Render(s.Bounds(this));
        }

        void Tick()
        {
            long now = clock.ElapsedMilliseconds;
            ExpireToast(now);
            if (escFocus && !Native.IsDown(Native.VK_ESCAPE)) ReleaseEscFocus();
            if (escWait && !Native.IsDown(Native.VK_ESCAPE)) escWait = false;
            if (escHeldId >= 0 && !Native.IsDown(Native.VK_ESCAPE)) { Native.UnregisterHotKey(Handle, escHeldId); escHeldId = -1; }
            if (keyDown && !Native.IsDown(holdVk))
            {
                drawMode = DrawMode.On;
                UnregisterHoldKeys();
                bool held = Cfg.ActivationMode == "hold" || drewWhileDown || (now - activatedAt) > Cfg.HoldThresholdMs;
                if (held) EndHold();
                else if (BarOn()) Render(barRect);    // it was a tap: draw mode stays on, so the toolbar can appear
            }

            bool fading = false;
            Rectangle dirty = Rectangle.Empty;
            for (int i = shapes.Count - 1; i >= 0; i--)
            {
                Shape s = shapes[i];
                if (s.FadeAt == 0) continue;
                fading = true;
                long t = now - s.FadeAt;
                if (t < 0) continue;
                Rectangle b = s.Bounds(this);
                dirty = dirty.IsEmpty ? b : Rectangle.Union(dirty, b);
                int len = s.FadeMs > 0 ? s.FadeMs : FADE_MS;
                if (t >= len) shapes.RemoveAt(i); else s.Alpha = 1f - (float)t / len;
            }
            if (!dirty.IsEmpty) Render(dirty);
            UpdateIdleEsc();
            if (!fading && !TickNeeded()) timer.Stop();
        }

        // The 15 ms timer only has to run while something is waiting for a key to be released or a toast to expire.
        bool TickNeeded()
        {
            if (keyDown || escHeldId >= 0 || escWait || escFocus || toast != null) return true;
            return idleEsc && (active || (screenShapes.Count == 0 && !Program.TimerOpen));   // idle Esc is about to be dropped
        }

        // ---------- drawing ----------

        void MouseDown(Point p)
        {
            if (BarOn() && barRect.Contains(p)) { ToolbarClick(p); return; }
            if (textMode)
            {
                CommitText();
                textAnchor = p;
                return;
            }
            if (baseTool == Tool.Eraser)
            {
                if (keyDown) drewWhileDown = true;
                erasing = true;
                Native.SetCapture(Handle);
                EraseAt(p);
                return;
            }
            Tool t = baseTool;
            if (keyDown) drewWhileDown = true;
            else if (baseTool == Tool.Pen)
            {
                bool ctrl = Native.IsDown(Native.VK_CONTROL), shift = Native.IsDown(Native.VK_SHIFT);
                if (ctrl && shift) t = Tool.Arrow; else if (ctrl) t = Tool.Rect; else if (shift) t = Tool.Line;
            }
            cur = new Shape();
            cur.Kind = t;
            if (highlighter) { cur.Color = Color.FromArgb(Cfg.HighlighterOpacity * 255 / 100, color); cur.Width = Cfg.HighlighterWidth; }
            else { cur.Color = color; cur.Width = penWidth; }
            cur.Pts.Add(p);
            if (t != Tool.Pen) cur.Pts.Add(p);
            drawing = true;
            Native.SetCapture(Handle);
            Render(cur.Bounds(this));
        }

        void MouseMove(Point p)
        {
            mouse = p;
            bool over = BarOn() && barRect.Contains(p) && !drawing && !erasing;
            if (over != overBar) { overBar = over; ApplyCursor(); }
            if (erasing) { EraseAt(p); return; }
            if (textMode) { if (textShape == null) textAnchor = p; return; }
            if (!drawing || cur == null) return;
            if (cur.Kind == Tool.Pen)
            {
                Point last = cur.Pts[cur.Pts.Count - 1];
                if (last == p) return;
                cur.Pts.Add(p);
                int pad = (int)cur.Width + 4;
                Rectangle seg = Rectangle.FromLTRB(Math.Min(last.X, p.X) - pad, Math.Min(last.Y, p.Y) - pad, Math.Max(last.X, p.X) + pad, Math.Max(last.Y, p.Y) + pad);
                if (cur.Color.A == 255)
                {
                    // Opaque ink: just add the new segment, no need to repaint what is under it.
                    seg.Intersect(new Rectangle(0, 0, vs.Width, vs.Height));
                    if (seg.Width <= 0 || seg.Height <= 0) return;
                    long t0 = perfOn ? Stopwatch.GetTimestamp() : 0;
                    using (Graphics g = Graphics.FromImage(surface))
                    using (Pen pen = MakePen(cur))
                    {
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        g.DrawLine(pen, last, p);
                    }
                    Push(seg);
                    if (perfOn) PerfFrame("pen segment", t0, seg);
                }
                else Render(Rectangle.Union(seg, SegmentTail(cur, pad)));
            }
            else
            {
                Rectangle before = cur.Bounds(this);
                cur.Pts[1] = p;
                Render(Rectangle.Union(before, cur.Bounds(this)));
            }
        }

        // See-through ink has to be redrawn as one path, so repaint the recent part of the stroke.
        // Everything outside the new segment is already right, so the last few points are plenty.
        Rectangle SegmentTail(Shape s, int pad)
        {
            int n = s.Pts.Count;
            if (n == 0) return Rectangle.Empty;
            int l = int.MaxValue, t = int.MaxValue, r = int.MinValue, b = int.MinValue;
            for (int i = Math.Max(0, n - 8); i < n; i++)
            {
                Point p = s.Pts[i];
                if (p.X < l) l = p.X; if (p.X > r) r = p.X;
                if (p.Y < t) t = p.Y; if (p.Y > b) b = p.Y;
            }
            return Rectangle.FromLTRB(l - pad, t - pad, r + pad, b + pad);
        }

        void MouseUp(Point p)
        {
            if (erasing) { erasing = false; Native.ReleaseCapture(); return; }
            if (!drawing) return;
            Native.ReleaseCapture();
            CommitCurrent();
        }

        void CommitCurrent()
        {
            if (cur == null) { drawing = false; return; }
            Shape s = cur;
            cur = null; drawing = false;
            bool empty = s.Kind != Tool.Pen && s.Pts.Count > 1 && s.Pts[0] == s.Pts[1];
            if (!empty && s.Kind == Tool.Pen && Cfg.SmartShapes)
            {
                if (MakeArrowHead(s)) return;
                s = Snap(s);
            }
            if (!empty)
            {
                shapes.Add(s);
                if (keyDown) holdShapes.Add(s);
                else if (Cfg.FadeInToggleSeconds > 0 && board == Board.None)
                {
                    s.FadeAt = clock.ElapsedMilliseconds + (long)(Cfg.FadeInToggleSeconds * 1000);
                    timer.Start();
                }
            }
            Render(s.Raw != null ? Rectangle.Union(s.Bounds(this), s.Raw.Bounds(this)) : s.Bounds(this));
        }

        // ---------- clean shapes ----------

        // Swap a rough stroke for the clean shape it looks like. The stroke stays briefly and fades,
        // so the audience sees it snap. Returns the stroke unchanged when it is not a shape.
        Shape Snap(Shape s)
        {
            Tool kind; Point a, b;
            if (!ShapeFit.Fit(s.Pts, out kind, out a, out b)) { lastLine = null; return s; }
            if (kind == Tool.Arrow && Cfg.ArrowHeadAtStart) { Point t = a; a = b; b = t; }   // the head goes at the tip either way
            Shape c = new Shape();
            c.Kind = kind; c.Color = s.Color; c.Width = s.Width;
            c.Pts.Add(a); c.Pts.Add(b);
            c.Raw = s;
            AddGhost(s);
            if (kind == Tool.Line) { lastLine = c; lastLineAt = clock.ElapsedMilliseconds; } else lastLine = null;
            return c;
        }

        // A V drawn at the end of a line that just snapped turns that line into an arrow.
        bool MakeArrowHead(Shape s)
        {
            Shape line = lastLine;
            lastLine = null;
            if (line == null || shapes.Count == 0 || shapes[shapes.Count - 1] != line || line.Kind != Tool.Line) return false;
            if (clock.ElapsedMilliseconds - lastLineAt > 5000) return false;
            Point tip;
            if (!ShapeFit.IsHeadFor(s.Pts, line.Pts[0], line.Pts[1], out tip)) return false;
            Rectangle before = line.Bounds(this);
            Shape plain = new Shape();               // Ctrl+Z gives the line back
            plain.Kind = Tool.Line; plain.Color = line.Color; plain.Width = line.Width; plain.Raw = line.Raw;
            plain.Pts.AddRange(line.Pts);
            Point other = line.Pts[0] == tip ? line.Pts[1] : line.Pts[0];
            line.Kind = Tool.Arrow;
            line.Pts.Clear();
            if (Cfg.ArrowHeadAtStart) { line.Pts.Add(tip); line.Pts.Add(other); } else { line.Pts.Add(other); line.Pts.Add(tip); }
            line.Raw = plain;
            shapes.Remove(line);
            AddGhost(s);
            shapes.Add(line);
            Render(Rectangle.Union(Rectangle.Union(before, line.Bounds(this)), s.Bounds(this)));
            return true;
        }

        void AddGhost(Shape s)
        {
            Shape g = new Shape();
            g.Kind = Tool.Pen; g.Color = s.Color; g.Width = s.Width; g.Pts = s.Pts;
            g.FadeAt = clock.ElapsedMilliseconds; g.FadeMs = SNAP_MS;
            shapes.Add(g);
            timer.Start();
        }

        void ToggleShapes()
        {
            Cfg.SmartShapes = !Cfg.SmartShapes;
            lastLine = null;
            ShowToast(Cfg.SmartShapes ? "Clean shapes on. Rough circles, boxes, lines and arrows snap into shape." : "Clean shapes off. Ink stays as you draw it.");
            SaveSettings();
        }

        // Fading on: everything already on the screen starts to fade too, so this also tidies up.
        void ToggleFade()
        {
            long now = clock.ElapsedMilliseconds;
            Rectangle dirty = Rectangle.Empty;
            if (Cfg.FadeInToggleSeconds > 0)
            {
                lastFadeSeconds = Cfg.FadeInToggleSeconds;
                Cfg.FadeInToggleSeconds = 0;
                for (int i = 0; i < screenShapes.Count; i++)
                {
                    Shape s = screenShapes[i];
                    if (s.FadeAt == 0 || s.FadeMs > 0 || holdShapes.Contains(s)) continue;
                    s.FadeAt = 0; s.Alpha = 1f;
                    dirty = dirty.IsEmpty ? s.Bounds(this) : Rectangle.Union(dirty, s.Bounds(this));
                }
                ShowToast("Fading ink off. Ink stays until you clear it.");
            }
            else
            {
                Cfg.FadeInToggleSeconds = lastFadeSeconds;
                long at = now + (long)(lastFadeSeconds * 1000);
                for (int i = 0; i < screenShapes.Count; i++)
                    if (screenShapes[i].FadeAt == 0 && !holdShapes.Contains(screenShapes[i])) screenShapes[i].FadeAt = at;
                timer.Start();
                ShowToast("Fading ink on. Each mark fades " + lastFadeSeconds.ToString("0.#", CultureInfo.InvariantCulture) + " s after you draw it.");
            }
            if (!dirty.IsEmpty) Render(dirty);
            SaveSettings();
        }

        void SaveSettings()
        {
            try { Cfg.Save(); } catch (Exception ex) { Log.Write("Save settings: " + ex.Message); }
        }

        // ---------- text ----------

        void StartText()
        {
            if (textMode) return;
            CommitCurrent();
            textMode = true; textShape = null;
            Native.POINT cp;
            if (Native.GetCursorPos(out cp)) textAnchor = new Point(cp.X - vs.X, cp.Y - vs.Y); else textAnchor = mouse;
            prevFg = Native.GetForegroundWindow();
            UnregisterTemp();              // so letters reach the text box instead of acting as shortcuts
            SetClickThrough(false, false);
            Native.SetForegroundWindow(Handle);
            UpdateCursor();
        }

        void CommitText()
        {
            if (textShape == null) return;
            Shape s = textShape;
            textShape = null;
            if (s.Text.Trim().Length > 0)
            {
                shapes.Add(s);
                if (Cfg.FadeInToggleSeconds > 0 && board == Board.None) { s.FadeAt = clock.ElapsedMilliseconds + (long)(Cfg.FadeInToggleSeconds * 1000); timer.Start(); }
            }
            Render(s.Bounds(this));
        }

        void EndText(bool restoreFocus)
        {
            if (!textMode || endingText) return;
            endingText = true;
            CommitText();
            textMode = false;
            SetClickThrough(false, true);
            if (restoreFocus && prevFg != IntPtr.Zero && prevFg != Handle && Native.IsWindow(prevFg)) Native.SetForegroundWindow(prevFg);
            if (active) RegisterTemp();
            UpdateCursor();
            endingText = false;
        }

        void TextChar(char c)
        {
            if (!textMode) return;
            if (c == '\b')
            {
                if (textShape == null || textShape.Text.Length == 0) return;
                Rectangle before = textShape.Bounds(this);
                textShape.Text = textShape.Text.Substring(0, textShape.Text.Length - 1);
                Render(before);
                return;
            }
            if (c == '\r') c = '\n';
            if (c < 32 && c != '\n') return;
            if (textShape == null)
            {
                textShape = new Shape();
                textShape.Kind = Tool.Text; textShape.Color = color; textShape.FontSize = Cfg.FontSize;
                textShape.Pts.Add(new Point(textAnchor.X, textAnchor.Y - (int)(Cfg.FontSize * 0.6f)));
            }
            textShape.Text += c;
            Render(textShape.Bounds(this));
        }

        void TextKey(int vk)
        {
            if (vk == Native.VK_ESCAPE) { escWait = true; timer.Start(); EndText(true); return; }
            if (vk == Native.VK_UP || vk == Native.VK_DOWN)
            {
                Cfg.FontSize = Math.Max(10, Math.Min(300, Cfg.FontSize + (vk == Native.VK_UP ? 4 : -4)));
                if (textShape != null)
                {
                    Rectangle before = textShape.Bounds(this);
                    textShape.FontSize = Cfg.FontSize;
                    Render(Rectangle.Union(before, textShape.Bounds(this)));
                }
            }
        }

        // ---------- cursor ----------

        void UpdateCursor()
        {
            Cursor old = dotCursor; IntPtr oldIcon = dotIcon;
            float w = baseTool == Tool.Eraser ? 22 : highlighter ? Cfg.HighlighterWidth : penWidth;
            int d = (int)Math.Max(6, Math.Min(60, w));
            int size = d + 8;
            try
            {
                using (Bitmap bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb))
                {
                    using (Graphics g = Graphics.FromImage(bmp))
                    {
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        float o = (size - d) / 2f;
                        if (baseTool != Tool.Eraser)
                            using (SolidBrush b = new SolidBrush(Color.FromArgb(highlighter ? 140 : 255, color))) g.FillEllipse(b, o, o, d, d);
                        using (Pen p = new Pen(Color.FromArgb(200, 255, 255, 255), 1.5f)) g.DrawEllipse(p, o, o, d, d);
                        using (Pen p = new Pen(Color.FromArgb(160, 0, 0, 0), 1f)) g.DrawEllipse(p, o - 1.5f, o - 1.5f, d + 3, d + 3);
                    }
                    dotIcon = bmp.GetHicon();
                    dotCursor = new Cursor(dotIcon);
                }
            }
            catch { dotCursor = null; dotIcon = IntPtr.Zero; }
            if (old != null) old.Dispose();
            if (oldIcon != IntPtr.Zero) Native.DestroyIcon(oldIcon);
            ApplyCursor();
        }

        void ApplyCursor()
        {
            Cursor c = overBar ? Cursors.Arrow
                : textMode ? Cursors.IBeam
                : baseTool == Tool.Eraser ? (dotCursor != null ? dotCursor : Cursors.Cross)
                : Cfg.Indicator == "crosshair" ? Cursors.Cross
                : Cfg.Indicator == "arrow" ? Cursors.Arrow
                : (dotCursor != null ? dotCursor : Cursors.Cross);
            Native.SetCursor(c.Handle);
        }

        // ---------- messages ----------

        // WinForms routes keys for non-Control windows through IsDialogMessage, which eats them.
        // Take our own keyboard messages before that happens.
        public bool PreFilterMessage(ref Message m)
        {
            if (!textMode || m.HWnd != Handle) return false;
            if (m.Msg == WM_KEYDOWN || m.Msg == 0x104)
            {
                Native.MSG msg = new Native.MSG();
                msg.hwnd = m.HWnd; msg.message = m.Msg; msg.wParam = m.WParam; msg.lParam = m.LParam;
                Native.TranslateMessage(ref msg);
                try { TextKey((int)m.WParam); } catch (Exception ex) { Log.Write("Error: " + ex); }
                return true;
            }
            if (m.Msg == WM_CHAR)
            {
                try { TextChar((char)(int)m.WParam); } catch (Exception ex) { Log.Write("Error: " + ex); }
                return true;
            }
            if (m.Msg == 0x101 || m.Msg == 0x105 || m.Msg == 0x106) return true;
            return false;
        }

        static Point PointFrom(IntPtr lParam)
        {
            int v = unchecked((int)(long)lParam);
            return new Point((short)(v & 0xFFFF), (short)((v >> 16) & 0xFFFF));
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.ShowSettingsMsg && Native.ShowSettingsMsg != 0) { Program.ShowSettings(); return; }
            try
            {
                switch (m.Msg)
                {
                    case WM_HOTKEY:
                        {
                            int id = (int)m.WParam;
                            string name; uint key;
                            if (globalIds.TryGetValue(id, out name)) OnGlobal(name);
                            else if (tempIds.TryGetValue(id, out key)) OnTemp(key);
                            else if (holdIds.TryGetValue(id, out key)) OnHoldKey(key);
                            else if (id == IDLE_ESC_ID)
                            {
                                // Esc outside draw mode: clear leftover ink first, otherwise close the break timer.
                                if (!active) { if (screenShapes.Count > 0) ClearInk(); else Program.CloseTimer(); HoldEscFocus(); }
                            }
                            return;
                        }
                    case WM_MOUSEACTIVATE:
                        if (!textMode) { m.Result = new IntPtr(3); return; } // MA_NOACTIVATE
                        break;
                    case WM_SETCURSOR:
                        if (active) { ApplyCursor(); m.Result = new IntPtr(1); return; }
                        break;
                    case WM_LBUTTONDOWN: if (active) MouseDown(PointFrom(m.LParam)); return;
                    case WM_MOUSEMOVE: if (active) MouseMove(PointFrom(m.LParam)); return;
                    case WM_LBUTTONUP: if (active) MouseUp(PointFrom(m.LParam)); return;
                    case WM_RBUTTONDOWN: return;
                    case WM_RBUTTONUP:
                        // Leave on button UP so the click never reaches the app underneath.
                        if (active && !keyDown) { if (textMode) EndText(true); else ExitDraw(Cfg.ClearOnExit); }
                        return;
                    case WM_KILLFOCUS:
                        if (textMode && !endingText) { EndText(false); ExitDraw(false); }
                        break;
                    case WM_DISPLAYCHANGE:
                        BuildSurface(); RenderAll();
                        break;
                }
            }
            catch (Exception ex) { Log.Write("Error: " + ex); }
            base.WndProc(ref m);
        }

        public void StartFromMenu()
        {
            if (active) return;
            activeName = "Draw"; baseTool = Tool.Pen;
            EnterDraw();
        }

        // The settings object is shared and edited in place; this reacts to whatever changed in it.
        // Hotkeys are only re-registered, and draw mode only left, when a key binding changed.
        Color appliedDefault; float appliedPen; string appliedSig = "", lastStateKey = "";

        string HotkeySig()
        {
            StringBuilder b = new StringBuilder();
            for (int i = 0; i < Settings.KeyNames.Length; i++)
            {
                HotKey h;
                b.Append(Cfg.Keys.TryGetValue(Settings.KeyNames[i], out h) && h.Valid ? h.Mods + ":" + h.Vk : "-").Append(',');
            }
            foreach (KeyValuePair<uint, HotKey> kv in Cfg.ColorHot) b.Append(kv.Key).Append('=').Append(kv.Value.Valid ? kv.Value.Mods + ":" + kv.Value.Vk : "-").Append(',');
            b.Append('|');
            foreach (uint k in Cfg.ColorKeys.Keys) b.Append(k).Append(',');
            b.Append('|');
            for (int i = 0; i < Settings.DrawKeyNames.Length; i++) b.Append(Cfg.DK(Settings.DrawKeyNames[i])).Append(',');
            return b.ToString();
        }

        public void ApplySettings(Settings cfg)
        {
            Cfg = cfg;
            string sig = HotkeySig();
            if (sig != appliedSig)
            {
                ExitDraw(false);   // the draw-mode keys were registered from the old bindings
                RegisterGlobal();
                appliedSig = sig;
            }
            if (cfg.DefaultColor.ToArgb() != appliedDefault.ToArgb()) { color = cfg.DefaultColor; appliedDefault = cfg.DefaultColor; }
            if (cfg.PenWidth != appliedPen) { penWidth = cfg.PenWidth; appliedPen = cfg.PenWidth; }
            SyncHighlight();
            if (active) { if (Cfg.ToolbarMode == "always" || board != Board.None) LayoutToolbar(); UpdateCursor(); RenderAll(); }
            SaveState();
        }

        public void ResetWorkingState()
        {
            color = Cfg.DefaultColor; penWidth = Cfg.PenWidth;
            appliedDefault = Cfg.DefaultColor; appliedPen = Cfg.PenWidth;
        }

        string StateKey()
        {
            return color.ToArgb() + "|" + penWidth.ToString(CultureInfo.InvariantCulture) + "|" + Cfg.HighlighterWidth.ToString(CultureInfo.InvariantCulture) + "|" + Cfg.FontSize.ToString(CultureInfo.InvariantCulture);
        }

        // Remember color, pen width, highlighter width and font size for the next launch.
        public void SaveState()
        {
            string key = StateKey();
            if (key == lastStateKey) return;
            lastStateKey = key;
            Cfg.StateColor = color; Cfg.StatePenWidth = penWidth;
            try { Cfg.Save(); } catch (Exception ex) { Log.Write("Save state: " + ex.Message); }
        }

        public void Shutdown()
        {
            timer.Stop();
            hlTimer.Stop();
            SaveState();
            UnregisterTemp();
            UnregisterHoldKeys();
            SetIdleEsc(false, true);
            if (escHeldId >= 0) Native.UnregisterHotKey(Handle, escHeldId);
            foreach (int id in globalIds.Keys) Native.UnregisterHotKey(Handle, id);
            DestroyHandle();
            FreeSurface();
            FreeFonts();
        }
    }

    // ---------- dark UI kit ----------

    static class Theme
    {
        public static readonly Color Bg = Color.FromArgb(0x16, 0x16, 0x18), Card = Color.FromArgb(0x24, 0x24, 0x27), Hover = Color.FromArgb(0x2E, 0x2E, 0x32);
        public static readonly Color Border = Color.FromArgb(0x3A, 0x3A, 0x3F), TextC = Color.FromArgb(0xF2, 0xF2, 0xF3), Dim = Color.FromArgb(0x9A, 0x9A, 0xA0);
        public static readonly Color Accent = Color.FromArgb(0x0A, 0x84, 0xFF), AccentHover = Color.FromArgb(0x3B, 0x9B, 0xFF);
        public static readonly Color Warn = Color.FromArgb(0xFF, 0x9F, 0x0A), Good = Color.FromArgb(0x5F, 0xD8, 0x8E);

        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        // Asks Windows 11 to round a borderless window's corners. Ignored where unsupported.
        public static void RoundCorners(IntPtr h) { try { int v = 2; DwmSetWindowAttribute(h, 33, ref v, 4); } catch { } }

        public static GraphicsPath Rounded(RectangleF r, float radius)
        {
            GraphicsPath p = new GraphicsPath();
            float d = Math.Max(0.5f, Math.Min(radius * 2, Math.Min(r.Width, r.Height)));
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public const ControlStyles Painted = ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw;
    }

    class DarkColors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground { get { return Theme.Card; } }
        public override Color ImageMarginGradientBegin { get { return Theme.Card; } }
        public override Color ImageMarginGradientMiddle { get { return Theme.Card; } }
        public override Color ImageMarginGradientEnd { get { return Theme.Card; } }
        public override Color MenuBorder { get { return Theme.Border; } }
        public override Color MenuItemBorder { get { return Theme.Hover; } }
        public override Color MenuItemSelected { get { return Theme.Hover; } }
        public override Color MenuItemSelectedGradientBegin { get { return Theme.Hover; } }
        public override Color MenuItemSelectedGradientEnd { get { return Theme.Hover; } }
        public override Color MenuItemPressedGradientBegin { get { return Theme.Hover; } }
        public override Color MenuItemPressedGradientEnd { get { return Theme.Hover; } }
        public override Color SeparatorDark { get { return Theme.Border; } }
        public override Color SeparatorLight { get { return Theme.Border; } }
    }

    class DarkMenuRenderer : ToolStripProfessionalRenderer
    {
        public DarkMenuRenderer() : base(new DarkColors()) { RoundedEdges = false; }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e) { e.TextColor = Theme.TextC; base.OnRenderItemText(e); }
    }

    // A rounded, flat button. Primary = the filled accent button.
    class FlatBtn : Control
    {
        public bool Primary;
        bool hover, down;

        public FlatBtn()
        {
            SetStyle(Theme.Painted, true);
            Cursor = Cursors.Hand;
            BackColor = Theme.Bg;
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
            Color fill = Primary ? (hover ? Theme.AccentHover : Theme.Accent) : (hover ? Theme.Hover : Theme.Card);
            if (down) fill = ControlPaint.Dark(fill, 0.05f);
            if (!Enabled) fill = Theme.Card;
            using (GraphicsPath p = Theme.Rounded(r, Height * 0.32f))
            {
                using (SolidBrush b = new SolidBrush(fill)) g.FillPath(b, p);
                if (!Primary) using (Pen pen = new Pen(Theme.Border)) g.DrawPath(pen, p);
            }
            using (SolidBrush b = new SolidBrush(Enabled ? (Primary ? Color.White : Theme.TextC) : Theme.Dim))
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                g.DrawString(Text, Font, b, new RectangleF(0, 0, Width, Height), sf);
            }
        }
    }

    // An on / off switch with its label.
    class Check : Control
    {
        bool on;
        public event EventHandler CheckedChanged;

        public Check()
        {
            SetStyle(Theme.Painted, true);
            Cursor = Cursors.Hand;
            BackColor = Theme.Bg;
        }

        public bool Checked
        {
            get { return on; }
            set
            {
                if (on == value) return;
                on = value;
                Invalidate();
                if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty);
            }
        }

        protected override void OnMouseClick(MouseEventArgs e) { Checked = !on; base.OnMouseClick(e); }
        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            float n = Math.Min(Height - 6, Font.Height * 1.05f);
            float w = n * 1.8f;
            RectangleF pill = new RectangleF(1, (Height - n) / 2f, w, n);
            using (GraphicsPath p = Theme.Rounded(pill, n / 2f))
            {
                using (SolidBrush b = new SolidBrush(on ? Theme.Accent : Theme.Border)) g.FillPath(b, p);
            }
            float k = n - 5f, kx = on ? pill.Right - k - 2.5f : pill.X + 2.5f;
            using (SolidBrush b = new SolidBrush(Color.White)) g.FillEllipse(b, kx, pill.Y + 2.5f, k, k);
            using (SolidBrush b = new SolidBrush(Theme.TextC))
            using (StringFormat sf = new StringFormat(StringFormatFlags.NoWrap))
            {
                sf.LineAlignment = StringAlignment.Center;
                g.DrawString(Text, Font, b, new RectangleF(w + 10, 0, Width - w - 10, Height), sf);
            }
        }
    }

    // A dark slider. ValueChanged fires while dragging, Committed when the mouse lets go.
    class Slider : Control
    {
        public int Minimum = 0, Maximum = 100;
        int val;
        bool drag;
        public event EventHandler ValueChanged;
        public event EventHandler Committed;

        public Slider()
        {
            SetStyle(Theme.Painted, true);
            Cursor = Cursors.Hand;
            BackColor = Theme.Bg;
        }

        public int Value
        {
            get { return val; }
            set
            {
                int v = Math.Max(Minimum, Math.Min(Maximum, value));
                if (v == val) return;
                val = v;
                Invalidate();
                if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
            }
        }

        float Knob { get { return Height * 0.32f; } }

        void SetFromX(int x)
        {
            float k = Knob, span = Math.Max(1f, Width - 2 * k);
            float t = Math.Max(0f, Math.Min(1f, (x - k) / span));
            Value = Minimum + (int)Math.Round(t * (Maximum - Minimum));
        }

        protected override void OnMouseDown(MouseEventArgs e) { drag = true; SetFromX(e.X); base.OnMouseDown(e); }
        protected override void OnMouseMove(MouseEventArgs e) { if (drag) SetFromX(e.X); base.OnMouseMove(e); }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            bool was = drag;
            drag = false;
            base.OnMouseUp(e);
            if (was && Committed != null) Committed(this, EventArgs.Empty);
        }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            float k = Knob, cy = Height / 2f, th = Math.Max(3f, Height * 0.16f);
            float t = Maximum > Minimum ? (float)(val - Minimum) / (Maximum - Minimum) : 0f;
            float x = k + t * (Width - 2 * k);
            using (SolidBrush b = new SolidBrush(Theme.Border))
            using (GraphicsPath p = Theme.Rounded(new RectangleF(k, cy - th / 2, Width - 2 * k, th), th / 2)) g.FillPath(b, p);
            if (x - k > 1 && Enabled)
                using (SolidBrush b = new SolidBrush(Theme.Accent))
                using (GraphicsPath p = Theme.Rounded(new RectangleF(k, cy - th / 2, x - k, th), th / 2)) g.FillPath(b, p);
            using (SolidBrush b = new SolidBrush(Enabled ? Color.White : Theme.Dim)) g.FillEllipse(b, x - k, cy - k, k * 2, k * 2);
        }
    }

    // A color you can type as a hex code or pick by clicking the swatch.
    class HexField : Control
    {
        TextBox box = new TextBox();
        Color color = Color.Black;
        bool internalEdit;
        public event EventHandler Changed;

        public HexField()
        {
            SetStyle(Theme.Painted, true);
            BackColor = Theme.Bg;
            box.BorderStyle = BorderStyle.None;
            box.BackColor = Theme.Card;
            box.ForeColor = Theme.TextC;
            box.MaxLength = 7;
            box.CharacterCasing = CharacterCasing.Upper;
            box.TextChanged += delegate
            {
                if (internalEdit) return;
                Color c;
                if (Settings.TryColor(box.Text, out c))
                {
                    color = c;
                    Invalidate();
                    if (Changed != null) Changed(this, EventArgs.Empty);
                }
            };
            box.Leave += delegate { ShowHex(); };
            Controls.Add(box);
        }

        void ShowHex()
        {
            internalEdit = true;
            box.Text = "#" + color.R.ToString("X2") + color.G.ToString("X2") + color.B.ToString("X2");
            internalEdit = false;
        }

        public Color Value
        {
            get { return color; }
            set { color = Color.FromArgb(255, value); ShowHex(); Invalidate(); }
        }

        void Arrange()
        {
            box.Font = Font;
            int x = Height + 1;
            box.SetBounds(x, Math.Max(1, (Height - box.PreferredHeight) / 2), Math.Max(10, Width - x - 6), box.PreferredHeight);
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); Arrange(); }
        protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); Arrange(); }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            if (e.X > Height) { box.Focus(); return; }
            Color? picked = ColorPick.Ask(FindForm(), color);
            if (!picked.HasValue) return;
            Value = picked.Value;
            if (Changed != null) Changed(this, EventArgs.Empty);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            using (GraphicsPath p = Theme.Rounded(new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), Height * 0.28f))
            {
                using (SolidBrush b = new SolidBrush(Theme.Card)) g.FillPath(b, p);
                using (Pen pen = new Pen(Theme.Border)) g.DrawPath(pen, p);
            }
            int n = Height - 10;
            Rectangle sw = new Rectangle(5, 5, n, n);
            using (GraphicsPath p = Theme.Rounded(sw, sw.Height * 0.3f))
            {
                using (SolidBrush b = new SolidBrush(color)) g.FillPath(b, p);
                using (Pen pen = new Pen(Color.FromArgb(90, 255, 255, 255))) g.DrawPath(pen, p);
            }
        }
    }

    // The color picker's main area: a saturation and brightness square with a hue strip under it.
    class ColorArea : Control
    {
        public float Hue, Sat, Val = 1f;   // hue 0..360, the others 0..1
        public event EventHandler Changed;
        int drag;                          // 0 none, 1 square, 2 hue strip

        public ColorArea()
        {
            Cursor = Cursors.Cross;
            BackColor = Theme.Bg;
            SetStyle(Theme.Painted, true);
        }

        int StripH { get { return Math.Max(12, Height / 11); } }
        Rectangle SquareRect { get { return new Rectangle(0, 0, Width, Height - StripH - Math.Max(6, Height / 20)); } }
        Rectangle StripRect { get { return new Rectangle(0, Height - StripH, Width, StripH); } }

        public static Color FromHsv(float h, float s, float v)
        {
            h = ((h % 360f) + 360f) % 360f;
            float c = v * s, x = c * (1 - Math.Abs((h / 60f) % 2 - 1)), m = v - c;
            float r = 0, g = 0, b = 0;
            if (h < 60) { r = c; g = x; }
            else if (h < 120) { r = x; g = c; }
            else if (h < 180) { g = c; b = x; }
            else if (h < 240) { g = x; b = c; }
            else if (h < 300) { r = x; b = c; }
            else { r = c; b = x; }
            return Color.FromArgb((int)Math.Round((r + m) * 255), (int)Math.Round((g + m) * 255), (int)Math.Round((b + m) * 255));
        }

        public Color Value
        {
            get { return FromHsv(Hue, Sat, Val); }
            set
            {
                float max = Math.Max(value.R, Math.Max(value.G, value.B)) / 255f;
                float min = Math.Min(value.R, Math.Min(value.G, value.B)) / 255f;
                Val = max;
                Sat = max <= 0f ? 0f : (max - min) / max;
                if (max - min > 0.002f) Hue = value.GetHue();   // a gray keeps the hue the strip was on
                Invalidate();
            }
        }

        void Pick(Point p)
        {
            if (drag == 1)
            {
                Rectangle r = SquareRect;
                Sat = Math.Max(0f, Math.Min(1f, (p.X - r.X) / (float)Math.Max(1, r.Width - 1)));
                Val = 1f - Math.Max(0f, Math.Min(1f, (p.Y - r.Y) / (float)Math.Max(1, r.Height - 1)));
            }
            else if (drag == 2)
            {
                Hue = 359.9f * Math.Max(0f, Math.Min(1f, p.X / (float)Math.Max(1, Width - 1)));
            }
            else return;
            Invalidate();
            if (Changed != null) Changed(this, EventArgs.Empty);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            drag = e.Y >= StripRect.Y - 3 ? 2 : 1;
            Pick(e.Location);
        }

        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (drag != 0) Pick(e.Location); }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); drag = 0; }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);

            Rectangle sq = SquareRect, st = StripRect;
            Rectangle wide = Rectangle.Inflate(sq, 1, 1);
            GraphicsState state = g.Save();
            using (GraphicsPath clip = Theme.Rounded(sq, 8f))
            {
                g.SetClip(clip);
                using (SolidBrush b = new SolidBrush(FromHsv(Hue, 1f, 1f))) g.FillRectangle(b, sq);
                using (LinearGradientBrush b = new LinearGradientBrush(wide, Color.White, Color.FromArgb(0, 255, 255, 255), 0f)) g.FillRectangle(b, sq);
                using (LinearGradientBrush b = new LinearGradientBrush(wide, Color.FromArgb(0, 0, 0, 0), Color.Black, 90f)) g.FillRectangle(b, sq);
            }
            g.Restore(state);

            state = g.Save();
            using (GraphicsPath clip = Theme.Rounded(st, st.Height / 2f))
            {
                g.SetClip(clip);
                using (LinearGradientBrush b = new LinearGradientBrush(Rectangle.Inflate(st, 1, 1), Color.Red, Color.Red, 0f))
                {
                    ColorBlend cb = new ColorBlend(7);
                    for (int i = 0; i < 7; i++) { cb.Colors[i] = FromHsv(i * 60f, 1f, 1f); cb.Positions[i] = i / 6f; }
                    b.InterpolationColors = cb;
                    g.FillRectangle(b, st);
                }
            }
            g.Restore(state);

            // Markers: a ring on the square, a pill on the strip.
            float mx = sq.X + Sat * (sq.Width - 1), my = sq.Y + (1f - Val) * (sq.Height - 1);
            float rad = Math.Max(5f, Height / 28f);
            using (Pen dark = new Pen(Color.FromArgb(150, 0, 0, 0), 3.4f))
            using (Pen white = new Pen(Color.White, 1.8f))
            {
                g.DrawEllipse(dark, mx - rad, my - rad, rad * 2, rad * 2);
                g.DrawEllipse(white, mx - rad, my - rad, rad * 2, rad * 2);
                float hx = st.X + Hue / 360f * (st.Width - 1), hw = Math.Max(3f, st.Height * 0.3f);
                RectangleF pill = new RectangleF(hx - hw, st.Y - 2, hw * 2, st.Height + 4);
                using (GraphicsPath p = Theme.Rounded(pill, hw))
                {
                    g.DrawPath(dark, p);
                    using (SolidBrush b = new SolidBrush(FromHsv(Hue, 1f, 1f))) g.FillPath(b, p);
                    g.DrawPath(white, p);
                }
            }
        }
    }

    // A small rounded block of one color: a quick pick in the color picker, or its preview of the current color.
    class ColorChip : Control
    {
        public Color Fill = Color.Black;

        public ColorChip() { SetStyle(Theme.Painted, true); BackColor = Theme.Bg; }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            using (GraphicsPath p = Theme.Rounded(new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), Math.Min(Width, Height) * 0.28f))
            {
                using (SolidBrush b = new SolidBrush(Fill)) g.FillPath(b, p);
                using (Pen pen = new Pen(Color.FromArgb(70, 255, 255, 255))) g.DrawPath(pen, p);
            }
        }
    }

    // The color picker window: drag in the square, slide the hue, type a hex code, or click a quick pick.
    class ColorPickForm : DarkForm
    {
        static readonly string[] Quick = {
            "#FF3B30", "#FF9500", "#FFD60A", "#34C759", "#0A84FF", "#FF2D92",
            "#FFFFFF", "#C7CDD4", "#4A5868", "#2F3A46", "#1B1C1F", "#000000" };

        public Color Current;
        ColorArea area = new ColorArea();
        TextField hex = new TextField();
        ColorChip now = new ColorChip();
        bool syncing;

        static string Hex(Color c) { return "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2"); }

        // from: 0 the color area, 1 the hex box, 2 a quick pick
        void Set(Color c, int from)
        {
            if (syncing) return;
            syncing = true;
            Current = Color.FromArgb(255, c);
            if (from != 0) area.Value = c;
            if (from != 1) hex.Text = Hex(c);
            now.Fill = Current;
            now.Invalidate();
            syncing = false;
        }

        public ColorPickForm(Form owner, Color initial) : base("Pick a color")
        {
            ShowInTaskbar = false;
            bar.CloseOnly = true;
            Current = Color.FromArgb(255, initial);

            area.SetBounds(S(16), S(14), S(284), S(204));
            area.Value = initial;
            area.Changed += delegate { Set(area.Value, 0); };
            host.Controls.Add(area);

            float step = (284 - 12 * 19) / 11f + 19;
            for (int i = 0; i < Quick.Length; i++)
            {
                Color qc = Settings.ParseColor(Quick[i]);
                ColorChip chip = new ColorChip();
                chip.Fill = qc;
                chip.Cursor = Cursors.Hand;
                chip.SetBounds((int)((16 + i * step) * dpi), S(232), S(19), S(19));
                chip.Click += delegate { Set(qc, 2); };
                host.Controls.Add(chip);
            }

            hex.Font = Font;
            hex.SetBounds(S(16), S(264), S(136), S(34));
            hex.Inner.MaxLength = 7;
            hex.Inner.CharacterCasing = CharacterCasing.Upper;
            hex.Text = Hex(initial);
            hex.TextChanged += delegate
            {
                Color c;
                if (Settings.TryColor(hex.Text, out c)) Set(c, 1);
            };
            hex.Inner.KeyDown += delegate(object o, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; DialogResult = DialogResult.OK; }
                if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; DialogResult = DialogResult.Cancel; }
            };
            host.Controls.Add(hex);

            now.Fill = Current;
            now.SetBounds(S(160), S(264), S(140), S(34));
            host.Controls.Add(now);

            FlatBtn cancel = new FlatBtn();
            cancel.Text = "Cancel";
            cancel.Font = Font;
            cancel.SetBounds(S(92), S(314), S(100), S(36));
            cancel.Click += delegate { DialogResult = DialogResult.Cancel; };
            host.Controls.Add(cancel);
            FlatBtn ok = new FlatBtn();
            ok.Primary = true;
            ok.Text = "OK";
            ok.Font = Font;
            ok.SetBounds(S(200), S(314), S(100), S(36));
            ok.Click += delegate { DialogResult = DialogResult.OK; };
            host.Controls.Add(ok);

            SizeTo(S(316), S(364));
            if (owner != null)
            {
                // Open over the window that asked, kept on its screen.
                Rectangle wa = Screen.FromControl(owner).WorkingArea;
                int x = owner.Left + (owner.Width - Width) / 2, y = owner.Top + (owner.Height - Height) / 2;
                Location = new Point(Math.Max(wa.Left, Math.Min(wa.Right - Width, x)), Math.Max(wa.Top, Math.Min(wa.Bottom - Height, y)));
                TopMost = owner.TopMost;
            }
        }
    }

    static class ColorPick
    {
        // Returns the chosen color, or null if cancelled.
        public static Color? Ask(Form owner, Color initial)
        {
            using (ColorPickForm f = new ColorPickForm(owner, initial))
            {
                if (f.ShowDialog(owner) != DialogResult.OK) return null;
                return f.Current;
            }
        }
    }

    // Paints the break timer's background: a plain color, a two-color gradient, a picture, or one of the built-in looks.
    static class TimerBack
    {
        public static readonly string[] Names = { "Solid color", "Gradient", "Image", "Charcoal", "Slate", "Soft glow", "Storm", "Mist", "Sand" };

        static Color Hex(string h) { return Settings.ParseColor(h); }

        public static bool Light(Color c) { return 0.299 * c.R + 0.587 * c.G + 0.114 * c.B > 150; }

        // Is the background light enough to need dark text? An image is dimmed, so it counts as dark.
        public static bool IsLight(string mode, Color solid, Color gradA, Color gradB)
        {
            if (mode == "mist" || mode == "sand") return true;
            if (mode == "solid") return Light(solid);
            if (mode == "gradient") return Light(Color.FromArgb((gradA.R + gradB.R) / 2, (gradA.G + gradB.G) / 2, (gradA.B + gradB.B) / 2));
            return false;
        }

        public static Bitmap Load(string path)
        {
            try
            {
                if (path != null && path.Length > 0 && File.Exists(path))
                    using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    using (Image img = Image.FromStream(fs)) return new Bitmap(img);
            }
            catch (Exception ex) { Log.Write("Timer image: " + ex.Message); }
            return null;
        }

        static void Diagonal(Graphics g, int W, int H, Color from, Color to)
        {
            using (LinearGradientBrush b = new LinearGradientBrush(new Rectangle(-1, -1, W + 2, H + 2), from, to, 35f))
                g.FillRectangle(b, 0, 0, W, H);
        }

        // image is the loaded picture for the "image" mode, or null.
        public static void Draw(Graphics g, int W, int H, Settings s, Bitmap image)
        {
            string m = s.TimerBgMode;
            if (m == "image" && image != null)
            {
                // Cover the area, cropping the overflow evenly, then dim it so the time stays readable.
                g.Clear(s.TimerBg);
                double sc = Math.Max((double)W / image.Width, (double)H / image.Height);
                float dw = (float)(image.Width * sc), dh = (float)(image.Height * sc);
                g.DrawImage(image, (W - dw) / 2f, (H - dh) / 2f, dw, dh);
                using (SolidBrush scrim = new SolidBrush(Color.FromArgb(135, 0, 0, 0))) g.FillRectangle(scrim, 0, 0, W, H);
            }
            else if (m == "gradient") Diagonal(g, W, H, s.TimerGradA, s.TimerGradB);
            else if (m == "charcoal") g.Clear(Hex("#1B1C1F"));
            else if (m == "slate") g.Clear(Hex("#2F3A46"));
            else if (m == "storm") Diagonal(g, W, H, Hex("#1F2630"), Hex("#4A5868"));
            else if (m == "mist") Diagonal(g, W, H, Hex("#F1F3F5"), Hex("#C7CDD4"));
            else if (m == "sand") Diagonal(g, W, H, Hex("#EFE9DF"), Hex("#CDBFAA"));
            else if (m == "softglow")
            {
                // A dark sweep with a soft light in the middle.
                using (LinearGradientBrush b = new LinearGradientBrush(new Rectangle(-1, -1, W + 2, H + 2), Color.Black, Color.White, 45f))
                {
                    ColorBlend cb = new ColorBlend(3);
                    cb.Colors = new Color[] { Hex("#121316"), Hex("#1B1C1F"), Hex("#121316") };
                    cb.Positions = new float[] { 0f, 0.52f, 1f };
                    b.InterpolationColors = cb;
                    g.FillRectangle(b, 0, 0, W, H);
                }
                float rx = W * 0.30f, ry = H * 0.62f;
                using (GraphicsPath p = new GraphicsPath())
                {
                    p.AddEllipse(W / 2f - rx, H / 2f - ry, rx * 2, ry * 2);
                    using (PathGradientBrush pb = new PathGradientBrush(p))
                    {
                        pb.CenterColor = Color.FromArgb(54, 140, 150, 165);
                        pb.SurroundColors = new Color[] { Color.FromArgb(0, 140, 150, 165) };
                        g.FillPath(pb, p);
                    }
                }
            }
            else g.Clear(s.TimerBg);   // solid, or image with no picture chosen yet
        }

        // Changes whenever the background would paint differently, so a cached copy knows when it is stale.
        public static string Key(Settings s)
        {
            return s.TimerBgMode + "|" + s.TimerBg.ToArgb() + "|" + s.TimerGradA.ToArgb() + "|" + s.TimerGradB.ToArgb() + "|" + s.TimerImage;
        }
    }

    // A small picture of the break timer with the current background and text color, shown in Settings.
    class BgPreview : Control
    {
        public Settings Cfg;
        Bitmap image;
        string imagePath = "";

        public BgPreview() { SetStyle(Theme.Painted, true); BackColor = Theme.Bg; }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            if (Cfg == null) return;
            if (Cfg.TimerBgMode != "image" || Cfg.TimerImage != imagePath)
            {
                if (image != null) { image.Dispose(); image = null; }
                imagePath = "";
            }
            if (Cfg.TimerBgMode == "image" && image == null && Cfg.TimerImage.Length > 0) { image = TimerBack.Load(Cfg.TimerImage); imagePath = Cfg.TimerImage; }
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
            using (GraphicsPath p = Theme.Rounded(r, 12f))
            {
                GraphicsState state = g.Save();
                g.SetClip(p);
                TimerBack.Draw(g, Width, Height, Cfg, image);
                g.Restore(state);
                using (Pen pen = new Pen(Theme.Border)) g.DrawPath(pen, p);
            }
            using (StringFormat sf = new StringFormat(StringFormatFlags.NoWrap))
            using (Font fMsg = new Font("Segoe UI Semibold", Height * 0.13f, FontStyle.Regular, GraphicsUnit.Pixel))
            using (Font fTime = new Font("Segoe UI", Height * 0.46f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush ink = new SolidBrush(Cfg.TimerText))
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                sf.Trimming = StringTrimming.EllipsisCharacter;
                string msg = Cfg.TimerMessage.Trim();
                if (msg.Length > 0) g.DrawString(msg, fMsg, ink, new RectangleF(8, Height * 0.10f, Width - 16, Height * 0.2f), sf);
                g.DrawString(Math.Max(1, Cfg.TimerMinutes) + ":00", fTime, ink, new RectangleF(0, Height * 0.28f, Width, Height * 0.62f), sf);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && image != null) { image.Dispose(); image = null; }
            base.Dispose(disposing);
        }
    }

    // A dark, rounded text box.
    class TextField : Control
    {
        TextBox box = new TextBox();
        public new event EventHandler TextChanged;

        public TextField()
        {
            SetStyle(Theme.Painted, true);
            BackColor = Theme.Bg;
            Cursor = Cursors.IBeam;
            box.BorderStyle = BorderStyle.None;
            box.BackColor = Theme.Card;
            box.ForeColor = Theme.TextC;
            box.TextChanged += delegate { if (TextChanged != null) TextChanged(this, EventArgs.Empty); };
            Controls.Add(box);
        }

        public new string Text
        {
            get { return box.Text; }
            set { box.Text = value ?? ""; }
        }

        public TextBox Inner { get { return box; } }

        void Arrange()
        {
            box.Font = Font;
            int pad = (int)(Height * 0.3f);
            box.SetBounds(pad, Math.Max(1, (Height - box.PreferredHeight) / 2), Math.Max(10, Width - 2 * pad), box.PreferredHeight);
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); Arrange(); }
        protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); Arrange(); }
        protected override void OnMouseClick(MouseEventArgs e) { box.Focus(); base.OnMouseClick(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            using (GraphicsPath p = Theme.Rounded(new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), Height * 0.28f))
            {
                using (SolidBrush b = new SolidBrush(Theme.Card)) g.FillPath(b, p);
                using (Pen pen = new Pen(Theme.Border)) g.DrawPath(pen, p);
            }
        }
    }

    // A rounded dropdown: shows the current choice, opens a dark menu to change it.
    class Picker : Control
    {
        public List<string> Items = new List<string>();
        int index = -1;
        public event EventHandler Changed;
        bool hover;

        public Picker()
        {
            SetStyle(Theme.Painted, true);
            Cursor = Cursors.Hand;
            BackColor = Theme.Bg;
        }

        public int SelectedIndex
        {
            get { return index; }
            set { index = value; Invalidate(); }
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            if (Items.Count == 0) return;
            ContextMenuStrip m = new ContextMenuStrip();
            m.Renderer = new DarkMenuRenderer();
            m.ShowImageMargin = false;
            m.Font = Font;
            m.MinimumSize = new Size(Width, 0);
            for (int i = 0; i < Items.Count; i++)
            {
                int at = i;
                ToolStripMenuItem it = new ToolStripMenuItem(Items[i]);
                it.ForeColor = Theme.TextC;
                it.Padding = new Padding(4, 5, 4, 5);
                it.Click += delegate
                {
                    index = at;
                    Invalidate();
                    if (Changed != null) Changed(this, EventArgs.Empty);
                };
                m.Items.Add(it);
            }
            m.Show(this, new Point(0, Height + 2));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
            using (GraphicsPath p = Theme.Rounded(r, Height * 0.28f))
            {
                using (SolidBrush b = new SolidBrush(hover ? Theme.Hover : Theme.Card)) g.FillPath(b, p);
                using (Pen pen = new Pen(Theme.Border)) g.DrawPath(pen, p);
            }
            string text = index >= 0 && index < Items.Count ? Items[index] : "";
            using (SolidBrush b = new SolidBrush(Theme.TextC))
            using (StringFormat sf = new StringFormat(StringFormatFlags.NoWrap))
            {
                sf.LineAlignment = StringAlignment.Center;
                sf.Trimming = StringTrimming.EllipsisCharacter;
                g.DrawString(text, Font, b, new RectangleF(Height * 0.35f, 0, Width - Height * 1.2f, Height), sf);
            }
            float cx = Width - Height * 0.5f, cy = Height / 2f, a = Height * 0.12f;
            using (Pen pen = new Pen(Theme.Dim, 1.6f))
                g.DrawLines(pen, new PointF[] { new PointF(cx - a, cy - a / 2), new PointF(cx, cy + a / 2), new PointF(cx + a, cy - a / 2) });
        }
    }

    // A hotkey pill: click it, press the keys. The x on the right turns the hotkey off.
    class HotkeyField : Control
    {
        string val = "None";
        public Action<bool> CaptureState;
        public event EventHandler Changed;
        public bool Conflict;
        bool capturing, hover;

        public HotkeyField()
        {
            SetStyle(Theme.Painted | ControlStyles.Selectable, true);
            TabStop = true;
            Cursor = Cursors.Hand;
            BackColor = Theme.Bg;
        }

        public string Value
        {
            get { return val; }
            set { val = string.IsNullOrEmpty(value) ? "None" : value; Invalidate(); }
        }

        Rectangle ClearRect { get { int n = Height - 12; return new Rectangle(Width - n - 7, 6, n, n); } }

        void Begin()
        {
            capturing = true;
            Invalidate();
            if (CaptureState != null) CaptureState(true);
        }

        void End(string v)
        {
            if (!capturing) return;
            capturing = false;
            bool changed = v != null && v != val;
            if (v != null) val = v;
            Invalidate();
            if (CaptureState != null) CaptureState(false);
            if (changed && Changed != null) Changed(this, EventArgs.Empty);
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnLostFocus(EventArgs e) { End(null); base.OnLostFocus(e); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            if (!capturing && val != "None" && ClearRect.Contains(e.Location))
            {
                val = "None";
                Invalidate();
                if (Changed != null) Changed(this, EventArgs.Empty);
                return;
            }
            if (capturing) End(null); else Begin();
        }

        protected override bool IsInputKey(Keys keyData) { return capturing || base.IsInputKey(keyData); }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (!capturing) return base.ProcessCmdKey(ref msg, keyData);
            Keys code = keyData & Keys.KeyCode;
            bool ctrl = (keyData & Keys.Control) != 0, alt = (keyData & Keys.Alt) != 0, shift = (keyData & Keys.Shift) != 0;
            if (code == Keys.ControlKey || code == Keys.ShiftKey || code == Keys.Menu || code == Keys.LWin || code == Keys.RWin) return true;
            if (!ctrl && !alt && !shift)
            {
                if (code == Keys.Escape) { End(null); return true; }
                if (code == Keys.Back || code == Keys.Delete) { End("None"); return true; }
            }
            string name = HotKey.VkName((uint)code);
            if (name == null) return true;
            bool fkey = name.Length > 1 && name[0] == 'F' && char.IsDigit(name[1]);
            if (!ctrl && !alt && !fkey) return true;      // a bare letter would block typing everywhere
            End((ctrl ? "Ctrl+" : "") + (alt ? "Alt+" : "") + (shift ? "Shift+" : "") + name);
            return true;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
            using (GraphicsPath p = Theme.Rounded(r, Height / 2f))
            {
                using (SolidBrush b = new SolidBrush(hover || capturing ? Theme.Hover : Theme.Card)) g.FillPath(b, p);
                Color edge = capturing ? Theme.Accent : (Conflict && val != "None" ? Theme.Warn : Theme.Border);
                using (Pen pen = new Pen(edge, capturing ? 1.6f : 1f)) g.DrawPath(pen, p);
            }
            bool set = val != "None";
            string text = capturing ? "Press keys..." : (set ? val : "Not set");
            using (SolidBrush b = new SolidBrush(capturing || !set ? Theme.Dim : Theme.TextC))
            using (StringFormat sf = new StringFormat(StringFormatFlags.NoWrap))
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                g.DrawString(text, Font, b, new RectangleF(0, 0, Width, Height), sf);
            }
            if (set && !capturing)
            {
                Rectangle c = ClearRect;
                using (SolidBrush b = new SolidBrush(Theme.Border)) g.FillEllipse(b, c);
                using (Pen pen = new Pen(Theme.TextC, 1.4f))
                {
                    float m = c.Width * 0.32f;
                    g.DrawLine(pen, c.Left + m, c.Top + m, c.Right - m, c.Bottom - m);
                    g.DrawLine(pen, c.Right - m, c.Top + m, c.Left + m, c.Bottom - m);
                }
            }
        }
    }

    // Our own title bar: drag to move, with minimize and close.
    class TitleBar : Control
    {
        int hot = -1;   // 0 minimize, 1 close
        public bool CloseOnly;   // dialogs have no minimize button
        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);

        public TitleBar()
        {
            SetStyle(Theme.Painted, true);
            BackColor = Theme.Bg;
        }

        int BtnW { get { return (int)(Height * 1.35f); } }

        int HitTest(Point p)
        {
            if (p.X >= Width - BtnW) return 1;
            if (!CloseOnly && p.X >= Width - 2 * BtnW) return 0;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = HitTest(e.Location);
            if (h != hot) { hot = h; Invalidate(); }
            base.OnMouseMove(e);
        }
        protected override void OnMouseLeave(EventArgs e) { hot = -1; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            Form f = FindForm();
            if (f == null || e.Button != MouseButtons.Left) return;
            int h = HitTest(e.Location);
            if (h == 1) { f.Close(); return; }
            if (h == 0) { f.WindowState = FormWindowState.Minimized; return; }
            try { ReleaseCapture(); SendMessage(f.Handle, 0xA1, new IntPtr(2), IntPtr.Zero); } catch { }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(Theme.Bg);
            Form f = FindForm();
            int x = (int)(Height * 0.4f);
            if (f != null && f.Icon != null)
            {
                int n = (int)(Height * 0.52f);
                try { using (Bitmap b = f.Icon.ToBitmap()) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.DrawImage(b, x, (Height - n) / 2, n, n); } } catch { }
                x += n + (int)(Height * 0.25f);
            }
            using (SolidBrush b = new SolidBrush(Theme.Dim))
            using (StringFormat sf = new StringFormat(StringFormatFlags.NoWrap))
            {
                sf.LineAlignment = StringAlignment.Center;
                g.DrawString((f != null ? f.Text : "") + (CloseOnly ? "" : "   v" + Program.Version), Font, b, new RectangleF(x, 0, Width - x - 2 * BtnW, Height), sf);
            }
            int w = BtnW;
            Rectangle rMin = new Rectangle(Width - 2 * w, 0, w, Height), rClose = new Rectangle(Width - w, 0, w, Height);
            if (hot == 0) using (SolidBrush b = new SolidBrush(Theme.Hover)) g.FillRectangle(b, rMin);
            if (hot == 1) using (SolidBrush b = new SolidBrush(Color.FromArgb(0xD9, 0x3B, 0x30))) g.FillRectangle(b, rClose);
            float a = Height * 0.14f;
            if (!CloseOnly)
                using (Pen pen = new Pen(hot == 0 ? Theme.TextC : Theme.Dim, 1.3f))
                    g.DrawLine(pen, rMin.X + w / 2f - a, Height / 2f, rMin.X + w / 2f + a, Height / 2f);
            using (Pen pen = new Pen(hot == 1 ? Color.White : Theme.Dim, 1.3f))
            {
                float cx = rClose.X + w / 2f, cy = Height / 2f;
                g.DrawLine(pen, cx - a, cy - a, cx + a, cy + a);
                g.DrawLine(pen, cx + a, cy - a, cx - a, cy + a);
            }
        }
    }

    // Borderless dark window with our own title bar, a thin border, a drop shadow and rounded corners.
    class DarkForm : Form
    {
        protected Panel host;
        protected TitleBar bar;
        protected float dpi = 1f;
        const int TitleH = 36;

        protected int S(int v) { return (int)Math.Round(v * dpi); }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.Style |= 0x20000 | 0x80000;      // taskbar minimize, system menu
                cp.ClassStyle |= 0x20000;           // drop shadow
                return cp;
            }
        }

        public DarkForm(string title)
        {
            Text = title;
            Font = new Font("Segoe UI", 9.5f);
            using (Graphics g = CreateGraphics()) dpi = g.DpiX / 96f;
            FormBorderStyle = FormBorderStyle.None;
            MaximizeBox = false;
            StartPosition = FormStartPosition.Manual;
            BackColor = Theme.Border;
            if (Program.AppIcon != null) Icon = Program.AppIcon;
            bar = new TitleBar();
            bar.Font = Font;
            Controls.Add(bar);
            host = new Panel();
            host.BackColor = Theme.Bg;
            host.ForeColor = Theme.TextC;
            Controls.Add(host);
        }

        // Sizes the window around a content area of w x h (already in pixels) and keeps it on screen.
        protected void SizeTo(int w, int h)
        {
            int t = S(TitleH);
            bool first = ClientSize.Width < 50 || !Visible;
            Rectangle wa = Screen.FromPoint(first ? Cursor.Position : Location).WorkingArea;
            int room = wa.Height - t - S(24);
            bool scroll = h > room && room > S(200);
            host.AutoScroll = scroll;
            if (scroll) { host.AutoScrollMinSize = new Size(0, h); w += SystemInformation.VerticalScrollBarWidth; h = room; }
            else host.AutoScrollMinSize = Size.Empty;
            ClientSize = new Size(w + 2, h + t + 1);
            bar.SetBounds(1, 1, w, t - 1);
            host.SetBounds(1, t, w, h);
            if (first) Location = new Point(wa.X + (wa.Width - Width) / 2, wa.Y + Math.Max(0, (wa.Height - Height) / 2));
            else if (Bottom > wa.Bottom) Top = Math.Max(wa.Top, wa.Bottom - Height);
        }

        protected Label AddLabel(string text, int x, int y, int w, int h, Color c)
        {
            Label l = new Label();
            l.Text = text;
            l.ForeColor = c;
            l.BackColor = Theme.Bg;
            l.SetBounds(S(x), S(y), S(w), S(h));
            host.Controls.Add(l);
            return l;
        }

        protected Label AddCaps(string text)
        {
            Label l = new Label();
            l.Text = text;
            l.ForeColor = Theme.Dim;
            l.BackColor = Theme.Bg;
            l.Font = new Font("Segoe UI Semibold", 7.75f);
            host.Controls.Add(l);
            return l;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.RoundCorners(Handle);
        }
    }

    // One rounded card of "keys  -  what they do" rows.
    class HelpCard : Control
    {
        public List<string[]> Rows = new List<string[]>();
        public int KeyWidth = 150, RowHeight = 24;

        public HelpCard() { SetStyle(Theme.Painted, true); BackColor = Theme.Bg; }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(Theme.Bg);
            using (GraphicsPath p = Theme.Rounded(new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), RowHeight * 0.45f))
            {
                using (SolidBrush b = new SolidBrush(Theme.Card)) g.FillPath(b, p);
                using (Pen pen = new Pen(Theme.Border)) g.DrawPath(pen, p);
            }
            int pad = RowHeight / 2;
            using (Font bold = new Font("Segoe UI Semibold", Font.Size))
            using (SolidBrush key = new SolidBrush(Theme.TextC))
            using (SolidBrush what = new SolidBrush(Theme.Dim))
            using (StringFormat sf = new StringFormat(StringFormatFlags.NoWrap))
            {
                sf.LineAlignment = StringAlignment.Center;
                sf.Trimming = StringTrimming.EllipsisCharacter;
                for (int i = 0; i < Rows.Count; i++)
                {
                    float y = pad / 2f + i * RowHeight;
                    g.DrawString(Rows[i][0], bold, key, new RectangleF(pad, y, KeyWidth, RowHeight), sf);
                    g.DrawString(Rows[i][1], Font, what, new RectangleF(pad + KeyWidth, y, Width - KeyWidth - 2 * pad, RowHeight), sf);
                }
            }
        }
    }

    class HelpForm : DarkForm
    {
        static string DKey(Settings s, string name) { uint v = s.DK(name); return v == 0 ? "-" : ((char)v).ToString(); }

        public HelpForm(Settings s) : base("DemoInk shortcuts")
        {
            int y = 16, w = 560;
            string[] titles = { "START DRAWING  (works from any app)", "WHILE DRAWING", "LEAVE OR CLEAR" };
            List<string[]>[] groups = { new List<string[]>(), new List<string[]>(), new List<string[]>() };

            string how = s.ActivationMode == "auto" ? "Pen. Tap to stay on, or hold to draw only while held"
                : s.ActivationMode == "hold" ? "Pen. Hold to draw, let go to return to your demo" : "Pen. Press to turn draw mode on";
            groups[0].Add(new string[] { Program.K(s, "Draw"), how });
            groups[0].Add(new string[] { Program.K(s, "Arrow"), "Arrow" });
            groups[0].Add(new string[] { Program.K(s, "Line"), "Straight line" });
            groups[0].Add(new string[] { Program.K(s, "Rectangle"), "Rectangle" });
            groups[0].Add(new string[] { Program.K(s, "Ellipse"), "Ellipse" });
            groups[0].Add(new string[] { Program.K(s, "Eraser"), "Eraser" });
            groups[0].Add(new string[] { Program.K(s, "Text"), "Type text" });
            groups[0].Add(new string[] { Program.K(s, "Whiteboard"), "Whiteboard" });
            groups[0].Add(new string[] { Program.K(s, "Blackboard"), "Blackboard" });
            groups[0].Add(new string[] { Program.K(s, "Highlight"), "Cursor highlight on or off" });
            groups[0].Add(new string[] { Program.K(s, "Timer"), "Break timer start or stop" });
            groups[0].Add(new string[] { "Color hotkeys", "Pick a color from anywhere. Set per color in Settings" });

            StringBuilder c = new StringBuilder();
            foreach (KeyValuePair<uint, Color> kv in s.ColorKeys) c.Append((char)kv.Key).Append(' ');
            groups[1].Add(new string[] { "Drag", "Draw with the current tool" });
            groups[1].Add(new string[] { "Ctrl + drag", "Rectangle  (not while holding the hotkey)" });
            groups[1].Add(new string[] { "Shift + drag", "Straight line  (not while holding the hotkey)" });
            groups[1].Add(new string[] { "Ctrl + Shift + drag", "Arrow  (not while holding the hotkey)" });
            groups[1].Add(new string[] { c.ToString().Trim(), "Change color" });
            groups[1].Add(new string[] { DKey(s, "Text"), "Type text. Esc when done, Up / Down for size" });
            groups[1].Add(new string[] { DKey(s, "Highlighter"), "Highlighter on or off" });
            groups[1].Add(new string[] { DKey(s, "Shapes"), "Clean shapes on or off" });
            groups[1].Add(new string[] { DKey(s, "Fade"), "Fading ink on or off" });
            groups[1].Add(new string[] { "Up / Down", "Thicker or thinner pen" });
            groups[1].Add(new string[] { "Ctrl+Z", "Undo. A snapped shape goes back to how you drew it" });
            groups[1].Add(new string[] { DKey(s, "Eraser"), "Eraser on or off. Drag over a mark to remove it" });
            groups[1].Add(new string[] { DKey(s, "Erase"), "Erase everything" });
            groups[1].Add(new string[] { DKey(s, "Whiteboard") + " / " + DKey(s, "Blackboard"), "Whiteboard / blackboard" });

            groups[2].Add(new string[] { "Esc", "Leave draw mode. Then clears leftover ink, then closes the timer" });
            groups[2].Add(new string[] { "Right-click", "Leave draw mode" });
            groups[2].Add(new string[] { Program.K(s, "Clear"), "Clear all ink, any time" });
            groups[2].Add(new string[] { "Let go", "Ends press-and-hold drawing" });

            for (int i = 0; i < 3; i++)
            {
                Label caps = AddCaps(titles[i]);
                caps.SetBounds(S(22), S(y), S(w), S(16));
                y += 22;
                HelpCard card = new HelpCard();
                card.Font = Font;
                card.Rows = groups[i];
                card.KeyWidth = S(150);
                card.RowHeight = S(24);
                int h = groups[i].Count * 24 + 12;
                card.SetBounds(S(20), S(y), S(w), S(h));
                host.Controls.Add(card);
                y += h + 16;
            }
            AddLabel("While you hold a draw hotkey, the color keys, highlighter, erase and Up / Down still work. Keep holding and press them.", 22, y, w - 4, 36, Theme.Dim);
            y += 44;
            SizeTo(S(w + 40), S(y));
        }
    }

    // The dot that marks which color you start with.
    class RadioDot : Control
    {
        public bool Checked;
        public RadioDot() { SetStyle(Theme.Painted, true); Cursor = Cursors.Hand; BackColor = Theme.Bg; }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            float d = Math.Min(Width, Height) - 8f, x = (Width - d) / 2f, y = (Height - d) / 2f;
            if (Checked)
            {
                using (SolidBrush b = new SolidBrush(Theme.Accent)) g.FillEllipse(b, x, y, d, d);
                using (Pen pen = new Pen(Color.White, Math.Max(1.6f, d * 0.12f)))
                {
                    pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round; pen.LineJoin = LineJoin.Round;
                    g.DrawLines(pen, new PointF[] { new PointF(x + d * 0.28f, y + d * 0.52f), new PointF(x + d * 0.45f, y + d * 0.68f), new PointF(x + d * 0.73f, y + d * 0.34f) });
                }
            }
            else using (Pen pen = new Pen(Theme.Border, 1.5f)) g.DrawEllipse(pen, x, y, d, d);
        }
    }

    // A box you can drop an image on, or click to browse.
    class ImageDrop : Control
    {
        string path = "";
        Bitmap thumb;
        bool hover;
        public event EventHandler Changed;

        public ImageDrop()
        {
            AllowDrop = true;
            Cursor = Cursors.Hand;
            BackColor = Theme.Bg;
            SetStyle(Theme.Painted, true);
        }

        public string PathValue
        {
            get { return path; }
            set
            {
                path = value ?? "";
                if (thumb != null) { thumb.Dispose(); thumb = null; }
                try
                {
                    if (path.Length > 0 && File.Exists(path))
                        using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                        using (Image img = Image.FromStream(fs))
                        {
                            double sc = Math.Min(1.0, 900.0 / Math.Max(img.Width, img.Height));
                            thumb = new Bitmap(img, Math.Max(1, (int)(img.Width * sc)), Math.Max(1, (int)(img.Height * sc)));
                        }
                }
                catch { thumb = null; }
                Invalidate();
            }
        }

        Rectangle ClearRect { get { int n = Math.Max(18, Height / 5); return new Rectangle(Width - n - 8, 8, n, n); } }

        // Keeps a copy next to the app, so the timer still has its picture if the original is moved or deleted.
        void Take(string file)
        {
            try
            {
                using (FileStream fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (Image probe = Image.FromStream(fs)) { }
            }
            catch
            {
                MessageBox.Show(FindForm(), "That file could not be read as an image. Use a PNG or JPG.", "DemoInk", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            string dest = file;
            try
            {
                dest = Path.Combine(Paths.Dir, "DemoInk-timer-image" + Path.GetExtension(file).ToLowerInvariant());
                if (string.Compare(Path.GetFullPath(file), Path.GetFullPath(dest), true) != 0) File.Copy(file, dest, true);
            }
            catch (Exception ex) { Log.Write("Timer image copy: " + ex.Message); dest = file; }
            PathValue = dest;
            if (Changed != null) Changed(this, EventArgs.Empty);
        }

        protected override void OnDragEnter(DragEventArgs e)
        {
            e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
            hover = e.Effect != DragDropEffects.None;
            Invalidate();
        }
        protected override void OnDragLeave(EventArgs e) { hover = false; Invalidate(); }
        protected override void OnDragDrop(DragEventArgs e)
        {
            hover = false;
            string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files != null && files.Length > 0) Take(files[0]);
            Invalidate();
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            if (path.Length > 0 && ClearRect.Contains(e.Location))
            {
                PathValue = "";
                if (Changed != null) Changed(this, EventArgs.Empty);
                return;
            }
            using (OpenFileDialog d = new OpenFileDialog())
            {
                d.Title = "Background image for the break timer";
                d.Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp;*.gif|All files|*.*";
                if (d.ShowDialog(FindForm()) == DialogResult.OK) Take(d.FileName);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
            using (GraphicsPath p = Theme.Rounded(r, 12f))
            {
                using (SolidBrush b = new SolidBrush(hover ? Theme.Hover : Theme.Card)) g.FillPath(b, p);
                if (thumb != null)
                {
                    Region old = g.Clip;
                    g.SetClip(p);
                    double sc = Math.Max((double)Width / thumb.Width, (double)Height / thumb.Height);
                    float dw = (float)(thumb.Width * sc), dh = (float)(thumb.Height * sc);
                    g.DrawImage(thumb, (Width - dw) / 2f, (Height - dh) / 2f, dw, dh);
                    g.Clip = old;
                }
                using (Pen pen = new Pen(hover ? Theme.Accent : Theme.Border))
                {
                    if (thumb == null) pen.DashStyle = DashStyle.Dash;
                    g.DrawPath(pen, p);
                }
            }
            if (thumb != null)
            {
                Rectangle c = ClearRect;
                using (SolidBrush b = new SolidBrush(Color.FromArgb(220, 30, 30, 32))) g.FillEllipse(b, c);
                using (Pen pen = new Pen(Color.White, 1.6f))
                {
                    int m = c.Width / 3;
                    g.DrawLine(pen, c.Left + m, c.Top + m, c.Right - m, c.Bottom - m);
                    g.DrawLine(pen, c.Right - m, c.Top + m, c.Left + m, c.Bottom - m);
                }
            }
            else
            {
                using (SolidBrush b = new SolidBrush(Theme.Dim))
                using (StringFormat sf = new StringFormat())
                {
                    sf.Alignment = StringAlignment.Center;
                    sf.LineAlignment = StringAlignment.Center;
                    g.DrawString("Drop an image here, or click to choose\nNone yet: plain background color", Font, b, new RectangleF(0, 0, Width, Height), sf);
                }
            }
        }
    }

    // The row of tabs at the top of Settings.
    class Tabs : Control
    {
        public string[] Items = new string[0];
        int index, hot = -1;
        public event EventHandler Changed;

        public Tabs() { SetStyle(Theme.Painted, true); BackColor = Theme.Bg; Cursor = Cursors.Hand; }

        public int SelectedIndex { get { return index; } set { index = value; Invalidate(); } }

        int At(int x) { if (Items.Length == 0) return -1; int i = x * Items.Length / Math.Max(1, Width); return Math.Max(0, Math.Min(Items.Length - 1, i)); }

        protected override void OnMouseMove(MouseEventArgs e) { int h = At(e.X); if (h != hot) { hot = h; Invalidate(); } base.OnMouseMove(e); }
        protected override void OnMouseLeave(EventArgs e) { hot = -1; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            int i = At(e.X);
            if (i >= 0 && i != index) { index = i; Invalidate(); if (Changed != null) Changed(this, EventArgs.Empty); }
            base.OnMouseDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(Theme.Bg);
            using (GraphicsPath p = Theme.Rounded(new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), Height * 0.3f))
            using (Pen pen = new Pen(Theme.Border)) g.DrawPath(pen, p);
            float w = (float)Width / Math.Max(1, Items.Length);
            using (Font bold = new Font("Segoe UI Semibold", Font.Size))
            using (StringFormat sf = new StringFormat(StringFormatFlags.NoWrap))
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                for (int i = 0; i < Items.Length; i++)
                {
                    RectangleF r = new RectangleF(i * w + 3, 3, w - 6, Height - 6);
                    if (i == index || i == hot)
                        using (GraphicsPath p = Theme.Rounded(r, r.Height * 0.3f))
                        using (SolidBrush b = new SolidBrush(i == index ? Theme.Hover : Theme.Card)) g.FillPath(b, p);
                    using (SolidBrush b = new SolidBrush(i == index ? Theme.Accent : Theme.Dim))
                        g.DrawString(Items[i], i == index ? bold : Font, b, r, sf);
                }
            }
        }
    }

    // The break countdown: a floating card or a full-screen cover. Never takes the keyboard.
    class TimerForm : Form
    {
        Settings cfg;
        System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer();
        Bitmap image;
        bool full, done, running, dragging, chime, moved;
        int grab;   // 0 move, 1 right edge, 2 bottom edge, 3 corner
        Point dragFrom;
        float dpi = 1f;
        TimeSpan remaining;
        DateTime last;
        int lastSecs = -1;
        Bitmap bgCache;     // the background at the form's size; rebuilt when the size or the background settings change
        string bgKey = "", imagePath = "";
        class Btn { public string Id; public RectangleF R; }
        List<Btn> buttons = new List<Btn>();
        string hot = "";

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x80 | 0x08000000 | 0x8;   // no taskbar entry, never takes focus, on top
                return cp;
            }
        }

        public TimerForm(Settings cfg)
        {
            this.cfg = cfg;
            full = cfg.TimerStyle == "fullscreen";
            chime = cfg.TimerSound != "none";
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            BackColor = cfg.TimerBg;
            SetStyle(Theme.Painted, true);
            Opacity = Math.Max(0.3, Math.Min(1.0, cfg.TimerOpacity / 100.0));
            using (Graphics g = CreateGraphics()) dpi = g.DpiX / 96f;


            Screen scr = Screen.FromPoint(Cursor.Position);
            if (full) Bounds = scr.Bounds;
            else
            {
                Rectangle wa = scr.WorkingArea;
                int w = cfg.TimerSize == "small" ? 380 : cfg.TimerSize == "large" ? 800 : 560;
                int h = cfg.TimerSize == "small" ? 230 : cfg.TimerSize == "large" ? 460 : 330;
                w = Math.Min((int)(w * dpi), wa.Width - 40); h = Math.Min((int)(h * dpi), wa.Height - 40);
                Rectangle want = new Rectangle(wa.X + (wa.Width - w) / 2, wa.Y + (wa.Height - h) / 2, w, h);
                if (cfg.TimerPlaced && cfg.TimerW >= 200 && cfg.TimerH >= 120)
                {
                    // Reopen where it was left, as long as that spot is still on a screen.
                    Rectangle saved = new Rectangle(cfg.TimerX, cfg.TimerY, cfg.TimerW, cfg.TimerH);
                    Rectangle on = Screen.FromRectangle(saved).WorkingArea;
                    on.Intersect(saved);
                    if (on.Width > 80 && on.Height > 60) want = saved;
                }
                Bounds = want;
                Reshape();
            }
            remaining = TimeSpan.FromMinutes(Math.Max(1, cfg.TimerMinutes));
            running = cfg.TimerAutoStart;
            last = DateTime.Now;
            tick.Interval = 200;
            tick.Tick += delegate
            {
                DateTime now = DateTime.Now;
                if (running)
                {
                    remaining -= now - last;
                    if (remaining <= TimeSpan.Zero)
                    {
                        remaining = TimeSpan.Zero; running = false; done = true;
                        if (chime) Sounds.Play(cfg.TimerSound);
                    }
                    // The display only changes once a second, so repaint only then.
                    int shownSecs = (int)Math.Ceiling(remaining.TotalSeconds);
                    if (shownSecs != lastSecs) { lastSecs = shownSecs; Invalidate(); }
                }
                last = now;
            };
            tick.Start();
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Renderer = new DarkMenuRenderer();
            menu.ShowImageMargin = false;
            ToolStripMenuItem close = new ToolStripMenuItem("Close timer");
            close.ForeColor = Theme.TextC;
            close.Click += delegate { Close(); };
            menu.Items.Add(close);
            ContextMenuStrip = menu;
        }

        void Reshape()
        {
            if (full) return;
            using (GraphicsPath p = Theme.Rounded(new RectangleF(0, 0, Width, Height), 26 * dpi)) Region = new Region(p);
        }

        int GrabAt(Point p)
        {
            if (full) return 0;
            int m = (int)(14 * dpi);
            bool r = p.X >= Width - m, b = p.Y >= Height - m;
            return r && b ? 3 : r ? 1 : b ? 2 : 0;
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (!full && moved)
            {
                cfg.TimerPlaced = true;
                cfg.TimerX = Left; cfg.TimerY = Top; cfg.TimerW = Width; cfg.TimerH = Height;
                try { cfg.Save(); } catch { }
            }
            if (bgCache != null) { bgCache.Dispose(); bgCache = null; }
            base.OnFormClosed(e);
        }

        void Press(string id)
        {
            if (id == "go") { if (done) { remaining = TimeSpan.FromMinutes(Math.Max(1, cfg.TimerMinutes)); done = false; } running = !running; last = DateTime.Now; }
            else if (id == "reset") { remaining = TimeSpan.FromMinutes(Math.Max(1, cfg.TimerMinutes)); done = false; running = false; }
            else if (id == "plus") { remaining += TimeSpan.FromMinutes(1); done = false; }
            else if (id == "bell") chime = !chime;
            else if (id == "close") { Close(); return; }
            Invalidate();
        }

        string ButtonAt(Point p)
        {
            for (int i = 0; i < buttons.Count; i++) if (buttons[i].R.Contains(p)) return buttons[i].Id;
            return "";
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            string id = ButtonAt(e.Location);
            if (id.Length > 0) { Press(id); return; }
            if (!full) { dragging = true; grab = GrabAt(e.Location); dragFrom = grab == 0 ? e.Location : new Point(Width - e.X, Height - e.Y); }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (dragging && grab == 0) { Location = new Point(Left + e.X - dragFrom.X, Top + e.Y - dragFrom.Y); moved = true; }
            else if (dragging)
            {
                int w = Width, h = Height;
                if (grab == 1 || grab == 3) w = Math.Max((int)(260 * dpi), e.X + dragFrom.X);
                if (grab == 2 || grab == 3) h = Math.Max((int)(160 * dpi), e.Y + dragFrom.Y);
                if (w != Width || h != Height) { Size = new Size(w, h); Reshape(); Invalidate(); moved = true; }
            }
            else
            {
                string id = ButtonAt(e.Location);
                int g = id.Length > 0 ? 0 : GrabAt(e.Location);
                Cursor = id.Length > 0 ? Cursors.Hand : g == 3 ? Cursors.SizeNWSE : g == 1 ? Cursors.SizeWE : g == 2 ? Cursors.SizeNS : full ? Cursors.Default : Cursors.SizeAll;
                if (id != hot) { hot = id; Invalidate(); }
            }
            base.OnMouseMove(e);
        }
        protected override void OnMouseUp(MouseEventArgs e) { dragging = false; base.OnMouseUp(e); }
        protected override void OnMouseLeave(EventArgs e) { if (hot.Length > 0) { hot = ""; Invalidate(); } base.OnMouseLeave(e); }
        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            int W = ClientSize.Width, H = ClientSize.Height;
            string key = TimerBack.Key(cfg);
            if (bgCache == null || bgCache.Width != W || bgCache.Height != H || key != bgKey)
            {
                string want = cfg.TimerBgMode == "image" ? cfg.TimerImage : "";
                if (want != imagePath)
                {
                    if (image != null) { image.Dispose(); image = null; }
                    if (want.Length > 0) image = TimerBack.Load(want);
                    imagePath = want;
                }
                if (bgCache != null) bgCache.Dispose();
                bgCache = new Bitmap(Math.Max(1, W), Math.Max(1, H), PixelFormat.Format32bppPArgb);
                using (Graphics bg = Graphics.FromImage(bgCache))
                {
                    bg.SmoothingMode = SmoothingMode.AntiAlias;
                    bg.InterpolationMode = InterpolationMode.HighQualityBilinear;
                    TimerBack.Draw(bg, W, H, cfg, image);
                }
                bgKey = key;
            }
            g.DrawImageUnscaled(bgCache, 0, 0);
            Color ink = cfg.TimerText;
            RectangleF P = full ? new RectangleF(W * 0.14f, H * 0.13f, W * 0.72f, H * 0.74f) : new RectangleF(0.5f, 0.5f, W - 1, H - 1);
            using (GraphicsPath panel = Theme.Rounded(P, full ? P.Height * 0.045f : 26 * dpi))
            {
                if (full) using (SolidBrush glass = new SolidBrush(Color.FromArgb(image != null ? 34 : 14, ink))) g.FillPath(glass, panel);
                using (Pen edge = new Pen(Color.FromArgb(70, ink), Math.Max(1f, dpi))) g.DrawPath(edge, panel);
            }

            int secs = (int)Math.Ceiling(remaining.TotalSeconds);
            string time = secs >= 3600 ? (secs / 3600) + ":" + ((secs / 60) % 60).ToString("00") + ":" + (secs % 60).ToString("00")
                : (secs / 60) + ":" + (secs % 60).ToString("00");
            string msg = done ? "time is up" : cfg.TimerMessage;
            float msgPx = Math.Max(10f, P.Height * 0.105f), timePx = Math.Max(20f, P.Height * 0.44f);
            using (StringFormat sf = new StringFormat(StringFormatFlags.NoWrap))
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                sf.Trimming = StringTrimming.EllipsisCharacter;
                using (Font probe = new Font("Segoe UI", timePx, FontStyle.Bold, GraphicsUnit.Pixel))
                {
                    float tw = g.MeasureString(time, probe).Width;
                    if (tw > P.Width * 0.9f) timePx *= P.Width * 0.9f / tw;
                }
                using (Font fMsg = new Font("Segoe UI Semibold", msgPx, FontStyle.Regular, GraphicsUnit.Pixel))
                using (Font fTime = new Font("Segoe UI", timePx, FontStyle.Bold, GraphicsUnit.Pixel))
                using (SolidBrush bMsg = new SolidBrush(ink))
                using (SolidBrush bTime = new SolidBrush(done ? Theme.Warn : ink))
                {
                    float th = fTime.GetHeight(g) * 0.86f, mh = fMsg.GetHeight(g);
                    float blockTop = P.Y + P.Height * 0.44f - (th + mh) / 2f;
                    if (msg.Trim().Length > 0) g.DrawString(msg, fMsg, bMsg, new RectangleF(P.X + P.Width * 0.04f, blockTop, P.Width * 0.92f, mh), sf);
                    g.DrawString(time, fTime, bTime, new RectangleF(P.X, blockTop + mh * 0.9f, P.Width, th), sf);
                }

                // buttons
                float bh = Math.Max(24f * dpi, Math.Min(46f * dpi, P.Height * 0.095f));
                string[] ids = { "go", "reset", "plus", "bell", "close" };
                string[] labels = { running ? "Pause" : (done ? "Restart" : "Start"), "Reset", "+1 min", "", "Close" };
                using (Font fBtn = new Font("Segoe UI Semibold", bh * 0.42f, FontStyle.Regular, GraphicsUnit.Pixel))
                {
                    float gap = bh * 0.32f, total = 0;
                    float[] widths = new float[ids.Length];
                    for (int i = 0; i < ids.Length; i++)
                    {
                        widths[i] = ids[i] == "bell" ? bh * 1.5f : g.MeasureString(labels[i], fBtn).Width + bh * 1.0f;
                        total += widths[i] + (i > 0 ? gap : 0);
                    }
                    float x = P.X + (P.Width - total) / 2f, y = P.Bottom - P.Height * 0.11f - bh;
                    buttons.Clear();
                    for (int i = 0; i < ids.Length; i++)
                    {
                        RectangleF r = new RectangleF(x, y, widths[i], bh);
                        Btn b = new Btn(); b.Id = ids[i]; b.R = r; buttons.Add(b);
                        using (GraphicsPath bp = Theme.Rounded(r, bh / 2f))
                        {
                            using (SolidBrush fill = new SolidBrush(Color.FromArgb(hot == ids[i] ? 70 : 28, ink))) g.FillPath(fill, bp);
                            using (Pen edge = new Pen(Color.FromArgb(110, ink))) g.DrawPath(edge, bp);
                        }
                        if (ids[i] == "bell")
                        {
                            float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f, a = bh * 0.2f;
                            using (Pen pen = new Pen(ink, Math.Max(1.4f, bh * 0.05f)))
                            {
                                pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round; pen.LineJoin = LineJoin.Round;
                                g.DrawArc(pen, cx - a * 0.85f, cy - a * 1.1f, a * 1.7f, a * 1.9f, 180, 180);
                                g.DrawLines(pen, new PointF[] { new PointF(cx - a * 0.85f, cy - a * 0.15f), new PointF(cx - a * 0.85f, cy + a * 0.45f), new PointF(cx - a * 1.2f, cy + a * 0.8f), new PointF(cx + a * 1.2f, cy + a * 0.8f), new PointF(cx + a * 0.85f, cy + a * 0.45f), new PointF(cx + a * 0.85f, cy - a * 0.15f) });
                                g.DrawLine(pen, cx - a * 0.25f, cy + a * 1.2f, cx + a * 0.25f, cy + a * 1.2f);
                                if (!chime) g.DrawLine(pen, cx - a * 1.3f, cy - a * 1.2f, cx + a * 1.3f, cy + a * 1.3f);
                            }
                        }
                        else using (SolidBrush tb = new SolidBrush(ink)) g.DrawString(labels[i], fBtn, tb, r, sf);
                        x += widths[i] + gap;
                    }
                }
            }
            if (!full)
            {
                // resize grip in the bottom-right corner
                using (Pen grip = new Pen(Color.FromArgb(120, ink), Math.Max(1.2f, dpi)))
                {
                    grip.StartCap = LineCap.Round; grip.EndCap = LineCap.Round;
                    float m = 12 * dpi;
                    for (int i = 1; i <= 2; i++) g.DrawLine(grip, W - m - i * 5 * dpi, H - m, W - m, H - m - i * 5 * dpi);
                }
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { tick.Stop(); if (image != null) { image.Dispose(); image = null; } }
            base.Dispose(disposing);
        }
    }

    // Shown once on first run, and from Settings > General.
    class WelcomeForm : DarkForm
    {
        public WelcomeForm(Settings s, Overlay overlay) : base("Welcome to DemoInk")
        {
            int w = 600, y = 20;
            Label title = AddLabel("Draw on your live screen", 22, y, w, 34, Theme.TextC);
            title.Font = new Font("Segoe UI Semibold", 16f);
            y += 40;
            AddLabel("Nothing underneath is paused or frozen. Videos keep playing, pages keep loading, and your slideshow stays in presenter mode.", 24, y, w - 8, 40, Theme.Dim);
            y += 52;

            string[] titles = { "THE THREE THINGS TO KNOW", "ALSO HERE" };
            List<string[]>[] groups = { new List<string[]>(), new List<string[]>() };
            groups[0].Add(new string[] { "Tap  " + Program.K(s, "Draw"), "Draw mode on. Drag to draw. Esc or right-click to stop" });
            groups[0].Add(new string[] { "Hold  " + Program.K(s, "Draw"), "Draw only while held. Let go and you are back in your demo" });
            StringBuilder c = new StringBuilder();
            int n = 0;
            foreach (KeyValuePair<uint, Color> kv in s.ColorKeys) { if (n++ >= 6) break; c.Append((char)kv.Key).Append(' '); }
            groups[0].Add(new string[] { c.ToString().Trim(), "Change color while drawing" });
            groups[1].Add(new string[] { Program.K(s, "Arrow"), "Arrow. Every shape has its own hotkey" });
            groups[1].Add(new string[] { Program.K(s, "Whiteboard"), "Whiteboard with a toolbar. It remembers what you drew" });
            groups[1].Add(new string[] { Program.K(s, "Highlight"), "Highlight your pointer" });
            groups[1].Add(new string[] { Program.K(s, "Timer"), "Break timer" });
            groups[1].Add(new string[] { Program.K(s, "Clear"), "Clear all ink" });
            for (int i = 0; i < 2; i++)
            {
                Label caps = AddCaps(titles[i]);
                caps.SetBounds(S(24), S(y), S(w), S(16));
                y += 22;
                HelpCard card = new HelpCard();
                card.Font = Font;
                card.Rows = groups[i];
                card.KeyWidth = S(150);
                card.RowHeight = S(26);
                int h = groups[i].Count * 26 + 14;
                card.SetBounds(S(22), S(y), S(w), S(h));
                host.Controls.Add(card);
                y += h + 16;
            }
            AddLabel("DemoInk lives in the tray, near the clock. Double-click its icon for settings. In Zoom, Teams or Meet, share your whole screen, not a single window, or the audience will not see the ink.", 24, y, w - 8, 56, Theme.Dim);
            y += 66;

            FlatBtn go = new FlatBtn();
            go.Primary = true;
            go.Text = "Try it now";
            go.SetBounds(S(22), S(y), S(130), S(36));
            go.Click += delegate { Close(); overlay.StartFromMenu(); };
            host.Controls.Add(go);
            FlatBtn settings = new FlatBtn();
            settings.Text = "Open settings";
            settings.SetBounds(S(160), S(y), S(130), S(36));
            settings.Click += delegate { Close(); Program.ShowSettings(); };
            host.Controls.Add(settings);
            FlatBtn done = new FlatBtn();
            done.Text = "Got it";
            done.SetBounds(S(298), S(y), S(100), S(36));
            done.Click += delegate { Close(); };
            host.Controls.Add(done);
            y += 54;
            SizeTo(S(w + 44), S(y));
        }
    }

    // A shortcut in the user's Startup folder. No registry, no admin rights.
    [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
    class ShellLinkObject { }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
    interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int cch, IntPtr pfd, int flags);
        void GetIDList(out IntPtr ppidl);
        void SetIDList(IntPtr pidl);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder name, int cch);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string name);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder dir, int cch);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string dir);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder args, int cch);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string args);
        void GetHotkey(out short hotkey);
        void SetHotkey(short hotkey);
        void GetShowCmd(out int show);
        void SetShowCmd(int show);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int cch, out int icon);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path, int icon);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path, int reserved);
        void Resolve(IntPtr hwnd, int flags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
    }

    class SettingsForm : DarkForm
    {
        Overlay overlay;
        Settings cfg;
        bool loading = true;

        Tabs tabs;
        Panel pInk, pPen, pCursor, pTimer, pGeneral;
        Label gCapsStart, gStartupNote, gCapsHelp, gCapsFiles, gCapsAbout, gAbout;
        Check gStartup;
        FlatBtn gWelcome, gShortcuts, gFolder, gReset, gQuit;
        Label banner, status;
        FlatBtn shortcuts;

        static readonly string[] Friendly = { "Draw (pen)", "Arrow", "Line", "Rectangle", "Ellipse", "Type text", "Whiteboard", "Blackboard", "Clear all ink", "Cursor highlight", "Break timer", "Eraser" };
        static readonly string[] InkKeys = { "Draw", "Arrow", "Line", "Rectangle", "Ellipse", "Eraser", "Text", "Whiteboard", "Blackboard", "Clear" };
        static string FriendlyOf(string name) { return Friendly[Array.IndexOf(Settings.KeyNames, name)]; }
        Dictionary<string, HotkeyField> keyField = new Dictionary<string, HotkeyField>();

        // annotations page
        Label capsMode, modeHint, capsKeys, capsPen, capsColors, capsInk, arrowLabel, indicatorLabel, capsDrawKeys, drawKeysHint, toolbarLabel;
        Picker toolbarMode;
        List<RadioDot> colorDots = new List<RadioDot>();
        List<HotkeyField> colorHot = new List<HotkeyField>();
        int startIndex;
        Picker mode, arrowHead, indicator;
        List<Label> keyLabels = new List<Label>();
        Label[] penLabels = new Label[4], penValues = new Label[4];
        Slider[] penSliders = new Slider[4];
        List<TextField> colorKeys = new List<TextField>();
        List<HexField> colorHex = new List<HexField>();
        List<FlatBtn> colorRemove = new List<FlatBtn>();
        FlatBtn addColor;
        Check clearOnExit, fadeHold, fadeToggle, smartShapes;
        Slider fadeHoldSec, fadeToggleSec;
        Label fadeHoldVal, fadeToggleVal;
        static readonly string[] DrawKeyLabels = { "Type text", "Erase all", "Highlighter", "Whiteboard", "Blackboard", "Eraser", "Clean shapes", "Fading ink" };
        List<TextField> drawKeyBoxes = new List<TextField>();
        List<Label> drawKeyLabels = new List<Label>();

        // cursor page
        Check cursorOn, cursorRipple;
        Label cHotLabel, cStyleLabel, cSizeLabel, cSizeVal, cColorLabel, cOpLabel, cOpVal, cShowLabel, cHelp;
        Picker cStyle, cShow;
        Slider cSize, cOpacity;
        HexField cColor;

        // timer page
        Label tHotLabel, tLenLabel, tLenVal, tMsgLabel, tStyleLabel, tOpLabel, tOpVal, tCapsImage, tHelp, tSizeLabel, tBgLabel, tGradALabel, tGradBLabel, tTextLabel, tSoundLabel;
        Picker tBgMode;
        BgPreview tPreview;
        Picker tSound;
        ImageDrop tImage;
        FlatBtn tPlay;
        Picker tSize;
        HexField tBg, tGradA, tGradB, tText;
        Check tAuto;
        Slider tMinutes, tOpacity;
        TextField tMessage;
        Picker tStyle;
        FlatBtn tStart;

        const int LeftX = 22, ColW = 356, RightX = 414, ContentW = 792, MaxColors = 14;

        Label L(Control page, string text, Color c)
        {
            Label l = new Label();
            l.Text = text; l.ForeColor = c; l.BackColor = Theme.Bg;
            page.Controls.Add(l);
            return l;
        }

        Label Caps(Control page, string text)
        {
            Label l = L(page, text, Theme.Dim);
            l.Font = new Font("Segoe UI Semibold", 7.75f);
            return l;
        }

        Panel Page()
        {
            Panel p = new Panel();
            p.BackColor = Theme.Bg; p.ForeColor = Theme.TextC;
            host.Controls.Add(p);
            return p;
        }

        HotkeyField Hot(Control page, string name)
        {
            HotKey h;
            HotkeyField f = new HotkeyField();
            f.Value = cfg.Keys.TryGetValue(name, out h) && h.Valid ? h.Label : "None";
            f.CaptureState = delegate(bool on) { if (on) overlay.SuspendGlobal(); else overlay.RegisterGlobal(); };
            f.Changed += delegate { Apply(); };
            page.Controls.Add(f);
            keyField[name] = f;
            return f;
        }

        Check Toggle(Control page, string text, bool on)
        {
            Check c = new Check();
            c.Text = text;
            c.Checked = on;
            c.CheckedChanged += delegate { UpdateValueLabels(); Apply(); };
            page.Controls.Add(c);
            return c;
        }

        Slider Slide(Control page, int min, int max, int value)
        {
            Slider sl = new Slider();
            sl.Minimum = min; sl.Maximum = max; sl.Value = value;
            sl.ValueChanged += delegate { UpdateValueLabels(); };
            sl.Committed += delegate { Apply(); };
            page.Controls.Add(sl);
            return sl;
        }

        Picker Pick(Control page, string[] items, int selected)
        {
            Picker p = new Picker();
            p.Items.AddRange(items);
            p.SelectedIndex = selected;
            p.Changed += delegate { UpdateModeHint(); Apply(); };
            page.Controls.Add(p);
            return p;
        }

        FlatBtn Button(Control page, string text, EventHandler click)
        {
            FlatBtn b = new FlatBtn();
            b.Text = text;
            b.Click += click;
            page.Controls.Add(b);
            return b;
        }

        static int IndexOf(string[] values, string v) { int i = Array.IndexOf(values, v); return i < 0 ? 0 : i; }
        static readonly string[] ModeValues = { "auto", "toggle", "hold" }, IndicatorValues = { "dot", "crosshair", "arrow" };
        static readonly string[] StyleValues = { "ring", "disc", "laser", "spotlight" }, ShowValues = { "always", "moving", "click" }, ToolbarValues = { "board", "always", "never" }, SoundValues = { "chime", "bell", "beeps", "windows", "none" }, TimerStyles = { "window", "fullscreen" }, TimerSizes = { "small", "medium", "large" };

        public SettingsForm(Overlay overlay) : base("DemoInk settings")
        {
            this.overlay = overlay;
            cfg = overlay.Cfg;   // one shared object: everything reads and edits the same settings

            tabs = new Tabs();
            tabs.Font = Font;
            tabs.Items = new string[] { "Annotations", "Pen and ink", "Cursor", "Timer", "General" };
            tabs.Changed += delegate { Arrange(); };
            host.Controls.Add(tabs);
            banner = AddLabel("", LeftX, 0, ContentW - 2 * LeftX, 20, Theme.Warn);

            // ----- annotations, then pen and ink -----
            pInk = Page();
            pPen = Page();
            capsMode = Caps(pInk, "DRAWING TOOL ACTIVATION");
            mode = Pick(pInk, new string[] { "Tap or hold  (both)", "Tap to turn on", "Press and hold" }, IndexOf(ModeValues, cfg.ActivationMode));
            modeHint = L(pInk, "", Theme.Dim);
            capsKeys = Caps(pInk, "HOTKEYS  (click one, then press new keys)");
            for (int i = 0; i < InkKeys.Length; i++)
            {
                keyLabels.Add(L(pInk, FriendlyOf(InkKeys[i]), Theme.TextC));
                Hot(pInk, InkKeys[i]);
            }

            capsPen = Caps(pPen, "PEN AND TEXT");
            string[] names = { "Pen width", "Highlighter width", "Highlighter strength", "Text size" };
            int[] mins = { 1, 8, 10, 16 }, maxs = { 30, 80, 90, 120 };
            int[] vals = { (int)Math.Round(cfg.PenWidth), (int)Math.Round(cfg.HighlighterWidth), cfg.HighlighterOpacity, (int)Math.Round(cfg.FontSize) };
            for (int i = 0; i < 4; i++)
            {
                penLabels[i] = L(pPen, names[i], Theme.TextC);
                penSliders[i] = Slide(pPen, mins[i], maxs[i], vals[i]);
                penValues[i] = L(pPen, "", Theme.Dim);
            }
            arrowLabel = L(pPen, "Arrow points to", Theme.TextC);
            arrowHead = Pick(pPen, new string[] { "Where I release", "Where I click" }, cfg.ArrowHeadAtStart ? 1 : 0);
            indicatorLabel = L(pPen, "Drawing indicator", Theme.TextC);
            indicator = Pick(pPen, new string[] { "Dot in the pen color", "Crosshair", "Normal arrow" }, IndexOf(IndicatorValues, cfg.Indicator));

            toolbarLabel = L(pPen, "Show toolbar", Theme.TextC);
            toolbarMode = Pick(pPen, new string[] { "On the whiteboard only", "Whenever draw mode is on", "Never" }, IndexOf(ToolbarValues, cfg.ToolbarMode));
            smartShapes = Toggle(pPen, "Clean up rough shapes as I draw", cfg.SmartShapes);

            capsColors = Caps(pInk, "COLORS  (tick = start color, key = while drawing, hotkey = anywhere)");
            foreach (KeyValuePair<uint, Color> kv in cfg.ColorKeys)
            {
                if (kv.Value.ToArgb() == cfg.DefaultColor.ToArgb()) startIndex = colorKeys.Count;
                AddColorRow(((char)kv.Key).ToString(), kv.Value, cfg.ColorHotLabel(kv.Key));
            }
            MarkStart();
            addColor = new FlatBtn();
            addColor.Text = "+ Add color";
            addColor.Click += delegate
            {
                if (colorKeys.Count >= MaxColors) return;
                AddColorRow(NextFreeKey(), Theme.Accent, "None");
                Arrange();
                Apply();
            };
            pInk.Controls.Add(addColor);

            capsInk = Caps(pPen, "WHEN INK GOES AWAY");
            clearOnExit = Toggle(pPen, "Clear all ink when I leave draw mode", cfg.ClearOnExit);
            fadeHold = Toggle(pPen, "Fade press-and-hold ink", cfg.FadeAfterHoldSeconds > 0);
            fadeToggle = Toggle(pPen, "Fade draw-mode ink", cfg.FadeInToggleSeconds > 0);
            fadeHoldSec = Slide(pPen, 1, 15, cfg.FadeAfterHoldSeconds > 0 ? (int)Math.Round(cfg.FadeAfterHoldSeconds) : 3);
            fadeToggleSec = Slide(pPen, 1, 15, cfg.FadeInToggleSeconds > 0 ? (int)Math.Round(cfg.FadeInToggleSeconds) : 3);
            fadeHoldVal = L(pPen, "", Theme.Dim);
            fadeToggleVal = L(pPen, "", Theme.Dim);

            capsDrawKeys = Caps(pPen, "KEYS WHILE DRAWING");
            for (int i = 0; i < Settings.DrawKeyNames.Length; i++)
            {
                TextField k = new TextField();
                uint dk = cfg.DK(Settings.DrawKeyNames[i]);
                k.Text = dk == 0 ? "" : ((char)dk).ToString();
                k.Inner.MaxLength = 1;
                k.Inner.CharacterCasing = CharacterCasing.Upper;
                k.Inner.TextAlign = HorizontalAlignment.Center;
                k.TextChanged += delegate { Apply(); };
                pPen.Controls.Add(k);
                drawKeyBoxes.Add(k);
                drawKeyLabels.Add(L(pPen, DrawKeyLabels[i], Theme.TextC));
            }
            drawKeysHint = L(pPen, "Always on while drawing: Ctrl+Z undo, Up / Down pen width, Esc or right-click to leave.", Theme.Dim);

            // ----- cursor -----
            pCursor = Page();
            cursorOn = Toggle(pCursor, "Highlight my pointer", cfg.CursorOn);
            cHotLabel = L(pCursor, "Turn on or off", Theme.TextC);
            Hot(pCursor, "Highlight");
            cStyleLabel = L(pCursor, "Style", Theme.TextC);
            cStyle = new Picker();
            cStyle.Items.AddRange(new string[] { "Ring", "Disc", "Laser", "Spotlight" });
            cStyle.SelectedIndex = IndexOf(StyleValues, cfg.CursorStyle);
            cStyle.Changed += delegate
            {
                // Each style remembers its own size, color and strength: show the ones for the style just picked.
                bool was = loading;
                loading = true;
                cfg.CursorStyle = StyleValues[cStyle.SelectedIndex];
                cSize.Value = cfg.CursorSize;
                cOpacity.Value = cfg.CursorOpacity;
                cColor.Value = cfg.CursorColor;
                loading = was;
                UpdateValueLabels();
                Apply();
            };
            pCursor.Controls.Add(cStyle);
            cSizeLabel = L(pCursor, "Size", Theme.TextC);
            cSize = Slide(pCursor, 20, 300, cfg.CursorSize);
            cSizeVal = L(pCursor, "", Theme.Dim);
            cColorLabel = L(pCursor, "Color", Theme.TextC);
            cColor = new HexField();
            cColor.Value = cfg.CursorColor;
            cColor.Changed += delegate { Apply(); };
            pCursor.Controls.Add(cColor);
            cOpLabel = L(pCursor, "Strength", Theme.TextC);
            cOpacity = Slide(pCursor, 10, 100, cfg.CursorOpacity);
            cOpVal = L(pCursor, "", Theme.Dim);
            cShowLabel = L(pCursor, "Show it", Theme.TextC);
            cShow = Pick(pCursor, new string[] { "Always", "Only while the pointer moves", "Only while I click" }, IndexOf(ShowValues, cfg.CursorShow));
            cursorRipple = Toggle(pCursor, "Ripple on every click", cfg.CursorRipple);
            cHelp = L(pCursor, "A highlight that follows your pointer so the audience never loses it.\n\nRing and Disc circle the pointer. Laser is a glowing dot. Spotlight dims the whole screen except a circle around the pointer; Strength sets how dark.\n\nEach style remembers its own size, color and strength. The highlight hides by itself while you draw.", Theme.Dim);

            // ----- timer -----
            pTimer = Page();
            tHotLabel = L(pTimer, "Start or stop", Theme.TextC);
            Hot(pTimer, "Timer");
            tLenLabel = L(pTimer, "Length", Theme.TextC);
            tMinutes = Slide(pTimer, 1, 60, Math.Min(60, cfg.TimerMinutes));
            tLenVal = L(pTimer, "", Theme.Dim);
            tMsgLabel = L(pTimer, "Message", Theme.TextC);
            tMessage = new TextField();
            tMessage.Text = cfg.TimerMessage;
            tMessage.TextChanged += delegate { Apply(); };
            pTimer.Controls.Add(tMessage);
            tStyleLabel = L(pTimer, "Show as", Theme.TextC);
            tStyle = Pick(pTimer, new string[] { "Floating card", "Full screen" }, IndexOf(TimerStyles, cfg.TimerStyle));
            tSizeLabel = L(pTimer, "Card size", Theme.TextC);
            tSize = new Picker();
            tSize.Items.AddRange(new string[] { "Small", "Medium", "Large" });
            tSize.SelectedIndex = IndexOf(TimerSizes, cfg.TimerSize);
            tSize.Changed += delegate
            {
                // Picking a size drops any hand-made size and position, so the card opens centered at that size.
                overlay.Cfg.TimerPlaced = false;
                overlay.Cfg.TimerW = 0; overlay.Cfg.TimerH = 0;
                Apply();
            };
            pTimer.Controls.Add(tSize);
            tAuto = Toggle(pTimer, "Start counting as soon as it opens", cfg.TimerAutoStart);
            tCapsImage = Caps(pTimer, "BACKGROUND");
            tBgMode = new Picker();
            tBgMode.Items.AddRange(TimerBack.Names);
            tBgMode.SelectedIndex = IndexOf(Settings.TimerBgModes, cfg.TimerBgMode);
            tBgMode.Changed += delegate { FitTimerText(true); Apply(); Arrange(); };
            pTimer.Controls.Add(tBgMode);
            tPreview = new BgPreview();
            tPreview.Cfg = cfg;
            pTimer.Controls.Add(tPreview);
            tBgLabel = L(pTimer, "Color", Theme.TextC);
            tBg = new HexField();
            tBg.Value = cfg.TimerBg;
            tBg.Changed += delegate { FitTimerText(false); Apply(); };
            pTimer.Controls.Add(tBg);
            tGradALabel = L(pTimer, "From", Theme.TextC);
            tGradA = new HexField();
            tGradA.Value = cfg.TimerGradA;
            tGradA.Changed += delegate { FitTimerText(false); Apply(); };
            pTimer.Controls.Add(tGradA);
            tGradBLabel = L(pTimer, "To", Theme.TextC);
            tGradB = new HexField();
            tGradB.Value = cfg.TimerGradB;
            tGradB.Changed += delegate { FitTimerText(false); Apply(); };
            pTimer.Controls.Add(tGradB);
            tTextLabel = L(pTimer, "Text", Theme.TextC);
            tText = new HexField();
            tText.Value = cfg.TimerText;
            tText.Changed += delegate { Apply(); };
            pTimer.Controls.Add(tText);
            tOpLabel = L(pTimer, "Opacity", Theme.TextC);
            tOpacity = Slide(pTimer, 30, 100, cfg.TimerOpacity);
            tOpVal = L(pTimer, "", Theme.Dim);
            tSoundLabel = L(pTimer, "Sound at the end", Theme.TextC);
            tSound = Pick(pTimer, new string[] { "Soft chime", "Bell", "Three beeps", "Windows sound", "No sound" }, IndexOf(SoundValues, cfg.TimerSound));
            tPlay = Button(pTimer, "Play", delegate { Sounds.Play(SoundValues[tSound.SelectedIndex]); });

            tImage = new ImageDrop();
            tImage.PathValue = cfg.TimerImage;
            tImage.Changed += delegate { cfg.TimerImage = tImage.PathValue; Apply(); };
            pTimer.Controls.Add(tImage);
            tStart = new FlatBtn();
            tStart.Primary = true;
            tStart.Text = "Start timer now";
            tStart.Font = new Font("Segoe UI Semibold", 10.5f);
            tStart.Click += delegate { Program.ToggleTimer(); };
            pTimer.Controls.Add(tStart);
            tHelp = L(pTimer, "Pick a built-in background, or choose Solid color, Gradient or Image to make your own. An image is dimmed so the time stays readable.\n\nFloating card: drag it anywhere, drag its right or bottom edge to resize. It reopens where you left it.\n\nClose with Esc, the Close button, or the hotkey.", Theme.Dim);

            // ----- general -----
            pGeneral = Page();
            gCapsStart = Caps(pGeneral, "STARTUP");
            gStartup = new Check();
            gStartup.Text = "Start DemoInk when I sign in to Windows";
            gStartup.Checked = Program.StartupEnabled();
            gStartup.CheckedChanged += delegate
            {
                if (loading) return;
                if (!Program.SetStartup(gStartup.Checked))
                {
                    loading = true; gStartup.Checked = Program.StartupEnabled(); loading = false;
                    ShowStatus("Could not change the startup shortcut. Details are in DemoInk-log.txt.");
                }
            };
            pGeneral.Controls.Add(gStartup);
            gStartupNote = L(pGeneral, "Adds a shortcut to your personal Startup folder. No admin rights and no registry changes.", Theme.Dim);
            gCapsHelp = Caps(pGeneral, "HELP");
            gWelcome = Button(pGeneral, "Show the quick tour", delegate { Program.ShowWelcome(); });
            gShortcuts = Button(pGeneral, "All shortcuts", delegate { Program.ShowHelp(); });
            gCapsFiles = Caps(pGeneral, "SETTINGS AND FILES");
            gFolder = Button(pGeneral, "Open DemoInk folder", delegate { try { Process.Start(Paths.Dir); } catch (Exception ex) { Log.Write("Open folder: " + ex.Message); } });
            gReset = Button(pGeneral, "Reset all settings", delegate
            {
                if (MessageBox.Show(this, "Put every DemoInk setting back to its default? Your hotkeys, colors and timer setup will be replaced.", "DemoInk", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                Program.ResetSettings();
            });
            gQuit = Button(pGeneral, "Quit DemoInk", delegate { Application.Exit(); });
            gCapsAbout = Caps(pGeneral, "ABOUT");
            gAbout = L(pGeneral, "DemoInk " + Program.Version + "\n\nDraws on a see-through layer over your live screen, so nothing underneath is paused.\n\nIt does not capture your screen, does not use the network, and does not install keyboard or mouse hooks. Your settings are saved in your DemoInk data folder (the button above opens it).\n\nDemoInk is free and open source under the MIT license. Source and new versions: github.com/GitGibbs123/DemoInk\n\nClosing this window leaves DemoInk running in the tray, near the clock.", Theme.Dim);

            shortcuts = new FlatBtn();
            shortcuts.Text = "Shortcuts";
            shortcuts.Click += delegate { Program.ShowHelp(); };
            host.Controls.Add(shortcuts);
            status = AddLabel("", 0, 0, 10, 10, Theme.Dim);

            UpdateModeHint();
            UpdateValueLabels();
            loading = false;
            ShowStatus(null);
        }

        // The highlight was switched with its hotkey while this window is open.
        public void SyncCursorToggle(bool on)
        {
            bool was = loading;
            loading = true;
            cfg.CursorOn = on;
            cursorOn.Checked = on;
            loading = was;
        }

        void MarkStart()
        {
            if (startIndex < 0 || startIndex >= colorDots.Count) startIndex = 0;
            for (int i = 0; i < colorDots.Count; i++) { colorDots[i].Checked = i == startIndex; colorDots[i].Invalidate(); }
        }

        void AddColorRow(string key, Color c, string hotkey)
        {
            HotkeyField hot = new HotkeyField();
            hot.Value = hotkey;
            hot.CaptureState = delegate(bool on) { if (on) overlay.SuspendGlobal(); else overlay.RegisterGlobal(); };
            hot.Changed += delegate { Apply(); };
            RadioDot dot = new RadioDot();
            dot.Click += delegate { startIndex = colorDots.IndexOf(dot); MarkStart(); Apply(); };
            TextField k = new TextField();
            k.Text = key;
            k.Inner.MaxLength = 1;
            k.Inner.CharacterCasing = CharacterCasing.Upper;
            k.Inner.TextAlign = HorizontalAlignment.Center;
            k.TextChanged += delegate { Apply(); };
            HexField hx = new HexField();
            hx.Value = c;
            hx.Changed += delegate { Apply(); };
            FlatBtn rm = new FlatBtn();
            rm.Text = "Del";
            rm.Click += delegate
            {
                int at = colorRemove.IndexOf(rm);
                if (at < 0 || colorKeys.Count <= 1) return;
                pInk.Controls.Remove(colorDots[at]); pInk.Controls.Remove(colorKeys[at]); pInk.Controls.Remove(colorHex[at]); pInk.Controls.Remove(colorHot[at]); pInk.Controls.Remove(rm);
                colorDots[at].Dispose(); colorKeys[at].Dispose(); colorHex[at].Dispose(); colorHot[at].Dispose(); rm.Dispose();
                colorDots.RemoveAt(at); colorKeys.RemoveAt(at); colorHex.RemoveAt(at); colorHot.RemoveAt(at); colorRemove.RemoveAt(at);
                if (startIndex == at) startIndex = 0; else if (startIndex > at) startIndex--;
                MarkStart();
                Arrange();
                Apply();
            };
            pInk.Controls.Add(dot); pInk.Controls.Add(k); pInk.Controls.Add(hx); pInk.Controls.Add(hot); pInk.Controls.Add(rm);
            colorDots.Add(dot); colorKeys.Add(k); colorHex.Add(hx); colorHot.Add(hot); colorRemove.Add(rm);
        }

        string NextFreeKey()
        {
            string order = "CMVNQSUXZADFGIJL23456789";
            for (int i = 0; i < order.Length; i++)
            {
                string c = order[i].ToString();
                bool used = false;
                for (int j = 0; j < colorKeys.Count; j++) if (colorKeys[j].Text.Trim().ToUpperInvariant() == c) used = true;
                for (int j = 0; j < drawKeyBoxes.Count; j++) if (drawKeyBoxes[j].Text.Trim().ToUpperInvariant() == c) used = true;
                if (!used) return c;
            }
            return "";
        }

        void UpdateModeHint()
        {
            if (mode == null || modeHint == null) return;
            int m = mode.SelectedIndex;
            if (m == 0) modeHint.Text = "Tap a hotkey: draw mode stays on until Esc or right-click.\nHold a hotkey: you draw only while it is down, then you are straight back in your demo.";
            else if (m == 1) modeHint.Text = "Press a hotkey to turn draw mode on. Leave with Esc or right-click. While dragging, Ctrl, Shift and Ctrl+Shift give a rectangle, line and arrow.";
            else modeHint.Text = "You draw only while a hotkey is held down. Each tool has its own hotkey below: hold the Arrow hotkey to draw an arrow.";
        }

        // Keeps the timer text readable on its background. always: a new background was chosen, so set the text
        // color that suits it. Otherwise a color was edited: only step in if the text would vanish into it.
        void FitTimerText(bool always)
        {
            bool light = TimerBack.IsLight(Settings.TimerBgModes[tBgMode.SelectedIndex], tBg.Value, tGradA.Value, tGradB.Value);
            if (always || TimerBack.Light(tText.Value) == light) tText.Value = light ? Color.FromArgb(0x1B, 0x1C, 0x1F) : Color.White;
        }

        void UpdateValueLabels()
        {
            if (tHelp == null) return;   // still building
            penValues[0].Text = penSliders[0].Value + " px";
            penValues[1].Text = penSliders[1].Value + " px";
            penValues[2].Text = penSliders[2].Value + " %";
            penValues[3].Text = penSliders[3].Value + " px";
            fadeHoldSec.Enabled = fadeHold.Checked;
            fadeToggleSec.Enabled = fadeToggle.Checked;
            fadeHoldVal.Text = fadeHold.Checked ? "after " + fadeHoldSec.Value + " s" : "never";
            fadeToggleVal.Text = fadeToggle.Checked ? "after " + fadeToggleSec.Value + " s" : "never";
            cSizeVal.Text = cSize.Value + " px";
            cOpVal.Text = cOpacity.Value + " %";
            tLenVal.Text = tMinutes.Value + " min";
            tOpVal.Text = tOpacity.Value + " %";
        }

        void Place(Control c, int x, int y, int w, int h) { c.SetBounds(S(x), S(y), S(w), S(h)); }

        void Row(Label label, Control field, ref int y, int fieldH)
        {
            Place(label, LeftX, y + (fieldH - 20) / 2, 140, 20);
            Place(field, LeftX + 146, y, ColW - 146, fieldH);
            y += fieldH + 8;
        }

        void SliderRow(Label label, Slider sl, Label value, ref int y)
        {
            Place(label, LeftX, y + 4, 140, 20);
            Place(sl, LeftX + 146, y, ColW - 146 - 62, 28);
            Place(value, LeftX + ColW - 56, y + 4, 56, 20);
            y += 34;
        }

        int ArrangeInk()
        {
            int y = 4;
            Place(capsMode, LeftX, y, ColW, 16); y += 22;
            Place(mode, LeftX, y, ColW, 32); y += 40;
            Place(modeHint, LeftX, y, ColW, 58); y += 68;
            Place(capsKeys, LeftX, y, ColW, 16); y += 22;
            for (int i = 0; i < InkKeys.Length; i++)
            {
                Place(keyLabels[i], LeftX, y + 5, 140, 20);
                Place(keyField[InkKeys[i]], LeftX + 146, y, ColW - 146, 30);
                y += 34;
            }
            int leftBottom = y + 4;

            y = 4;
            Place(capsColors, RightX, y, ColW, 16); y += 22;
            for (int i = 0; i < colorKeys.Count; i++)
            {
                Place(colorDots[i], RightX - 4, y, 30, 30);
                Place(colorKeys[i], RightX + 28, y, 40, 30);
                Place(colorHex[i], RightX + 74, y, 112, 30);
                Place(colorHot[i], RightX + 192, y, 118, 30);
                Place(colorRemove[i], RightX + 316, y, 40, 30);
                colorRemove[i].Enabled = colorKeys.Count > 1;
                y += 36;
            }
            Place(addColor, RightX, y + 2, 116, 30);
            addColor.Enabled = colorKeys.Count < MaxColors;
            y += 40;
            return Math.Max(leftBottom, y);
        }

        int ArrangePen()
        {
            int y = 4;
            Place(capsPen, LeftX, y, ColW, 16); y += 22;
            for (int i = 0; i < 4; i++) SliderRow(penLabels[i], penSliders[i], penValues[i], ref y);
            y += 4;
            Row(arrowLabel, arrowHead, ref y, 32);
            Row(indicatorLabel, indicator, ref y, 32);
            Row(toolbarLabel, toolbarMode, ref y, 32);
            y += 2;
            Place(smartShapes, LeftX, y, ColW, 26); y += 32;
            int leftBottom = y;

            y = 4;
            Place(capsInk, RightX, y, ColW, 16); y += 22;
            Place(clearOnExit, RightX, y, ColW, 26); y += 32;
            Place(fadeHold, RightX, y, 196, 26);
            Place(fadeHoldSec, RightX + 198, y, 84, 26);
            Place(fadeHoldVal, RightX + 288, y + 3, 68, 20);
            y += 32;
            Place(fadeToggle, RightX, y, 196, 26);
            Place(fadeToggleSec, RightX + 198, y, 84, 26);
            Place(fadeToggleVal, RightX + 288, y + 3, 68, 20);
            y += 44;
            Place(capsDrawKeys, RightX, y, ColW, 16); y += 22;
            for (int i = 0; i < drawKeyBoxes.Count; i++)
            {
                int cx = RightX + (i % 2) * 180, cy = y + (i / 2) * 36;
                Place(drawKeyBoxes[i], cx, cy, 46, 30);
                Place(drawKeyLabels[i], cx + 54, cy + 6, 120, 20);
            }
            y += ((drawKeyBoxes.Count + 1) / 2) * 36 + 2;
            Place(drawKeysHint, RightX, y, ColW, 38); y += 44;
            return Math.Max(leftBottom, y);
        }

        int ArrangeCursor()
        {
            int y = 6;
            Place(cursorOn, LeftX, y, ColW, 26); y += 38;
            Row(cHotLabel, keyField["Highlight"], ref y, 30);
            Row(cStyleLabel, cStyle, ref y, 32);
            SliderRow(cSizeLabel, cSize, cSizeVal, ref y);
            Row(cColorLabel, cColor, ref y, 30);
            SliderRow(cOpLabel, cOpacity, cOpVal, ref y);
            Row(cShowLabel, cShow, ref y, 32);
            y += 2;
            Place(cursorRipple, LeftX, y, ColW, 26); y += 34;
            Place(cHelp, RightX, 8, ColW, 190);
            return y;
        }

        int ArrangeTimer()
        {
            int y = 6;
            Row(tHotLabel, keyField["Timer"], ref y, 30);
            SliderRow(tLenLabel, tMinutes, tLenVal, ref y);
            Row(tMsgLabel, tMessage, ref y, 30);
            Row(tStyleLabel, tStyle, ref y, 32);
            Row(tSizeLabel, tSize, ref y, 32);
            SliderRow(tOpLabel, tOpacity, tOpVal, ref y);
            y += 2;
            Place(tAuto, LeftX, y, ColW, 26); y += 32;
            Place(tSoundLabel, LeftX, y + 6, 140, 20);
            Place(tSound, LeftX + 146, y, ColW - 146 - 66, 32);
            Place(tPlay, LeftX + ColW - 60, y, 60, 32);
            y += 46;
            Place(tStart, LeftX, y, 180, 40); y += 48;

            int ry = 6;
            string bgMode = Settings.TimerBgModes[tBgMode.SelectedIndex];
            bool grad = bgMode == "gradient", solid = bgMode == "solid", pic = bgMode == "image";
            Place(tCapsImage, RightX, ry, ColW, 16); ry += 22;
            Place(tBgMode, RightX, ry, ColW, 32); ry += 40;
            Place(tPreview, RightX, ry, ColW, 112); ry += 122;
            tImage.Visible = pic;
            if (pic) { Place(tImage, RightX, ry, ColW, 96); ry += 106; }
            tBgLabel.Visible = tBg.Visible = solid;
            if (solid)
            {
                Place(tBgLabel, RightX, ry + 5, 100, 20);
                Place(tBg, RightX + 110, ry, 150, 30); ry += 38;
            }
            tGradALabel.Visible = tGradA.Visible = tGradBLabel.Visible = tGradB.Visible = grad;
            if (grad)
            {
                Place(tGradALabel, RightX, ry + 5, 100, 20);
                Place(tGradA, RightX + 110, ry, 150, 30); ry += 38;
                Place(tGradBLabel, RightX, ry + 5, 100, 20);
                Place(tGradB, RightX + 110, ry, 150, 30); ry += 38;
            }
            Place(tTextLabel, RightX, ry + 5, 100, 20);
            Place(tText, RightX + 110, ry, 150, 30); ry += 46;
            Place(tHelp, RightX, ry, ColW, 140); ry += 144;
            return Math.Max(y, ry);
        }

        int ArrangeGeneral()
        {
            int y = 6;
            Place(gCapsStart, LeftX, y, ColW, 16); y += 22;
            Place(gStartup, LeftX, y, ColW, 26); y += 30;
            Place(gStartupNote, LeftX, y, ColW, 38); y += 50;
            Place(gCapsHelp, LeftX, y, ColW, 16); y += 22;
            Place(gWelcome, LeftX, y, 170, 34);
            Place(gShortcuts, LeftX + 178, y, 170, 34); y += 52;
            Place(gCapsFiles, LeftX, y, ColW, 16); y += 22;
            Place(gFolder, LeftX, y, 170, 34);
            Place(gReset, LeftX + 178, y, 170, 34); y += 52;
            Place(gQuit, LeftX, y, 170, 34); y += 42;

            Place(gCapsAbout, RightX, 6, ColW, 16);
            Place(gAbout, RightX, 28, ColW, 250);
            return Math.Max(y, 290);
        }

        // Positions everything. Runs again when the tab, the warning or the color list changes.
        void Arrange()
        {
            Place(tabs, LeftX, 12, ContentW - 2 * LeftX, 36);
            int top = 62;
            if (banner.Text.Length > 0)
            {
                int bw = S(ContentW - 2 * LeftX);
                Size need = TextRenderer.MeasureText(banner.Text, banner.Font, new Size(bw, 1000), TextFormatFlags.WordBreak);
                banner.SetBounds(S(LeftX), S(top), bw, need.Height + S(4));
                banner.Visible = true;
                top += (int)Math.Ceiling((need.Height + S(4)) / dpi) + 12;
            }
            else banner.Visible = false;

            int[] heights = { ArrangeInk(), ArrangePen(), ArrangeCursor(), ArrangeTimer(), ArrangeGeneral() };
            int sel = tabs.SelectedIndex;
            int h = Math.Max(heights[sel], 300);
            Panel[] pages = { pInk, pPen, pCursor, pTimer, pGeneral };
            for (int i = 0; i < pages.Length; i++)
            {
                pages[i].Visible = i == sel;
                pages[i].SetBounds(0, S(top), S(ContentW), S(h));
            }
            int bottom = top + h + 8;
            Place(shortcuts, LeftX, bottom, 110, 34);
            Place(status, LeftX + 124, bottom + 8, ContentW - LeftX * 2 - 124, 20);
            SizeTo(S(ContentW), S(bottom + 34 + 18));
        }

        // Every change is applied and saved straight away.
        void Apply()
        {
            if (loading) return;
            Dictionary<string, uint> drawKeys = new Dictionary<string, uint>();
            Dictionary<uint, string> usedKeys = new Dictionary<uint, string>();
            for (int i = 0; i < drawKeyBoxes.Count; i++)
            {
                string k = drawKeyBoxes[i].Text.Trim().ToUpperInvariant();
                uint vk = k.Length == 1 ? HotKey.KeyToVk(k) : 0;
                if (vk == 0 || vk > 'Z') { ShowStatus("Not saved yet: " + DrawKeyLabels[i] + " needs one letter or digit as its key."); return; }
                if (usedKeys.ContainsKey(vk)) { ShowStatus("Not saved yet: the key " + k + " is set for both " + usedKeys[vk] + " and " + DrawKeyLabels[i] + "."); return; }
                usedKeys[vk] = DrawKeyLabels[i];
                drawKeys[Settings.DrawKeyNames[i]] = vk;
            }
            Dictionary<uint, Color> colors = new Dictionary<uint, Color>();
            Dictionary<uint, HotKey> colorHotMap = new Dictionary<uint, HotKey>();
            for (int i = 0; i < colorKeys.Count; i++)
            {
                string k = colorKeys[i].Text.Trim().ToUpperInvariant();
                uint vk = k.Length == 1 ? HotKey.KeyToVk(k) : 0;
                if (vk == 0 || vk > 'Z') { ShowStatus("Not saved yet: each color needs one letter or digit as its key."); return; }
                if (usedKeys.ContainsKey(vk)) { ShowStatus("Not saved yet: the key " + k + " is already used for " + usedKeys[vk] + ". Pick another key for that color, or change it under Keys while drawing."); return; }
                if (colors.ContainsKey(vk)) { ShowStatus("Not saved yet: two colors use the key " + k + "."); return; }
                colors[vk] = colorHex[i].Value;
                colorHotMap[vk] = HotKey.Parse(colorHot[i].Value);
            }
            Dictionary<string, string> seen = new Dictionary<string, string>();
            for (int i = 0; i < Settings.KeyNames.Length; i++)
            {
                string v = keyField[Settings.KeyNames[i]].Value;
                if (v == "None") continue;
                if (seen.ContainsKey(v)) { ShowStatus("Not saved yet: " + v + " is set for both " + seen[v] + " and " + Friendly[i] + "."); return; }
                seen[v] = Friendly[i];
            }

            for (int i = 0; i < colorHot.Count; i++)
            {
                string v = colorHot[i].Value;
                if (v == "None") continue;
                string what = "color " + colorKeys[i].Text.Trim().ToUpperInvariant();
                if (seen.ContainsKey(v)) { ShowStatus("Not saved yet: " + v + " is set for both " + seen[v] + " and " + what + "."); return; }
                seen[v] = what;
            }
            // Everything checked: from here on the shared settings are edited in place.
            cfg.ActivationMode = ModeValues[mode.SelectedIndex];
            for (int i = 0; i < Settings.KeyNames.Length; i++) cfg.Keys[Settings.KeyNames[i]] = HotKey.Parse(keyField[Settings.KeyNames[i]].Value);
            cfg.ColorKeys = colors;
            cfg.ColorHot = colorHotMap;
            cfg.DrawKeyMap = drawKeys;
            cfg.DefaultColor = colorHex[Math.Max(0, Math.Min(colorHex.Count - 1, startIndex))].Value;
            cfg.ToolbarMode = ToolbarValues[toolbarMode.SelectedIndex];
            cfg.PenWidth = penSliders[0].Value;
            cfg.HighlighterWidth = penSliders[1].Value;
            cfg.HighlighterOpacity = penSliders[2].Value;
            cfg.FontSize = penSliders[3].Value;
            cfg.ArrowHeadAtStart = arrowHead.SelectedIndex == 1;
            cfg.SmartShapes = smartShapes.Checked;
            cfg.Indicator = IndicatorValues[indicator.SelectedIndex];
            cfg.ClearOnExit = clearOnExit.Checked;
            cfg.FadeAfterHoldSeconds = fadeHold.Checked ? fadeHoldSec.Value : 0;
            cfg.FadeInToggleSeconds = fadeToggle.Checked ? fadeToggleSec.Value : 0;
            cfg.CursorOn = cursorOn.Checked;
            cfg.CursorStyle = StyleValues[cStyle.SelectedIndex];
            cfg.CursorSize = cSize.Value;
            cfg.CursorColor = cColor.Value;
            cfg.CursorOpacity = cOpacity.Value;
            cfg.CursorShow = ShowValues[cShow.SelectedIndex];
            cfg.CursorRipple = cursorRipple.Checked;
            cfg.TimerMinutes = tMinutes.Value;
            cfg.TimerMessage = tMessage.Text.Trim();
            cfg.TimerStyle = TimerStyles[tStyle.SelectedIndex];
            cfg.TimerOpacity = tOpacity.Value;
            cfg.TimerSound = SoundValues[tSound.SelectedIndex];
            cfg.TimerSize = TimerSizes[tSize.SelectedIndex];
            cfg.TimerBg = tBg.Value;
            cfg.TimerGradA = tGradA.Value;
            cfg.TimerGradB = tGradB.Value;
            cfg.TimerBgMode = Settings.TimerBgModes[tBgMode.SelectedIndex];
            cfg.TimerText = tText.Value;
            cfg.TimerAutoStart = tAuto.Checked;
            try { cfg.Save(); }
            catch (Exception ex) { ShowStatus("Could not save the settings file: " + ex.Message); return; }
            overlay.ApplySettings(cfg);
            tPreview.Invalidate();
            Program.RefreshTimer();
            ShowStatus(null);
        }

        // error == null: show hotkey conflicts (if any), otherwise the all-clear line.
        void ShowStatus(string error)
        {
            for (int i = 0; i < Settings.KeyNames.Length; i++)
            {
                HotkeyField f = keyField[Settings.KeyNames[i]];
                f.Conflict = overlay.Failed.Contains(Settings.KeyNames[i]);
                f.Invalidate();
            }
            for (int i = 0; i < colorHot.Count; i++)
            {
                string k = colorKeys[i].Text.Trim().ToUpperInvariant();
                colorHot[i].Conflict = k.Length == 1 && overlay.Failed.Contains("Color:" + (uint)k[0]);
                colorHot[i].Invalidate();
            }
            string conflict = error == null ? Program.ConflictText(overlay) : null;
            string top = error != null ? error : conflict;
            bool changed = (top ?? "") != banner.Text;
            banner.Text = top ?? "";
            status.Text = top == null ? "Changes save automatically." : "";
            if (changed || !Visible) Arrange();
        }

        protected override void OnFormClosed(FormClosedEventArgs e) { overlay.RegisterGlobal(); base.OnFormClosed(e); }
    }

    static class Program
    {
        public const string Version = "1.0.0";
        static WelcomeForm welcomeForm;

        static string StartupLink { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "DemoInk.lnk"); } }

        public static bool StartupEnabled() { try { return File.Exists(StartupLink); } catch { return false; } }

        public static bool SetStartup(bool on)
        {
            try
            {
                if (!on) { if (File.Exists(StartupLink)) File.Delete(StartupLink); return true; }
                IShellLinkW link = (IShellLinkW)new ShellLinkObject();
                link.SetPath(Application.ExecutablePath);
                link.SetWorkingDirectory(AppDomain.CurrentDomain.BaseDirectory);
                link.SetDescription("DemoInk screen annotation");
                ((System.Runtime.InteropServices.ComTypes.IPersistFile)link).Save(StartupLink, false);
                Marshal.ReleaseComObject(link);
                return File.Exists(StartupLink);
            }
            catch (Exception ex) { Log.Write("Startup shortcut: " + ex.Message); return false; }
        }

        public static void ShowWelcome()
        {
            if (welcomeForm != null && !welcomeForm.IsDisposed) welcomeForm.Close();
            welcomeForm = new WelcomeForm(overlay.Cfg, overlay);
            welcomeForm.Show();
            Front(welcomeForm);
        }

        public static void ResetSettings()
        {
            try { if (File.Exists(Settings.FilePath)) File.Delete(Settings.FilePath); } catch (Exception ex) { Log.Write("Reset: " + ex.Message); }
            Settings fresh = Settings.Load();
            fresh.FirstRunDone = true;
            overlay.Cfg.CopyFrom(fresh);   // keep the shared object so the timer and open windows stay in step
            overlay.ResetWorkingState();
            try { overlay.Cfg.Save(); } catch { }
            overlay.ApplySettings(overlay.Cfg);
            if (settingsForm != null && !settingsForm.IsDisposed) settingsForm.Close();
            ShowSettings();
        }
        static TimerForm timerForm;

        public static void ToggleTimer()
        {
            if (TimerOpen) { CloseTimer(); return; }
            timerForm = new TimerForm(overlay.Cfg);
            timerForm.FormClosed += delegate { timerForm = null; overlay.UpdateIdleEsc(); };
            timerForm.Show();
            overlay.UpdateIdleEsc();   // Esc now closes the timer
        }

        public static bool TimerOpen { get { return timerForm != null && !timerForm.IsDisposed; } }

        // The timer's look was changed in Settings: repaint an open timer so it follows.
        public static void RefreshTimer() { if (TimerOpen) timerForm.Invalidate(); }

        public static void CloseTimer()
        {
            if (TimerOpen) timerForm.Close();
            timerForm = null;
        }

        // The cursor highlight was switched by its hotkey: keep an open Settings window in step.
        public static void SettingsChangedOutside()
        {
            if (settingsForm != null && !settingsForm.IsDisposed) settingsForm.SyncCursorToggle(overlay.Cfg.CursorOn);
        }
        static NotifyIcon tray;
        public static Icon AppIcon;
        static Overlay overlay;
        static HelpForm helpForm;
        static SettingsForm settingsForm;

        static void Front(Form f)
        {
            if (f.WindowState == FormWindowState.Minimized) f.WindowState = FormWindowState.Normal;
            f.TopMost = true; f.TopMost = false;   // lift above whatever is in front
            f.Activate();
        }

        public static void ShowHelp()
        {
            if (helpForm != null && !helpForm.IsDisposed) helpForm.Close();
            helpForm = new HelpForm(overlay.Cfg);
            helpForm.Show();
            Front(helpForm);
        }

        public static void ShowSettings()
        {
            if (settingsForm == null || settingsForm.IsDisposed) { settingsForm = new SettingsForm(overlay); settingsForm.Show(); }
            Front(settingsForm);
        }

        public static string ConflictText(Overlay o)
        {
            if (o.Failed.Count == 0) return null;
            List<string> parts = new List<string>();
            for (int i = 0; i < o.Failed.Count; i++)
            {
                if (o.Failed[i].StartsWith("Color:"))
                {
                    uint vk = uint.Parse(o.Failed[i].Substring(6));
                    parts.Add("Color " + (char)vk + " (" + o.Cfg.ColorHotLabel(vk) + ")");
                }
                else parts.Add(o.Failed[i] + " (" + K(o.Cfg, o.Failed[i]) + ")");
            }
            string text = "Not working yet: " + string.Join(", ", parts.ToArray()) + ". Another app already owns " + (parts.Count == 1 ? "that hotkey" : "those hotkeys") + ", so pressing it runs that app instead of DemoInk.";
            text += " Pick a different key (outlined in orange below).";
            return text;
        }

        public static string K(Settings s, string name)
        {
            HotKey h;
            return s.Keys.TryGetValue(name, out h) && h.Valid ? h.Label : "not set";
        }

        static Icon MakeIcon()
        {
            using (Bitmap bmp = new Bitmap(32, 32, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    using (GraphicsPath sq = Theme.Rounded(new RectangleF(1, 1, 30, 30), 8))
                    using (SolidBrush bg = new SolidBrush(Theme.Bg)) g.FillPath(bg, sq);
                    using (Pen p = new Pen(Theme.Accent, 4f))
                    {
                        p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                        g.DrawBezier(p, 7, 21, 12, 5, 19, 28, 25, 11);
                    }
                }
                return Icon.FromHandle(bmp.GetHicon());
            }
        }

        static void Balloon(string text)
        {
            try { tray.ShowBalloonTip(8000, "DemoInk", text, ToolTipIcon.Info); } catch { }
        }

        [STAThread]
        static void Main()
        {
            // Per-monitor DPI awareness so ink lines up on mixed-DPI and scaled displays.
            try { if (!Native.SetProcessDpiAwarenessContext(new IntPtr(-4))) Native.SetProcessDPIAware(); }
            catch { try { Native.SetProcessDPIAware(); } catch { } }

            bool first;
            Mutex mutex = new Mutex(true, "DemoInk.SingleInstance", out first);
            if (!first)
            {
                // Already running: ask that copy to open its settings window instead of starting twice.
                try { Native.AllowSetForegroundWindow(-1); } catch { }
                Native.PostMessage(new IntPtr(0xFFFF), Native.ShowSettingsMsg, IntPtr.Zero, IntPtr.Zero);
                return;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += delegate(object s, ThreadExceptionEventArgs e) { Log.Write("Error: " + e.Exception); };

            try
            {
                Settings cfg = Settings.Load();
                try { AppIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { AppIcon = null; }
                if (AppIcon == null) AppIcon = MakeIcon();
                tray = new NotifyIcon();
                tray.Icon = MakeIcon();
                tray.Text = "DemoInk";
                tray.Visible = true;

                overlay = new Overlay(cfg);

                ContextMenu menu = new ContextMenu();
                menu.MenuItems.Add("Settings", delegate { ShowSettings(); });
                menu.MenuItems.Add("Shortcuts", delegate { ShowHelp(); });
                menu.MenuItems.Add("-");
                menu.MenuItems.Add("Draw now", delegate { overlay.StartFromMenu(); });
                menu.MenuItems.Add("Clear ink", delegate { overlay.ClearInk(); });
                menu.MenuItems.Add("Break timer", delegate { ToggleTimer(); });
                menu.MenuItems.Add("-");
                menu.MenuItems.Add("Quit DemoInk", delegate { Application.Exit(); });
                tray.ContextMenu = menu;
                tray.DoubleClick += delegate { ShowSettings(); };

                // A taken hotkey means the tool silently does nothing, so never hide it in a balloon.
                if (overlay.Failed.Count > 0 || cfg.Problems.Count > 0) ShowSettings();
                if (!cfg.FirstRunDone)
                {
                    cfg.FirstRunDone = true;
                    try { cfg.Save(); } catch { }
                    ShowWelcome();
                }
                Application.Run();
            }
            catch (Exception ex)
            {
                Log.Write("Fatal: " + ex);
                MessageBox.Show("DemoInk could not start:\n\n" + ex.Message + "\n\nDetails are in DemoInk-log.txt.", "DemoInk");
            }
            finally
            {
                try { if (overlay != null) overlay.Shutdown(); } catch { }
                try { if (tray != null) { tray.Visible = false; tray.Dispose(); } } catch { }
                GC.KeepAlive(mutex);
            }
        }
    }
}
