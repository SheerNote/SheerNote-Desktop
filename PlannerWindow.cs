using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace SheerNote;

/// <summary>主窗口：月历 + 每日计划。</summary>
public sealed class PlannerWindow : GlassWindow
{
    readonly AppHost _app;

    NoteList _list;
    Grid _days, _weekRow, _calWrap, _titleRow;
    TextBlock _h1, _h1m, _h2, _date, _num;
    FrameworkElement _h1Host;   // 3.3.24：标题的"整格铺满"容器（原来是 Viewbox，会因为套娃量宽度而自我塌陷）
    Gauge _ring;
    Tap _fold, _today, _lock, _pin, _more, _memo;
    TextBlock _memoTxt;                 // 3.4：随手记入口的名字（可在设置里改）
    Border _nav;
    Grid _carryWrap;                    // 「昨日未完成」那一格
    bool _carryOpen;
    Canvas _overlay;                    // 窗口级浮层（拖动排序的卡片、长按拖走的胶囊都画在这）
    Canvas _pop;                        // 可点击的浮层（勾选面板）：无背景 Canvas，空白处不挡点击
    Border _carryPanel;                 // 展开的勾选面板（浮在列表上方，不占布局）
    bool _carryPending;                 // 等布局完成后再摆面板
    int _carryRetry;
    bool _formHideCarry;                // 拣选昨日未完成时强制收起底部输入行

    TranslateTransform _carryRowsTx;     // 面板里那一摞计划行的平移（滚轮滚动用）
    Border _carryBar;                    // 面板右侧细指示条
    System.Windows.Threading.DispatcherTimer _carryBarIdle;   // 3.3.27：细条静止后淡出
    double _carryViewH;                  // 面板行区可视高度
    double _carryScroll, _carryScrollMax, _carryRaw;
    NoDragBorder _carryChip;            // 当前那条"昨日未完成"胶囊（面板的锚点）
    NoDragBorder _chipBar;              // 当前那条"昨日未完成"胶囊
    List<Note> _pressLeft;              // 按下时那条胶囊要搬运的计划
    NoDragBorder _pressChip;            // 按下的那条胶囊（用于恢复气泡提示）
    Border _ghost;                      // 长按后拎起来的浮层
    TranslateTransform _ghostTx;
    ScaleTransform _ghostScale;
    RotateTransform _ghostRot;
    double _targetGx, _targetGy;        // 鼠标给的"目标位移"
    System.Diagnostics.Stopwatch _carryFrameWatch;
    double _lastCarryMs;
    bool _carryFrameHooked;
    Point _ghostFrom, _pressFrom;
    double _ghostWidth, _ghostHeight;
    bool _grabbed, _pressArmed, _pressMoved, _overTrash;
    readonly HashSet<int> _carrySel = new();
    SettingsPanel _panel;
    Border _notice;
    TextBox _input;
    TextBlock _placeholder;
    Grid _formShell;
    // 4.1.23：抽屉那套（抽屉层、胶囊、热区、EntryReveal）整体下线 ——
    // 底部「添加计划」回到原版：常驻停在卡片最下面一行，跟着布局走，不再悬停冒出、不再推列表。
    bool _panelOpen;

    DateTime _now = DateTime.Today;
    DateTime _sel = DateTime.Today;
    bool _folded;

    // 4.0.4：点标题的「年」/「月」不再"武装滚轮"，而是从日期旁边弹出一张滚轮卡片（DatePanel）。
    // _dateMode：1 = 年，2 = 月；_dateOpen = 卡片是否开着。
    int _dateMode;
    bool _dateOpen;
    DatePanel _datePanel;
    Border _ySeg, _mSeg;         // 标题里"2026年"和"12月"两颗可点的小胶囊
    Point? _h1Down;              // 标题上按下时的屏幕位置：用来区分"点标题"和"拖窗口"
    Point? _h1Win;               // 按下时的窗口坐标：窗口挪过就说明是在拖，不算点击

    // 4.0.4：折叠 / 展开日历的连续缩放动画
    ScaleTransform _calScale;
    double _calNatural;
    bool _folding;

    static readonly List<Note> Empty = new();

    public PlannerWindow(AppHost app, Store store, Palette pal) : base(store, "main", pal)
    {
        _app = app;
        DesignW = 300;
        DesignH = 430;
        MinW = 128;
        MinH = 90;
        Radius = 26;
        Title = "清笺 SheerNote · 日历";
        PadL = 21; PadT = 14; PadR = 21; PadB = 13;

        _now = DateTime.Today;
        _sel = _now;
        _folded = store.Data.folded;

        ApplyPalette(pal);

        // 4.0.4：滚轮归日期卡片自己管（DatePanel 里挂 PreviewMouseWheel），
        // 主窗这层不再"武装"滚轮 —— 松手就把窗口的滚轮还给列表。
        // 4.1.0：键盘改挂 Preview（隧道）—— ScrollViewer 会先吃掉 ↑↓/PgUp/PgDn 用来滚动，
        // 挂在 KeyDown（冒泡）上根本收不到。输入框由 OnKey 里的 editing 判定放过。
        PreviewKeyDown += OnKey;
        _app.EnableKeys(this);

        PreviewMouseDown += (_, e) =>
        {
            if (e.OriginalSource is DependencyObject src)
            {
                // 4.1.0：点在输入框以外的地方，就把光标从"添加计划"里收回来。
                // 不然回车提交后光标一直留在输入框，↑↓/←→/Space/Delete 全被它吃掉，
                // 键盘地图看着"没反应"，其实一次都没进到窗口这一层。
                if (Keyboard.FocusedElement is System.Windows.Controls.Primitives.TextBoxBase
                    && !InsideTextBox(src)) (_list as UIElement ?? this).Focus();

                // 设置面板 / 勾选面板 / 提示条这些浮层是压在列表上方的，点它们不等于点列表。
                // 以前这里没拦住：在设置里拖滑块，滑块的纵向位置正好对上后面某条计划的横带，
                // 于是"单击改字"被误触发，那条计划在面板底下悄悄进了编辑态（还会抢焦点）。
                bool onOverlay = (_panelOpen && _panel != null && IsInside(src, _panel))
                                 // 设置按钮本身不算"面板外"：否则第二下点击会先被这条兜底收起来，
                                 // 紧接着按钮的 Click 又把它打开 —— 看起来就是"永远关不掉"（3.3.5）
                                 || (_more != null && IsInside(src, _more))
                                 || (_dateOpen && _datePanel != null && IsInside(src, _datePanel))
                                 || (_carryPanel != null && IsInside(src, _carryPanel))
                                 || (_carryChip != null && IsInside(src, _carryChip))
                                 || (_notice != null && _notice.Visibility == Visibility.Visible && IsInside(src, _notice));
                // 4.0.4：日期卡片点到外面就收起（点标题那两颗胶囊不算"外面"：那是切换年/月）
                if (_dateOpen && _datePanel != null
                    && !IsInside(src, _datePanel) && !IsInside(src, _ySeg) && !IsInside(src, _mSeg))
                    CloseDatePanel(true);
                if (!onOverlay)
                {
                    // 单击改字：点到编辑器外面的地方，先把正在改的那条落地
                    _list?.CommitEditingOutside(src);
                    // 3.8.0：鼠标框选整套删掉了。这里原来有两处"把空白交回列表去拉框"——
                    // ① 列表下沿到宿主下沿那条没人认领的空白；② 日历两侧、标题、行间缝等非交互区。
                    // 现在按下这些空白什么都不做（也不清选中），框选的手势入口彻底没有了。
                }
                // 勾选面板：点在外面就收起（panel 本身和它的胶囊除外）
                if (_carryOpen && _carryPanel != null
                    && !IsInside(src, _carryPanel) && (_carryChip == null || !IsInside(src, _carryChip)))
                {
                    _carryOpen = false;
                    _carrySel.Clear();
                    RefreshCarry();
                }
                if (!_panelOpen || _panel == null) return;
                if (IsInside(src, _panel)) return;   // 点面板内部不收起
                // 点设置按钮本身也不收起：开合由按钮自己的 Click 负责，
                // 这里再收一次就会"收起 + 立刻又被按钮打开"，看起来永远关不掉（3.3.5）
                if (_more != null && IsInside(src, _more)) return;
            }
            else if (!_panelOpen || _panel == null) return;
            ClosePanel(true);
        };

        Loaded += (_, _) =>
        {
            if(!Store.Blocked&&Store.Data.carry&&Store.Data.lastCarry!=DayKey(_now)){
                Rollover();
                Persist();
            }
            RestoreBoundsFrom(Store.Data.mainBounds, 332, 546, true);
            ApplyFold();
            ApplyMode();
            Render();
            RefreshGlass();
            _app.OnPlannerReady(this);
        };

        // 面板里的玻璃取的是"它脚下那块壁纸"，窗口一动就要重裁一次，否则里面会留着旧位置的画面
        LocationChanged += (_, _) =>
        {
            if (_panelOpen) _panel?.ApplySkin();
            if (_dateOpen) _datePanel?.ApplySkin();
        };

        // 3.3.16：首帧就按存档尺寸出图（和随手记同一条修法：不让第一帧按内容尺寸撑开）
        PreSizeFrom(Store.Data.mainBounds, 332, 546);

        // 3.3.24：标题字号不能挂在"窗口 SizeChanged"上算 —— 那一刻子元素的 ActualWidth 还是旧的，
// 拖大拖小会算出一档莫名其妙的小字号（拖到 340 宽反而比 296 宽更小）。
        // 改成挂到标题容器自己的 SizeChanged 上：等它真的拿到新宽度再算，一次到位。
    }
    // ================= 构建 =================

    /// <summary>3.4：随手记的对外名字（空 = 默认"随手记"）。</summary>
    internal string MemoName =>
        string.IsNullOrWhiteSpace(Store.Data.memoTitle) ? "随手记" : Store.Data.memoTitle.Trim();

    /// <summary>3.4.7：今日计划这张列表（重点标记小窗第一次打开时就绑它）。</summary>
    internal NoteList PlanList => _list;

    /// <summary>名字改了之后把主窗口那颗入口的文案同步过去。</summary>
    public void ApplyMemoName()
    {
        if (_memoTxt != null) _memoTxt.Text = MemoName;
        if (_memo != null) _memo.ToolTip = MemoName;
    }

    public void ApplyPalette(Palette p)
    {
        Pal = p;                 // 面板开合状态保持原样，重建后依然是开的
        Tap.FocusRingColor = p.Blue;  // 4.1.0：键盘焦点环跟主题强调色走，全应用只有这一支蓝
        BuildUI();
        RefreshGlass();
    }

    void BuildUI()
    {
        Body.Children.Clear();
        _dateOpen = false;       // 控件重建了，日期卡片跟着重建（下面 BuildDatePanel），状态归零
        _folding = false;

        var rows = new Grid();
        for (int i = 0; i < 7; i++)
            rows.RowDefinitions.Add(new RowDefinition
            {
                Height = i == 5 ? new GridLength(1, GridUnitType.Star) : GridLength.Auto,
            });

        var tools = BuildTools();
        var header = BuildHeader();
        var cal = BuildCalendar();
        var titleRow = BuildTitleRow();
        var carry = BuildCarry();
        _list = new NoteList(Pal, "还没有计划", 32768, Persist) { Margin = new Thickness(-7, 0, -7, 0) };
        _list.Data = Store.Data;      // 3.4：编组元信息
        _list.OnChanged = () => { RefreshCounts(); ApplyForm(); };
        // 3.4.7：右键一条 = 叫出"重点标记"小窗（颜色不再挂在压住列表的底部操作条上）
        _list.MarkRequested += l => _app.OpenMark(l);
        // 3.3.26：列表只露出完整几行（视口取整行高），最后一行不再被切一半
        var listHost = _list.RowSnapHost();
        // 4.1.23：底部重新有了一行常驻的「添加计划」，列表就回到它原来的位置 ——
        // 不再往下吃 Body 的底部内边距（那是抽屉时代为了"铺到卡片下沿"才干的）。
        listHost.Margin = new Thickness(0, 0, 0, 0);
        var form = BuildForm();

        var cells = new FrameworkElement[] { tools, header, cal, titleRow, carry, listHost, form };
        for (int i = 0; i < cells.Length; i++)
        {
            Grid.SetRow(cells[i], i);
            rows.Children.Add(cells[i]);
        }
        Body.Children.Add(rows);

        // 窗口级浮层：拖动排序时抬起的那张卡片画在这一层，不会被列表裁掉
        var overlay = new Canvas { IsHitTestVisible = false };
        Body.Children.Add(overlay);
        _list.Overlay = overlay;
        _overlay = overlay;

        // 可点击的浮层（勾选面板住这里）。Canvas 没有 Background，空白处不参与命中，
        // 所以它盖在列表上也不会挡住下面的点击
        _pop = new Canvas();
        Body.Children.Add(_pop);

        // 窗口被拉大拉小时，浮着的面板跟着重新贴到胶囊下方
        Body.SizeChanged += (_, _) =>
        {
            if (_carryOpen && _carryPanel != null) RefreshCarry();
            if (_panelOpen && _panel != null) _panel.FitTo(Body.ActualHeight - 37);
            if (_dateOpen) PlaceDatePanel();
        };

        BuildPanel();
        BuildNotice();
        BuildDatePanel();

        // 控件是全新的，折叠状态要重新画上去（图标、日历/今天/翻月的显隐）。
        // 少了这一步，切换深浅色（RefreshTheme → ApplyPalette → BuildUI）之后
        // 那个折叠箭头就是一块没有图标的空按钮 —— 也就是"箭头有时会消失"。
        PaintFold();
    }

    FrameworkElement BuildTools()
    {
        var tools = new Grid { Height = 31, Margin = new Thickness(-4, 0, -4, 6), Background = Brushes.Transparent };
        tools.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        tools.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        for (int i = 0; i < 6; i++) tools.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        _memo = new Tap(TitleHover(), 7) { Padding = new Thickness(4, 5, 4, 5), VerticalAlignment = VerticalAlignment.Center, ToolTip = MemoName };
        var memoBox = new StackPanel { Orientation = Orientation.Horizontal };
        // 方向一的笔图标是"蓝笔 + 墨色标题"，方向二整排图标是冷白，所以笔的强调色跟着主题走。
        memoBox.Children.Add(UI.Icon(Ico.Note, 17, new SolidColorBrush(Pal.Dark ? Pal.Ink : Pal.Blue), 1.75));
        _memoTxt = UI.T(MemoName, 13.5, new SolidColorBrush(Pal.Ink));
        _memoTxt.Margin = new Thickness(5, 0, 0, 0);
        _memoTxt.TextTrimming = TextTrimming.CharacterEllipsis;
        _memoTxt.MaxWidth=75;
        memoBox.Children.Add(_memoTxt);
        _memo.Child = memoBox;
        _memo.Clicked += () => _app.OpenMemo();
        tools.Children.Add(_memo);
        Grid.SetColumn(_memo, 0);

        DockFeedback(tools,1);
        _lock = IconButton(Ico.Unlock, "锁定位置和大小", ToggleLock);
        _pin = IconButton(Ico.Pin, "临时置顶", TogglePin);
        var find=IconButton(Ico.Search,"查找、回收站与备份  Ctrl+F",()=>_app.OpenLibrary(0));
        _more = IconButton(Ico.Gear, "设置", TogglePanel);
        var hide = IconButton(Ico.Minus, "收起到托盘", () => { _app.HideMarkFor(_list); Persist(); Hide(); });
        // 退出：3.3.3 起和整排图标同色同线宽（方向一/方向二里这颗 × 都不是另开一种颜色）。
        // 之前深色下它单独发青，整排里就它一个异色，用户一眼看出"颜色不一致"。
        var close = IconButton(Ico.Close, "退出便签", () => _app.Quit());
        // 4.2.1：退出是破坏性动作，悬停给一层很淡的红底（icon 本身仍然是整排同色，只在悬停时转红）
        close.SetHover(Pal.Dark ? Color.FromArgb(0x26, 0xFF, 0x5F, 0x52) : Color.FromArgb(0x18, 0xDC, 0x35, 0x25));
        var closeIcon = close.Child as FrameworkElement;
        var closeBase = new SolidColorBrush(Pal.Ink);
        close.HoverChanged += on =>
        {
            if (PathOf(closeIcon) is System.Windows.Shapes.Path p)
                p.Stroke = new SolidColorBrush(on ? Pal.Hot : closeBase.Color);
        };
        int col = 2;
        foreach (var b in new[] { find, _lock, _pin, _more, hide, close })
        {
            tools.Children.Add(b);
            Grid.SetColumn(b, col++);
        }

        tools.MouseLeftButtonDown += (_, e) => BeginDrag(e);
        return tools;
    }

