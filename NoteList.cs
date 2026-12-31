using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace SheerNote;

/// <summary>计划 / 随手记 列表。勾选、双击编辑、标重要、删除都在这里。</summary>
public sealed class NoteList : ScrollViewer
{
    readonly StackPanel _panel = new();
    readonly Grid _root = new();
    readonly Canvas _ghostLayer = new() { IsHitTestVisible = false };
    // 3.3.25：右侧那条滚动指示条（和"昨日未完成"面板里那条同一套：宽 3、圆角、按比例走）
    readonly Canvas _barLayer = new() { IsHitTestVisible = false };
    readonly Border _bar = new() { Width = 3, CornerRadius = new CornerRadius(1.5) };
    // 3.3.25：平滑滚轮（原生 ScrollViewer 是"一格一跳"，这里是 130ms 缓动）
    DispatcherTimer _scrollTimer;
    // 3.3.26：滚完停一下，指示条自己淡回很浅的状态（常显一根实线看着"很怪"，但它得随时在）
    DispatcherTimer _barIdle;
    double _smoothFrom, _smoothTo;
    DateTime _smoothStart;
    Palette _pal;
    readonly string _emptyText;
    readonly int _maxLen;
    readonly Action _persist;
    Action _onChanged;
    List<Note> _items = new();

    /// <summary>3.4：编组元信息从这里读（宿主在构造后注入 Store.Data）。</summary>
    public StoreData Data { get; set; }
    internal int PreviewLines = 3;
    internal void Reveal(int uid,bool takeFocus=true)
    {
        Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(() =>
        {
            var row = _panel.Children.OfType<Row>().FirstOrDefault(r=>r.Note.uid==uid);
            if(row==null)return;
            if(takeFocus){_sel.Clear();SelAdd(row.Note);SyncSelectionVisual();NotifySel();}
            _scrollTimer?.Stop();UpdateLayout();
            var y=row.TranslatePoint(new Point(),_panel).Y;
            ScrollToVerticalOffset(Math.Max(0,y-6));
            if(takeFocus)row.Focus();
        }));
    }
    internal void Manage(Note n)
    {
        if (!Sel(n)){ _sel.Clear();SelAdd(n);_anchorUid=n.uid;SyncSelectionVisual();NotifySel(); }
        MarkRequested?.Invoke(this);
    }
    /// <summary>3.4：可标在一条计划上的六个颜色。深/浅色下都够亮，压在玻璃上也读得出来。</summary>
    internal static readonly string[] Tints =
        { "#e0574f", "#e9a13b", "#e3c948", "#57b36a", "#4e8fe0", "#9b6bd8" };
    internal static readonly string[] TintNames =
        { "红", "橙", "黄", "绿", "蓝", "紫" };

    /// <summary>3.4：当前被选中的条目（框选、Shift 点选、右键单选都往这里放）。</summary>
    readonly HashSet<int> _sel = new();   // 存 Note.uid（不是对象引用），宿主换克隆也不会丢选中
    bool Sel(Note n) => n != null && _sel.Contains(n.uid);
    internal void SelAdd(Note n) { if (n != null) _sel.Add(n.uid); }

    /// <summary>3.5.1：Shift 连选的"原点"—— 上一次 Ctrl 点 / 右键 / Shift 点落在哪一条。
    /// 存 uid 而不是行对象：列表重建、拖动换位之后行会重新生成，uid 不会变。</summary>
    int? _anchorUid;
    Grid _host;                  // RowSnapHost 建出来的外壳（只装列表本身）
    double _slot = double.NaN;   // 3.4.2：父容器最近一次测量给的真实可用高度（每次布局刷新，不再缓存"预算"）

    // ---------- 3.5.0：编组 ----------
    // 组的元信息在 StoreData.groups（键 = Note.gid），成员靠 Note.gid 指过来，
    // 顺序就是列表里的顺序：同一个组的成员永远连成一块。
    string _renameGid;           // 刚建好的组：Rebuild 之后自动进入改名
    string _blockGid;            // 正在拖动的那一块（拖组头 = 整块换位置）
    Point _blockFrom;
    bool _blockArmed, _blockDragging;
    int _blockTo = -1;
    Border _blockLine;           // 拖组头时那条"会插到这里"的细线

    /// <summary>3.4.7：选中集合变了（数量/成员）—— 宿主据此刷新"重点标记"小窗的计数与高亮。</summary>
    internal event Action SelectionChanged;
    /// <summary>3.4.7：右键一条 = 请求打开"重点标记"小窗（窗口归宿主管，列表不造窗口）。</summary>
    internal event Action<NoteList> MarkRequested;
    // 3.8.0：框选（marquee）的字段全部删掉了 —— 见文件末尾说明。

    public NoteList(Palette pal, string emptyText, int maxLen, Action persist)
    {
        _pal = pal;
        _emptyText = emptyText;
        _maxLen = maxLen;
        _persist = persist;

        VerticalScrollBarVisibility = ScrollBarVisibility.Hidden;
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        Focusable = true;FocusVisualStyle=null;
        // 整个列表区域都接鼠标：行与行之间的 1~2px 缝、行右侧的空白、文字上下留白
        // 原先会"穿透"到窗口玻璃上，点下去没有任何反应（单击改字时就表现为点了没动静）。
        Background = Brushes.Transparent;

        // 列表 + 一层不接鼠标的浮层：拖动时那张"抬起来的卡片"画在浮层上，
        // 不会被行本身裁掉，也不会滚出列表范围后消失。
        _root.Children.Add(_panel);
        _root.Children.Add(_ghostLayer);
        // 3.3.26：指示条不再画在内容层里 —— 它挪到模板层（视口坐标系），
        // 既不跟着内容滚，也不会被内容层的裁剪切掉，不必再做位移补偿。
        _bar.Visibility = Visibility.Collapsed;
        // 3.3.27：默认完全不可见 —— 只有真的在滚的时候才浮现，停手 0.9s 再淡回去
        _bar.Opacity = 0;
        _barLayer.Children.Add(_bar);
        Content = _root;
        _panel.Margin = new Thickness(0);

        ApplyBarBrush();
        _barIdle = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
        _barIdle.Tick += (_, _) =>
        {
            _barIdle.Stop();
            _bar.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(280)) { EasingFunction = UI.Ease });
        };
        ScrollChanged += (_, e) =>
        {
            UpdateBar();
            if (Math.Abs(e.VerticalChange) > 0.01) BumpBar();
        };
        SizeChanged += (_, _) => { SnapOffset(); UpdateBar(); };

        PreviewMouseLeftButtonDown += (_, e) => ArmRow(e);
        MouseMove += (_, e) =>
        {
            if (!_dragArmed) return;
            if (e.LeftButton != MouseButtonState.Pressed) { AbortPress(); return; }
            // 3.6.4：这一组手势只有两个结果，判定依据是"你多快开始动"：
            //   按下后 350ms 内开始移动 = 拉框选区（框住谁选谁）；
            //   按住不动超过 350ms 再移动 = 拎起这一条挪位置（长按拖动，和以前一样）。
            // 上一版阈值是 200ms，手稍微慢一点（按住半秒再拖，太常见了）就会被判成拖动，
            // 于是"想框选却把某一行拎走了" —— 这就是框选一直觉得不对的根子。
            // 另一条同样重要：没到 350ms 之前一个像素都不动这一行，先动的只有选框。
            var lp = e.GetPosition(this);
            double moved = Math.Abs(lp.Y - _pressList.Y) + Math.Abs(lp.X - _pressList.X);
            // 3.7.0：这里原来是 `if (!_dragging && moved > 3)` —— 问题是 _dragging 一旦变 true 就再也进不来了，
            // 于是卡片只在"拎起来那一帧"定位一次，之后完全不跟手、也不判垃圾桶（拖动删除/换位看着全坏）。
            // 现在只有"决定要不要开始拖"这一步需要 !_dragging，真拖起来之后每一帧都要走 DragMove。
            // 3.8.1：回到"没有框选时的那版手感" —— 按下后只要动了 3 DIP 就立刻拎起来，
            // 不再等 350ms。框选已经删了，没有第二种手势来抢，这个等待就只剩拖慢手感。
            if (moved > 3)
            {
                DisarmHint();
                DragMove(e);
            }
        };
        MouseLeftButtonUp += (_, e) =>
        {
            bool wasDrag = _dragging;
            var row = _pressRow;
            var mods = _pressMods;
            EndDrag(true);             // 3.6.0：松手就是松手 —— 左键不再叫出面板（面板改由右键开）
            ClearPress();
            // 没拖起来 = 这一下是单击：选中在松手时才落定（按下时不闪、也不会被框选的 Clear 吃掉）
            if (!wasDrag && row != null) ApplyClickSelection(row, mods);
        };
        LostMouseCapture += (_, _) =>
        {
            if (_dragArmed || _dragging) EndDrag();
            ClearPress();
        };
        // 3.6.0：右键 = 先选中这一条（不在选中里就收成它），再叫出「任务管理」面板。
        // 空白处右键什么都不做（也不清选中）；框选之后按键右键也走这里，选中原样保留。
        PreviewMouseRightButtonDown += (_, e) =>
        {
            var row = FindRow(e.OriginalSource as DependencyObject);
            if (row == null) { e.Handled = true; CloseTintPalette(); return; }
            CloseTintPalette();
            if (!Sel(row.Note))
            {
                _sel.Clear();
                SelAdd(row.Note);
                _anchorUid = row.Note.uid;
                SyncSelectionVisual();
                NotifySel();
            }
            MarkRequested?.Invoke(this);
            e.Handled = true;
        };
    }

    public void ApplyPalette(Palette p)
    {
        _pal = p;
        ApplyBarBrush();
        Rebuild();
    }

    /// <summary>指示条颜色与"昨日未完成"面板里那条一致：墨色、深色 0x55 / 浅色 0x44。</summary>
    void ApplyBarBrush()
    {
        var ink = _pal.Ink;
        _bar.Background = new SolidColorBrush(Color.FromArgb(_pal.Dark ? (byte)0x55 : (byte)0x44, ink.R, ink.G, ink.B));
    }

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        _scp = FindChild<ScrollContentPresenter>(this);
        if (_scp == null) return;
        // 模板根（视口坐标系的那层 Grid）里挂指示条：和滚动内容无关，天然钉在右侧
        if (_scp.Parent is Panel host && !host.Children.Contains(_barLayer))
        {
            if (_barLayer.Parent is Panel old) old.Children.Remove(_barLayer);
            host.Children.Add(_barLayer);
        }
        // 3.4.1：操作条排在 RowSnapHost 的第二行（列表下面），所以这里不再动它 ——
        // 挂进视口层的话，它一定压在最后一行上面，而且超出模板层边界后就点不到了。
        Panel.SetZIndex(_barLayer, 800);
        UpdateBar();
    }

    /// <summary>按滚动比例摆指示条的条高与位置；不能滚就藏起来。</summary>
    void UpdateBar()
    {
        double vh = ViewportHeight, ch = ExtentHeight;
        bool can = ScrollableHeight > 0.5 && vh > 0.5 && ch > vh + 0.5;
        _bar.Visibility = can ? Visibility.Visible : Visibility.Collapsed;
        if (!can) return;
        // 上下各留 3px：条子不贴着视口两端"顶满"，看着像是列表的一部分而不是一根飘着的线
        double avail = Math.Max(6, vh - 6);
        double h = Math.Max(16, avail * avail / ch);
        if (h > avail) h = avail;
        _bar.Height = h;
        double k = VerticalOffset / ScrollableHeight;
        k = Math.Max(0, Math.Min(1, k));
        Canvas.SetTop(_bar, 3 + (avail - h) * k);
        // 3.3.26：条子放到列表视口的右侧留白里（列表本身是负 Margin，外面还有窗口内边距）。
        // 之前贴在视口内侧最后 4px 时正好压在胶囊右缘上，一条灰线"糊"在白卡边上，读着像脏了。
        Canvas.SetLeft(_bar, ViewportWidth + 4);
    }

    /// <summary>3.3.27：指示条平时完全不显示，滚起来才淡入（180ms），停手 0.9s 再淡出（280ms）。</summary>
    void BumpBar()
    {
        if (_bar.Visibility != Visibility.Visible) return;
        _bar.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(180)) { EasingFunction = UI.Ease });
        if (_barIdle == null) return;
        _barIdle.Stop();
        _barIdle.Start();
    }

    /// <summary>滚轮：自己缓动一格（原生 ScrollViewer 是一格一跳，没有过渡）。
    /// 3.3.26：落点吸附到整行 —— 停下来时视口里永远是完整几行，不会卡在两行中间。</summary>
    protected override void OnPreviewMouseWheel(MouseWheelEventArgs e)
    {
        if (_dragging || ScrollableHeight <= 0.5)
        {
            base.OnPreviewMouseWheel(e);
            return;
        }
        e.Handled = true;
        double step = Math.Max(24,Math.Min(68,ViewportHeight*.72));
        if (_scrollTimer == null || !_scrollTimer.IsEnabled) _wheelGoal = VerticalOffset;
        _wheelGoal += Math.Sign(e.Delta) > 0 ? -step : step;
        _wheelGoal = Math.Max(0, Math.Min(ScrollableHeight, _wheelGoal));
        SmoothTo(_wheelGoal);
    }

    double _wheelGoal;

    /// <summary>一行占多高（含上下各 1.5 的缝）。取真实行量，量不到就用 47 兜底。</summary>
    double RowStep()
    {
        foreach (var c in _panel.Children)
        {
            if (c is not Row r) continue;
            if (r.ActualHeight > 1) return r.ActualHeight + r.Margin.Top + r.Margin.Bottom;
        }
        return 47;
    }

    /// <summary>把当前位移吸附到最近的整行（窗口尺寸变化、列表重建后调用）。</summary>
    void SnapOffset()
    {
        if(VerticalOffset>ScrollableHeight) ScrollToVerticalOffset(ScrollableHeight);
    }

    /// <summary>
    /// 3.3.26：把列表塞进一个"只露出整行"的宿主里。
    /// 之前视口高度是布局剩下的零头，最后一行总被切一半（截图里那条半截白胶囊），
    /// 配合右侧细条读起来就像坏了。现在视口高度向下取整到整行倍数，多余空间留白。
    /// </summary>
    public Grid RowSnapHost()
    {
        VerticalAlignment = VerticalAlignment.Stretch;
        var host = new NoteHost { Background = Brushes.Transparent, Owner = this };   // 要能接住鼠标（Grid 默认不参与命中）
        // 3.4.7：底部那条操作胶囊下线（改色挪进独立的"重点标记"小窗），
        // 宿主只剩一行：列表本身。选中时列表不再需要让出 48px。
        host.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        host.Children.Add(this);
        Grid.SetRow(this, 0);
        // 4.1.19：只裁底边、不裁左右。
        // 行的排版宽度本来比视口宽 4~5 DIP（历史布局如此，4.1.18 之前一直是画出来的），
        // 用 ClipToBounds 会连左右一起裁掉，行两端的圆头被切平 —— 就是"计划两边被折叠"。
        // 改成一条"左右各放宽 240、高度正好到宿主底边"的裁剪矩形：底边照旧裁在卡片圆角边上，
        // 左右不再切。抽屉展开时列表底边抬起，行也不会漏到胶囊背后。
        host.ClipToBounds = false;
        host.SizeChanged += (_, __) =>
        {
            double w = host.ActualWidth, h = host.ActualHeight;
            if (w <= 0 || h <= 0) return;
            host.Clip = new RectangleGeometry(new Rect(-240, 0, w + 480, h));
        };
        _host = host;
        return host;
    }

    // ---------- 4.1.19：抽屉展开时把列表底边抬起来（计划整体上移，不再被胶囊压住） ----------
    // 值 = 底部要收掉多少 DIP（0 = 收起，47 = 展开：3 DIP 热区 + 44 DIP 胶囊）。
    // 视口抬高多少，滚动位置就跟着加多少 —— 这样"贴底的最后一行"始终贴在新的底边上，
    // 屏幕上看到的是列表整体往上挪了一段，而不是被裁掉一截。
    internal static readonly DependencyProperty ReserveProperty = DependencyProperty.Register(
        nameof(Reserve), typeof(double), typeof(NoteList),
        new FrameworkPropertyMetadata(0.0, (d, e) => ((NoteList)d).ApplyReserve((double)e.NewValue)));

    internal double Reserve
    {
        get => (double)GetValue(ReserveProperty);
        set => SetValue(ReserveProperty, value);
    }

    double _hostBaseBottom;
    bool _hostBaseTaken;
    double _reserveLast;

    internal double HostBottomMargin => _host?.Margin.Bottom ?? double.NaN;
    internal double HostHeight => _host?.ActualHeight ?? double.NaN;

    // 4.1.19：让列表宿主的底边精确落到卡片下沿。
    // Body 的下沿和卡片下沿之间还差几个像素，窗口每次排完版把"还差多少"报进来，
    // 这里把差额累加到宿主的负底边距上（差值为 0 时什么都不做，所以反复调用不会越溢越多）。
    internal void ExtendHostTo(double delta)
    {
        if (_host == null) return;
        if (!(Math.Abs(delta) > 0.3)) return;
        _hostBaseTaken = true;
        _hostBaseBottom -= delta;                       // 底边距更负 = 宿主往下多溢这么多
        _host.Margin = new Thickness(_host.Margin.Left, _host.Margin.Top, _host.Margin.Right, _hostBaseBottom + Reserve);
        if (ScrollableHeight - VerticalOffset <= 2.5)
        {
            try { ScrollToVerticalOffset(ScrollableHeight); } catch { }
        }
    }

    void ApplyReserve(double r)
    {
        if (_host == null) return;
        if (!_hostBaseTaken)
        {
            _hostBaseBottom = _host.Margin.Bottom;
            _hostBaseTaken = true;
        }
        // 判断"改之前"是不是已经贴底：贴底才跟着往上挪，否则（列表还停在上面几屏）
        // 不该因为抽屉一开就把用户正在看的内容顶出去 —— 那种情况只让底边抬起来，底部的行被抽屉压住即可。
        bool wasAtBottom = ScrollableHeight - VerticalOffset <= 2.5;
        _host.Margin = new Thickness(_host.Margin.Left, _host.Margin.Top, _host.Margin.Right, _hostBaseBottom + r);
        double delta = r - _reserveLast;
        _reserveLast = r;
        if (Math.Abs(delta) < 0.01) return;
        if (delta > 0 && !wasAtBottom) return;      // 张开：没贴底就不挪内容
        try { ScrollToVerticalOffset(VerticalOffset + delta); } catch { }
    }
    // Variable-height cards use the whole available viewport, including partially visible rows.
    // 4.1.15：底部那条「＋」带改成永久留出来以后，列表的可视高度从打开到收起都不再变化，
    // 4.1.14 那套"展开时按整行让位"（ReserveBottom / Refit / Quantize）就没有存在意义了，整块删掉。
    internal void FitTo(double avail)
    {
        if (!double.IsNaN(Height)) ClearValue(HeightProperty);
    }

    // 4.1.19：底部渐隐（OpacityMask 的过渡带）整套删掉 —— 用户要求"热区与计划之间不要过渡"。
    // 4.1.16/4.1.17 的渐隐是为了柔化"带子把行切一刀"，现在视口直接铺到卡片下沿、抽屉展开时整段抬高，
    // 底部没有孤零零的刀口了，这层遮罩（还会让 WPF 多画一张中间面）就没有存在意义。


    void SmoothTo(double to)
    {
        to = Math.Max(0, Math.Min(ScrollableHeight, to));
        if (Math.Abs(to - VerticalOffset) < 0.5) return;
        if (_scrollTimer == null)
        {
            _scrollTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(15) };
            _scrollTimer.Tick += (_, _) => SmoothTick();
        }
        _smoothFrom = VerticalOffset;
        _smoothTo = to;
        // 一格 130ms；一次跨好几格就按格数稍微拉长，别让"嗖"一下太快看不清
        double rows = Math.Abs(to - VerticalOffset) / Math.Max(1, RowStep());
        _smoothDur = Math.Min(280, 130 + 35 * Math.Max(0, rows - 1));
        _smoothStart = DateTime.UtcNow;
        _scrollTimer.Start();
    }

    double _smoothDur = 130;

    void SmoothTick()
    {
        double t = (DateTime.UtcNow - _smoothStart).TotalMilliseconds / Math.Max(60, _smoothDur);
        if (t >= 1)
        {
            ScrollToVerticalOffset(_smoothTo);
            _scrollTimer.Stop();
            return;
        }
        double k = 1 - Math.Pow(1 - t, 3);
        ScrollToVerticalOffset(_smoothFrom + (_smoothTo - _smoothFrom) * k);
    }

    public void SetItems(List<Note> items)
    {
        _editingRow?.CommitEdit();
        _scrollTimer?.Stop();
        _items = items ?? new List<Note>();
        Rebuild();
    }

    public void Rebuild()
    {
        if (_dragging || _dragRow != null) AbortDragHard();
        // 列表要重建了：正在改的那条先落地，否则输入的半截字会跟着旧行一起被丢掉
        if (_editingRow != null) { var r = _editingRow; _editingRow = null; r.CommitEdit(); }
        double keep = VerticalOffset;
        _panel.Children.Clear();

        var ordered = _items.Select((n, i) => (n, i))
                            // 已完成的沉到末尾
                            .OrderBy(t => t.n.done ? 1 : 0)
                            .ThenBy(t => t.i)
                            .Select(t => t.n).ToList();
        _items.Clear();
        _items.AddRange(ordered);

        // 选中集合里可能有已经被删掉的条目
        var live = new HashSet<int>(); foreach (var n in _items) live.Add(n.uid);
        _sel.RemoveWhere(id => !live.Contains(id));

        // 3.5.0：按"块"重排 —— 一个组的成员永远连成一块，块的先后 = 块里最靠前那条的位置。
        // 未分组的每一条自己就是一块，所以"已完成的沉到末尾"这条老规矩一行都没变；
        // 整组都完成时，整块才沉下去（不会出现半个组留在上头、半个组掉到下面）。
        var blocks = BuildBlocks();
        _items.Clear();
        foreach (var b in blocks) _items.AddRange(b.Items);
        Data?.ListSorted?.Invoke(_items);

        if (_items.Count == 0)
        {
            _panel.Children.Add(new TextBlock
            {
                Text = _emptyText,
                FontFamily = UI.UiFont,
                FontSize = 13,
                // 3.3.21：空态提示原先 Muted（#b9cde8），用户要求跟其它字一样的白
                Foreground = new SolidColorBrush(_pal.Ink),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 16, 0, 16),
            });
        }
        else
        {
            // 4.1.12：一段 = 一个组块，或一串连续的未分组块。
            // 4.1.13：段间距从"上 11 / 下 1"改成"上下各 4" —— 原来只在上方加，组名被顶得贴着下面那组，
            // 看着像"标题压在第一张卡上"；现在上下一样，标题落在两组正中间，整段也更紧一点
            // （卡下沿到下一张卡上沿：56 → 约 45 DIP）。
            bool anyGroup = blocks.Any(x => x.Gid != null);
            bool firstSection = true;
            for (int bi = 0; bi < blocks.Count; bi++)
            {
                var b = blocks[bi];
                if (b.Gid != null)
                {
                    var gh = new GroupRow(this, b.Gid, b.Name, b.Items.Count,
                        b.Items.Count(x => x.done), b.Folded);
                    if (!firstSection) gh.Margin = new Thickness(0, 4, 0, 4);
                    _panel.Children.Add(gh);
                    firstSection = false;
                    if (b.Folded) continue;   // 收起：只留组头，成员不进树（列表也因此少占几行）
                    foreach (var n in b.Items) _panel.Children.Add(new Row(this, n, _pal, _maxLen) { InGroup = true });
                }
                else
                {
                    // 把这一串连续的未分组块（每条自己一块）并成一段
                    var run = new List<Note>();
                    int j = bi;
                    while (j < blocks.Count && blocks[j].Gid == null) { run.AddRange(blocks[j].Items); j++; }
                    bi = j - 1;

                    // 列表里一个组都没有时（日常"全都未分组"）不补标签，一行都不多
                    if (anyGroup)
                    {
                        var lb = new SectionLabel(_pal, "未分组", run.Count(x => x.done), run.Count);
                        if (!firstSection) lb.Margin = new Thickness(0, 4, 0, 4);
                        _panel.Children.Add(lb);
                        firstSection = false;
                    }
                    foreach (var n in run) _panel.Children.Add(new Row(this, n, _pal, _maxLen) { InGroup = false });
                }
            }
        }
        Dispatcher.BeginInvoke(new Action(() =>
        {
            ScrollToVerticalOffset(keep);
            SnapOffset();
            // 条目数变了：按父容器上一轮测量给的真实高度重算"露几整行"
            // （记着 _slot，删掉几条时列表也能重新长回来，不用等窗口尺寸变化）
            FitTo(double.IsNaN(_slot) ? (_host != null ? _host.ActualHeight : 0) : _slot);
            SyncSelectionVisual();
            NotifySel();
            // 刚建出来的组：直接把改名框带出来，名字是选中的，敲字就替换
            if (_renameGid != null)
            {
                var g = _renameGid; _renameGid = null;
                foreach (var c in _panel.Children)
                    if (c is GroupRow gr && gr.Gid == g) { gr.BeginRename(); break; }
            }
        }), System.Windows.Threading.DispatcherPriority.Loaded);
        Dispatcher.BeginInvoke(new Action(UpdateBar), System.Windows.Threading.DispatcherPriority.Loaded);
    }

    /// <summary>条目变化后回调宿主刷新（计数圆环、日历小圆点等）。</summary>
    public Action OnChanged
    {
        set => _onChanged = value;
    }

    internal void Mutate()
    {
        _persist();
        if (_onChanged != null) _onChanged();
        Rebuild();
    }

    internal List<Note> Items => _items;

    /// <summary>3.7.0：整行取整用的外壳（列表下沿到它下沿之间会剩一条空白，宿主用它把这段交回框选）。</summary>
    internal Grid Host => _host;

    /// <summary>当前正在改字的那一行（同一时间只有一行）。</summary>
    internal Row _editingRow;

    /// <summary>
    /// 单击改字之后，点在"不能获得键盘焦点"的地方（日历、留白）不会自动触发提交，
    /// 所以由窗口在 PreviewMouseDown 里问一句：这一下点在编辑器外面吗？是就先落地。
    /// </summary>
    public void CommitEditingOutside(DependencyObject src)
    {
        var row = _editingRow;
        if (row == null) return;
        for (var d = src; d != null;)
        {
            if (d == row) return;   // 还在这条计划的编辑器里，别打断
            d = d is Visual or System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
        }
        // 不能在这一下鼠标的隧道阶段就把编辑器收起来：
        // 收起 TextBox 会让正在派发的这次点击丢掉后续路由（列表收不到按下/抬起），
        // 表现为"点别的计划没反应、要先点一下空白处"。所以等这一次点击走完再落地。
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (row.IsEditing) row.CommitEdit();
        }), System.Windows.Threading.DispatcherPriority.Input);
    }

