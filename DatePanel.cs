using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace SheerNote;

/// <summary>
/// 4.0.4：日期的滚轮选择卡片。
///
/// 设计来自用户给的参考图（一张底部弹出的「年 / 月 / 日」三列滚轮卡片），但按本项目的要求改了三点：
///   · 不要「日」那一列 —— 只保留「年」「月」；
///   · 卡片不是从屏幕底部整张升起，而是贴着标题那颗日期胶囊弹出来（位置由主窗算）；
///   · 材质不能另做一套 —— 玻璃主题就透壁纸、亚克力主题就是实心板，
///     所以底板直接复用设置面板那条 <see cref="GlassSurface.UpdateAsPanel"/> 的路子。
/// 交互：点「年」= 年滚轮，点「月」= 月滚轮；卡片里那两颗标签也能就地切；滚轮一次一格，停住即生效。
/// </summary>
public sealed class DatePanel : Border
{
    readonly Palette _pal;
    readonly GlassSurface _glass = new();
    readonly Grid _root = new();
    readonly Border _rim = new();          // 虹彩内描边（和设置面板同一套）
    readonly Tap _tabY, _tabM;
    readonly Wheel _wheel = new();
    readonly TextBlock _hint;

    int _mode = 1;                          // 1 = 年，2 = 月
    int _year, _month;
    double _winAlpha = 83, _blurPx = 24, _panelAlpha = 55;
    bool _syncing;

    public const double PreferW = 196;
    public const double Radius26 = 26;

    /// <summary>滚轮停住之后回调（年, 月）。用户在卡片里滚一格就发一次。</summary>
    public event Action<int, int> Picked;

    public DatePanel(Palette pal)
    {
        _pal = pal;
        Width = PreferW;
        CornerRadius = new CornerRadius(Radius26);
        BorderThickness = new Thickness(0);
        Background = Brushes.Transparent;
        Visibility = Visibility.Collapsed;
        Effect = new System.Windows.Media.Effects.DropShadowEffect
        {
            Color = Colors.Black,
            BlurRadius = 22,
            ShadowDepth = 1,
            Direction = 270,
            Opacity = pal.Dark ? 0.50 : 0.10,
            RenderingBias = System.Windows.Media.Effects.RenderingBias.Performance,
        };

        var main = new StackPanel { Margin = new Thickness(12, 9, 12, 10) };

        // ---- 头：年 / 月 两颗标签 + 右侧操作提示 ----
        var head = new Grid { Height = 24 };
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        _tabY = MakeTab("年");
        _tabM = MakeTab("月");
        var tabs = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        _tabM.Margin = new Thickness(6, 0, 0, 0);
        tabs.Children.Add(_tabY);
        tabs.Children.Add(_tabM);
        head.Children.Add(tabs);
        Grid.SetColumn(tabs, 0);

        _hint = UI.T("滚轮 / 拖动", 10.5, HintBrush(pal), 500);
        _hint.VerticalAlignment = VerticalAlignment.Center;
        _hint.HorizontalAlignment = HorizontalAlignment.Right;
        head.Children.Add(_hint);
        Grid.SetColumn(_hint, 2);
        main.Children.Add(head);

        // ---- 滚轮 ----
        _wheel.Margin = new Thickness(0, 6, 0, 0);
        _wheel.ApplyPalette(pal);
        _wheel.Settled += v =>
        {
            if (_syncing) return;
            if (_mode == 1) _year = v; else _month = v;
            Picked?.Invoke(_year, _month);
        };
        main.Children.Add(_wheel);

        _root.Children.Add(_glass);
        _root.Children.Add(main);
        _rim.BorderThickness = new Thickness(1);
        _rim.BorderBrush = new SolidColorBrush(Color.FromArgb(pal.Dark ? (byte)0x3A : (byte)0x6A, 255, 255, 255));
        _rim.CornerRadius = new CornerRadius(Radius26 - 1);
        _rim.IsHitTestVisible = false;
        _root.Children.Add(_rim);
        Child = _root;

        _tabY.Clicked += () => SetMode(1);
        _tabM.Clicked += () => SetMode(2);

        // 滚轮只在这张卡片里接管：主窗那边的列表滚动完全不受影响
        PreviewMouseWheel += (_, e) =>
        {
            _wheel.Step(e.Delta > 0 ? -1 : 1);
            e.Handled = true;
        };

        SizeChanged += (_, _) => { ApplyClip(); ApplySkin(); };
        _wheel.SizeChanged += (_, _) => ApplyClip();

        PaintTabs();
    }

