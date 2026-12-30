using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

partial class Bridge
{
    private static readonly ConcurrentQueue<int> navigation = new ConcurrentQueue<int>();

    // Order matches the host settings: right, middle, side 1, side 2.
    private static readonly int[] mouseMap = ParseMouseMap(Environment.GetEnvironmentVariable("MI_MIRROR_MOUSE"));
    private static int[] ParseMouseMap(string value)
    {
        int[] map = { 1, 0, 2, 2 };
        string[] parts = (value ?? "").Split(',');
        if (parts.Length == map.Length)
            for (int i = 0; i < map.Length; ++i)
            {
                int code;
                if (int.TryParse(parts[i], out code) && code >= 0 && code <= 3)
                    map[i] = code == 3 ? -1 : code;
            }
        return map;
    }

    // Generate one navigation action per press, never on release, drag-in or focus change.
    private static int MouseNavigation(MouseButtons before, MouseButtons now, bool inVideo)
    {
        if (!inVideo || before != MouseButtons.None) return -1;
        switch (now)
        {
            case MouseButtons.Middle: return mouseMap[1];
            case MouseButtons.Right: return mouseMap[0];
            case MouseButtons.XButton1: return mouseMap[2];
            case MouseButtons.XButton2: return mouseMap[3];
            default: return -1;
        }
    }

    internal static double EaseOutCubic(double t)
    {
        double c = Math.Max(0.0, Math.Min(1.0, t));
        double inv = 1.0 - c;
        return 1.0 - inv * inv * inv;
    }

    internal static double EaseInCubic(double t)
    {
        double c = Math.Max(0.0, Math.Min(1.0, t));
        return c * c * c;
    }

    internal static void ComputeNavBarLayout(
        Rectangle ownerRect,
        Rectangle workArea,
        double scale,
        double revealProgress,
        out Rectangle targetRect,
        out Rectangle currentRect)
    {
        double s = Math.Max(1.0, scale);
        int barH = (int)Math.Round(44.0 * s);
        int sideMargin = (int)Math.Round(10.0 * s);
        int minW = (int)Math.Round(200.0 * s);
        int maxW = (int)Math.Round(312.0 * s);

        int availW = Math.Max(96, ownerRect.Width - sideMargin * 2);
        int desiredW = (int)Math.Round(ownerRect.Width * 0.86);
        int barW = Math.Min(availW, Math.Max(Math.Min(minW, availW), Math.Min(maxW, desiredW)));
        barW = Math.Min(barW, Math.Max(96, workArea.Width - 8));

        int x = ownerRect.Left + (ownerRect.Width - barW) / 2;
        int minX = workArea.Left + 4;
        int maxX = Math.Max(minX, workArea.Right - barW - 4);
        if (x < minX) x = minX;
        if (x > maxX) x = maxX;

        int outerGap = (int)Math.Round(8.0 * s);
        int targetY = ownerRect.Bottom + outerGap;
        int maxWorkY = workArea.Bottom - barH - 2;
        bool outsideBelow = true;
        if (targetY > maxWorkY)
        {
            if (maxWorkY >= ownerRect.Bottom)
            {
                // Still outside below the mirror window, with tighter gap above taskbar.
                targetY = maxWorkY;
            }
            else
            {
                // Mirror window reaches/passes taskbar bottom: fallback inside bottom edge so bar stays usable.
                outsideBelow = false;
                int anchorBottom = Math.Min(ownerRect.Bottom, workArea.Bottom);
                targetY = Math.Max(workArea.Top + 4, anchorBottom - barH - (int)Math.Round(6.0 * s));
            }
        }
        targetRect = new Rectangle(x, targetY, barW, barH);

        int slideDist = (int)Math.Round(16.0 * s);
        double p = Math.Max(0.0, Math.Min(1.0, revealProgress));
        int offsetY = (int)Math.Round((1.0 - p) * slideDist);
        int curY = outsideBelow
            ? Math.Max(workArea.Top, targetY - offsetY)
            : Math.Min(workArea.Bottom - barH + (int)Math.Round(4.0 * s), targetY + offsetY);

        currentRect = new Rectangle(x, curY, barW, barH);
    }