// ---------- 3.4 多选 / 重点标记 ----------

    // 3.4.7：底部那条操作胶囊下线。改色不再挂在"选中后弹一条盖住列表的条子"上，
    // 而是右键一条（或多选几条）→ 由宿主弹一块独立的"重点标记"小玻璃窗。
    // 列表这边只负责三件事：维护选中集合、把选中态画到行上、把变化广播出去。

    internal bool HasSel => _sel.Count > 0;
    /// <summary>3.6.3：一条计划都没有的时候，"添加计划"输入行得常显 —— 否则空列表上没有任何可见入口。</summary>
    internal bool IsEmpty => _items.Count == 0;
    internal List<Note> SelectedNotes => _items.Where(n => Sel(n)).ToList();

    /// <summary>所选条目统一的颜色（没选中、或几个颜色不一致 → null）。小窗据此高亮那一颗色点。</summary>
    internal string SelColor
    {
        get
        {
            string c = null;
            bool first = true;
            foreach (var n in _items)
            {
                if (!Sel(n)) continue;
                if (first) { c = n.color; first = false; }
                else if (c != n.color) return null;
            }
            return first ? null : c;
        }
    }

    /// <summary>3.6.0：单条时给面板回填名字；多条 / 没选中返回 null。</summary>
    internal string SingleText
    {
        get
        {
            if (_sel.Count != 1) return null;
            foreach (var n in _items) if (Sel(n)) return n.text;
            return null;
        }
    }

    /// <summary>3.6.0：所选条目是不是同一个编组（都是"默认组"也算统一）。</summary>
    internal bool SelGidUniform
    {
        get
        {
            string g = null;
            bool first = true;
            foreach (var n in _items)
            {
                if (!Sel(n)) continue;
                if (first) { g = n.gid; first = false; }
                else if (g != n.gid) return false;
            }
            return !first;
        }
    }

    /// <summary>统一的 gid（默认组 = null）。面板据此高亮那一颗组片。</summary>
    internal string SelGid
    {
        get
        {
            if (!SelGidUniform) return null;
            foreach (var n in _items) if (Sel(n)) return n.gid;
            return null;
        }
    }

    /// <summary>3.6.0：把所选条目放进某个编组（null = 移出编组，即"默认组"）。
    /// 组内成员要连成一块，所以顺带把这几条挪到该组最后一个成员的后面。</summary>
    internal void AssignGroup(string gid)
    {
        var moving = _items.Where(n => Sel(n)).ToList();
        if (moving.Count == 0) return;
        gid = string.IsNullOrEmpty(gid) ? null : gid;

        int insert = -1;
        if (gid != null)
        {
            int last = _items.FindLastIndex(n => n.gid == gid && !Sel(n));
            if (last >= 0)
            {
                insert = 0;
                for (int i = 0; i <= last; i++) if (!Sel(_items[i])) insert++;
            }
            else if (!Data.groups.ContainsKey(gid)) gid = null;   // 组已经被解散了
        }

        foreach (var n in moving) n.gid = gid;

        if (insert >= 0)
        {
            var keep = _items.Where(n => !Sel(n)).ToList();
            keep.InsertRange(Math.Min(insert, keep.Count), moving);
            _items.Clear(); _items.AddRange(keep);
        }
        Mutate();
    }

    internal void ClearSel()
    {
        _anchorUid = null;                 // 3.5.1：整片散掉时原点也一起清，下次 Shift 点从它自己起算
        if (_sel.Count == 0) return;
        _sel.Clear();
        SyncSelectionVisual();
        NotifySel();
    }

    /// <summary>把选中态画到行上（重建之后也要补一次）。</summary>
    internal void SyncSelectionVisual()
    {
        foreach (var c in _panel.Children)
            if (c is Row r) r.SetSelected(Sel(r.Note));
    }

    /// <summary>选中集合有变化：宿主（任务管理面板）据此刷新计数与高亮。</summary>
    void NotifySel() => SelectionChanged?.Invoke();

    // ---------- 4.1.0：键盘可达（↑↓ 移动、Ctrl+A 全选、Space 完成、Delete 删除） ----------
    // 全部走"已经有鼠标入口"的同一条路（选中集合 / Mutate / Data.Remove），不另开一套状态，
    // 所以撤销、沉底排序、编组归属这些行为自动跟鼠标一致。

    internal bool HasSelection => _sel.Count > 0;

    /// <summary>选中集合里"当前这一条"在可见行里的序号；多选时以原点为准，没有就取第一条选中的。</summary>
    int SelIndex()
    {
        var rows = VisibleRows();
        if (_sel.Count == 0 || rows.Count == 0) return -1;
        if (_anchorUid.HasValue)
        {
            int a = rows.FindIndex(r => r.Note.uid == _anchorUid.Value);
            if (a >= 0) return a;
        }
        return rows.FindIndex(r => Sel(r.Note));
    }

    /// <summary>↑ / ↓：把选中挪到上一条/下一条可见行（没有选中就落到第一条），焦点跟着走。
    /// 和资源管理器一致：方向键是"单选"，多选会被收成一条。</summary>
    internal bool MoveSelectionBy(int delta)
    {
        var rows = VisibleRows();
        if (rows.Count == 0) return false;
        int i = SelIndex();
        int to = i < 0 ? (delta > 0 ? 0 : rows.Count - 1) : Math.Clamp(i + delta, 0, rows.Count - 1);
        var row = rows[to];
        if (i != to || _sel.Count != 1)
        {
            _sel.Clear();
            SelAdd(row.Note);
            _anchorUid = row.Note.uid;
            SyncSelectionVisual();
            NotifySel();
        }
        row.BringIntoView();
        row.Focus();
        return true;
    }

    /// <summary>Ctrl+A：选中当前日所有可见条目（收起的组不算）。</summary>
    internal void SelectAll()
    {
        var rows = VisibleRows();
        if (rows.Count == 0) return;
        _sel.Clear();
        foreach (var r in rows) SelAdd(r.Note);
        if (!_anchorUid.HasValue || !_sel.Contains(_anchorUid.Value)) _anchorUid = rows[0].Note.uid;
        SyncSelectionVisual();
        NotifySel();
    }

    /// <summary>Delete：选中的条目全部移入回收站（和行内 × 同一路径，Ctrl+Z 可撤销）。</summary>
    internal int DeleteSelected()
    {
        var list = SelectedNotes;
        if (list.Count == 0) return 0;
        _sel.Clear();
        foreach (var n in list) Data?.Remove(Items, n);
        SyncSelectionVisual();
        NotifySel();
        Mutate();
        return list.Count;
    }

    /// <summary>Space：切换选中条目的完成状态（以第一条为准，全部拉到同一个状态）。</summary>
    internal void ToggleDoneSelected()
    {
        var list = SelectedNotes;
        if (list.Count == 0) return;
        bool to = !list[0].done;
        foreach (var n in list) n.done = to;
        Mutate();
    }

    // ---------- 3.6.0：悬停色点 + 浮动色板 ----------
    // 一条计划悬停 200ms，右侧浮出一个迷你色点（和左侧勾选圈同直径）；
    // 点它直接展开一块浮动色板：六色 + 无颜色 + 自定义（系统取色器）。
    // 面板由列表自己造：它长得像"从这一行上弹出来的"，跟着行定位最省事。

    Popup _tintPop;
    Row _tintFor;

    internal bool TintPaletteOpenFor(Row r) => _tintPop != null && _tintPop.IsOpen && ReferenceEquals(_tintFor, r);

    internal void CloseTintPalette()
    {
        var pop = _tintPop;
        // 先同步把登记状态清掉：Closed 是异步回调，如果这里不清，
        // 紧接着的新一次 Open 会先被写进去，又被上一个弹层的 Closed 回调抹掉（见 OpenTintPalette 里的判等）。
        _tintPop = null;
        _tintFor = null;
        if (pop != null && pop.IsOpen) pop.IsOpen = false;
    }

    /// <summary>4.1.1：色板开着就收掉（给 Esc 用），收掉了返回 true。</summary>
    internal bool CloseTintIfOpen()
    {
        if (_tintPop == null || !_tintPop.IsOpen) return false;
        CloseTintPalette();
        return true;
    }

    /// <summary>4.1.1：键盘开色板 —— 选中哪条就开哪条，焦点落到第一颗色球上（Tab / ←→ 都能走）。</summary>
    internal bool OpenTintForSelection()
    {
        if (!HasSelection) return false;
        foreach (var c in _panel.Children)
            if (c is Row r && Sel(r.Note))
            {
                OpenTintPalette(r);
                FocusFirstTint();
                return true;
            }
        return false;
    }

    void FocusFirstTint()
    {
        if (_tintPop?.Child is DependencyObject root)
        {
            var tap = FindFirstTap(root);
            if (tap != null)
                Dispatcher.BeginInvoke(new Action(() => tap.Focus()),
                    System.Windows.Threading.DispatcherPriority.Input);
        }
    }

    static Tap FindFirstTap(DependencyObject d)
    {
        if (d is Tap t) return t;
        int n = VisualTreeHelper.GetChildrenCount(d);
        for (int i = 0; i < n; i++)
        {
            var hit = FindFirstTap(VisualTreeHelper.GetChild(d, i));
            if (hit != null) return hit;
        }
        return null;
    }

    internal void OpenTintPalette(Row row)
    {
        if (row == null) return;
        if (TintPaletteOpenFor(row)) { CloseTintPalette(); return; }
        CloseTintPalette();

        _tintFor = row;
        var face = BuildTintPalette(row);
        var pop = new Popup
        {
            AllowsTransparency = true,
            StaysOpen = false,
            // 4.2.0：Popup 自带的 Fade 只做透明度、而且时长不受控；关掉它，
            // 改成和昨日面板、重点标记窗同一套"放大 + 落位 + 回弹"（UI.PopIn）。
            PopupAnimation = PopupAnimation.None,
            Placement = PlacementMode.Bottom,
            PlacementTarget = row.SwatchAnchor,
            // 3.6.0：整块从色点下方往左展开，右边缘和这一行的右边缘对齐，
            // 这样不管窗口贴在屏幕哪一侧都不会横着顶出屏幕。
            VerticalOffset = 4,
            HorizontalOffset = SwatchW - PaletteW,
            Child = face,
        };
        pop.Closed += (_, _) =>
        {
            // 先收这一行的色点（不论这次 Closed 是"当前板"还是上一块板迟到的回调）
            row.ShowSwatch(false);      // 色板收掉，悬停色点也一起淡回去
            // 只有"现在登记的还是这块板"时才清状态 —— 否则会把刚开起来的新板一脚踢掉，
            // 出现"板还开着，但程序认为没有板了"：再点色点不会关、而是一层层往上叠。
            if (ReferenceEquals(_tintPop, pop))
            {
                _tintPop = null;
                _tintFor = null;
            }
        };
        _tintPop = pop;
        row.ShowSwatch(true);
        pop.IsOpen = true;
        // 4.2.0：从色点正下方弹出来（缩放 0.94 + 上落 4px，180ms 回弹）
        UI.PopIn(face, .96, -2, UI.Dur.Pop);   // 4.2.2：色板并入同一支（0.96 + 上方 2px / 190ms）
    }

    /// <summary>
    /// 色板本体：一行八颗 —— 六色、「自定义」彩色圆、「无颜色」空心圆（排最后）。
    /// 当前色用一圈同色光晕表示，和计划管理面板里那排是同一套长相。
    /// </summary>
    FrameworkElement BuildTintPalette(Row row)
    {
        string cur = row.Note.color;

        var dots = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        for (int i = 0; i < Tints.Length; i++)
        {
            string hex = Tints[i];
            bool on = string.Equals(cur, hex, StringComparison.OrdinalIgnoreCase);
            var color = Palette.C(hex);

            var face = new Grid { Width = CellW, Height = CellW };
            var glow = new Border
            {
                Width = CellW - 2, Height = CellW - 2,
                CornerRadius = new CornerRadius((CellW - 2) / 2),
                Background = new RadialGradientBrush
                {
                    GradientStops = new GradientStopCollection
                    {
                        new GradientStop(Color.FromArgb(0x8C, color.R, color.G, color.B), 0.0),
                        new GradientStop(Color.FromArgb(0x3A, color.R, color.G, color.B), 0.55),
                        new GradientStop(Color.FromArgb(0x00, color.R, color.G, color.B), 1.0),
                    },
                },
                Opacity = on ? 1 : 0,
                IsHitTestVisible = false,
            };
            face.Children.Add(glow);
            // 4.1.1：当前色不再只靠"同色光晕"这一条颜色线索（ui-ux-pro-max "Color Only" 是硬规则）：
            // 外面加一圈墨色细环、中间压一颗小勾，光晕留给"看起来亮"。
            face.Children.Add(new Border
            {
                Width = CellW - 4, Height = CellW - 4,
                CornerRadius = new CornerRadius((CellW - 4) / 2),
                BorderThickness = new Thickness(1.2),
                BorderBrush = new SolidColorBrush(Color.FromArgb(_pal.Dark ? (byte)0xC8 : (byte)0x9A,
                    _pal.Ink.R, _pal.Ink.G, _pal.Ink.B)),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Opacity = on ? 1 : 0,
                IsHitTestVisible = false,
            });
            var inner = new Border
            {
                Width = 19, Height = 19,
                CornerRadius = new CornerRadius(9.5),
                Background = new SolidColorBrush(color),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false,
            };
            face.Children.Add(inner);
            if (on)
            {
                // 勾用白色：六色都偏饱和，白勾在哪个色上都读得清；深黄/绿最差也有 3:1
                var mark = UI.Icon("M4 12l5 5 11-11", 11, Brushes.White, 2.2);
                mark.HorizontalAlignment = HorizontalAlignment.Center;
                mark.VerticalAlignment = VerticalAlignment.Center;
                mark.IsHitTestVisible = false;
                face.Children.Add(mark);
            }

            var tap = new Tap(Colors.Transparent, CellW / 2)
            {
                Width = CellW, Height = CellW,
                Margin = new Thickness(i == 0 ? 0 : 4, 0, 0, 0),
                Child = face,
                ToolTip = TintNames[i] + "色",
            };
            tap.Clicked += () => ApplyColorTo(row, hex);
            dots.Children.Add(tap);
        }

        // 自定义：一圈六色
        var custom = new Grid { Width = CellW, Height = CellW };
        custom.Children.Add(RainbowDot(19));
        var customTap = new Tap(Colors.Transparent, CellW / 2)
        {
            Width = CellW, Height = CellW,
            Margin = new Thickness(4, 0, 0, 0),
            Child = custom,
            ToolTip = "自定义颜色",
        };
        customTap.Clicked += () => PickCustomColor(row);
        dots.Children.Add(customTap);

        // 无颜色：空心圈，最后一个
        bool noneOn = string.IsNullOrEmpty(cur);
        var none = new Grid { Width = CellW, Height = CellW };
        if (noneOn)
        {
            // 4.1.1：没设颜色时"无颜色"这颗也要有选中标记，否则色板里看不出当前是哪个
            none.Children.Add(new Border
            {
                Width = CellW - 2, Height = CellW - 2,
                CornerRadius = new CornerRadius((CellW - 2) / 2),
                Background = new SolidColorBrush(Color.FromArgb(_pal.Dark ? (byte)0x22 : (byte)0x14,
                    _pal.Ink.R, _pal.Ink.G, _pal.Ink.B)),
                IsHitTestVisible = false,
            });
        }
        none.Children.Add(new Border
        {
            Width = 19, Height = 19,
            CornerRadius = new CornerRadius(9.5),
            BorderThickness = new Thickness(noneOn ? 2.1 : 1.7),
            BorderBrush = new SolidColorBrush(Color.FromArgb(
                _pal.Dark ? (byte)(noneOn ? 0xE8 : 0xB4) : (byte)(noneOn ? 0xB8 : 0x84),
                _pal.Ink.R, _pal.Ink.G, _pal.Ink.B)),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false,
        });
        var noneTap = new Tap(Colors.Transparent, CellW / 2)
        {
            Width = CellW, Height = CellW,
            Margin = new Thickness(4, 0, 0, 0),
            Child = none,
            ToolTip = "无颜色",
        };
        noneTap.Clicked += () => ApplyColorTo(row, null);
        dots.Children.Add(noneTap);

        return new Border
        {
            Width = PaletteW,
            CornerRadius = new CornerRadius(17),
            Padding = new Thickness(8, 8, 8, 8),
            Background = new SolidColorBrush(_pal.Dark
                ? Color.FromArgb(0xF4, 0x0C, 0x10, 0x1E)
                : Color.FromArgb(0xF7, 0xF8, 0xFC, 0xFF)),
            BorderThickness = new Thickness(1),
            BorderBrush = UI.Edge(_pal.Dark, _pal.Dark ? 0.9 : 1.0),
            Effect = new DropShadowEffect
            {
                BlurRadius = 20,
                ShadowDepth = 3,
                Direction = 270,
                Color = Colors.Black,
                Opacity = _pal.Dark ? 0.5 : 0.22,
            },
            Child = dots,
        };
    }

    /// <summary>浮动色板的宽度、色点占位（开弹层时要按这两个数把右边缘对齐）。</summary>
    const double CellW = 26;
    const double PaletteW = 8 * CellW + 7 * 4 + 16;   // 八颗一行 + 左右内边距
    const double SwatchW = 22;

    /// <summary>六色绕一圈的过渡渐变（「自定义」那颗）——和计划管理面板里那颗同源。</summary>
    static FrameworkElement RainbowDot(double d) => MarkWindow.RainbowDot(d);

    /// <summary>点色板里的颜色：这一条在多选里就整片改，否则只改这一条。</summary>
    void ApplyColorTo(Row row, string hex)
    {
        if (row == null) return;
        var targets = (Sel(row.Note) && _sel.Count > 1)
            ? _items.Where(n => Sel(n)).ToList()
            : new List<Note> { row.Note };
        CloseTintPalette();     // 改色会整表重建，先收掉（不然弹层还挂在一张已经拆掉的脸上）
        bool all = targets.All(n => n.color == hex);
        foreach (var n in targets) n.color = (hex == null || all) ? null : hex;
        Mutate();
    }

    /// <summary>「自定义」：系统取色器（和设置面板里那支取色器一致的系统对话框）。</summary>
    void PickCustomColor(Row row)
    {
        string init = row?.Note.color ?? Tints[0];
        CloseTintPalette();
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
            var targets = (Sel(row.Note) && _sel.Count > 1)
                ? _items.Where(n => Sel(n)).ToList()
                : new List<Note> { row.Note };
            foreach (var n in targets) n.color = hex;
            Mutate();
        }
        finally { dlg.Dispose(); }
    }

    // 3.8.0：鼠标框选（marquee）整套删掉了 —— 列表里不再有拖框选一段的手势，空白处按下只负责取消选中。