    static Brush HintBrush(Palette pal) =>
        new SolidColorBrush(Color.FromArgb(pal.Dark ? (byte)0xB4 : (byte)0x96, pal.Ink.R, pal.Ink.G, pal.Ink.B));

    Tap MakeTab(string text)
    {
        var t = new Tap(Colors.Transparent, 13)
        {
            Height = 24,
            Padding = new Thickness(11, 0, 11, 0),
            BorderThickness = new Thickness(1),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x22, 0x30, 0x40, 0x60)),
            Background = _pal.Pill(),
            Cursor = Cursors.Hand,
        };
        var tb = UI.T(text, 12, new SolidColorBrush(_pal.Ink), 600);
        tb.HorizontalAlignment = HorizontalAlignment.Center;
        tb.VerticalAlignment = VerticalAlignment.Center;
        t.Child = tb;
        return t;
    }

    /// <summary>打开卡片：定好模式、把滚轮摆到当前年月（不触发回调）。</summary>
    public void Open(int mode, int year, int month, double winAlpha, double blur, double panelAlpha)
    {
        _winAlpha = winAlpha;
        _blurPx = blur;
        _panelAlpha = panelAlpha;
        _year = year;
        _month = month;
        _mode = mode == 2 ? 2 : 1;
        BindWheel();
        PaintTabs();
        Opacity = 1;
    }

    /// <summary>把滚轮接到当前模式上：年 = 1900–2999 有限区间，月 = 1–12 循环（12 月下面是 1 月）。</summary>
    void BindWheel()
    {
        bool y = _mode == 1;
        _syncing = true;
        _wheel.SetCycle(!y);
        _wheel.SetRange(y ? 1900 : 1, y ? 2999 : 12);
        _wheel.SetValue(y ? _year : _month, false);
        _syncing = false;
    }

    public int Mode => _mode;

    /// <summary>卡片里换了「年 / 月」那两颗标签：通知主窗把标题的高亮也换过去。</summary>
    public event Action<int> ModeChanged;

    public void SetMode(int mode)
    {
        mode = mode == 2 ? 2 : 1;
        if (mode == _mode) return;
        _mode = mode;
        PaintTabs();
        ModeChanged?.Invoke(_mode);
        // 换列时那一下"翻页"感：滚轮淡出 → 换值 → 淡入
        if (!UI.MotionOn) { SwapWheel(); return; }
        var fade = new DoubleAnimation(0.15, TimeSpan.FromMilliseconds(90)) { EasingFunction = UI.Ease };
        fade.Completed += (_, _) => { SwapWheel(); UI.Anim(_wheel, OpacityProperty, 1, 150, UI.Ease); };
        _wheel.BeginAnimation(OpacityProperty, fade);
    }

    /// <summary>只把滚轮对齐到新的年月，不碰当前是"年"还是"月"（Render 每帧都会调它）。</summary>
    public void Sync(int year, int month)
    {
        _year = year;
        _month = month;
        if (_wheel.Dragging) return;         // 正在拖，别把它拽回原位
        bool y = _mode == 1;
        int want = y ? year : month;
        if (_wheel.Value == want) return;    // 值没变就别重排
        BindWheel();
    }

    void SwapWheel() => BindWheel();

    void PaintTabs()
    {
        PaintTab(_tabY, _mode == 1);
        PaintTab(_tabM, _mode == 2);
        _hint.Text = "滚轮 / 拖动";
    }

    void PaintTab(Tap tab, bool on)
    {
        var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        g.GradientStops.Add(new GradientStop(_pal.SelTop, 0));
        g.GradientStops.Add(new GradientStop(_pal.SelBottom, 1));
        // 选中的那颗用"日期圆点"那套渐变（浅色=天蓝、亚克力=墨/白），未选中的是一颗透明胶囊
        tab.Background = on ? g : _pal.Pill();
        tab.BorderBrush = on ? Brushes.Transparent : new SolidColorBrush(Color.FromArgb(0x22, 0x30, 0x40, 0x60));
        if (tab.Child is TextBlock t) t.Foreground = new SolidColorBrush(on ? _pal.OnSel : _pal.Ink);
    }

    public void ApplySkin()
    {
        if (ActualWidth <= 0 || ActualHeight <= 0) return;
        _glass.UpdateAsPanel(this, _pal, _winAlpha, _blurPx, _panelAlpha, GlassSpec.CardRadius);
        if (Effect is System.Windows.Media.Effects.DropShadowEffect sh)
        {
            double t = Math.Clamp(_panelAlpha / 100.0, 0, 1);
            sh.BlurRadius = 18 + 8 * t;
            sh.ShadowDepth = 1 + 2 * t;
            sh.Opacity = Palette.Acrylic
                ? (_pal.Dark ? 0.44 : 0.18) + (_pal.Dark ? 0.20 : 0.06) * t
                : (_pal.Dark ? 0.42 : 0.09) + (_pal.Dark ? 0.22 : 0.05) * t;
        }
    }

    void ApplyClip()
    {
        if (_root.ActualWidth <= 0 || _root.ActualHeight <= 0) return;
        _root.Clip = new RectangleGeometry(new Rect(0, 0, _root.ActualWidth, _root.ActualHeight), Radius26, Radius26);
    }
}

