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
    }
}

class MirrorRegression
{
    public static void Main() { Bridge.Regression(); }
}
