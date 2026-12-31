using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using Path = System.Windows.Shapes.Path;

namespace SheerNote;

/// <summary>配色，取值与原版 style.css 一一对应。</summary>
public sealed class Palette
{
    public bool Dark;
    public Color Ink, Muted, Blue, Hot, Line, Hover, Field, Edge, Base, BlueDeep;

    /// <summary>液态玻璃的主色光晕：选中态、焦点光、拖动投影都从这里取色（浅色偏天蓝，深色偏蓝紫）。</summary>
    public Color Glow;

    /// <summary>控件内层的"玻璃厚边"：浅色用淡钢蓝，深色用近黑，压出一道薄薄的厚度。</summary>
    public Color Inner;

    // ---- 3.3.15：强调色的"材质化" ----
    // 玻璃模式下一律沿用 3.3.14 的蓝；亚克力模式下整套改成单色（墨/白），
    // 否则红板上冒个蓝圆点、白板上冒个蓝勾，一眼就"不是一块料"。

    /// <summary>选中日期那颗圆的上/下半截渐变。</summary>
    public Color SelTop, SelBottom;
    /// <summary>选中圆形里的字（数字、"今天"那颗点）。</summary>
    public Color OnSel;
    public Color OnAction => Dark ? C("101826") : C("ffffff");
    /// <summary>选中圆的接触阴影色。</summary>
    public Color Seat;
    /// <summary>勾选圈勾上之后的渐变与勾的颜色。</summary>
    public Color CheckFrom, CheckTo, OnCheck;
    /// <summary>没勾选时那圈细线的颜色。</summary>
    public Color CheckRing;
    /// <summary>滑块的填充渐变与它身后那团光。</summary>
    public Color SliderFrom, SliderTo, SliderGlow;

    /// <summary>拖动时那张亚克力卡片的独立通透度（0–100，越大越透）。和窗口玻璃互不影响。</summary>
    public static double CardAlpha = 20;

    /// <summary>
    /// 材质模式。"" = 液态玻璃（明暗由 Dark 决定，透出桌面）；
    /// white/black/red/green/blue/yellow/purple = 亚克力色板（实心底色，不透壁纸）。
    ///
    /// 3.3.15 起这两件事彻底分成两套逻辑：
    ///   · "切换为深/浅色玻璃" 只走液态玻璃 —— 有色玻璃那些参数一个都不碰；
    ///   · 七个色块只走亚克力板材 —— 底色是实心的，桌面不参与。
    /// 用一个静态字段而不是实例字段：Palette 只在启动和切材质时重建，
    /// 而换色是随时点的 —— 静态字段保证玻璃那边拿到的永远是最新值。
    /// </summary>
    public static string AccentName = "";

    /// <summary>
    /// 3.3.17：用户自选的板色（"#RRGGBB"）。它和七个预设色是同一套亚克力逻辑 ——
    /// 只是颜色来自取色页而不是写死的表。单独存一份是为了"关掉面板再打开"时
    /// 取色页还记得上次拖到哪，而不是每次都从默认色开始。
    /// </summary>
    public static string CustomHex = "#3f7bd6";

    public static bool IsCustom(string name) =>
        !string.IsNullOrEmpty(name) && name.Length == 7 && name[0] == '#' && System.UInt32.TryParse(name.Substring(1),System.Globalization.NumberStyles.HexNumber,System.Globalization.CultureInfo.InvariantCulture,out _);

    public static bool IsAcrylic(string name) =>
        IsCustom(name) || name is "white" or "black" or "red" or "green" or "blue" or "yellow" or "purple";

    public static bool Acrylic => IsAcrylic(AccentName);

    /// <summary>
    /// 3.3.16：亚克力板的通透度 —— 和液态玻璃共用"0 最实 / 100 最透"的方向，
    /// 但它是**阶梯式**的：只有 0 / 25 / 50 / 75 / 100 五档，拖滑块时一格一格跳。
    /// 亚克力板本来就不该像玻璃那样连续变薄，五档足够表达"实心 → 半透 → 最薄"。
    /// </summary>
    public static double AcrylicAlpha = 0;

    public static readonly double[] AcrylicSteps = { 0, 25, 50, 75, 100 };

    public static double SnapAcrylic(double v)
    {
        double best = 0, bestD = double.MaxValue;
        foreach (var s in AcrylicSteps)
        {
            double d = Math.Abs(s - v);
            if (d < bestD) { bestD = d; best = s; }
        }
        return best;
    }

    /// <summary>
    /// 亚克力板的底色（不透明，alpha 255）。这是那块板"本身的颜色"，
    /// 不是叠在玻璃上的淡洗 —— 所以桌面壁纸透不上来。
    /// 取值都往深里压了一档：白字要能在上面读得清楚，同时还得一眼看出是哪个色。
    /// </summary>
    public static Color AcrylicBase(string name) => name switch
    {
        "white" => C("f3f5f9"),
        "black" => C("15171d"),
        "red" => C("8f3339"),
        "green" => C("24604a"),
        "blue" => C("26558c"),
        "yellow" => C("e0b24a"),
        "purple" => C("4e3488"),
        // 3.3.17：自定义色 —— 用户选什么就是什么，不再替他压深一档。
        // 取色页里能看到最终色块，选亮色自然会用墨字（见 AcrylicWhiteText）。
        _ => IsCustom(name) ? C(name) : C("f3f5f9"),
    };