/// <summary>
/// 滚轮本体：5 行高的窗口里排一列数字，正中那条是"选中带"。
/// 不是 WPF 的 ListBox/ScrollViewer —— 自带滚动条、惯性、子元素虚拟化都会和这套玻璃打架；
/// 这里就是一个 Canvas + 几个 TextBlock，滚动全靠一个 double 值 <see cref="Pos"/> 驱动，
/// 每改一次就重排一遍位置/透明度/字号，所以拖到半格时也能画出"两行各占一半"的中间态。
/// </summary>
public sealed class Wheel : Grid
{
    public static readonly DependencyProperty PosProperty = DependencyProperty.Register(
        "Pos", typeof(double), typeof(Wheel),
        new PropertyMetadata(0.0, (d, e) => ((Wheel)d).Paint()));

    public double Pos
    {
        get => (double)GetValue(PosProperty);
        set => SetValue(PosProperty, value);
    }

    public double RowH = 30;
    public int Rows = 5;
    public int Min = 1900, Max = 2999;
    int _min = 1900, _max = 2999;
    bool _cycle;

    /// <summary>停稳之后回调（值一定是整数、且已经折回范围内）。</summary>
    public Action<int> Settled;

    /// <summary>正在被鼠标拖着（这期间外部不要改写 Pos，否则会"拽回去"）。</summary>
    public bool Dragging { get; private set; }

    readonly Border _band = new();
    readonly Canvas _canvas = new();
    readonly List<TextBlock> _slots = new();
    readonly List<ScaleTransform> _scales = new();
    Brush _ink = Brushes.Black, _onSel = Brushes.White, _inkSoft = Brushes.Gray;
    double _fs = 16.5;