// ---------- 拖动排序（实体卡片） ----------
    // 按住一条计划往上/下拖：这一行本身被"拎"到浮层上，变成一张奶白卡面的卡片
    // （投影 + 微放大 + 微倾斜），列表里原地留一个坑；卡片里的文字是活的，不是截图。
    // 邻居让位是滑过去的，松手卡片落回坑里。数据只在落定后写盘。

    Row _dragRow;
    Note _dragNote;
    Point _dragStart;
    Point _grabOffset;
    bool _dragArmed, _dragging;
    Border _hole;        // 列表里占位的"坑"
    double _dragH;       // 拿起来那一刻的行高（行搬到浮层后量不到）
    ScrollContentPresenter _scp;
    DispatcherTimer _settleGuard;
    Row _settling;                     // 正在飞回坑里的那张卡
    Border _settleHole;                // 它要落回的那个坑
    double _lastSwapY = double.NaN;    // 上次换位时的卡片中线（做回滞，防临界弹动）

    // 4.1.9：拖到垃圾桶删除这套（3.7.0 的 ShowDropTrash / DropToTrash / TrashY）整块删除。
    // 从 4.0.3 起它就被 DropDelete=false 挡住了，一直是不执行的死代码，用户也明确只要拖动排序。
    bool _dropNoRegroup;         // 松手时指针在列表下沿之外：只决定位置，不改它的编组
    internal Action DragStateChanged;
    internal bool FoldedPlan;

    /// <summary>窗口级浮层：把抬起的卡片画在列表外面，拖到列表边缘不会被切掉。</summary>
    public Canvas Overlay { get; set; }

    Canvas Space => Overlay ?? _ghostLayer;

    /// <summary>3.3.4：拖动时不再虚化整张列表 —— 那就是"磨砂"，用户明确不要；
    /// 而且卡片通透度拉满时，糊掉的字看着像拖出一块黑斑。这里只负责把效果清掉。</summary>
    void FrostBack(bool on)
    {
        _panel.Effect = null;
    }

    /// <summary>拖动时放开滚动区的裁剪，卡片拖到列表边缘也不会被切掉半张。</summary>
    void ClipGhost(bool allow)
    {
        if (_scp == null) _scp = FindChild<ScrollContentPresenter>(this);
        if (_scp != null) _scp.ClipToBounds = !allow;
    }

    static T FindChild<T>(DependencyObject parent) where T : DependencyObject
    {
        int n = VisualTreeHelper.GetChildrenCount(parent);
        for (int i = 0; i < n; i++)
        {
            var c = VisualTreeHelper.GetChild(parent, i);
            if (c is T t) return t;
            var r = FindChild<T>(c);
            if (r != null) return r;
        }
        return null;
    }

    /// <summary>列表刷新等外部打断时，把拖动状态干净收拾掉。</summary>
    void AbortDragHard()
    {
        var row = _dragRow;
        if (row != null)
        {
            if (Space.Children.Contains(row)) Space.Children.Remove(row);
            row.Lift.BeginAnimation(TranslateTransform.XProperty, null);
            row.Lift.BeginAnimation(TranslateTransform.YProperty, null);
            row.Lift.X = 0;
            row.Lift.Y = 0;
            row.ClearLift();
            row.Width = double.NaN;
            row.HoverSurface(false);
            row.CardEffect(false);
            row.Cursor = Cursors.Arrow;
        }
        if (IsMouseCaptured) ReleaseMouseCapture();
        _dragRow = null;
        _dragNote = null;
        _dragArmed = false;
        _dragging = false;
        DragStateChanged?.Invoke();
        _hole = null;
        _settling = null;
        _settleHole = null;
        _lastSwapY = double.NaN;
        ClipGhost(false);
        FrostBack(false);
        _dropNoRegroup = false;
    }

    internal bool Dragging => _dragging;

    /// <summary>卡片通透度调了：正拎着的那张立刻按新值重画。</summary>
    internal void RefreshCardSkin()
    {
        if (_dragRow != null && _dragging) _dragRow.HoverSurface(true);
    }



    Row FindRow(DependencyObject d)
    {
        while (d != null)
        {
            if (d is Row r) return r;
            d = d is Visual or System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
        }
        return null;
    }

    /// <summary>按在按钮、输入框上时不要启动拖动排序。</summary>
    static bool HitControl(DependencyObject d)
    {
        while (d != null)
        {
            if (d is Tap || d is System.Windows.Controls.Primitives.TextBoxBase) return true;
            if (d is Row) return false;
            d = d is Visual or System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
        }
        return false;
    }

    /// <summary>
    /// 4.1.11：指针落在行内控件上（勾选圈 / 悬停色点 / 删除 × / 行内输入框）。
    /// 「添加计划」的浮出判定要据此让开 —— 点色点是要上色，不是要新增。
    /// </summary>
    internal bool OnRowControl(DependencyObject source) => HitControl(source);

    /// <summary>4.1.11：任何一行的浮动色板开着 —— 这期间不让「添加计划」在底部浮出来。</summary>
    internal bool AnyTintOpen => _tintPop != null && _tintPop.IsOpen;
    // ---- 4.1.0 手势命中优先级（照交互设计方案 §5，改这里之前先读一遍，别回潮）----
    // 一次左键按下只归一个主人，从高到低：
    //   ① 行内控件（勾选圈 / 色点 / 悬停出现的"重要""删除"）：归控件，列表不管
    //   ② 双击行：就地改字（按下这一下就吃掉，不先进"选中"再进编辑，避免闪一下）
    //   ③ 单击行：按下只武装（记起点），松手才落定选中（Ctrl 加减、Shift 区间）
    //   ④ 空白（行间缝 / 列表下沿）：取消选中，把键盘焦点从输入框收回列表
    //   ⑤ 否则交回窗口（拖窗口 / 面板自己处理）
    // 已被用户否决、永远不要加回来：鼠标框选（marquee）、长按 350ms 才拖动、
    // 拖到垃圾桶删除（4.0.3 下线，4.1.0 再次确认只保留拖动排序）、左键单击弹面板、右键切换选中。
    // 只在设了环境变量时记一份"按下这一下到底命中了谁"，用来定位点不到图标这类问题；默认关闭、不落盘。
    static readonly bool HitDbg = Environment.GetEnvironmentVariable("SHEERNOTE_HIT_DEBUG") == "1";
    void ArmTrace(MouseButtonEventArgs e, DependencyObject src)
    {
        if (!HitDbg) return;
        try
        {
            var sb = new System.Text.StringBuilder();
            sb.Append(DateTime.Now.ToString("HH:mm:ss.fff")).Append(" src=");
            int guard = 0;
            for (var d = src; d != null && guard++ < 12; )
            {
                sb.Append(d.GetType().Name).Append('<');
                d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
            }
            var pt = e.GetPosition(_panel);
            var hit = _panel.InputHitTest(pt) as DependencyObject;
            sb.Append(" | panelHit=").Append(hit == null ? "null" : hit.GetType().Name)
              .Append(" ctrl=").Append(HitControl(src))
              .Append(" pos=").Append(pt.X.ToString("0")).Append(',').Append(pt.Y.ToString("0"));
            System.IO.File.AppendAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "sheernote_hit.log"), sb.ToString() + "\r\n");
        }
        catch { }
    }

    void ArmRow(MouseButtonEventArgs e)
    {
        if (_dragging) return;
        var src = e.OriginalSource as DependencyObject;
        var row = FindRow(src);
        ArmTrace(e, src);

        // 双击 = 就地改字。按下这一下就吃掉，不会先闪一次选中再进编辑。
        if (row != null && e.ClickCount >= 2 && !HitControl(src))
        {
            ClearPress();
            CloseTintPalette();
            row.BeginEditFrom(e.GetPosition(_panel));
            e.Handled = true;
            return;
        }

        if (row == null)
        {
            // 3.8.0：行与行之间的缝、列表下沿的留白按下 = 取消选中（原来这里是拉框选的起点）
            if (!HitControl(src) && _sel.Count > 0)
            {
                CloseTintPalette();
                _sel.Clear();
                _anchorUid = null;
                SyncSelectionVisual();
                NotifySel();
            }
            // 4.1.0：空白处按下也把键盘焦点从"添加计划"输入框收回来
            Focus();
            return;
        }
        if (row.Editing) return;
        // 圆点 / 勾选圈 / 色点这些控件自己处理，别当成列表手势
        if (HitControl(src)) return;

        // 4.1.0：按下就把键盘焦点交给这一行。否则打完一条计划光标还在输入框里，
        // 方向键全被输入框吃掉，↑↓/Space/Delete 这套键盘地图等于永远点不到。
        row.Focus();

        // 3.6.4：按下时不再立刻改选中。理由有两条 ——
        //   ① 拉框一开始会 Clear，于是"先选中再被清空"，视觉上闪一下；
        //   ② Ctrl 点选那一条会被紧随其后的框选 Clear 吃掉，多选经常只剩一条。
        // 选中改到松手时落定（见 MouseLeftButtonUp），Ctrl / Shift 的语义原样保留。
        _pressRow = row;
        _pressNote = row.Note;
        _pressMods = Keyboard.Modifiers;
        _pressAt = DateTime.UtcNow;
        _pressList = e.GetPosition(this);
        _dragRow = row;
        _dragNote = row.Note;
        _dragStart = e.GetPosition(_panel);
        _dragArmed = true;
        ArmHint(row);
        e.Handled = true;   // 行上的按下只归列表（拖排序 / 框选 / 选中），不再传给窗口去拖窗口
    }

    /// <summary>
    /// 3.8.1：这个"长按到点先预拎起一点点"的提示不再需要 —— 现在一动就拎起来，
    /// 没有"等 350ms"的空窗期可提示。方法留着（调用点还在），内部直接不做。
    /// </summary>
    void ArmHint(Row row) { }

    /// <summary>撤掉"预拎起"的样子（没真的开始拖就得还回去）。</summary>
    void DisarmHint()
    {
        var r = _pressRow ?? _dragRow;
        if (r == null) return;
        r.LiftScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(110)) { EasingFunction = UI.Ease });
        r.LiftScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(110)) { EasingFunction = UI.Ease });
        r.LiftRot.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(130)) { EasingFunction = UI.Ease });
    }

    /// <summary>一次按下的候选（松手时决定是"单击选中"还是什么都不做）。</summary>
    Row _pressRow;
    Note _pressNote;
    ModifierKeys _pressMods;
    DateTime _pressAt;
    Point _pressList;

    void ClearPress()
    {
        _pressRow = null;
        _pressNote = null;
        _pressMods = ModifierKeys.None;
    }

    void AbortPress()
    {
        DisarmHint();
        ClearPress();
        if (_dragArmed || _dragging) EndDrag();
    }

    /// <summary>松手时的"单击"语义：Ctrl 加减选、Shift 连选、裸点收成这一条。</summary>
    void ApplyClickSelection(Row row, ModifierKeys mods)
    {
        if (row == null) return;
        // 3.6.5：Shift 的连选必须用"上一次落下的原点"，所以原点只能在这之后写。
        // 老代码一进来就先 _anchorUid = 这一条，于是连选区间永远从它自己开始 —— 选了等于没选，
        // 这就是"Shift 连续多选看起来用不起"的原因。
        if ((mods & ModifierKeys.Shift) != 0)
        {
            SelectRangeTo(row.Note, (mods & ModifierKeys.Control) != 0);
            return;
        }
        _anchorUid = row.Note.uid;
        if ((mods & ModifierKeys.Control) != 0)
        {
            ToggleSel(row.Note);
            return;
        }
        if (_sel.Count == 1 && Sel(row.Note)) return;
        _sel.Clear();
        SelAdd(row.Note);
        SyncSelectionVisual();
        NotifySel();
    }

    /// <summary>3.4.1：Ctrl 点 = 这一条加选/减选（唯一的"切换"入口，双击也走这里）。</summary>
    internal void ToggleSel(Note n)
    {
        if (n == null) return;
        if (!_sel.Add(n.uid)) _sel.Remove(n.uid);
        SyncSelectionVisual();
        NotifySel();
    }

    /// <summary>图上从"原点"到目标这一段的真实行序（只算真正画出来的行：
    /// 收起组里的成员不在面板里，自然也不参与连选；组头不是 Row，自动被跳过）。</summary>
    List<Row> VisibleRows()
    {
        var list = new List<Row>(_panel.Children.Count);
        foreach (var c in _panel.Children) if (c is Row r) list.Add(r);
        return list;
    }

    /// <summary>3.5.1：Shift 点 = 从原点连选到这条，两端都算。
    /// 原点在上一次 Ctrl 点 / 右键 / Shift 点落下的那一条；连续 Shift 点不会让原点跟着跑
    /// （和资源管理器一致：Shift 换来换去始终以第一次那条为起点）。
    /// additive=true（Ctrl+Shift）时保留原来那片，做并集。</summary>
    void SelectRangeTo(Note target, bool additive)
    {
        if (target == null) return;
        var rows = VisibleRows();
        int i2 = rows.FindIndex(r => r.Note.uid == target.uid);
        if (i2 < 0) return;
        int i1 = _anchorUid.HasValue ? rows.FindIndex(r => r.Note.uid == _anchorUid.Value) : -1;
        if (i1 < 0) { i1 = i2; _anchorUid = target.uid; }   // 没有原点（或原点那条已经不在了）→ 就拿它自己当原点

        if (!additive) _sel.Clear();
        int a = Math.Min(i1, i2), b = Math.Max(i1, i2);
        for (int k = a; k <= b; k++) _sel.Add(rows[k].Note.uid);
        SyncSelectionVisual();
        NotifySel();
    }

    /// <summary>内容最低点（列表坐标）。行数多时内容会比列表视口高一截，
    /// 那一截在视口外面，命中测试收不到，需要靠它来放宽判断。</summary>
    internal double ContentBottom
    {
        get
        {
            double b = 0;
            foreach (var c in _panel.Children)
            {
                if (c is not Row r) continue;
                var t = r.TranslatePoint(new Point(0, 0), this).Y + r.ActualHeight;
                if (t > b) b = t;
            }
            return b;
        }
    }


    void DragMove(MouseEventArgs e)
    {
        if (!_dragArmed || _dragRow == null) return;
        var p = e.GetPosition(_panel);
        if (!_dragging)
        {
            if (Math.Abs(p.Y - _dragStart.Y) < 4 && Math.Abs(p.X - _dragStart.X) < 4) return;
            Lift(TranslatePoint(_pressList,Space));
        }

        // 卡片盯着按下的那个点走，不会越拖越偏
        var sp = e.GetPosition(Space);
        _dragRow.Lift.X = sp.X - _grabOffset.X;
        _dragRow.Lift.Y = sp.Y - _grabOffset.Y;
        // 卡片在动，卡面底下那张壁纸裁切也要跟着走（内部隔帧做）
        _dragRow.RefreshFrost();

        var bottom = TranslatePoint(new Point(0, ActualHeight), Space).Y;
        _dropNoRegroup = sp.Y > bottom;

        // 卡片中线在列表里的位置：拖到列表边缘外面也能算出该插到第几位
        double centerY = _dragRow.TranslatePoint(new Point(0, _dragH / 2), _panel).Y;
        int from = _panel.Children.IndexOf(_hole);
        if (from < 0) return;

        // 朝行进方向提前 10% 判定：越线就走位，跟手更紧，不会"拖到位了还不动"
        double holeY = _hole.TranslatePoint(new Point(0, 0), _panel).Y + _hole.ActualHeight / 2;
        double probe = centerY + (centerY > holeY ? _dragH * 0.10 : -_dragH * 0.10);

        int to = TargetIndex(probe);
        if (to == from) return;

        // 回滞：两次换位之间至少要再走 0.3 行，避免在临界线上来回弹
        if (!double.IsNaN(_lastSwapY) && Math.Abs(centerY - _lastSwapY) < _dragH * 0.30) return;
        _lastSwapY = centerY;
        MoveTo(to);
    }

    // ---------- 3.7.0 的"拖到垃圾桶删除"已在 4.1.9 删除（DropDelete 一直为 false，属死代码） ----------

    /// <summary>把这一行"拎"起来：列表里留坑，行本身搬到浮层当卡片。</summary>
    void Lift(Point p)
    {
        // 上一次落定还没收完就又拖起来了：先把那张卡收干净，避免两套动画抢同一个属性
        if (_settling != null)
        {
            var s = _settling;
            var sh = _settleHole;
            _settling = null;
            _settleHole = null;
            Finish(s, sh);
        }

        _dragging = true;
        DragStateChanged?.Invoke();

        var row = _dragRow;
        // 抓取点按"排版位置"算：这一行身上可能还挂着上一轮让位的位移动画，
        // 那个位移下面就要被清掉，用它算抓取点会让卡片和光标错开半个身位
        var vis = row.TranslatePoint(new Point(0, 0), Space);
        var origin = new Point(vis.X - row.Lift.X, vis.Y - row.Lift.Y - row.Shift.Y);
        _grabOffset = new Point(p.X - origin.X, p.Y - origin.Y);
        _dragH = row.ActualHeight;
        double w = Math.Max(1, row.ActualWidth);
        _lastSwapY = double.NaN;

        // 这一行可能还留着上一轮的位移/缩放动画，先全部掐掉再接管位置
        row.Lift.BeginAnimation(TranslateTransform.XProperty, null);
        row.Lift.BeginAnimation(TranslateTransform.YProperty, null);
        row.Shift.BeginAnimation(TranslateTransform.YProperty, null);
        row.Shift.Y = 0;
        row.ClearLift();

        // 坑：占住原位，邻居挪动时它跟着挪。虚线槽位，让"正在换到第几位"一眼看得见
        // 3.3.3：槽位的圆角必须和胶囊一致（24）。上一版是 12，48 高的条上四角几乎是方的，
        // 拖起来就是"圆角卡片压在一个长方形上"，两个形状对不上。
        var ink = _pal.Ink;
        _hole = new Border
        {
            Height = Math.Max(8, _dragH - row.Margin.Top - row.Margin.Bottom),
            Margin = row.Margin,
            CornerRadius = new CornerRadius(22),
            Background = new SolidColorBrush(Color.FromArgb(0x0C, ink.R, ink.G, ink.B)),
            // 3.3.4：原位槽位只留一层很淡的压暗，不再画虚线框 —— 卡片通透度拉满时，
            // 虚线会从半透明的浮卡底下透出来，看着像卡片上多了一条乱线。
            BorderThickness = new Thickness(0),
            IsHitTestVisible = false,
        };
        int idx = _panel.Children.IndexOf(row);
        if (idx >= 0)
        {
            _panel.Children.RemoveAt(idx);
            _panel.Children.Insert(idx, _hole);
        }
        else _panel.Children.Add(_hole);
        if (_panel.Children.Contains(row)) _panel.Children.Remove(row);

        // 行本身变成浮卡
        row.Width = w;
        row.Lift.X = origin.X;
        row.Lift.Y = origin.Y;
        Canvas.SetLeft(row, 0);
        Canvas.SetTop(row, 0);
        row.Cursor = Cursors.SizeAll;
        row.HoverSurface(true);
        row.CardEffect(true);
        Space.Children.Add(row);
        // 行挂到浮层上之后才有屏幕坐标，这里补画一次卡面的桌面背衬
        row.RefreshFrost();
        ClipGhost(true);
        FrostBack(true);


        row.LiftScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.02, TimeSpan.FromMilliseconds(140)) { EasingFunction = UI.Ease });
        row.LiftScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.02, TimeSpan.FromMilliseconds(140)) { EasingFunction = UI.Ease });
        row.LiftRot.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0.8, TimeSpan.FromMilliseconds(170)) { EasingFunction = UI.Ease });

        // 抓住之后由列表接管鼠标，行搬到浮层也不会丢拖拽
        CaptureMouse();
    }

    /// <summary>这一项当前被位移动画推开了多少（只看 Shift，不含拖动用的 Lift）。</summary>
    static double ShiftY(FrameworkElement fe) =>
        fe is Row r ? r.Shift.Y : (fe.RenderTransform as TranslateTransform)?.Y ?? 0;

    /// <summary>不带动画的排版位置：视觉位置减掉当前位移，换位判断和补位都不会被动画带偏。</summary>
    double LayoutY(FrameworkElement fe) => fe.TranslatePoint(new Point(0, 0), _panel).Y - ShiftY(fe);

    int TargetIndex(double y)
    {
        int idx = 0;
        foreach (var c in _panel.Children)
        {
            if (c is not FrameworkElement fe || fe.ActualHeight <= 0) continue;
            double mid = LayoutY(fe) + fe.ActualHeight / 2;
            if (y < mid) return idx;
            idx++;
        }
        return idx;
    }

    /// <summary>换位：坑挪过去，邻居滑过去让位。</summary>
    void MoveTo(int to)
    {
        var before = new Dictionary<FrameworkElement, double>();
        foreach (var c in _panel.Children)
            if (c is FrameworkElement f && f.ActualHeight > 0)
                before[f] = f.TranslatePoint(new Point(0, 0), _panel).Y;

        int from = _panel.Children.IndexOf(_hole);
        if (from < 0) return;
        _panel.Children.RemoveAt(from);
        int at = Math.Min(to, _panel.Children.Count);
        _panel.Children.Insert(at, _hole);

        // 数据层跟着换，UI 和数据始终一致。
        // 3.5.0：children 里还有组头，不能拿 children 下标记数据下标 ——
        // 换算成"坑前面有几条真正的计划"，插到 _items 的同一个位置。
        int itemTo = 0;
        for (int i = 0; i < at && i < _panel.Children.Count; i++)
            if (_panel.Children[i] is Row) itemTo++;
        int di = _items.IndexOf(_dragNote);
        if (di >= 0)
        {
            _items.RemoveAt(di);
            _items.Insert(Math.Min(itemTo, _items.Count), _dragNote);
        }

        _panel.UpdateLayout();

        foreach (var c in _panel.Children)
        {
            if (c is not FrameworkElement fe || !before.TryGetValue(fe, out double y0)) continue;

            // 要补的位移 = 换位前的视觉位置 - 换位后的排版位置
            // （用排版位置而不是视觉位置，连着换两次也不会把上次没走完的动画算进去）
            double want = y0 - LayoutY(fe);
            if (Math.Abs(want - ShiftY(fe)) < 0.5) continue;

            TranslateTransform tt;
            if (fe is Row r) tt = r.Shift;
            else { tt = new TranslateTransform(); fe.RenderTransform = tt; }

            tt.BeginAnimation(TranslateTransform.YProperty, null);
            tt.Y = want;
            tt.BeginAnimation(TranslateTransform.YProperty,
                new DoubleAnimation(0, TimeSpan.FromMilliseconds(110)) { EasingFunction = UI.Ease });
        }
    }

    internal void EndDrag(bool released=false)
    {
        if (_dragRow == null) return;
        var row = _dragRow;
        _dragRow = null;
        _dragNote = null;
        _dragArmed = false;
        if (IsMouseCaptured) ReleaseMouseCapture();

        if (_dragging)
        {
            _dragging = false;
            DragStateChanged?.Invoke();
            SettleDrop(row);
        }
        else
        {
            // 3.6.4：只是"预拎起"了一下就松手 —— 把放大/微转还回去，别把这一行留在半举着的状态
            row.LiftScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(120)) { EasingFunction = UI.Ease });
            row.LiftScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(120)) { EasingFunction = UI.Ease });
            row.LiftRot.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(140)) { EasingFunction = UI.Ease });
            row.Cursor = Cursors.Arrow;
        }
    }

    /// <summary>松手：卡片飞回坑里落定，落稳之后才写盘。</summary>
    void SettleDrop(Row row)
    {
        var hole = _hole;
        _settling = row;
        _settleHole = hole;
        bool hasHole = hole != null && _panel.Children.Contains(hole);
        var target = hasHole ? hole.TranslatePoint(new Point(0, 0), Space) : new Point(row.Lift.X, row.Lift.Y);
        var fly = TimeSpan.FromMilliseconds(170);

        row.Lift.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(target.X, fly) { EasingFunction = UI.Ease });
        var ay = new DoubleAnimation(target.Y, fly) { EasingFunction = UI.Ease };
        ay.Completed += (_, _) => Finish(row, hole);

        // 保险：动画事件偶发不触发时，320ms 后强制落定，卡片绝不会留在半空
        _settleGuard?.Stop();
        _settleGuard = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(320) };
        _settleGuard.Tick += (_, _) =>
        {
            _settleGuard.Stop();
            if (Space.Children.Contains(row)) Finish(row, hole);
        };
        _settleGuard.Start();
        row.Lift.BeginAnimation(TranslateTransform.YProperty, ay);
        row.LiftScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1, fly) { EasingFunction = UI.Ease });
        row.LiftScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1, fly) { EasingFunction = UI.Ease });
        row.LiftRot.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, fly) { EasingFunction = UI.Ease });
    }

    /// <summary>落地收尾：把行从浮层放回列表、抹掉临时样式，然后保存。</summary>
    void Finish(Row row, Border hole)
    {
        // 已经被新一轮拖动接管（Lift 里会先把旧的收完），这次回调直接作废
        if (_settling != null && !ReferenceEquals(_settling, row)) return;
        _settling = null;
        _settleHole = null;
        _settleGuard?.Stop();
        if (Space.Children.Contains(row)) Space.Children.Remove(row);

        row.Lift.BeginAnimation(TranslateTransform.XProperty, null);
        row.Lift.BeginAnimation(TranslateTransform.YProperty, null);
        row.Lift.X = 0;
        row.Lift.Y = 0;
        row.ClearLift();
        row.Width = double.NaN;
        row.HoverSurface(false);
        row.CardEffect(false);
        row.Cursor = Cursors.Arrow;

        bool hasHole = hole != null && _panel.Children.Contains(hole);
        if (hasHole)
        {
            int idx = _panel.Children.IndexOf(hole);
            _panel.Children.RemoveAt(idx);
            _panel.Children.Insert(idx, row);   // 坑变回行
        }
        else if (!_panel.Children.Contains(row)) _panel.Children.Add(row);

        if (ReferenceEquals(_hole, hole)) _hole = null;
        ClipGhost(false);
        FrostBack(false);
        row.Pop();

        // 3.5.0：松手的位置决定它归哪一组 —— 夹在同组成员之间、或紧贴组头下方，就并入那一组；
        // 落在别处就退出组。没有"必须拖到组头"这种小目标，也没有隐形吸附。
        // 3.7.0：拖到列表下沿之外（垃圾桶那一片）只当"没归组"处理，别把它的编组顺手抹掉。
        if (!_dropNoRegroup) ApplyGroupFromDrop(row);
        _dropNoRegroup = false;

        _persist();
        if (_onChanged != null) _onChanged();
    }

    // ---------- 3.5.0：编组 ----------
    // 设计参照（网上成熟做法）：Things 3 的 Project Headings、Todoist 的 Section、
    // Apple 提醒事项的分组 —— 三条共性：
    //   1) 组头是列表里的一行，占真实高度（不是浮在内容上的条），所以不会盖住下面的东西；
    //   2) 组头只做三件事：点箭头收起/展开、点名字改名、悬停出 × 解散；
    //   3) 建组不是"拉一个框"，而是"已经选中了几条 → 一个动作把它们收成一组"（本程序里
    //      多选本来就靠右键，所以这个动作就放在重点标记小窗的脚注上）。

    // ---------- 4.1.12：「未分组」段落标 ----------
    // 问题：组头只说明"这一组从这里开始"，从不说明"到哪里结束"。组和未分组的行长得一模一样、
    // 间隔也一样（行上下各 2.5px），所以「工作 0/5」下面紧跟的未分组几条读起来还是工作组里的人，
    // 只有折叠、或把后来那几条也编成组，边界才突然出现。
    // 做法：连续的未分组条目算一段，段前补一行和组头同规格的段落标「未分组 0/3」
    // （无箭头、无 ×、不可改名、不可拖：它不是真的组）。列表里一个组都没有时不出现，
    // 日常"全都未分组"的用法一行都不多。组与组、组与未分组之间同时补 11px 段间距。
    internal sealed class SectionLabel : Grid
    {
        internal SectionLabel(Palette pal, string name, int done, int total)
        {
            MinHeight = 30;
            Margin = new Thickness(0, 1, 0, 1);
            ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(26) });
            ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(26) });
            Background = Brushes.Transparent;

            // 名字与组名同一条竖线（组头第 0 列是 26px 的折叠箭头位，这里留空对齐）
            var label = UI.T(name, 15, new SolidColorBrush(pal.Ink), 600);
            label.VerticalAlignment = VerticalAlignment.Center;
            label.Margin = new Thickness(2, 0, 0, 0);
            label.TextTrimming = TextTrimming.CharacterEllipsis;
            Children.Add(label);
            SetColumn(label, 1);

            var count = UI.T(done + "/" + total, 11.5, new SolidColorBrush(pal.Ink), 500);
            count.VerticalAlignment = VerticalAlignment.Center;
            count.Margin = new Thickness(6, 0, 6, 0);
            count.ToolTip = "还没归到任何组里的计划（已完成 " + done + " / 共 " + total + "）";
            Children.Add(count);
            SetColumn(count, 2);
        }
    }

    sealed class Block
    {
        public string Gid;
        public string Name = "分组";
        public bool Folded;
        public List<Note> Items = new();
        public int Anchor;
        public bool DoneAll => Items.Count > 0 && Items.All(x => x.done);
    }

    /// <summary>把 _items 切成"块"：未分组的每条一块，同一个 gid 的成员合成一块。块内按未完成在前。</summary>
    List<Block> BuildBlocks()
    {
        var list = new List<Block>();
        var map = new Dictionary<string, Block>(StringComparer.Ordinal);
        for (int i = 0; i < _items.Count; i++)
        {
            var n = _items[i];
            string g = string.IsNullOrEmpty(n.gid) ? null : n.gid;
            Block b;
            if (g == null)
            {
                b = new Block { Anchor = i };
                list.Add(b);
            }
            else if (!map.TryGetValue(g, out b))
            {
                NoteGroup meta = null;
                Data?.groups?.TryGetValue(g, out meta);
                b = new Block
                {
                    Gid = g,
                    Anchor = i,
                    Name = string.IsNullOrWhiteSpace(meta?.name) ? "分组" : meta.name,
                    Folded = meta?.folded ?? false,
                };
                map[g] = b;
                list.Add(b);
            }
            b.Items.Add(n);
        }
        foreach (var b in list)
            if (b.Items.Count > 1) b.Items = b.Items.OrderBy(x => x.done ? 1 : 0).ToList();
        // 整块都完成的沉到后面；其余按块里最靠前那条的位置
        return list.OrderBy(b => b.DoneAll ? 1 : 0).ThenBy(b => b.Anchor).ToList();
    }

    internal void RenameGroup(string gid, string name)
    {
        if (string.IsNullOrEmpty(gid) || Data?.groups == null) return;
        if (!Data.groups.TryGetValue(gid, out var g)) return;
        name = (name ?? "").Trim();
        if (name.Length == 0) name = "分组";
        if (name.Length > 12) name = name.Substring(0, 12);
        if (g.name == name) return;
        g.name = name;
        Mutate();
    }

    internal void ToggleGroupFold(string gid)
    {
        if (string.IsNullOrEmpty(gid) || Data?.groups == null) return;
        if (!Data.groups.TryGetValue(gid, out var g)) return;
        g.folded = !g.folded;
        Mutate();
    }

    /// <summary>解散 = 成员全部回到未分组，行一条都不删（删行有它自己的 ×）。</summary>
    internal void DissolveGroup(string gid)
    {
        if (string.IsNullOrEmpty(gid)) return;
        foreach (var n in Data.All) if (n.gid == gid) n.gid = null;
        Data?.groups?.Remove(gid);
        Mutate();
    }

    void PruneGroup(string gid)
    {
        if (string.IsNullOrEmpty(gid)) return;
        if(Data.All.Any(n=>n.gid==gid))return;
        Data?.groups?.Remove(gid);
    }

    /// <summary>
    /// 3.5.0：拖完落地，归属由落点决定 —— 夹在同一组的成员之间、或紧贴组头下方，就并入这一组；
    /// 落在块外面就退出组。不做"拖到组头才算加入"那种小目标，也不做隐形吸附。
    /// </summary>
    void ApplyGroupFromDrop(Row row)
    {
        int i = _panel.Children.IndexOf(row);
        if (i < 0) return;

        string above = null, below = null;
        for (int k = i - 1; k >= 0; k--)
        {
            if (_panel.Children[k] is GroupRow gh) { above = gh.Gid; break; }
            if (_panel.Children[k] is Row r2) { above = r2.Note.gid ?? ""; break; }
        }
        for (int k = i + 1; k < _panel.Children.Count; k++)
        {
            if (_panel.Children[k] is GroupRow gh2) { below = gh2.Gid; break; }
            if (_panel.Children[k] is Row r3) { below = r3.Note.gid ?? ""; break; }
        }

        string want;
        if (!string.IsNullOrEmpty(above) && above == below) want = above;      // 同一组的成员之间
        else if (i - 1 >= 0 && _panel.Children[i - 1] is GroupRow gh3) want = gh3.Gid;   // 紧贴组头下方
        else want = null;

        var n2 = row.Note;
        if (string.Equals(n2.gid ?? "", want ?? "", StringComparison.Ordinal)) return;
        string old = n2.gid;
        n2.gid = want;
        PruneGroup(old);
        Mutate();
    }

    // ---------- 拖组头 = 整块换位置 ----------

    internal void BeginBlockDrag(GroupRow g, MouseButtonEventArgs e)
    {
        _blockGid = g.Gid;
        _blockFrom = e.GetPosition(_panel);
        _blockArmed = true;
        _blockDragging = false;
        _blockTo = -1;
        g.CaptureMouse();
        e.Handled = true;
    }

    internal void MoveBlockDrag(MouseEventArgs e)
    {
        if (!_blockArmed) return;
        if (e.LeftButton != MouseButtonState.Pressed) { EndBlockDragCore(false); return; }
        var p = e.GetPosition(_panel);
        if (!_blockDragging)
        {
            if (Math.Abs(p.Y - _blockFrom.Y) < 8) return;
            _blockDragging = true;
        }
        ShowBlockLine(p.Y);
    }

    internal void EndBlockDrag(GroupRow g, MouseButtonEventArgs e)
    {
        // 这一下不是从组头空白处起的（比如点在名字上改名、点在箭头上、点在 × 上），
        // 就既不算拖、也不算"点空白折叠" —— 一个位置只干一件事。
        if (!_blockArmed) { e.Handled = true; return; }
        bool wasDrag = _blockDragging;
        EndBlockDragCore(false);
        e.Handled = true;
        if (!wasDrag)
        {
            // 没拖起来 = 这一下就是"收起 / 展开"
            var gid = g.Gid;
            Dispatcher.BeginInvoke(new Action(() => ToggleGroupFold(gid)),
                System.Windows.Threading.DispatcherPriority.Input);
            return;
        }
        ApplyBlockDrop(g.Gid);
    }

    void EndBlockDragCore(bool keepLine)
    {
        _blockArmed = false;
        _blockDragging = false;
        if (!keepLine) { if (_blockLine != null) _blockLine.Visibility = Visibility.Collapsed; }
    }

    /// <summary>拖组头的过程中被外部打断（丢捕获、列表重建）：把那根落点线收干净。</summary>
    internal void CancelBlockDrag() => EndBlockDragCore(false);

    /// <summary>拖组头时那条线画在内容层里（跟着内容走），只在"会插到这里"的两块之间露出来。</summary>
    void ShowBlockLine(double y)
    {
        int to = 0;
        double lineY = 0;
        bool got = false;
        foreach (var c in _panel.Children)
        {
            if (c is not FrameworkElement fe || fe.ActualHeight <= 0) continue;
            double top = LayoutY(fe), mid = top + fe.ActualHeight / 2;
            if (!got) { lineY = top; }
            if (y < mid) { got = true; break; }
            to++;
            lineY = top + fe.ActualHeight;
        }
        _blockTo = to;
        if (_blockLine == null)
        {
            _blockLine = new Border
            {
                Height = 3,
                CornerRadius = new CornerRadius(1.5),
                IsHitTestVisible = false,
                Background = new SolidColorBrush(_pal.Blue),
                Opacity = .85,
            };
            _ghostLayer.Children.Add(_blockLine);
        }
        _blockLine.Width = Math.Max(24, _panel.ActualWidth - 10);
        Canvas.SetLeft(_blockLine, 5);
        Canvas.SetTop(_blockLine, Math.Max(0, lineY - 1.5));
        _blockLine.Visibility = Visibility.Visible;
    }

    void ApplyBlockDrop(string gid)
    {
        int to = _blockTo;
        if (to < 0) return;
        // 目标位置换算成"列表里第几条"（跳过本组的成员，因为它们要被整体搬走）
        int itemTo = 0;
        for (int i = 0; i < to && i < _panel.Children.Count; i++)
            if (_panel.Children[i] is Row r && (r.Note.gid ?? "") != (gid ?? "")) itemTo++;

        var members = _items.Where(n => (n.gid ?? "") == gid).ToList();
        if (members.Count == 0) return;
        foreach (var m in members) _items.Remove(m);
        _items.InsertRange(Math.Min(itemTo, _items.Count), members);
        Mutate();
    }

    /// <summary>
    /// 3.5.0：组头。一行，不铺胶囊、不浮在内容上 —— 它占真实高度，所以永远不会盖住下面的计划。
    /// 点箭头（或这一行的空白处）= 收起/展开；点名字 = 改名；悬停出 × = 解散；按住拖动 = 整块换位置。
    /// </summary>
    internal sealed class GroupRow : Grid
    {
        readonly NoteList _owner;
        readonly Palette _pal;
        internal string Gid { get; }
        readonly TextBlock _label;
        readonly TextBox _edit;
        readonly Tap _fold;
        readonly Tap _del;
        readonly Border _wash = new();
        readonly RotateTransform _rot = new();
        readonly Grid _copy = new();
        readonly TextBlock _count;
        bool _editing, _done;

        public GroupRow(NoteList owner, string gid, string name, int total, int done, bool folded)
        {
            _owner = owner;
            Gid = gid;
            _pal = owner._pal;
            MinHeight = 30;
            Margin = new Thickness(0, 1, 0, 1);
            ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(26) });
            ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(26) });
            Background = Brushes.Transparent;
            Cursor = Cursors.Hand;

            // 悬停才露出来的一层淡底：读作"这一行能点"，不抢计划行的戏
            _wash.CornerRadius = new CornerRadius(16);
            _wash.Margin = new Thickness(0, 3, 0, 3);
            _wash.IsHitTestVisible = false;
            _wash.Opacity = 0;
            _wash.Background = new SolidColorBrush(Color.FromArgb(
                _pal.Dark ? (byte)0x1C : (byte)0x0E, _pal.Ink.R, _pal.Ink.G, _pal.Ink.B));
            SetColumnSpan(_wash, 4);
            Children.Add(_wash);

            // 折叠箭头：一个右箭头转 90° 就是向下的，收起时转回 0°
            var caret = UI.Icon(Ico.Right, 13, new SolidColorBrush(_pal.Ink), 1.9);
            caret.RenderTransformOrigin = new Point(.5, .5);
            caret.RenderTransform = _rot;
            _rot.Angle = folded ? 0 : 90;

            _fold = new Tap(Colors.Transparent, 9)
            {
                Width = 22,
                Height = 26,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(2, 0, 0, 0),
                Child = caret,
                ToolTip = folded ? "展开这一组" : "收起这一组",
            };
            _fold.Clicked += () => { var g = Gid; _owner.Dispatcher.BeginInvoke(new Action(() => _owner.ToggleGroupFold(g)), System.Windows.Threading.DispatcherPriority.Input); };
            Children.Add(_fold);
            SetColumn(_fold, 0);

            _label = UI.T(string.IsNullOrWhiteSpace(name) ? "分组" : name, 15, new SolidColorBrush(_pal.Ink), 600);
            _label.VerticalAlignment = VerticalAlignment.Center;
            _label.HorizontalAlignment = HorizontalAlignment.Left;
            _label.Margin = new Thickness(2, 0, 0, 0);
            _label.TextTrimming = TextTrimming.CharacterEllipsis;
            _label.Cursor = Cursors.IBeam;
            _label.MouseLeftButtonDown += (_, e) =>
            {
                e.Handled = true;
                BeginRename();
            };

            _edit = new TextBox
            {
                Text = _label.Text,
                MaxLength = 12,
                FontFamily = UI.UiFont,
                FontSize = 15,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(_pal.Ink),
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0, 0, 0, 1),
                BorderBrush = new SolidColorBrush(_pal.Blue),
                Padding = new Thickness(0, 0, 0, 1),
                Margin = new Thickness(2, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed,
                CaretBrush = new SolidColorBrush(_pal.Ink),
                SelectionBrush = new SolidColorBrush(_pal.Blue),
            };
            _edit.KeyDown += (_, e) =>
            {
                if (e.Key == Key.Enter) { e.Handled = true; Commit(); }
                else if (e.Key == Key.Escape) { e.Handled = true; Cancel(); }
            };
            _edit.LostKeyboardFocus += (_, _) => Commit();

            _copy.Children.Add(_label);
            _copy.Children.Add(_edit);
            _copy.VerticalAlignment = VerticalAlignment.Center;
            Children.Add(_copy);
            SetColumn(_copy, 1);

            _count = UI.T(done + "/" + total, 11.5, new SolidColorBrush(_pal.Ink), 500);
            _count.VerticalAlignment = VerticalAlignment.Center;
            _count.Margin = new Thickness(6, 0, 6, 0);
            _count.ToolTip = "已完成 " + done + " / 共 " + total;
            Children.Add(_count);
            SetColumn(_count, 2);

            _del = new Tap(Colors.Transparent, 8)
            {
                Width = 22,
                Height = 22,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Right,
                Child = UI.Icon(Ico.Close, 12, new SolidColorBrush(_pal.Ink), 1.7),
                Opacity = 0,
                ToolTip = "解散这一组（计划都留着）",
            };
            _del.Clicked += () =>
            {
                var g = Gid;
                _owner.Dispatcher.BeginInvoke(new Action(() => _owner.DissolveGroup(g)), System.Windows.Threading.DispatcherPriority.Input);
            };
            Children.Add(_del);
            SetColumn(_del, 3);

            MouseEnter += (_, _) =>
            {
                UI.Anim(_wash, OpacityProperty, 1, 130, UI.Ease);
                UI.Anim(_del, OpacityProperty, 1, 130, UI.Ease);
                _del.Interactive = true;
            };
            MouseLeave += (_, _) =>
            {
                UI.Anim(_wash, OpacityProperty, 0, 180, UI.Ease);
                UI.Anim(_del, OpacityProperty, 0, 180, UI.Ease);
            };
            _del.Interactive = false;

            PreviewMouseLeftButtonDown += (_, e) =>
            {
                if (_editing) return;
                // 3.5.1：带 Ctrl / Shift 的按下是在做连选，不要顺手把整组拖走
                if ((Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Shift)) != 0) return;
                var src = e.OriginalSource as DependencyObject;
                if (InTree(src, _fold) || InTree(src, _del) || InTree(src, _label) || InTree(src, _edit)) return;
                _owner.BeginBlockDrag(this, e);
            };
            MouseMove += (_, e) => _owner.MoveBlockDrag(e);
            MouseLeftButtonUp += (_, e) => _owner.EndBlockDrag(this, e);
            LostMouseCapture += (_, _) => _owner.CancelBlockDrag();
        }

        static bool InTree(DependencyObject d, DependencyObject target)
        {
            while (d != null)
            {
                if (ReferenceEquals(d, target)) return true;
                d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
            }
            return false;
        }

        internal void BeginRename()
        {
            if (_editing) return;
            _editing = true;
            _done = false;
            _label.Visibility = Visibility.Collapsed;
            _edit.Text = _label.Text;
            _edit.Visibility = Visibility.Visible;
            // 焦点不能"当场"抢：新建组时这一下正好赶上重点标记小窗 Hide()、列表又刚重建完，
            // 此刻窗口还没真正激活，Focus() 会静默失败 —— 光标不闪、敲字没反应。
            // 所以推迟到 Input 优先级、先 Activate 再 Focus，失败再补一次。
            Dispatcher.BeginInvoke(new Action(GrabFocus), System.Windows.Threading.DispatcherPriority.Input);
        }

        void GrabFocus()
        {
            if (!_editing) return;
            Window.GetWindow(this)?.Activate();
            _edit.Focus();
            Keyboard.Focus(_edit);
            if (_edit.IsKeyboardFocusWithin)
            {
                _edit.SelectAll();
                return;
            }
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!_editing) return;
                _edit.Focus();
                Keyboard.Focus(_edit);
                _edit.SelectAll();
            }), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        }

        void Commit()
        {
            if (!_editing || _done) return;
            _done = true;
            _editing = false;
            string txt = _edit.Text;
            _edit.Visibility = Visibility.Collapsed;
            _label.Visibility = Visibility.Visible;
            var g = Gid;
            _owner.Dispatcher.BeginInvoke(new Action(() => _owner.RenameGroup(g, txt)),
                System.Windows.Threading.DispatcherPriority.Input);
        }

        void Cancel()
        {
            if (!_editing) return;
            _editing = false;
            _done = true;
            _edit.Visibility = Visibility.Collapsed;
            _label.Visibility = Visibility.Visible;
        }
    }

    internal sealed class Row : Grid
    {
        readonly NoteList _owner;
        readonly Note _n;
        readonly Palette _pal;
        readonly Tap _check;
        readonly Tap _prio;
        readonly Tap _del;
        // 3.6.0：悬停色点（4.1.26：不再等 200ms，和其他两枚一起在悬停时出现）
        readonly Tap _swatch;
        // 4.1.26：重点标记的"常态位" —— 已标重点的条目在行尾最右端贴一颗小红点（不接鼠标），
        // 鼠标进到这一行时它消失、动作条里那颗（颜色与垃圾桶中间）出现，读起来就是"回到中间"。
        readonly Grid _badge = new() { Width = 20, Height = 24, IsHitTestVisible = false };
        // 4.1.26：空心态颜色环那颗圈本体（悬停时只换这道边的颜色，不重建子元素）
        Border _swRing;
        readonly DispatcherTimer _hov;
        readonly Border _hover = new();
        // 3.4：胶囊左端的颜色标记条 + 选中框
        readonly Border _tag = new();
        readonly Border _selRing = new();
        readonly Grid _pill = new();       // 胶囊外框：底色 + 下缘厚度
        readonly Border _under = new();    // 下缘那层薄暗边，给胶囊一点厚度
                readonly Border _neon = new();     // 深色专属：胶囊外那圈发光青边
        // 3.3.2：拖动时那张卡自己的"桌面背衬"。以前卡面只往窗口玻璃上叠一层半透明白，
        // 而窗口玻璃本身几乎同色，所以"拖动卡片"这个滑块拉到头也看不出变化。
        // 现在卡面底下垫的是这张卡位置上的桌面壁纸（裁切 + 模糊），滑块一动就明显不一样。
        readonly Border _frostClip = new();
        readonly Border _frost = new();
        int _frostTick;
        double _frostLuma = .5;
        Color _frostAvg = Color.FromRgb(0x6A, 0x74, 0x8C);   // 卡片底下桌面的均色（3.3.5）
        readonly TextBlock _text;
        readonly TextBox _edit;
        readonly Grid _copy = new();
        readonly TranslateTransform _shift = new();
        readonly ScaleTransform _pop = new(1, 1);
        internal readonly TranslateTransform Lift = new();
        internal readonly ScaleTransform LiftScale = new(1, 1);
        internal readonly RotateTransform LiftRot = new();
        bool _editing;
        internal bool IsEditing => _editing;

        Color _pillBase;
        Color _fillBase;    // 3.4.1：标了色之后整行的底色（没标色时不用）

        internal bool Editing => _editing;

        /// <summary>提交并退出编辑（给"点了别处""列表要重建"这种外部时机用）。</summary>
        internal void CommitEdit() => Commit();

        public Row(NoteList owner, Note n, Palette pal, int maxLen)
        {
            _owner = owner; _n = n; _pal = pal;
            // 4.1.0：行自己的虚线焦点框下线 —— 键盘焦点靠选中态（整行亮边）表达，
            // 再叠一圈系统虚线就成了两套焦点语言。
            FocusVisualStyle = null;
            // 3.3.4：行高 48 → 52、圆角 24 → 26、字号 17 → 19、勾选圈 20 → 22，
            // 全部向方向一/方向二的比例靠：概念图里那颗圈和字都比胶囊"占得更满"，
            // 而且圈左留白明显更大 —— 之前圈贴着胶囊左端，看起来像被折进去一截。
            MinHeight = 44;
            Margin = new Thickness(0, 1, 0, 1);
            Focusable=true;
            ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(32) });
            ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            // 4.1.24：行尾动作从三列（19/22/27）合并成一列自适应 —— 颜色 / 重点 / 垃圾桶排成一条
            ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            // 3.5.2：整行不再铺一层透明底 —— 铺了之后"胶囊上下的空白"也算行，
            // 于是行与行之间那 13 DIP 的缝按下去就变成拖这一行，框选永远起不了手。
            // 去掉它以后：按在胶囊上 = 选中/拖动这一条，按在缝里 = 从这儿拉框。

            // 3.8.3：组内成员左端那条"发丝竖线"去掉了（用户：前面这个竖条不要）。
            // 它原本用来把同组几条连成一条"组括号"，但组头里已经写着组名和 0/N，
            // 竖线在行缝处必然断开成一段段虚线，看着像脏线；连带的 14 DIP 缩进也一并去掉，
            // 行左端重新齐平（组头 + 组名已经足够说明归属）。

            // 让位滑动用位移、落地回弹用缩放、拎起来用位移+缩放+倾斜，都常驻在这里
            RenderTransformOrigin = new Point(.5, .5);
            var tf = new TransformGroup();
            tf.Children.Add(_shift);
            tf.Children.Add(Lift);
            tf.Children.Add(LiftRot);
            tf.Children.Add(LiftScale);
            tf.Children.Add(_pop);
            RenderTransform = tf;

            // 3.2 液态：胶囊做成"全圆头"，只有底色 + 一圈虹彩边 + 下缘一道薄暗边。
            // 概念图里这颗胶囊是干净的磨砂白玻璃，不能有斜光带；体积感全靠边和下缘的厚度。
            const double rad = 22;
            // 浅色：一块透白的磨砂玻璃（0xC6 会变成"白瓷贴片"，概念图的胶囊能看见底下的颜色）；
            // 深色：往黑蓝压，比卡片更深（深色概念图的胶囊是"挖进去的一格"）。
            _pillBase = pal.Dark
                ? Color.FromArgb(0x30, 0x05, 0x09, 0x1C)
                : Color.FromArgb(0xC6, 0xFA, 0xFC, 0xFF);
            // 3.3.15：亚克力板上，胶囊要是"同一块料上抬起来的一格"，
            // 不是深色概念图里那种"挖进去的黑格"（那是玻璃的语汇）。
            if (Palette.Acrylic && pal.Dark) _pillBase = Color.FromArgb(0x1A, 255, 255, 255);
            _hover.CornerRadius = new CornerRadius(rad);
            _hover.Background = new SolidColorBrush(_pillBase);
            _hover.BorderBrush = UI.Edge(pal.Dark, pal.Dark ? 0.92 : 1.0);
            _hover.BorderThickness = new Thickness(pal.Dark ? 1.4 : 1.4);
            // 注意：胶囊上不能挂 DropShadowEffect —— 胶囊本身是半透明的，
            // 阴影会从整个面里透上来把白胶囊压成灰的（3.2 踩过这个坑）。厚度靠 _under 那条下缘。

            // 玻璃的下缘要沉一层，胶囊才有"厚度"；纯平涂永远像贴纸。
            // 浅色：只压最后 15%，把白胶囊下缘压深一丝；深色：反过来 —— 下缘是"积住的一层蓝光"，
            // 概念图方向二每颗胶囊底部都有一道亮蓝，那是玻璃把桌面上的光聚在下沿。
            var under = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
            if (pal.Dark)
            {
                under.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 255, 255, 255), 0));
                under.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 255, 255), 0.28));
                under.GradientStops.Add(new GradientStop(Color.FromArgb(0x0A, 0x84, 0xC8, 0xFF), 0.78));
                under.GradientStops.Add(new GradientStop(Color.FromArgb(0x1E, 0x8E, 0xD4, 0xFF), 1));
            }
            else
            {
                under.GradientStops.Add(new GradientStop(Color.FromArgb(0x18, 255, 255, 255), 0));
                under.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 255, 255), 0.22));
                under.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 255, 255), 0.80));
                under.GradientStops.Add(new GradientStop(Color.FromArgb(0x1C, 0x14, 0x22, 0x3C), 1));
            }
            _under.CornerRadius = new CornerRadius(rad);
            _under.Background = under;
            _under.Margin = new Thickness(1.2);
            _under.IsHitTestVisible = false;

            _pill.Margin = new Thickness(0, 2.5, 0, 2.5);

            // 概念图里胶囊是"浮"在玻璃上的，底缘挂着一层很淡的投影。
            // 但半透明胶囊不能挂 DropShadowEffect（阴影会从整面透上来），
            // 所以在胶囊正下方再放一条只从底缘露头的暗带，等效于一层软投影。
            // 3.3.6：这条暗带原来在"胶囊底缘正下方 2px"就收尾，而梯度恰好在那 2px 里最浓，
            // 于是底缘是一道硬切的灰线（放大看像一排深色像素）。现在往行下多留 3px，
            // 梯度在最后 6px 里从最浓回到 0，才是真的"软投影"。
            var cast = new Border { CornerRadius = new CornerRadius(rad), Margin = new Thickness(1.8, 8, 1.8, -3), IsHitTestVisible = false };
            var cg = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
            if (pal.Dark)
            {
                cg.GradientStops.Add(new GradientStop(Color.FromArgb(0, 2, 4, 12), 0));
                cg.GradientStops.Add(new GradientStop(Color.FromArgb(0x12, 2, 4, 12), 0.66));
                cg.GradientStops.Add(new GradientStop(Color.FromArgb(0x3A, 0, 2, 8), 0.86));
                cg.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0, 2, 8), 1));
            }
            else
            {
                cg.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0x10, 0x22, 0x3C), 0));
                cg.GradientStops.Add(new GradientStop(Color.FromArgb(0x08, 0x10, 0x22, 0x3C), 0.66));
                cg.GradientStops.Add(new GradientStop(Color.FromArgb(0x1E, 0x0C, 0x1A, 0x30), 0.86));
                cg.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0x0C, 0x1A, 0x30), 1));
            }
            cast.Background = cg;
            SetColumnSpan(cast, 4);
            Children.Add(cast);

            // 方向二：每颗胶囊外面裹着一层青光 —— 不是描边本身白，而是"这道边在发光"。
            // 模糊的青边垫在胶囊底下，只从边缘露出来；浅色玻璃不发光，所以只有深色有这层。
            if (pal.Dark)
            {
                _neon.CornerRadius = new CornerRadius(rad);
                _neon.BorderThickness = new Thickness(2.2);
                _neon.BorderBrush = new SolidColorBrush(Color.FromArgb(0xA8, 0x5C, 0xC8, 0xFF));
                _neon.IsHitTestVisible = false;
                _neon.Effect = new BlurEffect
                {
                    Radius = 7,
                    KernelType = KernelType.Gaussian,
                    RenderingBias = RenderingBias.Performance,
                };
            }
            // 3.3.2：桌面背衬。垫在 _hover 之下，只在卡片被拎起来时显示。
            _frostClip.CornerRadius = new CornerRadius(rad);
            _frostClip.Background = Brushes.Transparent;
            _frostClip.IsHitTestVisible = false;
            _frostClip.Visibility = Visibility.Collapsed;
            // 3.3.3：背衬必须和胶囊同形同尺寸。上一版给了 -14 的外扩加 13 半径模糊，
            // 模糊图形会溢出圆角矩形，在卡片四周（尤其右端）留出一块方方正正的壁纸，
            // 跟圆角胶囊完全不是一个形状。现在贴齐卡片、不做模糊，由 Clip 保证圆角。
            _frost.Margin = new Thickness(0);
            _frost.IsHitTestVisible = false;
            _frost.Effect = null;
            _frostClip.Child = _frost;
            // 3.3.3：壁纸背衬两端淡出。窗口靠屏幕右缘时，卡片右半截的裁切点会落到屏幕外，
            // 壁纸图在那儿是空的，于是卡面上出现一条笔直的硬边 —— 用户看到的"底下映射的矩形"
            // 就是这条边。给它一层横向渐隐的蒙版，壁纸只作为卡内的颜色，不再有边界线。
            var frostMask = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
            frostMask.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF), 0));
            frostMask.GradientStops.Add(new GradientStop(Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF), 0.20));
            frostMask.GradientStops.Add(new GradientStop(Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF), 0.80));
            frostMask.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF), 1));
            _frostClip.OpacityMask = frostMask;
            _frostClip.SizeChanged += (_, e) =>
            {
                if (e.NewSize.Width <= 0 || e.NewSize.Height <= 0) return;
                _frostClip.Clip = new RectangleGeometry(new Rect(0, 0, e.NewSize.Width, e.NewSize.Height), rad, rad);
            };
            _pill.Children.Add(_frostClip);
            _pill.Children.Add(_hover);
            _pill.Children.Add(_under);
            // 3.3.3：斜向高光整段下线（用户明确不要）。_sheen 不再建、不再入树。
            SetColumnSpan(_pill, 3);
            Children.Add(_pill);

            // 勾选
            _check = new Tap(Colors.Transparent, 11) { Width = 20, Height = 20, Focusable=false, IsHitTestVisible=false };
            _check.PressScale = .88;   // 4.2.0：最小的那个圈，按下去收得最明显
            var tick=new Tap(Colors.Transparent,14){Width=28,Height=28,Margin=new Thickness(8,0,-4,0),
                Child=_check,ToolTip="完成或恢复",VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Left};
            tick.Clicked+=ToggleDone;Children.Add(tick);SetColumn(tick,0);

            // 文字
            _text = UI.T(n.text, 15.5, new SolidColorBrush(pal.Ink));
            _text.LineHeight=22;
            _text.LineStackingStrategy=LineStackingStrategy.BlockLineHeight;
            _text.TextTrimming=TextTrimming.CharacterEllipsis;
            _copy.Margin=new Thickness(0,8,0,8);
            _text.TextWrapping = TextWrapping.Wrap;
            _text.VerticalAlignment = VerticalAlignment.Center;
            _text.Margin = new Thickness(6,0,2,0);
            _text.Cursor = Cursors.IBeam;
            // 3.4.1：文字块按内容宽度收窄（之前铺满整列），"记录时间"的气泡就只会
            // 在鼠标真的停在文字上时出现，而不是停在文字右边的空白里也弹。
            _text.HorizontalAlignment=HorizontalAlignment.Stretch;

            _edit = new TextBox
            {
                Text = n.text,
                MaxLength = maxLen,
                FontFamily = UI.UiFont,
                FontSize = 15.5, TextWrapping=TextWrapping.Wrap, MaxLines=5, AcceptsReturn=true,
                VerticalScrollBarVisibility=ScrollBarVisibility.Hidden,
                Foreground = new SolidColorBrush(pal.Ink),
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0, 0, 0, 1),
                BorderBrush = new SolidColorBrush(pal.Blue),
                Padding = new Thickness(0, 0, 0, 1),
                Margin = new Thickness(4, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed,
                CaretBrush = new SolidColorBrush(pal.Ink),
                SelectionBrush = new SolidColorBrush(pal.Blue),
            };

            _copy.Children.Add(_text);
            _copy.Children.Add(_edit);
            _copy.VerticalAlignment = VerticalAlignment.Center;
            Children.Add(_copy);
            SetColumn(_copy, 1);

            _text.MouseLeftButtonDown += (_, e) =>
            {
                // 3.4.1：带 Ctrl / Shift 的一律只做选中（列表的预览钩子已经加选了，这里不再插手，
                // 更不能顺手把编辑框带出来 —— 那就是"选中和改字交错"）
                if ((Keyboard.Modifiers & (ModifierKeys.Shift | ModifierKeys.Control)) != 0)
                {
                    e.Handled = true;
                    return;
                }
                if (e.ClickCount >= 2) { BeginEdit(); e.Handled = true; }
            };
            _text.KeyDown += (_, e) => { if (e.Key == Key.F2 || e.Key == Key.Enter) BeginEdit(); };

            // 3.5.2：单击改成"选中 + 叫出重点标记"，改字统一走双击（列表预览钩子里判 ClickCount）、
            // 或先点一下选中再按 F2 / Enter。所以这里不再有"松手就进编辑"的分支。
            _copy.MouseLeftButtonUp += (_, _) => { };

            _edit.PreviewKeyDown += (_, e) =>
            {
                if (e.Key == Key.Escape) { _edit.Text = _n.text; Commit(); e.Handled=true; }
                else if (e.Key == Key.Enter) { if(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) Writing.NewLine(_edit); else Commit(); e.Handled=true; }
            };
            _edit.LostKeyboardFocus += (_, _) => { if (_editing) Commit(); };

            // 4.1.24：行尾三个动作合并成一条，顺序就是用户点名的「颜色标记 → 重点标记 → 垃圾桶」。
            // 4.1.26：三枚更紧凑（20×24、彼此不留间距）、尺寸统一（环 14 / 点 10 / 桶 16，全部 1.5 描边），
            // 并且每枚都有"鼠标停在图标上"的反馈（一圈淡底、颜色标记与垃圾桶再提亮一档）。
            // 4.1.27：点击位统一成 22×22 的软圆角方块（radius 7，悬停时就是一块圆角方底，和参考图一致），
            // 三枚之间留 3 DIP、整条右端退到 8 DIP（整体前移一点、离开行边）；三枚盒高一致，图标都在盒里居中 → 同一水平线。
            var chipHover = pal.Dark ? Color.FromArgb(0x22, 255, 255, 255) : Color.FromArgb(0x12, 0, 0, 0);
            var actions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 0, 8, 0),
            };

            // ① 颜色标记：鼠标进到这一行就出现（和其他两枚同步，不再等 200ms）；
            //    已经有颜色的条目，这颗圆片就用那个颜色画出来，兼做"颜色指示灯"。
            _swatch = new Tap(chipHover, 7)
            {
                Width = 22,
                Height = 22,
                Opacity = 0,
                ToolTip = "颜色标记",
            };
            _swatch.Child = BuildSwatchFace(false);
            _swatch.PressScale = .90;    // 4.2.0：图标这种小东西压得比大按钮更明显（素日分级）
            _swatch.HoverScale = 1.08;   // 悬停时这颗色球轻轻鼓起来一点
            _swatch.Clicked += () => _owner.OpenTintPalette(this);
            _swatch.IsHitTestVisible = false;
            // 悬停反馈：一圈淡底（Tap 自己负责）+ 空心态时环边提亮一档。
            // 只换这道边的颜色、不重建子元素 —— 色板是挂在这颗色点上的弹层，重建会让它刚弹出就跟着重排。
            _swatch.HoverChanged += on =>
            {
                if (_swRing != null)
                    _swRing.BorderBrush = new SolidColorBrush(InkSoft(on ? (byte)0xF0 : (_pal.Dark ? (byte)0x9A : (byte)0x66)));
            };
            actions.Children.Add(_swatch);

            // ② 重点标记：一颗 10 DIP 的空心细环（比颜色环小），标了就是红环
            _prio = new Tap(chipHover, 7)
            {
                Width = 22,
                Height = 22,
                Margin = new Thickness(3, 0, 0, 0),
                ToolTip = "切换重点标记",
                Opacity = 0,
                IsHitTestVisible = false,
            };
            _prio.PressScale = .90;
            _prio.HoverScale = 1.08;
            _prio.Child = BuildMark();
            _prio.HoverChanged += on => _prio.Child = BuildMark(on);
            _prio.Clicked += () =>
            {
                _n.hot = !_n.hot;
                _prio.Child = BuildMark(_prio.IsMouseOver);
                _badge.Children.Clear();
                _badge.Children.Add(BadgeRing());
                ShowBadge(_n.hot && !IsMouseOver);
                _owner.Mutate();
            };
            actions.Children.Add(_prio);

            // ③ 垃圾桶：点了就是移入回收站，图标与 ToolTip 语义一致
            _del = new Tap(chipHover, 7)
            {
                Width = 22,
                Height = 22,
                Margin = new Thickness(3, 0, 0, 0),
                Opacity = 0,
                IsHitTestVisible = false,
                ToolTip = "移入回收站",
            };
            _del.Child = UI.Icon(Ico.Trash, 16, new SolidColorBrush(InkSoft(0x9A)), 1.5);
            _del.PressScale = .90;
            _del.HoverScale = 1.08;
            _del.Clicked += () => { _owner.Data.Remove(_owner.Items, _n); _owner.Mutate(); };
            _del.HoverChanged += on => _del.Child = UI.Icon(Ico.Trash, 16, new SolidColorBrush(InkSoft(on ? (byte)0xF0 : (byte)0x9A)), 1.5);
            actions.Children.Add(_del);

            // 末尾那颗是长文本的展开/收起，仍排在最右
            _expand = new Tap(pal.Hover, 10) { Width = 20, Height = 20, Margin = new Thickness(3, 0, 0, 0), Visibility = Visibility.Collapsed };
            _expand.Clicked += () => { _expanded = !_expanded; FitText(); };
            actions.Children.Add(_expand);

            // 4.1.26：常态那颗小红点 —— 贴行尾最右（不占动作条的位置、不接鼠标）。
            // 鼠标进这一行它就消失、动作条中间那颗出现，读起来就是"回到两图标中间"。
            // 4.1.27：右端退到 8 DIP，和动作条组的右边缘对齐。
            _badge.Width = 22;
            _badge.Height = 22;
            _badge.HorizontalAlignment = HorizontalAlignment.Right;
            _badge.VerticalAlignment = VerticalAlignment.Center;
            _badge.Margin = new Thickness(0, 0, 8, 0);
            _badge.Children.Add(BadgeRing());
            _badge.Visibility = n.hot ? Visibility.Visible : Visibility.Collapsed;
            _badge.Opacity = n.hot ? 1 : 0;   // 4.2.0：淡入的起点，见 ShowBadge
            Children.Add(_badge);
            SetColumn(_badge, 2);

            Children.Add(actions);
            SetColumn(actions, 2);
            _copy.SizeChanged+=(_,e)=>{if(e.WidthChanged) FitText();};
            KeyDown+=(_,e)=>{
                if(_editing||e.Handled||e.OriginalSource!=this)return;
                if(e.Key==Key.F2||e.Key==Key.Enter)BeginEdit();
                else if(e.Key==Key.Space)ToggleDone();
                else if(e.Key==Key.Apps||(e.Key==Key.F10&&Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)))_owner.Manage(_n);
                else return;
                e.Handled=true;
            };
            System.Windows.Automation.AutomationProperties.SetName(this,n.text);

            // 3.6.0 那颗悬停色点已经并进上面的动作条（4.1.24），这里不再单独建。

            _hov = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
            _hov.Tick += (_, _) =>
            {
                _hov.Stop();
                if (_owner.Dragging) return;
                if(IsMouseOver)ShowSwatch(true);
            };

            // 3.4.1：颜色标记改成"整条计划涂满"（ColorFill 计算底色），
            // 胶囊左端那根 4px 色条下线 —— 用户说那不是"标记"，是"贴了张小纸片"。
            _tag.Width = 4;
            _tag.Height = 18;
            _tag.CornerRadius = new CornerRadius(2);
            _tag.HorizontalAlignment = HorizontalAlignment.Left;
            _tag.VerticalAlignment = VerticalAlignment.Center;
            _tag.Margin = new Thickness(4, 0, 0, 0);
            _tag.IsHitTestVisible = false;
            _tag.Visibility = Visibility.Collapsed;
            Children.Add(_tag);
            SetColumn(_tag, 0);

            // 3.4：选中框。比 hover 那层白底更明确（1.8px 蓝边 + 一层很淡的蓝底），
            // 不接鼠标，所以选中之后照样能点字改字、点勾选、拖动排序。
            _selRing.CornerRadius = new CornerRadius(rad);
            _selRing.BorderThickness = new Thickness(1.8);
            _selRing.BorderBrush = new SolidColorBrush(pal.Blue);
            _selRing.Margin = new Thickness(0, 2.5, 0, 2.5);
            _selRing.Background = new SolidColorBrush(Color.FromArgb(pal.Dark ? (byte)0x16 : (byte)0x0C, pal.Blue.R, pal.Blue.G, pal.Blue.B));
            _selRing.IsHitTestVisible = false;
            _selRing.Visibility = Visibility.Collapsed;
            Children.Add(_selRing);
            SetColumnSpan(_selRing, 3);

            // 3.4：鼠标停在文字上给出"记录时间"（老版本写入的条目没有时间戳，就直说没有）
            _text.ToolTip = BuildTip(n);
            ToolTipService.SetInitialShowDelay(_text, 320);
            ToolTipService.SetShowDuration(_text, 12000);

            MouseEnter += (_, _) =>
            {
                if (_owner.Dragging) return;
                // 悬停只是"更白一点点"。之前直接渐到 Pal.Hover（白 0x3A），
                // 浅色胶囊会瞬间变透、像被擦掉一块（3.2 遗留）。
                // 3.4.1：标了色的行悬停要"提亮这个颜色"，不能渐成白色（那样颜色就串掉了）。
                UI.ColorTo((SolidColorBrush)_hover.Background,
                    string.IsNullOrEmpty(_n.color)
                        ? (pal.Dark ? pal.Hover : Color.FromArgb(0xC4, 0xFF, 0xFF, 0xFF))
                        : Brighten(CurBase(pal), 12), 160);
                _hover.BorderBrush = string.IsNullOrEmpty(_n.color)
                    ? UI.Edge(pal.Dark, 1.0)
                    : new SolidColorBrush(Color.FromArgb(FillEdge(pal), Palette.C(_n.color).R, Palette.C(_n.color).G, Palette.C(_n.color).B));
                // 4.1.26：三枚一起出现（颜色标记不再单独等 200ms），行尾那颗常态红点同时收起来
                // 4.2.0：不再硬切 —— 三枚淡入 160ms、常态红点淡出（顺序对调，看起来是"换位"而不是"闪"）
                ShowActions(true);
                ShowBadge(false);
                ShowSwatch(true);
                CheckHover(true);
            };
            MouseLeave += (_, _) =>
            {
                if (_owner.Dragging) return;
                UI.ColorTo((SolidColorBrush)_hover.Background, CurBase(pal), 160);
                _hover.BorderBrush = string.IsNullOrEmpty(_n.color)
                    ? UI.Edge(pal.Dark, pal.Dark ? 0.92 : 1.0)
                    : new SolidColorBrush(Color.FromArgb(FillEdge(pal), Palette.C(_n.color).R, Palette.C(_n.color).G, Palette.C(_n.color).B));
                ShowActions(false);
                ShowBadge(_n.hot);
                CheckHover(false);
                _hov.Stop();
                if (!_owner.TintPaletteOpenFor(this)) ShowSwatch(false);   // 色板还开着就先留着，收板时再淡回去
            };

            // 拖动排序的按下/移动/松手统一在 NoteList 上处理（行长什么样由 _owner 决定），
            // 这样行被"拎"到浮层里也不会丢事件。
            Paint();
        }

        internal Note Note => _n;

        /// <summary>3.6.0：色板贴着这颗迷你色点弹出来。</summary>
        internal FrameworkElement SwatchAnchor => _swatch;
        readonly Tap _expand;
        bool _expanded;
        void FitText()
        {
            double w=_copy.ActualWidth-8;
            if(w<4||_editing)return;
            var probe=UI.T(_n.text,15.5,Brushes.Black);
            probe.TextWrapping=TextWrapping.Wrap;
            probe.LineHeight=22;
            probe.LineStackingStrategy=LineStackingStrategy.BlockLineHeight;
            probe.Measure(new Size(w,double.PositiveInfinity));
            int lines=_owner.PreviewLines;
            bool more=probe.DesiredSize.Height>lines*22+1;
            _text.MaxHeight=more&&!_expanded?lines*22:double.PositiveInfinity;
            _expand.Visibility=more?Visibility.Visible:Visibility.Collapsed;
            // 4.1.26：长文本会多出一颗展开箭头，行尾那颗常态红点要给它让位，别压在箭头上
            _badge.Margin = new Thickness(0, 0, more ? 28 : 8, 0);
            _expand.ToolTip=_expanded?"收起":"展开全文";
            _expand.Child=UI.Icon(_expanded?Ico.Up:"M6 9l6 6 6-6",16,_pal.B(_pal.Blue),2);
        }

        /// <summary>3.6.0：迷你色点的淡入淡出（140ms，不打断手感）。</summary>
        internal void ShowSwatch(bool on)
        {
            if (_swatch == null) return;
            _swatch.IsHitTestVisible=on;
            _swatch.BeginAnimation(OpacityProperty, new DoubleAnimation(on ? 1 : 0,
                TimeSpan.FromMilliseconds(on ? 140 : 180)) { EasingFunction = UI.Ease });
        }

        /// <summary>4.2.0：行尾"颜色 / 重点 / 垃圾桶"三枚一起淡入淡出。
        /// 以前是 Opacity 直接写 0/1 的硬切，鼠标扫过一串计划时，三枚图标是"啪"地亮起又"啪"地消失；
        /// 现在按素日 2.0 的那套节奏：进 160ms、退 130ms（退出比进入快），
        /// 同时把 hit test 一起关掉 —— 淡出生效期间点不到看不见的按钮。</summary>
        internal void ShowActions(bool on)
        {
            if (_del == null) return;
            int ms = on ? UI.Dur.State : UI.Dur.PopOut;
            _del.IsHitTestVisible = on;
            _prio.IsHitTestVisible = on;
            UI.Anim(_del, OpacityProperty, on ? 1 : 0, ms, UI.Ease);
            UI.Anim(_prio, OpacityProperty, on ? 1 : 0, ms, UI.Ease);
        }

        /// <summary>4.2.0：行尾那颗常态红点也走淡入淡出，和上面的三枚对调 —— 看起来是"换位"，不是"闪一下"。</summary>
        internal void ShowBadge(bool on)
        {
            if (_badge == null) return;
            _badge.IsHitTestVisible = false;
            if (on) _badge.Visibility = Visibility.Visible;
            UI.Anim(_badge, OpacityProperty, on ? 1 : 0, on ? UI.Dur.State : UI.Dur.PopOut, UI.Ease);
        }

        /// <summary>迷你色点的样子：有颜色就画那颗实色圆片（兼做颜色指示灯），没颜色就是一圈空心环。
        /// 4.1.26：直径 16→14（和垃圾桶视觉大小对齐），描边 1.5；悬停时环的墨色提亮一档（on=悬停）。</summary>
        FrameworkElement BuildSwatchFace(bool on = false)
        {
            var face = new Grid { Width = 14, Height = 14, IsHitTestVisible = false };
            if (!string.IsNullOrEmpty(_n.color))
            {
                var c = Palette.C(_n.color);
                face.Children.Add(new Border
                {
                    Width = 14, Height = 14,
                    CornerRadius = new CornerRadius(7),
                    Background = new SolidColorBrush(c),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                });
                // 内圈一道很淡的高光，让这颗点看着还是玻璃上的一颗珠子
                face.Children.Add(new Border
                {
                    Width = 14, Height = 14,
                    CornerRadius = new CornerRadius(7),
                    BorderThickness = new Thickness(1),
                    BorderBrush = new SolidColorBrush(Color.FromArgb(0x66, 255, 255, 255)),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                });
            }
            else
            {
                _swRing = new Border
                {
                    Width = 14, Height = 14,
                    CornerRadius = new CornerRadius(7),
                    BorderThickness = new Thickness(1.5),
                    BorderBrush = new SolidColorBrush(InkSoft(on ? (byte)0xF0 : (_pal.Dark ? (byte)0x9A : (byte)0x66))),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                };
                face.Children.Add(_swRing);
            }
            return face;
        }

        /// <summary>3.5.0：这一条是不是在某个组里。整行右缩 14、左端露出那根发丝线。</summary>
        internal bool InGroup
        {
            // 3.8.3：竖线与缩进一起下线 —— 组内行和普通行左端齐平，
            // 归属只由组头（组名 + 0/N）表达。保留这个属性只为兼容旧调用点。
            set { }
        }

        /// <summary>3.4：记录时间的气泡（同一套玻璃提示样式，全应用统一）。</summary>
        static ToolTip BuildTip(Note n)
        {
            var t = n.Time;
            string s = t.HasValue
                ? "记录于 " + Stamp(t.Value)
                : "记录时间：这是旧版本留下的条目，没有时间记录";
            return new ToolTip { Content = s };
        }

        static string Stamp(DateTime d) =>
            d.Year == DateTime.Today.Year
                ? d.Month + "月" + d.Day + "日 " + d.ToString("HH:mm")
                : d.Year + "年" + d.Month + "月" + d.Day + "日 " + d.ToString("HH:mm");

        /// <summary>3.4：选中态（框选 / Shift 点选 / 右键都会走到这里）。</summary>
        internal void SetSelected(bool on)
        {
            if (_selRing == null) return;
            _selRing.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            // 4.1.1：选中就把色点常显 —— 悬停是鼠标的入口，选中是键盘的入口，
            // 两条入口通向同一个色板（ui-ux-pro-max "Hover vs Tap"：不许只靠 hover 表达操作）。
            if (on) ShowSwatch(true);
            if (on)
            {
                ShowActions(true);
                ShowBadge(false);
            }
            else if (!IsMouseOver)
            {
                // 3.5.2：取消选中时要把悬停才露出来的"重要/删除"一起收回去。
                // 以前这里只处理了"选中"，于是框选完全部再单击某一条之后，
                // 剩下的行虽然不再高亮，右侧那两个小按钮却一直亮着（看着像还选着）。
                ShowActions(false);
                ShowBadge(_n.hot);
                if (!_owner.TintPaletteOpenFor(this)) ShowSwatch(false);
            }
        }

        internal TranslateTransform Shift => _shift;

        /// <summary>取这张卡位置上的桌面颜色（均色），当作卡片透上来的那一层。</summary>
        void FrostWall()
        {
            // 3.3.15：亚克力色板下桌面根本不参与合成 —— 拖起来的卡也只取板子的颜色，
            // 否则一块实心板上飘着"带壁纸"的卡，等于又把桌面透回来了。
            if (Palette.Acrylic) { _frostAvg = _pal.Base; return; }
            var rect = Wallpaper.DeviceRectOf(this);
            if (rect.IsEmpty) { _frostAvg = _pal.Base; return; }
            var crop = Wallpaper.ToImageRect(rect, out BitmapSource wp);
            if (crop.IsEmpty || wp == null) { _frostAvg = _pal.Base; return; }
            var inside = Rect.Intersect(crop, new Rect(0, 0, wp.PixelWidth, wp.PixelHeight));
            if (inside.IsEmpty || inside.Width < crop.Width * 0.6 || inside.Height < crop.Height * 0.6)
            {
                _frostAvg = _pal.Base;
                return;
            }
            _frostAvg = Wallpaper.AverageColor(crop, wp, _pal.Base);
            _frostLuma = (0.114 * _frostAvg.B + 0.587 * _frostAvg.G + 0.299 * _frostAvg.R) / 255.0;
        }

        /// <summary>卡片正在被拖：位置变了就重新取一次桌面均色（隔帧做，别每帧重算）。</summary>
        internal void RefreshFrost()
        {
            if (++_frostTick % 3 != 0) return;
            FrostWall();
        }

        /// <summary>被拎起来时换成"卡片"外观：一块颜色均匀的玻璃 + 一圈亮边。</summary>
        internal void HoverSurface(bool on)
        {
            if (on)
            {
                bool dk = _pal.Dark;
                double t = Math.Clamp(Palette.CardAlpha, 0, 100) / 100.0;
                FrostWall();

                // 3.3.5：抬起来的卡是一块"整色"的玻璃 —— 桌面颜色取均色后和行底色混合，
                // 不再把壁纸按位置贴进卡片（贴图在卡面上是东一块西一块，就是"色彩不均匀"）。
                // t=0 → 和普通行一样的实心卡；t=1 → 桌面颜色明显透上来的一层薄玻璃。
                double mix = 0.90 * t;
                var cb0 = CurBase(_pal);      // 3.4.1：标了色的行被拎起来也要带着它自己的颜色
                byte Mx(byte a, byte b) => (byte)Math.Round(a + (b - a) * mix);
                byte cr = Mx(cb0.R, _frostAvg.R);
                byte cg = Mx(cb0.G, _frostAvg.G);
                byte cb = Mx(cb0.B, _frostAvg.B);
                // 浅色主题下把桌面色往白里提一点，再往冷灰偏一点：
                // 抬起来的卡和旁边纯白的实心行分开，一眼看得出"这张卡在被拖着"
                if (!dk)
                {
                    cr = (byte)Math.Min(255, (cr + 22) * 0.86 + 0xE4 * 0.14);
                    cg = (byte)Math.Min(255, (cg + 20) * 0.86 + 0xEC * 0.14);
                    cb = (byte)Math.Min(255, (cb + 16) * 0.86 + 0xF7 * 0.14);
                }
                else
                {
                    cr = (byte)(cr * 0.88 + 0x1A * 0.12);
                    cg = (byte)(cg * 0.88 + 0x23 * 0.12);
                    cb = (byte)(cb * 0.88 + 0x3A * 0.12);
                }
                // 卡面自身的不透明度：0 → 0xF2（不透，和行一样实），100 → 0x86（能看见桌面）
                // 4.1.3：配方搬进 GlassSpec.DragBody / DragEdge，别再在渲染函数里现写系数
                byte bodyA = GlassSpec.DragBody(_pal, t);
                _hover.Background = new SolidColorBrush(Color.FromArgb(bodyA, cr, cg, cb));
                // 亮边：拉起来就是一个"被光照到"的边，随卡片通透度一起变亮
                _hover.BorderBrush = new SolidColorBrush(Color.FromArgb(
                    GlassSpec.DragEdge(_pal, t), 0xFF, 0xFF, 0xFF));
                _hover.BorderThickness = new Thickness(GlassSpec.DragEdgeThickness);

                // 卡面颜色偏深时字翻白（浅色主题贴在深色桌面上就是这种情况）
                double cardLuma = (0.114 * cb + 0.587 * cg + 0.299 * cr) / 255.0;
                bool lightText = cardLuma < 0.58;
                _text.Foreground = lightText ? Brushes.White : new SolidColorBrush(_pal.Ink);
                _edit.Foreground = _text.Foreground;
                _check.BorderBrush = lightText
                    ? new SolidColorBrush(Color.FromArgb(0xFF, 0xEC, 0xF5, 0xFF))
                    : new SolidColorBrush(Color.FromArgb(0xFF, 0x4E, 0x7F, 0xC8));
                _del.Opacity = 1; _del.IsHitTestVisible=true;
                _prio.Opacity = 1;
                ShowBadge(false);
            }
            else
            {
                _hover.Background = new SolidColorBrush(CurBase(_pal));
                _hover.BorderBrush = string.IsNullOrEmpty(_n.color)
                    ? UI.Edge(_pal.Dark, _pal.Dark ? 0.92 : 1.0)
                    : new SolidColorBrush(Color.FromArgb(FillEdge(_pal), Palette.C(_n.color).R, Palette.C(_n.color).G, Palette.C(_n.color).B));
                _hover.BorderThickness = new Thickness(_pal.Dark ? 1.2 : 1.3);
                _text.Foreground = new SolidColorBrush(_pal.Ink);
                _edit.Foreground = new SolidColorBrush(_pal.Ink);
                Paint();
                _del.Opacity = 0; _del.IsHitTestVisible=false;
                _prio.Opacity = 0;
                ShowBadge(_n.hot);
            }
        }

        internal void CardEffect(bool on)
        {
            // 抬起来的这张卡每帧都在动：先栅格化一次再平移，否则每帧重算 18px 阴影会明显掉帧
            CacheMode = on ? new BitmapCache() : null;
            Effect = on
                ? new DropShadowEffect
                {
                    BlurRadius = 24, ShadowDepth = 7, Direction = 270, Opacity = _pal.Dark ? .34 : .26,
                    Color = Color.FromRgb(0x0B, 0x12, 0x20),
                }
                : null;
        }

        internal void ClearLift()
        {
            LiftScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            LiftScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            LiftScale.ScaleX = 1;
            LiftScale.ScaleY = 1;
            LiftRot.BeginAnimation(RotateTransform.AngleProperty, null);
            LiftRot.Angle = 0;
        }

        /// <summary>落地时轻轻"按"一下再弹回，手感上像卡片落定了。</summary>
        internal void Pop()
        {
            var a = new DoubleAnimation(.985, TimeSpan.FromMilliseconds(85))
            {
                EasingFunction = UI.EaseSoft,
                AutoReverse = true,
            };
            _pop.BeginAnimation(ScaleTransform.ScaleXProperty, a);
            _pop.BeginAnimation(ScaleTransform.ScaleYProperty, a.Clone());
        }

        /// <summary>按在按钮、输入框上时不要启动拖动排序。</summary>
        static bool HitControl(DependencyObject d)
        {
            while (d != null)
            {
                if (d is Tap || d is System.Windows.Controls.Primitives.TextBoxBase) return true;
                if (d is Row) return false;
                d = d is Visual or System.Windows.Media.Media3D.Visual3D
                    ? VisualTreeHelper.GetParent(d)
                    : LogicalTreeHelper.GetParent(d);
            }
            return false;
        }

        /// <summary>4.1.26：重点标记的样子 —— 一颗 10 DIP 的空心细环（中间镂空、只有一道 1.5px 边）。
        /// 比颜色环（14）小一号；标了重点就画成红色。上一版是一面 16 的旗子，用户要求回到"小圆点"。</summary>
        FrameworkElement BuildMark(bool on = false)
        {
            var holder = new Grid { Width = 16, Height = 16, IsHitTestVisible = false };
            holder.Children.Add(Ring(10, _n.hot ? HotRed() : InkSoft(on ? (byte)0xF0 : (byte)0x9A), 1.4));
            return holder;
        }

        /// <summary>4.1.26：已标重点的行在常态下贴行尾的那颗小红点（同样 10 DIP 空心细环）。</summary>
        System.Windows.Shapes.Ellipse BadgeRing() => Ring(10, HotRed(), 1.4);

        /// <summary>副墨色（带透明度）：颜色环、重点点这些"轻"图标共用同一个色，避免圆点比环还亮。</summary>
        Color InkSoft(byte alpha) => Color.FromArgb(alpha, _pal.Ink.R, _pal.Ink.G, _pal.Ink.B);

        System.Windows.Shapes.Ellipse Ring(double d, Color c, double w) => new()
        {
            Width = d,
            Height = d,
            Stroke = new SolidColorBrush(c),
            StrokeThickness = w,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };

        /// <summary>重点标记的红：深色底用亮一点的红（压在墨黑上不发脏），浅色底用正红。</summary>
        Color HotRed() => _pal.Dark ? Color.FromRgb(0xFF, 0x5F, 0x52) : Color.FromRgb(0xDC, 0x35, 0x25);

        /// <summary>4.2.0：鼠标进到这一行，勾选圈往强调蓝靠一半（素日 2.0 的 .row:hover .check）。
        /// 只改颜色、不改粗细，圈不会因为悬停而"胀"一格；已完成的圈保持实心蓝，不动。</summary>
        void CheckHover(bool on)
        {
            if (_n.done || _check?.BorderBrush is not SolidColorBrush b || b.IsFrozen) return;
            var baseC = new SolidColorBrush(_pal.CheckRing).Color;
            var accent = _pal.Blue;
            Color target = on
                ? Color.FromArgb(baseC.A,
                    (byte)((baseC.R + accent.R) / 2), (byte)((baseC.G + accent.G) / 2), (byte)((baseC.B + accent.B) / 2))
                : baseC;
            UI.ColorTo(b, target, 130);
        }

        void Paint()
        {
            if (_n.done)
            {
                _check.Background = new LinearGradientBrush(
                    _pal.CheckFrom, _pal.CheckTo, new Point(0.2, 0), new Point(0.8, 1)) { StartPoint = new Point(.2, 0), EndPoint = new Point(.8, 1) };
                _check.BorderThickness = new Thickness(0);
                _check.Effect = null;
                _check.Child = UI.Icon(Ico.Check, 14, new SolidColorBrush(_pal.OnCheck), 2.5);
                _check.Opacity = .92;
                _text.TextDecorations = TextDecorations.Strikethrough;
                _text.Opacity=.76;
            }
            else
            {
                _check.Background = Brushes.Transparent;
                _check.BorderThickness = new Thickness(1.6);
                // 勾选圈：深色是"会发光的青圈"（概念图方向二），浅色是一圈干净的蓝灰细线（方向一，不发光）
                _check.BorderBrush = new SolidColorBrush(_pal.CheckRing);
                // 3.3.3：圈上不能再挂 DropShadowEffect。效果是画在"控件自己的矩形"里的，
                // 那个 20×20 的方形发光底会在胶囊左端铺出一块边缘笔直的亮斑，
                // 看着就像圆点被折进了一张矩形纸里 —— 这正是"圆形按钮被折叠了一部分"的来源。
                // 方向二那颗圈本身就是一道干净的冷青细线，不需要发光。
                _check.Effect = null;
                _check.Child = null;
                _check.Opacity = 1;
                _text.TextDecorations = null;
                _text.Opacity = 1;
            }
            var fill = ColorFillBase(_pal, _n, _pillBase);
            _fillBase = fill;
            bool tinted = !string.IsNullOrEmpty(_n.color);
            _hover.Background = new SolidColorBrush(fill);
            _hover.BorderBrush = tinted
                ? new SolidColorBrush(Color.FromArgb(FillEdge(_pal), Palette.C(_n.color).R, Palette.C(_n.color).G, Palette.C(_n.color).B))
                : UI.Edge(_pal.Dark, _pal.Dark ? 0.92 : 1.0);
            _text.Text = _n.text;

            // 3.4.1：那根 4px 色条不再显示（颜色由整行底色承担）
            _tag.Visibility = Visibility.Collapsed;
        }

        /// <summary>
        /// 3.4.1：整条计划的底色。标了色 = 整行被这个颜色涂满：
        /// 浅色是"白胶囊里掺一份淡彩"（仍是最深的墨字，读得清），
        /// 深色是"一层带色玻璃"（白字不变，和别的行同一个字色）。
        /// </summary>
        static Color ColorFillBase(Palette pal, Note n, Color plain)
        {
            if (n == null || string.IsNullOrEmpty(n.color)) return plain;
            var c = Palette.C(n.color);
            if (pal.Dark)
            {
                // 颜色和深底混一层，避免整行变成一块高饱和色块；
                // 半透明，玻璃的质感还在，但一眼就是"这条被标了色"。
                byte r = (byte)Math.Round(c.R * 0.86 + 0x10 * 0.14);
                byte g = (byte)Math.Round(c.G * 0.86 + 0x14 * 0.14);
                byte b = (byte)Math.Round(c.B * 0.86 + 0x20 * 0.14);
                return Color.FromArgb(0x7C, r, g, b);
            }
            var b0 = pal.Dark ? Color.FromRgb(0x05, 0x09, 0x1C) : Color.FromRgb(0xFA, 0xFC, 0xFF);
            byte r2 = (byte)Math.Round(b0.R * 0.58 + c.R * 0.42);
            byte g2 = (byte)Math.Round(b0.G * 0.58 + c.G * 0.42);
            byte b2 = (byte)Math.Round(b0.B * 0.58 + c.B * 0.42);
            return Color.FromArgb(0xD6, r2, g2, b2);
        }

        static byte FillEdge(Palette pal) => pal.Dark ? (byte)0x88 : (byte)0x66;

        /// <summary>把颜色往白里提一档（悬停提亮用），透明度不动。</summary>
        static Color Brighten(Color c, int by) => Color.FromArgb(
            c.A,
            (byte)Math.Min(255, c.R + by),
            (byte)Math.Min(255, c.G + by),
            (byte)Math.Min(255, c.B + by));

        /// <summary>当前这条计划的"静止底色"（没标色 = 原来的胶囊底色）。</summary>
        Color CurBase(Palette pal) => string.IsNullOrEmpty(_n.color) ? _pillBase : _fillBase;

        void ToggleDone()
        {
            _n.done = !_n.done;
            Paint(); _check.Pulse();
            _owner._persist();_owner._onChanged?.Invoke();
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
            t.Tick += (_, _) => { t.Stop(); if(IsLoaded && !_owner.Dragging && _owner._editingRow==null && _owner.Items.Contains(_n))_owner.Rebuild(); };
            t.Start();
        }

        /// <summary>
        /// 进入编辑。caret 为 null 时全选（双击 / F2 的老手感）；
        /// 传了点击位置就把光标落在那个字上 —— 单击改字时用这条。
        /// </summary>
        /// <summary>
        /// 3.5.3：从小窗"改文字"进来时用 —— 光标直接落在文字末尾。
        /// 以前按"行内 40% 宽处"当作点击点，短句会落在第 1、2 个字之间，接着打字反而插在中间。
        /// </summary>
        internal void BeginEditTail()
        {
            BeginEdit(null);           // 会先全选
            if (!_editing) return;
            FocusEditTail();
        }

        /// <summary>把光标放到文字末尾并让编辑框吃键盘（激活主窗之后补焦点也走这里）。</summary>
        internal void FocusEditTail()
        {
            _edit.Focus();
            _edit.CaretIndex = _edit.Text.Length;
            _edit.SelectionLength = 0;
        }

        /// <summary>按列表坐标点进来改字（点在行的空隙里时用，光标仍落在点的那一处）。</summary>
        internal void BeginEditFrom(Point pInPanel)
        {
            BeginEdit(_owner._panel.TranslatePoint(pInPanel, this));
        }

        /// <summary>
        /// caret（行内坐标）为 null 时全选（双击 / F2 的老手感）；
        /// 传了点击位置就把光标落在那个字上 —— 单击改字时用这条。
        /// </summary>
        void BeginEdit(Point? caret = null)
        {
            if (_editing) return;
            // 同一时间只留一个编辑框：别的行还在改就先把它落地
            if (_owner._editingRow != null && _owner._editingRow != this) _owner._editingRow.CommitEdit();
            _owner._editingRow = this;
            _editing = true; _expand.Visibility=Visibility.Collapsed;
            _edit.Text = _n.text;
            _edit.Visibility = Visibility.Visible;
            _text.Visibility = Visibility.Collapsed;
            _edit.Focus();
            if (caret == null)
            {
                _edit.SelectAll();
                return;
            }
            // 文本框刚显示出来还没有布局，等这一轮布局做完再按坐标取字位
            var pRow = caret.Value;
            _edit.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!_editing) return;
                int idx = CaretIndexAt(pRow);
                _edit.CaretIndex = idx;
                _edit.SelectionLength = 0;
            }), System.Windows.Threading.DispatcherPriority.Loaded);
        }

        /// <summary>
        /// 把行内坐标换算成编辑器里的光标位置。
        /// 注意末尾那一格：点最后一个字右侧时，WPF 的坐标吸附会返回"倒数第二个字后面"
        /// （index = 字数-1），看起来就是"光标少走一格"。这里显式判断最后一个字的
        /// 前后沿，落在它右半格或更靠右，就给到最后一位。
        /// </summary>
        int CaretIndexAt(Point pRow)
        {
            var p = TranslatePoint(pRow, _edit);   // 行坐标 → 编辑器坐标（此时布局已就绪）
            int n = _edit.Text.Length;
            if (n == 0) return 0;
            try
            {
                var lead = _edit.GetRectFromCharacterIndex(n - 1, false);   // 最后一个字的前沿
                var trail = _edit.GetRectFromCharacterIndex(n - 1, true);   // 最后一个字的后沿
                if (p.X >= (lead.Left + trail.Left) / 2) return n;
                int idx = _edit.GetCharacterIndexFromPoint(p, true);
                if (idx < 0) return n;
                return Math.Min(idx, n);
            }
            catch
            {
                int idx = _edit.GetCharacterIndexFromPoint(p, true);
                if (idx < 0) idx = n;
                return Math.Min(idx, n);
            }
        }

        void Commit()
        {
            if (!_editing) return;
            _editing = false;
            if (_owner._editingRow == this) _owner._editingRow = null;
            var v = (_edit.Text ?? "").Trim();
            if (v.Length > 0) _n.text = v;
            _edit.Visibility = Visibility.Collapsed;
            _text.Visibility = Visibility.Visible;
            Paint(); FitText();
            _owner._persist();
        }
    }

    /// <summary>
    /// 3.4：列表的外壳（做整行取整的那种宿主）。
    /// 它单独成一个类型，是因为窗口级的"按住空白拖窗口"要能认出它 ——
    /// 否则在这圈空白上拉框选，窗口会跟着鼠标一起跑。
    /// </summary>
    internal sealed class NoteHost : Grid
    {
        internal NoteList Owner;

        protected override Size MeasureOverride(Size avail)
        {
            // 3.4.2：布局每次来问"你有多少空间"，就顺手把这个真实高度交给列表去取整行 ——
            // 列表高度和当前窗口严丝合缝，不会再出现"列表比格子高、被父级裁掉半行"。
            if (Owner != null && !double.IsNaN(avail.Height) && !double.IsInfinity(avail.Height))
            {
                Owner._slot = avail.Height;
                Owner.FitTo(avail.Height);
            }
            return base.MeasureOverride(avail);
        }
    }
}

// 4.1.9：DropTarget（垃圾桶命中判定）随拖动删除一起下线
