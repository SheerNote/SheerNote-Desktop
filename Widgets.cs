using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace SheerNote;

/// <summary>极简滑杆（替代系统样式，跟玻璃面板一致）。</summary>
public sealed class MiniSlider : Grid
{
    readonly Border _track = new();
    readonly Border _fill = new();
    readonly Grid _thumb = new();
    readonly Ellipse _thumbBall = new();
    readonly Ellipse _thumbRim = new();
    readonly double _min, _max;
    double _value;
    bool _drag;
    Palette _pal;

    /// <summary>滑块那颗玻璃球的直径。概念图里它是一颗能透出轨道蓝光的球，不是一颗白点。</summary>
    const double THUMB = 16;

    public event Action<double> ValueChanged;
    public event Action<double> Committed;

    /// <summary>4.1.1：双击滑块回到这个值（各条滑杆的"出厂值"由调用方给）。设成 NaN = 不响应双击。</summary>
    public double ResetValue = double.NaN;
    /// <summary>4.1.1：键盘 ←→ 一次的步长（不设就按量程 1% 算）。</summary>
    public double KeyStep;

    public MiniSlider(double min, double max, double value)
    {
        _min = min; _max = max;
        Height = 18;
        Background = Brushes.Transparent;
        Cursor = Cursors.Hand;

        _track.Height = 5; _track.CornerRadius = new CornerRadius(2.5);
        _track.VerticalAlignment = VerticalAlignment.Center;
        _track.HorizontalAlignment = HorizontalAlignment.Stretch;

        _fill.Height = 5; _fill.CornerRadius = new CornerRadius(2.5);
        _fill.VerticalAlignment = VerticalAlignment.Center;
        _fill.HorizontalAlignment = HorizontalAlignment.Left;

        _thumb.Width = THUMB; _thumb.Height = THUMB;
        _thumb.VerticalAlignment = VerticalAlignment.Center;
        _thumb.HorizontalAlignment = HorizontalAlignment.Left;
        _thumbBall.Width = THUMB; _thumbBall.Height = THUMB;
        _thumbRim.Width = THUMB; _thumbRim.Height = THUMB;
        _thumbRim.Fill = null;
        _thumbRim.StrokeThickness = 1;
        _thumb.Children.Add(_thumbBall);
        _thumb.Children.Add(_thumbRim);

        Children.Add(_track);
        Children.Add(_fill);
        Children.Add(_thumb);

        SizeChanged += (_, _) => Layout2();
        // 4.1.1：键盘可达 —— Tab 能到、←→ 微调、Home/End 两端、双击复位。
        Focusable = true;
        FocusVisualStyle = null;
        IsKeyboardFocusedChanged += (_, _) => InvalidateVisual();
        PreviewMouseLeftButtonDown += (_, e) =>
        {
            Focus();                      // 点一下就拿到键盘焦点，接着就能用 ←→ 微调
            if (e.ClickCount >= 2 && !double.IsNaN(ResetValue))
            {
                Set(ResetValue);
                Committed?.Invoke(_value);
                e.Handled = true;
                return;
            }
            _drag = true; CaptureMouse(); SetFrom(e.GetPosition(this).X); e.Handled = true;
        };
        MouseMove += (_, e) => { if (_drag) SetFrom(e.GetPosition(this).X); };
        PreviewMouseLeftButtonUp += (_, e) =>
        {
            if (!_drag) return;
            _drag = false; ReleaseMouseCapture();
            Committed?.Invoke(_value);
            e.Handled = true;
        };
        PreviewKeyDown += (_, e) =>
        {
            double step = KeyStep > 0 ? KeyStep : (SnapStep > 0 ? SnapStep : (_max - _min) / 100);
            switch (e.Key)
            {
                case Key.Left: case Key.Down: Set(_value - step); Committed?.Invoke(_value); e.Handled = true; break;
                case Key.Right: case Key.Up: Set(_value + step); Committed?.Invoke(_value); e.Handled = true; break;
                case Key.PageDown: Set(_value - step * 10); Committed?.Invoke(_value); e.Handled = true; break;
                case Key.PageUp: Set(_value + step * 10); Committed?.Invoke(_value); e.Handled = true; break;
                case Key.Home: Set(_min); Committed?.Invoke(_value); e.Handled = true; break;
                case Key.End: Set(_max); Committed?.Invoke(_value); e.Handled = true; break;
            }
        };

        Set(value, false);
    }

    public double Value => _value;