    /// <summary>这个颜色有多亮（0 黑 ~ 1 白）。按人眼感受加权，用来决定白字还是墨字。</summary>
    public static double Luma(Color c) => (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255.0;

    /// <summary>这块亚克力板该配白字还是墨字：白/黄是亮板用墨字，其余是暗板用白字。</summary>
    public static bool AcrylicWhiteText(string name) =>
        IsCustom(name) ? Luma(AcrylicBase(name)) < 0.60
                       : name is "black" or "red" or "green" or "blue" or "purple";

    /// <summary>HSV → RGB（h 0–360，s/v 0–1），取色页用。</summary>
    public static Color HsvToRgb(double h, double s, double v)
    {
        h = ((h % 360) + 360) % 360;
        s = Math.Clamp(s, 0, 1);
        v = Math.Clamp(v, 0, 1);
        double c = v * s;
        double x = c * (1 - Math.Abs((h / 60.0) % 2 - 1));
        double m = v - c;
        double r = 0, g = 0, b = 0;
        if (h < 60) { r = c; g = x; }
        else if (h < 120) { r = x; g = c; }
        else if (h < 180) { g = c; b = x; }
        else if (h < 240) { g = x; b = c; }
        else if (h < 300) { r = x; b = c; }
        else { r = c; b = x; }
        return Color.FromRgb(
            (byte)Math.Round((r + m) * 255),
            (byte)Math.Round((g + m) * 255),
            (byte)Math.Round((b + m) * 255));
    }

    /// <summary>RGB → HSV，打开取色页时把当前板色还原成三个滑块的位置。</summary>
    public static void RgbToHsv(Color c, out double h, out double s, out double v)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
        double d = max - min;
        v = max;
        s = max <= 0 ? 0 : d / max;
        if (d <= 0) { h = 0; return; }
        if (max == r) h = 60 * (((g - b) / d) % 6);
        else if (max == g) h = 60 * ((b - r) / d + 2);
        else h = 60 * ((r - g) / d + 4);
        if (h < 0) h += 360;
    }

    public static string Hex(Color c) => "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2");

    /// <summary>色块按钮上显示的那个圆点颜色（就是亚克力底色本身）。</summary>
    public static Color ChipColor(string name) => AcrylicBase(name);

    /// <summary>两个颜色按比例混（用来算色块按钮上的预览色：那块玻璃叠上这个色相之后的实际颜色）。</summary>
    public static Color Mix(Color a, Color b, double t)
    {
        t = Math.Clamp(t, 0, 1);
        return Color.FromRgb(
            (byte)Math.Round(a.R * (1 - t) + b.R * t),
            (byte)Math.Round(a.G * (1 - t) + b.G * t),
            (byte)Math.Round(a.B * (1 - t) + b.B * t));
    }

    public static Color C(string hex, byte alpha = 255)
    {
        hex = hex.TrimStart('#');
        byte r = Convert.ToByte(hex.Substring(0, 2), 16);
        byte g = Convert.ToByte(hex.Substring(2, 2), 16);
        byte b = Convert.ToByte(hex.Substring(4, 2), 16);
        return Color.FromArgb(alpha, r, g, b);
    }

    public static Palette Make(bool dark)
    {
        // 亚克力模式下"用白字还是墨字"由板子的颜色决定，不再由 Dark 决定；
        // 所以先把 dark 归一成 dark（白字）再建配色，界面其它所有按 Dark 分流的地方
        // （边光、阴影、字的明暗）就自动跟着板子走。
        bool w = Acrylic ? AcrylicWhiteText(AccentName) : dark;

        var p = w ? new Palette
        {
            Dark = true,
            // 液态 · 深色：底子是带一点靛蓝的墨黑，字用冷白，强调色偏天青
            Ink = C("f4f8ff"),
            // 4.1.3：副文字墨色 b9cde8 → dce7f7。实测（设置面板 68% 通透、压在壁纸最亮的一块
            // #676767 上）旧值只有 3.57:1，低于 4.5；新值 4.53:1。再暗一档（d3e0f2）只有 4.23:1。
            // 深色壁纸区域两种都够（>7:1），所以取"最坏情况刚好过线"的那个值。
            Muted = C("dce7f7"),
            Blue = C("8ccaff"),
            Hot = C("ff8f72"),
            // 3.3.19：深色液态玻璃里"底"用到的颜色全部去蓝 —— 分隔线、输入胶囊、卡片底
            // 原来都是墨蓝（#a9c8ff / #0b1120 / #0f1836），整窗底色就成了"深蓝黑"。
            // 强调色（今天的日期、勾选圈、按钮）照旧是天蓝，深色模式里那一抹蓝是"点"，不是"底"。
            Line = C("ffffff", 0x22),
            Hover = C("ffffff", 0x1a),
            Field = C("0a0a0a", 0x3a),
            Edge = C("ffffff", 0x3c),
            Base = C("141414"),
            BlueDeep = C("2f7bff"),
            Glow = C("4e8dff"),
            Inner = C("000000", 0x30),
        } : new Palette
        {
            Dark = false,
            // 液态 · 浅色：底子是冷白，墨色偏石板蓝，强调色是高饱和天蓝
            Ink = C("111c33"),
            Muted = C("33445f"),
            Blue = C("0a6bff"),
            Hot = C("e2503a"),
            Line = C("1b3157", 0x1e),
            Hover = C("ffffff", 0x3a),
            Field = C("ffffff", 0x36),
            Edge = C("ffffff", 0x68),
            Base = C("f7faff"),
            BlueDeep = C("0a5ce0"),
            Glow = C("7fb2ff"),
            Inner = C("1b3157", 0x14),
        };

        // 液态玻璃的强调色：和 3.3.14 一模一样，不随材质变。
        p.SelTop = C("4FA8FF");
        p.SelBottom = C("0A5FD8");
        p.OnSel = C("ffffff");
        p.Seat = C("0B4FC8");
        p.CheckFrom = C("2799ff");
        p.CheckTo = C("0062df");
        p.OnCheck = C("ffffff");
        p.CheckRing = w ? C("8FDFFF") : C("4E7FC8");
        p.SliderFrom = C("59c2ff");
        p.SliderTo = C("1f5fe0");
        p.SliderGlow = C("4a9bff");

        if (Acrylic)
        {
            // 亚克力：一套单色强调（墨 / 白），底色就是那块板的颜色。
            p.Base = AcrylicBase(AccentName);
            p.Edge = C("ffffff", 0x50);
            // 副文字（星期表头、占位符、"0/2"）也去掉冷蓝，只留明暗
            p.Muted = w ? C("ffffff", 0xC4) : C("1b2436", 0xC0);
            p.Hot = w ? C("ffb0a0") : C("c0392b");
            if (w)
            {
                p.Blue = C("eaf0fa");
                p.BlueDeep = C("ffffff");
                p.Glow = C("0b0e14");
                p.SelTop = C("ffffff");
                p.SelBottom = C("d8dfea");
                p.OnSel = C("101826");
                p.Seat = C("000000");
                p.CheckFrom = C("ffffff");
                p.CheckTo = C("d8dfea");
                p.OnCheck = C("101826");
                p.CheckRing = C("eaf0fa");
                p.SliderFrom = C("ffffff");
                p.SliderTo = C("c3ccda");
                p.SliderGlow = C("ffffff");
                // 深色板上，胶囊比板子"淡一档"，不是比板子更黑
                p.Field = C("ffffff", 0x1c);
                p.Hover = C("ffffff", 0x1c);
                p.Line = C("ffffff", 0x26);
            }
            else
            {
                p.Blue = C("1b2c46");
                p.BlueDeep = C("10203a");
                p.Glow = C("1b2c46");
                p.SelTop = C("2e3a4e");
                p.SelBottom = C("101826");
                p.OnSel = C("ffffff");
                p.Seat = C("0a0f18");
                p.CheckFrom = C("2e3a4e");
                p.CheckTo = C("101826");
                p.OnCheck = C("ffffff");
                p.CheckRing = C("1b2c46");
                p.SliderFrom = C("4a5670");
                p.SliderTo = C("1a2434");
                p.SliderGlow = C("2e3a4e");
                // 亮板上，胶囊是"更白的一层"，和板子只差一点点
                p.Field = C("ffffff", 0x5c);
                p.Hover = C("ffffff", 0x5c);
                p.Line = C("1b3157", 0x1e);
            }
        }

        return p;
    }

    /// <summary>
    /// 卡片底色，严格照原版 style.css 的公式：
    /// 浅色 --alpha = 1 - 通透度/100；深色 --alpha = .18 + .82 * (1 - 通透度/100)。
    /// 原版默认通透度 83 → 17% 白，所以玻璃是很透的，颜色主要来自被放大饱和度的背景。
    /// </summary>
    public Color Veil(double alphaPercent)
    {
        double t = 1 - alphaPercent / 100.0;
        double a = Dark ? .18 + .82 * t : t;
        a = Math.Max(0, Math.Min(1, a));
        return Color.FromArgb((byte)Math.Round(a * 255), Base.R, Base.G, Base.B);
    }

    public SolidColorBrush B(Color c) { var b = new SolidColorBrush(c); return b; }
    public SolidColorBrush InkB => B(Ink);


    /// <summary>
    /// 液态玻璃的"胶囊内里"：上沿亮一丝、下沿沉一丝的竖向渐变。
    /// 只有一层纯色时胶囊看着像贴纸；这道几帧之内看不出来的渐变，才让它像一块有厚度的玻璃。
    /// </summary>
    public Brush Pill(double topBoost = 0x24)
    {
        // 3.2 起去掉斜光：概念图的胶囊是一块干净的磨砂白玻璃，
        // 只保留"上沿亮一丝、下沿沉一丝"的竖向渐变来交代厚度。
        var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        int a0 = Math.Min(255, (int)Field.A + (int)topBoost);
        int a1 = Math.Max(0, (int)Field.A - 0x05);
        g.GradientStops.Add(new GradientStop(Color.FromArgb((byte)a0, Field.R, Field.G, Field.B), 0));
        g.GradientStops.Add(new GradientStop(Color.FromArgb((byte)Field.A, Field.R, Field.G, Field.B), 0.55));
        g.GradientStops.Add(new GradientStop(Color.FromArgb((byte)a1, Field.R, Field.G, Field.B), 1));
        return g;
    }
}

