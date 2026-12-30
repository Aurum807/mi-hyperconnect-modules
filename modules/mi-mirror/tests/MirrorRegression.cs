using System;

partial class Bridge
{
    private static byte[] TestCommand(ulong session, uint screen, uint op)
    {
        byte[] payload = Join(Num(1, session), Num(2, screen), Num(3, op));
        return Join(new byte[] { 12 }, BitConverter.GetBytes(payload.Length), payload);
    }

    private static bool TestClose(byte[] frame)
    {
        return IsScreenClose(new Fields(Join(Num(1, 12), Blob(2, frame))));
    }

    public static void Regression()
    {
        Check(ParsePin('1', false), "enable pinned nav");
        Check(!ParsePin('0', true), "disable pinned nav");
        Check(ParsePin(-1, true) && !ParsePin('x', false), "invalid state keeps previous preference");
        logDir = AppDomain.CurrentDomain.BaseDirectory;
        string name = @"\\.\pipe\mi-mirror-test-" + Guid.NewGuid().ToString("N");
        int calls = 0;
        Check(!ReserveScreenPipe(name, delegate { return true; }, 0), "active client blocked");
        Check(ReserveScreenPipe(name, delegate { return ++calls < 3; }, 1500), "previous client exits");
        IntPtr original = pipeHandle;
        try
        {
            Check(!ReserveScreenPipe(name, delegate { return false; }, 0), "real pipe conflict");
        }
        finally { CloseHandle(original); }
        Check(ReserveScreenPipe(name, delegate { return false; }, 0), "pipe released");
        CloseHandle(pipeHandle);
        pipeHandle = IntPtr.Zero;
        var map = ParseMouseMap("3,2,1,0");
        Check(map[0] == -1 && map[1] == 2 && map[2] == 1 && map[3] == 0, "custom buttons");
        Check(ParseMouseMap("9,err,-2,4")[2] == 2, "invalid buttons");
        var none = System.Windows.Forms.MouseButtons.None;
        var right = System.Windows.Forms.MouseButtons.Right;
        Check(MouseNavigation(none, right, true) == 1, "right back");
        Check(MouseNavigation(none, System.Windows.Forms.MouseButtons.Middle, true) == 0, "middle home");
        Check(MouseNavigation(none, System.Windows.Forms.MouseButtons.XButton1, true) == 2, "side 1");
        Check(MouseNavigation(none, System.Windows.Forms.MouseButtons.XButton2, true) == 2, "side 2");
        Check(MouseNavigation(none, System.Windows.Forms.MouseButtons.Left, true) < 0, "left unchanged");
        Check(MouseNavigation(none, right, false) < 0, "outside");
        Check(MouseNavigation(right, right, true) < 0, "no hold or drag-in");
        Check(MouseNavigation(right, none, true) < 0, "no release");
        Console.WriteLine("PASS: mouse shortcuts");
        sid = 41;
        sc = 0;
        uint width = 1220, height = 2656;
        var update = new ScreenGeometry { SessionId = sid, ScreenId = sc,
            Width = width, Height = height, RealWidth = width, RealHeight = height };
        Check(ResizePayload(update, ref width, ref height) == null, "HOME replay");
        update.Width = update.RealWidth = 2656;
        update.Height = update.RealHeight = 1220;
        var resize = new Fields(ResizePayload(update, ref width, ref height));
        Check(resize.N(3) == 1 && resize.N(5) == 0 && resize.N(23) == 2656 &&
              resize.N(24) == 1220, "resize must not recreate");
        Check(ResizePayload(update, ref width, ref height) == null, "rotation duplicate");
        update.SessionId++;
        update.RealWidth = 800;
        Check(ResizePayload(update, ref width, ref height) == null, "stale update");
        Check(TestClose(TestCommand(41, 0, 0)), "close");
        Check(TestClose(TestCommand(41, 0, 5)), "destroy");
        Check(!TestClose(TestCommand(41, 0, 1)), "non-terminal");
        Check(!TestClose(TestCommand(42, 0, 0)), "other session");
        Check(!TestClose(TestCommand(41, 1, 0)), "other screen");
        Check(!TestClose(new byte[] { 12, 1, 0, 0, 0 }), "short frame");
        Console.WriteLine("PASS: pipe contention, retry, duplicate, resize, session and close checks");

        Check(Math.Abs(EaseOutCubic(0.0)) < 1e-9, "ease out 0");
        Check(Math.Abs(EaseOutCubic(1.0) - 1.0) < 1e-9, "ease out 1");
        Check(EaseOutCubic(0.5) > 0.5, "ease out midpoint accelerates early");
        Check(Math.Abs(EaseInCubic(0.0)) < 1e-9 && Math.Abs(EaseInCubic(1.0) - 1.0) < 1e-9, "ease in bounds");

        var work = new System.Drawing.Rectangle(0, 0, 1920, 1030);
        System.Drawing.Rectangle targetRect, curRect, startRect;
        var portrait = new System.Drawing.Rectangle(100, 40, 450, 800);
        ComputeNavBarLayout(portrait, work, 1.25, 1.0, out targetRect, out curRect);
        Check(targetRect.Width < portrait.Width, "portrait floating bar narrower than owner");
        Check(Math.Abs((targetRect.Left + targetRect.Right) - (portrait.Left + portrait.Right)) <= 1, "portrait centered");
        Check(targetRect.Top > portrait.Bottom, "portrait floats outside below bottom");
        Check(curRect == targetRect, "revealed rect matches target");
        ComputeNavBarLayout(portrait, work, 1.25, 0.0, out targetRect, out startRect);
        Check(startRect.Y < targetRect.Y, "hidden rect starts above resting y and slides down");
        Check(InNavBridgeZone(new System.Drawing.Point(targetRect.Left + 10, portrait.Bottom + 3), portrait, targetRect, 1.25), "bridge covers gap");
        Check(!InNavBridgeZone(new System.Drawing.Point(targetRect.Left - 50, portrait.Bottom + 3), portrait, targetRect, 1.25), "bridge rejects far left");
        Check(!InNavBridgeZone(new System.Drawing.Point(targetRect.Left + 10, targetRect.Bottom + 20), portrait, targetRect, 1.25), "bridge rejects below bar");

        var landscape = new System.Drawing.Rectangle(100, 100, 1000, 460);
        ComputeNavBarLayout(landscape, work, 1.25, 1.0, out targetRect, out curRect);
        Check(targetRect.Width <= (int)Math.Round(312.0 * 1.25) + 1, "landscape width clamped");
        Check(Math.Abs((targetRect.Left + targetRect.Right) - (landscape.Left + landscape.Right)) <= 1, "landscape centered");
        Check(targetRect.Top > landscape.Bottom, "landscape floats outside below");

        var tightAboveTaskbar = new System.Drawing.Rectangle(100, 170, 450, 800);
        ComputeNavBarLayout(tightAboveTaskbar, work, 1.25, 1.0, out targetRect, out curRect);
        Check(targetRect.Top >= tightAboveTaskbar.Bottom && targetRect.Bottom <= work.Bottom, "tight window keeps bar outside below and above taskbar");

        var narrow = new System.Drawing.Rectangle(200, 100, 180, 320);
        ComputeNavBarLayout(narrow, work, 1.0, 1.0, out targetRect, out curRect);
        Check(targetRect.Left >= narrow.Left && targetRect.Right <= narrow.Right, "narrow fits horizontally");

        var pastTaskbar = new System.Drawing.Rectangle(100, 200, 450, 950);
        ComputeNavBarLayout(pastTaskbar, work, 1.25, 1.0, out targetRect, out curRect);
        Check(targetRect.Bottom <= work.Bottom, "clamped above taskbar");

        Check(InNavEdgeZone(new System.Drawing.Point(300, 45), portrait, 1.25), "top edge");
        Check(InNavEdgeZone(new System.Drawing.Point(300, 835), portrait, 1.25), "bottom edge");
        Check(InNavEdgeZone(new System.Drawing.Point(105, 500), portrait, 1.25), "left edge");
        Check(InNavEdgeZone(new System.Drawing.Point(545, 500), portrait, 1.25), "right edge");
        Check(!InNavEdgeZone(new System.Drawing.Point(135, 500), portrait, 1.25), "inner left excluded");
        Check(!InNavEdgeZone(new System.Drawing.Point(325, 500), portrait, 1.25), "center excluded");
        Check(!InNavEdgeZone(new System.Drawing.Point(50, 500), portrait, 1.25), "outside excluded");

        double dwell = 0.0, leave = 0.0;
        Check(!UpdateNavVisibilityState(false, false, false, false, false, false, true, true, true, false, 100.0, ref dwell, ref leave), "quick brush 100ms stays hidden");
        Check(!UpdateNavVisibilityState(false, false, false, false, false, false, true, true, true, false, 100.0, ref dwell, ref leave), "quick brush 200ms stays hidden");
        Check(!UpdateNavVisibilityState(false, false, false, false, false, false, true, true, false, false, 16.0, ref dwell, ref leave) && dwell == 0.0, "leaving edge resets dwell");
        Check(!UpdateNavVisibilityState(false, false, false, false, false, false, true, true, true, true, 500.0, ref dwell, ref leave) && dwell == 0.0, "button down at edge never triggers");
        Check(!UpdateNavVisibilityState(false, false, false, false, false, false, true, true, true, false, 160.0, ref dwell, ref leave), "edge hover 160ms still waiting");
        Check(UpdateNavVisibilityState(false, false, false, false, false, false, true, true, true, false, 160.0, ref dwell, ref leave), "edge hover 320ms opens");
        dwell = 0.0; leave = 0.0;
        Check(UpdateNavVisibilityState(false, false, false, false, false, true, true, true, false, false, 16.0, ref dwell, ref leave), "official titlebar opens immediately");
        Check(UpdateNavVisibilityState(true, true, false, true, false, false, true, true, false, false, 20.0, ref dwell, ref leave), "bridge keeps open");
        Check(UpdateNavVisibilityState(true, true, true, false, false, false, true, true, false, false, 20.0, ref dwell, ref leave), "hover bar keeps open");
        Check(UpdateNavVisibilityState(true, true, false, false, false, false, true, true, false, false, 20.0, ref dwell, ref leave), "brief leave holds");
        Check(!UpdateNavVisibilityState(true, true, false, false, false, false, true, true, false, false, 25.0, ref dwell, ref leave), "leaving past threshold closes");
        Console.WriteLine("PASS: floating navbar layout, easing, 4-edge and dwell checks");
    }
}

class MirrorRegression
{
    public static void Main() { Bridge.Regression(); }
}