    /// <summary>4.1.1：滑杆的键盘焦点环（和 Tap 同一套规格，键盘到达才画）。</summary>
    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (!IsKeyboardFocused || !UI.KeyboardNav) return;
        double w = ActualWidth, h = ActualHeight;
        if (w < 6 || h < 6) return;
        var c = Tap.FocusRingColor;
        var outer = new Pen(new SolidColorBrush(Color.FromArgb(0x33, c.R, c.G, c.B)), 3);
        var inner = new Pen(new SolidColorBrush(Color.FromArgb(0xB3, c.R, c.G, c.B)), 1.5);
        outer.Freeze(); inner.Freeze();
        var rect = new Rect(1.5, 1.5, w - 3, h - 3);
        dc.DrawRoundedRectangle(null, outer, rect, 9, 9);
        dc.DrawRoundedRectangle(null, inner, rect, 9, 9);
    }

    /// <summary>
    /// 3.3.16：阶梯式滑块。> 0 时拖动会一格一格吸附（亚克力的通透度就是五档），
    /// 值只在档位之间跳，手感和"连续变薄"的玻璃明确区分开。
    /// </summary>
    public double SnapStep { get; set; }

    /// <summary>
    /// 3.3.17：给轨道换一根"带内容的"画笔（取色页的色相/饱和/明度就是这样）。
    /// 换掉之后不画那截"已选填充"—— 填充是主题蓝，压在彩虹轨道上就看不见彩虹了，
    /// 值只由那颗玻璃球的位置表示。
    /// </summary>
    public void SetTrack(Brush brush)
    {
        _track.Background = brush;
        _fill.Background = Brushes.Transparent;
    }

    public void Set(double v, bool notify = true)
    {
        v = Math.Max(_min, Math.Min(_max, v));
        if (SnapStep > 0) v = _min + Math.Round((v - _min) / SnapStep) * SnapStep;
        v = Math.Max(_min, Math.Min(_max, v));
        _value = v;
        Layout2();
        if (notify) ValueChanged?.Invoke(_value);
    }

    public void Apply(Palette p)
    {
        _pal = p;
        _track.Background = new SolidColorBrush(p.Line);
        // 轨道里那截已选部分：竖向渐变 + 一点点亮边，像一根被点亮的玻璃管
        var fill = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        fill.GradientStops.Add(new GradientStop(p.Blue, 0));
        fill.GradientStops.Add(new GradientStop(p.BlueDeep, 1));
        _fill.Background = fill;

        // 玻璃球：左上高光 → 中间透出轨道色 → 边缘再亮一圈
        var ball = new RadialGradientBrush
        {
            MappingMode = BrushMappingMode.RelativeToBoundingBox,
            Center = new Point(.34, .26),
            GradientOrigin = new Point(.34, .26),
            RadiusX = .78,
            RadiusY = .78,
        };
        ball.GradientStops.Add(new GradientStop(Color.FromArgb(0xF2, 255, 255, 255), 0));
        ball.GradientStops.Add(new GradientStop(Color.FromArgb(0x9C, 255, 255, 255), 0.34));
        ball.GradientStops.Add(new GradientStop(Color.FromArgb(p.Dark ? (byte)0x5A : (byte)0x52,
            p.Dark ? (byte)0x9C : (byte)0xD8, p.Dark ? (byte)0xD8 : (byte)0xEC, 255), 0.72));
        ball.GradientStops.Add(new GradientStop(Color.FromArgb(0x66, 255, 255, 255), 1));
        _thumbBall.Fill = ball;
        _thumbRim.Stroke = new SolidColorBrush(Color.FromArgb(p.Dark ? (byte)0x70 : (byte)0x9A, 255, 255, 255));
    }

    void SetFrom(double x)
    {
        double w = Math.Max(1, ActualWidth);
        double t = Math.Max(0, Math.Min(1, (x - THUMB / 2) / Math.Max(1, w - THUMB)));
        Set(_min + t * (_max - _min));
    }

    void Layout2()
    {
        double w = Math.Max(0, ActualWidth);
        double t = (_max - _min) <= 0 ? 0 : (_value - _min) / (_max - _min);
        _fill.Width = Math.Max(0, (w - THUMB) * t + THUMB / 2);
        _thumb.Margin = new Thickness(Math.Max(0, (w - THUMB) * t), 0, 0, 0);
    }
}

/// <summary>开关（昨日顺延）。</summary>
public sealed class MiniSwitch : Border
{
    readonly Border _track = new();
    readonly Border _knob = new();
    readonly TranslateTransform _move = new(0, 0);
    bool _on;
    Palette _pal;

    public event Action<bool> Toggled;