public static class UI
{
    public static readonly FontFamily UiFont =
        new("Segoe UI Variable Text, Microsoft YaHei UI, Microsoft YaHei, Segoe UI, Arial");

    // ---------- 4.1.2：动效 token（全应用唯一一套，别再各处自定） ----------
    // 曲线用真·三次贝塞尔（KeySpline 那套控制点），WPF 自带的 CubicEase 只有 EaseOut/InOut 两档，
    // 收尾太软 —— 用户能感觉到"慢半拍"。这里按设计方案 §6 的四个值各建一条。
    public sealed class BezierEase : IEasingFunction
    {
        readonly double _x1, _y1, _x2, _y2;
        public BezierEase(double x1, double y1, double x2, double y2) { _x1 = x1; _y1 = y1; _x2 = x2; _y2 = y2; }
        public double Ease(double x)
        {
            if (x <= 0) return 0;
            if (x >= 1) return 1;
            // x(t) 单调 → 二分求 t，再取 y(t)。40 次足够 1e-7 精度，开销可以忽略。
            double lo = 0, hi = 1, t = x;
            for (int i = 0; i < 40; i++)
            {
                t = (lo + hi) / 2;
                double xt = Bez(t, _x1, _x2);
                if (xt < x) lo = t; else hi = t;
            }
            return Bez(t, _y1, _y2);
        }
        static double Bez(double t, double a, double b)
        {
            double u = 1 - t;
            return 3 * u * u * t * a + 3 * u * t * t * b + t * t * t;
        }
    }

