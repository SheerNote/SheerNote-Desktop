using System;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;

namespace SheerNote;

public static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        bool created;
        // 4.1.11：单实例按"数据目录"区分 —— 数据跟着 exe 走之后，两个不同文件夹里的副本
        // 各自有各自的数据，互不干扰；而同一份数据仍然只允许开一个。
        using var mutex = new System.Threading.Mutex(true, "Local\\SheerNote_" + Store.DirKey, out created);
        if (!created)
        {
            Native.RevealExisting();
            return;
        }

        AppDomain.CurrentDomain.UnhandledException += (s, e) =>
        {
            try
            {
                System.IO.File.AppendAllText(
                    System.IO.Path.Combine(System.IO.Path.GetTempPath(), "sheernote_crash.log"),
                    DateTime.Now.ToString("HH:mm:ss.fff ") + e.ExceptionObject + "\r\n");
            }
            catch { }
        };

        var host = new AppHost(args);
        host.Run();
    }
}

/// <summary>应用装配：两个窗口、托盘、全局快捷键、开机自启、零点刷新。</summary>
public sealed partial class AppHost
{
    public Store Store { get; } = new();
    public Palette CurrentPalette { get; private set; }
    public string HotkeyDescription { get; private set; } = "快捷键已被占用";

    readonly bool _startMemo;
    Application _app;
    PlannerWindow _planner;
    MemoWindow _memo;
    MarkWindow _mark;
    System.Windows.Forms.NotifyIcon _tray;
    DispatcherTimer _ticker;
    IntPtr _plannerHwnd;
    int _hotkeyRegistered;

    const int HotkeyId = 0x5A21;

    public AppHost(string[] args)
    {
        _startMemo = Array.Exists(args, a => a.Equals("--memo", StringComparison.OrdinalIgnoreCase));
        Palette.CardAlpha = Store.Data.cardAlpha;
        Palette.AccentName = Store.Data.accent ?? "";
        // 3.3.17：取色页的"上次那个颜色"。老配置里没有这个键（空），先给个默认蓝，
        // 这样第一次打开取色页三个滑块不是全零（全零就是纯黑），拖起来有手感。
        Palette.CustomHex = Palette.IsCustom(Store.Data.customHex ?? "") ? Store.Data.customHex : "#3f7bd6";
        Palette.AcrylicAlpha = Palette.SnapAcrylic(Store.Data.acrylicAlpha);
        // 4.1.2：动效档位跟着数据走（老配置没有这个字段 = 0，读成 0 会把动效全关掉，所以要夹一下）
        UI.Motion = Math.Clamp(Store.Data.motion, 0, 2);
        CurrentPalette = Palette.Make(Store.Data.dark);
    }

    public void Run()
    {
        _app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        _app.DispatcherUnhandledException += (s, e) =>
        {
            try
            {
                System.IO.File.AppendAllText(
                    System.IO.Path.Combine(System.IO.Path.GetTempPath(), "sheernote_crash.log"),
                    DateTime.Now.ToString("HH:mm:ss.fff ") + e.Exception + "\r\n");
            }
            catch { }
        };
        UI.TipColors(_app, CurrentPalette);
        _app.Resources.Add(typeof(System.Windows.Controls.ToolTip), UI.TipStyle());

        _planner = new PlannerWindow(this, Store, CurrentPalette);
        Wallpaper.Refresh();   // 窗口还没显示，这时候抓屏拿到的是干净的桌面
        Wallpaper.StartWatch(); // 之后换壁纸由它自己发现（每 2s 比一次签名）
        WireWorkspace();
        _planner.Show();
        if(Store.Blocked) MessageBox.Show(_planner, Store.Problem, "清笺 · 只读保护");

        AttachHotkey();
        BuildTray();
        StartTicker();

        if (_startMemo) OpenMemo(true);

        _app.Run();

        Cleanup();
    }

    void Cleanup()
    {
        try { if (_plannerHwnd != IntPtr.Zero && _hotkeyRegistered != 0) Native.UnregisterHotKey(_plannerHwnd, HotkeyId); } catch { }
        try { _tray?.Dispose(); } catch { }
        Store.Flush();
    }

    // ---------- 窗口 ----------

    public void OnPlannerReady(PlannerWindow w) { }

    public void OpenMemo(bool explicitEntry=false)
    {
        if (_memo == null)
        {
            _memo = new MemoWindow(this, Store, CurrentPalette);
            _memo.Show();
        }
        else
        {
            if (!_memo.IsVisible) _memo.Show();
            _memo.Activate();
            _memo.Topmost = Store.Data.memoMode == "top";
            if (Store.Data.memoMode == "bottom") Native.SendToBottom(_memo);
        }
        _memo.FocusInput(explicitEntry);
    }

