using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace SheerNote;

/// <summary>“···”设置面板。整块是一层亚克力玻璃，透明度由面板自己的滑块控制。</summary>
public sealed class SettingsPanel : Border
{
    readonly Palette _pal;
    readonly GlassSurface _glass = new();
    readonly Grid _root = new();
    readonly Border _rim = new();     // 虹彩内描边
    readonly Tap _theme;
    readonly MiniSlider _alpha;
    readonly MiniSlider _blur;
    readonly MiniSlider _card;
    readonly MiniSlider _panelA;
    readonly TextBlock _alphaOut;
    readonly TextBlock _blurOut;
    readonly TextBlock _cardOut;
    readonly TextBlock _panelOut;
    readonly Tap _desk;
    readonly MiniSwitch _carry;
    readonly List<(string key, Border ring, Border dot)> _chips = new();
    FrameworkElement _alphaRow, _blurRow;
    // 3.4：随手记名称（就地输入）
    TextBox _memoName;
    bool _syncing;
    // 3.4.6：名称框只有在"鼠标点进来"之后才允许拿键盘焦点。
    // 原来面板一打开，WPF 会把焦点自动派给视觉树里第一个可聚焦元素（就是这个名称框），
    // 于是那条竖光标一直闪 —— 看着像"随时处于编辑态"。
    bool _nameByClick;

    // ---- 3.3.17：自定义取色（第八个色点） ----
    // 面板有两页：主页（和以前一模一样）和取色页。不另开窗口 —— 取色页就住在这块面板里，
    // 整块材质、投影、命中区域都沿用面板自己的那套，不会多出一块"游离的小窗"。
    readonly StackPanel _main = new();
    readonly StackPanel _picker = new();
    Border _swatch;
    TextBlock _swatchText;
    MiniSlider _hue, _sat, _val;
    TextBlock _hueOut, _satOut, _valOut;
    Border _goFill;
    TextBlock _goText;
    Border _customRing, _customDot;
    bool _pickerOpen;

    double _panelAlpha = 55;
    double _winAlpha = 83;
    double _blurPx = 24;

    public event Action<bool> ThemeToggled;
    public event Action<double> AlphaChanged;
    public event Action<double> AlphaCommitted;
    public event Action<double> BlurChanged;
    public event Action<double> BlurCommitted;
    public event Action<double> CardAlphaChanged;
    public event Action<double> CardAlphaCommitted;
    public event Action<double> PanelAlphaChanged;
    public event Action<double> PanelAlphaCommitted;
    public event Action DeskClicked;
    public event Action<bool> CarryToggled;
    /// <summary>4.1.2：动效档位（2 完整 / 1 精简 / 0 关闭）。</summary>
    public event Action<int> MotionChanged;
    List<Tap> _motionChips = new();

    /// <summary>三档胶囊的选中态：选中 = 蓝底 0x2E + 蓝字，未选 = 透明底 + 墨色 72%。</summary>
    static void SetMotionChips(List<Tap> chips, Palette pal, int level)
    {
        for (int i = 0; i < chips.Count; i++)
        {
            int lv = 2 - i;
            bool on = lv == level;
            // 4.2.2：两处都改过来 ——
            // ① 底色走 SetBase：直接赋 Background 会顶掉 Tap 内部那支悬停笔刷，选中的那一档从此不再亮
            // （和 4.2.1 修的 Lock / Pin / 今天胶囊是同一个坑）；
            // ② 底色与文字色都改成 160ms 渐变，点完是"这一档亮起来"，不是"啪一下换了班"；
            // ③ 悬停色也跟着档位走：选中的那颗悬停再亮一档蓝，没选中的给一层淡白 ——
            //    以前这三颗的悬停色是"全透明"，鼠标压上去正好把选中的蓝色擦掉。
            var wash = Color.FromArgb(0x2E, pal.Blue.R, pal.Blue.G, pal.Blue.B);
            var washHot = Color.FromArgb(0x46, pal.Blue.R, pal.Blue.G, pal.Blue.B);
            var faint = pal.Dark ? Color.FromArgb(0x1E, 255, 255, 255) : Color.FromArgb(0x14, 0x1B, 0x31, 0x57);
            chips[i].SetHover(on ? washHot : faint);
            chips[i].SetBase(on ? wash : Colors.Transparent);
            if (chips[i].Child is TextBlock t)
            {
                var want = on ? pal.Blue : Color.FromArgb(0xB8, pal.Ink.R, pal.Ink.G, pal.Ink.B);
                if (t.Foreground is SolidColorBrush tb && !tb.IsFrozen) UI.ColorTo(tb, want, UI.Dur.State);
                else t.Foreground = new SolidColorBrush(want);
                t.FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal;
            }
        }
    }

    /// <summary>外部（设置面板显示时）同步一次档位高亮。</summary>
    public void SyncMotion() => SetMotionChips(_motionChips, _pal, UI.Motion);
    /// <summary>3.4：随手记名称改了（空 = 回默认"随手记"）。</summary>
    public event Action<string> MemoTitleChanged;

    /// <summary>点了七色里的某一个：white / black / red / green / blue / yellow / purple。</summary>
    public event Action<string> AccentPicked;


    /// <summary>窗口玻璃当前的通透度（面板底色要跟它同材质，所以得同步）。</summary>
    public double WindowAlpha
    {
        set => _winAlpha = Math.Max(0, Math.Min(100, value));
    }

    /// <summary>设置面板自身的通透度（0 = 接近白卡，100 = 几乎全透）。</summary>
    public double PanelAlpha
    {
        get => _panelAlpha;
        set => _panelAlpha = Math.Max(0, Math.Min(100, value));
    }