    public MiniSwitch()
    {
        Width = 32; Height = 18;
        CornerRadius = new CornerRadius(9);
        Background = Brushes.Transparent;
        Cursor = Cursors.Hand;

        _track.Width = 32; _track.Height = 18; _track.CornerRadius = new CornerRadius(9);
        _knob.Width = 13; _knob.Height = 13; _knob.CornerRadius = new CornerRadius(6.5);
        _knob.Background = Brushes.White;
        _knob.HorizontalAlignment = HorizontalAlignment.Left;
        _knob.VerticalAlignment = VerticalAlignment.Center;
        _knob.Margin = new Thickness(2.5, 0, 0, 0);
        _knob.RenderTransform = _move;

        var g = new Grid();
        g.Children.Add(_track);
        g.Children.Add(_knob);
        Child = g;

        MouseLeftButtonUp += (_, e) => { _on = !_on; Animate(); Toggled?.Invoke(_on); e.Handled = true; };
    }

    public bool IsOn => _on;
    public void Set(bool on, bool animate = true)
    {
        _on = on;
        Animate(animate);
    }

    public void Apply(Palette p)
    {
        _pal = p;
        Animate(false);
    }

    void Animate(bool animate = true)
    {
        if (_pal != null)
        {
            if (_on)
            {
                _track.Background = new LinearGradientBrush(_pal.SliderFrom, _pal.SliderTo,
                    new Point(0, 0), new Point(1, 1));
                _track.Effect = new System.Windows.Media.Effects.DropShadowEffect
                {
                    Color = _pal.SliderGlow,
                    BlurRadius = 12,
                    ShadowDepth = 0,
                    Opacity = .7,
                    RenderingBias = System.Windows.Media.Effects.RenderingBias.Performance,
                };
            }
            else
            {
                _track.Background = new SolidColorBrush(_pal.Dark
                    ? Color.FromArgb(0x4A, 255, 255, 255)
                    : Color.FromRgb(0x9d, 0xaa, 0xbb));
                _track.Effect = null;
            }
            var knob = new RadialGradientBrush
            {
                MappingMode = BrushMappingMode.RelativeToBoundingBox,
                Center = new Point(.34, .26),
                GradientOrigin = new Point(.34, .26),
                RadiusX = .8,
                RadiusY = .8,
            };
            knob.GradientStops.Add(new GradientStop(Colors.White, 0));
            knob.GradientStops.Add(new GradientStop(Color.FromArgb(0xE8, 0xFF, 0xFF, 0xFF), 0.6));
            knob.GradientStops.Add(new GradientStop(Color.FromArgb(0xB0, 0xDC, 0xE8, 0xFF), 1));
            _knob.Background = knob;
        }
        double to = _on ? 14 : 0;
        if (animate)
            _move.BeginAnimation(TranslateTransform.XProperty,
                new DoubleAnimation(to, TimeSpan.FromMilliseconds(180)) { EasingFunction = UI.Ease });
        else
        {
            _move.BeginAnimation(TranslateTransform.XProperty, null);
            _move.X = to;
        }
    }
}

/// <summary>完成度圆环。</summary>
public sealed class Gauge : Grid
{
    readonly Ellipse _bg = new();
    readonly Path _arc = new();
    Palette _pal;

    public Gauge(double size = 15, double thickness = 2)
    {
        Width = size; Height = size;
        _bg.StrokeThickness = thickness;
        _bg.Fill = null;
        _arc.StrokeThickness = thickness;
        _arc.Fill = null;
        _arc.StrokeStartLineCap = PenLineCap.Round;
        _arc.StrokeEndLineCap = PenLineCap.Round;
        Children.Add(_bg);
        Children.Add(_arc);
        Set(0);
    }

    public void Apply(Palette p)
    {
        _pal = p;
        _bg.Stroke = new SolidColorBrush(p.Line);
        _arc.Stroke = new SolidColorBrush(p.Blue);
    }

    public void Set(double pct)
    {
        pct = Math.Max(0, Math.Min(1, pct));
        double size = Width, th = _arc.StrokeThickness;
        double r = (size - th) / 2, cx = size / 2, cy = size / 2;
        if (pct <= 0.001) { _arc.Data = Geometry.Empty; return; }
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            var start = new Point(cx, cy - r);
            if (pct >= 0.999)
            {
                ctx.BeginFigure(start, false, false);
                ctx.ArcTo(new Point(cx + 0.01, cy - r), new Size(r, r), 0, true, SweepDirection.Clockwise, true, false);
            }
            else
            {
                double a = pct * Math.PI * 2 - Math.PI / 2;
                var end = new Point(cx + r * Math.Cos(a), cy + r * Math.Sin(a));
                ctx.BeginFigure(start, false, false);
                ctx.ArcTo(end, new Size(r, r), 0, pct > 0.5, SweepDirection.Clockwise, true, false);
            }
        }
        geo.Freeze();
        _arc.Data = geo;
    }
}