    /// <summary>主窗口设置面板改动后，让随手记跟着刷新玻璃（3.3.3：随手记不再自带设置）。</summary>
    public void RefreshMemoSkin() { _memo?.RefreshSkin(); _mark?.RefreshGlass(); _library?.RefreshGlass(); }

    /// <summary>
    /// 3.6.0：任务管理面板。右键一条计划（随手记里也行）就把它叫出来，贴着鼠标出现，
    /// 像右键菜单那样每次落点都不一样；它自己不记"选了几条"，只跟着传进来的那张列表走。
    /// </summary>
    public void OpenMark(NoteList list)
    {
        var target = list ?? _planner?.PlanList;
        if (target == null) return;
        if (_mark == null) _mark = new MarkWindow(this, Store, CurrentPalette);
        CloseAuxForMark();

        // 顺序不能反 —— 先把位置定好再 Show()，否则第一帧会先出现在 Windows 默认位置、
        // 下一帧才跳到鼠标旁边，首次点出来的那下弹动就是这两帧。
        bool hidden = !_mark.IsVisible;
        _mark.PrepareShow(_planner);
        _mark.Bind(target, IsMemoList(target));
        if (hidden) _mark.Show();
        _mark.Activate();
    }

    /// <summary>
    /// 4.1.5：同一时刻只留一层浮面。
    /// 图一里「日历 + 资料库 + 计划管理」三块玻璃叠在一起，每层 68% 通透都在透出下面那层的字，
    /// 叠到第三层就是一片糊 —— 谁的字都读不出来。所以三个入口互相排斥：
    /// 开计划管理收资料库和设置；开资料库收计划管理和设置；开设置收资料库和计划管理。
    /// 只 Hide 不 Close：资料库的搜索词、回收站页签下次打开还在。
    /// </summary>
    internal void CloseAuxForMark()
    {
        if (_library != null && _library.IsVisible) _library.Hide();
        _planner?.CloseSettings();
    }
    /// <summary>
    /// 4.1.9：外面还开着别的玻璃吗（资料库 / 计划管理 / 设置面板）。
    /// 主窗底部那行「添加计划」在悬浮露头时要问这一句 —— 你在资料库里搜东西、
    /// 或者点完齿轮正要调设置，它都不该从底下弹出来抢注意力。
    /// </summary>
    internal bool AuxOpen =>
        (_library != null && _library.IsVisible) ||
        (_mark != null && _mark.IsVisible) ||
        (_planner != null && _planner.PanelOpen);
    internal void CloseAuxForLibrary()
    {
        if (_mark != null && _mark.IsVisible) _mark.Hide();
        _planner?.CloseSettings();
    }
    internal void CloseAuxForSettings()
    {
        if (_library != null && _library.IsVisible) _library.Hide();
        if (_mark != null && _mark.IsVisible) _mark.Hide();
    }

    bool IsMemoList(NoteList list) => list != null && _memo != null && ReferenceEquals(list, _memo.MemoList);

    /// <summary>
    /// 3.4.7：小窗标的那张列表所在窗口一收起来（主窗"收起到托盘" / 随手记关掉），
    /// 这块调色板就悬在空桌面上了 —— 连着一起收掉，和它原来"长在窗口里"时一个脾气。
    /// </summary>
    public void HideMarkFor(NoteList list)
    {
        if (_mark != null && _mark.IsVisible && _mark.BoundTo(list)) _mark.Hide();
    }

    /// <summary>
    /// 3.4.7：换深浅色 / 换色板会把两个窗口的列表整块重建，标记窗手里那张就是"死引用"了 ——
    /// 再点色块只是改了一张不在屏幕上的列表（表现为"点了没反应"）。这里按它原来绑的那一侧重挂。
    /// </summary>
    void RebindMark()
    {
        if (_mark == null || !_mark.IsVisible) return;
        var l = _mark.IsMemo ? _memo?.MemoList : _planner?.PlanList;
        if (l != null) _mark.Bind(l, _mark.IsMemo);
    }

    /// <summary>3.4：随手记改了名字 —— 两个窗口的标题/入口文案同步（随手记没开过就只改主窗口）。</summary>
    public void RefreshMemoName()
    {
        _memo?.ApplyName();
        _planner?.ApplyMemoName();
    }

    void ToggleMemo()
    {
        if (_memo != null && _memo.IsVisible) _memo.Hide();
        else OpenMemo(true);
    }

