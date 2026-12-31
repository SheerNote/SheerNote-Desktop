using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;

namespace SheerNote;

/// <summary>
/// 无边框玻璃窗口基类。
/// 关键点：窗口按逐像素透明绘制，圆角由几何裁剪完成（抗锯齿），
/// 因此卡片以外、圆角以内的区域是完全透明的 —— 不会再有矩形残留像素。
/// 八向缩放由自己做，没有系统最小尺寸限制，可以像资源管理器那样拖到很小。
/// </summary>
public abstract class GlassWindow : Window
{
    protected readonly Store Store;
    protected Palette Pal;

    readonly Grid _outer = new();
    readonly Rectangle _hit = new();
    protected readonly Grid Root = new();          // 圆角裁剪层
    protected readonly Grid _card = new();         // 真正的玻璃卡片
    readonly Border _shadow = new();
    readonly Border _shadow2 = new();   // 外层大范围软投影：液态玻璃"浮在桌面上"的那层
    readonly Border _shadow3 = new();   // 接触影：板子比卡片小，只从底缘露头
    readonly Border _rim = new();       // 裁剪区之外的抗锯齿亮边（盖住几何裁剪的台阶）
    readonly Border _halo = new();      // 贴着边缘散出去的一圈彩光（深色蓝紫 / 浅色冷白）
    protected readonly GlassSurface Glass = new();
    readonly Border _contrastLayer=new(){IsHitTestVisible=false};
    protected readonly Grid ScaleLayer = new();    // 缩小时整体等比缩小的层
    protected readonly Grid Body = new();          // 内边距 + 内容

    /// <summary>窗口比卡片大出的一圈，用来画投影，并当作八向缩放的抓取带。</summary>
    protected double ShadowPad = 14;

    /// <summary>4.1.17：玻璃卡片本体的下沿在窗口坐标里的 Y（不含外面那圈投影留白）——
    /// 底部「添加计划」的贴边热区以它为准，窗口最下沿那点投影留白永远不算。</summary>
    internal double CardBottomY => ActualHeight - ShadowPad;

    public string Label { get; }
    protected double DesignW = 300;
    protected double DesignH = 372;
    protected double Radius = 26;
    protected double MinW = 132;
    protected double MinH = 96;
    protected double PadL = 21, PadT = 14, PadR = 21, PadB = 18;

    enum Zone { None, L, R, T, B, TL, TR, BL, BR }
    Zone _zone = Zone.None;
    bool _resizing;
    bool _dragging;
    bool _dragPending;
    Native.POINT _cursorStart;      // 按下时的鼠标位置（屏幕物理像素）
    Native.RECT _startRect;         // 按下时的窗口矩形（物理像素）
    // 3.6.8：缩放时上一帧的窗口矩形 —— 缩小让出来的那一圈要补画，否则上一帧的边光会留在屏幕上
    Native.RECT _lastRect;
    bool _hasLastRect;
    double _zoom = 1;

