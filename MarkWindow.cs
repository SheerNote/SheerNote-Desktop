using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace SheerNote;

/// <summary>
/// 3.6.2：计划管理面板（右键一条计划叫出来）。
///
/// 版式按参考图继续收紧比例：标题大一号、标签与正文同色、输入框更高、色点更大且等分铺满、
/// 编组胶囊与底部按钮都放大一档，两道分隔线留在原来的位置。
/// 颜色那一排：六色 +「自定义」彩色渐变圆 +「无颜色」空心圆（排最后），当前色亮一圈同色光晕。
/// 材质仍走整窗玻璃这条路径：深浅色、通透度、模糊、亚克力八色全部跟着主面板变。
/// 面板可以自己拉大拉小；一旦你拉过，这一轮就不再按内容自动改高。
/// </summary>
public sealed partial class MarkWindow : GlassWindow
{
    readonly AppHost _app;
    NoteList _target;
    internal bool IsMemo { get; private set; }

    // 3.6.5：整块按「图三」1:1 复刻。
    // 参考图实测（1824×1280 的那张）：卡片 x178..1627 = 1449 宽、y80..1263 = 1183 高；
    //   标题字 72、标签 55、改名框 340..465 = 125 高（字 49）、色点直径 70（保持原样不动）、
    //   编组胶囊 823..958 = 135 高（字 53）、完成·取消 1022..1161 = 139 高（字 67）、
    //   控件左沿 239（离卡片 61）、文字左沿 261、卡片下沿离按钮 102。
    // 折算系数 k = 430 / 1449 ≈ 0.2968，下面每个数都是「实测像素 × k」：
    // 4.1.7：卡片设计宽 430 → 344（-20%，用户："计划管理框宽缩短20%"）。
    // 注意这里收的是"设计宽"，不是把窗口缩一缩：整层缩放 s = 卡宽/DesignW，
    // 设计宽与窗口一起收 20% 时 s 不变 —— 字、色点、胶囊的视觉大小一点没动，只是整块变窄。
    const double CardW = 344;
    const double CardH = 351;
    const double Cell = 32;      // 颜色那一排每颗的占位（含光晕）—— 用户明确"颜色标记不用按参考改"
    // 3.6.6：整体再收一档。除颜色标记那一排（Cell/球径不动）外，
    //   文字统一 ×0.95（标题 22→20.9、标签 17→16.15、框内 15→14.25、胶囊 16→15.2、按钮 21→19.95），
    //   交互按钮外形统一 ×0.9（胶囊 40→36、完成取消 41→37，圆角跟着 H/2 变，左右内边距 25→22.5、间距 9→8.1）。
    const double TitleFont = 20.9;   // 72 × k ≈ 21.4，再 ×0.95
    const double CapFont = 16.15;    // 55 × k ≈ 16.3，再 ×0.95
    const double BoxH = 37;
    const double BoxFont = 14.25;    // 49 × k ≈ 14.5，再 ×0.95
    const double ChipH = 32;         // 135 × k ≈ 40.1，再 ×0.9
    const double ChipFont = 15.2;    // 53 × k ≈ 15.7，再 ×0.95
    const double ChipPadX = 16;    // 25 × 0.9
    const double ChipGap = 7;      // 9 × 0.9
    // 4.1.9：底栏三颗（新增/完成/取消）在 4.1.6 全部拆掉后，BtnH / BtnFont / BtnGap 三个常量成了死代码，已删除

    TextBox _name;
    Border _nameBox;
    readonly Tap[] _dot = new Tap[NoteList.Tints.Length];
    readonly Border[] _halo = new Border[NoteList.Tints.Length];
    readonly Border[] _rings = new Border[NoteList.Tints.Length];   // 选中时套在球外面的一圈同色描边
    readonly FrameworkElement[] _checks = new FrameworkElement[NoteList.Tints.Length];
    Tap _noColor, _custom;
    StackPanel _groupWrap;             // 4.0.2：编组胶囊永远排一行（不再换行）
    Canvas _groupHost;                 // 编组视口：一行高，超出部分裁掉（Canvas 不会压缩子元素宽度）
    bool _groupPress, _groupDragging;
    double _groupStartX, _groupOffset0;
    FrameworkElement _footRoot;        // 4.1.6：底栏已下线（改成"点即生效"），字段留着只为 FitHeight 的 null 判断
    bool _userSized;                   // 手动拉过边 → 高度完全听用户的，不再按内容回改
    TextBlock _contentLabel;
    Tap _addBtn;               // 4.1.6：编组行的「+」——立刻建一个组，并把当前这条放进去

    TextBlock _groupCap;                    // 「编组」这行标签（3.6.9：条件不够时借用它 flash 一句提示）
    System.Windows.Threading.DispatcherTimer _groupTipTimer;
    // 4.1.6：没有草稿层了 —— _pickedGid / _color 只剩"高亮成什么样"，真正的数据每次点完就写进 Store。
    string _pickedGid, _color, _scope, _ids;
    bool _priming;
    System.Windows.Threading.DispatcherTimer _textTimer;   // 「计划内容」：打字停手 600ms 就落地
    TextBlock _header;
    string _renamingGid;
    TextBox _renBox;

    bool _applyingSize;
    bool _settling;                          // 4.1.9：刚打开的头 300ms 里不认"自动改尺寸"
    System.Windows.Threading.DispatcherTimer _settleTimer;
    bool _revealing;                         // 4.1.9：正在等"第一帧真的上屏"再放开不透明度
    System.Windows.Threading.DispatcherTimer _revealFallback;

    public MarkWindow(AppHost app, Store store, Palette pal) : base(store, "mark", pal)
    {
        _app = app;
        // 3.6.6：改回「整层等比缩放」，而且允许放大。
        // 上一版为了不缩字关掉了缩放，代价是窗口窄到设计尺寸以下就再也缩不动（图里那个"到这就停"）。
        // 现在版面按设计尺寸 430×内容高 排一次，窗口再小/再大都是整层一起缩/一起放：
        //   字、色点、胶囊、按钮、间距全部等比例跟随，永远不会出现"半截控件"。
        UniformZoom = true;
        ZoomCap = 6;                       // 允许放大到 6 倍，往下不设限（由 MinW/MinH 拦一下）
        // 3.7.0：不再锁宽高比 —— 用户要的是"按主页面那套缩放设计"：宽、高各自能拉，
        // 元素整层等比跟随（s = min(cw/DesignW, ch/DesignH)，见 Chrome.ApplyZoom）。
        // 多出来的高度不再变成"卡片底下多一截空"，而是被中间那格弹簧吃掉：内容顶在顶上、
        // 按钮钉在卡片底部，跟主窗（标题在上、列表撑开、底栏贴底）完全一致。
        // 4.0.2：自由缩放 —— 宽、高各自能拉（不再锁宽高比）。
        // 整层等比跟随这条不变：s = min(cw/DesignW, ch/DesignH) 见 Chrome.ApplyZoom，
        // 所以"往小拉"是整块一起缩、"往大拉"是版面变宽/变高，绝不会出现半截控件。
        LockAspect = false;
        DesignW = CardW;
        DesignH = CardH;
        MinW = 150;                        // 约设计尺寸的 0.35 倍，再小就只剩色块了
        MinH = 131;                        // 与 MinW 保持同一比例（150 : 131 ≈ 430 : 376）
        Radius = 20;                       // 图三卡片圆角 65px × k ≈ 19
        Title = "清笺 SheerNote · 计划管理";
        // 图三：控件左沿离卡片 61px ≈ 18 DIP、文字左沿 261px ≈ 24 DIP；
        // 这里取 20，标签天然带一点字面边距，正好落在 24 附近。
        PadL = 20; PadT = 16; PadR = 20; PadB = 15;   // 3.6.7：卡片下沿离按钮 30 → 15（底部空白砍一半）
        Body.Margin = new Thickness(PadL, PadT, PadR, PadB);

        ApplyPalette(pal);

        PreSizeFrom(null, CardW + 2 * ShadowPad, _autoH + 2 * ShadowPad);

        // 手动拉过边就不再自动改高。注意：拖动边框的过程中一个 Height 都不许写（见 FitHeight 里的 ResizingNow），
        // 否则拖动循环每帧写的值和这里算出来的值会互相顶。
        SizeChanged += (_, e) =>
        {
            if (_applyingSize || !IsVisible) return;
            // 4.1.9：刚打开的头 300ms 不认 SizeChanged。
            // 窗口 Show 之后第一次布局一定会改 ActualWidth/Height（0 → 存档尺寸），
            // 以前这条会顺势再跑一遍 FitHeight（重算 DesignH → Rezoom → SnapWidthToZoom），
            // 于是卡片"先按存档尺寸出来一帧、再被重新缩放一次"，肉眼就是打开时闪一下。
            // 尺寸在 PrepareShow 里已经算好了，这 300ms 里任何重排都是多余的。
            if (_settling) return;
            // 只要宽或高任一维偏离了「设计尺寸 + 投影留白」，就认作手动拉过，之后不再自动改尺寸
            if (ResizingNow) return;
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background,
                new Action(FitHeight));
        };