    /// <summary>一切入场、落位、展开（0.23, 1, 0.32, 1）。</summary>
    public static readonly IEasingFunction Ease = new BezierEase(0.23, 1, 0.32, 1);
    /// <summary>屏幕内位移、折叠（0.77, 0, 0.175, 1）。</summary>
    public static readonly IEasingFunction EaseInOut = new BezierEase(0.77, 0, 0.175, 1);
    /// <summary>只用于颜色过渡（0.4, 0, 0.2, 1）。</summary>
    public static readonly IEasingFunction EaseSoft = new BezierEase(0.4, 0, 0.2, 1);
    /// <summary>4.2.0：轻微过冲的回弹曲线（0.22, 1.24, 0.36, 1）。只给"落位"用 ——
    /// 浮层弹出、提示条、胶囊入场。过冲量小（终点 1 只越过去一点点），不做弹跳玩具。</summary>
    public static readonly IEasingFunction EaseSpring = new BezierEase(0.22, 1.24, 0.36, 1);

    // ---------- 4.1.2：动效三档（设置里可选） ----------
    // 2 = 完整、1 = 精简（去掉弹性/装饰性缩放，只留位移与淡入淡出）、0 = 关闭（一切瞬时）。
    // 系统"显示动画"关掉时，完整档自动降成精简 —— 尊重系统设置，但不至于变哑巴。
    public static int Motion = 2;
    public static bool MotionOn => Motion > 0 && SystemParameters.ClientAreaAnimation;
    /// <summary>4.1.0：上一次输入源是不是键盘（焦点环只在键盘到达时画）。存在 Tap 上，这里做个别名。</summary>
    public static bool KeyboardNav { get => Tap.KeyboardNav; set => Tap.KeyboardNav = value; }
    public static bool AnimSoft => Motion > 1 && SystemParameters.ClientAreaAnimation;
    /// <summary>键盘发起的动作不做动画（emil 硬门：键盘要的是即时）。</summary>
    public static TimeSpan T(double ms, bool keyboard = false)
        => TimeSpan.FromMilliseconds(keyboard ? 0 : (MotionOn ? ms : 0));