    public void ShowPlanner()
    {
        if (_planner == null) return;
        if (_planner.WindowState == WindowState.Minimized) _planner.WindowState = WindowState.Normal;
        if (!_planner.IsVisible) { Wallpaper.Refresh(); _planner.Show(); }
        _planner.Activate();
        _planner.Topmost = Store.Data.mainMode == "top";
        if (Store.Data.mainMode == "bottom") Native.SendToBottom(_planner);
    }

    public void SwitchTheme(bool dark)
    {
        // 3.3.15：深浅色这一行属于"液态玻璃"那套逻辑 —— 从亚克力板点它，
        // 等于退出亚克力、回到液态玻璃（明暗取点下去的那个方向）。
        CommitOpenEdits();
        if (Palette.Acrylic) { Store.Data.accent = ""; Palette.AccentName = ""; }
        Store.Data.dark = dark;
        CurrentPalette = Palette.Make(dark);
        UI.TipColors(_app, CurrentPalette);
        _planner?.RefreshTheme();
        _memo?.RefreshTheme();
        _mark?.RefreshTheme();
        _library?.UpdateTheme();
        RebindMark();
        SyncTray();
        Store.Touch();
    }

    /// <summary>
    /// 3.3.15：换成一块亚克力色板（white / black / red / green / blue / yellow / purple）。
    /// 材质的字色、选中圆、勾选圈全都要跟着换（暗板上白字、亮板上墨字），
    /// 所以这里走"重建界面"这条路，和切主题一致，而不是只重画玻璃。
    /// </summary>
    public void SwitchAccent(string key)
    {
        CommitOpenEdits();
        Store.Data.accent = key;
        Palette.AccentName = key;
        CurrentPalette = Palette.Make(Store.Data.dark);
        UI.TipColors(_app, CurrentPalette);
        _planner?.RefreshTheme();
        _memo?.RefreshTheme();
        _mark?.RefreshTheme();
        _library?.UpdateTheme();
        RebindMark();
        SyncTray();
        Store.Touch();
    }

    // ---------- 托盘 ----------

    void BuildTray()
    {
        _tray = new System.Windows.Forms.NotifyIcon
        {
            Text = "清笺 SheerNote",
            Visible = true,
        };
        try
        {
            var res = Application.GetResourceStream(new Uri("pack://application:,,,/app.ico"));
            if (res != null) _tray.Icon = new System.Drawing.Icon(res.Stream);
        }
        catch { }
        if (_tray.Icon == null) _tray.Icon = System.Drawing.SystemIcons.Application;

        SyncTray();

        _tray.MouseClick += (_, e) =>
        {
            if (e.Button == System.Windows.Forms.MouseButtons.Left) ShowPlanner();
        };
    }

    void SyncTray()
    {
        if (_tray == null) return;
        var menu = new System.Windows.Forms.ContextMenuStrip();

        menu.Items.Add("显示日历", null, (_, _) => ShowPlanner());
        menu.Items.Add("随手记", null, (_, _) => OpenMemo());
        menu.Items.Add("搜索和回收站",null,(_,_)=>OpenLibrary(0));
        menu.Items.Add("数据与备份",null,(_,_)=>OpenLibrary(2));
        menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());

        var theme = new System.Windows.Forms.ToolStripMenuItem("深色玻璃", null, (_, _) => SwitchTheme(!Store.Data.dark))
        {
            Checked = Store.Data.dark,
        };
        menu.Items.Add(theme);

        var alpha = new System.Windows.Forms.ToolStripMenuItem("通透度");
        foreach (var v in new[] { 0.0, 25.0, 50.0, 62.5, 75.0, 83.0, 100.0 })
        {
            double val = v;
            var item = new System.Windows.Forms.ToolStripMenuItem(((int)v) + "%", null, (_, _) =>
            {
                // 3.3.16：亚克力板走它自己的五档，玻璃仍是连续值 —— 两套材质各记各的。
                if (Palette.Acrylic)
                {
                    Store.Data.acrylicAlpha = Palette.SnapAcrylic(val);
                    Palette.AcrylicAlpha = Store.Data.acrylicAlpha;
                }
                else Store.Data.alpha = val;
                _planner?.RefreshGlass();
                _memo?.RefreshGlass();
                _mark?.RefreshGlass();
                Store.Touch();
            })
            { Checked = Math.Abs((Palette.Acrylic ? Palette.AcrylicAlpha : Store.Data.alpha) - v) < 1 };
            alpha.DropDownItems.Add(item);
        }
        menu.Items.Add(alpha);

        menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());

        var auto = new System.Windows.Forms.ToolStripMenuItem("开机自启", null, (_, _) =>
        {
            SetAutostart(!AutostartEnabled);
            SyncTray();
        })
        { Checked = AutostartEnabled };
        menu.Items.Add(auto);

        menu.Items.Add("刷新玻璃背景", null, (_, _) =>
        {
            // 重新抓一次桌面（换壁纸、关掉了挡在后面的窗口之后想更新玻璃时用）
            Wallpaper.Refresh();
            _planner?.RefreshLook();
            _memo?.RefreshLook();
            _mark?.RefreshLook();
        });

        menu.Items.Add("重置位置", null, (_, _) =>
        {
            _planner?.ResetPosition();
            _memo?.ResetPosition();
            _mark?.ResetPosition();
            ShowPlanner();
        });

        menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
        menu.Items.Add("退出", null, (_, _) => Quit());

        var old = _tray.ContextMenuStrip;
        _tray.ContextMenuStrip = menu;
        old?.Dispose();
    }

    // ---------- 退出 ----------

    /// <summary>标题栏的 × 和托盘菜单里的"退出"都走这里。</summary>
    public void Quit()
    {
        CommitOpenEdits();
        if (!Store.Flush() && MessageBox.Show("保存未完成。仍然退出会丢失本次未写入的内容。\n建议先取消退出，在资料库导出备份。", "清笺", MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes) return;
        _library?.Close();
        try { _planner?.Close(); } catch { }
        try { _memo?.Close(); } catch { }
        try { _mark?.Close(); } catch { }
        Store.Flush();
        if (_tray != null) _tray.Visible = false;
        _app.Shutdown();
    }

    // ---------- 快捷键 ----------

    void AttachHotkey()
    {
        _plannerHwnd = new System.Windows.Interop.WindowInteropHelper(_planner).Handle;
        var src = System.Windows.Interop.HwndSource.FromHwnd(_plannerHwnd);
        src?.AddHook(HotkeyWndProc);
        HookLog($"attach hwnd={_plannerHwnd} src={(src == null ? "NULL" : "ok")} wm=0x{Native.WM_SHOW_SHEERNOTE:X}");

        if (Native.RegisterHotKey(_plannerHwnd, HotkeyId, Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_NOREPEAT, 0x4D))
        {
            _hotkeyRegistered = 1;
            HotkeyDescription = "Ctrl + Alt + M";
            Store.Data.hotkey = HotkeyDescription;
        }
        else if (Native.RegisterHotKey(_plannerHwnd, HotkeyId, Native.MOD_CONTROL | Native.MOD_SHIFT | Native.MOD_NOREPEAT, 0x78))
        {
            _hotkeyRegistered = 1;
            HotkeyDescription = "Ctrl + Shift + F9";
            Store.Data.hotkey = HotkeyDescription;
        }
        else
        {
            HotkeyDescription = "快捷键已被占用";
        }
    }

    static void HookLog(string s)
    {
        if (Environment.GetEnvironmentVariable("SHEERNOTE_HOOK_DEBUG") != "1") return;
        try { System.IO.File.AppendAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "sheernote_hook.log"), DateTime.Now.ToString("HH:mm:ss.fff") + " " + s + Environment.NewLine); } catch { }
    }

    IntPtr HotkeyWndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg >= 0xC000) HookLog($"msg=0x{msg:X} wParam={wParam}");

        if (msg == Native.WM_HOTKEY && wParam.ToInt32() == HotkeyId)
        {
            HookLog("hotkey");
            ToggleMemo();
            handled = true;
        }
        else if ((uint)msg == Native.WM_SHOW_SHEERNOTE)
        {
            ShowPlanner();
            handled = true;
        }
        return IntPtr.Zero;
    }

    // ---------- 零点刷新 ----------

    void StartTicker()
    {
        _ticker = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        _ticker.Tick += (_, _) => _planner?.UpdateNow();
        _ticker.Start();
    }

    // ---------- 开机自启 ----------

    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    static string ExePath => Environment.ProcessPath ?? System.IO.Path.Combine(AppContext.BaseDirectory,"SheerNote.exe");

    public static bool AutostartEnabled
    {
        get
        {
            try
            {
                using var k = Registry.CurrentUser.OpenSubKey(RunKey, false);
                return k?.GetValue("SheerNote") != null;
            }
            catch { return false; }
        }
    }

    public static void SetAutostart(bool on)
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(RunKey, true);
            if (k == null) return;
            // 从旧名字（山岚便签）升级上来的：把老的启动项删掉，否则它会一直指向旧 exe
            try { k.DeleteValue("Shanlan", false); } catch { }
            if (on) k.SetValue("SheerNote", "\"" + ExePath + "\"");
            else k.DeleteValue("SheerNote", false);
        }
        catch { }
    }
}