    internal const double NavEdgeDwellDelayMs = 320.0;

    internal static bool InNavEdgeZone(Point p, Rectangle r, double scale)
    {
        double s = Math.Max(1.0, scale);
        int topBand = (int)Math.Round(40.0 * s);
        int bottomBand = (int)Math.Round(28.0 * s);
        int sideBand = (int)Math.Round(16.0 * s);
        return r.Contains(p) && (
            p.Y < r.Top + topBand
            || p.Y >= r.Bottom - bottomBand
            || p.X < r.Left + sideBand
            || p.X >= r.Right - sideBand);
    }

    internal static bool ParsePin(int value, bool previous)
    {
        return value == '1' || (value != '0' && previous);
    }

    internal static bool UpdateNavVisibilityState(
        bool currentlyVisible,
        bool currentlyOpening,
        bool overBar,
        bool inBridge,
        bool captured,
        bool titleVisible,
        bool canProbeTitle,
        bool transparentTitleSeen,
        bool inEdge,
        bool pointerButtonDown,
        double dtMs,
        ref double edgeDwellMs,
        ref double leaveMs)
    {
        bool directHold = overBar || inBridge || captured || titleVisible;
        if (directHold)
        {
            leaveMs = 0.0;
            if (!inEdge || pointerButtonDown) edgeDwellMs = 0.0;
            return true;
        }

        if (currentlyVisible && currentlyOpening)
        {
            if (inEdge)
            {
                leaveMs = 0.0;
                return true;
            }
            edgeDwellMs = 0.0;
            double thresholdMs = (transparentTitleSeen && canProbeTitle) ? 40.0 : 180.0;
            leaveMs += dtMs;
            return leaveMs < thresholdMs;
        }

        leaveMs = 0.0;
        if (inEdge && !pointerButtonDown)
        {
            edgeDwellMs += dtMs;
            if (edgeDwellMs >= NavEdgeDwellDelayMs) return true;
        }
        else
        {
            edgeDwellMs = 0.0;
        }
        return false;
    }

    internal static bool InNavBridgeZone(Point p, Rectangle ownerRect, Rectangle targetRect, double scale)
    {
        int pad = (int)Math.Round(8.0 * Math.Max(1.0, scale));
        int left = targetRect.Left - pad;
        int right = targetRect.Right + pad;
        int top = Math.Min(ownerRect.Bottom - 2, targetRect.Top);
        int bottom = targetRect.Bottom + 4;
        return p.X >= left && p.X <= right && p.Y >= top && p.Y <= bottom;
    }

    private static void FlushNavigation()
    {
        int code;
        while (navigation.TryDequeue(out code))
        {
            foreach (bool down in new[] { true, false })
            {
                var body = Join(
                    sc == 0 ? new byte[0] : Num(1, sc),
                    down ? Num(2, 1) : new byte[0],
                    code == 0 ? new byte[0] : Num(3, (ulong)code));
                byte[] frame = Join(new byte[] { 9 }, BitConverter.GetBytes(body.Length), body);
                Push(new { type = "official_input", session_id = sid, screen_id = sc, frame = frame });
            }
        }
    }

    private static void StartNavigation()
    {
        if (sc != 0) return;
        var t = new Thread(delegate ()
        {
            try
            {
                Application.EnableVisualStyles();
                using (var bar = new NavBar()) bar.Loop();
            }
            catch (Exception e)
            {
                Log("navigation " + e.GetType().Name);
            }
        });
        t.SetApartmentState(ApartmentState.STA);
        t.IsBackground = true;
        t.Name = "mi-mirror-navbar";
        t.Start();
    }

    private class NavBar : Form
    {
        private enum BackdropMode
        {
            SwcaAcrylic,
            OpaqueFallback
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BoundsNative { public int L, T, R, B; }

        [StructLayout(LayoutKind.Sequential)]
        private struct MonitorInfoNative
        {
            public uint cbSize;
            public BoundsNative rcMonitor;
            public BoundsNative rcWork;
            public uint dwFlags;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MARGINS { public int Left, Right, Top, Bottom; }