    public Wheel()
    {
        Height = RowH * Rows;
        ClipToBounds = true;
        Background = Brushes.Transparent;

        _band.Height = RowH;
        _band.CornerRadius = new CornerRadius(11);
        _band.VerticalAlignment = VerticalAlignment.Center;
        _band.Margin = new Thickness(4, 0, 4, 0);
        _band.IsHitTestVisible = false;
        Children.Add(_band);

        _canvas.Height = RowH * Rows;
        _canvas.ClipToBounds = true;
        _canvas.Background = Brushes.Transparent;
        Children.Add(_canvas);

        // 7 个槽位够用了：可见 5 行 + 上下各留一档做进出场的淡出
        for (int i = 0; i < 7; i++)
        {
            var t = new TextBlock
            {
                FontFamily = UI.UiFont,
                FontSize = _fs,
                FontWeight = FontWeights.SemiBold,
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.NoWrap,
                IsHitTestVisible = false,
            };
            var sc = new ScaleTransform(1, 1);
            t.RenderTransform = sc;
            t.RenderTransformOrigin = new Point(0.5, 0.5);
            _slots.Add(t);
            _scales.Add(sc);
            _canvas.Children.Add(t);
        }

        SizeChanged += (_, _) =>
        {
            _canvas.Width = ActualWidth;
            foreach (var t in _slots) t.Width = ActualWidth;
            Paint();
        };

        // 直接点某一档就跳过去（滚轮之外的备用路径，触控板/触屏用户更顺手）；
        // 按住上下拖 = 1:1 跟手地滚（拖多少像素就滚多少格，松手吸附到最近一格）
        MouseLeftButtonDown += (_, e) =>
        {
            _dragFrom = e.GetPosition(this);
            _dragPos = Pos;
            _dragged = false;
            CaptureMouse();
            e.Handled = true;
        };
        MouseMove += (_, e) =>
        {
            if (_dragFrom == null) return;
            double dy = e.GetPosition(this).Y - _dragFrom.Value.Y;
            if (!_dragged && Math.Abs(dy) < 3) return;    // 3 DIP 死区：手抖不算拖
            _dragged = true;
            Dragging = true;
            BeginAnimation(PosProperty, null);
            double np = _dragPos - dy / RowH;
            if (!_cycle) np = Math.Clamp(np, _min, _max);
            Pos = np;
            e.Handled = true;
        };
        MouseLeftButtonUp += (_, e) =>
        {
            if (_dragFrom == null) return;
            var from = _dragFrom.Value;
            bool dragged = _dragged;
            _dragFrom = null;
            _dragged = false;
            Dragging = false;
            ReleaseMouseCapture();
            if (dragged) { Glide((int)Math.Round(Pos)); }
            else
            {
                var p = e.GetPosition(_canvas);
                int idx = (int)Math.Floor(p.Y / RowH);
                int delta = idx - Rows / 2;
                if (delta != 0) Glide(Math.Clamp((int)Math.Round(Pos) + delta, _min, _max));
            }
            e.Handled = true;
        };
        LostMouseCapture += (_, _) =>
        {
            if (_dragFrom == null) return;
            _dragFrom = null;
            bool was = _dragged;
            _dragged = false;
            Dragging = false;
            if (was) Glide((int)Math.Round(Pos));
        };
    }

    Point? _dragFrom;
    double _dragPos;
    bool _dragged;

    /// <summary>1..12 这种环：滚过 12 之后接 1（拖到底也不用弹回来）。</summary>
    public void SetCycle(bool on)
    {
        if (_cycle == on) return;
        _cycle = on;
        Paint();
    }

    int Span => _max - _min + 1;

    int Wrap(int v)
    {
        if (!_cycle) return v;
        int span = Math.Max(1, Span);
        return ((v - _min) % span + span) % span + _min;
    }

    public int Value => Wrap((int)Math.Round(Pos));

    public void ApplyPalette(Palette p)
    {
        _ink = new SolidColorBrush(p.Ink);
        _inkSoft = new SolidColorBrush(Color.FromArgb(0xC8, p.Ink.R, p.Ink.G, p.Ink.B));
        _onSel = new SolidColorBrush(p.OnSel);
        var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        g.GradientStops.Add(new GradientStop(p.SelTop, 0));
        g.GradientStops.Add(new GradientStop(p.SelBottom, 1));
        _band.Background = g;
        // 亚克力亮板（白 / 黄）上"选中带"是墨色渐变，字要跟着换成白；玻璃主题一直是白字
        Paint();
    }