        IsVisibleChanged += (_, e) =>
        {
            if ((bool)e.NewValue) { Sync(); Reveal(); return; }
            // 4.1.6：没有「取消」了 —— 收起之前把还压在防抖里的那半截正文补上；
            // 颜色 / 编组 / 组名早就写进 Store 了，这里没有任何要回滚的东西。
            FlushText();
            _renamingGid=null;_renBox=null;
            _target?.ClearSel();_ids=null;
        };

        // 4.1.6：底栏「完成 / 取消」下线，改什么都当场落地。Esc 与 Ctrl+Enter 都只是"收起这块面板"。
        PreviewKeyDown += (_, e) =>
        {
            if(e.Key==Key.Escape&&_renamingGid==null){CloseNow(); e.Handled=true;}
            else if(e.Key==Key.Enter && Keyboard.Modifiers==ModifierKeys.Control){CloseNow();e.Handled=true;}
        };

        // 改名框失了焦点（点到别处 / 直接点完成）也要落地：WPF 里点 Border 不会挪焦点，
        // 所以在窗口这一层兜住"点到改名框外面"的按下。
        PreviewMouseDown += (_, e) =>
        {
            if (_renamingGid == null || _renBox == null) return;
            if (IsInside(e.OriginalSource as DependencyObject, _renBox)) return;
            string gid = _renamingGid, text = _renBox.Text;
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input,
                new Action(() => CommitGroupName(gid, text)));
        };
    }

    /// <summary>贴鼠标出现（右键菜单的位置感）。位置在 Show() 之前定好，第一帧不会跳。</summary>
    internal void PrepareShow(Window anchor)
    {
        // 编组那一行横向拖过的位置不跨次记忆 —— 每次打开都从「默认组」那头顶着看
        ApplyGroupShift(0);
        var wa = SystemParameters.WorkArea;
        double sx = 1, sy = 1;
        try
        {
            var dpi = VisualTreeHelper.GetDpi(this);
            if (dpi.DpiScaleX > 0) sx = dpi.DpiScaleX;
            if (dpi.DpiScaleY > 0) sy = dpi.DpiScaleY;
        }
        catch { }

        // 3.6.8：上一回手动改过的大小和位置要留着 —— 面板是"自己一块地方"的小工具窗，
        // 不是每回都跟着鼠标蹦出来的调色板。位置只要还在某块屏幕的可见范围里就用它。
        bool restored = false;
        var saved = Store.Data.markBounds;
        if (saved != null && saved.Length >= 4)
        {
            double sw = saved[2], sh = saved[3], sxl = saved[0], syl = saved[1];
            if (sw >= MinW && sh >= MinH && sw < 4000 && sh < 4000)
            {
                var scr = System.Windows.Forms.Screen.FromPoint(
                    new System.Drawing.Point((int)((sxl + sw / 2) * sx), (int)((syl + sh / 2) * sy)));
                var wb = scr.WorkingArea;
                bool onScreen = sxl + sw > wb.Left / sx + 80 && sxl < wb.Right / sx - 80 &&
                                syl + sh > wb.Top / sy + 60 && syl < wb.Bottom / sy - 60;
                if (onScreen)
                {
                    _applyingSize = true;
                    Width = sw;
                    Height = sh;
                    _applyingSize = false;
                    Left = sxl;
                    Top = syl;
                    _userSized = true;   // 存档里的大小就是上一回你拉出来的，照它开
                    restored = true;
                }
            }
        }

        if (!restored)
        {
            double w = Width > 20 ? Width : CardW + 2 * ShadowPad;
            double h = Height > 20 ? Height : CardH + 2 * ShadowPad;

            var cur = System.Windows.Forms.Cursor.Position;      // 物理像素
            double x = cur.X / sx + 4;
            double y = cur.Y / sy + 6;

            if (x + w > wa.Right - 6) x = Math.Max(wa.Left + 6, cur.X / sx - w - 4);
            if (y + h > wa.Bottom - 6) y = Math.Max(wa.Top + 6, cur.Y / sy - h - 6);

            Left = x;
            Top = y;
        }
        if (IsVisible)
        {
            // 4.1.9：已经开着（右键换了另一条计划）就地刷新，不再改尺寸。
            // 这里以前还会再跑一遍 FitHeight + SnapHeightToContent —— 面板正亮着的时候
            // 当场把高度收一次，那一帧卡片是"先高后矮"，就是用户说的"右键弹出时会闪一遍"。
            Reveal();
            return;
        }
        FitHeight();
        SnapHeightToContent();   // 4.1.6：底栏没了，存货高度里那截空账收掉
        SnapWidthToZoom();       // 4.1.9：宽度也在 Show 之前收好，露出来之后一律不再改尺寸
        PersistBounds();
        BeginSettle();
        Opacity = 0;
        // 4.2.0：卡片里的内容"浮起"一下（0.97 → 1 + 从上方 2px 落位，190ms 回弹）。
        // 缩的是内容层而不是整块玻璃 —— 玻璃的壁纸取样是按窗口真实位置算的，
        // 缩放整块卡片会让透上来的壁纸跟着放大，看着就是"桌面错位"。
        UI.PopIn(Body, .96, -2, UI.Dur.Pop);
        Reveal();
    }

    /// <summary>4.1.9：打开后的 300ms 里锁住"自动改尺寸"，见 SizeChanged 里的说明。</summary>
    void BeginSettle()
    {
        _settling = true;
        _settleTimer ??= new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        _settleTimer.Stop();
        _settleTimer.Tick -= SettleDone;
        _settleTimer.Tick += SettleDone;
        _settleTimer.Start();
    }

    void SettleDone(object sender, EventArgs e)
    {
        _settleTimer.Stop();
        _settling = false;
    }

    /// <summary>
    /// 3.6.1：首帧"整块透明、后面的日历透上来"。
    /// 窗口刚 Show 的那一下，卡片实际尺寸还是 0，玻璃层照 0 去取壁纸就是一张空图；
    /// 以前在 Loaded 就把不透明度放开，放的正是那张空图。
    /// 4.1.9：以前这里连采三次样（Loaded 一次、Background 一次、再 Background 一次）再放开 Opacity ——
    /// 露出来的头一两帧里，玻璃会跟着后两次采样改样，看上去就是"打开时闪一下"。
    /// 现在只采一次（此时窗口还没显示，采到的一定是干净的桌面），
    /// 然后等第一个真正上屏的渲染帧（CompositionTarget.Rendering）再把不透明度放开：
    /// 用户看到的第一帧就是已经采好样的完整卡片，中间不存在"空图"或"改样"的帧。
    /// </summary>
    void Reveal()
    {
        RefreshGlass();
        if (!IsVisible) return;
        if (Opacity >= 0.999 && !_revealing) return;   // 已经露着：只刷玻璃，不重播淡入
        _revealing = true;
        EventHandler onFrame = null;
        onFrame = (_, _) =>
        {
            CompositionTarget.Rendering -= onFrame;
            _revealFallback?.Stop();
            _revealing = false;
            if (IsVisible) Opacity = 1;
        };
        CompositionTarget.Rendering += onFrame;

        // 兜底：远端桌面、关掉动效之类的环境里 Rendering 可能不来，120ms 后直接放开
        _revealFallback ??= new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
        _revealFallback.Stop();
        _revealFallback.Tick -= RevealFallbackTick;
        _revealFallback.Tag = onFrame;
        _revealFallback.Tick += RevealFallbackTick;
        _revealFallback.Start();
    }

    void RevealFallbackTick(object sender, EventArgs e)
    {
        _revealFallback.Stop();
        if (_revealFallback.Tag is EventHandler h) CompositionTarget.Rendering -= h;
        _revealFallback.Tag = null;
        _revealing = false;
        if (IsVisible) Opacity = 1;
    }

    internal void Bind(NoteList list, bool memo = false)
    {
        IsMemo = memo;
        if (!ReferenceEquals(_target, list))
        {
            if(_target!=null)_target.SelectionChanged-=SelectionUpdated;
            _target=list;
            if(_target!=null)_target.SelectionChanged+=SelectionUpdated;
        }
        StartChange();
    }

    internal bool BoundTo(NoteList list) => list != null && ReferenceEquals(_target, list);

    public void ApplyPalette(Palette p)
    {
        string draft=_name?.Text;
        Pal = p;
        BuildUI();
        _header.Text=IsMemo?"随手记管理":"计划管理";
        _contentLabel.Text=IsMemo?"随手记内容":"计划内容";
        if(draft!=null)_name.Text=draft;
        RefreshGlass();
        Sync();
    }

    public void RefreshTheme() => ApplyPalette(_app.CurrentPalette);

    // ---------------- 界面 ----------------

    StackPanel _col;
    double _autoH = CardH;

    void BuildUI()
    {
        Body.Children.Clear();

        // 4.1.6：上中下三段里的"底栏"整块拆掉（完成 / 取消 两个按钮下线，改动全部点即生效）。
        // 现在只剩两段：内容（自动高）+ 弹簧（你手动拉高时多出来的高度落在这里，内容仍顶在上头）。
        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        _col=new StackPanel{VerticalAlignment=VerticalAlignment.Top};
        _col.Children.Add(BuildTitle());
        _col.Children.Add(BuildNameBlock());
        _col.Children.Add(BuildColors());
        _col.Children.Add(Divider(10, 10));   // 圆点底 662 → 编组墨顶 739，净空 77px ≈ 23 DIP，分隔线在中间
        _col.Children.Add(BuildGroups());
        Grid.SetRow(_col, 0);
        root.Children.Add(_col);

        _footRoot = null;                     // 底栏没了
        Body.Children.Add(root);
        FitHeight();
    }

    void FitHeight()
    {
        if (_col==null||ResizingNow||_applyingSize)return;
        // 4.0.2：自由缩放 —— 你手动拉过边之后，高度就完全听你的，不再按内容回改
        // （以前每次 Sync 都重算一遍 Height，跟手的拖动打架，看起来就是"拉不住/自己弹回去"）。
        if (_userSized)
        {
            // 4.1.5：高度听你的，但"内容有多高"每次都得重算。
            // 以前这里直接 return，DesignH 就停在手动拉边那一刻的值上；而整层缩放取的是
            // s = min(宽/430, 高/DesignH)，DesignH 偏大 → s 被拖小 → 内容缩成一块窄条贴在左边，
            // 卡片右侧空出一大片（用户说的"右边留白太多、和左边不一样宽"就是这么来的）。
            _col.Measure(new Size(CardW - PadL - PadR, double.PositiveInfinity));
            _footRoot?.Measure(new Size(CardW - PadL - PadR, double.PositiveInfinity));
            double fh = _footRoot == null ? 0 : _footRoot.DesiredSize.Height;
            DesignW = CardW;
            DesignH = Math.Max(200, PadT + Math.Ceiling(_col.DesiredSize.Height) + Math.Ceiling(fh) + PadB + 2);
            Rezoom();
            SnapWidthToZoom();
            return;
        }
        _col.Measure(new Size(CardW-PadL-PadR,double.PositiveInfinity));
        _footRoot?.Measure(new Size(CardW-PadL-PadR,double.PositiveInfinity));
        double footH=_footRoot==null?0:_footRoot.DesiredSize.Height;
        _autoH=DesignH=Math.Max(200,PadT+Math.Ceiling(_col.DesiredSize.Height)+Math.Ceiling(footH)+PadB+2);
        double width=double.IsNaN(Width)||Width<1?CardW:Width-2*ShadowPad;
        var screen=System.Windows.Forms.Screen.FromHandle(new System.Windows.Interop.WindowInteropHelper(this).Handle).WorkingArea;
        var dpi=VisualTreeHelper.GetDpi(this);
        double top=screen.Top/dpi.DpiScaleY, bottom=screen.Bottom/dpi.DpiScaleY;
        double wantH=Math.Min(bottom-top, Math.Ceiling(DesignH*width/CardW)+2*ShadowPad);
        _applyingSize=true;
        try {
            if(double.IsNaN(Height)||Math.Abs(Height-wantH)>.5)Height=wantH;
            if(!double.IsNaN(Top))Top=Math.Clamp(Top,top,Math.Max(top,bottom-wantH));
        } finally {_applyingSize=false;}
        Rezoom();
    }

    protected override void OnResizeEnd()
    {
        base.OnResizeEnd();
        // 4.0.2：这一次拖放手之后，这块尺寸归你 —— 以后开面板都照这个尺寸，也不再自动改高。
        _userSized = true;
        Rezoom();
        SnapWidthToZoom();
        PersistBounds();
    }

    /// <summary>
    /// 4.1.5：把"卡片比内容宽出来那一截"收掉。
    /// 整层等比缩放取的是 min(宽/430, 高/内容高) —— 高度先到顶时，宽度再多出来的部分就是纯空白，
    /// 而且因为内容左对齐，这一截全堆在右边（用户说的"右边留白太多"）。
    /// 这里按当前缩放把窗口宽收到 CardW * s + 2 * 阴影边，右侧不再有看不见的空格，
    /// 「计划内容」框随之变短，左右内边距自然一样宽。
    /// </summary>
    void SnapWidthToZoom()
    {
        if (ResizingNow || _applyingSize) return;
        double s = Zoom;
        if (s <= 0.01) return;
        double want = Math.Ceiling(CardW * s + 2 * ShadowPad);
        if (Width > want + 1.5)
        {
            _applyingSize = true;
            try { Width = want; } finally { _applyingSize = false; }
            Rezoom();
            PersistBounds();
        }
    }

    /// <summary>
    /// 4.1.6：底栏拆掉之后，"存档高度"里多出来的那一截（原先给完成/取消占的位置）得在开面板时收掉，
    /// 否则每次打开底部都空着一大块玻璃，看着像内容没加载完。
    /// 只往小收、不往大撑：按宽度算出内容整高（DesignH * 宽缩放），比它高就收到它 ——
    /// 收到 DesignH * sW 之后，宽高两个方向的缩放正好相等（都是 sW），内容不会因此再变形。
    /// </summary>
    void SnapHeightToContent()
    {
        if (ResizingNow || _applyingSize) return;
        double cw = Width - 2 * ShadowPad;
        if (cw <= 1) return;
        double sW = cw / CardW;
        double want = Math.Ceiling(DesignH * sW + 2 * ShadowPad);
        if (Height > want + 1.5)
        {
            _applyingSize = true;
            try { Height = want; } finally { _applyingSize = false; }
            Rezoom();
        }
    }

    FrameworkElement BuildTitle()
    {
        // 图三：标题墨底 209 → 标签墨顶 265，净空 56px ≈ 16.6 DIP（扣掉两行自带行距后留 9）
        // 3.6.9：× 挪到右上角，尺寸放大 50%（24 → 36 的框、图标 12 → 18），整行仍然都是抓手。
        var row = new Grid();
        row.Margin = new Thickness(0, 0, 0, 9);
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var t = UI.T("计划管理", TitleFont, new SolidColorBrush(Pal.Ink), 600);
        _header=t;
        t.Background = Brushes.Transparent;
        t.VerticalAlignment = VerticalAlignment.Center;
        t.MouseLeftButtonDown += (_, e) => BeginDrag(e);     // 标题就是抓手
        row.Children.Add(t);
        Grid.SetColumn(t, 0);

        // 4.2.1：和主窗口标题栏同一套 —— 软圆角方底（radius 9）、统一浓度、按压缩放自动分级
        var close = new Tap(Pal.Dark ? Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x12, 0x00, 0x00, 0x00), 9)
        {
            Width = 32,
            Height = 32,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(9, -6, -6, -6),   // 往右上方探出去一点，视觉上贴住内容右上角
            Child = UI.Icon(Ico.Close, 15, new SolidColorBrush(Pal.Ink), 2.0),
            ToolTip = "关闭",
        };
        close.Clicked+=CloseNow;
        row.Children.Add(close);
        Grid.SetColumn(close, 1);
        return row;
    }

    TextBlock Cap(string text, double top, double bottom)
    {
        // 图三：三个标签和标题同一个墨色，只小一档（18）
        var t = UI.T(text, CapFont, new SolidColorBrush(Pal.Ink), 500);
        t.Margin = new Thickness(0, top, 0, bottom);
        return t;
    }

    Border Divider(double top = 6, double bottom = 8) => new Border
    {
        Height = 1,
        Margin = new Thickness(0, top, 0, bottom),
        Background = new SolidColorBrush(Color.FromArgb(Pal.Dark ? (byte)0x26 : (byte)0x1E, Pal.Ink.R, Pal.Ink.G, Pal.Ink.B)),
    };

    FrameworkElement BuildNameBlock()
    {
        _name = new TextBox
        {
            FontFamily = UI.UiFont,
            FontSize = BoxFont,
            Foreground = new SolidColorBrush(Pal.Ink),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(0),
            VerticalContentAlignment = VerticalAlignment.Center,
            CaretBrush = new SolidColorBrush(Pal.Ink),
            SelectionBrush = new SolidColorBrush(Pal.Blue),
            Height=BoxH-2, TextWrapping=TextWrapping.NoWrap, AcceptsReturn=true,
            VerticalScrollBarVisibility=ScrollBarVisibility.Hidden,HorizontalScrollBarVisibility=ScrollBarVisibility.Hidden,MaxLength=32768,
        };
        _name.PreviewKeyDown+=(_,e)=>{
            if(e.Key!=Key.Enter)return;
            if(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))Writing.NewLine(_name);
            else CloseNow();          // 4.1.6：回车 = 收起（正文早就随打字落地了）
            e.Handled=true;
        };
        // 4.1.6：正文改成"边打边落地" —— 停手 600ms 就把这一条写进 Store（列表那一行同时变字）。
        // 600ms 是给连打留的余量：一口气打完只落地一次、只记一帧撤销，不会打一个字撤一步。
        _name.TextChanged+=(_,_)=>{
            if(_priming||_name.IsReadOnly)return;
            if(_textTimer==null){
                _textTimer=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromMilliseconds(600)};
                _textTimer.Tick+=(_,_)=>{_textTimer.Stop();ApplyTextNow();};
            }
            _textTimer.Stop();_textTimer.Start();
        };
        System.Windows.Automation.AutomationProperties.SetName(_name,"编辑正文");

        _nameBox = new Border
        {
            Height=BoxH,
            CornerRadius = new CornerRadius(18),
            BorderThickness = new Thickness(1),
            BorderBrush = new SolidColorBrush(Color.FromArgb(Pal.Dark ? (byte)0x3E : (byte)0x28, Pal.Ink.R, Pal.Ink.G, Pal.Ink.B)),
            Background = new SolidColorBrush(Color.FromArgb(Pal.Dark ? (byte)0x18 : (byte)0x0E, Pal.Ink.R, Pal.Ink.G, Pal.Ink.B)),
            Padding = new Thickness(16, 0, 16, 0),       // 图三里框左沿 239、文字左沿 275 → 内缩 36px ≈ 11 DIP，取值 16 更稳
            Child = _name,
        };
        // 光标只在"真的点进这个框"时出现；Focus() 会把光标顶到字头，所以按点击位置摆回去
        _nameBox.PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (_name.IsReadOnly) return;
            if (_name.IsKeyboardFocusWithin) return;
            _name.Focus();
            int idx = _name.GetCharacterIndexFromPoint(e.GetPosition(_name), true);
            _name.CaretIndex = idx < 0 ? _name.Text.Length : idx;
        };

        var wrap = new StackPanel();
        _contentLabel=Cap("计划内容",0,5);
        wrap.Children.Add(_contentLabel);
        // 4.1.8：框改成左右等距。
        // 4.1.5 / 4.1.7 曾把它收成内容宽的 86% → 81.7%（右边留 14% / 18.3% 空白），
        // 结果右边空出一大截、左边只有卡片内边距，两张图里都显得"框往左偏"。
        // 现在直接铺满 Body 的内容宽：卡片内边距 PadL = PadR = 20，左右两道间隙天然相等，
        // 框的两端也正好跟标题、分隔线、胶囊行同一条竖线。宽度跟着卡片走，卡片变宽框就变长。
        wrap.Children.Add(_nameBox);
        wrap.Margin = new Thickness(0, 0, 0, 7);     // 框底 465 → 下个标签墨顶 500，净空 35px ≈ 10 DIP
        return wrap;
    }

    FrameworkElement BuildColors()
    {
        var host = new StackPanel();
        host.Children.Add(Cap("颜色标记", 0, 9));    // 标签墨底 553 → 圆点顶 595，净空 42px ≈ 12.5 DIP

        var row = new UniformGrid
        {
            Columns = NoteList.Tints.Length + 2,    // 六色 + 自定义 + 无颜色
            Width = Cell * (NoteList.Tints.Length + 2),   // 每颗固定 32，窄了整体等比缩，不会挤爆
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Left,
        };

        for (int i = 0; i < NoteList.Tints.Length; i++)
        {
            string hex = NoteList.Tints[i];
            string name = NoteList.TintNames[i];
            var color = Palette.C(hex);

            var cell = new Grid { Width = Cell, Height = Cell };
            var glow = BuildGlow(color);
            cell.Children.Add(glow);
            // 选中圈：直径比球大 5，正好卡在光晕和球之间，一眼看出"就是这个色"
            var ring = new Border
            {
                Width = 28, Height = 28,
                CornerRadius = new CornerRadius(14),
                BorderThickness = new Thickness(1.8),
                BorderBrush = new SolidColorBrush(color),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false,
                Opacity = 0,
            };
            cell.Children.Add(ring);
            cell.Children.Add(Ball(color));
            var check=UI.Icon(Ico.Check,16,(color.R*3+color.G*6+color.B>1480)?Brushes.Black:Brushes.White,2.6);
            check.VerticalAlignment=VerticalAlignment.Center;
            check.HorizontalAlignment=HorizontalAlignment.Center;
            cell.Children.Add(check);_checks[i]=check;

            var tap = new Tap(Colors.Transparent, Cell / 2)
            {
                Width = Cell,
                Height = Cell,
                Child = cell,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = "标" + name + "色",
            };
            // 4.1.6：点色 = 当场落地（没有「完成」了）。要点下那一行立刻换色、并且当晚就存进 notes.json；
            // 「无颜色」走同一条路径（hex 传 null）。这一步同时记一帧撤销，Ctrl+Z 能退回去。
            tap.Clicked+=()=>{
                if(Targets().Count==0){FlashGroupTip("先在列表里选一条计划，再挑颜色");return;}
                ApplyColor(hex);
            };

            row.Children.Add(tap);
            _dot[i] = tap;
            _halo[i] = glow;
            _rings[i] = ring;
        }

        // 自定义：一圈过渡渐变（点了开系统取色器）
        _custom = CircleCell(RainbowDot(23), "自定义颜色", PickCustom);
        row.Children.Add(_custom);

        // 无颜色：空心圈，排在最后一个
        _noColor=CircleCell(Hollow(),"无颜色",()=>{
            if(Targets().Count==0){FlashGroupTip("先在列表里选一条计划，再挑颜色");return;}
            ApplyColor(null);
        });
        row.Children.Add(_noColor);

        host.Children.Add(new Viewbox
        {
            Stretch = Stretch.Uniform,
            StretchDirection = StretchDirection.DownOnly,   // 只缩不放：宽了不把圆点撑大
            HorizontalAlignment = HorizontalAlignment.Left,
            Child = row,
        });
        return host;
    }

    static Border BuildGlow(Color c) => new Border
    {
        Width = Cell - 2,
        Height = Cell - 2,
        CornerRadius = new CornerRadius((Cell - 2) / 2),
        Background = new RadialGradientBrush
        {
            GradientStops = new GradientStopCollection
            {
                new GradientStop(Color.FromArgb(0x8C, c.R, c.G, c.B), 0.0),
                new GradientStop(Color.FromArgb(0x3A, c.R, c.G, c.B), 0.55),
                new GradientStop(Color.FromArgb(0x00, c.R, c.G, c.B), 1.0),
            },
        },
        Opacity = 0,
        IsHitTestVisible = false,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
    };

    Border Ball(Color c) => new Border
    {
        Width = 23,
        Height = 23,
        CornerRadius = new CornerRadius(11.5),
        Background = new SolidColorBrush(c),
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
        IsHitTestVisible = false,
    };

    /// <summary>
    /// 「自定义」那颗：市面取色器上的色相环（一圈连续色相，中间挖空成环）。
    /// 以前是"六种颜色拼一圈"，看着像色块拼盘；现在按色相角直接算色，360° 连续过渡，
    /// 中间挖掉 42% 露出底色，读起来就是"更多颜色 / 自己调"。
    /// </summary>
    internal static FrameworkElement RainbowDot(double d)
    {
        double r = d / 2;
        double inner = r * 0.58;
        var host = new Grid { Width = d, Height = d, IsHitTestVisible = false };

        // 外圆挖掉内圆 = 一个环；所有扇形都落在这个环里
        var ring = Geometry.Combine(
            new EllipseGeometry(new Point(r, r), r, r),
            new EllipseGeometry(new Point(r, r), inner, inner),
            GeometryCombineMode.Exclude, null);
        host.Clip = ring;

        var center = new Point(r, r);
        const int steps = 72;
        for (int i = 0; i < steps; i++)
        {
            double a0 = i * 360.0 / steps;
            double a1 = (i + 1) * 360.0 / steps + 0.8;     // 轻微重叠，避免细缝
            var c = HueColor((a0 + a1) / 2);

            var fig = new PathFigure { StartPoint = center, IsClosed = true, IsFilled = true };
            fig.Segments.Add(new LineSegment(OnCircle(center, r + 1, a0), false));
            fig.Segments.Add(new ArcSegment(OnCircle(center, r + 1, a1), new Size(r + 1, r + 1), 0, false, SweepDirection.Clockwise, false));
            var geo = new PathGeometry();
            geo.Figures.Add(fig);

            host.Children.Add(new System.Windows.Shapes.Path
            {
                Data = geo,
                Fill = new SolidColorBrush(c),
                IsHitTestVisible = false,
            });
        }
        return host;
    }

    /// <summary>角度 → 色相（HSV 里的 H），饱和度/明度压到"取色器色环"那种口径，不至于刺眼。</summary>
    static Color HueColor(double deg)
    {
        double h = (((deg % 360) + 360) % 360) / 60.0;
        const double s = 0.72, v = 0.98;
        int i = (int)Math.Floor(h) % 6;
        double f = h - Math.Floor(h);
        double p = v * (1 - s), q = v * (1 - s * f), t = v * (1 - s * (1 - f));
        double rr, gg, bb;
        switch (i)
        {
            case 0: rr = v; gg = t; bb = p; break;
            case 1: rr = q; gg = v; bb = p; break;
            case 2: rr = p; gg = v; bb = t; break;
            case 3: rr = p; gg = q; bb = v; break;
            case 4: rr = t; gg = p; bb = v; break;
            default: rr = v; gg = p; bb = q; break;
        }
        return Color.FromRgb((byte)Math.Round(rr * 255), (byte)Math.Round(gg * 255), (byte)Math.Round(bb * 255));
    }

    static Point OnCircle(Point c, double r, double deg)
    {
        double a = deg * Math.PI / 180.0;
        return new Point(c.X + r * Math.Cos(a), c.Y + r * Math.Sin(a));
    }

    /// <summary>空心圈（"无颜色"那颗）。</summary>
    FrameworkElement Hollow() => new Border
    {
        Width = 23,
        Height = 23,
        CornerRadius = new CornerRadius(11.5),
        BorderThickness = new Thickness(1.8),
        BorderBrush = new SolidColorBrush(Color.FromArgb(Pal.Dark ? (byte)0xB4 : (byte)0x84, Pal.Ink.R, Pal.Ink.G, Pal.Ink.B)),
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
        IsHitTestVisible = false,
    };

    /// <summary>一颗只有图形的圆钮（自定义 / 无颜色）。</summary>
    Tap CircleCell(FrameworkElement face, string tip, Action click)
    {
        var cell = new Grid { Width = Cell, Height = Cell };
        cell.Children.Add(face);

        var tap = new Tap(Colors.Transparent, Cell / 2)
        {
            Width = Cell,
            Height = Cell,
            Child = cell,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            ToolTip = tip,
        };
        tap.Clicked += click;
        return tap;
    }

    FrameworkElement BuildGroups()
    {
        var section=new StackPanel();

        // 4.1.6：「新增」从底栏搬到编组这一行，收成一颗「+」。
        // 为什么放这行而不是跟着胶囊排在最后：胶囊一多就往右滚走了，「+」跟着滚就再也点不到；
        // 钉在「编组」标签同一行的右端，组再多它也在原地。
        // 用 DockPanel + 固定行高 26：标签与「+」都在这一行里垂直居中，二者中心严格同高
        //（用 Grid 时「+」会落到标签与胶囊之间那半档，看着像飘在缝里）。
        var head=new DockPanel{Height=26,LastChildFill=true,Margin=new Thickness(0,0,0,6),Background=Brushes.Transparent};
        _addBtn=PlusButton();
        DockPanel.SetDock(_addBtn,Dock.Right);
        head.Children.Add(_addBtn);
        _groupCap=Cap("编组",0,0);
        _groupCap.VerticalAlignment=VerticalAlignment.Center;
        head.Children.Add(_groupCap);
        section.Children.Add(head);

        // 4.0.2：编组胶囊永远排一行。以前是 WrapPanel 套在 KineticScroll 里（MaxHeight=3 行），
        // 组一多就换行 —— 6 个组换 3 行，内容高度一涨就把底栏顶出卡片（图二）。
        // 现在：单行 StackPanel + 固定一行高的视口 + ClipToBounds，超出的部分靠"按住往左拖"平移看。
        _groupWrap=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Left};
        _groupHost=new Canvas{Height=ChipH+6,ClipToBounds=true,HorizontalAlignment=HorizontalAlignment.Stretch};
        Canvas.SetTop(_groupWrap,0);
        Canvas.SetLeft(_groupWrap,0);
        _groupHost.Children.Add(_groupWrap);
        _groupHost.SizeChanged+=(_,_)=>ClampGroupNow();
        BindGroupPan(_groupHost);
        section.Children.Add(_groupHost);
        return section;
    }

    /// <summary>
    /// 4.1.6：编组行右端那颗「+」（4.1.8 起是裸加号，不戴板）。颜色全取当前 Palette，
    /// 深浅玻璃 / 七色亚克力板下自动跟着变。悬停有 120ms 的圆形淡洗 + 一颗带标题和说明的气泡。
    /// </summary>
    Tap PlusButton()
    {
        // 4.1.8：回到"单纯的 +"—— 没有浅板、没有描边、不占视觉重量，就是一个加号。
        // 4.1.6 曾经为了在亮壁纸上看得见，给它套过一块 26×26 的圆角浅板；
        // 现在板子撤掉，只留墨色笔画（13 → 14、线宽 2.2，笔画略加粗补回可读性）。
        // 静止时不着任何底色；鼠标移上去才浮出一圈 21% 墨色的淡洗（120ms），
        // 有反馈但不改变"它是一个 +"这件事。悬停的淡洗画在 Tap 自绘层上，
        // 不再像带板那版需要去改 Child 的底。
        var glyph = UI.Icon(Ico.Plus, 14, new SolidColorBrush(Pal.Ink), 2.2);
        // 悬停色直接交给 Tap 自己的 _bg：它在 MouseEnter 里把底色 120ms 过渡到 _hoverColor、
        // 离开时回 Transparent —— 静止时一像素都不画，移上去才浮出一圈 21% 墨色的圆洗。
        var washOn = Color.FromArgb(0x36, Pal.Ink.R, Pal.Ink.G, Pal.Ink.B);
        var tap = new Tap(washOn, 13)
        {
            Width = 26, Height = 26,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 3, 0, 0),   // 和「编组」标签的光学中心对齐（字面重心比行盒低约 3 DIP）
            Child = glyph,
        };
        tap.Clicked += AddGroup;
        tap.ToolTip=PlusTip();
        System.Windows.Controls.ToolTipService.SetInitialShowDelay(tap,380);
        System.Windows.Controls.ToolTipService.SetShowDuration(tap,12000);
        System.Windows.Controls.ToolTipService.SetPlacement(tap,System.Windows.Controls.Primitives.PlacementMode.Bottom);
        return tap;
    }

    /// <summary>「+」的气泡：一行标题 + 两行说明，颜色取全局 Tip 资源（浅板墨气泡 / 深板奶白气泡）。</summary>
    FrameworkElement PlusTip()
    {
        Brush ink=null;
        try{ ink=(Brush)Application.Current.Resources["TipInk"]; }catch{ }
        ink??=new SolidColorBrush(Pal.Ink);

        var box=new StackPanel{MaxWidth=228};
        box.Children.Add(UI.T("新建编组",12.6,ink,600,17));
        var body=UI.T("立刻建一个组，并把当前这条计划放进去（不用再点完成）。组名是就地可改的：直接敲字，回车确认。",11.9,ink,400);
        body.TextWrapping=TextWrapping.Wrap;
        body.Opacity=0.82;
        body.Margin=new Thickness(0,3,0,0);
        box.Children.Add(body);
        var hint=UI.T("组太多放不下时，按住胶囊那条往左右拖。",11.9,ink,400);
        hint.TextWrapping=TextWrapping.Wrap;
        hint.Opacity=0.62;
        hint.Margin=new Thickness(0,2,0,0);
        box.Children.Add(hint);
        return box;
    }

    /// <summary>按住编组那一条往左/往右拖，超出右边框的组就跟着平移出来；不动的时候什么都不发生。</summary>
    void ApplyGroupShift(double x)
    {
        if (_groupWrap != null) Canvas.SetLeft(_groupWrap, x);
    }

    void BindGroupPan(Canvas host)
    {
        host.PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (_renamingGid != null) return;
            _groupPress = true; _groupDragging = false;
            _groupStartX = e.GetPosition(host).X;
            _groupOffset0 = Canvas.GetLeft(_groupWrap);
            if (double.IsNaN(_groupOffset0)) _groupOffset0 = 0;
        };
        host.PreviewMouseMove += (_, e) =>
        {
            if (!_groupPress) return;
            if (e.LeftButton != MouseButtonState.Pressed) { _groupPress = false; _groupDragging = false; return; }
            double dx = e.GetPosition(host).X - _groupStartX;
            if (!_groupDragging)
            {
                if (Math.Abs(dx) < 4) return;          // 4 DIP 以内算点，不算拖（胶囊的点击不受影响）
                _groupDragging = true;
                try { Mouse.Capture(host); } catch { }  // 抓住鼠标 → 胶囊收不到抬起，这一下不会误点
            }
            ApplyGroupShift(ClampGroup(_groupOffset0 + dx));
            // 4.1.1：记速度，松手才有惯性（取最近两次移动的时间差，太旧就作废）
            var now = Environment.TickCount64;
            if (now - _gvT > 0)
            {
                double inst = (e.GetPosition(host).X - _gvX) / (now - _gvT) * 1000;   // DIP/秒
                _gvV = _gvV * 0.6 + inst * 0.4;
                _gvX = e.GetPosition(host).X; _gvT = now;
            }
            e.Handled = true;
        };
        host.PreviewMouseLeftButtonUp += (_, e) =>
        {
            bool was = _groupDragging;
            _groupPress = false; _groupDragging = false;
            if (was) { try { Mouse.Capture(null); } catch { } e.Handled = true; }
            if (was) GlideGroup();
        };
        host.LostMouseCapture += (_, _) => { _groupPress = false; _groupDragging = false; };
        host.MouseWheel += (_, e) =>
        {
            double view = host.ActualWidth, content = GroupContentW();
            if (content <= view + 1) return;
            ApplyGroupShift(ClampGroup(GroupShiftNow() + (e.Delta > 0 ? 48 : -48)));
            e.Handled = true;
        };
    }

    double GroupContentW()
    {
        if (_groupWrap == null) return 0;
        return Math.Max(_groupWrap.ActualWidth, _groupWrap.DesiredSize.Width);
    }

    static readonly bool GrpDbg = Environment.GetEnvironmentVariable("SHEERNOTE_GRP_DEBUG") == "1";
    static void GrpLog(string s)
    {
        if (!GrpDbg) return;
        try
        {
            System.IO.File.AppendAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "sheernote_grp.log"),
                DateTime.Now.ToString("HH:mm:ss.fff") + " " + s + "\r\n");
        }
        catch { }
    }

    // 4.1.1：编组横向拖动的速度采样（DIP/秒）
    double _gvX, _gvV;
    long _gvT;

    /// <summary>
    /// 4.1.1：松手后的横向惯性。只有"甩"得够快（>260 DIP/秒）才继续滑，
    /// 每帧摩擦 0.92，慢到 20 DIP/秒停住；撞到两端立刻停（不做回弹，回弹会显得没停稳）。
    /// </summary>
    void GlideGroup()
    {
        if (!UI.MotionOn || Math.Abs(_gvV) < 260 || _groupHost == null) { _gvV = 0; return; }
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        double v = _gvV;
        timer.Tick += (_, _) =>
        {
            v *= 0.92;
            double cur = GroupShiftNow();
            double raw = cur + v * 0.016;
            double next = ClampGroup(raw);
            ApplyGroupShift(next);
            bool edge = Math.Abs(next - raw) > 0.5;
            if (Math.Abs(v) < 20 || edge) { timer.Stop(); _gvV = 0; }
        };
        timer.Start();
    }

    double ClampGroup(double x)
    {
        double view = _groupHost?.ActualWidth ?? 0, content = GroupContentW();
        double r = (view <= 0 || content <= view + 0.5) ? 0 : Math.Min(0, Math.Max(view - content, x));
        GrpLog(string.Format("clamp x={0:F1} view={1:F1} content={2:F1} des={3:F1} act={4:F1} -> {5:F1}",
            x, view, content, _groupWrap?.DesiredSize.Width ?? -1, _groupWrap?.ActualWidth ?? -1, r));
        return r;
    }

    double GroupShiftNow()
    {
        double x = _groupWrap == null ? 0 : Canvas.GetLeft(_groupWrap);
        return double.IsNaN(x) ? 0 : x;
    }

    void ClampGroupNow()
    {
        if (_groupWrap == null) return;
        ApplyGroupShift(ClampGroup(GroupShiftNow()));
    }

    // 4.1.6：BuildFoot / BigButton 两个方法随「完成 / 取消」一起删掉了。
    // 底栏没了之后，"新建组"变成编组行那颗「+」（见 PlusButton），
    // "落地"这件事也不再需要一个按钮 —— 每次点击当场写进 Store。

    Tap GroupChip(string text, bool on, Action click, string gid = null)
    {
        // 图三：胶囊 40 高、字 16（墨高 53px）、左右各留 25、间距 9，未选中是"细一圈的灰描边 + 透明底"
        var t = UI.T(text, ChipFont, new SolidColorBrush(on ? Pal.Blue : Pal.Ink), on ? 600 : 500);
        t.VerticalAlignment = VerticalAlignment.Center;
        var tap = new Tap(Colors.Transparent, ChipH / 2)
        {
            Height = ChipH,
            Padding = new Thickness(ChipPadX, 0, ChipPadX, 0),
            Margin = new Thickness(0, 0, ChipGap, 6),
            VerticalAlignment = VerticalAlignment.Center,
            BorderThickness = new Thickness(on ? 1.5 : 1),
            BorderBrush = on
                ? new SolidColorBrush(Pal.Blue)
                : new SolidColorBrush(Color.FromArgb(Pal.Dark ? (byte)0x36 : (byte)0x24, Pal.Ink.R, Pal.Ink.G, Pal.Ink.B)),
            Background = on
                ? new SolidColorBrush(Color.FromArgb(Pal.Dark ? (byte)0x26 : (byte)0x14, Pal.Blue.R, Pal.Blue.G, Pal.Blue.B))
                : Brushes.Transparent,
            CornerRadius = new CornerRadius(ChipH / 2),
            Child = t,
        };
        t.TextTrimming=TextTrimming.CharacterEllipsis;
        tap.MaxWidth=CardW-PadL-PadR-ChipGap;
        System.Windows.Automation.AutomationProperties.SetName(tap,text+(on?" 已选":""));
        if (gid != null)
        {
            // 双击改这个编组的名字（默认组不给改：它是"没有编组"那一档）
            tap.Tag = gid;                      // 3.7.0：拖动排序时靠它认出"拖的是哪个组"
            tap.ToolTip = "双击改名字 · 右键删除编组";
            tap.MouseLeftButtonDown += (_, e) =>
            {
                if (e.ClickCount != 2) return;
                e.Handled = true;
                _renamingGid = gid;
                Sync();
            };
            // 3.7.0：右键删编组。删的只是"组"这层壳 —— 里面的计划不会被删，只是回到未分组。
            tap.MouseRightButtonUp += (_, e) =>
            {
                e.Handled = true;
                DeleteGroup(gid);
            };
        }

        tap.Clicked += click;
        return tap;
    }

    /// <summary>正在改名的那颗胶囊：原地换成输入框，回车落地、Esc 放弃。</summary>
    FrameworkElement RenameChip(string gid, string name)
    {
        // 输入框宽度按原名字量出来：胶囊宽度几乎不变，右边那颗也不会被顶出去（3.6.3）
        double tw = 60;
        try
        {
            var probe = UI.T(name ?? "", ChipFont, Brushes.Black, 500);
            probe.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            tw = probe.DesiredSize.Width;
        }
        catch { }
        double boxW = Math.Max(40, Math.Min(120, tw + 14));

        var box = new TextBox
        {
            Text = name ?? "",
            MaxLength=12,
            FontFamily = UI.UiFont,
            FontSize = ChipFont,
            Foreground = new SolidColorBrush(Pal.Ink),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(0),
            CaretBrush = new SolidColorBrush(Pal.Ink),
            SelectionBrush = new SolidColorBrush(Pal.Blue),
            Width = boxW,
            Height = ChipH - 4,
            VerticalContentAlignment = VerticalAlignment.Center,
        };
        _renBox = box;
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { CommitGroupName(gid, box.Text); e.Handled = true; }
            else if (e.Key == Key.Escape) { _renamingGid = null; Sync(); e.Handled = true; }
        };
        box.LostKeyboardFocus += (_, _) =>
        {
            if (_renamingGid == gid) CommitGroupName(gid, box.Text);
        };

        var chip = new Border
        {
            Height = ChipH,
            CornerRadius = new CornerRadius(ChipH / 2),
            BorderThickness = new Thickness(1.5),
            BorderBrush = new SolidColorBrush(Pal.Blue),
            Background = new SolidColorBrush(Color.FromArgb(Pal.Dark ? (byte)0x26 : (byte)0x14, Pal.Blue.R, Pal.Blue.G, Pal.Blue.B)),
            Padding = new Thickness(ChipPadX, 0, ChipPadX, 0),
            Margin = new Thickness(0, 0, ChipGap, 6),
            VerticalAlignment = VerticalAlignment.Center,
            Child = box,
        };

        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, new Action(() =>
        {
            box.Focus();
            box.SelectAll();
        }));
        // 双击的第二下会落在刚生成的输入框里，WPF 按"双击选词"把半截名字选上，
        // 于是接着打字/粘贴就变成插在中间（"分生活2"就是这么来的）。等一下再全选一次。
        var fixSel = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(220) };
        fixSel.Tick += (_, _) =>
        {
            fixSel.Stop();
            if (_renamingGid == gid && ReferenceEquals(_renBox, box) && box.IsKeyboardFocused) box.SelectAll();
        };
        fixSel.Start();
        return chip;
    }

    void CommitGroupName(string gid, string text)
    {
        if(_renamingGid!=gid)return;
        text=(text??"").Trim();
        if(text.Length==0||text=="默认组"||Store.Data.groups.Any(p=>p.Key!=gid&&p.Value.name==text)){
            FlashGroupTip("组名为空或重名，请换一个名称");
            return;
        }
        _renamingGid=null;_renBox=null;
        // 4.1.6：组名也当场落地（原来要等「完成」才写回去）
        if(Store.Data.groups.TryGetValue(gid,out var g)&&g.name!=text){ g.name=text; Persist(); _target?.Rebuild(); }
        Sync();
    }

    // 3.8.0：ChipAt / ReorderChipTo / CommitChipOrder 三个方法随"拖动换位"一起删掉了。

    /// <summary>3.7.0：右键删编组。只解散这一组，里面的计划原样留在列表里（回到未分组）。</summary>
    void DeleteGroup(string gid)
    {
        if (string.IsNullOrEmpty(gid)) return;
        if (_renamingGid == gid) { _renamingGid = null; _renBox = null; }
        // 4.1.6：删组也当场落地（成员一条都不删，只是把 gid 清掉回到默认组）
        bool hit = Store.Data.groups.Remove(gid);
        foreach (var n in Store.Data.All) if (n.gid == gid) { n.gid = null; hit = true; }
        if (hit) { Persist(); _target?.Rebuild(); }
        Sync();
    }

    /// <summary>新建的组排在最后，右边常常在可视区之外 —— 把那一行平移到最右，让新组和改名框都看得见。</summary>
    void ScrollToRightEnd()
    {
        if (_groupHost == null) return;
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, new Action(() =>
        {
            try
            {
                _groupHost.UpdateLayout();
                double view = _groupHost.ActualWidth, content = GroupContentW();
                ApplyGroupShift(content > view ? view - content : 0);
            }
            catch { }
        }));
    }

    // ---------------- 数据侧 ----------------

    void Sync()
    {
        if (_name == null) return;
        var tgt = Targets();
        int n = tgt.Count;
        // 4.1.6：高亮不再是"我点过什么"，而是"数据现在是什么" —— 同一批条目颜色/编组一致才亮起来
        _color = n > 0 && tgt.All(x => x.color == tgt[0].color) ? tgt[0].color : null;
        _pickedGid = n > 0 && tgt.All(x => x.gid == tgt[0].gid) ? tgt[0].gid : null;
        string single=_color;

        bool editable = n == 1;
        _name.IsReadOnly = !editable;
        _name.Foreground = new SolidColorBrush(editable ? Pal.Ink : Pal.Muted);
        if(_priming){
            // 4.1.4：名字从快照目标里取 —— 后面选中被清掉时框里也不会变成"先选一条记录"
            _name.Text = n==1 ? (tgt[0].text ?? "") : n==0 ? "先选一条记录" : "已选 "+n+" 项 · 批量修改";
        }

        // 已上色的那几颗亮起光晕
        for (int i = 0; i < _halo.Length; i++)
        {
            bool on = single != null && string.Equals(single, NoteList.Tints[i], StringComparison.OrdinalIgnoreCase);
            if (_halo[i] != null) _halo[i].Opacity = on ? 1 : 0;
            if (_checks[i] != null) _checks[i].Opacity = on ? 1 : 0;
            if (_dot[i] != null) _dot[i].Interactive = n > 0;
            // 4.0.3：选中的那一颗除了打勾，外面再套一圈同色描边 ——
            // 面板被拉小、或者那颗颜色本身很淡时，光靠一个 16 号的白勾看不出"已经选中了"，
            // 用户会以为点了没反应（颜色标记"失效"）。
            if (_rings[i] != null) _rings[i].Opacity = on ? 1 : 0;
        }
        if (_noColor != null) _noColor.Opacity = n > 0 ? 1 : 0.45;
        if (_custom != null) _custom.Opacity = n > 0 ? 1 : 0.45;

        if (_groupWrap != null)
        {
            _groupWrap.Children.Clear();
            bool uniform=n>0&&tgt.All(x=>x.gid==tgt[0].gid);
            string gid=_pickedGid;

            // 4.1.6：点胶囊当场改归属（原来要等「完成」）。「默认组」= 把 gid 清成 null。
            _groupWrap.Children.Add(GroupChip("默认组", uniform && string.IsNullOrEmpty(gid), () => AssignGroup(null)));

            // 3.7.0：按 order 排（拖过就按你排的次序），没 order 的老数据仍按名字
            foreach (var kv in Store.Data.groups.OrderBy(x => x.Value?.order ?? 0)
                                     .ThenBy(x => x.Value?.name ?? "", StringComparer.Ordinal))
            {
                string g = kv.Key;
                string label = string.IsNullOrEmpty(kv.Value?.name) ? "编组" : kv.Value.name;

                if (g == _renamingGid)
                {
                    _groupWrap.Children.Add(RenameChip(g, label));
                    continue;
                }

                _groupWrap.Children.Add(GroupChip(label, uniform && gid == g, () => AssignGroup(g), g));
            }

            // 3.7.0：「+」永远是一颗正常的按钮（点一下就有新组），不再有"半灰"的假禁用态
            if (_addBtn != null) _addBtn.Interactive = true;
        }

        ClampGroupNow();   // 组增删之后，平移量要跟着新的内容宽度重新夹住
        FitHeight();
    }

    /// <summary>3.6.9：条件不够时借「编组」这行标签闪一句提示（不动布局、不出浮层）。</summary>
    void FlashGroupTip(string text)
    {
        if (_groupCap == null) return;
        _groupCap.Text = text;
        _groupCap.Foreground = new SolidColorBrush(Pal.Blue);
        if (_groupTipTimer == null)
        {
            _groupTipTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1700) };
            _groupTipTimer.Tick += (_, _) =>
            {
                _groupTipTimer.Stop();
                if (_groupCap == null) return;
                _groupCap.Text = "编组";
                _groupCap.Foreground = new SolidColorBrush(Pal.Ink);
            };
        }
        _groupTipTimer.Stop();
        _groupTipTimer.Start();
    }

    string Identity()=>_target==null?"":string.Join(",",_target.SelectedNotes.Select(x=>x.uid));

    /// <summary>
    /// 4.1.4：面板打开时把"这批是谁"按 uid 记下来。
    /// 这块面板是独立窗口，主窗那边只要有人点一下空白，选中就被清掉；以前颜色/内容/编组全挂在
    /// "后面列表还选着"上，一旦清了，点色点没反应、完成也只会提示"原记录已变化" ——
    /// 用户看到的"颜色标记失效"就是这个。现在目标按 uid 记，后面选不选中都不影响改这一条。
    /// </summary>
    int[] _uids = Array.Empty<int>();

    List<Note> Targets()
    {
        var res = new List<Note>();
        // 构造期（ApplyPalette → Sync）还没有 _scope，这里必须自己兜一下，否则 At(null) 直接抛
        string key = string.IsNullOrEmpty(_scope) ? (IsMemo ? "memo" : _app?.ActiveDay) : _scope;
        if (!string.IsNullOrEmpty(key))
        {
            var all = Store.Data.At(key);
            if (all != null)
                foreach (var u in _uids)
                {
                    var hit = all.FirstOrDefault(x => x.uid == u);
                    if (hit != null) res.Add(hit);
                }
        }
        if (res.Count == 0)
        {
            var live = _target?.SelectedNotes;
            if (live != null) res.AddRange(live);
        }
        return res;
    }

    void SelectionUpdated(){if(IsVisible&&Identity()!=""&&_ids!=Identity())StartChange();}

    // ---------------- 4.1.6：点即生效 ----------------
    // 底栏「完成 / 取消」下线之后，这块面板里每个动作都在"点下去的那一下"写进 Store：
    //   · 颜色        → ApplyColor
    //   · 计划内容    → 打字停手 600ms / 收起面板时 ApplyTextNow
    //   · 编组胶囊    → AssignGroup
    //   · 新建组(+)   → AddGroup（建组 + 立刻把当前条目放进去）
    //   · 组名        → CommitGroupName
    //   · 右键删组    → DeleteGroup
    // 每次落地都走 Store.Touch()：写盘（320ms 防抖）＋记一帧撤销，Ctrl+Z 能退。
    // 唯一的例外是"不改就不写"—— 值没变时直接返回，免得点一下同色也留一帧撤销。

    /// <summary>把改动交给 Store：排队写盘 + 记撤销帧，但不重载窗口、不弹"记录已更新"。</summary>
    void Persist() => _app.DataTouched();

    /// <summary>点色（hex=null 表示「无颜色」）：写进目标条目，并让后面列表那一行当场重画。</summary>
    void ApplyColor(string hex)
    {
        var tg = Targets();
        if (tg.Count == 0) return;
        bool diff = false;
        foreach (var n in tg)
            if (!string.Equals(n.color ?? "", hex ?? "", StringComparison.OrdinalIgnoreCase)) { n.color = hex; diff = true; }
        if (diff)
        {
            Persist();
            _target?.Rebuild();     // 只重画行，不关面板、不重载数据
        }
        Sync();
    }

    /// <summary>正文落地：只在"真的改了"且"不是空的"时写。空文本留给用户继续打，别把这一条清成空行。</summary>
    void ApplyTextNow()
    {
        var tg = Targets();
        if (tg.Count != 1 || _name == null) return;
        string txt = _name.Text ?? "";
        if (string.IsNullOrWhiteSpace(txt)) return;
        if (txt == (tg[0].text ?? "")) return;
        tg[0].text = txt;
        Persist();
        _target?.Rebuild();
    }

    /// <summary>收起之前把防抖里压着的那半截正文补上。</summary>
    void FlushText()
    {
        _textTimer?.Stop();
        ApplyTextNow();
    }

    /// <summary>点编组胶囊：立刻改归属（gid=null 就是「默认组」）。</summary>
    void AssignGroup(string gid)
    {
        var tg = Targets();
        bool diff = false;
        foreach (var n in tg)
            if (!string.Equals(n.gid, gid, StringComparison.Ordinal)) { n.gid = gid; diff = true; }
        if (diff && tg.Count > 0)
        {
            if (gid != null && Store.Data.groups.TryGetValue(gid, out var g)) g.folded = false;   // 组收着的话展开，不然点完找不到
            Persist();
            _target?.Rebuild();
        }
        Sync();
    }

    /// <summary>
    /// 4.1.6：编组行那颗「+」。建组、命名、归位三件事一次做完 —— 不再"建完还要点完成"。
    /// 新组建出来就已经把当前这批条目放进去了，所以哪怕你马上关面板，组和归属也都留着。
    /// </summary>
    void AddGroup()
    {
        if (_renamingGid != null) { CommitGroupName(_renamingGid, _renBox?.Text); if (_renamingGid != null) return; }
        int i = 1;
        while (Store.Data.groups.Values.Any(g => g.name == "分组 " + i)) i++;
        string gid = "g" + Guid.NewGuid().ToString("N").Substring(0, 10);
        Store.Data.groups[gid] = new NoteGroup
        {
            name = "分组 " + i,
            order = Store.Data.groups.Values.Select(g => g.order).DefaultIfEmpty(0).Max() + 10,
        };
        _renamingGid = gid;      // 就地改名：名字已经是全选的，直接敲字就替换
        AssignGroup(gid);        // 内部会 Persist + Rebuild + Sync（Sync 里会把改名框摆出来）
        ScrollToRightEnd();
    }

    void StartChange()
    {
        _priming=true;
        _ids=Identity();
        _uids=_target?.SelectedNotes.Select(x=>x.uid).ToArray() ?? Array.Empty<int>();
        _renamingGid=null;_renBox=null;
        _textTimer?.Stop();
        _scope=IsMemo?"memo":_app.ActiveDay;
        _header.Text=IsMemo?"随手记管理":"计划管理";
        Title="清笺 SheerNote · "+_header.Text;
        _contentLabel.Text=IsMemo?"随手记内容":"计划内容";
        Sync();_priming=false;
    }

    /// <summary>收起面板。没有任何"取消"要回滚 —— 改动早就落地了。</summary>
    void CloseNow(){ FlushText(); _renamingGid=null;_renBox=null;
        // 4.2.2：收起也走同一支 PopOut（130ms，纯淡出＋缩 0.98），不再"啪一下没了"
        if(!IsVisible){Hide();return;}
        if(_closing){return;}
        _closing=true;
        UI.RiseOut(Body,()=>{_closing=false;Hide();});
    }
    bool _closing;

    void PickCustom()
    {
        if (Targets().Count == 0) return;
        string init = _color ?? NoteList.Tints[0];
        System.Windows.Forms.ColorDialog dlg;
        try
        {
            dlg = new System.Windows.Forms.ColorDialog
            {
                FullOpen = true,
                AnyColor = true,
                Color = System.Drawing.ColorTranslator.FromHtml(init),
            };
        }
        catch { return; }
        try
        {
            if (dlg.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
            string hex = "#" + dlg.Color.R.ToString("x2") + dlg.Color.G.ToString("x2") + dlg.Color.B.ToString("x2");
            ApplyColor(hex);
        }
        finally { dlg.Dispose(); }
    }


    public void ResetPosition()
    {
        var wa = SystemParameters.WorkArea;
        Left = wa.Left + wa.Width * 0.6;
        Top = wa.Top + wa.Height * 0.2;
        PersistBounds();
    }
}