        [StructLayout(LayoutKind.Sequential)]
        private struct ACCENT_POLICY
        {
            public int State;
            public int Flags;
            public uint GradientColor;
            public int AnimationId;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct WINCOMPATTRDATA
        {
            public int Attribute;
            public IntPtr Data;
            public int SizeOfData;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BITMAPINFOHEADER
        {
            public uint biSize;
            public int biWidth;
            public int biHeight;
            public ushort biPlanes;
            public ushort biBitCount;
            public uint biCompression;
            public uint biSizeImage;
            public int biXPelsPerMeter;
            public int biYPelsPerMeter;
            public uint biClrUsed;
            public uint biClrImportant;
        }

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr h, out BoundsNative r);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr h);

        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr h);

        [DllImport("user32.dll")]
        private static extern uint GetDpiForWindow(IntPtr h);

        [DllImport("user32.dll")]
        private static extern IntPtr WindowFromPoint(Point pt);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);

        [DllImport("user32.dll")]
        private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(Callback cb, IntPtr param);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromRect(ref BoundsNative rc, uint flags);

        [DllImport("user32.dll")]
        private static extern bool GetMonitorInfoW(IntPtr monitor, ref MonitorInfoNative info);

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll")]
        private static extern bool SetLayeredWindowAttributes(IntPtr hWnd, uint crKey, byte bAlpha, uint dwFlags);

        [DllImport("user32.dll")]
        private static extern int SetWindowCompositionAttribute(IntPtr hWnd, ref WINCOMPATTRDATA data);