    public event Action LibraryRequested;
    public SettingsPanel(Palette pal)
    {
        _pal = pal;
        Width = 252;
        CornerRadius = new CornerRadius(28);
        BorderThickness = new Thickness(0);
        Background = Brushes.Transparent;
        // 3.3.2：投影只留一层黑色软影。
        // 之前这里是"深色用 pal.Glow（蓝紫）、浅色用 #081e38"的彩色投影，34 的模糊半径
        // 铺在面板四周，看上去就是"面板外面套了一圈发光"，也就是用户说的"周边这圈泛光不自然"。
        // 3.3.13：Direction 270 + ShadowDepth 6 等于"只往下打"，于是下沿糊出一道
        // 48 级的深灰带、两侧 24 级、上边只有 7 级 —— 面板看着像压在一块脏影子上。
        // 现在改成"几乎居中"的软影：深度只留 1~3 DIP 的向下偏，模糊 18~26，
        // 四边都有影、下沿略重，峰值 13~20 级，比窗口自己那圈（15 级）略强一点点。
        Effect = new System.Windows.Media.Effects.DropShadowEffect
        {
            Color = Colors.Black,
            BlurRadius = 22,
            ShadowDepth = 1,
            Direction = 270,
            Opacity = pal.Dark ? 0.55 : 0.09,
            RenderingBias = System.Windows.Media.Effects.RenderingBias.Performance,
        };

        _main.Margin = new Thickness(16, 15, 16, 15);
        // 只有一圈细描边收边。3.3.2 起面板只留两层：1px 白边 + 1px 虹彩边，
        // 不再叠第三道 _rim（三道同心的亮边叠在一起，看上去就是一圈发光的边）。
        _rim.BorderThickness = new Thickness(1);
        _rim.BorderBrush = new SolidColorBrush(Color.FromArgb(pal.Dark ? (byte)0x3A : (byte)0x6A, 255, 255, 255));
        _rim.CornerRadius = new CornerRadius(27);
        _rim.IsHitTestVisible = false;

        _root.Children.Add(_glass);   // 玻璃底板（不吃命中，点击照旧落到控件上）
        _root.Children.Add(_main);
        _root.Children.Add(BuildPicker());
        _root.Children.Add(_rim);
        Child = _root;

        SizeChanged += (_, _) => { ApplyClip(); ApplySkin(); };
        IsVisibleChanged += (_, e) =>
        {
            if ((bool)e.NewValue) { ApplyClip(); ApplySkin(); TakeQuietFocus(); }
            else
            {
                // 收起时把这条"点进来的许可"清掉，下次打开又是安静态
                _nameByClick = false;
                if (_memoName != null && _memoName.IsKeyboardFocusWithin) System.Windows.Input.Keyboard.ClearFocus();
            }
        };

        // 3.4.6：面板自己可以吃焦点（只为了把焦点从名称框那里收回来，不显示任何焦点框）
        Focusable = true;
        FocusVisualStyle = null;

        // 主题
        _theme = new Tap(Colors.Transparent, 8)
        {
            Padding = new Thickness(0, 4, 0, 4),
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        _theme.Clicked += () => ThemeToggled?.Invoke(!_pal.Dark);
        _theme.ToolTip = "两套材质：深/浅色玻璃会透出壁纸，七色是亚克力板（不透壁纸）。点这一行在深浅玻璃之间切换。";
        _main.Children.Add(_theme);

        // 3.3.15：这一排不再是"给玻璃叠色"，而是**换材质** ——
        // 点了哪一个，整窗就从液态玻璃切成一块同色的亚克力实心板（不透壁纸）。
        // 所以点"深/浅色玻璃"是回到玻璃，点这七个是进亚克力，两排各管一套逻辑。
        _main.Children.Add(BuildColors());

        // 通透度
        _alphaRow = BuildSliderRow("通透度", 0, 100, 83, out _alpha, out _alphaOut, "alpha");
        _main.Children.Add(_alphaRow);
        // 模糊
        _blurRow = BuildSliderRow("模糊半径", 0, 48, 24, out _blur, out _blurOut, "blur");
        _main.Children.Add(_blurRow);
        // 拖动卡片（单独的亚克力通透度，不影响窗口玻璃）
        _main.Children.Add(BuildSliderRow("拖动卡片", 0, 100, 20, out _card, out _cardOut, "card"));
        // 这块设置面板自己的透明度
        _main.Children.Add(BuildSliderRow("面板透明度", 0, 100, 55, out _panelA, out _panelOut, "panel"));

        // 桌面底层
        _desk = new Tap(Colors.Transparent, 8)
        {
            Padding = new Thickness(0, 4, 0, 4),
            Margin = new Thickness(0, 9, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        _desk.Clicked += () => DeskClicked?.Invoke();
        _desk.ToolTip = "把窗口钉在所有窗口的最底层：不挡工作，鼠标点到的地方直接落到下面那个窗口。";
        _main.Children.Add(_desk);

        // 顺延
        var carryRow = new Grid { Margin = new Thickness(0, 10, 0, 0) };
        carryRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        carryRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var carryLbl = UI.T("昨日未完成计划自动顺延", 13.5, new SolidColorBrush(pal.Ink));
        carryLbl.VerticalAlignment = VerticalAlignment.Center;
        carryLbl.ToolTip = "昨天没做完的计划，第二天开机/刷新时自动带到今天（做完的留在昨天）。";
        carryRow.Children.Add(carryLbl);
        _carry = new MiniSwitch { VerticalAlignment = VerticalAlignment.Center };
        _carry.Apply(pal);
        _carry.Toggled += on => CarryToggled?.Invoke(on);
        carryRow.Children.Add(_carry);
        Grid.SetColumn(_carry, 1);

        var sep = new Border
        {
            Height = 1,
            Background = new SolidColorBrush(pal.Line),
            Margin = new Thickness(0, 12, 0, 0),
        };
        _main.Children.Add(sep);
        _main.Children.Add(carryRow);

        // 4.1.2：动效三档（完整 / 精简 / 关闭）—— 一天几十次的动作本来就没动画，
        // 这一档管的是面板、日期卡、拖动落位这些"偶发"动效；关掉后它们全部瞬时。
        var motionRow = new Grid { Margin = new Thickness(0, 12, 0, 0) };
        motionRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        motionRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var motionLbl = UI.T("动效", 13.5, new SolidColorBrush(pal.Ink));
        motionLbl.VerticalAlignment = VerticalAlignment.Center;
        motionLbl.ToolTip = "完整：弹性与缩放都有。精简：只留位移和淡入淡出。关闭：一切瞬时（键盘操作本来就即时）。";
        motionRow.Children.Add(motionLbl);

        var chips = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var chipTaps = new List<Tap>();
        string[] names = { "完整", "精简", "关闭" };
        for (int i = 0; i < 3; i++)
        {
            int level = 2 - i;                       // 完整=2 精简=1 关闭=0
            var tb = UI.T(names[i], 12, new SolidColorBrush(pal.Ink));
            var chip = new Tap(Colors.Transparent, 9)
            {
                Padding = new Thickness(9, 4, 9, 4),
                Margin = new Thickness(i == 0 ? 0 : 4, 0, 0, 0),
                Child = tb,
                ToolTip = names[i] + "动效",
            };
            chip.Clicked += () => { SetMotionChips(chipTaps, pal, level); MotionChanged?.Invoke(level); };
            chipTaps.Add(chip);
            chips.Children.Add(chip);
        }
        motionRow.Children.Add(chips);
        Grid.SetColumn(chips, 1);
        _main.Children.Add(motionRow);
        _motionChips = chipTaps;
        SetMotionChips(chipTaps, pal, UI.Motion);

        // 3.4：随手记名称
        var nameRow = new Grid { Margin = new Thickness(0, 12, 0, 0) };
        nameRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        nameRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var nameLbl = UI.T("随手记名称", 13.5, new SolidColorBrush(pal.Ink));
        nameLbl.VerticalAlignment = VerticalAlignment.Center;
        nameLbl.ToolTip = "改随手记窗口的名字（也可以直接双击随手记的标题就地改）。留空 = 用默认的「随手记」。";
        nameRow.Children.Add(nameLbl);

        _memoName = new TextBox
        {
            MaxLength = 12,
            FontFamily = UI.UiFont,
            FontSize = 13.5,
            Foreground = new SolidColorBrush(pal.Ink),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0, 0, 0, 1),
            BorderBrush = new SolidColorBrush(pal.Line),
            Padding = new Thickness(0, 0, 0, 2),
            CaretBrush = new SolidColorBrush(pal.Ink),
            SelectionBrush = new SolidColorBrush(pal.Blue),
            VerticalAlignment = VerticalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            TextAlignment = TextAlignment.Center,
            Margin = new Thickness(10, 0, 0, 4),
            ToolTip = "最多 12 个字；清空就是「随手记」",
        };
        _memoName.TextChanged += (_, _) =>
        {
            if (_syncing) return;
            MemoTitleChanged?.Invoke(_memoName.Text ?? "");
        };
        // 3.4.6：点进来才出现光标；没点就拿到焦点（自动派焦 / Tab 落到这里）一律还回面板
        _memoName.PreviewMouseLeftButtonDown += (_, _) => _nameByClick = true;
        _memoName.GotKeyboardFocus += (_, _) =>
        {
            if (_nameByClick) return;
            Dispatcher.BeginInvoke(new Action(() => { if (IsVisible) Focus(); }),
                System.Windows.Threading.DispatcherPriority.Input);
        };
        _memoName.LostKeyboardFocus += (_, _) => _nameByClick = false;
        _memoName.KeyDown += (_, e) =>
        {
            // 敲完回车 / Esc 就交还焦点，回到"安静"状态（和"添加计划"那格一个脾气）
            if (e.Key == Key.Enter || e.Key == Key.Escape)
            {
                _nameByClick = false;
                Focus();
                e.Handled = true;
            }
        };
        nameRow.Children.Add(_memoName);
        Grid.SetColumn(_memoName, 1);
        _main.Children.Add(nameRow);
        var library=new Tap(pal.Hover,10) { Margin=new Thickness(0,7,0,0),Padding=new Thickness(2,6,2,6),
            Child=UI.T("回收站与数据备份    ›",13.5,pal.B(pal.Blue),600), ToolTip="查找、撤销、回收站、数据备份与恢复" };
        library.Clicked+=()=>LibraryRequested?.Invoke();
        _main.Children.Add(library);

        ApplyDensity(false);
    }

    /// <summary>3.4：窗口拉矮时把行距收一档，保证整块面板（含新增的「随手记名称」）不被切掉。</summary>
    void ApplyDensity(bool compact)
    {
        _main.Margin = new Thickness(16, compact ? 10 : 15, 16, compact ? 10 : 15);
        foreach (FrameworkElement e in _main.Children)
        {
            if (e is Grid) e.Margin = new Thickness(0, compact ? 9 : 14, 0, 0);
        }
    }

    /// <summary>3.4.6：面板打开时把焦点收到面板自己身上 —— 名称框不该一开面板就带一条闪的光标。</summary>
    public void TakeQuietFocus()
    {
        if (!IsVisible) return;
        if (_nameByClick) return;
        Dispatcher.BeginInvoke(new Action(() => { if (IsVisible && !_nameByClick) Focus(); }),
            System.Windows.Threading.DispatcherPriority.Input);
    }

    /// <summary>按可用高度决定要不要用紧凑行距（avail 是面板能给到的高度，DIP）。</summary>
    public void FitTo(double avail)
    {
        if (avail <= 0) return;
        ApplyDensity(false);
        Measure(new Size(Width, double.PositiveInfinity));
        if (DesiredSize.Height <= avail) { ApplyClip(); return; }
        ApplyDensity(true);
        Measure(new Size(Width, double.PositiveInfinity));
        ApplyClip();
    }

    FrameworkElement BuildColors()
{
        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 3, 0, 1),
        };
        string[] keys = { "white", "black", "red", "green", "blue", "yellow", "purple" };
        var hover = _pal.Dark
            ? Color.FromArgb(0x1E, 255, 255, 255)
            : Color.FromArgb(0x14, 0x1B, 0x31, 0x57);

        foreach (var key in keys)
        {
            // 外圈：选中时才描一道（1.4px，墨色/白色各一档），没选中就透明，
            // 所以各点的间距不需要为"选中环"留白，排在一起也只有一条线在动。
            // 3.3.17：多了第八个"自定义"点，格子从 31 收到 27（8×27=216 正好放进 220 的内容宽），
            // 圆点 18→17、外圈 25→23 —— 八个点并排还是原来那一排的观感，不会挤到换行。
            var ring = new Border
            {
                Width = 23,
                Height = 23,
                CornerRadius = new CornerRadius(11.5),
                BorderThickness = new Thickness(1.4),
                // 4.2.2：选中环写成一支常驻笔刷，切换时用 160ms 渐变 —— 不然七个点之间跳选，
                // 环是"这边灭了那边亮了"，看着像没过渡
                BorderBrush = new SolidColorBrush(Colors.Transparent),
                Background = Brushes.Transparent,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false,
            };
            var dot = new Border
            {
                Width = 17,
                Height = 17,
                CornerRadius = new CornerRadius(8.5),
                BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false,
                Background = Brushes.White,
            };
            var cell = new Grid();
            cell.Children.Add(ring);
            cell.Children.Add(dot);

            var tap = new Tap(hover, 15) { Width = 27, Height = 27, Child = cell };
            tap.ToolTip = ChipTip(key);
            tap.Clicked += () => AccentPicked?.Invoke(key);
            row.Children.Add(tap);
            _chips.Add((key, ring, dot));
        }

        // 第八个点：自定义色的入口。圆点**永远是彩虹**（它是个工具图标，不是一个颜色）——
        // 3.3.17 一开始让它显示"当前选的那个颜色"，结果选完青色之后，圆点就是这个板的青色，
        // 圆点直接融进板子里、只剩一个空圈，看不出自己选了什么。彩虹点则无论板子什么色都读得出。
        // 当前材质是不是自定义色，靠外圈那道亮环表示（和七个预设点同一个读法）。
        _customRing = new Border
        {
            Width = 23,
            Height = 23,
            CornerRadius = new CornerRadius(11.5),
            BorderThickness = new Thickness(1.4),
            BorderBrush = new SolidColorBrush(Colors.Transparent),
            Background = Brushes.Transparent,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false,
        };
        _customDot = new Border
        {
            Width = 17,
            Height = 17,
            CornerRadius = new CornerRadius(8.5),
            BorderThickness = new Thickness(1),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x66, 255, 255, 255)),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false,
            Background = Rainbow(),
        };
        var cc = new Grid();
        cc.Children.Add(_customRing);
        cc.Children.Add(_customDot);
        var ctap = new Tap(hover, 15) { Width = 27, Height = 27, Child = cc };
        ctap.ToolTip = "自定义颜色：自己调一个板色（色相 / 饱和 / 明度），确认后整窗换成这块板。";
        ctap.Clicked += OpenPicker;
        row.Children.Add(ctap);

        ApplyChips(Palette.AccentName, _pal.Dark);
        return row;
    }

    /// <summary>3.4：色点上的说明（每个点就是一块板子）。</summary>
    static string ChipTip(string key) => key switch
    {
        "white" => "白色亚克力板：不透壁纸的实心板，深色字。",
        "black" => "黑色亚克力板：不透壁纸的深板，白色字。",
        "red" => "红色亚克力板：不透壁纸，白色字。",
        "green" => "绿色亚克力板：不透壁纸，白色字。",
        "blue" => "蓝色亚克力板：不透壁纸，白色字。",
        "yellow" => "黄色亚克力板：不透壁纸，深色字。",
        "purple" => "紫色亚克力板：不透壁纸，白色字。",
        _ => null,
    };

    /// <summary>彩虹圆点：斜向六段色相。18→17px 的圆点上，这样读起来就是"能选任意颜色"。</summary>
    static Brush Rainbow()
    {
        var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        Color[] cs =
        {
            Color.FromRgb(0xE8, 0x45, 0x3C), Color.FromRgb(0xF2, 0xB0, 0x1E),
            Color.FromRgb(0x4C, 0xC2, 0x4A), Color.FromRgb(0x26, 0xB5, 0xC4),
            Color.FromRgb(0x3D, 0x6F, 0xE0), Color.FromRgb(0xA8, 0x55, 0xD8),
            Color.FromRgb(0xE8, 0x45, 0x3C),
        };
        for (int i = 0; i < cs.Length; i++)
            g.GradientStops.Add(new GradientStop(cs[i], i / (double)(cs.Length - 1)));
        g.Freeze();
        return g;
    }

    /// <summary>
    /// 把这七个点刷一遍。点上的颜色就是那块亚克力板**本身的底色**（实色，不是预览色），
    /// 所以按钮上看到的和点下去之后整窗的颜色是同一个值。
    /// 当前在液态玻璃（accent 为空）时，七个点一个都不亮 —— 这是"两套逻辑"的边界。
    /// </summary>
    void ApplyChips(string accent, bool dark)
    {
        if (_chips.Count == 0) return;
        string sel = Palette.IsAcrylic(accent ?? "") ? accent : "";

        foreach (var (key, ring, dot) in _chips)
        {
            var fill = Palette.ChipColor(key);
            // 白/黑的圆片需要一道很淡的边才在面板上看得出轮廓
            Color rim = key is "white" or "yellow"
                ? Color.FromArgb(0x2E, 0x1B, 0x31, 0x57)
                : Color.FromArgb(0x38, 255, 255, 255);

            dot.Background = new SolidColorBrush(fill);
            dot.BorderBrush = new SolidColorBrush(rim);
            // 4.2.2：选中环 160ms 渐变（原来直接换一支笔刷，是硬切）
            var ringColor = key == sel
                ? (dark ? Color.FromArgb(0xC2, 255, 255, 255) : Color.FromArgb(0x9E, 0x11, 0x1C, 0x33))
                : Colors.Transparent;
            if (ring.BorderBrush is SolidColorBrush rb) UI.ColorTo(rb, ringColor, UI.Dur.State);
            else ring.BorderBrush = new SolidColorBrush(ringColor);
        }

        // 第八个点：当前是自定义色 → 外圈亮起来（圆点保持彩虹，它是"取色"这个工具的图标）
        if (_customDot != null)
        {
            var cc = Palette.IsCustom(sel)
                ? (dark ? Color.FromArgb(0xC2, 255, 255, 255) : Color.FromArgb(0x9E, 0x11, 0x1C, 0x33))
                : Colors.Transparent;
            if (_customRing.BorderBrush is SolidColorBrush crb) UI.ColorTo(crb, cc, UI.Dur.State);
            else _customRing.BorderBrush = new SolidColorBrush(cc);
        }
    }

    /// <summary>3.4：设置名称上的"一句话说明"。</summary>
    static string TipFor(string kind) => kind switch
    {
        "alpha" => "玻璃透出后面壁纸的程度：0% 完全不透，100% 几乎全透。\n亚克力板按 25% 一档（0/25/50/75/100）。",
        "blur" => "玻璃背后那片壁纸糊到什么程度：0 px 完全清晰，数值越大越糊。\n只对液态玻璃生效，亚克力板是固定磨砂。",
        "card" => "拖动排序时被拎起来的那张卡自己有多透：0% 和普通行一样实，100% 桌面颜色明显透上来。",
        "panel" => "这块设置面板自己的透明度：0% 接近一张白卡，100% 几乎全透、能看见后面的计划。",
        _ => null,
    };

    FrameworkElement BuildSliderRow(string label, double min, double max, double val,
        out MiniSlider slider, out TextBlock output, string kind)
    {
        bool isAlpha = kind != "blur";
        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var lbl = UI.T(label, 13.5, new SolidColorBrush(_pal.Ink));
        lbl.VerticalAlignment = VerticalAlignment.Center;
        lbl.Margin = new Thickness(0, 0, 8, 0);
        lbl.ToolTip = TipFor(kind);
        row.Children.Add(lbl);

        var outTb = UI.T(isAlpha ? ((int)val) + "%" : ((int)val) + " px", 13.5, new SolidColorBrush(_pal.Ink));
        outTb.VerticalAlignment = VerticalAlignment.Center;
        outTb.MinWidth = 38;
        outTb.TextAlignment = TextAlignment.Right;
        output = outTb;

        slider = new MiniSlider(min, max, val);
        // 4.1.1：双击回到出厂值 + 键盘按格微调（模糊 1px、百分比 1%）
        slider.ResetValue = kind switch
        {
            "blur" => 24, "card" => 20, "panel" => 55, _ => 83,
        };
        slider.KeyStep = kind == "blur" ? 1 : 1;
        slider.Apply(_pal);
        slider.VerticalAlignment = VerticalAlignment.Center;
        slider.Margin = new Thickness(0, 0, 8, 0);
        slider.ValueChanged += v =>
        {
            outTb.Text = isAlpha ? ((int)Math.Round(v)) + "%" : ((int)Math.Round(v)) + " px";
            if (kind == "alpha") AlphaChanged?.Invoke(v);
            else if (kind == "blur") BlurChanged?.Invoke(v);
            else if (kind == "panel") { _panelAlpha = v; ApplySkin(); PanelAlphaChanged?.Invoke(v); }
            else CardAlphaChanged?.Invoke(v);
        };
        slider.Committed += v =>
        {
            if (kind == "alpha") AlphaCommitted?.Invoke(v);
            else if (kind == "blur") BlurCommitted?.Invoke(v);
            else if (kind == "panel") PanelAlphaCommitted?.Invoke(v);
            else CardAlphaCommitted?.Invoke(v);
        };
        row.Children.Add(slider);
        Grid.SetColumn(slider, 1);

        row.Children.Add(outTb);
        Grid.SetColumn(outTb, 2);

        return row;
    }

    // ---------- 3.3.17：取色页 ----------

    /// <summary>
    /// 取色页：色相 / 饱和 / 明度三条滑杆，加一块"确定之后就是这样"的板色预览。
    ///
    /// 不用系统取色对话框：那是一块 Win32 灰面板，压在这块玻璃上完全不是一种东西；
    /// 自绘还有一个好处 —— 预览块和确认按钮用的就是亚克力板的字色规则（亮板墨字、暗板白字），
    /// 点下去之前就能看出"字会不会糊"。
    /// </summary>
    FrameworkElement BuildPicker()
    {
        _picker.Margin = new Thickness(16, 15, 16, 15);
        _picker.Visibility = Visibility.Collapsed;

        var head = new Grid();
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var title = UI.T("自定义颜色", 13.5, new SolidColorBrush(_pal.Ink));
        title.VerticalAlignment = VerticalAlignment.Center;
        head.Children.Add(title);
        var cancelTap = new Tap(_pal.Dark ? Color.FromArgb(0x1E, 255, 255, 255) : Color.FromArgb(0x14, 0x1B, 0x31, 0x57), 8)
        {
            Padding = new Thickness(7, 3, 6, 3),
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        var cancelTxt = UI.T("取消", 12.5, new SolidColorBrush(_pal.Muted));
        cancelTxt.VerticalAlignment = VerticalAlignment.Center;
        cancelTap.Child = cancelTxt;
        cancelTap.Clicked += ClosePicker;
        head.Children.Add(cancelTap);
        Grid.SetColumn(cancelTap, 1);
        _picker.Children.Add(head);

        // 预览块：不是"色票"，是那块板 —— 里面还写着它的色值
        _swatch = new Border
        {
            Height = 52,
            CornerRadius = new CornerRadius(14),
            BorderThickness = new Thickness(1),
            Margin = new Thickness(0, 10, 0, 0),
            Background = new SolidColorBrush(Palette.C("3f7bd6")),
            IsHitTestVisible = false,
        };
        _swatchText = UI.T("#3F7BD6", 12.5, Brushes.White);
        _swatchText.HorizontalAlignment = HorizontalAlignment.Center;
        _swatchText.VerticalAlignment = VerticalAlignment.Center;
        _swatch.Child = _swatchText;
        // 3.3.17：预览块常常"就是这块板的颜色"（在黄板上开取色页时同色），
        // 只靠 1px 描边会糊在一起 —— 加一层很淡的软影，边界才立得住（浅影不脏，见 3.3.12 的坑）。
        _swatch.Effect = new System.Windows.Media.Effects.DropShadowEffect
        {
            Color = Colors.Black,
            BlurRadius = 12,
            ShadowDepth = 1,
            Direction = 270,
            Opacity = 0.16,
            RenderingBias = System.Windows.Media.Effects.RenderingBias.Performance,
        };
        _picker.Children.Add(_swatch);

        _picker.Children.Add(PickRow("色相", 0, 360, 210, out _hue, out _hueOut, "°"));
        _picker.Children.Add(PickRow("饱和", 0, 100, 62, out _sat, out _satOut, "%"));
        _picker.Children.Add(PickRow("明度", 0, 100, 78, out _val, out _valOut, "%"));

        _hue.ValueChanged += _ => UpdatePreview();
        _sat.ValueChanged += _ => UpdatePreview();
        _val.ValueChanged += _ => UpdatePreview();

        // 确认按钮整颗药丸就是那块板的颜色 —— 点之前就看见结果
        var go = new Tap(Colors.Transparent, 18) { Margin = new Thickness(0, 14, 0, 0) };
        _goFill = new Border
        {
            Height = 34,
            CornerRadius = new CornerRadius(17),
            BorderThickness = new Thickness(1),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x55, 255, 255, 255)),
            Background = new SolidColorBrush(Palette.C("3f7bd6")),
            IsHitTestVisible = false,
        };
        _goText = UI.T("用这个颜色", 13.5, Brushes.White);
        _goText.HorizontalAlignment = HorizontalAlignment.Center;
        _goText.VerticalAlignment = VerticalAlignment.Center;
        _goFill.Child = _goText;
        _goFill.Effect = new System.Windows.Media.Effects.DropShadowEffect
        {
            Color = Colors.Black,
            BlurRadius = 10,
            ShadowDepth = 2,
            Direction = 270,
            Opacity = 0.22,
            RenderingBias = System.Windows.Media.Effects.RenderingBias.Performance,
        };
        go.Child = _goFill;
        go.Clicked += CommitCustom;
        _picker.Children.Add(go);

        var hint = UI.T("通透度仍是五档，回上一页调", 11.5, new SolidColorBrush(_pal.Muted));
        hint.Margin = new Thickness(0, 9, 0, 0);
        hint.TextAlignment = TextAlignment.Center;
        _picker.Children.Add(hint);

        return _picker;
    }

    FrameworkElement PickRow(string label, double min, double max, double val,
        out MiniSlider slider, out TextBlock output, string unit)
    {
        var row = new Grid { Margin = new Thickness(0, 9, 0, 0) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var lbl = UI.T(label, 12.5, new SolidColorBrush(_pal.Ink));
        lbl.VerticalAlignment = VerticalAlignment.Center;
        lbl.MinWidth = 40;
        row.Children.Add(lbl);

        var outTb = UI.T(((int)val) + unit, 12.5, new SolidColorBrush(_pal.Ink));
        outTb.VerticalAlignment = VerticalAlignment.Center;
        outTb.MinWidth = 38;
        outTb.TextAlignment = TextAlignment.Right;
        output = outTb;

        slider = new MiniSlider(min, max, val)
        {
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(6, 0, 8, 0),
        };
        slider.Apply(_pal);
        row.Children.Add(slider);
        Grid.SetColumn(slider, 1);
        row.Children.Add(outTb);
        Grid.SetColumn(outTb, 2);
        return row;
    }

    /// <summary>色相轨道：六段色相铺满整条，拖动时能直接看到"下一格是什么颜色"。</summary>
    static Brush HueTrack()
    {
        var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        for (int i = 0; i <= 6; i++)
            g.GradientStops.Add(new GradientStop(Palette.HsvToRgb(i * 60, 0.82, 0.96), i / 6.0));
        return g;
    }

    Color CurrentPlate() => Palette.HsvToRgb(_hue.Value, _sat.Value / 100.0, _val.Value / 100.0);

    void UpdatePreview()
    {
        if (_swatch == null || _hue == null) return;
        var c = CurrentPlate();
        // 和 Palette.AcrylicWhiteText 用同一个阈值：预览里的字色 = 整窗之后的字色
        bool white = Palette.Luma(c) < 0.60;
        var fg = white ? Brushes.White : new SolidColorBrush(Palette.C("101826"));

        _swatch.Background = new SolidColorBrush(c);
        _swatch.BorderBrush = new SolidColorBrush(white
            ? Color.FromArgb(0x38, 255, 255, 255)
            : Color.FromArgb(0x40, 0x10, 0x18, 0x26));
        _swatchText.Text = Palette.Hex(c).ToUpperInvariant();
        _swatchText.Foreground = fg;

        _goFill.Background = new SolidColorBrush(c);
        _goText.Foreground = fg;
        _hueOut.Text = ((int)Math.Round(_hue.Value)) + "°";
        _satOut.Text = ((int)Math.Round(_sat.Value)) + "%";
        _valOut.Text = ((int)Math.Round(_val.Value)) + "%";

        // 三条轨道跟着当前色重算：拖色相时另外两条换色，拖明度时饱和那条跟着变暗
        double h = _hue.Value, s = _sat.Value / 100.0, v = _val.Value / 100.0;
        _hue.SetTrack(HueTrack());

        var sat = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        sat.GradientStops.Add(new GradientStop(Palette.HsvToRgb(h, 0, Math.Max(0.15, v)), 0));
        sat.GradientStops.Add(new GradientStop(Palette.HsvToRgb(h, 1, Math.Max(0.15, v)), 1));
        _sat.SetTrack(sat);

        var val = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        val.GradientStops.Add(new GradientStop(Colors.Black, 0));
        val.GradientStops.Add(new GradientStop(Palette.HsvToRgb(h, Math.Max(0.35, s), 1), 1));
        _val.SetTrack(val);
    }

    /// <summary>把取色页的三条滑杆定到某个色值（打开取色页、或外部指定一个颜色时用）。</summary>
    void SeedPicker(string hex)
    {
        var c = Palette.AcrylicBase(hex);
        Palette.RgbToHsv(c, out var h, out var s, out var v);
        _hue.Set(h, false);
        _sat.Set(s * 100, false);
        _val.Set(v * 100, false);
        UpdatePreview();
    }

    /// <summary>打开取色页（从当前自定义色接着调；还没用过自定义色就从默认蓝开始）。</summary>
    public void OpenPicker()
    {
        string seed = Palette.IsCustom(Palette.AccentName) ? Palette.AccentName
                    : (Palette.IsCustom(Palette.CustomHex) ? Palette.CustomHex : "#3f7bd6");
        SeedPicker(seed);
        _pickerOpen = true;
        _main.Visibility = Visibility.Collapsed;
        _picker.Visibility = Visibility.Visible;
        // 4.2.0：换页不"啪"地一跳 —— 取色页淡入并从下方 6px 落位（160ms），
        // 和主面板内部的其它浮层一个节奏。
        UI.PopIn(_picker, .98, 6, UI.Dur.Pop);
    }

    /// <summary>
    /// 外部直接定一个自定义色（不经过滑杆）。commit = true 时等于"点了一下用这个颜色"，
    /// 整窗立刻换成这块板；false 只是把取色页摆到这个色值上让人接着微调。
    /// </summary>
    public void SetCustom(string hex, bool commit)
    {
        SeedPicker(hex);
        if (commit) CommitCustom();
    }

    void ClosePicker()
    {
        _pickerOpen = false;
        _picker.Visibility = Visibility.Collapsed;
        _main.Visibility = Visibility.Visible;
        UI.PopIn(_main, .98, 6, UI.Dur.Pop);   // 4.2.0：退回主页也一样落一下（4.2.2 并入 190ms 弹性）
    }

    void CommitCustom()
    {
        var c = CurrentPlate();
        string hex = Palette.Hex(c);
        // 记住这个颜色，取色页下次从这里接着调（落盘由宿主在 AccentPicked 里做）
        Palette.CustomHex = hex;
        // 和点预设色走同一条路：整窗换成这个颜色的亚克力板（界面重建、面板换新配色），
        // 阶梯通透度、白/墨字、面板同色 —— 全都自动沿用，不需要再单独接线。
        AccentPicked?.Invoke(hex);
    }

    /// <summary>玻璃底板按当前透明度/模糊/配色重画一次（面板显示、移动、换主题、拖滑块都要调）。</summary>
    public void ApplySkin()
    {
        if (ActualWidth <= 0 || ActualHeight <= 0) return;
        _glass.UpdateAsPanel(this, _pal, _winAlpha, _blurPx, _panelAlpha, GlassSpec.PanelRadius);
        // 3.3.5：面板透明度同时管"投影有多远" —— 0% 是一块贴在窗口上的奶白卡（影很浅），
        // 100% 是一块浮得更远的薄玻璃（影更深、更散）。这样这个滑块拉起来才有实感。
        // 3.3.13：区间整体压下来（18~26 模糊、1~3 深度、9%~14% 浓度），
        // 原来的 40 模糊 + 10 深度 + 30% 浓度在浅色玻璃上是一道脏灰带。
        double t = Math.Clamp(_panelAlpha / 100.0, 0, 1);
        if (Effect is System.Windows.Media.Effects.DropShadowEffect sh)
        {
            sh.BlurRadius = 18 + 8 * t;
            sh.ShadowDepth = 1 + 2 * t;
            // 3.3.15：亚克力板上这块面板是同色的，靠投影才浮得起来 —— 比玻璃模式重一档
            sh.Opacity = Palette.Acrylic
                ? (_pal.Dark ? 0.44 : 0.18) + (_pal.Dark ? 0.20 : 0.06) * t
                : (_pal.Dark ? 0.42 : 0.09) + (_pal.Dark ? 0.22 : 0.05) * t;
        }
    }

    void ApplyClip()
    {
        if (_root.ActualWidth <= 0 || _root.ActualHeight <= 0) return;
        _root.Clip = new RectangleGeometry(new Rect(0, 0, _root.ActualWidth, _root.ActualHeight), 27, 27);
    }

    public void Sync(StoreData d, string mode)
    {
        _panelAlpha = Math.Max(0, Math.Min(100, d.panelAlpha));
        _winAlpha = d.alpha;
        _blurPx = d.blur;
        if (_theme != null)
        {
            var box = new StackPanel { Orientation = Orientation.Horizontal };
            box.Children.Add(UI.Icon(d.dark ? Ico.Moon : Ico.Sun, 16, new SolidColorBrush(_pal.Ink), 1.7));
            // 3.3.15：在亚克力板上，这一行是"退出亚克力、回到液态玻璃"的那扇门，
            // 所以文案直说"切换为液态玻璃"，不再按明暗说"深/浅色玻璃"。
            string label = Palette.Acrylic
                ? "切换为液态玻璃"
                : (d.dark ? "切换为浅色玻璃" : "切换为深色玻璃");
            var t = UI.T(label, 13.5, new SolidColorBrush(_pal.Ink));
            t.Margin = new Thickness(6, 0, 0, 0);
            t.VerticalAlignment = VerticalAlignment.Center;
            box.Children.Add(t);
            _theme.Child = box;
        }
        // 3.3.16：亚克力也有自己的通透度了（阶梯五档 0/25/50/75/100），
        // 所以"通透度"这条在两种材质下都能拖；只有"模糊半径"还是玻璃专用（亚克力是固定磨砂）。
        // 亚克力读它自己的 acrylicAlpha，玻璃读 alpha —— 两个值互不覆盖，切来切去不串。
        if (_alpha != null)
        {
            _alpha.SnapStep = Palette.Acrylic ? 25 : 0;
            _alpha.Set(Palette.Acrylic ? d.acrylicAlpha : d.alpha, false);
        }
        _blur?.Set(d.blur, false);
        _card?.Set(d.cardAlpha, false);
        _panelA?.Set(d.panelAlpha, false);
        if (_alphaOut != null)
            _alphaOut.Text = ((int)Math.Round(Palette.Acrylic ? d.acrylicAlpha : d.alpha)) + "%";
        if (_blurOut != null) _blurOut.Text = ((int)Math.Round(d.blur)) + " px";
        if (_cardOut != null) _cardOut.Text = ((int)Math.Round(d.cardAlpha)) + "%";
        if (_panelOut != null) _panelOut.Text = ((int)Math.Round(d.panelAlpha)) + "%";
        if (_desk != null)
        {
            var t = UI.T(mode == "bottom" ? "✓ 已固定在桌面底层" : "固定在桌面底层", 13.5, new SolidColorBrush(_pal.Ink));
            t.HorizontalAlignment = HorizontalAlignment.Left;
            _desk.Child = t;
        }
        _carry?.Set(d.carry, false);
        // 3.4：名称框跟着数据走（这里面不能回写，否则会打成一圈递归）
        if (_memoName != null)
        {
            _syncing = true;
            _memoName.Text = string.IsNullOrWhiteSpace(d.memoTitle) ? "" : d.memoTitle;
            _syncing = false;
        }
        ApplyChips(string.IsNullOrEmpty(d.accent) ? "" : d.accent, d.dark);
        // 每次打开面板都回到主页：取色页是"点进去改一次"的地方，
        // 不该因为上次停在那一页，这次点"···"直接又被弹到取色页上。
        if (_pickerOpen) ClosePicker();
        // 亚克力板是实心的，通透度和模糊半径这两条对它不起作用 ——
        // 整行压灰，让"这两条只管液态玻璃"这件事一眼看得出来（不是坏了）。
        // 3.3.16：亚克力底下的"模糊半径"仍然压灰（亚克力是固定磨砂，越透越糊一点），
        // 但"通透度"放开了 —— 它改的是那块板子自己的上色浓度（阶梯五档）。
        if (_alphaRow != null) { _alphaRow.Opacity = 1.0; _alphaRow.IsHitTestVisible = true; }
        if (_blurRow != null)
        {
            _blurRow.Opacity = Palette.Acrylic ? 0.34 : 1.0;
            _blurRow.IsHitTestVisible = !Palette.Acrylic;
        }
        ApplySkin();
    }
}