    /// <summary>
    /// 4.1.3：时长 token（《交互设计方案 §6》那张表，一处定义、全应用引用）。
    /// 以前每个窗口自己写 190 / 320 / 230 / 340，改一个"日期卡弹出来多快"要翻三个文件。
    /// </summary>
    public static class Dur
    {
        public const int Press = 90;        // 按下
        public const int Release = 140;     // 松开
        public const int Hover = 120;       // 悬停 / 颜色过渡（EaseSoft）
        public const int State = 160;       // 勾选、开关、状态切换
        public const int RowIn = 140;       // 行出现
        public const int RowOut = 160;      // 行消失
        public const int Scroll = 220;      // 列表滚动一格
        public const int CardIn = 220;      // 日期卡 / 小窗弹出
        public const int CardOut = 150;     // 日期卡 / 小窗收起
        public const int PanelIn = 240;     // 设置面板弹出
        public const int PanelOut = 180;    // 设置面板收起
        public const int FoldIn = 260;      // 日历折叠
        public const int FoldOut = 230;
        public const int FlashIn = 150;     // 底部提示条
        public const int FlashOut = 180;
        public const int JumpHl = 600;      // 跳转定位高亮淡出
        // 4.2.0：浮层"弹出"这一段单独一支（素日 2.0 的 --d-pop 190 / 收起 130）
        public const int Pop = 190;         // 浮层入场（缩放 + 上落，EaseSpring）
        public const int PopOut = 130;      // 浮层收起（比入场快，EaseOut）
        public const int Chip = 200;        // 胶囊入场（上移 4px + 淡入）
    }
    /// <summary>
    /// 虹彩（iridescent）描边：一头青、中间白、一头淡紫。
    /// 概念图的边不是一根纯白线，而是一圈微微散色的光；边有色，玻璃才"有折射"。
    /// </summary>
    public static Brush Iri(bool dark, double a = 0.8)
    {
        byte A = (byte)Math.Round(Math.Clamp(a, 0, 1) * 255);
        byte A2 = (byte)Math.Round(A * 0.78);
        byte A3 = (byte)Math.Round(A * 0.66);
        // 3.3：方向从斜向改成水平。概念图那圈边光是"左边偏青、右边偏紫"地横向散色，
        // 斜向渐变会在 1px 细边上被看成一道斜光（正是用户去掉的那层），横向才干净。
        var g = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0.5),
            EndPoint = new Point(1, 0.5),
            MappingMode = BrushMappingMode.RelativeToBoundingBox,
        };
        if (dark)
        {
            g.GradientStops.Add(new GradientStop(Color.FromArgb(A, 0x9D, 0xF0, 0xFF), 0));
            g.GradientStops.Add(new GradientStop(Color.FromArgb(A2, 0xFF, 0xFF, 0xFF), 0.34));
            g.GradientStops.Add(new GradientStop(Color.FromArgb(A3, 0xB4, 0x9C, 0xFF), 0.68));
            g.GradientStops.Add(new GradientStop(Color.FromArgb(A, 0xFF, 0x9B, 0xE6), 1));
        }
        else
        {
            g.GradientStops.Add(new GradientStop(Color.FromArgb(A, 0xFF, 0xFF, 0xFF), 0));
            g.GradientStops.Add(new GradientStop(Color.FromArgb(A2, 0xCB, 0xE7, 0xFF), 0.34));
            g.GradientStops.Add(new GradientStop(Color.FromArgb(A3, 0xE6, 0xDA, 0xFF), 0.66));
            g.GradientStops.Add(new GradientStop(Color.FromArgb(A, 0xFF, 0xFF, 0xFF), 1));
        }
        return g;
    }

    /// <summary>
    /// 边缘光（edge light）：上沿白、下沿带色。概念图里的胶囊不是"一圈均匀的白线"，
    /// 而是上沿一道白光、下沿一道青色/蓝色的反光 —— 光从上面来，玻璃才有体积。
    /// 这是竖向的边光，不是斜向扫光。
    /// </summary>
    public static Brush Edge(bool dark, double a = 1.0)
    {
        // 3.3.15：亚克力模式下这条边必须中性。液态玻璃那条边尾端带一点青
        // （概念图的"折射"），压在红板/黑板上就是一圈"偏蓝的线"。
        if (Palette.Acrylic) return EdgeNeutral(dark, a);
        byte A = (byte)Math.Round(Math.Clamp(a, 0, 1) * 255);
        byte A2 = (byte)Math.Round(A * 0.62);
        var g = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(0, 1),
            MappingMode = BrushMappingMode.RelativeToBoundingBox,
        };
        if (dark)
        {
            g.GradientStops.Add(new GradientStop(Color.FromArgb(A, 0xFF, 0xFF, 0xFF), 0));
            g.GradientStops.Add(new GradientStop(Color.FromArgb(A2, 0xCF, 0xEC, 0xFF), 0.42));
            g.GradientStops.Add(new GradientStop(Color.FromArgb((byte)Math.Round(A * 0.86), 0x86, 0xE4, 0xFF), 1));
        }
        else
        {
            g.GradientStops.Add(new GradientStop(Color.FromArgb(A, 0xFF, 0xFF, 0xFF), 0));
            g.GradientStops.Add(new GradientStop(Color.FromArgb(A2, 0xF4, 0xF8, 0xFF), 0.45));
            g.GradientStops.Add(new GradientStop(Color.FromArgb((byte)Math.Round(A * 0.82), 0xDC, 0xE9, 0xFF), 1));
        }
        return g;
    }

    /// <summary>亚克力用的中性边光：上沿白、下沿略沉，完全不带色相。</summary>
    public static Brush EdgeNeutral(bool dark, double a = 1.0)
    {
        byte A = (byte)Math.Round(Math.Clamp(a, 0, 1) * 255);
        byte A2 = (byte)Math.Round(A * 0.66);
        var g = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(0, 1),
            MappingMode = BrushMappingMode.RelativeToBoundingBox,
        };
        if (dark)
        {
            g.GradientStops.Add(new GradientStop(Color.FromArgb(A, 0xFF, 0xFF, 0xFF), 0));
            g.GradientStops.Add(new GradientStop(Color.FromArgb(A2, 0xF6, 0xF8, 0xFC), 0.45));
            g.GradientStops.Add(new GradientStop(Color.FromArgb((byte)Math.Round(A * 0.80), 0xD8, 0xDF, 0xEA), 1));
        }
        else
        {
            g.GradientStops.Add(new GradientStop(Color.FromArgb(A, 0xFF, 0xFF, 0xFF), 0));
            g.GradientStops.Add(new GradientStop(Color.FromArgb(A2, 0xF8, 0xFA, 0xFD), 0.45));
            g.GradientStops.Add(new GradientStop(Color.FromArgb((byte)Math.Round(A * 0.80), 0xE1, 0xE7, 0xEF), 1));
        }
        return g;
    }

    /// <summary>角落的一团柔光（左上偏白、右下偏紫），玻璃的"环境光反射"。</summary>
    public static Brush Bloom(Color c, double cx, double cy, double rx, double ry)
    {
        var b = new RadialGradientBrush
        {
            MappingMode = BrushMappingMode.RelativeToBoundingBox,
            Center = new Point(cx, cy),
            GradientOrigin = new Point(cx, cy),
            RadiusX = rx,
            RadiusY = ry,
        };
        b.GradientStops.Add(new GradientStop(c, 0));
        b.GradientStops.Add(new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 1));
        return b;
    }

    // 3.4：提示气泡跟着主题走 —— 浅色玻璃配墨黑气泡，深色玻璃配奶白气泡。
    // 走 DynamicResource：换主题只换应用资源里那三个刷子，已经弹出的气泡会重新解析。
    // （早先直接改 SolidColorBrush.Color，但 Style 里的刷子会被冻结，一改就抛异常、程序当场退出。）

    /// <summary>气泡跟着"板面亮不亮"走：浅板给墨黑气泡，深板给奶白气泡，两边都够对比。</summary>
    public static void TipColors(Application app, Palette pal)
    {
        bool lightBoard = pal == null || (pal.Ink.R * 0.299 + pal.Ink.G * 0.587 + pal.Ink.B * 0.114) < 140;
        Color bg, ink, line;
        if (lightBoard)
        {
            bg = Color.FromArgb(0xF3, 0x1B, 0x22, 0x33);
            ink = Color.FromArgb(0xF6, 0xF8, 0xFB, 0xFF);
            line = Color.FromArgb(0x2E, 0xFF, 0xFF, 0xFF);
        }
        else
        {
            bg = Color.FromArgb(0xF5, 0xFA, 0xFB, 0xFD);
            ink = Color.FromArgb(0xFF, 0x16, 0x21, 0x36);
            line = Color.FromArgb(0x22, 0x1A, 0x2A, 0x46);
        }
        if (app == null) return;
        app.Resources["TipBg"] = new SolidColorBrush(bg);
        app.Resources["TipInk"] = new SolidColorBrush(ink);
        app.Resources["TipLine"] = new SolidColorBrush(line);
    }
    /// <summary>玻璃风格的提示气泡，替掉系统默认的白色方框。</summary>
    public static Style TipStyle()
    {
        var s = new Style(typeof(System.Windows.Controls.ToolTip));
        s.Setters.Add(new Setter(System.Windows.Controls.ToolTip.BackgroundProperty, new DynamicResourceExtension("TipBg")));
        s.Setters.Add(new Setter(System.Windows.Controls.ToolTip.ForegroundProperty, new DynamicResourceExtension("TipInk")));
        s.Setters.Add(new Setter(System.Windows.Controls.ToolTip.BorderBrushProperty, new DynamicResourceExtension("TipLine")));
        s.Setters.Add(new Setter(System.Windows.Controls.ToolTip.BorderThicknessProperty, new Thickness(1)));
        s.Setters.Add(new Setter(System.Windows.Controls.ToolTip.FontFamilyProperty, UiFont));
        s.Setters.Add(new Setter(System.Windows.Controls.ToolTip.FontSizeProperty, 12.0));
        s.Setters.Add(new Setter(System.Windows.Controls.ToolTip.PaddingProperty, new Thickness(9, 5, 9, 6)));
        s.Setters.Add(new Setter(System.Windows.Controls.ToolTip.HasDropShadowProperty, false));
        s.Setters.Add(new Setter(Control.TemplateProperty, TipTemplate()));
        return s;
    }

    static ControlTemplate TipTemplate()
    {
        var t = new ControlTemplate(typeof(System.Windows.Controls.ToolTip));
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(9));
        border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(System.Windows.Controls.ToolTip.BackgroundProperty));
        border.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(System.Windows.Controls.ToolTip.BorderBrushProperty));
        border.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(System.Windows.Controls.ToolTip.BorderThicknessProperty));
        border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(System.Windows.Controls.ToolTip.PaddingProperty));
        var inner = new FrameworkElementFactory(typeof(System.Windows.Controls.ContentPresenter));
        inner.SetValue(System.Windows.Controls.ContentPresenter.ContentProperty,
            new TemplateBindingExtension(System.Windows.Controls.ToolTip.ContentProperty));
        border.AppendChild(inner);
        t.VisualTree = border;
        return t;
    }

    public static TextBlock T(string text, double size, Brush fg, double weight = 400, double? lineHeight = null)
    {
        var t = new TextBlock
        {
            Text = text,
            FontFamily = UiFont,
            FontSize = size,
            Foreground = fg,
            FontWeight = FontWeight.FromOpenTypeWeight((int)weight),
            TextWrapping = TextWrapping.NoWrap,
        };
        if (lineHeight.HasValue) { t.LineHeight = lineHeight.Value; t.LineStackingStrategy = LineStackingStrategy.BlockLineHeight; }
        return t;
    }

    public static FrameworkElement Icon(string data, double px, Brush stroke, double thickness = 1.7)
    {
        var p = new Path
        {
            Data = Geometry.Parse(data),
            Stroke = stroke,
            StrokeThickness = thickness,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            Fill = null,
            Stretch = Stretch.None,
            SnapsToDevicePixels = false,
        };
        var host = new Grid { Width = 24, Height = 24, ClipToBounds = false };
        host.Children.Add(p);
        return new Viewbox
        {
            Width = px,
            Height = px,
            Stretch = Stretch.Uniform,
            Child = host,
            SnapsToDevicePixels = false,
        };
    }

    public static void ColorTo(SolidColorBrush brush, Color target, double ms = 150)
    {
        if (brush.IsFrozen) return;
        if(!UI.MotionOn)ms=0;
        brush.BeginAnimation(SolidColorBrush.ColorProperty,
            new ColorAnimation(target, TimeSpan.FromMilliseconds(ms)) { EasingFunction = Ease });
    }

    public static void Anim(DependencyObject target, DependencyProperty prop, double to, double ms, IEasingFunction ease = null)
    {
        if(!UI.MotionOn)ms=0;
        var d = new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = ease ?? Ease };
        if (target is UIElement el) el.BeginAnimation(prop, d);
    }

    // ================= 4.2.0 浮层弹出的统一动作 =================
    // 素日 2.0 的弹层是"从 0.96 放大到 1、同时从上方 2px 落到位、带一点回弹"。
    // 清笺以前每个浮层各写一段（昨日面板是淡入 + 上落 5，色板是 Popup 自带的 Fade，
    // 重点标记窗干脆是瞬现），节奏散、也都没有"弹一下"的那口气。
    // 这里只动 RenderTransform + Opacity：不参与布局，绝不把旁边的内容顶开，
    // 也不会碰玻璃层（壁纸取样按窗口真实位置算，缩放整块卡片会让取样错位）。

    /// <summary>把一个已经进场、但还没露面的浮层"弹"出来。</summary>
    public static void PopIn(UIElement el, double from = 0.96, double dy = -2, int ms = Dur.Pop, Point? origin = null)
    {
        if (el == null) return;
        if (!MotionOn)
        {
            el.BeginAnimation(UIElement.OpacityProperty, null);
            el.RenderTransform = null;
            el.Opacity = 1;
            return;
        }
        var sc = new ScaleTransform(from, from);
        var tr = new TranslateTransform(0, dy);
        var g = new TransformGroup();
        g.Children.Add(sc);
        g.Children.Add(tr);
        el.RenderTransformOrigin = origin ?? new Point(.5, .5);
        el.RenderTransform = g;
        el.Opacity = 1;
        var span = TimeSpan.FromMilliseconds(ms);
        // 精简档（Motion=1）不要那一下回弹：还是放大落位，但走普通 ease-out，不越过 1。
        IEasingFunction settle = AnimSoft ? EaseSpring : Ease;
        el.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, span) { EasingFunction = Ease });
        var sx = new DoubleAnimation(1, span) { EasingFunction = settle };
        sc.BeginAnimation(ScaleTransform.ScaleXProperty, sx);
        sc.BeginAnimation(ScaleTransform.ScaleYProperty, (DoubleAnimation)sx.Clone());
        tr.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, span) { EasingFunction = settle });
        sx.Completed += (_, _) =>
        {
            try
            {
                sc.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                sc.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                tr.BeginAnimation(TranslateTransform.YProperty, null);
                if (ReferenceEquals(el.RenderTransform, g)) el.RenderTransform = null;
            }
            catch { }
        };
    }

    /// <summary>浮层收起：比入场短一截、往回收一点点再消失（退出永远比进入快）。</summary>
    public static void PopOut(UIElement el, Action done = null, int ms = Dur.PopOut, double to = .98, double dy = -1)
    {
        if (el == null) { done?.Invoke(); return; }
        if (!MotionOn)
        {
            el.BeginAnimation(UIElement.OpacityProperty, null);
            el.RenderTransform = null;
            el.Opacity = 1;
            done?.Invoke();
            return;
        }
        var sc = new ScaleTransform(1, 1);
        var tr = new TranslateTransform(0, 0);
        var g = new TransformGroup();
        g.Children.Add(sc);
        g.Children.Add(tr);
        el.RenderTransformOrigin = new Point(.5, .5);
        el.RenderTransform = g;
        var span = TimeSpan.FromMilliseconds(ms);
        var fade = new DoubleAnimation(0, span) { EasingFunction = Ease };
        fade.Completed += (_, _) =>
        {
            try
            {
                el.BeginAnimation(UIElement.OpacityProperty, null);
                if (ReferenceEquals(el.RenderTransform, g)) el.RenderTransform = null;
                el.Opacity = 1;
            }
            catch { }
            done?.Invoke();
        };
        el.BeginAnimation(UIElement.OpacityProperty, fade);
        sc.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(to, span) { EasingFunction = Ease });
        sc.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(to, span) { EasingFunction = Ease });
        tr.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(dy, span) { EasingFunction = Ease });
    }

    /// <summary>胶囊这类小东西的入场：从上方 4px 落下来（素日 carry-chip 的 chipIn）。</summary>
    public static void ChipIn(UIElement el, double dy = -4, int ms = Dur.Chip)
        => PopIn(el, 1, dy, ms);

    // ================= 4.2.2 独立小窗（资料库 / 随手记 / 计划管理）的出入 =================
    // 这三扇是真正的 Win32 窗，玻璃底色是单独一层、壁纸按窗口真实位置取样 ——
    // 跟 PopIn 那样缩整整一块，底下的桌面会跟着一起缩小（看着就是"桌面错位"）。
    // 所以窗级只做"淡入 + 从下方 8px 托上来"，缩放留给窗内的卡片（设置面板 / 日期卡 / 色板）。

    /// <summary>独立小窗的内容层入场：淡入 + 自下方 dy 托上来。</summary>
    public static void RiseIn(UIElement el, double dy = 8, int ms = Dur.Pop)
    {
        if (el == null) return;
        if (!MotionOn)
        {
            el.BeginAnimation(UIElement.OpacityProperty, null);
            el.RenderTransform = null;
            el.Opacity = 1;
            return;
        }
        var tr = new TranslateTransform(0, dy);
        el.RenderTransform = tr;
        el.Opacity = 1;
        var span = TimeSpan.FromMilliseconds(ms);
        IEasingFunction settle = AnimSoft ? EaseSpring : Ease;
        el.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, span) { EasingFunction = Ease });
        var a = new DoubleAnimation(0, span) { EasingFunction = settle };
        a.Completed += (_, _) =>
        {
            try
            {
                tr.BeginAnimation(TranslateTransform.YProperty, null);
                if (ReferenceEquals(el.RenderTransform, tr)) el.RenderTransform = null;
            }
            catch { }
        };
        tr.BeginAnimation(TranslateTransform.YProperty, a);
    }

    /// <summary>独立小窗收起：内容层先淡下去（130ms）再真的 Hide，不要"啪一下没了"。</summary>
    public static void RiseOut(UIElement el, Action done, int ms = Dur.PopOut)
        => PopOut(el, done, ms, 1, 0);   // to=1、dy=0：退出不缩放，窗框尺寸不能跟着动
}