        [DllImport("dwmapi.dll")]
        private static extern int DwmExtendFrameIntoClientArea(IntPtr hWnd, ref MARGINS margins);

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hWnd, int attr, ref int attrValue, int attrSize);

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateCompatibleDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        private static extern IntPtr SelectObject(IntPtr hdc, IntPtr hgdiobj);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr hObject);

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFOHEADER pbmi, uint iUsage, out IntPtr ppvBits, IntPtr hSection, uint dwOffset);

        [DllImport("gdi32.dll")]
        private static extern bool BitBlt(IntPtr hdcDest, int nXDest, int nYDest, int nWidth, int nHeight, IntPtr hdcSrc, int nXSrc, int nYSrc, uint dwRop);

        private delegate bool Callback(IntPtr hwnd, IntPtr param);

        private class OwnerRef : IWin32Window { public IntPtr Handle { get; set; } }

        private const uint MONITOR_DEFAULTTONEAREST = 2;

        private const int WS_EX_NOACTIVATE = 0x08000000;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_LAYERED = 0x00080000;
        private const uint LWA_ALPHA = 0x00000002;

        private const uint SWP_NOZORDER = 0x0004;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint SWP_NOOWNERZORDER = 0x0200;

        private const int WM_ERASEBKGND = 0x0014;
        private const int WM_MOUSEACTIVATE = 0x0021;
        private const int MA_NOACTIVATE = 3;

        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        private const int DWMWCP_ROUND = 2;
        private const int DWMWA_BORDER_COLOR = 34;

        private const int WCA_ACCENT_POLICY = 19;
        private const int ACCENT_ENABLE_ACRYLICBLURBEHIND = 4;

        private const uint SRCCOPY = 0x00CC0020;

        private const double OpenDurationMs = 210.0;
        private const double CloseDurationMs = 165.0;
        private const double HoverDurationMs = 95.0;

        private int hover = -1;
        private int pressedIndex = -1;
        private IntPtr owner;
        private double edgeDwellMs;
        private double leaveMs;
        private bool transparentTitleSeen;
        private bool? lastTitle;
        private readonly string pinPath = Environment.GetEnvironmentVariable("MI_MIRROR_NAV_STATE");
        private bool pinned = Environment.GetEnvironmentVariable("MI_MIRROR_NAV_PINNED") == "1";
        private int nextPinPoll;
        private bool IsPinned()
        {
            int now = Environment.TickCount;
            if (!String.IsNullOrEmpty(pinPath) && (nextPinPoll == 0 || unchecked(now - nextPinPoll) >= 0))
            {
                nextPinPoll = unchecked(now + 400);
                try
                {
                    using (var stream = new System.IO.FileStream(pinPath, System.IO.FileMode.Open,
                        System.IO.FileAccess.Read, System.IO.FileShare.ReadWrite | System.IO.FileShare.Delete))
                    {
                        if (stream.Length == 1) pinned = ParsePin(stream.ReadByte(), pinned);
                    }
                }
                catch (System.IO.IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            return pinned;
        }
        private readonly int[] codes = { 2, 0, 1 };

        private readonly Stopwatch animClock = Stopwatch.StartNew();
        private long lastTickMs;
        private double revealRaw;
        private bool opening;
        private readonly double[] hoverAnim = new double[3];
        private Rectangle lastAppliedBounds;
        private byte lastAlpha = 255;
        private bool hasDwmCorners;
        private BackdropMode backdropMode = BackdropMode.OpaqueFallback;
        private double currentScale = 1.0;

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_ERASEBKGND)
            {
                m.Result = new IntPtr(1);
                return;
            }
            // WM_MOUSEACTIVATE -> MA_NOACTIVATE (keep focus on official mirror window)
            if (m.Msg == WM_MOUSEACTIVATE)
            {
                m.Result = new IntPtr(MA_NOACTIVATE);
                return;
            }
            base.WndProc(ref m);
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW | WS_EX_LAYERED;
                return cp;
            }
        }

        public NavBar()
        {
            Text = "妙享桌面导航";
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            DoubleBuffered = false;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Color.Black;
            Cursor = Cursors.Hand;
            lastTickMs = animClock.ElapsedMilliseconds;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ApplyAlpha(0);
            ApplyBackdrop();
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            // No-op: OnPaint blits a full 32-bit premultiplied ARGB DIB into the DWM glass surface.
        }

        private void ApplyAlpha(byte alpha)
        {
            if (!IsHandleCreated) return;
            if (alpha == lastAlpha) return;
            if (SetLayeredWindowAttributes(Handle, 0, alpha, LWA_ALPHA))
                lastAlpha = alpha;
        }

        private void ApplyBackdrop()
        {
            if (!IsHandleCreated) return;
            hasDwmCorners = false;
            backdropMode = BackdropMode.OpaqueFallback;

            try
            {
                var margins = new MARGINS { Left = -1, Right = -1, Top = -1, Bottom = -1 };
                DwmExtendFrameIntoClientArea(Handle, ref margins);

                int dark = 0;
                DwmSetWindowAttribute(Handle, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, 4);

                int corner = DWMWCP_ROUND;
                int hrCorner = DwmSetWindowAttribute(Handle, DWMWA_WINDOW_CORNER_PREFERENCE, ref corner, 4);
                hasDwmCorners = (hrCorner == 0);

                // Subtle Light Mode #CBD5E1 border in 0x00BBGGRR.
                int borderColor = 0x00E1D5CB;
                DwmSetWindowAttribute(Handle, DWMWA_BORDER_COLOR, ref borderColor, 4);
            }
            catch
            {
                // Ignore DWM corner/border failures on legacy systems.
            }

            // Use SetWindowCompositionAttribute(ACCENT_ENABLE_ACRYLICBLURBEHIND, Flags = 0)
            // because Win11 DWMWA_SYSTEMBACKDROP_TYPE falls back to flat opaque gray on
            // non-TopMost WS_EX_NOACTIVATE overlay windows.
            try
            {
                var accent = new ACCENT_POLICY
                {
                    State = ACCENT_ENABLE_ACRYLICBLURBEHIND,
                    Flags = 0,
                    GradientColor = 0x96FCFAF8u
                };
                int sz = Marshal.SizeOf(typeof(ACCENT_POLICY));
                IntPtr ptr = Marshal.AllocHGlobal(sz);
                try
                {
                    Marshal.StructureToPtr(accent, ptr, false);
                    var data = new WINCOMPATTRDATA
                    {
                        Attribute = WCA_ACCENT_POLICY,
                        Data = ptr,
                        SizeOfData = sz
                    };
                    if (SetWindowCompositionAttribute(Handle, ref data) != 0)
                        backdropMode = BackdropMode.SwcaAcrylic;
                }
                finally
                {
                    Marshal.FreeHGlobal(ptr);
                }
            }
            catch
            {
                backdropMode = BackdropMode.OpaqueFallback;
            }

            if (hasDwmCorners)
            {
                if (Region != null)
                {
                    var old = Region;
                    Region = null;
                    old.Dispose();
                }
            }
            else
            {
                UpdateFallbackRegion(Width, Height, currentScale);
            }
        }

        private void UpdateFallbackRegion(int w, int h, double scale)
        {
            if (hasDwmCorners || w < 12 || h < 12) return;
            float r = (float)Math.Max(4.0, Math.Min(h / 2.0 - 1.0, 8.0 * Math.Max(1.0, scale)));
            using (var path = CreateRoundedRect(new RectangleF(0, 0, w, h), r))
            {
                var old = Region;
                Region = new Region(path);
                if (old != null) old.Dispose();
            }
        }

        private static GraphicsPath CreateRoundedRect(RectangleF rect, float radius)
        {
            var path = new GraphicsPath();
            float r = Math.Max(0.5f, Math.Min(radius, Math.Min(rect.Width, rect.Height) / 2f));
            float d = r * 2f;
            path.AddArc(rect.Left, rect.Top, d, d, 180f, 90f);
            path.AddArc(rect.Right - d, rect.Top, d, d, 270f, 90f);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0f, 90f);
            path.AddArc(rect.Left, rect.Bottom - d, d, d, 90f, 90f);
            path.CloseFigure();
            return path;
        }

        private bool Belongs(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero || child == null) return false;
            uint id;
            GetWindowThreadProcessId(hwnd, out id);
            return id == (uint)child.Id;
        }

        private IntPtr FindMainWindow()
        {
            long best = 0;
            IntPtr match = IntPtr.Zero;
            EnumWindows(delegate (IntPtr hw, IntPtr arg)
            {
                BoundsNative r;
                if (IsWindowVisible(hw) && Belongs(hw) && !IsIconic(hw) && GetWindowRect(hw, out r))
                {
                    long w = r.R - r.L;
                    long h = r.B - r.T;
                    long area = w * h;
                    if (area > best && w >= 155 && h > 140)
                    {
                        best = area;
                        match = hw;
                    }
                }
                return true;
            }, IntPtr.Zero);
            return match;
        }

        private static uint SafeGetDpi(IntPtr hwnd)
        {
            try
            {
                uint dpi = GetDpiForWindow(hwnd);
                return dpi >= 72 ? dpi : 96u;
            }
            catch
            {
                return 96u;
            }
        }

        private static Rectangle GetMonitorWorkAreaPhysical(BoundsNative rect)
        {
            IntPtr mon = MonitorFromRect(ref rect, MONITOR_DEFAULTTONEAREST);
            if (mon != IntPtr.Zero)
            {
                var info = new MonitorInfoNative { cbSize = (uint)Marshal.SizeOf(typeof(MonitorInfoNative)) };
                if (GetMonitorInfoW(mon, ref info))
                {
                    return Rectangle.FromLTRB(
                        info.rcWork.L, info.rcWork.T, info.rcWork.R, info.rcWork.B);
                }
            }
            var fallback = Rectangle.FromLTRB(rect.L, rect.T, rect.R, rect.B);
            return Screen.FromRectangle(fallback).WorkingArea;
        }

        public void Loop()
        {
            // Prefer PerMonitorAwareV2 (-4); fall back to PerMonitorAware (-3) on older Win10 builds.
            try
            {
                if (SetThreadDpiAwarenessContext(new IntPtr(-4)) == IntPtr.Zero)
                    SetThreadDpiAwarenessContext(new IntPtr(-3));
            }
            catch
            {
                // Ignore on legacy systems without SetThreadDpiAwarenessContext.
            }

            using (var timer = new System.Windows.Forms.Timer { Interval = 16 })
            {
                timer.Tick += delegate
                {
                    try { TickBar(); }
                    catch (Exception e)
                    {
                        Log("nav timer " + e.GetType().Name);
                        Application.ExitThread();
                    }
                };
                timer.Start();
                Application.Run();
            }
        }

        private void HideImmediate()
        {
            if (Visible) Hide();
            revealRaw = 0.0;
            opening = false;
            edgeDwellMs = 0.0;
            leaveMs = 0.0;
            hover = -1;
            pressedIndex = -1;
            hoverAnim[0] = 0.0;
            hoverAnim[1] = 0.0;
            hoverAnim[2] = 0.0;
            lastAppliedBounds = Rectangle.Empty;
            ApplyAlpha(0);
        }

        private MouseButtons lastButtons = Control.MouseButtons;

        private void TickBar()
        {
            long nowMs = animClock.ElapsedMilliseconds;
            double dtMs = Math.Max(1.0, Math.Min(64.0, nowMs - lastTickMs));
            lastTickMs = nowMs;

            var before = lastButtons;
            lastButtons = Control.MouseButtons;
            if (child == null || child.HasExited || hostClosed)
            {
                Application.ExitThread();
                return;
            }
            BoundsNative r;
            if (owner == IntPtr.Zero || !IsWindowVisible(owner) || IsIconic(owner) || !Belongs(owner))
            {
                owner = FindMainWindow();
                transparentTitleSeen = false;
                lastTitle = null;
                edgeDwellMs = 0.0;
            }
            if (owner == IntPtr.Zero || !GetWindowRect(owner, out r))
            {
                HideImmediate();
                return;
            }
            var rect = Rectangle.FromLTRB(r.L, r.T, r.R, r.B);
            var work = GetMonitorWorkAreaPhysical(r);
            if (rect.Width < 155 || rect.Height < 140 || !work.IntersectsWith(rect))
            {
                HideImmediate();
                return;
            }

            double scale = Math.Max(1.0, SafeGetDpi(owner) / 96.0);
            currentScale = scale;
            int titleH = (int)Math.Round(40.0 * scale);

            var pt = Cursor.Position;
            var hit = WindowFromPoint(pt);
            bool over = Visible && Handle == hit;
            bool front = Belongs(GetForegroundWindow());
            bool inside = Belongs(hit);
            // Exclude the title strip and the separate navigation overlay.
            int shortcut = MouseNavigation(before, lastButtons, front && inside && !over
                && rect.Contains(pt) && pt.Y >= rect.Top + titleH);
            if (shortcut >= 0)
            {
                navigation.Enqueue(shortcut);
                Log("mouse navigation " + shortcut);
            }

            // Dual-point hit-test probes follow the official top title bar visibility
            // cleanly on both portrait and landscape windows (even when cursor covers one point).
            int bodyProbeY = rect.Top + titleH + Math.Max(12, titleH / 2);
            Point probeLeft = new Point(rect.Left + rect.Width / 3, rect.Top + titleH / 2);
            Point probeRight = new Point(rect.Left + (rect.Width * 2) / 3, rect.Top + titleH / 2);
            bool canProbe = front
                && work.Contains(probeLeft)
                && work.Contains(probeRight)
                && Belongs(WindowFromPoint(new Point(probeLeft.X, bodyProbeY)));
            bool title = canProbe && (Belongs(WindowFromPoint(probeLeft)) || Belongs(WindowFromPoint(probeRight)));

            if (canProbe)
            {
                if (!title) transparentTitleSeen = true;
                if (lastTitle != title)
                {
                    lastTitle = title;
                    Log(title ? "title hit visible" : "title hit transparent");
                }
            }

            Rectangle restingTarget;
            Rectangle unusedCur;
            ComputeNavBarLayout(rect, work, scale, 1.0, out restingTarget, out unusedCur);

            bool edge = InNavEdgeZone(pt, rect, scale) && (inside || front);
            bool inBridge = Visible && InNavBridgeZone(pt, rect, restingTarget, scale);
            bool titleVisible = canProbe && transparentTitleSeen && title;
            bool pin = IsPinned();
            if (pin) { edgeDwellMs = 0; leaveMs = 0; }
            bool wantVisible = pin || UpdateNavVisibilityState(
                Visible, opening, over, inBridge, Capture, titleVisible,
                canProbe, transparentTitleSeen, edge, lastButtons != MouseButtons.None,
                dtMs, ref edgeDwellMs, ref leaveMs);

            if (wantVisible)
            {
                opening = true;
                revealRaw = Math.Min(1.0, revealRaw + dtMs / OpenDurationMs);
            }
            else if (Visible)
            {
                opening = false;
                revealRaw = Math.Max(0.0, revealRaw - dtMs / CloseDurationMs);
            }
            else
            {
                return;
            }

            if (!wantVisible && revealRaw <= 0.001)
            {
                HideImmediate();
                return;
            }

            double eased = opening ? EaseOutCubic(revealRaw) : (1.0 - EaseOutCubic(1.0 - revealRaw));
            Rectangle targetRect;
            Rectangle curRect;
            ComputeNavBarLayout(rect, work, scale, eased, out targetRect, out curRect);
            byte alpha = (byte)Math.Max(1, Math.Min(255, (int)Math.Round(eased * 255.0)));

            if (!Visible)
            {
                lastAppliedBounds = Rectangle.Empty;
                ApplyAlpha(1);
                Bounds = curRect;
                Show(new OwnerRef { Handle = owner });
                ApplyBackdrop();
                SetWindowPos(Handle, IntPtr.Zero, curRect.X, curRect.Y, curRect.Width, curRect.Height,
                    SWP_NOACTIVATE | SWP_NOZORDER | SWP_NOOWNERZORDER);
                lastAppliedBounds = curRect;
                ApplyAlpha(alpha);
                Invalidate();
                Update();
            }
            else
            {
                if (curRect != lastAppliedBounds)
                {
                    bool sizeChanged = curRect.Size != lastAppliedBounds.Size;
                    SetWindowPos(Handle, IntPtr.Zero, curRect.X, curRect.Y, curRect.Width, curRect.Height,
                        SWP_NOACTIVATE | SWP_NOZORDER | SWP_NOOWNERZORDER);
                    lastAppliedBounds = curRect;
                    if (sizeChanged)
                    {
                        if (!hasDwmCorners) UpdateFallbackRegion(curRect.Width, curRect.Height, scale);
                        Invalidate();
                    }
                }
                ApplyAlpha(alpha);
            }

            bool hoverChanged = false;
            double step = dtMs / HoverDurationMs;
            for (int i = 0; i < 3; i++)
            {
                double goal = (hover == i || pressedIndex == i) ? 1.0 : 0.0;
                double prev = hoverAnim[i];
                if (prev < goal) hoverAnim[i] = Math.Min(goal, prev + step);
                else if (prev > goal) hoverAnim[i] = Math.Max(goal, prev - step);
                if (Math.Abs(hoverAnim[i] - prev) > 0.001) hoverChanged = true;
            }
            if (hoverChanged) Invalidate();
        }

        private int IndexAt(Point pt)
        {
            return ClientRectangle.Contains(pt) ? Math.Min(2, (3 * pt.X) / Math.Max(1, Width)) : -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int next = IndexAt(e.Location);
            if (next != hover)
            {
                hover = next;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            if (hover != -1)
            {
                hover = -1;
                Invalidate();
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                pressedIndex = IndexAt(e.Location);
                Capture = true;
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            int i = IndexAt(e.Location);
            if (e.Button == MouseButtons.Left && i >= 0 && pressedIndex == i)
                navigation.Enqueue(codes[i]);
            pressedIndex = -1;
            Capture = false;
            Invalidate();
        }

        private void DrawContents(Graphics g, int w, int h)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.CompositingMode = CompositingMode.SourceOver;

            if (backdropMode == BackdropMode.SwcaAcrylic)
                g.Clear(Color.FromArgb(1, 255, 255, 255));
            else
                g.Clear(Color.FromArgb(245, 248, 250, 252));

            using (var specPen = new Pen(Color.FromArgb(145, 255, 255, 255), 1f))
            {
                g.DrawLine(specPen, 0f, 0.5f, w, 0.5f);
            }

            float s = Math.Max(0.8f, h / 40f);
            if (!hasDwmCorners && w > 8 && h > 8)
            {
                float outerR = (float)Math.Max(4.0, Math.Min(h / 2.0 - 1.0, 8.0 * s));
                using (var borderPath = CreateRoundedRect(new RectangleF(0.5f, 0.5f, w - 1f, h - 1f), outerR))
                using (var borderPen = new Pen(Color.FromArgb(180, 203, 213, 225), 1f))
                {
                    g.DrawPath(borderPen, borderPath);
                }
            }

            float slotW = w / 3f;
            float padX = 5.0f * s;
            float padY = 4.5f * s;
            float pillR = 7.0f * s;

            for (int i = 0; i < 3; i++)
            {
                float slotX = i * slotW;
                if (hoverAnim[i] > 0.01 || pressedIndex == i)
                {
                    int pillAlpha = pressedIndex == i ? 54 : (int)Math.Round(hoverAnim[i] * 28.0);
                    pillAlpha = Math.Max(0, Math.Min(255, pillAlpha));
                    var pillRect = new RectangleF(slotX + padX, padY, Math.Max(4f, slotW - 2f * padX), Math.Max(4f, h - 2f * padY));
                    using (var pillPath = CreateRoundedRect(pillRect, pillR))
                    using (var pillBrush = new SolidBrush(Color.FromArgb(pillAlpha, 15, 23, 42)))
                    {
                        g.FillPath(pillBrush, pillPath);
                    }
                }

                float cx = slotX + slotW / 2f;
                float cy = h / 2f;
                float k = (pressedIndex == i ? 0.92f : 1.0f) * s;

                using (var pen = new Pen(Color.FromArgb(245, 24, 28, 36), 1.6f * s))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    pen.LineJoin = LineJoin.Round;

                    if (i == 0)
                    {
                        for (int j = -1; j <= 1; j++)
                            g.DrawLine(pen, cx - 5.8f * k, cy + j * 4.2f * k, cx + 5.8f * k, cy + j * 4.2f * k);
                    }
                    else if (i == 1)
                    {
                        g.DrawEllipse(pen, cx - 6.0f * k, cy - 6.0f * k, 12.0f * k, 12.0f * k);
                    }
                    else
                    {
                        g.DrawLines(pen, new[]
                        {
                            new PointF(cx + 2.8f * k, cy - 5.6f * k),
                            new PointF(cx - 3.0f * k, cy),
                            new PointF(cx + 2.8f * k, cy + 5.6f * k)
                        });
                    }
                }
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            int w = ClientSize.Width;
            int h = ClientSize.Height;
            if (w <= 0 || h <= 0) return;

            var bmi = new BITMAPINFOHEADER
            {
                biSize = (uint)Marshal.SizeOf(typeof(BITMAPINFOHEADER)),
                biWidth = w,
                biHeight = -h, // top-down DIB
                biPlanes = 1,
                biBitCount = 32,
                biCompression = 0 // BI_RGB
            };

            IntPtr hdc = e.Graphics.GetHdc();
            IntPtr mem = IntPtr.Zero;
            IntPtr dib = IntPtr.Zero;
            IntPtr old = IntPtr.Zero;
            try
            {
                mem = CreateCompatibleDC(hdc);
                IntPtr bits;
                dib = CreateDIBSection(mem, ref bmi, 0, out bits, IntPtr.Zero, 0);
                if (mem == IntPtr.Zero || dib == IntPtr.Zero || bits == IntPtr.Zero)
                {
                    e.Graphics.ReleaseHdc(hdc);
                    hdc = IntPtr.Zero;
                    DrawContents(e.Graphics, w, h);
                    return;
                }
                old = SelectObject(mem, dib);
                using (var bmp = new Bitmap(w, h, w * 4, PixelFormat.Format32bppPArgb, bits))
                using (var g = Graphics.FromImage(bmp))
                {
                    DrawContents(g, w, h);
                }
                BitBlt(hdc, 0, 0, w, h, mem, 0, 0, SRCCOPY);
            }
            finally
            {
                if (old != IntPtr.Zero && mem != IntPtr.Zero) SelectObject(mem, old);
                if (dib != IntPtr.Zero) DeleteObject(dib);
                if (mem != IntPtr.Zero) DeleteDC(mem);
                if (hdc != IntPtr.Zero) e.Graphics.ReleaseHdc(hdc);
            }
        }
    }
}
