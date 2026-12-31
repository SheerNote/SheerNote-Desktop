using System;
using System.Runtime.InteropServices;
using System.Windows;

namespace SheerNote;

static class Native
{
    public const int WM_NCHITTEST = 0x0084;
    public const int WM_HOTKEY = 0x0312;
    public const int WM_MOUSEACTIVATE = 0x0021;
    public const int WM_ACTIVATE = 0x0006;

    public const int HTCLIENT = 1;
    public const int HTCAPTION = 2;
    public const int HTLEFT = 10, HTRIGHT = 11, HTTOP = 12, HTTOPLEFT = 13,
                     HTTOPRIGHT = 14, HTBOTTOM = 15, HTBOTTOMLEFT = 16, HTBOTTOMRIGHT = 17;

    public static readonly IntPtr HWND_BOTTOM = new(1);
    public static readonly IntPtr HWND_TOPMOST = new(-1);
    public static readonly IntPtr HWND_NOTOPMOST = new(-2);

    public const uint SWP_NOSIZE = 0x0001, SWP_NOMOVE = 0x0002, SWP_NOACTIVATE = 0x0010,
                      SWP_NOZORDER = 0x0004, SWP_SHOWWINDOW = 0x0040;

    public const int GWL_EXSTYLE = -20;
    public const int WS_EX_NOACTIVATE = 0x08000000;
    public const int WS_EX_TOOLWINDOW = 0x00000080;

    public const uint MOD_ALT = 0x0001, MOD_CONTROL = 0x0002, MOD_SHIFT = 0x0004, MOD_WIN = 0x0008;
    public const uint MOD_NOREPEAT = 0x4000;

    [StructLayout(LayoutKind.Sequential)]
    public struct POINT { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")]
    public static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

    [DllImport("user32.dll")]
    public static extern bool GetCursorPos(out POINT p);

    [DllImport("user32.dll")]
    public static extern bool GetWindowRect(IntPtr hWnd, out RECT r);

    [DllImport("user32.dll")]
    static extern bool RedrawWindow(IntPtr hWnd, ref RECT rc, IntPtr rgn, uint flags);

    /// <summary>
    /// 3.6.8：把屏幕上某块矩形强制重画一遍（含它下面盖着的所有窗口）。
    ///
    /// 透明的分层窗口缩小时，让出来的那一圈桌面没人重画 —— 上一帧画在窗口边上的
    /// 边光/圆角就留在了屏幕上；连着缩十几帧，四角就攒出一圈圈"虚线"（用户截图里
    /// 卡片外面那两圈框）。这里在每帧 SetWindowPos 之后把旧矩形那块补画一次。
    /// </summary>
    public static void RepaintArea(RECT r)
    {
        if (r.Right - r.Left <= 0 || r.Bottom - r.Top <= 0) return;
        const uint RDW_INVALIDATE = 0x0001, RDW_ERASE = 0x0004, RDW_FRAME = 0x0400, RDW_ALLCHILDREN = 0x0080;
        try
        {
            RedrawWindow(IntPtr.Zero, ref r, IntPtr.Zero,
                RDW_INVALIDATE | RDW_ERASE | RDW_FRAME | RDW_ALLCHILDREN);
        }
        catch { }
    }

    [DllImport("user32.dll")]
    public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint mods, uint vk);

    [DllImport("user32.dll")]
    public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    [DllImport("user32.dll")]
    public static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    public static extern IntPtr GetWindow(IntPtr hWnd, uint cmd);

    [DllImport("user32.dll")]
    public static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    public static extern bool ShowWindow(IntPtr hWnd, int cmd);

    [DllImport("user32.dll")]
    public static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int index, IntPtr value);

    [DllImport("user32.dll")]
    public static extern bool ReleaseCapture();

    [DllImport("user32.dll")]
    public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    public static extern uint GetDpiForWindow(IntPtr hWnd);

    // 4.2.3：显式走 W 版接口 + Unicode 封送。默认封送是 ANSI，
    // 消息名一旦带非 ASCII 就会被按当前代码页截断/替换，注册到的消息号两边对不上。
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "RegisterWindowMessageW")]
    static extern uint RegisterWindowMessage(string name);

    [DllImport("user32.dll")]
    public static extern bool PostMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    public static readonly IntPtr HWND_BROADCAST = new(0xFFFF);

    public static readonly uint WM_SHOW_SHEERNOTE = RegisterWindowMessage("SheerNoteShowWindow_v12");

    public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")]
    public static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);

    [DllImport("user32.dll")]
    public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern int GetWindowTextW(IntPtr hWnd, System.Text.StringBuilder sb, int max);

    /// 广播消息在本机不可靠（隐藏窗口收不到），改为先按标题找到已有窗口，直接投递。
    public static bool RevealExisting()
    {
        var found = IntPtr.Zero;
        var self = (uint)Environment.ProcessId;

        EnumWindows((h, _) =>
        {
            uint pid;
            GetWindowThreadProcessId(h, out pid);
            if (pid == self) return true;

            var sb = new System.Text.StringBuilder(64);
            GetWindowTextW(h, sb, sb.Capacity);
            var title = sb.ToString();
            if (title.StartsWith("清笺", StringComparison.Ordinal) || title.StartsWith("SheerNote", StringComparison.Ordinal))
            {
                found = h;
                return false;
            }
            return true;
        }, IntPtr.Zero);

        if (found != IntPtr.Zero)
        {
            PostMessage(found, (int)WM_SHOW_SHEERNOTE, IntPtr.Zero, IntPtr.Zero);
            return true;
        }

        PostMessage(HWND_BROADCAST, (int)WM_SHOW_SHEERNOTE, IntPtr.Zero, IntPtr.Zero);
        return false;
    }

    public static void SendToBottom(Window w)
    {
        var h = new System.Windows.Interop.WindowInteropHelper(w).Handle;
        if (h != IntPtr.Zero)
            SetWindowPos(h, HWND_BOTTOM, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
    }

    public static void AddExStyle(Window w, int style, bool on)
    {
        var h = new System.Windows.Interop.WindowInteropHelper(w).Handle;
        if (h == IntPtr.Zero) return;
        var cur = GetWindowLongPtr(h, GWL_EXSTYLE).ToInt64();
        long mask=unchecked((uint)style);
        var val = on ? (cur | mask) : (cur & ~mask);
        SetWindowLongPtr(h, GWL_EXSTYLE, new IntPtr(val));
    }
}