/// <summary>
/// 一块"按下去不算拖窗口"的底板：只用来给需要自己处理按住/拖动的控件做外壳。
/// 窗口层的拖动逻辑看到它就不接管（和 Tap 同样的豁免），但本身不带点击、悬停那套行为。
/// </summary>
public class NoDragBorder : Border { }

/// <summary>可点的玻璃按钮：悬停 / 按下动效都在这里统一处理。</summary>
public class Tap : Border
{
    public event Action Clicked;

    /// <summary>鼠标进出（用来做"退出"按钮悬停变红这类细节）。</summary>
    public event Action<bool> HoverChanged;
    public bool Interactive = true;
    readonly SolidColorBrush _bg = new(Colors.Transparent);
    Color _hoverColor;
    readonly ScaleTransform _scale = new(1, 1);
    bool _down;

    /// <summary>常亮底色（锁、置顶这类开关按钮的"已开启"底）。
    /// 4.2.1：必须走 SetBase 改，不要直接 Background = new SolidColorBrush(...) ——
    /// 直接换 Background 会把内部这支做悬停渐变的笔刷一起换掉，那颗按钮从此再也不会亮，
    /// 而"锁开着的按钮没有悬停反馈"正是最难被发现的那一类不一致。</summary>
    Color _baseColor = Colors.Transparent;