    public void SetRange(int min, int max)
    {
        _min = min;
        _max = max;
        Min = min;
        Max = max;
        Paint();
    }

    public void SetValue(int v, bool animate)
    {
        v = Math.Clamp(v, _min, _max);
        BeginAnimation(PosProperty, null);
        if (!_cycle) { Pos = v; return; }
        // 循环模式下不要"从头滚一遍"：贴着当前 Pos 找最近的那个同值格（12 月 → 1 月只滚一格）
        int cur = (int)Math.Round(Pos);
        int delta = Wrap(v) - Wrap(cur);
        int half = Span / 2;
        if (delta > half) delta -= Span;
        if (delta < -half) delta += Span;
        Pos = cur + delta;
    }

    public void Step(int dir) => Glide(_cycle ? (int)Math.Round(Pos) + dir : Math.Clamp(Value + dir, _min, _max));

    int _gen;

    void Glide(int target)
    {
        if (!_cycle) target = Math.Clamp(target, _min, _max);
        int gen = ++_gen;
        if (!UI.MotionOn)
        {
            BeginAnimation(PosProperty, null);
            Pos = target;
            Settled?.Invoke(Value);
            return;
        }
        var a = new DoubleAnimation(target, TimeSpan.FromMilliseconds(165))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        };
        a.Completed += (_, _) =>
        {
            // 连续滚好几格时上一段动画的 Completed 也会来，丢掉过期的，避免多算一次年月
            if (gen != _gen) return;
            BeginAnimation(PosProperty, null);
            Pos = target;
            Settled?.Invoke(Value);
        };
        BeginAnimation(PosProperty, a);
    }

    void Paint()
    {
        if (_canvas.ActualWidth <= 0 && _canvas.Width is double w && w > 0)
        {
            // 还没吃到布局，先用设定宽度排一遍（首帧不至于全空）
            _canvas.Width = w;
        }
        double h = RowH * Rows;
        double centerY = h / 2;
        double width = _canvas.ActualWidth > 0 ? _canvas.ActualWidth : ActualWidth;
        if (width <= 0) width = 200;

        int baseVal = (int)Math.Floor(Pos);
        for (int i = 0; i < _slots.Count; i++)
        {
            var t = _slots[i];
            var sc = _scales[i];
            int raw = baseVal - 3 + i;
            int v = Wrap(raw);
            double d = raw - Pos;
            if ((!_cycle && (v < _min || v > _max)) || Math.Abs(d) > 2.55)
            {
                t.Visibility = Visibility.Collapsed;
                continue;
            }
            t.Visibility = Visibility.Visible;
            t.Text = v.ToString();
            t.Width = width;
            double ad = Math.Abs(d);
            // 正中那一档压在白字上（选中带），越往外越淡、越小 —— 就是"滚轮的纵深"
            bool onBand = ad < 0.5;
            // 4.0.5：字号必须先定、再量高度 —— 先量后改字号的话，选中那一档是按小字的高度
            // 居中的，放大后会整体偏下 4~5px（肉眼就是"字没在选中带正中"）。
            t.FontSize = onBand ? _fs * 1.34 : _fs;
            t.Measure(new Size(width, double.PositiveInfinity));
            double th = t.DesiredSize.Height;
            Canvas.SetLeft(t, 0);
            Canvas.SetTop(t, centerY + d * RowH - th / 2);
            t.Foreground = onBand ? _onSel : _ink;
            t.Opacity = onBand ? 1 : Math.Max(0, 1 - 0.62 * Math.Min(1, ad));
            sc.ScaleX = sc.ScaleY = onBand ? 1 : 1 - 0.07 * Math.Min(1, ad);
        }
    }
}