    protected GlassWindow(Store store, string label, Palette pal)
    {
        Store = store;
        Label = label;
        Pal = pal;

        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = SheerNote.Store.TaskButtons;
        SnapsToDevicePixels = false;
        UseLayoutRounding = false;
        WindowStartupLocation = WindowStartupLocation.Manual;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
        TextOptions.SetTextRenderingMode(this, TextRenderingMode.Grayscale);

        _hit.Fill = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0));
        _hit.Stretch = Stretch.Fill;

        Body.Margin = new Thickness(PadL, PadT, PadR, PadB);
        ScaleLayer.Children.Add(Body);

        _card.Margin = new Thickness(ShadowPad);
        _card.Children.Add(Glass);
        _card.Children.Add(_contrastLayer);
        _card.Children.Add(ScaleLayer);

        // 投影：三层对称软影，四边都必须出得来，底边最重。
        //
        // 3.3.6 之前是两层 BlurEffect 22 / 34 的板子，靠卡片只 2~6px ——
        // 最黑的那一段正好露在玻璃外面，还被窗口边界硬切一刀：
        // 看着就是"边上一圈黑像素"，而且窗口一压到别的窗口（比如随手记）上，
        // 那道被切齐的黑带就印在人家白玻璃上，像一块脏印子。
        //
        // 3.3.11 及之前那一版三层，Margin 在上下都把影子推进了卡片内部
        // （上 +1、下 +4 DIP，卡片自己在 14）—— 于是只有左右两侧露头，
        // 实测贴边：左 232 / 右 227（比桌面暗 23~28 级）、上 243（暗 12 级）、
        // 下 253（暗 2 级）、四角几乎没有。同一块玻璃四周一圈"左右重、下边空"的影，
        // 看上去就像整窗明暗不匀、边缘发脏。
        // 3.3.12 起：三层全部挪到卡片外侧（Margin 全部 < ShadowPad），
        // 顶边只探 0.5~1 DIP、两侧 1.5~3 DIP、底边 3~5 DIP，四边衰减曲线一致，
        // 底边略重一点当作"落在桌面上"的重量。
        _shadow.CornerRadius = new CornerRadius(Radius);
        _shadow.Background = new SolidColorBrush(Color.FromArgb(0x07, 0, 0, 0));
        _shadow.Effect = new System.Windows.Media.Effects.BlurEffect
        {
            Radius = 10,
            KernelType = System.Windows.Media.Effects.KernelType.Gaussian,
            RenderingBias = System.Windows.Media.Effects.RenderingBias.Quality,
        };
        _shadow.Margin = new Thickness(ShadowPad - 4, ShadowPad - 3, ShadowPad - 4, ShadowPad - 5);
        _shadow.IsHitTestVisible = false;

        // 外层那圈更淡、更大：玻璃不是贴一张灰边，而是悬在桌面上方一点
        _shadow2.CornerRadius = new CornerRadius(Radius);
        _shadow2.Background = new SolidColorBrush(Color.FromArgb(0x06, 0, 0, 0));
        _shadow2.Effect = new System.Windows.Media.Effects.BlurEffect
        {
            Radius = 18,
            KernelType = System.Windows.Media.Effects.KernelType.Gaussian,
            RenderingBias = System.Windows.Media.Effects.RenderingBias.Quality,
        };
        _shadow2.Margin = new Thickness(ShadowPad - 7, ShadowPad - 6, ShadowPad - 7, ShadowPad - 8);
        _shadow2.IsHitTestVisible = false;

        // 最里一层"接触影"：贴着卡片边缘的一圈细影，负责把玻璃的轮廓咬出来，
        // 半径小、强度低，四边对称，不再只从底缘露头。
        _shadow3.CornerRadius = new CornerRadius(Radius);
        _shadow3.Background = new SolidColorBrush(Color.FromArgb(0x07, 0, 0, 0));
        _shadow3.Effect = new System.Windows.Media.Effects.BlurEffect
        {
            Radius = 6,
            KernelType = System.Windows.Media.Effects.KernelType.Gaussian,
            RenderingBias = System.Windows.Media.Effects.RenderingBias.Quality,
        };
        _shadow3.Margin = new Thickness(ShadowPad - 1.5, ShadowPad - 1, ShadowPad - 1.5, ShadowPad - 2.5);
        _shadow3.IsHitTestVisible = false;

        // 亮边画在裁剪区外面：_card 的圆角是用 RectangleGeometry 剪出来的，
        // 几何剪裁不带抗锯齿，最外那一圈像素是台阶状的 —— 放大看就是"边缘一圈黑色像素"。
        // 这里在 _card 之上再放一条不受裁剪的 Border，它的圆角是抗锯齿画的，
        // 往外多铺 0.5px 正好盖住台阶，同时和玻璃里那条 _edge 同色接成一条边。
        _rim.CornerRadius = new CornerRadius(Radius);
        _rim.BorderThickness = new Thickness(1);
        _rim.BorderBrush = new SolidColorBrush(Color.FromArgb(0xE6, 255, 255, 255));
        _rim.Margin = new Thickness(ShadowPad - 0.5);
        _rim.IsHitTestVisible = false;

        // 彩光层：一块比卡片略大、填了主题色低透明度的圆角板，整体高斯模糊成"边缘发光"。
        // 它压在卡片下面，所以只看得见散到卡片外面的那一圈。
        _halo.CornerRadius = new CornerRadius(Radius + 2);
        _halo.Background = new SolidColorBrush(Color.FromArgb(0x46, Pal.Glow.R, Pal.Glow.G, Pal.Glow.B));
        _halo.Effect = new System.Windows.Media.Effects.BlurEffect
        {
            Radius = 26,
            KernelType = System.Windows.Media.Effects.KernelType.Gaussian,
            RenderingBias = System.Windows.Media.Effects.RenderingBias.Performance,
        };
        _halo.Margin = new Thickness(ShadowPad - 5, ShadowPad - 3, ShadowPad - 5, ShadowPad - 1);
        _halo.IsHitTestVisible = false;

        Root.Children.Add(_shadow2);
        Root.Children.Add(_shadow);
        Root.Children.Add(_shadow3);
        Root.Children.Add(_card);
        Root.Children.Add(_rim);
        _outer.Children.Add(_hit);
        _outer.Children.Add(Root);
        base.Content = _outer;


        _card.SizeChanged += (_, _) => { ApplyClip(); ApplyZoom(); if (!_dragging && !_resizing) RefreshGlass(); };
        SizeChanged += (_, _) => { ApplyClip(); ApplyZoom(); if (!_dragging && !_resizing) RefreshGlass(); };
        // 3.4.4：拖动 / 缩放期间"整块重算玻璃"太贵（一次要重建几十支画刷，十几毫秒一帧），
        // 但按 6 DIP 节流又会让窗里的壁纸一顿一顿地追窗口 —— 用户看到的就是
        // "最底层拖过的东西有拖影"＋"面板有微弱弹动感"。
        // 现在每帧只做一件事：磨砂壁纸的取样窗跟着窗口走（一次 Viewbox 赋值），
        // 底色 / 边光 / 模糊全都不动；松手后再完整重画一次收尾。
        LocationChanged += (_, _) =>
        {
            // 拖动 / 缩放期间由 OnMouseMove 里的 FollowGlassAt(目标矩形) 负责跟位置，
            // 这里什么都不做（LocationChanged 拿到的位置本身就晚一帧）。
            if (_dragging || _resizing) return;
            RefreshGlass();
        };
        IsVisibleChanged += (_, e) => { if ((bool)e.NewValue) { ApplyClip(); ApplyZoom(); RefreshGlass(); } };
        // 第一帧真正上屏之后再补一次：窗口刚显示时尺寸/位置可能还没定下来，
        // 那一次算出来的壁纸裁切是错的（随手记偶尔会"透出后面的窗口"，拖一下才对）。
        ContentRendered += (_, _) =>
        {
            Glass?.Thaw();
            RefreshGlass();
            Dispatcher.BeginInvoke(new Action(() => { Glass?.Thaw(); RefreshGlass(); }),
                System.Windows.Threading.DispatcherPriority.Background);
        };

        PreviewMouseMove += OnHoverMove;
        PreviewMouseLeftButtonDown += OnPreviewDown;
        PreviewMouseLeftButtonUp += OnPreviewUp;
        LostMouseCapture += (_, _) => { _resizing = false; _dragging = false; _dragPending = false; _zone = Zone.None; };
        Deactivated += (_, _) => { };

        Store.Changed += HandleStoreChanged;
        Wallpaper.Changed += HandleWallpaperChanged;
        Closed += (_, _) =>
        {
            Store.Changed -= HandleStoreChanged;
            Wallpaper.Changed -= HandleWallpaperChanged;
        };
    }

    void HandleStoreChanged() => OnStoreChanged();

    void HandleWallpaperChanged()
    {
        // Timer 线程发过来的，切回 UI 线程再重画
        Dispatcher.BeginInvoke(new Action(() =>
        {

            try { RefreshGlass(); } catch { }
        }));
    }

    protected virtual void OnStoreChanged() { }

    Border _flash;
    Grid _feedback;
    protected void DockFeedback(Grid tools,int spacer)
    {
        ClearFlash();
        _feedback=new Grid{ClipToBounds=true};
        Grid.SetColumn(_feedback,spacer);
        tools.Children.Add(_feedback);
    }
    readonly System.Windows.Threading.DispatcherTimer _fadeTimer=new();
    internal void ClearFlash()
    {
        _fadeTimer.Stop(); _fadeTimer.Tick-=FadeNotice;
        if(_flash?.Parent is Panel panel)panel.Children.Remove(_flash);
        _flash=null;
    }
    void FadeNotice(object sender,EventArgs e)
    {
        _fadeTimer.Stop();
        // 4.2.0：收得比来得快（130ms，往回收一点），收完再从界面树里摘掉
        var f=_flash;
        if(f==null)return;
        _flash=null;
        UI.PopOut(f,()=>{ if(f.Parent is Panel p)p.Children.Remove(f); },UI.Dur.PopOut,.98,10);
    }
    internal void Flash(string text,Action action=null,string verb="撤销")
    {
        ClearFlash();
        if(!IsVisible||Body.ActualHeight<90)return;
        bool docked=verb=="撤销"&&action!=null&&_feedback?.IsVisible==true;
        var line=new StackPanel{Orientation=Orientation.Horizontal};
        var label=UI.T(text,12.5,Brushes.White,500);
        label.VerticalAlignment=VerticalAlignment.Center;
        if(!docked||action==null)line.Children.Add(label);
        if(action!=null){
            var tap=new Tap(Pal.Hover,16){
                Child=UI.T(verb,13,docked?Pal.B(Pal.OnAction):Pal.B(Palette.C("a6d8ff")),600),
                Margin=new Thickness(docked?0:9,0,0,0),Padding=new Thickness(10,8,10,8),
                ToolTip=text+(verb=="撤销"?" · 撤销最近一次操作 · Ctrl+Z":"")};
            tap.Clicked+=()=>{ClearFlash();action();};line.Children.Add(tap);
        }
        _flash=new Border{Background=Pal.B(Palette.C("233447",241)),CornerRadius=new CornerRadius(17),
            Child=line,Padding=new Thickness(13,4,9,4),VerticalAlignment=VerticalAlignment.Bottom,
            HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,0,0,54)};
        if(docked){
            // The header keeps its normal width, including while adding several notes in succession.
            var button=(Tap)line.Children[0];
            button.Child=UI.Icon("M9 4L4 9l5 5 M4 9h10a6 6 0 0 1 0 12h-3",16,Pal.B(Pal.Ink),1.8);
            button.Width=26;button.Height=26;button.Padding=new Thickness(0);
            button.ToolTip=text+" · 撤销最近一次操作 · Ctrl+Z";
            _flash.HorizontalAlignment=HorizontalAlignment.Right;
            _flash.VerticalAlignment=VerticalAlignment.Center;
            _flash.Padding=new Thickness(0);_flash.Margin=new Thickness(0);
            _flash.Background=Brushes.Transparent;
            _feedback.Children.Add(_flash);
        }
        else{
            label.Foreground=Pal.B(Pal.Ink);
            if(action!=null&&line.Children[^1] is Tap t && t.Child is TextBlock title)
                title.Foreground=Pal.B(verb=="未保存"?Pal.Hot:Pal.Blue);
            _flash.Background=Pal.B(Pal.Base);
            _flash.BorderBrush=UI.Edge(Pal.Dark,.8);_flash.BorderThickness=new Thickness(1);
            _flash.Margin=new Thickness(0,0,0,57);
            Body.Children.Add(_flash);
        }
        if(verb!="未保存"){
            _fadeTimer.Interval=TimeSpan.FromSeconds(action!=null?8:1.8);_fadeTimer.Tick+=FadeNotice;_fadeTimer.Start();
        }
        // 4.2.0：提示条不再"凭空出现"—— 从下方 10px 托上来、同时从 0.96 放大到位（190ms 回弹）。
        // 这是素日 2.0 的 flash 手势：底部的东西从底下上来，才像"从这一层里冒出来"。
        UI.PopIn(_flash, .96, 10, UI.Dur.Pop);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        if (!SheerNote.Store.TaskButtons) Native.AddExStyle(this, Native.WS_EX_TOOLWINDOW, true);
        HwndSource.FromHwnd(Handle)?.AddHook(WndProc);
    }

    protected virtual IntPtr WndProc(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        => IntPtr.Zero;

    protected IntPtr Handle => new WindowInteropHelper(this).Handle;

    protected void ApplyClip()
    {
        double w = _card.ActualWidth, h = _card.ActualHeight;
        if (w <= 0 || h <= 0) return;
        double r = Radius * Math.Min(1, Math.Max(.45, _zoom));
        _card.Clip = new RectangleGeometry(new Rect(0, 0, w, h), r, r);
        _shadow.CornerRadius = new CornerRadius(r);
        _shadow2.CornerRadius = new CornerRadius(r);
        _shadow3.CornerRadius = new CornerRadius(Math.Max(2, r - 2));
        _rim.CornerRadius = new CornerRadius(r + 0.5);
        _halo.CornerRadius = new CornerRadius(r + 2);
        // 3.6.8：玻璃里面那道边光也跟着走 —— 只在 RefreshGlass 里设的话，
        // 拉边框期间（RefreshGlass 被节流掉）边光还停在旧半径上，四个角会被新裁剪切成一截截。
        try { Glass?.SetRadius(r); } catch { }
        ResizeMargin = Math.Min(9, Math.Max(4, Math.Min(ActualWidth, ActualHeight) / 4));
    }

    protected double ResizeMargin = 7;

    /// <summary>
    /// 3.6.4：是否允许"整层等比缩放"。主窗和随手记要它（窗口小的时候整块跟着缩）；
    /// 「计划管理」小窗不要 —— 那里按钮和文字必须始终是参考尺寸，缩窗口只能重排版面，
    /// 一旦跟着缩字就会和"最小高度"互相拉扯（拉小时反复抽动、按钮被裁）。
    /// </summary>
    protected bool UniformZoom = true;

    /// <summary>
    /// 等比缩放的上限倍率。默认 1 = 只缩不放（主窗那种"窗口变小才缩字，变大保持原尺寸"）。
    /// 需要"整块跟着窗口一起放大"的浮层（计划管理小窗）把它调大即可。
    /// </summary>
    protected double ZoomCap = 1;

    /// <summary>
    /// 3.6.7：拉边时锁住 DesignW : DesignH 这个比例（拖哪条边，另一维跟着算）。
    /// 计划管理小窗用它 —— 因为那个小窗没有可滚动的内容，窗口一旦比内容"胖/高"，
    /// 多出来的那块就是一片空白（用户截图里底下那一大条）。锁比例之后窗口永远等于内容 × 缩放比，
    /// 不可能再有多余空白；同时"缩小/放大所有元素等比跟随"这件事也没变。
    /// </summary>
    protected bool LockAspect;

    /// <summary>正在拖边框改大小（拖动循环每帧在写 Width/Height）。</summary>
    protected bool ResizingNow => _resizing;

    void ApplyZoom()
    {
        double cw = Math.Max(1, ActualWidth - ShadowPad * 2);
        double ch = Math.Max(1, ActualHeight - ShadowPad * 2);
        if (DesignW <= 0 || DesignH <= 0) { _zoom = 1; return; }
        double s = UniformZoom ? Math.Min(ZoomCap, Math.Min(cw / DesignW, ch / DesignH)) : 1;
        if (s <= 0 || double.IsNaN(s)) s = 1;
        if (Math.Abs(s - _zoom) < 0.002) return;
        _zoom = s;
        ScaleLayer.LayoutTransform = new ScaleTransform(s, s);
        ApplyClip();
        // 拖动/拉边框过程中不重画玻璃：Glass.Update 每帧抓一次屏幕像素，
        // 一放开就会掉帧、留拖影。这两条路径各自用 FollowRect 跟位置，松手后由 OnPreviewUp 完整重画一次。
        if (!_dragging && !_resizing) RefreshGlass();
    }

    public double Zoom => _zoom;

    /// <summary>改了 DesignW/DesignH 之后手动重算一次缩放（窗口尺寸没变时 SizeChanged 不会触发）。</summary>
    public void Rezoom() => ApplyZoom();

    /// <summary>判断某个元素是否在某个祖先内部（用于“点面板外面才收起面板”）。</summary>
    protected static bool IsInside(DependencyObject src, DependencyObject ancestor)
    {
        while (src != null)
        {
            if (ReferenceEquals(src, ancestor)) return true;
            src = src is Visual or System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(src)
                : LogicalTreeHelper.GetParent(src);
        }
        return false;
    }

    public void RefreshGlass()
    {
        double r = Radius * Math.Min(1, Math.Max(.45, _zoom));
        Glass.SetRadius(r);
        _contrastLayer.CornerRadius=new CornerRadius(r);
        _contrastLayer.Background=Palette.Acrylic?null:Pal.B(Pal.Dark?Palette.C("121820",62):Palette.C("f4f8ff",70));
        Glass.Update(_card, Pal, Store.Data.alpha, Store.Data.blur, r);
        // 外面那道抗锯齿亮边必须和玻璃里那条同色，否则会出现"两条边"。
        _rim.BorderBrush = Glass.EdgeBrush;
        // 3.3.15：亚克力板是不透光的实心片，窗外不该再套一圈彩色霓虹
        // （红板上套一圈红光、蓝板上套一圈蓝光，就是"边缘在发光"的观感）。
        // 这里只留一圈很淡的暗影，让板子从桌面上"立起来"。
        if (Palette.Acrylic)
        {
            _halo.Background = new SolidColorBrush(Color.FromArgb(Pal.Dark ? (byte)0x26 : (byte)0x16, 0, 0, 0));
            return;
        }
        // 彩光跟着主题走：深色是中性的白光，浅色是偏冷的白蓝
        // 3.3.19：深色原来这团是 #4e8dff 的蓝紫霓罩（0x3C~0x62）。它压在卡片下面、
        // 比卡片还大一圈 —— 低通透度时只露出边缘一点，看不出问题；可卡片一透，
        // 它就整块从底下透上来，整窗立刻比桌面蓝 5~6 级，就是"底层背景深蓝黑"里
        // 最后那一层蓝。现在换成中性白光、强度收一档，并且跟玻璃底色共用同一条收尾曲线
        // （100% 时一起归零，窗口里只剩桌面本身）。
        double clr = Pal.Dark ? GlassSurface.ClearOf(Store.Data.alpha) : 1;
        double k = Math.Clamp((Store.Data.alpha - 50) / 50.0, 0, 1);
        var glow = Pal.Dark ? Color.FromRgb(0xC8, 0xC8, 0xC8) : Color.FromRgb(0xB6, 0xD2, 0xFF);
        byte ha = (byte)Math.Round(((Pal.Dark ? 0x28 : 0x22) + (Pal.Dark ? 0x18 : 0x18) * k) * clr);
        _halo.Background = new SolidColorBrush(Color.FromArgb(ha, glow.R, glow.G, glow.B));
    }

    public void RefreshLook()
    {
        ApplyClip();
        RefreshGlass();
    }

    // ---------- 缩放 / 拖动 ----------

    /// <summary>4.1.22：这块窗口坐标区域里不认"拉下边框"，交给子类自己的交互。
    /// 起因：卡片最底下那条「添加计划」热区整条落在底边的拉边抓取区（9 DIP）里，
    /// 指针一进带就变成 ↕ 光标，按下去拖的是窗口高度，抽屉反而弹不出来
    ///（用户："鼠标移到热区时，容易出现拖动边框的交互"）。
    /// 现在底边这条拉边在热区那一段交还给子类，左右两个下角照旧能拉。</summary>
    internal Func<Point, bool> NoBottomResize;

    Zone HitZone(Point p)
    {
        var z = HitZoneRaw(p);
        if (z == Zone.B && NoBottomResize != null)
        {
            bool blocked = false;
            try { blocked = NoBottomResize(p); } catch { }
            if (blocked) return Zone.None;
        }
        return z;
    }

    Zone HitZoneRaw(Point p)
    {
        // 关键修正：抓取区要按"看得见的卡片边界"来算，不是按窗口矩形外边。
        // 窗口外面还有 ShadowPad（11 DIP）的投影留白，是完全透明的；
        // 之前按外边量 9px，那一圈全落在留白里，屏幕上既看不见也对不到，
        // 于是表现为"只有边能拉、角拉不到"。
        double w = ActualWidth, h = ActualHeight;
        double pad = ShadowPad;
        double m = Math.Max(4, ResizeMargin);
        const double grab = 15;      // 角：从卡片可见角往里 15 DIP 都是抓取区

        bool l = p.X <= pad + m, r = p.X >= w - pad - m;
        bool t = p.Y <= pad + m, b = p.Y >= h - pad - m;

        bool cl = p.X <= pad + grab, cr = p.X >= w - pad - grab;
        bool ct = p.Y <= pad + grab, cb = p.Y >= h - pad - grab;

        if (cl && ct) return Zone.TL;
        if (cr && ct) return Zone.TR;
        if (cl && cb) return Zone.BL;
        if (cr && cb) return Zone.BR;
        if (l) return Zone.L;
        if (r) return Zone.R;
        if (t) return Zone.T;
        if (b) return Zone.B;
        return Zone.None;
    }

    static bool IsCorner(Zone z) => z is Zone.TL or Zone.TR or Zone.BL or Zone.BR;

    /// <summary>角上的抓取区会盖住卡片内边距，压到按钮/输入框时交还给控件本身。</summary>
    Zone ZoneAt(Point p, object src)
        => IsCorner(HitZone(p)) && IsInteractive(src as DependencyObject) ? Zone.None : HitZone(p);

    /// <summary>3.4.7：重点标记小窗没有"锁"这一说（它就是一块跟着手走的小调色板）。</summary>
    public bool IsLocked => Label switch
    {
        "main" => Store.Data.mainLock,
        "mark" or "library" => false,
        _ => Store.Data.memoLock,
    };

    static Cursor CursorFor(Zone z) => z switch
    {
        Zone.L or Zone.R => Cursors.SizeWE,
        Zone.T or Zone.B => Cursors.SizeNS,
        Zone.TL or Zone.BR => Cursors.SizeNWSE,
        Zone.TR or Zone.BL => Cursors.SizeNESW,
        _ => null,
    };

    void OnHoverMove(object sender, MouseEventArgs e)
    {
        if (_resizing || _dragging || _dragPending) return;
        var z = IsLocked ? Zone.None : ZoneAt(e.GetPosition(this), e.OriginalSource);
        Cursor = CursorFor(z) ?? Cursors.Arrow;
    }

    void OnPreviewDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left || IsLocked) return;
        var pos = e.GetPosition(this);
        var z = ZoneAt(pos, e.OriginalSource);
        if (z != Zone.None)
        {
            _zone = z;
            _resizing = true;
            Native.GetCursorPos(out _cursorStart);
            Native.GetWindowRect(Handle, out _startRect);
            _lastRect = _startRect;
            _hasLastRect = true;
            CaptureMouse();
            e.Handled = true;
            return;
        }

        // 空白处（没有按钮、输入框）按下即待命拖动；先不捕获鼠标，否则子控件的点击会被吞掉
        if (IsInteractive(e.OriginalSource as DependencyObject)) return;
        if (!DragFromHere(pos, e.OriginalSource as DependencyObject)) return;   // 3.6.5：这块空白归子类（框选）
        _dragPending = true;
        Native.GetCursorPos(out _cursorStart);
        Native.GetWindowRect(Handle, out _startRect);
    }

    void OnPreviewUp(object sender, MouseButtonEventArgs e)
    {
        if (_dragging || _dragPending)
        {
            bool moved = _dragging;
            _dragging = false;
            _dragPending = false;
            if (IsMouseCaptured) ReleaseMouseCapture();
            if (moved) PersistBounds();
            if (moved)
            {
                // 拖动结束：按最终位置完整重画一次（拖动过程中只跟了壁纸取样窗）
                RefreshGlass();
                e.Handled = true;
            }
            return;
        }
        if (!_resizing) return;
        _resizing = false;
        _zone = Zone.None;
        ReleaseMouseCapture();
        PersistBounds();
        RefreshGlass();
        OnResizeEnd();
        e.Handled = true;
    }

    /// <summary>3.6.4：一次拖边框结束。子类在这里做「松手后一次性收口」（例如按内容校正高度）；
    /// 绝不能在拖动过程中做 —— 那会和拖动循环每帧互相写同一个 Height，界面就会抽动。</summary>
    protected virtual void OnResizeEnd() { }

    /// <summary>
    /// 拖动与缩放全部按“物理像素 + SetWindowPos”计算。
    /// 之前用 PointToScreen(GetPosition) 取屏幕坐标：那是设备像素，却被当成 DIP 加到 Left/Top 上，
    /// 在 225% 缩放的屏上会放大 2.25 倍，加上每次取整，窗口就越拖越偏。
    /// </summary>
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);

        if (_dragPending || _dragging)
        {
            Native.GetCursorPos(out var cur);
            // 阈值按 DIP 判：4 DIP
            double moveDip = 4 * VisualTreeHelper.GetDpi(this).DpiScaleX;
            double ddx = cur.X - _cursorStart.X, ddy = cur.Y - _cursorStart.Y;
            if (!_dragging)
            {
                if (Math.Abs(ddx) < moveDip && Math.Abs(ddy) < moveDip) return;   // 还没超过阈值，当点击处理
                _dragging = true;
                CaptureMouse();
            }
            Native.SetWindowPos(Handle, IntPtr.Zero,
                _startRect.Left + (int)Math.Round(ddx),
                _startRect.Top + (int)Math.Round(ddy),
                0, 0,
                Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
            // 3.4.5：用"目标矩形"直接推给玻璃，不等 LocationChanged。
            // 拖动时 WPF 的 Left/Top / PointToScreen 要晚一帧，靠它取位置会让窗里的
            // 壁纸整块落后（快拖时就是"把底层桌面带走"）。这里本来就知道目标位置，零时差。
            FollowGlassAt(_startRect.Left + (int)Math.Round(ddx), _startRect.Top + (int)Math.Round(ddy),
                          _startRect.Right - _startRect.Left, _startRect.Bottom - _startRect.Top);
            e.Handled = true;
            return;
        }

        if (!_resizing) return;

        Native.GetCursorPos(out var now);
        int dx = now.X - _cursorStart.X;
        int dy = now.Y - _cursorStart.Y;
        var dpi = VisualTreeHelper.GetDpi(this);
        int minW = (int)Math.Round(MinW * dpi.DpiScaleX);
        int minH = (int)Math.Round(MinH * dpi.DpiScaleY);

        var r = _startRect;
        int left = r.Left, top = r.Top, w = r.Right - r.Left, h = r.Bottom - r.Top;

        // 八个方向全部自由缩放：边只改一个方向，角同时改宽和高、互不约束（不会锁比例）。
        if (_zone is Zone.L or Zone.TL or Zone.BL)
        {
            int nw = Math.Max(minW, (r.Right - r.Left) - dx);
            left = r.Right - nw; w = nw;
        }
        if (_zone is Zone.R or Zone.TR or Zone.BR) w = Math.Max(minW, (r.Right - r.Left) + dx);
        if (_zone is Zone.T or Zone.TL or Zone.TR)
        {
            int nh = Math.Max(minH, (r.Bottom - r.Top) - dy);
            top = r.Bottom - nh; h = nh;
        }
        if (_zone is Zone.B or Zone.BL or Zone.BR) h = Math.Max(minH, (r.Bottom - r.Top) + dy);

        // 只拉左右边时，高度交给窗口自己（面板会按内容自动长高）：这里用"此刻的真实高度"，
        // 否则每帧都把拖动开始时的旧高度写回去，自动长出来的高度立刻被打回、下面的按钮被裁掉。
        // 锁比例的窗口例外 —— 它的高度由宽度算出来，不能拿实时高度覆盖。
        if (!LockAspect && _zone is Zone.L or Zone.R)
        {
            Native.GetWindowRect(Handle, out var live);
            if (live.Bottom - live.Top >= minH) { top = live.Top; h = live.Bottom - live.Top; }
        }

        // 3.6.7：锁比例（计划管理小窗）。以"用户正在拉的那一维"为准，另一维算出来，
        // 反向再校正一次，免得每帧取整累积漂移。锚点跟着方向走（拉左边/上边时另一边不动）。
        if (LockAspect && DesignW > 0 && DesignH > 0)
        {
            double a = DesignW / DesignH;
            int pad = (int)Math.Round(ShadowPad * dpi.DpiScaleX);
            bool horiz = _zone is Zone.L or Zone.R or Zone.TL or Zone.TR or Zone.BL or Zone.BR;
            bool vert = _zone is Zone.T or Zone.B;
            if (horiz)
            {
                int nh = (int)Math.Round((Math.Max(2, w - 2 * pad)) / a) + 2 * pad;
                h = Math.Max(minH, nh);
                if (_zone is Zone.TL or Zone.TR) top = r.Bottom - h;
                w = Math.Max(minW, (int)Math.Round((h - 2 * pad) * a) + 2 * pad);
                if (_zone is Zone.TL or Zone.BL) left = r.Right - w;
            }
            else if (vert)
            {
                int nw = (int)Math.Round((Math.Max(2, h - 2 * pad)) * a) + 2 * pad;
                w = Math.Max(minW, nw);
                if (_zone is Zone.TL or Zone.BL) left = r.Right - w;
                h = Math.Max(minH, (int)Math.Round((w - 2 * pad) / a) + 2 * pad);
                if (_zone is Zone.TL or Zone.TR) top = r.Bottom - h;
            }
        }

        Native.SetWindowPos(Handle, IntPtr.Zero, left, top, w, h,
            Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
        // 3.6.8：把这一帧让出来的那几条（左/右/上/下）补画 —— 不补就是屏幕上留一圈旧边
        if (_hasLastRect) RepaintUncovered(_lastRect, left, top, left + w, top + h);
        _lastRect = new Native.RECT { Left = left, Top = top, Right = left + w, Bottom = top + h };
        FollowGlassAt(left, top, w, h);
        e.Handled = true;
    }

    /// <summary>3.6.8：旧矩形比新矩形多出来的那几条边，单独让系统重画一次（不碰窗口自己那块，免得闪）。</summary>
    static void RepaintUncovered(Native.RECT oldR, int l, int t, int r, int b)
    {
        if (l > oldR.Left)
            Native.RepaintArea(new Native.RECT { Left = oldR.Left, Top = oldR.Top, Right = l, Bottom = oldR.Bottom });
        if (r < oldR.Right)
            Native.RepaintArea(new Native.RECT { Left = r, Top = oldR.Top, Right = oldR.Right, Bottom = oldR.Bottom });
        if (t > oldR.Top)
            Native.RepaintArea(new Native.RECT
            {
                Left = Math.Max(oldR.Left, l),
                Top = oldR.Top,
                Right = Math.Min(oldR.Right, r),
                Bottom = t,
            });
        if (b < oldR.Bottom)
            Native.RepaintArea(new Native.RECT
            {
                Left = Math.Max(oldR.Left, l),
                Top = b,
                Right = Math.Min(oldR.Right, r),
                Bottom = oldR.Bottom,
            });
    }

    /// <summary>
    /// 3.4.5：把"窗口的目标矩形（物理像素）"换算成卡片（去掉投影留白）的设备矩形，
    /// 直接喂给玻璃层跟位置。不经过 PointToScreen —— 那个在拖动中要晚一帧。
    /// </summary>
    void FollowGlassAt(int left, int top, int w, int h)
    {
        if (Glass == null) return;
        double dpi;
        try { dpi = VisualTreeHelper.GetDpi(this).DpiScaleX; } catch { dpi = 1; }
        if (dpi <= 0) dpi = 1;
        double p = ShadowPad * dpi;
        double cw = Math.Max(1, w - p * 2), ch = Math.Max(1, h - p * 2);
        Glass.FollowRect(new Rect(left + p, top + p, cw, ch));
    }

    /// <summary>供标题栏调用：按住空白处拖动窗口（真正的拖动在窗口级 OnPreviewDown 里统一处理）。</summary>
    protected void BeginDrag(MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left || IsLocked || _dragging || _dragPending || _resizing) return;
        if (IsInteractive(e.OriginalSource as DependencyObject)) return;
        _dragPending = true;
        Native.GetCursorPos(out _cursorStart);
        Native.GetWindowRect(Handle, out _startRect);
    }

    /// <summary>
    /// 3.6.5：卡片空白处按下时，这一下到底是"拖窗口"还是"框选"。
    /// 计划表这类窗口要"除交互控件外，任何位置都能拉框"，于是把主体让给子类，只留顶部一行当抓手。
    /// </summary>
    protected virtual bool DragFromHere(Point pInWindow, DependencyObject src) => true;

    protected static bool IsInteractive(DependencyObject d)
    {
        while (d != null)
        {
            if (d is Tap
                || d is NoDragBorder
                || d is NoteList
                || d is NoteList.NoteHost
                || d is MiniSlider
                || d is MiniSwitch
                || d is SettingsPanel
                || d is System.Windows.Controls.Primitives.ButtonBase
                || d is System.Windows.Controls.Primitives.ScrollBar
                || d is System.Windows.Controls.Primitives.Thumb
                || d is System.Windows.Controls.Primitives.TextBoxBase)
                return true;
            d = d is Visual or System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(d)
                : LogicalTreeHelper.GetParent(d);
        }
        return false;
    }

    // ---------- 位置与尺寸持久化 ----------

    /// <summary>
    /// 3.3.16：Show() 之前先把窗口按存档尺寸摆好。
    ///
    /// 之前窗口在构造时没有 Width/Height，WPF 会先按"内容想要的尺寸"出第一帧 ——
    /// 随手记的内容（工具栏 40 + 列表 500 + 输入框 44 + 内边距）算出来有 600 多高，
    /// 于是第一次点"随手记"时，窗口先在屏幕上撑到 600 多、紧接着 Loaded 里
    /// RestoreBoundsFrom 把它缩回存档的 320：用户看到的就是"放大闪一下"。
    /// 现在构造完就把尺寸定死，第一帧就是最终大小，没有中间那一帧。
    /// （屏幕可见性纠正仍然留在 Loaded 里做，尺寸一致时不会产生跳动。）
    /// </summary>
    protected void PreSizeFrom(double[] arr, double defW, double defH)
    {
        if (arr != null && arr.Length == 4 && arr[2] > 20 && arr[3] > 20)
        {
            Left = arr[0];
            Top = arr[1];
            Width = Math.Max(MinW, arr[2]);
            Height = Math.Max(MinH, arr[3]);
        }
        else
        {
            Width = defW;
            Height = defH;
        }
    }

    public void RestoreBoundsFrom(double[] arr, double defW, double defH, bool nearRight = false)
    {
        double w = defW, h = defH, x = double.NaN, y = double.NaN;
        if (arr != null && arr.Length == 4 && arr[2] > 20 && arr[3] > 20)
        {
            x = arr[0]; y = arr[1]; w = arr[2]; h = arr[3];
        }

        var vs = System.Windows.Forms.SystemInformation.VirtualScreen;
        if (double.IsNaN(x))
        {
            x = nearRight ? vs.Left + vs.Width * 0.74 : vs.Left + vs.Width * 0.18;
            y = vs.Top + vs.Height * 0.12;
        }

        // 3.3.7：这里的坐标单位必须统一。
        // 存下来的是 WPF 的 DIP（Left / Top），而 Screen.AllScreens 在缩放 125%/225% 的机器上
        // 给的是物理像素 —— 两者直接比较，一个存在 150% 屏右侧的 DIP 坐标（比如 3468）
        // 会"看起来"落在 4267 宽的物理屏里，于是判成可见、不做纠正，
        // 实际却掉在屏幕外面：表现就是"双击没反应 / 打不开"。
        // 现在先换算成物理像素再比，判完再换回 DIP。
        double sx = 1, sy = 1;
        try
        {
            var dpi = VisualTreeHelper.GetDpi(this);
            if (dpi.DpiScaleX > 0) sx = dpi.DpiScaleX;
            if (dpi.DpiScaleY > 0) sy = dpi.DpiScaleY;
        }
        catch { }

        double px = x * sx, py = y * sy, pw = w * sx, ph = h * sy;
        bool visible = false;
        foreach (var s in System.Windows.Forms.Screen.AllScreens)
        {
            var b = s.WorkingArea;
            // 至少要露出 40×60 个物理像素的一条边，否则等于看不见
            if (px + pw > b.Left + 40 && px < b.Right - 40 && py + ph > b.Top + 20 && py < b.Bottom - 60)
            { visible = true; break; }
        }
        if (!visible)
        {
            var b = System.Windows.Forms.Screen.PrimaryScreen.WorkingArea;
            x = (b.Left + (b.Width - pw) / 2) / sx;
            y = (b.Top + (b.Height - ph) / 3) / sy;
        }

        // 再兜一层：宽高不许超过所在屏，别让上次存下来的怪尺寸把窗口撑到屏外
        var scr = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point((int)(x * sx), (int)(y * sy)));
        var wa = scr.WorkingArea;
        w = Math.Min(w, wa.Width / sx);
        h = Math.Min(h, wa.Height / sy);

        x=Math.Clamp(x,wa.Left/sx-w+Math.Min(100,w),wa.Right/sx-Math.Min(100,w));
        y=Math.Clamp(y,wa.Top/sy,Math.Max(wa.Top/sy,wa.Bottom/sy-72));
        Left = x; Top = y;
        Width = Math.Max(MinW, w);
        Height = Math.Max(MinH, h);
    }

    public void PersistBounds()
    {
        if (ActualWidth <= 0||Label=="library") return;
        var arr = new[] { Math.Round(Left, 1), Math.Round(Top, 1), Math.Round(ActualWidth, 1), Math.Round(ActualHeight, 1) };
        if (Label == "main") Store.Data.mainBounds = arr;
        else if (Label == "mark") Store.Data.markBounds = arr;
        else Store.Data.memoBounds = arr;
        Store.Touch(false);
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        PersistBounds();
        base.OnClosing(e);
    }
}