    /// <summary>4.2.0：按下时缩到多少。0 = 按盒宽自动分级
    /// （≤26 → .90、≤34 → .92、更大的 → .95）；素日 2.0 的按压缩放就是按尺寸分级，不是一律一个数。</summary>
    public double PressScale = 0;
    /// <summary>4.2.0：悬停时放大到多少。0 = 自动（≤32 的小图标 1.05，更大的 1，即不放大）。</summary>
    public double HoverScale = 0;

    /// <summary>4.2.1：换悬停底色（关闭按钮那种危险动作给一层淡淡的红底）。</summary>
    public void SetHover(Color c) => _hoverColor = c;

    /// <summary>4.2.1：设常亮底色，立刻渐变过去。
    /// 4.2.2：鼠标正停在这颗上也照样改 —— 以前"悬停时跳过"，于是点完那一瞬间画面停在旧色上
    /// （动效三档里选中的那一档，点完看着像没选中，要等鼠标移开才亮）。</summary>
    public void SetBase(Color c)
    {
        _baseColor = c;
        UI.ColorTo(_bg, IsMouseOver ? _hoverColor : c, 160);
    }
    public Color BaseColor => _baseColor;

    double EffPress => PressScale > 0 ? PressScale
        : (ActualWidth > 0 && ActualWidth <= 26 ? .90 : ActualWidth > 0 && ActualWidth <= 34 ? .92 : .95);
    double EffHover => HoverScale > 0 ? HoverScale
        : (ActualWidth > 0 && ActualWidth <= 32 ? 1.05 : 1);