    Tap IconButton(string icon, string tip, Action click)
    {
        // 4.2.1：整排图标统一成和计划行行尾那三枚同一套手感 ——
        // 软圆角方底（28px 盒用 radius 9）、深色底 0x22 白 / 浅色底 0x12 黑、130ms 渐入，
        // 按压缩放按盒宽自动分级（28px → .92），悬停时整颗轻轻鼓 1.05。
        var b = new Tap(TitleHover(), 9)
        {
            Width = 28,
            Height = 28,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0),
            ToolTip = tip,
        };
        // 3.3.3：整排图标统一用一个"墨色"（浅色是深墨、深色是冷白），
        // 不再有的 Muted 有的 Ink 有的青，看起来才是一套按钮。
        b.Child = UI.Icon(icon, 17, new SolidColorBrush(Pal.Ink), 1.75);
        b.Clicked += click;
        return b;
    }

    /// <summary>4.2.1：标题栏图标的悬停底 —— 和计划行行尾三枚同一种浓度。</summary>
    Color TitleHover() => Pal.Dark ? Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x12, 0x00, 0x00, 0x00);

    /// <summary>从 UI.Icon 造出来的控件里取出那条 Path（改描边色用）。</summary>
    static System.Windows.Shapes.Path PathOf(FrameworkElement icon)
    {
        if (icon is System.Windows.Controls.Viewbox vb && vb.Child is Panel p && p.Children.Count > 0)
            return p.Children[0] as System.Windows.Shapes.Path;
        return null;
    }

    FrameworkElement BuildHeader()
    {
        var header = new Grid { MinHeight = 36, Margin = new Thickness(0, 0, 0, 5), Background = Brushes.Transparent };
        // 标题占"剩下的全部"，窗口变窄时先缩标题（省略号），不再把右边的月份按钮挤出边界
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        _h1 = UI.T("", 20, new SolidColorBrush(Pal.Ink), 600);
        _h1.VerticalAlignment = VerticalAlignment.Center;
        _h1.HorizontalAlignment = HorizontalAlignment.Left;
        _h1.TextWrapping = TextWrapping.NoWrap;
        _h1m = UI.T("", 20, new SolidColorBrush(Pal.Ink), 600);
        _h1m.VerticalAlignment = VerticalAlignment.Center;
        _h1m.HorizontalAlignment = HorizontalAlignment.Left;
        _h1m.TextWrapping = TextWrapping.NoWrap;
        // 3.3.24：这里原来是个 Viewbox(Stretch=Uniform, HorizontalAlignment=Left)。
        // 那个组合有致命反馈：Viewbox 宽度 = 子元素想要的宽度，于是"可用宽度"每帧等于上一帧的字宽，
        // FitTitle 一算就小一档，下一帧再小一档 —— 启动时一路掉到 13，拖大窗口也回不来
        // （拖到 340 宽反而比 296 宽更小）。现在换成整格铺满的 Grid，宽度只由列宽决定，不会自我收缩。
        // 字号完全交给 FitTitle 算（阶梯里每一档都是量过的），横竖都不会被省略号吃掉。
        var h1Host = new Grid
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Center,
            ClipToBounds = true,          // 极端窄（连 13 都放不下）时只切边，不压到右边按钮上
            Margin = new Thickness(0, 0, 2, 0),
        };

        // 4.0.3：标题拆成两颗可点的小胶囊 ——「2026年」一颗、「12月」一颗。
        // 点哪一颗，接下来滚轮就调哪一颗（年份一次一格、月份一次一格），
        // 被点选的那颗套一圈蓝边，滚轮的作用对象一眼可见；点别处 / 再点一次退出。
        var h1Row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
        };
        _ySeg = Seg(_h1, 1, "点一下，然后用滚轮调年份");
        _mSeg = Seg(_h1m, 2, "点一下，然后用滚轮调月份");
        h1Row.Children.Add(_ySeg);
        h1Row.Children.Add(_mSeg);
        h1Host.Children.Add(h1Row);
        _h1Host = h1Host;
        h1Host.SizeChanged += (_, _) => FitTitle();
        header.Children.Add(h1Host);
        Grid.SetColumn(h1Host, 0);


        // 折叠日历的箭头：悬停时给一层淡淡的高光，点到哪儿看得见（之前是纯透明，像个空档）
        _fold = new Tap(Pal.Hover, 12) { Width = 24, Height = 26, Margin = new Thickness(2, 0, 2, 0), VerticalAlignment = VerticalAlignment.Center };
        _fold.Clicked += () =>
        {
            _folded = !_folded;
            Store.Data.folded = _folded;
            ApplyFold(true);
            Persist();
        };
        header.Children.Add(_fold);
        Grid.SetColumn(_fold, 1);

        // "今天"和"< >"是同一个尺寸的胶囊（宽 58、高 30、圆角 15），内容各自居中，
        // 不再靠内边距撑出宽度 —— 之前两个椭圆一大一小，就是各按自己内容撑的
        _today = new Tap(Colors.Transparent, 15)
        {
            Width = 58, Height = 30,
            Padding = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 6, 0),
            ToolTip = "回到今天",
            BorderThickness = new Thickness(1),
            BorderBrush = UI.Edge(Pal.Dark, Pal.Dark ? 0.85 : 0.95),
        };
        var todayText = UI.T("今天", 13, new SolidColorBrush(Pal.Ink), 500);
        todayText.HorizontalAlignment = HorizontalAlignment.Center;
        todayText.VerticalAlignment = VerticalAlignment.Center;
        todayText.TextAlignment = TextAlignment.Center;
        // 4.2.1：胶囊底是竖向渐变（上沿亮一丝、下沿沉一丝），不能塞进 Tap 那支纯色底里 ——
        // 之前 Background = Pal.Pill() 直接把 Tap 自己的笔刷换掉了，这颗"今天"就是整排里
        // 唯一一颗"按下去毫无反应"的按钮。现在底单独铺一层，上面再压一层同形状的亮一档渐变，
        // 悬停只把这层的透明度 0→1 渐变（130ms），渐变本体不动，所以不会闪、也不会掉厚度。
        var todayHi = new Border
        {
            CornerRadius = new CornerRadius(15),
            Background = Pal.Pill(0x38),
            Opacity = 0,
            IsHitTestVisible = false,
        };
        var todayFace = new Grid();
        todayFace.Children.Add(new Border { CornerRadius = new CornerRadius(15), Background = Pal.Pill() });
        todayFace.Children.Add(todayHi);
        todayFace.Children.Add(todayText);
        _today.Child = todayFace;
        _today.HoverChanged += on => UI.Anim(todayHi, UIElement.OpacityProperty, on ? 1 : 0, 130);
        _today.Clicked += () => Choose(_now);
        header.Children.Add(_today);
        Grid.SetColumn(_today, 2);

        // 月份导航：外层只负责"圆角胶囊"这层底，做成 Border 而不是 Tap，
        // 否则外层的 Preview 事件会把里面 < > 的点击吃掉（之前点了不跳月就是这个原因）
        _nav = new Border
        {
            Width = 58, Height = 30,
            CornerRadius = new CornerRadius(15),
            VerticalAlignment = VerticalAlignment.Center,
            BorderThickness = new Thickness(1),
            BorderBrush = UI.Edge(Pal.Dark, Pal.Dark ? 0.85 : 0.95),
            Background = Pal.Pill(),
            Padding = new Thickness(0),
        };
        // 两个箭头用 Canvas 按"墨迹中心落在整像素上"绝对定位：
        // 用 StackPanel 居中排的话，两个箭头的亚像素相位会差半格，其中一个的抗锯齿会糊在另一侧，
        // 肉眼看就是"一个粗一个细、一个大一个小"。
        // 目标：两箭头的墨迹中心在胶囊里各离中线 13.667（间距 27.333 = 1.5 倍缩放下的整数 41 像素），左右完全对称。
        const double IconBox = 18;            // 图标画布边长
        const double NavMid = 58 / 2.0;       // 胶囊中线
        // 墨迹中心到中线的距离：13.824 让两个箭头墨迹重心正好差 41 个物理像素（1.5 倍缩放下），
        // 相位一致 → 抗锯齿的糊边完全对称，不会出现"一个粗一个细"
        const double InkHalf = 13.877;
        // 24 单位画布里：左箭头墨迹中心 x=11.5、右箭头 x=12.5，缩放到 IconBox 后换成 DIP
        double scale = IconBox / 24.0;
        double leftInkOffset = 11.5 * scale;
        double rightInkOffset = 12.5 * scale;

        var navBox = new Canvas { Width = 58, Height = 30 };
        var navInk = new SolidColorBrush(Pal.Ink);
        var prevIcon = UI.Icon(Ico.Left, IconBox, navInk, 2.1);
        double prevLeft = NavMid - InkHalf - leftInkOffset;
        Canvas.SetLeft(prevIcon, prevLeft);
        Canvas.SetTop(prevIcon, (30 - IconBox) / 2.0);
        navBox.Children.Add(prevIcon);
        var nextIcon = UI.Icon(Ico.Right, IconBox, navInk, 2.1);
        double nextLeft = NavMid + InkHalf - rightInkOffset;
        Canvas.SetLeft(nextIcon, nextLeft);
        Canvas.SetTop(nextIcon, (30 - IconBox) / 2.0);
        navBox.Children.Add(nextIcon);

        // 命中区接在图标正上方：两块拼起来正好铺满胶囊内部（不会在中间留死区）
        double tapW = 27.333, tapH = 25;
        var prev = _prevTap = new Tap(Colors.Transparent, 12) { Width = tapW, Height = tapH, ToolTip = "上个月" };
        Canvas.SetLeft(prev, NavMid - InkHalf - tapW / 2.0);
        Canvas.SetTop(prev, (30 - tapH) / 2.0);
        prev.Clicked += () => { if (_folded) Choose(_sel.AddDays(-1)); else Shift(-1); };
        navBox.Children.Add(prev);
        var next = _nextTap = new Tap(Colors.Transparent, 12) { Width = tapW, Height = tapH, ToolTip = "下个月" };
        Canvas.SetLeft(next, NavMid + InkHalf - tapW / 2.0);
        Canvas.SetTop(next, (30 - tapH) / 2.0);
        next.Clicked += () => { if (_folded) Choose(_sel.AddDays(1)); else Shift(1); };
        navBox.Children.Add(next);
        _nav.Child = navBox;
        header.Children.Add(_nav);
        Grid.SetColumn(_nav, 3);

        header.MouseLeftButtonDown += (_, e) => BeginDrag(e);
        return header;
    }

    FrameworkElement BuildCalendar()
    {
        var cal = new Grid();
        cal.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        cal.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        _weekRow = new Grid { Margin = new Thickness(0, 0, 0, 7) };
        for (int i = 0; i < 7; i++) _weekRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        string wk = "一二三四五六日";
        for (int i = 0; i < 7; i++)
        {
            // 3.3.22：星期表头也走白墨（原 Muted）
            var t = UI.T(wk[i].ToString(), 12, new SolidColorBrush(Pal.Ink));
            t.HorizontalAlignment = HorizontalAlignment.Center;
            _weekRow.Children.Add(t);
            Grid.SetColumn(t, i);
        }
        cal.Children.Add(_weekRow);
        Grid.SetRow(_weekRow, 0);

        _days = new Grid();
        for (int i = 0; i < 7; i++) _days.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        cal.Children.Add(_days);
        Grid.SetRow(_days, 1);

        var wrap = new Border
        {
            Child = cal,
            Padding = new Thickness(0, 0, 0, 9),
            BorderThickness = new Thickness(0, 0, 0, 1),
            BorderBrush = new SolidColorBrush(Pal.Line),
            ClipToBounds = true,
        };
        // 4.0.4：折叠/展开时日历不只是"高度收掉"，内容是跟着一起缩一下再回位的
        // （0.94 → 1 的纵向缩放 + 淡入淡出），单靠 Height 动画看着像被"切掉"，不像"收起来"。
        _calScale = new ScaleTransform(1, 1);
        wrap.RenderTransform = _calScale;
        wrap.RenderTransformOrigin = new Point(0.5, 0);
        _calWrap = new Grid { ClipToBounds = true };
        _calWrap.Children.Add(wrap);
        return _calWrap;
    }

    FrameworkElement BuildTitleRow()
    {
        _titleRow = new Grid { Margin = new Thickness(0, 5, 0, 3), Background = Brushes.Transparent };
        _titleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _titleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _titleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _titleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        // 4.1.3：21 → 19。上面"2026年 12月"是 20，两行都 20+ 时是"两个大字打架"；
        // 收到 19 后层级是 20（窗口标题）/ 19（区块标题）/ 15（行正文），一档一档分得开。
        _h2 = UI.T("今日计划", 19, new SolidColorBrush(Pal.Ink), 600);
        _h2.VerticalAlignment = VerticalAlignment.Center;
        _titleRow.Children.Add(_h2);
        Grid.SetColumn(_h2, 0);

        // 3.3.21：日期副标题原先是 Muted（#b9cde8），用户要求跟"今日计划"同一支白
        _date = UI.T("", 13, new SolidColorBrush(Pal.Ink));
        _date.VerticalAlignment = VerticalAlignment.Center;
        _date.Margin = new Thickness(10, 0, 0, 0);
        _titleRow.Children.Add(_date);
        Grid.SetColumn(_date, 1);

        var countBox = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        _ring = new Gauge(15, 2);
        _ring.Apply(Pal);
        _ring.Margin = new Thickness(0, 0, 7, 0);
        // 3.3.22：计数也走白墨（原 Muted）
        _num = UI.T("0 / 0", 13, new SolidColorBrush(Pal.Ink));
        _num.VerticalAlignment = VerticalAlignment.Center;
        countBox.Children.Add(_ring);
        countBox.Children.Add(_num);
        _titleRow.Children.Add(countBox);
        Grid.SetColumn(countBox, 3);

        return _titleRow;
    }

    // ================= 昨日未完成 → 选择性加入今天 =================

    /// <summary>一格容器：收起时是一条亚克力胶囊，展开后是带勾选的亚克力面板。</summary>
    FrameworkElement BuildCarry()
    {
        _carryWrap = new Grid { Margin = new Thickness(0, 0, 0, 6), Background = Brushes.Transparent };
        return _carryWrap;
    }

    List<Note> YesterdayLeft()
    {
        if (DayKey(_sel) != DayKey(_now)) return new List<Note>();
        return Read(_sel.AddDays(-1)).Where(n => !n.done).ToList();
    }

    void RefreshCarry()
    {
        if (_carryWrap == null) return;
        // 重建之前先把正在进行的"长按拖走"收干净（否则浮层还挂在窗口上）
        if (_grabbed) CancelCarryDrag();
        var left = YesterdayLeft();
        bool skipped = Store.Data.carrySkip == DayKey(_now) && DayKey(_sel) == DayKey(_now);
        if (left.Count == 0 || skipped)
        {
            HideCarryPanel();
            _carryWrap.Children.Clear();
            _carryWrap.Visibility = Visibility.Collapsed;
            _carryOpen = false;
            _carrySel.Clear();
            return;
        }
        bool reappear = _carryWrap.Visibility != Visibility.Visible;   // 4.2.0：从"没有"变成"有"的那一次才播动画
        _carryWrap.Visibility = Visibility.Visible;
        _carryWrap.Children.Clear();
        if (_carrySel.Count == 0) for (int i = 0; i < left.Count; i++) _carrySel.Add(i);
        // 胶囊永远留在自己的那一格里（面板靠它当锚点），展开时只把面板浮到列表上
        var chip = CarryChip(left);
        _carryChip = chip;
        _carryWrap.Children.Add(chip);
        // 4.2.0：胶囊从上方 4px 落下来（素日 carry-chip 的 chipIn）——
        // 换日之后第一次出现时才有这一下，之后重建不再重播。
        if (reappear) UI.ChipIn(chip);
        if (_carryOpen) ShowCarryPanel(left); else HideCarryPanel();
    }

    /// <summary>
    /// 勾选面板浮在列表上层，不再插进布局里：以前它一展开就把列表和底部输入框往下顶，
    /// 输入框被窗口底边裁掉、只剩半截"框"露在外面（1.9.17 修的就是这个）。
    /// </summary>
    void ShowCarryPanel(List<Note> left)
    {
        if (_pop == null || _carryChip == null) return;
        // 胶囊是这一轮刚建出来的话，ActualWidth/Height 还得等一次布局才有值：
        // 此时先不摆，等布局完了再摆（不然面板会算错位置，跟胶囊叠在一起）
        if (_carryChip.ActualWidth < 1 || _carryChip.ActualHeight < 1)
        {
            if (_carryRetry < 3 && !_carryPending)
            {
                _carryPending = true;
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    _carryPending = false;
                    _carryRetry++;
                    if (_carryOpen) ShowCarryPanel(YesterdayLeft());
                }), System.Windows.Threading.DispatcherPriority.Loaded);
            }
            return;
        }
        _carryRetry = 0;
        bool fresh = _carryPanel == null;   // 已经是开着的话（勾选/全选重画）不要再淡入一次，否则每点一下就闪
        RemoveCarryPanel();
        // 展开拣选的时候把底部"添加计划"收起来：这时候是在挑昨天的，不该出现输入框
        _formHideCarry = true;
        ApplyForm();
        if (_pop == null || _carryChip == null) return;

        var origin = _carryChip.TranslatePoint(new Point(0, 0), Body);
        double w = _carryChip.ActualWidth;
        double top = origin.Y + _carryChip.ActualHeight + 6;

        // 输入框收起来以后，面板可以一直长到卡片底边（借一点底部内边距）
        double limit = Body.ActualHeight + PadB - 6;
        double avail = Math.Max(110, limit - top);
        CarryLog($"panel body={Body.ActualHeight:F0} origin={origin.Y:F0} top={top:F0} avail={avail:F0}");

        var card = CarryPanel(left, avail, w);
        card.Width = w;
        _carryPanel = card;
        Canvas.SetLeft(card, origin.X);
        Canvas.SetTop(card, top);
        Panel.SetZIndex(card, 60);
        _pop.Children.Add(card);

        // 滚轮：一格一格往下看剩下的昨日计划
        card.PreviewMouseWheel += (_, e) =>
        {
            if (_carryScrollMax > 0.5)
            {
                ScrollCarry(-e.Delta / 120.0 * 34);
                e.Handled = true;
            }
        };

        // 展开动画：4.2.0 换成"从 0.96 放大到 1 + 从上方 6px 落位 + 一点回弹"，
        // 和色板、重点标记窗、设置面板末端收口同一套（UI.PopIn，190ms EaseSpring）。
        // 重画时（勾选、全选导致的面板重建）直接就位，不再弹第二下。
        if (fresh)
        {
            UI.PopIn(card, .96, -6, UI.Dur.Pop);
        }

        // 底下的列表完全隐去：面板是"挑昨天的"，背后不该还透出"还没有计划"或计划行
        if (fresh && _list != null && !_grabbed)
        {
            UI.Anim(_list, UIElement.OpacityProperty, 0, 120);
            _list.IsHitTestVisible = false;
        }
    }

    void HideCarryPanel()
    {
        RemoveCarryPanel();
        _carryRowsTx = null;
        _carryBar = null;
        _carryScroll = 0;
        _carryRaw = 0;
        _carryScrollMax = 0;
        _formHideCarry = false;
        ApplyForm();
        if (_list != null && !_grabbed)
        {
            _list.IsHitTestVisible = true;
            UI.Anim(_list, UIElement.OpacityProperty, 1, 160);
        }
    }

    void RemoveCarryPanel()
    {
        if (_carryPanel != null)
        {
            _pop?.Children.Remove(_carryPanel);
            _carryPanel = null;
        }
    }


    /// <summary>4.1.23：底部这行常驻，只有"正在拣昨日未完成"时收起来（那时面板要一直长到卡片底边）。</summary>
    void ApplyForm()
    {
        if (_formShell != null) _formShell.Visibility = _formHideCarry ? Visibility.Collapsed : Visibility.Visible;
    }

    double HeadDragZone => ShadowPad + PadT + 31 + 6;

    protected override bool DragFromHere(Point pInWindow, DependencyObject src)
        => pInWindow.Y <= HeadDragZone;

    static void CarryLog(string s)
    {
        if (Environment.GetEnvironmentVariable("SHEERNOTE_CARRY_DEBUG") != "1") return;
        try
        {
            System.IO.File.AppendAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "sheernote_carry.log"),
                DateTime.Now.ToString("HH:mm:ss.fff") + " " + s + "\r\n");
        }
        catch { }
    }

    void CancelCarryDrag()
    {
        _grabbed = false;
        _pressArmed = false;
        HookCarryFrame(false);
        FpsStop("cancel");
        if (IsMouseCaptured) ReleaseMouseCapture();
        if (_ghost != null) { _overlay?.Children.Remove(_ghost); _ghost = null; }
        HideTrash(true);
        _overTrash = false;
        DimContent(false);
    }

    /// <summary>所有内层玻璃（胶囊 / 展开面板 / 拖动浮层），通透度一变就一起重画。</summary>
    readonly List<Border> _skins = new();

    static byte ToA(double v) => (byte)Math.Clamp(Math.Round(v * 255), 0, 255);

    static Color Mix(Color a, Color b, double k)
    {
        k = Math.Clamp(k, 0, 1);
        return Color.FromRgb(
            (byte)Math.Round(a.R + (b.R - a.R) * k),
            (byte)Math.Round(a.G + (b.G - a.G) * k),
            (byte)Math.Round(a.B + (b.B - a.B) * k));
    }

    /// <summary>
    /// 亚克力底：和拖动卡片同一套语言（竖向渐变 + 1px 亮边），只是更薄一点。
    /// 渐变的起止色不是写死的，跟着全局通透度走（见 CarryFace）。
    /// </summary>
    Border Acrylic(double radius, double a0, double a1, Thickness padding)
    {
        var b = new Border
        {
            CornerRadius = new CornerRadius(radius),
            BorderThickness = new Thickness(1),
            Padding = padding,
            Tag = new double[] { a0, a1 },
        };
        PaintSkin(b);
        _skins.Add(b);
        return b;
    }

    void PaintSkin(Border b)
    {
        var a = (double[])b.Tag;
        var (fill, edge) = CarryFace();
        // 渐变必须是"绝对像素、纯竖向"的：
        // 原来 StartPoint(0,0)→EndPoint(0.15,1) 是相对映射，横向分量只有 15% 宽，
        // 于是宽而矮的胶囊（272×30）几乎瞬间就跑到渐变末端、整条偏薄（实测 0% 时 242），
        // 而高面板（272×180）还是老老实实从头渐变（237 起）——两块"同一个函数"却长得不一样，就是这里。
        // 现在固定成 0→32px 竖向：任何尺寸、任何宽高比，顶部那道光都只在前 32px 里。
        var brush = new LinearGradientBrush
        {
            MappingMode = BrushMappingMode.Absolute,
            StartPoint = new Point(0, 0),
            EndPoint = new Point(0, 32),
        };
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(ToA(a[0]), fill.R, fill.G, fill.B), 0));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(ToA(a[1]), fill.R, fill.G, fill.B), 1));
        b.Background = brush;
        b.BorderBrush = new SolidColorBrush(edge);
    }

    /// <summary>通透度滑块动的时候，把还挂在界面上的内层玻璃一起换色（拖动中的浮层同理）。</summary>
    void RestyleCarrySkins()
    {
        _skins.RemoveAll(x => x == null || x.Parent == null);
        foreach (var b in _skins) PaintSkin(b);
    }

    /// <summary>
    /// 内层玻璃的"面子"。通透度高的时候它就是原来那层白底玻璃（默认 83% 的观感一点不变）；
    /// 但通透度越低、底下卡片越实（浅色 0% = 纯白、深色 0% = 纯深灰），
    /// 一层同色玻璃盖在同色卡片上就会整块消失 —— 浅色 0% 时"昨日未完成"整条不见就是这个。
    /// 所以越接近实心，颜色越往相反方向偏一点：浅色压暗、深色提亮，永远是看得见的一块面。
    /// </summary>
    (Color fill, Color edge) CarryFace()
    {
        double t = Math.Clamp(Store.Data.alpha / 100.0, 0, 1);
        double w = Math.Clamp((1 - t - 0.40) / 0.60, 0, 1);
        w = w * w * (3 - 2 * w);                     // smoothstep：只在靠近"实心"的那一段介入
        if (Pal.Dark)
            return (Mix(Pal.Base, Color.FromRgb(0x8A, 0x93, 0xA6), w * 0.55),
                    Color.FromArgb(0x3C, 0xFF, 0xFF, 0xFF));
        var e = Mix(Colors.White, Color.FromRgb(0x16, 0x1E, 0x2A), w * 0.55);
        return (Mix(Pal.Base, Color.FromRgb(0x12, 0x18, 0x22), w * 0.16),
                Color.FromArgb(0x66, e.R, e.G, e.B));
    }

    /// <summary>
    /// 「昨日未完成」胶囊和它的展开面板共用这一块玻璃：同一个函数、同一组不透明度，
    /// 才是同一块材质的上下两截。（以前面板单独写了 0.60/0.46，一对比就是两种亚克力）
    /// </summary>
    Border CarrySkin(Thickness padding)
        => Acrylic(14, _carryOpen ? 0.52 : 0.40, _carryOpen ? 0.34 : 0.24, padding);

    NoDragBorder CarryChip(List<Note> left)
    {
        int count = left.Count;
        var chip = new NoDragBorder
        {
            CornerRadius = new CornerRadius(14),
            Background = Brushes.Transparent,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Cursor = Cursors.Hand,
            ToolTip = "点一下挑选 · 拖到垃圾桶可忽略",
            RenderTransformOrigin = new Point(.5, .5),
            RenderTransform = new ScaleTransform(1, 1),
        };
        var skin = CarrySkin(new Thickness(11, 8, 9, 8));
        skin.Child = CarryVisual(count, _carryOpen);
        chip.Child = skin;

        chip.MouseEnter += (_, _) =>
        {
            if (!_grabbed) UI.Anim(chip, UIElement.OpacityProperty, 0.94, 120);
        };
        chip.MouseLeave += (_, _) =>
        {
            if (!_grabbed) UI.Anim(chip, UIElement.OpacityProperty, 1, 140);
        };

        WireCarryDrag(chip, left);
        return chip;
    }

    /// <summary>胶囊里的那行内容（时钟 + 文案 + 选择加入），胶囊本体和拖动时的浮层共用同一套。</summary>
    FrameworkElement CarryVisual(int count, bool open = false)
    {
        var inner = new Grid();
        inner.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        inner.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        inner.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var ico = UI.Icon("M12 3a9 9 0 1 0 0 18 9 9 0 0 0 0-18zM12 7.5v5l3 2", 14, new SolidColorBrush(Pal.Blue), 1.7);
        ico.VerticalAlignment = VerticalAlignment.Center;
        inner.Children.Add(ico);
        Grid.SetColumn(ico, 0);

        var txt = UI.T("昨日还有 " + count + " 项未完成", 13, new SolidColorBrush(Pal.Ink));
        txt.VerticalAlignment = VerticalAlignment.Center;
        txt.Margin = new Thickness(7, 0, 0, 0);
        txt.TextTrimming = TextTrimming.CharacterEllipsis;
        inner.Children.Add(txt);
        Grid.SetColumn(txt, 1);

        var hint = UI.T(open ? "收起" : "选择加入", 12, new SolidColorBrush(Pal.Ink));
        hint.VerticalAlignment = VerticalAlignment.Center;
        hint.Margin = new Thickness(6, 0, 4, 0);
        inner.Children.Add(hint);
        Grid.SetColumn(hint, 2);
        return inner;
    }

    // ================= 拖走：把这条提示"不管了" =================
    // 交互：按住往下一拖就"拎起来"（不再需要长按等待）→ 下方浮出小垃圾桶 → 松手在桶上就丢弃
    // （今天不再提醒），松手在别处则弹回原位。不移动、只是点一下仍是打开勾选面板。

    void WireCarryDrag(NoDragBorder chip, List<Note> left)
    {
        chip.MouseLeftButtonDown += (_, e) =>
        {
            CarryLog("down btn=" + e.ChangedButton + " grabbed=" + _grabbed);
            if (e.ChangedButton != MouseButton.Left || _grabbed) return;
            _pressArmed = true;
            _pressMoved = false;
            _pressLeft = left;
            _pressChip = chip;
            _pressFrom = e.GetPosition(this);
            // 捕获交给窗口自己：胶囊随时可能被重建，捕获挂在它身上会丢事件
            if (!IsMouseCaptured) CaptureMouse();
            e.Handled = true;
            // 按住/拖动期间把气泡提示关掉：它是个独立弹窗，会浮在卡片和垃圾桶上面（"层级错乱"就是它）
            ToolTipService.SetIsEnabled(chip, false);
        };
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_grabbed) { MoveCarryDrag(e.GetPosition(this)); return; }
        if (!_pressArmed) return;
        var p = e.GetPosition(this);
        if (_pressMoved) return;
        // 直接拖动：一动起来（超过 4 DIP，滤掉手抖）就拎起卡片，不用再等长按计时
        if (Math.Abs(p.X - _pressFrom.X) + Math.Abs(p.Y - _pressFrom.Y) <= 4) return;
        _pressMoved = true;
        _pressFrom = p;                 // 起手点对齐到这一刻，卡片不会先跳
        BeginCarryDrag(_pressChip, _pressLeft?.Count ?? 0);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (_grabbed) { EndCarryDrag(e.GetPosition(this)); return; }
        if (!_pressArmed) return;
        _pressArmed = false;
        if (IsMouseCaptured) ReleaseMouseCapture();
        if (_pressChip != null) ToolTipService.SetIsEnabled(_pressChip, true);
        // 没移动 = 单击：开/收勾选面板（点同一条胶囊就是收起）
        if (!_pressMoved && _pressLeft != null)
        {
            if (_carryOpen) { _carryOpen = false; _carrySel.Clear(); RefreshCarry(); }
            else OpenCarryPanel(_pressLeft);
        }
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        if (_grabbed) { CancelCarryDrag(); RestoreContent(); return; }
        if (_pressArmed) _pressArmed = false;
    }

    void RestoreContent()
    {
        if (_chipBar != null) UI.Anim(_chipBar, UIElement.OpacityProperty, 1, 150);
        DimContent(false);
        HideTrash(true);
    }

    void OpenCarryPanel(List<Note> left)
    {
        _carryOpen = true;
        _carrySel.Clear();
        for (int i = 0; i < left.Count; i++) _carrySel.Add(i);
        RefreshCarry();
    }

    void BeginCarryDrag(NoDragBorder chip, int count)
    {
        CarryLog($"begin armed={_pressArmed} overlay={_overlay != null} grabbed={_grabbed}");
        if (!_pressArmed || _overlay == null || _grabbed) return;
        _pressArmed = false;
        _grabbed = true;
        // 拎起来的那一刻把勾选面板收掉（不重建胶囊，正在拖的就是它）
        if (_carryOpen) { _carryOpen = false; _carrySel.Clear(); HideCarryPanel(); }
        _chipBar = chip;
        if (!IsMouseCaptured) CaptureMouse();
        FpsStart();

        var origin = chip.TranslatePoint(new Point(0, 0), Body);
        _ghostFrom = origin;
        _ghostWidth = chip.ActualWidth > 0 ? chip.ActualWidth : 250;
        _ghostHeight = chip.ActualHeight > 0 ? chip.ActualHeight : 34;

        // 外面套 24px 余量：投影要有地方画，BitmapCache 才不会把阴影裁掉；
        // 有了 BitmapCache，拖动时只是"平移一张已经栅格化的图"，不再每帧重算 22px 阴影（这就是卡顿的来源）
        const double Pad = 24;
        var ghost = new Border
        {
            Width = _ghostWidth + Pad * 2,
            Height = _ghostHeight + Pad * 2,
            Background = Brushes.Transparent,
            IsHitTestVisible = false,
            CacheMode = new BitmapCache(),
            Effect = GhostShadow(),
        };
        var skin = Acrylic(14, 0.50, 0.30, new Thickness(11, 8, 9, 8));
        skin.Margin = new Thickness(Pad);
        skin.Child = CarryVisual(count);
        ghost.Child = skin;

        _ghostTx = new TranslateTransform();
        // 抬起的手感照抄"拖动计划排序"那一套：透明淡入 + 从小长到 1.02 + 轻微倾斜，
        // 而不是一按就"啪"地弹出到 1.02（原来那一下就是"不丝滑"的来源）
        _ghostScale = new ScaleTransform(1, 1);
        _ghostRot = new RotateTransform(0);
        var tg = new TransformGroup();
        tg.Children.Add(_ghostScale);
        tg.Children.Add(_ghostRot);
        tg.Children.Add(_ghostTx);
        ghost.RenderTransform = tg;
        ghost.RenderTransformOrigin = new Point(.5, .5);
        ghost.Opacity = 0;
        _ghost = ghost;

        Canvas.SetLeft(ghost, origin.X - Pad);
        Canvas.SetTop(ghost, origin.Y - Pad);
        Panel.SetZIndex(ghost, 100);
        _overlay.Children.Add(ghost);

        UI.Anim(ghost, UIElement.OpacityProperty, 1, 80);
        var liftS = new DoubleAnimation(1.02, TimeSpan.FromMilliseconds(150)) { EasingFunction = UI.Ease };
        _ghostScale.BeginAnimation(ScaleTransform.ScaleXProperty, liftS);
        _ghostScale.BeginAnimation(ScaleTransform.ScaleYProperty, liftS.Clone());
        _ghostRot.BeginAnimation(RotateTransform.AngleProperty,
            new DoubleAnimation(0.55, TimeSpan.FromMilliseconds(170)) { EasingFunction = UI.Ease });

        // 跟手：鼠标位置只写进"目标位移"，真正的位移在渲染帧里朝目标收敛，
        // 这样 60~125Hz 的鼠标采样在 120/144Hz 屏上也是连续的（像拖动计划顺序那样顺）
        _targetGx = 0; _targetGy = 0;
        _lastCarryMs = 0;
        _carryFrameWatch = System.Diagnostics.Stopwatch.StartNew();
        HookCarryFrame(true);

        // 原位置留个"坑"：淡到 20%，松手没丢就淡回来
        UI.Anim(chip, UIElement.OpacityProperty, 0.2, 110);
        // 底下内容退到背景里，让"拎着的那张"和垃圾桶成为视觉焦点
        DimContent(true);

        ShowTrash();
    }

    // ---- 临时：拖动期间的帧率探针（只有 SHEERNOTE_CARRY_DEBUG=1 才开）----
    int _frames;
    System.Diagnostics.Stopwatch _fpsWatch;
    readonly System.Collections.Generic.List<double> _gaps = new();

    static bool CarryDebugOn => Environment.GetEnvironmentVariable("SHEERNOTE_CARRY_DEBUG") == "1";

    void FpsStart()
    {
        if (!CarryDebugOn) return;
        _frames = 0;
        _gaps.Clear();
        _fpsWatch = System.Diagnostics.Stopwatch.StartNew();
        CompositionTarget.Rendering += OnFpsFrame;
    }

    double _lastFrameMs = -1;

    void OnFpsFrame(object s, EventArgs e)
    {
        _frames++;
        if (_fpsWatch == null) return;
        double now = _fpsWatch.Elapsed.TotalMilliseconds;
        if (_lastFrameMs >= 0) _gaps.Add(now - _lastFrameMs);
        _lastFrameMs = now;
    }

    void FpsStop(string tag)
    {
        if (_fpsWatch == null) return;
        CompositionTarget.Rendering -= OnFpsFrame;
        long ms = _fpsWatch.ElapsedMilliseconds;
        _fpsWatch = null;
        _lastFrameMs = -1;
        string stat = "";
        if (_gaps.Count > 3)
        {
            var a = _gaps.ToArray();
            Array.Sort(a);
            double med = a[a.Length / 2], p95 = a[(int)(a.Length * 0.95)], max = a[a.Length - 1];
            stat = $" gap_med={med:F1} p95={p95:F1} max={max:F1} jitter>20ms={a.Count(v => v > 20)}";
        }
        CarryLog("fps[" + tag + "] frames=" + _frames + " ms=" + ms + " fps=" + (ms > 0 ? (_frames * 1000.0 / ms).ToString("F1") : "0") + stat);
        _gaps.Clear();
    }

    DropShadowEffect GhostShadow() => new DropShadowEffect
    {
        BlurRadius = 22, ShadowDepth = 3, Direction = 270, Opacity = .26, Color = Colors.Black,
    };

    void DimContent(bool dim)
    {
        if (_list != null)
        {
            UI.Anim(_list, UIElement.OpacityProperty, dim ? 0.32 : 1, dim ? 110 : 170);
            _list.IsHitTestVisible = !dim;
        }
    }

    void HookCarryFrame(bool on)
    {
        if (on == _carryFrameHooked) return;
        if (on) CompositionTarget.Rendering += OnCarryFrame;
        else CompositionTarget.Rendering -= OnCarryFrame;
        _carryFrameHooked = on;
    }

    /// <summary>每渲染帧把浮层朝鼠标目标收敛一点：轨迹连续，代价是约一帧（8ms）的跟随延迟。</summary>
    void OnCarryFrame(object s, EventArgs e)
    {
        if (!_grabbed || _ghostTx == null || _carryFrameWatch == null) return;
        double now = _carryFrameWatch.Elapsed.TotalMilliseconds;
        double dt = now - _lastCarryMs;
        _lastCarryMs = now;
        if (dt <= 0 || dt > 60) dt = 8;
        double dx = _targetGx - _ghostTx.X, dy = _targetGy - _ghostTx.Y;
        double dist = Math.Sqrt(dx * dx + dy * dy);
        if (dist > 24 || dist < 0.06)
        {
            // 甩得快的时候直接 1:1 贴住（不然会看到卡片拖在光标后面），
            // 只有慢速细微移动才做插值补帧，让轨迹连续
            _ghostTx.X = _targetGx;
            _ghostTx.Y = _targetGy;
            return;
        }
        double k = 1 - Math.Exp(-dt / 8.0);
        double cx = _ghostTx.X + dx * k;
        double cy = _ghostTx.Y + dy * k;
        if (Math.Abs(_targetGx - cx) < 0.06) cx = _targetGx;
        if (Math.Abs(_targetGy - cy) < 0.06) cy = _targetGy;
        _ghostTx.X = cx;
        _ghostTx.Y = cy;
    }

    void MoveCarryDrag(Point p)
    {
        if (_ghost == null) return;
        double gx = p.X - _pressFrom.X, gy = p.Y - _pressFrom.Y;
        // 贴边时允许卡片"出去一点点"（最多 35% 宽），但绝不能在起手瞬间把它推开：
        // 之前卡死在窗内 10px，这条胶囊左边就在 x=0，一拎起来会被瞬间右移 10px，手感就是"顿一下/跟不上"
        double overX = _ghostWidth * 0.35, overY = _ghostHeight * 0.45;
        double minX = -(_ghostFrom.X + overX);
        double maxX = Body.ActualWidth - _ghostFrom.X - _ghostWidth + overX;
        double minY = -(_ghostFrom.Y + overY);
        double maxY = Body.ActualHeight - _ghostFrom.Y - _ghostHeight + overY;
        if (maxX > minX) gx = Math.Max(minX, Math.Min(maxX, gx));
        if (maxY > minY) gy = Math.Max(minY, Math.Min(maxY, gy));
        _targetGx = gx;
        _targetGy = gy;
        if (CarryDebugOn && _moveTick++ % 8 == 0)
            CarryLog($"move p={p} from={_ghostFrom} target=({gx:F0},{gy:F0}) tr=({_ghostTx.X:F0},{_ghostTx.Y:F0}) over={TrashContains(p)}");

        bool over = TrashContains(p);
        if (over != _overTrash)
        {
            _overTrash = over;
            HighlightTrash(over);
        }
    }

    void EndCarryDrag(Point up)
    {
        _grabbed = false;
        HookCarryFrame(false);
        if (IsMouseCaptured) ReleaseMouseCapture();
        // 以松手这一刻的指针位置为准，避免"最后一次 MouseMove 没落在桶上"导致丢不掉
        bool over = TrashContains(up) || _overTrash;
        _overTrash = false;
        FpsStop("drop");
        CarryLog($"end up={up} over={over} gc={_trashCenter}");
        if (over) DropIntoTrash(); else FlyGhostBack();
    }

    void FlyGhostBack()
    {
        var ghost = _ghost;
        if (ghost == null) { RestoreChip(); return; }
        var tx = _ghostTx;
        var ax = new DoubleAnimation(0, TimeSpan.FromMilliseconds(200)) { EasingFunction = UI.Ease };
        var ay = new DoubleAnimation(0, TimeSpan.FromMilliseconds(200)) { EasingFunction = UI.Ease };
        ax.Completed += (_, _) =>
        {
            if (!ReferenceEquals(_ghost, ghost)) return;
            _overlay.Children.Remove(ghost);
            _ghost = null;
            RestoreChip();
        };
        // 先按当前偏移起跳，再动回 0，否则会从原位瞬移
        tx.BeginAnimation(TranslateTransform.XProperty, ax);
        tx.BeginAnimation(TranslateTransform.YProperty, ay);
        // 抬起时的放大/倾斜也一起收回原位，落回去才像"同一个东西被放回原处"
        if (_ghostScale != null)
        {
            var s = new DoubleAnimation(1, TimeSpan.FromMilliseconds(200)) { EasingFunction = UI.Ease };
            _ghostScale.BeginAnimation(ScaleTransform.ScaleXProperty, s);
            _ghostScale.BeginAnimation(ScaleTransform.ScaleYProperty, s.Clone());
        }
        _ghostRot?.BeginAnimation(RotateTransform.AngleProperty,
            new DoubleAnimation(0, TimeSpan.FromMilliseconds(200)) { EasingFunction = UI.Ease });
        HideTrash();
    }

    void RestoreChip()
    {
        if (_chipBar != null) UI.Anim(_chipBar, UIElement.OpacityProperty, 1, 150);
        DimContent(false);
    }

    void DropIntoTrash()
    {
        var ghost = _ghost;
        Point? target = null;
        if (_trashBox != null) target = _trashLocal;
        HideTrash();
        if (ghost != null && target.HasValue)
        {
            var t = target.Value;
            var tx = _ghostTx;
            var ax = new DoubleAnimation(t.X - _ghostFrom.X - _ghostWidth / 2, TimeSpan.FromMilliseconds(190)) { EasingFunction = UI.Ease };
            var ay = new DoubleAnimation(t.Y - _ghostFrom.Y - _ghostHeight / 2, TimeSpan.FromMilliseconds(190)) { EasingFunction = UI.Ease };
            tx.BeginAnimation(TranslateTransform.XProperty, ax);
            tx.BeginAnimation(TranslateTransform.YProperty, ay);
        }
        if (ghost != null)
        {
            if (_ghostScale != null)
            {
                var s = new DoubleAnimation(0.25, TimeSpan.FromMilliseconds(190)) { EasingFunction = UI.Ease };
                _ghostScale.BeginAnimation(ScaleTransform.ScaleXProperty, s);
                _ghostScale.BeginAnimation(ScaleTransform.ScaleYProperty, s.Clone());
            }
            _ghostRot?.BeginAnimation(RotateTransform.AngleProperty,
                new DoubleAnimation(0, TimeSpan.FromMilliseconds(190)) { EasingFunction = UI.Ease });
            UI.Anim(ghost, UIElement.OpacityProperty, 0, 180);

            var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                if (_overlay != null && ghost != null) _overlay.Children.Remove(ghost);
                if (ReferenceEquals(_ghost, ghost)) _ghost = null;
            };
            timer.Start();
        }

        DimContent(false);
        // 今天不再提醒（只对"今天"生效，换一天自然会重新出现）
        Store.Data.carrySkip = DayKey(_now);
        Persist();
        Render();
    }

    // ---------- 垃圾桶 ----------

    const double TrashW = 46, TrashH = 46;
    StackPanel _trashBox;
    Border _trashCircle;
    SolidColorBrush _trashIconBrush;
    ScaleTransform _trashScale;
    Point _trashCenter;                  // 垃圾桶圆心（窗口坐标），命中判定用
    Point _trashLocal;                   // 垃圾桶圆心（浮层坐标），飞入动画用
    SolidColorBrush _trashCap;           // "松手不管"标题笔刷
    int _moveTick;                       // 调试日志节流

    void ShowTrash()
    {
        if (_overlay == null) return;
        HideTrash(true);

        _trashCircle = new Border
        {
            Width = TrashW, Height = TrashH,
            CornerRadius = new CornerRadius(TrashW / 2),
            BorderThickness = new Thickness(1),
            BorderBrush = new SolidColorBrush(Color.FromArgb(Pal.Dark ? (byte)0x3E : (byte)0x6E, 0xFF, 0xFF, 0xFF)),
            Background = new SolidColorBrush(Color.FromArgb(
                Pal.Dark ? (byte)0xB0 : (byte)0x9A, Pal.Base.R, Pal.Base.G, Pal.Base.B)),
            Opacity = 0.96,
            Effect = new DropShadowEffect { BlurRadius = 18, ShadowDepth = 2, Direction = 270, Opacity = .22, Color = Colors.Black },
        };
        _trashIconBrush = new SolidColorBrush(Pal.Muted);
        var iconHost = new Grid();
        iconHost.Children.Add(UI.Icon(Ico.Trash, 20, _trashIconBrush, 1.7));
        _trashCircle.Child = iconHost;

        _trashCap = new SolidColorBrush(Pal.Muted);
        var cap = UI.T("松手不管", 10.5, _trashCap);
        cap.HorizontalAlignment = HorizontalAlignment.Center;
        cap.TextAlignment = TextAlignment.Center;
        cap.Margin = new Thickness(0, 5, 0, 0);

        _trashBox = new StackPanel { Orientation = Orientation.Vertical, Width = 96 };
        _trashBox.Children.Add(_trashCircle);
        _trashBox.Children.Add(cap);

        _trashScale = new ScaleTransform(0.8, 0.8);
        _trashBox.RenderTransform = _trashScale;
        _trashBox.RenderTransformOrigin = new Point(.5, .35);
        _trashBox.Opacity = 0;

        // 位置：横向居中、贴着底部输入框上方（这一块通常最空），但不高于胶囊下方 24
        double cx = Body.ActualWidth / 2 - 48;
        double y = Body.ActualHeight - 126;
        double minY = _ghostFrom.Y + _ghostHeight + 24;
        if (y < minY) y = minY;
        Canvas.SetLeft(_trashBox, Math.Max(6, cx));
        Canvas.SetTop(_trashBox, y);
        Panel.SetZIndex(_trashBox, 200);
        _overlay.Children.Add(_trashBox);
        // 刚加进画布时还没排版，TranslatePoint 拿不到真实位置，直接用刚设的 Canvas 坐标换算
        _trashLocal = new Point(Math.Max(6, cx) + TrashW / 2, y + TrashH / 2);
        _trashCenter = _overlay.TranslatePoint(_trashLocal, this);

        UI.Anim(_trashBox, UIElement.OpacityProperty, 1, 150);
        var s = new DoubleAnimation(1, TimeSpan.FromMilliseconds(220)) { EasingFunction = new BackEase { Amplitude = .35, EasingMode = EasingMode.EaseOut } };
        _trashScale.BeginAnimation(ScaleTransform.ScaleXProperty, s);
        _trashScale.BeginAnimation(ScaleTransform.ScaleYProperty, s.Clone());
    }

    void HideTrash(bool instant = false)
    {
        var box = _trashBox;
        _trashBox = null;
        _trashCircle = null;
        if (box == null || _overlay == null) return;
        if (instant) { _overlay.Children.Remove(box); return; }
        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(110));
        fade.Completed += (_, _) => _overlay.Children.Remove(box);
        box.BeginAnimation(UIElement.OpacityProperty, fade);
    }

    bool TrashContains(Point p)
    {
        if (_trashBox == null) return false;
        // 判定区比视觉略大一圈，便于"丢准"；p 是窗口坐标，圆心也存成窗口坐标
        double dx = p.X - _trashCenter.X, dy = p.Y - _trashCenter.Y;
        return dx * dx + dy * dy < 54 * 54;
    }

    void HighlightTrash(bool on)
    {
        if (_trashCircle == null) return;
        bool dark = Pal.Dark;
        // 层级：桶永远在"手里那张卡"之上（ZIndex 在这里钉死，不受添加顺序影响）
        if (_trashBox != null) Panel.SetZIndex(_trashBox, 200);
        if (_ghost != null) Panel.SetZIndex(_ghost, 100);

        // 高亮时只留一圈红环 + 红图标，中间透出手里那张卡 —— 这样"卡在下、桶在上"看得一清二楚，
        // 不会出现白底圆盘把卡片切掉一半的脏边
        UI.ColorTo((SolidColorBrush)_trashCircle.BorderBrush,
            on ? Color.FromArgb(0xF0, Pal.Hot.R, Pal.Hot.G, Pal.Hot.B)
               : Color.FromArgb(dark ? (byte)0x3E : (byte)0x6E, 0xFF, 0xFF, 0xFF), 120);
        _trashCircle.BorderThickness = new Thickness(on ? 2 : 1);
        if (_trashCircle.Background is SolidColorBrush bg)
            UI.ColorTo(bg, on ? Color.FromArgb(0xEC, 255, 245, 243)
                              : Color.FromArgb(dark ? (byte)0xB0 : (byte)0x9A, Pal.Base.R, Pal.Base.G, Pal.Base.B), 120);
        _trashCircle.Effect = on
            ? new DropShadowEffect { Color = Pal.Hot, ShadowDepth = 0, BlurRadius = 16, Opacity = .55 }
            : new DropShadowEffect { BlurRadius = 18, ShadowDepth = 2, Direction = 270, Opacity = .22, Color = Colors.Black };
        if (_trashIconBrush != null) UI.ColorTo(_trashIconBrush, on ? Pal.Hot : Pal.Muted, 120);
        if (_trashCap != null) UI.ColorTo(_trashCap, on ? Pal.Hot : Pal.Muted, 120);
        var target = on ? 1.18 : 1.0;
        var s = new DoubleAnimation(target, TimeSpan.FromMilliseconds(140)) { EasingFunction = UI.Ease };
        _trashScale.BeginAnimation(ScaleTransform.ScaleXProperty, s);
        _trashScale.BeginAnimation(ScaleTransform.ScaleYProperty, s.Clone());

        // 手里那张卡：缩一点、淡一点，并且临时去掉投影（投影会把红环压暗，看着像层级错乱）
        if (_ghostScale != null)
        {
            var g = new DoubleAnimation(on ? 0.94 : 1.02, TimeSpan.FromMilliseconds(140)) { EasingFunction = UI.Ease };
            _ghostScale.BeginAnimation(ScaleTransform.ScaleXProperty, g);
            _ghostScale.BeginAnimation(ScaleTransform.ScaleYProperty, g.Clone());
        }
        if (_ghost != null)
        {
            _ghost.Effect = on ? null : GhostShadow();
            UI.Anim(_ghost, UIElement.OpacityProperty, on ? 0.42 : 1.0, 130);
        }
    }

    Border CarryPanel(List<Note> left, double avail = 999, double width = 0)
    {
        var body = new StackPanel();
        var headRow = new Grid { Margin = new Thickness(0, 0, 0, 5) };
        headRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        headRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var head = UI.T("昨日未完成 · 勾选后加入今天", 12, new SolidColorBrush(Pal.Ink));
        head.VerticalAlignment = VerticalAlignment.Center;
        head.TextTrimming = TextTrimming.CharacterEllipsis;
        headRow.Children.Add(head);
        Grid.SetColumn(head, 0);

        var close = new Tap(Colors.Transparent, 8) { Width = 22, Height = 22, VerticalAlignment = VerticalAlignment.Center };
        var closeIcon = UI.Icon(Ico.Close, 11, new SolidColorBrush(Pal.Ink), 1.7);
        closeIcon.VerticalAlignment = VerticalAlignment.Center;
        closeIcon.HorizontalAlignment = HorizontalAlignment.Center;
        close.Child = closeIcon;
        close.Clicked += () => { _carryOpen = false; _carrySel.Clear(); RefreshCarry(); };
        headRow.Children.Add(close);
        Grid.SetColumn(close, 1);
        body.Children.Add(headRow);

        // 行区：不套 ScrollViewer（它会把命中吞掉，勾选圈就点不动了），
        // 自己做一个"视口 + 内部平移"的滚动：鼠标滚轮滚，右侧一条细指示条。
        const double HeadH = 27, FootH = 30, PadV = 17, RowH = 30;
        int fit = (int)Math.Floor((avail - PadV - HeadH - FootH) / RowH);
        fit = Math.Max(1, Math.Min(8, fit));
        int total = Math.Min(left.Count, 60);
        double viewH = Math.Min(total, fit) * RowH;
        double contentH = total * RowH;
        _carryViewH = viewH;
        _carryScrollMax = Math.Max(0, contentH - viewH);
        _carryScroll = Math.Max(0, Math.Min(_carryScroll, _carryScrollMax));
        _carryRaw = _carryScroll;

        var rowsHost = new Grid { Height = viewH, ClipToBounds = true };
        // 行区外面套一层 Canvas：Canvas 不按槽位裁剪子元素（Grid 会把超出槽位的部分"布局裁剪"掉，
        // 那样往上滚动时只有第一行会动，后面的行被提前剪没了）
        double innerW = Math.Max(80, width - 24);
        var box = new StackPanel { VerticalAlignment = VerticalAlignment.Top, Width = innerW };
        for (int i = 0; i < total; i++)
        {
            int idx = i;
            var row = new Grid { Height = 30 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            bool on = _carrySel.Contains(idx);
            var tick = new Tap(Colors.Transparent, 9)
            {
                Width = 18, Height = 18,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Left,
            };
            if (on)
            {
                tick.Background = new LinearGradientBrush(Pal.CheckFrom, Pal.CheckTo, new Point(0.2, 0), new Point(0.8, 1));
                tick.Child = UI.Icon(Ico.Check, 12, new SolidColorBrush(Pal.OnCheck), 2.5);
            }
            else
            {
                tick.BorderThickness = new Thickness(1.4);
                tick.BorderBrush = new SolidColorBrush(Pal.Muted);
            }
            tick.Clicked += () => { if (!_carrySel.Remove(idx)) _carrySel.Add(idx); RefreshCarry(); };
            row.Children.Add(tick);
            Grid.SetColumn(tick, 0);

            var t = UI.T(left[idx].text, 13, new SolidColorBrush(Pal.Ink));
            t.VerticalAlignment = VerticalAlignment.Center;
            t.Margin = new Thickness(8, 0, 0, 0);
            t.TextTrimming = TextTrimming.CharacterEllipsis;
            t.Cursor = Cursors.Hand;
            t.MouseLeftButtonDown += (_, e) => { if (!_carrySel.Remove(idx)) _carrySel.Add(idx); RefreshCarry(); e.Handled = true; };
            row.Children.Add(t);
            Grid.SetColumn(t, 1);

            box.Children.Add(row);
        }

        var rowsWrap = new Grid();
        if (_carryScrollMax <= 0) _carryScroll = 0;
        _carryRowsTx = new TranslateTransform(0, -_carryScroll);
        var scrollCanvas = new Canvas { Height = contentH, HorizontalAlignment = HorizontalAlignment.Left };
        Canvas.SetLeft(box, 0);
        Canvas.SetTop(box, 0);
        scrollCanvas.Children.Add(box);
        scrollCanvas.RenderTransform = _carryRowsTx;
        rowsHost.Children.Add(scrollCanvas);
        rowsWrap.Children.Add(rowsHost);

        // 细指示条：能滚的时候才出现（宽 3、圆角，按滚动比例上下走）
        // 3.3.27：平时透明，滚起来才淡入 —— 和列表那条同一套规则
        _carryBar = null;
        if (_carryScrollMax > 0)
        {
            _carryBar = new Border
            {
                Width = 3,
                CornerRadius = new CornerRadius(1.5),
                Background = new SolidColorBrush(Color.FromArgb(Pal.Dark ? (byte)0x55 : (byte)0x44, Pal.Ink.R, Pal.Ink.G, Pal.Ink.B)),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 0, -6, 0),
                IsHitTestVisible = false,
                Opacity = 0,          // 不滚就不显示
            };
            rowsWrap.Children.Add(_carryBar);
            UpdateCarryBar();
        }
        body.Children.Add(rowsWrap);

        // 底部：全选 / 加入所选
        var foot = new Grid { Margin = new Thickness(0, 6, 0, 0) };
        foot.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        foot.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        int n = _carrySel.Count;
        var all = new Tap(Colors.Transparent, 9) { Padding = new Thickness(6, 4, 6, 4), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left };
        all.Child = UI.T(n == left.Count ? "全不选" : "全选", 12, new SolidColorBrush(Pal.Ink));
        all.Clicked += () =>
        {
            if (_carrySel.Count == left.Count) _carrySel.Clear();
            else for (int i = 0; i < left.Count; i++) _carrySel.Add(i);
            RefreshCarry();
        };
        foot.Children.Add(all);
        Grid.SetColumn(all, 0);

        var go = new Tap(Color.FromArgb(0x26, Pal.Blue.R, Pal.Blue.G, Pal.Blue.B), 10)
        {
            Padding = new Thickness(11, 5, 11, 5),
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        go.Child = UI.T(n > 0 ? "加入今天 " + n : "加入今天", 12, new SolidColorBrush(Pal.Blue), 600);
        go.Clicked += () => AddCarry(left);
        foot.Children.Add(go);
        Grid.SetColumn(go, 1);

        body.Children.Add(foot);

        // 和上面的胶囊用同一块玻璃（CarrySkin）。这里不能再挂 DropShadowEffect：
        // 投影是画在这层 50% 透明玻璃"背后"的，会直接透上来把面板内部压暗 8~9 个色阶
        // （实测 0% 通透度：胶囊 236、面板 227），面板看着就比胶囊"厚/实"——这就是肉眼那点差异的真因。
        // 面板和胶囊之间本来就有 6px 间距 + 各自 1px 亮边，足够分开，不需要靠投影。
        var card = CarrySkin(new Thickness(12, 9, 12, 8));
        card.Child = body;
        return card;
    }

    /// <summary>面板行区滚轮滚动（不依赖 ScrollViewer：自己平移 + 细指示条）。</summary>
    void ScrollCarry(double dy)
    {
        if (_carryScrollMax <= 0.5 || _carryRowsTx == null) return;
        // 累计连续位移，但对齐到整行：这样视口里永远是完整的几行，不会露出半行
        _carryRaw = Math.Max(0, Math.Min(_carryScrollMax, _carryRaw + dy));
        double next = Math.Max(0, Math.Min(_carryScrollMax, Math.Round(_carryRaw / 30.0) * 30.0));
        if (Math.Abs(next - _carryScroll) < 0.4) return;
        _carryScroll = next;
        _carryRowsTx.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(-_carryScroll, TimeSpan.FromMilliseconds(110)) { EasingFunction = UI.Ease });
        UpdateCarryBar();
        BumpCarryBar();
    }

    /// <summary>3.3.27：面板细条平时不显示，滚起来 180ms 淡入，停手 0.9s 淡出。</summary>
    void BumpCarryBar()
    {
        if (_carryBar == null) return;
        UI.Anim(_carryBar, UIElement.OpacityProperty, 1, 180);
        if (_carryBarIdle == null)
        {
            _carryBarIdle = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
            _carryBarIdle.Tick += (_, _) =>
            {
                _carryBarIdle.Stop();
                if (_carryBar != null) UI.Anim(_carryBar, UIElement.OpacityProperty, 0, 280);
            };
        }
        _carryBarIdle.Stop();
        _carryBarIdle.Start();
    }

    void UpdateCarryBar()
    {
        if (_carryBar == null) return;
        double vh = _carryViewH, ch = _carryViewH + _carryScrollMax;
        if (vh <= 0 || ch <= 0) return;
        double h = Math.Max(18, vh * vh / ch);
        _carryBar.Height = h;
        double k = _carryScrollMax > 0 ? _carryScroll / _carryScrollMax : 0;
        _carryBar.Margin = new Thickness(0, (vh - h) * k, -6, 0);
    }

    void AddCarry(List<Note> left)
    {
        var cur = Edit(_sel);
        var yList = Read(_sel.AddDays(-1));
        int added = 0;
        foreach (int i in _carrySel.OrderBy(x => x))
        {
            if (i < 0 || i >= left.Count) continue;
            var src = left[i];
            if(!yList.Remove(src))continue;
            cur.Add(src);
            added++;
        }
        _carryOpen = false;
        _carrySel.Clear();
        if (added > 0)
        {
            Persist();
            Render();
            if (_list != null) _list.ScrollToTop();
        }
        else RefreshCarry();
    }

    FrameworkElement BuildForm()
    {
        var inner = new Grid();
        inner.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        inner.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        inner.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var plus = UI.Icon(Ico.Plus, 16, new SolidColorBrush(Pal.Ink), 1.7);
        plus.VerticalAlignment = VerticalAlignment.Center;
        plus.Margin = new Thickness(0, 0, 7, 0);
        inner.Children.Add(plus);
        Grid.SetColumn(plus, 0);

        var host = new Grid { VerticalAlignment = VerticalAlignment.Center };
        _input = new TextBox
        {
            FontFamily = UI.UiFont,
            FontSize = 16,
            Foreground = new SolidColorBrush(Pal.Ink),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(0),
            CaretBrush = new SolidColorBrush(Pal.Ink),
            SelectionBrush = new SolidColorBrush(Pal.Blue),
            MaxLength=32768,
            VerticalContentAlignment = VerticalAlignment.Center,
        };
        // 3.3.21：占位符原先 16px Muted，比其他字都灰一档；用户要求跟输入文字同一支白
        _placeholder = UI.T("添加计划…", 15, Pal.B(Palette.Mix(Pal.Ink,Pal.Muted,.58)));
        _placeholder.VerticalAlignment = VerticalAlignment.Center;
        _placeholder.IsHitTestVisible = false;
        host.Children.Add(_input);
        host.Children.Add(_placeholder);
        inner.Children.Add(host);
        Grid.SetColumn(host, 1);

        var enter = new Tap(Pal.Hover, 12) { Width = 22, Height = 28, VerticalAlignment = VerticalAlignment.Center, ToolTip = "添加计划（Enter）" };
        enter.Child = UI.Icon(Ico.Enter, 16, new SolidColorBrush(Pal.Ink), 1.7);
        enter.Clicked += AddFromInput;
        inner.Children.Add(enter);
        Grid.SetColumn(enter, 2);

        var shell = new NoDragBorder
        {
            // 3.3.5：和计划行同一套尺寸（高 44、圆角 22），一整列看过去才是同一个"胶囊家族"
            MinHeight = 44,
            CornerRadius = new CornerRadius(22),
            BorderThickness = new Thickness(1),
            BorderBrush = UI.Edge(Pal.Dark, Pal.Dark ? 0.85 : 1.0),
            Background = Pal.Pill(0x1C),
            Padding = new Thickness(12,4,9,4),
            Child = inner,
            Margin = new Thickness(0, 0, 0, 0),
        };
        // 4.1.23：回到原版常驻 —— 这一行就是布局里普普通通的一行（Auto 高），
        // 一直在、一直能点；不再归零高度、不再挂抽屉层、不再由热区决定能不能看见。
        // 4.1.21 的"胶囊跟计划行左右对齐"留着：仍按行的 -7 DIP 边距铺，一整列同宽。
        double hIn = 0;
        try { if (_list != null) hIn = _list.Margin.Left; } catch { }
        shell.Margin = new Thickness(hIn, 0, hIn, 0);
        _formShell = new Grid { Margin = new Thickness(0, 10, 0, 0) };
        _formShell.Background = new SolidColorBrush(Colors.Transparent);
        _formShell.Children.Add(shell);
        _input.TextChanged+=(_,_)=>_placeholder.Visibility=_input.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
        var entry=_input;
        _draftDay=DayKey(_sel);
        Writing.Setup(entry,shell,enter,Pal,"添加计划",AddFromInput);
        entry.TextChanged+=(_,_)=>{
            if(!_loadingDraft&&ReferenceEquals(entry,_input)) Store.Draft(_draftDay,entry.Text);
        };
        LoadDraft();
        ApplyForm();
        return _formShell;
    }

    Tap _prevTap,_nextTap;
    readonly Dictionary<string,int> _carets=new();
    bool _loadingDraft;
    string _draftDay;
    internal string SelectedDay=>DayKey(_sel);
    void LoadDraft()
    {
        _loadingDraft=true;
        if(_draftDay!=null&&_input.Text.Length>0)_carets[_draftDay]=_input.CaretIndex;
        _draftDay=DayKey(_sel);
        _input.Text=Store.Data.drafts.GetValueOrDefault(_draftDay)??"";
        _input.CaretIndex=Math.Min(_input.Text.Length,_carets.GetValueOrDefault(_draftDay,_input.Text.Length));
        _placeholder.Text=_sel.Date==DateTime.Today?"添加计划…":_sel.ToString("M月d日")+" · 添加计划…";
        _loadingDraft=false;
    }
    internal void ReloadData()
    {
        _list.Data=Store.Data;
        _list.ClearSel();
        ClosePanel(false);
        ApplyMemoName();LoadDraft();Render();
    }
    internal void Jump(DateTime date,int id)
    {
        ClosePanel(false);
        if(_folded&&date.Date!=_sel.Date){Store.Data.folded=_folded=false;PaintFold();Store.Touch(false);}
        Choose(date);_list.Reveal(id);
    }


    void BuildPanel()
    {
        _panel = new SettingsPanel(Pal);
        _panel.LibraryRequested+=()=>{ClosePanel(false);_app.OpenLibrary(2);};
        _panel.ThemeToggled += on => _app.SwitchTheme(on);
        // 通透度一改，胶囊/面板这块内层玻璃也要跟着变（不然浅色拉到 0% 它会整块消失）
        // 3.3.16：亚克力底色板有自己的阶梯通透度（acrylicAlpha），不碰玻璃那个 alpha。
        _panel.AlphaChanged += v =>
        {
            if (Palette.Acrylic)
            {
                Store.Data.acrylicAlpha = Palette.SnapAcrylic(v);
                Palette.AcrylicAlpha = Store.Data.acrylicAlpha;
            }
            else Store.Data.alpha = v;
            RefreshGlass();
            RestyleCarrySkins();
            _panel.WindowAlpha = Store.Data.alpha;
            _panel.ApplySkin();
            _app.RefreshMemoSkin();
        };
        _panel.AlphaCommitted += _ => Persist();
        _panel.BlurChanged += v => { Store.Data.blur = v; RefreshGlass(); _panel.ApplySkin(); _app.RefreshMemoSkin(); };
        _panel.BlurCommitted += _ => Persist();
        _panel.CardAlphaChanged += v => { Store.Data.cardAlpha = v; Palette.CardAlpha = v; _list.RefreshCardSkin(); _app.RefreshMemoSkin(); };
        _panel.CardAlphaCommitted += _ => Persist();
        _panel.PanelAlphaChanged += v => { Store.Data.panelAlpha = v; };
        _panel.PanelAlphaCommitted += _ => Persist();
        _panel.DeskClicked += () =>
        {
            Store.Data.mainMode = Store.Data.mainMode == "bottom" ? "normal" : "bottom";
            ApplyMode();
            _panel.Sync(Store.Data, Store.Data.mainMode);
            Persist();
        };
        _panel.CarryToggled += on => { Store.Data.carry = on; Store.Data.lastCarry=null; Rollover(); Persist(); Render(); };
        // 4.1.2：动效三档。存在 notes.json 里，重启照旧。
        _panel.MotionChanged += lv => { UI.Motion = lv; Store.Data.motion = lv; Store.Touch(); };
        // 3.4：随手记名称（窗口标题 / 主窗口那颗入口都跟着改）
        _panel.MemoTitleChanged += v =>
        {
            Store.Data.memoTitle = string.IsNullOrWhiteSpace(v) ? null : v.Trim();
            ApplyMemoName();
            _app.RefreshMemoName();
            Persist();
        };
        // 3.3.15：白 / 黑 / 红 / 绿 / 蓝 / 黄 / 紫 = 换成一块同色的亚克力实心板（不透壁纸）。
        // 这是和上面"深/浅色玻璃"并列的第二套材质，不是给玻璃叠一层色。
        _panel.AccentPicked += key =>
        {
            if (Palette.IsAcrylic(key))
            {
                // 3.3.17：自定义色（"#RRGGBB"）和七个预设走同一条路，只是多记一笔 —— 
                // 下次打开取色页要从这个颜色接着调，而不是回到默认蓝。
                if (Palette.IsCustom(key)) Store.Data.customHex = key;
                _app.SwitchAccent(key);   // 会重建界面，面板自己会同步
            }
            Persist();
        };
        _panel.HorizontalAlignment = HorizontalAlignment.Right;
        _panel.VerticalAlignment = VerticalAlignment.Top;
        _panel.Margin = new Thickness(0, 33, -5, 0);
        _panel.Visibility = _panelOpen ? Visibility.Visible : Visibility.Collapsed;
        Body.Children.Add(_panel);
        _panel.Sync(Store.Data, Store.Data.mainMode);
    }

    void BuildNotice()
    {
        var txt = new TextBlock { Foreground = Brushes.White, FontFamily = UI.UiFont, FontSize = 13, TextWrapping = TextWrapping.Wrap };
        _notice = new Border
        {
            Background = new SolidColorBrush(Palette.C("8a2434")),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(14, 11, 14, 11),
            Margin = new Thickness(-4, 0, -4, 47),
            VerticalAlignment = VerticalAlignment.Bottom,
            Visibility = Visibility.Collapsed,
            Child = txt,
        };
        Body.Children.Add(_notice);
    }

    // ================= 数据 =================

    static string DayKey(DateTime d) => SheerNote.Store.Key(d);

    List<Note> Read(DateTime d) => Store.Data.tasks.TryGetValue(DayKey(d), out var l) ? l : Empty;

    List<Note> Edit(DateTime d)
    {
        var k = DayKey(d);
        if (!Store.Data.tasks.TryGetValue(k, out var l)) { l = new List<Note>(); Store.Data.tasks[k] = l; }
        return l;
    }

    void Persist() { Store.Touch(); }

    void Rollover()
    {
        Store.CarryForward(_now);
    }

    void AddFromInput()
    {
        var text = (_input.Text ?? "").Trim();
        if (text.Length == 0) return;
        // 新计划一律排到末尾（按你添加的先后顺序往下长），不再插到第一条前面
        var added=new Note(text);
        Edit(_sel).Add(added);
        _input.Text = "";
        _input.Focus();
        _carets.Remove(_draftDay);
        Persist();
        Render();
        // 排到末尾了，列表跟到底部才看得见刚加的那条（等这一轮布局做完再滚）
        _list.Reveal(added.uid,false);
    }

    // ---------- 年月选择浮层（3.4.3） ----------

    /// <summary>鼠标位置换算成屏幕坐标（物理像素）。窗口还没挂上可视化树时会抛，退回窗口内坐标。</summary>
    Point Screen(System.Windows.Input.MouseEventArgs e)
    {
        try { return PointToScreen(e.GetPosition(this)); }
        catch { return e.GetPosition(this); }
    }

    // ---------- 滚轮调年 / 调月（4.0.3） ----------

    /// <summary>标题里的一颗小胶囊：点一下进入"用滚轮调它"的状态，再点一次退出。</summary>
    Border Seg(TextBlock text, int mode, string tip)
    {
        var seg = new Border
        {
            Child = text,
            Padding = new Thickness(SegPadX, 1, SegPadX, 1),
            Margin = new Thickness(0, 0, 2, 0),
            CornerRadius = new CornerRadius(9),
            BorderThickness = new Thickness(1.5),
            BorderBrush = Brushes.Transparent,
            Background = Brushes.Transparent,
            Cursor = Cursors.Hand,
            ToolTip = tip,
        };
        // 标题这片同时是"拖窗口"的把手：只有"按下→松开几乎没位移、窗口也没挪过"才算点击。
        // 判点击不能用窗口内坐标 —— 拖窗口时窗口跟着鼠标走，指针相对窗口几乎没动。
        seg.MouseLeftButtonDown += (_, e) =>
        {
            _h1Down = Screen(e);
            _h1Win = new Point(Left, Top);
        };
        seg.MouseLeftButtonUp += (_, e) =>
        {
            var down = _h1Down;
            var win = _h1Win;
            _h1Down = null;
            _h1Win = null;
            if (!down.HasValue || !win.HasValue) return;
            if (Math.Abs(Left - win.Value.X) > 0.5 || Math.Abs(Top - win.Value.Y) > 0.5) return;   // 窗口挪过 = 在拖
            var up = Screen(e);
            if (Math.Abs(up.X - down.Value.X) > 10 || Math.Abs(up.Y - down.Value.Y) > 10) return;   // 10 物理像素内才算点
            if (_folded) return;                                                                   // 折叠态标题是"12月26日"，没有年可选
            ToggleDatePanel(mode);
            e.Handled = true;
        };
        return seg;
    }

    // ---------- 日期滚轮卡片（4.0.4） ----------

    void BuildDatePanel()
    {
        _datePanel = new DatePanel(Pal);
        _datePanel.HorizontalAlignment = HorizontalAlignment.Left;
        _datePanel.VerticalAlignment = VerticalAlignment.Top;
        _datePanel.Visibility = Visibility.Collapsed;
        _datePanel.Picked += (y, m) =>
        {
            if (_datePanel == null) return;
            ApplyMonth(y, m);
        };
        // 卡片里点了「月」那颗标签：标题的高亮跟着换（_dateMode 是"现在正在调哪一列"）
        _datePanel.ModeChanged += m =>
        {
            if (!_dateOpen) return;
            _dateMode = m;
            PaintDateChips();
        };
        Body.Children.Add(_datePanel);
    }

    /// <summary>点「年」/「月」：同一颗再点一次收起，换一颗就地切到另一列。</summary>
    void ToggleDatePanel(int mode)
    {
        if (_datePanel == null) return;
        if (_dateOpen && _dateMode == mode) { CloseDatePanel(true); return; }
        // 设置面板和日期卡片是同一块地方的两种浮层，同时出现会打架 —— 开一个就收另一个
        if (_panelOpen) ClosePanel(true);
        _dateMode = mode;
        _dateOpen = true;
        PlaceDatePanel();
        _datePanel.Open(mode, _sel.Year, _sel.Month, Store.Data.alpha, Store.Data.blur, Store.Data.panelAlpha);
        _datePanel.Visibility = Visibility.Visible;
        _datePanel.ApplySkin();
        AnimateDatePanelOpen();
        PaintDateChips();
    }

    /// <summary>把卡片摆到标题那颗胶囊的正下方（横向对齐它，左右夹在窗口内）。</summary>
    void PlaceDatePanel()
    {
        if (_datePanel == null || !_dateOpen) return;
        var target = _dateMode == 2 ? (FrameworkElement)_mSeg : _ySeg;
        if (target == null) return;
        double availW = Body.ActualWidth > 0 ? Body.ActualWidth : ActualWidth;
        double w = Math.Min(DatePanel.PreferW, Math.Max(160, availW - 6));
        _datePanel.Width = w;

        double cx = 0, top = 36;
        try
        {
            var p0 = target.TranslatePoint(new Point(0, 0), Body);
            var p1 = target.TranslatePoint(new Point(target.ActualWidth, target.ActualHeight), Body);
            cx = (p0.X + p1.X) / 2;
            top = p1.Y + 6;
        }
        catch { }
        double left = Math.Clamp(cx - w / 2, 0, Math.Max(0, availW - w));

        // 卡片比窗口还高时把上沿再抬一点，别让下半截被卡片圆的裁剪切掉
        double needH = _datePanel.ActualHeight > 0 ? _datePanel.ActualHeight : 240;
        double maxTop = Math.Max(0, (Body.ActualHeight > 0 ? Body.ActualHeight : ActualHeight) - needH - 2);
        if (top > maxTop) top = maxTop;

        _datePanel.Margin = new Thickness(left, top, 0, 0);
        _dateAnchorX = cx - left;    // 弹起动画的缩放原点（横向对齐胶囊中心）
    }

    double _dateAnchorX;

    /// <summary>从日期旁边弹起（横向对胶囊中心为原点）。</summary>
    /// <summary>4.2.2：节奏并到素日 2.0 那一档 —— 0.96 → 1 + 上方 2px、190ms 弹性。
    /// 以前自己写了一套 0.96 → 1.012 → 1 跨 220ms 的关键帧，回弹靠多插一帧，
    /// 和色板 / 设置面板 / 昨日面板的"弹性曲线"不是同一支，凑在一起就觉得日期卡慢半拍。</summary>
    void AnimateDatePanelOpen()
    {
        if (_datePanel == null) return;
        double w = Math.Max(1, _datePanel.Width);
        if (!UI.MotionOn)
        {
            _datePanel.RenderTransform = null;
            _datePanel.Opacity = 1;
            return;
        }
        UI.PopIn(_datePanel, .96, -2, UI.Dur.Pop, new Point(Math.Clamp(_dateAnchorX / w, 0, 1), 0));
    }

    void CloseDatePanel(bool animated)
    {
        _dateOpen = false;
        PaintDateChips();
        if (_datePanel == null) return;
        if (!animated || !UI.MotionOn || _datePanel.Visibility != Visibility.Visible)
        {
            _datePanel.BeginAnimation(OpacityProperty, null);
            _datePanel.Visibility = Visibility.Collapsed;
            _datePanel.RenderTransform = null;
            _datePanel.Opacity = 1;
            return;
        }
        double w = Math.Max(1, _datePanel.Width);
        _datePanel.RenderTransformOrigin = new Point(Math.Clamp(_dateAnchorX / w, 0, 1), 0);
        UI.PopOut(_datePanel, () =>
        {
            if (_datePanel == null) return;
            if (!_dateOpen) _datePanel.Visibility = Visibility.Collapsed;
        }, UI.Dur.PopOut, .98, -1);
    }

    /// <summary>4.2.2：把一块底色的变化做成渐变（笔刷只建一次，之后一直改它的颜色）。</summary>
    static void WashTo(Border b, Color c)
    {
        if (b == null) return;
        if (b.Background is SolidColorBrush sb && !sb.IsFrozen) UI.ColorTo(sb, c, UI.Dur.State);
        else b.Background = new SolidColorBrush(c);
    }

    /// <summary>卡片开着时，标题上正在调的那颗铺一层淡蓝（不描边，描边会像输入框焦点框）。</summary>
    void PaintDateChips()
    {
        if (_ySeg == null || _mSeg == null) return;
        var washColor = Color.FromArgb(Pal.Dark ? (byte)0x2A : (byte)0x16, Pal.Blue.R, Pal.Blue.G, Pal.Blue.B);
        bool y = _dateOpen && _dateMode == 1, m = _dateOpen && _dateMode == 2;
        _ySeg.BorderBrush = Brushes.Transparent;
        _mSeg.BorderBrush = Brushes.Transparent;
        // 4.2.2：淡蓝改成 160ms 渐变（原来直接换一支笔刷，是硬切 —— 开卡片那一下"啪"地亮起来）
        WashTo(_ySeg, y ? washColor : Colors.Transparent);
        WashTo(_mSeg, m ? washColor : Colors.Transparent);
        _ySeg.ToolTip = y ? "收起年份滚轮" : "点开年份滚轮";
        _mSeg.ToolTip = m ? "收起月份滚轮" : "点开月份滚轮";
    }

    /// <summary>从年月卡片（或标题滚轮）跳过去之后，把卡片上的滚轮同步成新的年月。</summary>
    void SyncDatePanel()
    {
        if (!_dateOpen || _datePanel == null) return;
        _datePanel.Sync(_sel.Year, _sel.Month);
    }

    /// <summary>跳到指定年月的同一天（日号保留；31 号落到 2 月会自己收成 28/29，不会越界）。</summary>
    void ApplyMonth(int year, int month)
    {
        int dim = DateTime.DaysInMonth(year, month);
        Choose(new DateTime(year, month, Math.Min(_sel.Day, dim)));
    }

    void Choose(DateTime d)
    {
        _list?._editingRow?.CommitEdit();
        if (d.Date!=_sel.Date) { _app.HideMarkFor(_list); _list?.ClearSel(); }
        _sel = d.Date;
        Render();
        if (_list != null)
        {
            _list.ScrollToTop();
            // 4.1.2：键盘翻日不做动画（UI.T 在键盘输入时给 0ms）—— 键盘要的是即时
            if(UI.MotionOn)_list.BeginAnimation(OpacityProperty, new DoubleAnimation(.45, 1, UI.T(180, UI.KeyboardNav)) { EasingFunction = UI.Ease });
        }
    }

    void Shift(int i)
    {
        // 用 AddMonths 跨年，别自己算 month（12+1=13 会直接抛 DateTime 越界，这就是之前点了没反应/闪退的根）
        var first = new DateTime(_sel.Year, _sel.Month, 1).AddMonths(i);
        int dim = DateTime.DaysInMonth(first.Year, first.Month);
        Choose(new DateTime(first.Year, first.Month, Math.Min(_sel.Day, dim)));
    }

    void ApplyFold(bool animate = false)
    {
        PaintFold(!animate);
        Render();
        if (animate) AnimateFold(_folded);
    }

    /// <summary>
    /// 展开 / 收起日历的连续动画：日历那一格的高度从"实际高"收到 0（或反过来），
    /// 同时里面的内容做 1 → 0.94 的纵向缩放与淡出。只改高度会像"被刀切掉"，
    /// 加上这一点缩放才像"整块收起来了"。
    /// </summary>
    void AnimateFold(bool toFolded)
    {
        if (_calWrap == null) return;
        if (!UI.MotionOn) { PaintFold(); return; }

        if (toFolded)
        {
            double from = _calWrap.ActualHeight;
            if (from <= 0) { PaintFold(); return; }
            _calNatural = from;
            _folding = true;
            _calWrap.Height = from;
            var a = new DoubleAnimation(0, TimeSpan.FromMilliseconds(230))
            { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut } };
            a.Completed += (_, _) =>
            {
                _folding = false;
                _calWrap.BeginAnimation(FrameworkElement.HeightProperty, null);
                PaintFold();
            };
            _calWrap.BeginAnimation(FrameworkElement.HeightProperty, a);
            if (_calScale != null)
                UI.Anim(_calScale, ScaleTransform.ScaleYProperty, 0.94, 230, new CubicEase { EasingMode = EasingMode.EaseInOut });
            UI.Anim(_calWrap, OpacityProperty, 0, 200);
        }
        else
        {
            _folding = true;
            _calWrap.Visibility = Visibility.Visible;
            _calWrap.BeginAnimation(FrameworkElement.HeightProperty, null);
            _calWrap.Height = double.NaN;
            _calWrap.Opacity = 0;
            if (_calScale != null) _calScale.ScaleY = 0.94;
            // 先按"自然高度"量一次（这个月的周数可能和上个月不同），再从这个高度往回长
            _calWrap.Measure(new Size(Body.ActualWidth > 0 ? Body.ActualWidth : ActualWidth, double.PositiveInfinity));
            double target = _calWrap.DesiredSize.Height;
            if (target <= 0) target = _calNatural;
            if (target <= 0) { _folding = false; PaintFold(); return; }
            _calWrap.Height = 0;
            var a = new DoubleAnimation(target, TimeSpan.FromMilliseconds(260))
            { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            a.Completed += (_, _) =>
            {
                _folding = false;
                _calWrap.BeginAnimation(FrameworkElement.HeightProperty, null);
                _calWrap.Height = double.NaN;
            };
            _calWrap.BeginAnimation(FrameworkElement.HeightProperty, a);
            if (_calScale != null) UI.Anim(_calScale, ScaleTransform.ScaleYProperty, 1, 280, UI.Ease);
            UI.Anim(_calWrap, OpacityProperty, 1, 200);
        }
    }

    /// <summary>
    /// 只把折叠状态画到控件上：箭头朝向、日历/今天/翻月的显隐、提示语。
    /// 不碰数据、不重排整个窗口，所以 BuildUI 重建控件之后可以直接补一刀。
    /// hard = false 时不动日历那一格的显隐/高度（正在做收起/展开的动画，交给动画收尾）。
    /// </summary>
    void PaintFold(bool hard = true)
    {
        if (_calWrap == null) return;
        if (hard && !_folding)
        {
            _calWrap.BeginAnimation(FrameworkElement.HeightProperty, null);
            _calWrap.Height = double.NaN;
            _calWrap.Opacity = 1;
            _calWrap.Visibility = _folded ? Visibility.Collapsed : Visibility.Visible;
            if (_calScale != null) { _calScale.ScaleX = 1; _calScale.ScaleY = 1; }
        }
        if(_prevTap!=null)_prevTap.ToolTip=_folded?"前一天":"上个月";
        if(_nextTap!=null)_nextTap.ToolTip=_folded?"后一天":"下个月";
        if(_today!=null)_today.Visibility=Visibility.Visible;
        if(_nav!=null)_nav.Visibility=Visibility.Visible;
        if (_fold != null)
        {
            _fold.ToolTip = _folded ? "展开日历" : "折叠日历";
            // 3.3.24：折叠箭头原来还是 Muted 灰（3.3.21 那轮改白漏掉了它），现在跟整排图标同一个白
            _fold.Child = UI.Icon(_folded ? "M6 9l6 6 6-6" : Ico.Up, 18, new SolidColorBrush(Pal.Ink), 1.7);
        }
    }

    void Render()
    {
        if (_days == null) return;
        if(_input!=null && _draftDay!=DayKey(_sel))LoadDraft();
        if(_list!=null)_list.FoldedPlan=_folded;
        DrawCalendar();

        var items = Read(_sel);
        int done = items.Count(n => n.done);
        if (_num != null) _num.Text = done + " / " + items.Count;
        _ring?.Set(items.Count == 0 ? 0 : (double)done / items.Count);

        bool isToday = DayKey(_sel) == DayKey(_now);
        if (_h2 != null) _h2.Text = isToday ? "今日计划" : "每日计划";
        if (_date != null) _date.Text = _folded ? "" : (_sel.Month + "月" + _sel.Day + "日 · 周" + WeekText(_sel));
        if (_h1 != null) FitTitle();

        if(_list!=null)_list.PreviewLines=_folded?3:2;
        _list?.SetItems(Edit(_sel));ApplyForm();
        RefreshCarry();
        if (_dateOpen) SyncDatePanel();
    }

    /// <summary>
    /// 3.3.23：标题"年"和"月"永远同一个字号，一起按窗口宽度挑能放下的最大一档。
    /// 4.0.3：挑档时量的是**固定模板**「8888年 12月」而不是当前这一个月 ——
    /// 以前按真实文本量宽，12月比1月宽两格，点上一个月标题就自己跳大一档（用户看到的"字号会变"）。
    /// 现在只要窗口不改宽度，字号就钉死不动。
    /// </summary>
    static readonly double[] TitleSteps = { 27, 25, 23, 21, 19, 18, 17, 16, 15, 14, 13 };

    void BuildTitle(double size)
    {
        if (_h1 == null || _h1m == null) return;
        var ink = new SolidColorBrush(Pal.Ink);
        _h1.Inlines.Clear();
        _h1m.Inlines.Clear();
        if (_folded)
        {
            // 折叠态：标题只剩"12月26日 周五"，两颗胶囊一起收起（点它也没年月可调）
            _h1.Inlines.Add(new Run(_sel.Month + "月" + _sel.Day + "日 周" + WeekText(_sel))
            {
                FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = ink,
            });
            _mSeg.Visibility = Visibility.Collapsed;
            return;
        }
        _mSeg.Visibility = Visibility.Visible;
        _h1.Text = _sel.Year + "年";
        _h1m.Text = _sel.Month + "月";
        _h1.FontSize = size;
        _h1m.FontSize = size;
        _h1.Foreground = ink;
        _h1m.Foreground = ink;
        // 年、月之间的空隙跟着字号走（原来是一个"  "两个空格，约 0.30 em）
        _mSeg.Margin = new Thickness(size * 0.30, 0, 2, 0);
    }

    /// <summary>两颗标题胶囊左右各留这么宽的内缩（量字号时要把它算进去，否则最后那个字会被切掉）。</summary>
    const double SegPadX = 5;

    /// <summary>按字体量一段字的宽度（用于"按模板挑字号"，和当前月份的字形无关）。</summary>
    double TextW(string text, double size)
    {
        var dpi = 96.0;
        try { dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip * 96.0; } catch { }
        var ft = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface(UI.UiFont, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal),
            size, Brushes.Black, dpi / 96.0);
        return ft.WidthIncludingTrailingWhitespace;
    }

    void FitTitle()
    {
        if (_h1 == null || _h1Host == null) return;
        if (_folded) { BuildTitle(16.5); return; }

        double avail = _h1Host.ActualWidth;
        if (avail < 40) { BuildTitle(TitleSteps[0]); return; }   // 还没布局好，先按大号排

        double pick = TitleSteps[TitleSteps.Length - 1];
        foreach (var s in TitleSteps)
        {
            pick = s;
            // 用最宽的模板量：四个数字的年份 + 两位数的月份，任何真实月份都不会比它宽。
            // 再加上两颗胶囊的左右内缩（4 段 SegPadX）、年月之间的空隙、两颗的右外边距与 4 的余量。
            if (TextW("8888年", s) + s * 0.30 + TextW("12月", s) + 4 * SegPadX + 10 <= avail - 2) break;
        }
        BuildTitle(pick);
    }

    /// <summary>只刷新计数与日历上的小圆点，不重建列表（勾选时保住动画）。</summary>
    void RefreshCounts()
    {
        var items = Read(_sel);
        int done = items.Count(n => n.done);
        if (_num != null) _num.Text = done + " / " + items.Count;
        _ring?.Set(items.Count == 0 ? 0 : (double)done / items.Count);
        DrawCalendar();
    }

    static string WeekText(DateTime d) => "日一二三四五六"[(int)d.DayOfWeek].ToString();

    void DrawCalendar()
    {
        double size = ActualHeight > 0 && ActualHeight < 620 ? 28 : 32;
        double fs = size >= 35 ? 15 : 14;

        var first = new DateTime(_sel.Year, _sel.Month, 1);
        int offset = (((int)first.DayOfWeek) + 6) % 7;
        int dim = DateTime.DaysInMonth(_sel.Year, _sel.Month);
        int cells = (int)Math.Ceiling((offset + dim) / 7.0) * 7;
        int rows = cells / 7;
        if(rows==6&&size==28)size=25;

        _days.Children.Clear();
        _days.RowDefinitions.Clear();
        for (int i = 0; i < rows; i++)
            _days.RowDefinitions.Add(new RowDefinition { Height = new GridLength(size + 2) });

        for (int i = 0; i < cells; i++)
        {
            var d = first.AddDays(i - offset);
            bool isToday = d.Date == _now.Date;
            bool active = d.Date == _sel.Date;
            bool todo = Read(d).Any(n => !n.done);
            bool finished=!todo&&Read(d).Count>0;

            // 3.3.23：非本月日期仍是白墨，但压到 75% —— 用户要"能和本月分开"。
            // 原来的 .58 是压到一半以下、肉眼就是灰；75% 只是轻轻退一层，仍然不是灰。
            bool outMonth = d.Month != _sel.Month;

            // 3.3.22：非本月日期也走白墨（原 Muted）—— 用户要求整片日历一个白
            var numBrush = active ? new SolidColorBrush(Pal.OnSel) : new SolidColorBrush(Pal.Ink);
            var cell = new Tap(Colors.Transparent, size / 2)
            {
                Width = size,
                Height = size,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = DayKey(d) + (todo ? " 有未完成计划" : finished?" 计划已全部完成":""),
            };

            var inner = new Grid();
            // 3.3.22：非本月的日子也按同一个白出图。原来这里还有一道 num.Opacity = .58，
            // 是它把"上月末/下月初"压成了灰（截图里那个 30 就是被压过的），现在一并去掉。
            // 3.3.22：非本月的日子也按同一个白出图；3.3.23 起再加一道 75% 退层，
            // 让月初/月末的那几格能看出来"不属于这个月"，但不会像 .58 那样发灰。
            var num = UI.T(d.Day.ToString(), fs, numBrush, 500);
            num.HorizontalAlignment = HorizontalAlignment.Center;
            num.VerticalAlignment = VerticalAlignment.Center;
            if (outMonth && !active) num.Opacity = 0.75;
            inner.Children.Add(num);

            if (todo)
            {
                var dot = new Ellipse
                {
                    Width = 3,
                    Height = 3,
                    VerticalAlignment = VerticalAlignment.Bottom,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 0, 0, 3.5),
                    Fill = active ? new SolidColorBrush(Pal.OnSel) : new SolidColorBrush(Pal.Blue),
                };
                inner.Children.Add(dot);
            }
            else if(finished){
                var tick=UI.Icon(Ico.Check,9,Pal.B(active?Pal.OnSel:Pal.Blue),3);
                tick.HorizontalAlignment=HorizontalAlignment.Center;
                tick.VerticalAlignment=VerticalAlignment.Bottom;
                tick.Margin=new Thickness(0,0,0,-1);
                inner.Children.Add(tick);
            }

            if (active)
            {
                // 3.3.10：选中日不再挂 DropShadowEffect。
                // Effect 的绘制范围被限制在"元素自身矩形 + 模糊半径"里，外面那圈光就成了一个
                // 带方角的晕盒子（用户截的图三就是这个），而且 Effect 会把里面的数字一起糊一遍，
                // "25" 的字边是软的。现在改成三层平面：一颗纯圆的接触阴影 + 一块干净的渐变胶囊
                // + 一层只压上半截的竖向内光，文字不经过任何 Effect，边缘是硬的。
                cell.Background = Brushes.Transparent;
                cell.BorderThickness = new Thickness(0);

                var stage = new Grid { IsHitTestVisible = false };

                var seat = new Ellipse
                {
                    Width = size + 7,
                    Height = size + 7,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 2.5, 0, 0),
                    IsHitTestVisible = false,
                };
                var seatBrush = new RadialGradientBrush
                {
                    MappingMode = BrushMappingMode.RelativeToBoundingBox,
                    Center = new Point(.5, .5),
                    GradientOrigin = new Point(.5, .5),
                    RadiusX = .5,
                    RadiusY = .5,
                };
                seatBrush.GradientStops.Add(new GradientStop(
                    Color.FromArgb(Pal.Dark ? (byte)0x3E : (byte)0x24, Pal.Seat.R, Pal.Seat.G, Pal.Seat.B), 0.52));
                seatBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, Pal.Seat.R, Pal.Seat.G, Pal.Seat.B), 1));
                seat.Fill = seatBrush;

                var bubble = new Border
                {
                    Width = size,
                    Height = size,
                    CornerRadius = new CornerRadius(size / 2),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    IsHitTestVisible = false,
                    Background = new LinearGradientBrush(Pal.SelTop, Pal.SelBottom,
                        new Point(.5, 0), new Point(.5, 1)),
                };

                // 只在上面 58% 收住的竖向内光：横向完全一致，不是斜光带
                var sheenBrush = new LinearGradientBrush { StartPoint = new Point(.5, 0), EndPoint = new Point(.5, 1) };
                sheenBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0x42, 255, 255, 255), 0));
                sheenBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0x10, 255, 255, 255), 0.34));
                sheenBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 255, 255, 255), 0.58));
                var sheen = new Border
                {
                    Width = size,
                    Height = size,
                    CornerRadius = new CornerRadius(size / 2),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    IsHitTestVisible = false,
                    Background = sheenBrush,
                };

                stage.Children.Add(seat);
                stage.Children.Add(bubble);
                stage.Children.Add(sheen);
                stage.Children.Add(inner);
                cell.Child = stage;
            }
            else
            {
                cell.Child = inner;
                if (isToday)
                {
                    cell.BorderThickness = new Thickness(1.5);
                    cell.BorderBrush = new SolidColorBrush(Pal.Blue);
                    num.Foreground = new SolidColorBrush(Pal.Blue);
                }
            }

            cell.Clicked += () => Choose(d);
            _days.Children.Add(cell);
            Grid.SetColumn(cell, i % 7);
            Grid.SetRow(cell, i / 7);
        }
    }

    // ================= 交互 =================

    void ToggleLock()
    {
        Store.Data.mainLock = !Store.Data.mainLock;
        SyncButtons();
        Persist();
    }

    void TogglePin()
    {
        var d = Store.Data;
        if (d.mainMode != "top") d.mainPrevious = d.mainMode ?? "normal";
        d.mainMode = d.mainMode == "top"
            ? (string.IsNullOrEmpty(d.mainPrevious) ? "normal" : d.mainPrevious)
            : "top";
        ApplyMode();
        Persist();
    }

    void TogglePanel()
    {
        _panelOpen = !_panelOpen;
        if (_panel == null) return;
        if (!_panelOpen) { ClosePanel(true); return; }
        // 4.1.5：三层玻璃不许同时在场 —— 设置面板开的时候先收掉资料库和计划管理。
        // 图一那种"日历 + 资料库 + 计划管理"叠在一起，每层都在透出下面那层的字，什么都读不出来。
        _app.CloseAuxForSettings();
        // 日期卡片和设置面板在同一块地方，开一个就收另一个
        if (_dateOpen) CloseDatePanel(true);
        // 4.0.5：先把"起点"写好再显示 —— 以前是先 Visibility=Visible，再在 Loaded 优先级里补
        // 缩放/透明度，中间至少有一帧是"全尺寸不透明的整块板"，就是用户看到的那下闪。
        // 4.2.2：起点改成素日 2.0 浮层那一档（0.96 + 上方 2px、190ms 弹性），
        // 不再是"从齿轮那一点 0.12 长成 1"—— 那一版像充气，和别处的浮层不是一套语言。
        _panel.BeginAnimation(OpacityProperty, null);
        _panel.Opacity = 0;
        // 缩放原点固定成面板右上角（齿轮就在那外侧），位置恒定
        _panel.RenderTransformOrigin = new Point(1, 0);
        _panel.RenderTransform = new ScaleTransform(.96, .96);
        _panel.Visibility = Visibility.Visible;
        _panel.Sync(Store.Data, Store.Data.mainMode);
        _panel.FitTo(Body.ActualHeight - 37);
        OpenPanelAnimated();
    }

    /// <summary>
    /// 4.0.4：设置面板从齿轮那一侧长出来（共享元素转场的"出发地"）。
    /// 4.2.2：幅度收到素日 2.0 那一档 —— 0.96 → 1、同时从上方 2px 落位、190ms 弹性；
    /// 以前是 0.12 → 1.008 → 1 跨 240ms，像充气，和色板 / 日期卡 / 昨日面板不是一套语言。
    /// 缩放到 0.12 那一版每帧都要重画整块玻璃，得挂 BitmapCache 才不掉帧；现在只有 4% 的差，
    /// 缓存连同收尾摘缓存的那段一并去掉，少一层状态。
    /// </summary>
    void OpenPanelAnimated()
    {
        if (_panel == null) return;
        if (!UI.MotionOn)
        {
            _panel.BeginAnimation(OpacityProperty, null);
            _panel.CacheMode = null;
            _panel.RenderTransform = null;
            _panel.Opacity = 1;
            return;
        }
        _panel.CacheMode = null;
        UI.PopIn(_panel, .96, -2, UI.Dur.Pop, new Point(1, 0));
    }

    /// <summary>关设置面板：animated = true 时先缩回齿轮那儿再隐藏。</summary>
    /// <summary>4.1.5：外面（资料库 / 计划管理）要开的时候，把设置面板先收掉 —— 一层一层玻璃叠起来互相透字。</summary>
    internal void CloseSettings()
    {
        if (_panelOpen) ClosePanel(false);
    }

    /// <summary>4.1.9：设置面板现在是否展开（「添加计划」悬浮露头要问这一句）。</summary>
    internal bool PanelOpen => _panelOpen;

    void ClosePanel(bool animated)
    {
        _panelOpen = false;
        if (_panel == null) return;
        if (!animated || !UI.MotionOn || _panel.Visibility != Visibility.Visible)
        {
            _panel.BeginAnimation(OpacityProperty, null);
            _panel.CacheMode = null;
            _panel.RenderTransform = null;
            _panel.Opacity = 1;
            _panel.Visibility = Visibility.Collapsed;
            return;
        }
        var st = _panel.RenderTransform as ScaleTransform ?? new ScaleTransform(1, 1);
        _panel.RenderTransform = st;
        // 4.2.2：收起和别处同一支 PopOut —— 130ms、缩到 0.98、往上收 1px，落地再隐藏
        UI.PopOut(_panel, () =>
        {
            if (_panel == null) return;
            if (!_panelOpen) _panel.Visibility = Visibility.Collapsed;
        }, UI.Dur.PopOut, .98, -1);
    }

    void SyncButtons()
    {
        // 3.3.21：未激活时也用白墨（原先是 Muted #b9cde8，整排图标里就这两个显得发灰、像禁用）。
        // 激活（已锁定 / 已置顶）仍然是强调蓝，跟"今天"胶囊、勾选圈一套。
        if (_lock != null){
            _lock.Child = UI.Icon(Store.Data.mainLock ? Ico.Lock : Ico.Unlock, 16,
                new SolidColorBrush(Store.Data.mainLock ? Pal.Blue : Pal.Ink), 1.7);
            // 4.2.1：走 SetBase，别直接换 Background —— 换了那支笔刷，这颗按钮开着的状态下就再也不会亮
            _lock.SetBase(Store.Data.mainLock ? Pal.Field : Colors.Transparent);
            _lock.ToolTip=Store.Data.mainLock?"解除位置锁定":"锁定位置与大小";
        }
        if (_pin != null)
        {
            bool top = Store.Data.mainMode == "top";
            _pin.ToolTip=top?"取消置顶":Store.Data.mainMode=="bottom"?"当前固定在底层 · 点击置顶":"置顶显示";
            _pin.Child = UI.Icon(Ico.Pin, 16, new SolidColorBrush(top ? Pal.Blue : Pal.Ink), 1.7);
            _pin.SetBase(top ? Pal.Field : Colors.Transparent);
        }
    }

    public void ApplyMode()
    {
        Topmost = Store.Data.mainMode == "top";
        if (Store.Data.mainMode == "bottom") Native.SendToBottom(this);
        SyncButtons();
    }

    /// <summary>
    /// 4.1.0：键盘地图。分层退出 + 列表/日历/全局各一组，规则写死在这里：
    ///   Esc 逐层退（日期卡 → 设置面板 → 清选中），编辑态的 Esc 归行自己（放弃修改）；
    ///   ↑↓ 走列表、←→ 走日历那一天、PgUp/PgDn 翻月、T 回今天；
    ///   Space 切完成、Delete 移回收站、Ctrl+A 全选、Ctrl+M 随手记。
    /// 输入框正在编辑时除了 Ctrl+S 一律不接管 —— 否则打字的键会被窗口吃掉。
    /// </summary>
    void OnKey(object sender, KeyEventArgs e)
    {
        bool editing = Keyboard.FocusedElement is System.Windows.Controls.Primitives.TextBoxBase;
        bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
        bool alt = (Keyboard.Modifiers & ModifierKeys.Alt) != 0;

        // 中文输入法开着的时候，WPF 会把按键报成 Key.ImeProcessed，真正的键在 ImeProcessedKey 里。
        // 不认这一步，整套快捷键在中文输入法下等于不存在（这是 4.1.0 实测踩到的坑）。
        var key = e.Key == Key.ImeProcessed ? e.ImeProcessedKey
                : e.Key == Key.System ? e.SystemKey : e.Key;

        if (key == Key.Escape)
        {
            if (editing) return;                       // 行内的 Esc = 放弃本次修改
            if (_list != null && _list.CloseTintIfOpen()) { e.Handled = true; return; }   // 4.1.1：色板先收
            if (_dateOpen) { CloseDatePanel(true); e.Handled = true; return; }
            if (_panelOpen) { ClosePanel(true); e.Handled = true; return; }
            if (_list != null && _list.HasSelection) { _list.ClearSel(); e.Handled = true; }
            return;
        }
        if (key == Key.S && ctrl) { Store.Flush(); e.Handled = true; return; }
        if (editing || alt) return;
        if (key == Key.M && ctrl) { _app.OpenMemo(); e.Handled = true; return; }
        if (key == Key.A && ctrl) { _list?.SelectAll(); e.Handled = true; return; }
        if (ctrl) return;                              // 其余 Ctrl 组合交给 Workspace / 各窗口

        switch (key)
        {
            case Key.Up:
            case Key.Down:
                if (_list != null && _list.MoveSelectionBy(key == Key.Down ? 1 : -1)) e.Handled = true;
                break;
            case Key.Left:
            case Key.Right:
                if (_dateOpen) break;                  // 卡片开着时左右键归滚轮卡片
                Choose(_sel.AddDays(key == Key.Right ? 1 : -1));
                e.Handled = true;
                break;
            case Key.PageUp: Shift(-1); e.Handled = true; break;
            case Key.PageDown: Shift(1); e.Handled = true; break;
            case Key.T: Choose(_now); e.Handled = true; break;
            case Key.C:                                   // 4.1.1：改色（Enter 是改字、Space 是完成，改色另给一颗）
                if (_list != null && _list.OpenTintForSelection()) e.Handled = true;
                break;
            case Key.Delete:
                if (_list != null && _list.DeleteSelected() > 0) e.Handled = true;
                break;
            case Key.Space:
                if (Keyboard.FocusedElement is Tap) break;   // 焦点在按钮上时 Space 是"按下这个按钮"
                if (_list != null && _list.HasSelection) { _list.ToggleDoneSelected(); e.Handled = true; }
                break;
        }
    }

    /// <summary>点击源是否落在某个输入框里（4.1.0 焦点交接用）。</summary>
    static bool InsideTextBox(DependencyObject src)
    {
        while (src != null)
        {
            if (src is System.Windows.Controls.Primitives.TextBoxBase) return true;
            src = src is Visual or System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(src)
                : LogicalTreeHelper.GetParent(src);
        }
        return false;
    }

    public void RefreshTheme()
    {
        ApplyPalette(_app.CurrentPalette);
        ApplyMode();
        Render();
    }

    public void UpdateNow()
    {
        var d = DateTime.Today;
        if (d.Date == _now.Date) return;
        bool follow = DayKey(_sel) == DayKey(_now);
        _now = d;
        if (follow) _sel = d;
        Rollover();
        Persist();
        Render();
    }

    public void ResetPosition()
    {
        var b = System.Windows.Forms.Screen.PrimaryScreen.WorkingArea;
        Width = 332; Height = 546;
        Left = b.Left + b.Width - 332 - 40;
        Top = b.Top + 100;
        Persist();
    }
}