    // 临时诊断：SHEERNOTE_TAP_DEBUG=1 时把点击事件写进 %TEMP%\sheernote_tap.log
    static readonly bool Dbg = Environment.GetEnvironmentVariable("SHEERNOTE_TAP_DEBUG") == "1";
    void Log(string s)
    {
        if (!Dbg) return;
        try
        {
            System.IO.File.AppendAllText(
                System.IO.Path.Combine(System.IO.Path.GetTempPath(), "sheernote_tap.log"),
                DateTime.Now.ToString("HH:mm:ss.fff") + " " + s + " | " + (DbgName ?? "?") + "\r\n");
        }
        catch { }
    }

    public string DbgName;

    // 4.1.0：键盘焦点环。只有"键盘走到这里"才画 —— 鼠标点击不会给 Border 键盘焦点，
    // 所以 IsKeyboardFocused 本身就是"键盘来的"判定。环画在 OnRender 里：不占布局、
    // 不改 BorderThickness（改了会把行高/胶囊宽度顶开一格）。
    public static Color FocusRingColor = Color.FromRgb(0x4E, 0x8F, 0xE0);
    public static void SetFocusRing(Color c) => FocusRingColor = c;

    /// <summary>4.1.0：上一次输入是键盘吗？鼠标点出来的焦点不画环（用户要"只在键盘操作时出现"）。</summary>
    public static bool KeyboardNav;

    static Tap()
    {
        try
        {
            InputManager.Current.PreProcessInput += (_, e) =>
            {
                if (e.StagingItem.Input is KeyEventArgs) KeyboardNav = true;
                else if (e.StagingItem.Input is MouseButtonEventArgs) KeyboardNav = false;
            };
        }
        catch { }
    }

    public Tap(Color hoverColor, double radius = 9)
    {
        _hoverColor = hoverColor;
        Background = _bg;
        CornerRadius = new CornerRadius(radius);
        Cursor = Cursors.Hand;
        RenderTransformOrigin = new Point(.5, .5);
        RenderTransform = _scale;
        FocusVisualStyle = null;
        Focusable=true;
        IsKeyboardFocusedChanged += (_, _) => InvalidateVisual();
        Loaded+=(_,_)=>{
            if(ToolTip is string hint) System.Windows.Automation.AutomationProperties.SetName(this,hint);
            else if(Child is TextBlock text)System.Windows.Automation.AutomationProperties.SetName(this,text.Text);
        };
        KeyDown+=(_,e)=>{
            if(e.OriginalSource==this && Interactive && (e.Key==Key.Space||e.Key==Key.Enter)){
                e.Handled=true;Clicked?.Invoke();
            }
        };
        MouseEnter += (_, _) =>
        {
            if (Interactive) UI.ColorTo(_bg, _hoverColor, 130);
            if (EffHover != 1) Press(EffHover, 130);
            HoverChanged?.Invoke(true);
        };
        MouseLeave += (_, _) => { UI.ColorTo(_bg, _baseColor, 140); Press(1, 150); _down = false; HoverChanged?.Invoke(false); };
        PreviewMouseLeftButtonDown += (_, e) =>
        {
            Log("down interactive=" + Interactive);
            if (!Interactive) return;
            _down = true;
            Press(EffPress, 90);
        };
        PreviewMouseLeftButtonUp += (_, e) =>
        {
            Log("up interactive=" + Interactive + " down=" + _down);
            if (!Interactive) { return; }
            Press(IsMouseOver && EffHover != 1 ? EffHover : 1, 140);
            if (_down) { _down = false; Log("click"); Clicked?.Invoke(); }
            e.Handled = true;
        };
    }

    public void SetHoverVisible(bool on)
    {
        if (!on) UI.ColorTo(_bg, _baseColor, 150);
    }

    /// <summary>4.1.0：键盘焦点环 —— 内圈 1.5px 蓝 70%，外圈一层散开的蓝光。
    /// 4.2.0：外圈 3 → 4.5px、浓度 0x33 → 0x38（素日 2.0 的 focus-visible 是 1.5 + 4.5 双圈），
    /// 键盘走到哪儿，一眼就能在玻璃上找到。</summary>
    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (!IsKeyboardFocused || !KeyboardNav) return;
        double w = ActualWidth, h = ActualHeight;
        if (w < 4 || h < 4) return;
        var c = FocusRingColor;
        var outer = new Pen(new SolidColorBrush(Color.FromArgb(0x38, c.R, c.G, c.B)), 4.5);
        var inner = new Pen(new SolidColorBrush(Color.FromArgb(0xB3, c.R, c.G, c.B)), 1.5);
        outer.Freeze(); inner.Freeze();
        double inset = 1.5;
        var rect = new Rect(inset, inset, w - inset * 2, h - inset * 2);
        double r = Math.Max(0, CornerRadius.TopLeft - 0.5);
        dc.DrawRoundedRectangle(null, outer, rect, r, r);
        dc.DrawRoundedRectangle(null, inner, rect, r, r);
    }

    void Press(double to, double ms)
    {
        if(!UI.MotionOn)return;
        _scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = UI.Ease });
        _scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = UI.Ease });
    }

    public void Pulse()
    {
        if(!UI.MotionOn)return;
        _scale.ScaleX = 1; _scale.ScaleY = 1;
        var a = new DoubleAnimationUsingKeyFrames();
        a.KeyFrames.Add(new EasingDoubleKeyFrame(.8, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        a.KeyFrames.Add(new EasingDoubleKeyFrame(1.13, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(120))) { EasingFunction = UI.Ease });
        a.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(270))) { EasingFunction = UI.Ease });
        _scale.BeginAnimation(ScaleTransform.ScaleXProperty, a);
        _scale.BeginAnimation(ScaleTransform.ScaleYProperty, a.Clone());
    }
}
