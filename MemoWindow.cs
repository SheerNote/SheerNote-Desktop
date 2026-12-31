using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace SheerNote;

/// <summary>随手记独立窗口。</summary>
public sealed class MemoWindow : GlassWindow
{
    readonly AppHost _app;
    NoteList _list;
    TextBlock _count, _title;
    Grid _titleHost;            // 3.4：标题 + 就地改名用的输入框
    TextBox _titleEdit;
    Tap _foldTap, _lock, _pin;
    Grid _notesHost, _formShell, _toolsGrid;
    // 4.1.23：抽屉那套（抽屉层、胶囊、热区、EntryReveal）整体下线 —— 底部「记一条…」回到原版常驻。
    double _expandedH = 364;
    bool _lastCompact;

    public MemoWindow(AppHost app, Store store, Palette pal) : base(store, "memo", pal)
    {
        _app = app;
        _app.EnableKeys(this);
        DesignW = 208;
        DesignH = 150;
        MinW = 132;
        MinH = 40;
        Radius = 26;
        Title = "清笺 SheerNote · " + MemoName;
        PadL = 18; PadT = 12; PadR = 18; PadB = 14;

        ApplyPalette(pal);

        PreviewMouseDown += (_, e) =>
        {
            if (e.OriginalSource is DependencyObject src0)
            {
                // 单击改字：点到编辑器外面的地方，先把正在改的那条落地
                _list?.CommitEditingOutside(src0);
                // 3.8.0：鼠标框选删掉了 —— 行间缝 / 行下沿留白按下不再起框选（只落编辑，不选东西）
                _ = src0;
            }
        };

        Loaded += (_, _) =>
        {
            RestoreBoundsFrom(Store.Data.memoBounds, 364, 364, false);
            _expandedH = Store.Data.memoCompact ? Store.Data.memoExpandedHeight : Height;
            ApplyCompact(false);
            ApplyMode();
            RefreshGlass();
        };

        // 3.3.3：这里原来写的是 Store.Data.memoCompact != IsCompact —— IsCompact 本身就是读这个字段，
        // 条件永远为假，属于空转。改成记住上一次的状态，外部改数据时才补一次排版。
        Store.Changed += () => { if (_lastCompact != Store.Data.memoCompact) ApplyCompact(false); };

        // 3.3.16：Show() 之前先按存档尺寸定死窗口 ——
        // 不设宽度高度时，WPF 会先按"内容想要的尺寸"（这里 600 多高）出第一帧，
        // 然后 Loaded 里才缩回存档的 320：第一次点随手记就会"放大闪一下"。
        // 折叠态直接按折叠尺寸出图，免得先撑开再收回。
        PreSizeFrom(Store.Data.memoBounds, 364, 364);
        if (Store.Data.memoCompact) Height = 74;

        // 4.2.2：内容层入场 —— 淡入 + 自下方 8px 托上来（190ms 弹性），跟资料库、计划管理同一套。
        // 玻璃底色那层不动：它按窗口真实位置取壁纸，缩它会让底下的桌面一起动。
        IsVisibleChanged += (_, _) => { if (IsVisible) UI.RiseIn(Body, 8); };
    }

    bool _closing;
    bool _foldAnimReady;

    /// <summary>4.2.2：点 × / Esc 关窗先让内容层淡下去（130ms）再真的 Hide，不再"啪一下没了"。</summary>
    internal void SoftHide()
    {
        if (_closing || !IsVisible) return;
        _closing = true;
        UI.RiseOut(Body, () => { _closing = false; Hide(); });
    }

    public bool IsCompact => Store.Data.memoCompact;

    /// <summary>3.4：对外名字（空 = 默认"随手记"）。窗口标题、标题条、主窗口入口都用它。</summary>
    internal string MemoName =>
        string.IsNullOrWhiteSpace(Store.Data.memoTitle) ? "随手记" : Store.Data.memoTitle.Trim();

    /// <summary>名字变了以后把窗口标题和标题条重画一遍（设置面板 / 就地改名都会调）。</summary>
    public void ApplyName()
    {
        if (_title != null) _title.Text = MemoName;
        if (_titleEdit != null && !_titleEdit.IsVisible) _titleEdit.Text = MemoName;
        Title = "清笺 SheerNote · " + MemoName;
    }

    void BeginRename()
    {
        if (_titleEdit == null || IsCompact) return;
        _titleEdit.Text = MemoName;
        _title.Visibility = Visibility.Collapsed;
        _titleEdit.Visibility = Visibility.Visible;
        _titleEdit.Focus();
        _titleEdit.SelectAll();
    }

    void CancelRename()
    {
        if (_titleEdit == null) return;
        _titleEdit.Visibility = Visibility.Collapsed;
        _title.Visibility = Visibility.Visible;
        _list?.Focus();
    }

    void CommitRename()
    {
        if (_titleEdit == null) return;
        var v = (_titleEdit.Text ?? "").Trim();
        if (v.Length > 12) v = v.Substring(0, 12);
        Store.Data.memoTitle = string.IsNullOrWhiteSpace(v) ? null : v;
        _titleEdit.Visibility = Visibility.Collapsed;
        _title.Visibility = Visibility.Visible;
        ApplyName();
        Persist();
        _app.RefreshMemoName();
    }

    public void ApplyPalette(Palette p)
    {
        Pal = p;
        BuildUI();
        RefreshGlass();
    }

    void BuildUI()
    {
        Body.Children.Clear();

        var rows = new Grid();
        rows.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        rows.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        rows.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var tools = BuildTools();
        rows.Children.Add(tools);
        Grid.SetRow(tools, 0);

        _list = new NoteList(Pal, "把灵感记在这里", 32768, Persist) { Margin = new Thickness(-6, 0, -6, 0) };
        _list.Data = Store.Data;      // 3.4：编组元信息
        _list.OnChanged = ()=>{UpdateCount();};
        // 3.4.7：随手记里也能右键标色 —— 同样叫出"重点标记"小窗，绑到这张列表上
        _list.MarkRequested += l => _app.OpenMark(l);
        _list.SetItems(Store.Data.notes);
        // 3.3.26：同样只露整行，避免最后一行被切一半
        _notesHost = _list.RowSnapHost();
        // 4.1.23：底部又有了常驻的输入行，记事铺回它原来的位置，不再吃 Body 的底部内边距
        _notesHost.Margin = new Thickness(0, 0, 0, 0);
        rows.Children.Add(_notesHost);
        Grid.SetRow(_notesHost, 1);

        var form = BuildForm();
        rows.Children.Add(form);
        Grid.SetRow(form, 2);

        Body.Children.Add(rows);

        // 窗口级浮层：拖动排序时抬起的那张卡片画在这一层，不会被列表裁掉
        var overlay = new Canvas { IsHitTestVisible = false };
        Body.Children.Add(overlay);
        _list.Overlay = overlay;

        // 3.3.3：随手记不再自带设置面板。通透度/模糊/拖动卡片/面板透明度/深浅色
        // 都归主窗口那颗齿轮管，一次改、整窗（含随手记）一起变。
        UpdateCount();
        ApplyCompactVisual();
    }

    FrameworkElement BuildTools()
    {
        // 3.3.3：这一排是"标题 + 计数 + 折叠 + 锁定 + 置顶 + 关闭"，
        // 宽度按窄窗（300 DIP）算过：标题最宽 62 + 计数 30 + 折叠 24 + 三颗 26 = 194，
        // 加上两侧 18 的内边距仍在窗内。折叠态再缩一档，保证最后一颗 × 不被切掉。
        var tools = new Grid { Height = IsCompact ? 28 : 40, Margin = new Thickness(0, 0, 0, 6), Background = Brushes.Transparent };
        _toolsGrid = tools;
        tools.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        tools.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        tools.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        tools.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        for (int i = 0; i < 4; i++) tools.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        _title = UI.T(MemoName, 19, new SolidColorBrush(Pal.Ink), 600);
        _title.VerticalAlignment = VerticalAlignment.Center;
        _title.Margin = new Thickness(0);
        _title.TextTrimming = TextTrimming.CharacterEllipsis;
        _title.Cursor = Cursors.IBeam;
        _title.ToolTip = "双击可以改这个名字";

        // 3.4：标题可就地改名 —— 双击标题，原地变成输入框，回车落地、Esc 撤回。
        _titleEdit = new TextBox
        {
            Text = MemoName,
            MaxLength = 12,
            FontFamily = UI.UiFont,
            FontSize = 19,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Pal.Ink),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0, 0, 0, 1),
            BorderBrush = new SolidColorBrush(Pal.Blue),
            Padding = new Thickness(0, 0, 0, 1),
            CaretBrush = new SolidColorBrush(Pal.Ink),
            SelectionBrush = new SolidColorBrush(Pal.Blue),
            Visibility = Visibility.Collapsed,
            VerticalAlignment = VerticalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
        };
        _titleEdit.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { CommitRename(); e.Handled = true; }
            else if (e.Key == Key.Escape) { CancelRename(); e.Handled = true; }
        };
        _titleEdit.LostKeyboardFocus += (_, _) => { if (_titleEdit.IsVisible) CommitRename(); };

        _titleHost = new Grid { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0) };
        _titleHost.MaxWidth=111;
        _titleHost.Children.Add(_title);
        _titleHost.Children.Add(_titleEdit);
        tools.Children.Add(_titleHost);
        Grid.SetColumn(_titleHost, 0);

        _title.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ClickCount >= 2) { BeginRename(); e.Handled = true; }
        };

        _count = UI.T("0 / 0", 12, new SolidColorBrush(Pal.Ink));
        _count.VerticalAlignment = VerticalAlignment.Center;
        _count.Margin = new Thickness(7, 0, 0, 0);
        tools.Children.Add(_count);
        Grid.SetColumn(_count, 1);

        _foldTap = new Tap(TitleHover(), 6) { Width = 24, Height = 24, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0) };
        _foldTap.Child = UI.Icon(IsCompact ? "M6 9l6 6 6-6" : Ico.Up, 15, new SolidColorBrush(Pal.Ink), 1.7);
        _foldTap.Clicked += () =>
        {
            Store.Data.memoCompact = !Store.Data.memoCompact;
            ApplyCompact(true);
            Persist();
        };
        tools.Children.Add(_foldTap);
        Grid.SetColumn(_foldTap, 2);

        DockFeedback(tools,3);
        _lock = IconButton(Ico.Unlock, "锁定位置和大小", () =>
        {
            Store.Data.memoLock = !Store.Data.memoLock;
            SyncButtons();
            Persist();
        });
        _pin = IconButton(Ico.Pin, "临时置顶", () =>
        {
            var d = Store.Data;
            if (d.memoMode != "top") d.memoPrevious = d.memoMode ?? "normal";
            d.memoMode = d.memoMode == "top" ? (string.IsNullOrEmpty(d.memoPrevious) ? "normal" : d.memoPrevious) : "top";
            ApplyMode();
            Persist();
        });
        // 3.3.3：原来是"—"（收起到托盘），用户要求改成"×"：这一颗就是"关掉随手记"。
        var close = IconButton(Ico.Close, "关掉随手记", () => { _app.HideMarkFor(_list); Persist(); SoftHide(); });
        close.SetHover(Pal.Dark ? Color.FromArgb(0x26, 0xFF, 0x5F, 0x52) : Color.FromArgb(0x18, 0xDC, 0x35, 0x25));

        int col = 4;
        foreach (var b in new[] { IconButton(Ico.Search,"查找、回收站与备份  Ctrl+F",()=>_app.OpenLibrary(0)), _lock, _pin, close })
        {
            tools.Children.Add(b);
            Grid.SetColumn(b, col++);
        }

        tools.MouseLeftButtonDown += (_, e) =>
        {
            // 在标题输入框里按下不算"拖窗口"
            if (e.OriginalSource is TextBox) return;
            BeginDrag(e);
        };
        var border = new Border
        {
            Child = tools,
            BorderThickness = new Thickness(0, 0, 0, 1),
            BorderBrush = new SolidColorBrush(Pal.Line),
            Padding = new Thickness(0, 0, 0, 7),
            Margin = new Thickness(0, 0, 0, 8),
        };
        if (IsCompact)
        {
            border.BorderThickness = new Thickness(0);
            border.Padding = new Thickness(0);
            border.Margin = new Thickness(0);
        }
        return border;
    }

    /// <summary>4.2.1：和主窗口标题栏同一套手感 —— 软圆角方底（26px 盒 radius 8）、
    /// 深色底 0x22 白 / 浅色底 0x12 黑、130ms 渐入、按压缩放自动分级（.92）、悬停微鼓 1.05。</summary>
    Color TitleHover() => Pal.Dark ? Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x12, 0x00, 0x00, 0x00);

    Tap IconButton(string icon, string tip, Action click)
    {
        var b = new Tap(TitleHover(), 8)
        {
            Width = 26,
            Height = 26,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(1, 0, 1, 0),
            ToolTip = tip,
        };
        // 和主窗口头部同一套墨色，不再有的一颗蓝一颗灰
        b.Child = UI.Icon(icon, 16, new SolidColorBrush(Pal.Ink), 1.7);
        b.Clicked += click;
        return b;
    }

    TextBox _entry;
    internal void ReloadData()
    {
        _list.Data=Store.Data;_list.ClearSel();
        _list.SetItems(Store.Data.notes); UpdateCount(); ApplyName();
        Store.Data.drafts.TryGetValue("memo",out var draft);
        if(_entry.Text!=(draft??""))_entry.Text=draft??"";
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
        var input = new TextBox
        {
            FontFamily = UI.UiFont,
            FontSize = 15,
            Foreground = new SolidColorBrush(Pal.Ink),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(0),
            CaretBrush = new SolidColorBrush(Pal.Ink),
            SelectionBrush = new SolidColorBrush(Pal.Blue),
            MaxLength=32768,
            VerticalContentAlignment = VerticalAlignment.Center,
            Name = "memoInput",
        };
        var ph = UI.T("记一条…", 15, Pal.B(Palette.Mix(Pal.Ink,Pal.Muted,.58)));
        ph.VerticalAlignment = VerticalAlignment.Center;
        ph.IsHitTestVisible = false;
        host.Children.Add(input);
        host.Children.Add(ph);
        inner.Children.Add(host);
        Grid.SetColumn(host, 1);

        var enter = new Tap(TitleHover(), 7) { Width = 22, Height = 28, VerticalAlignment = VerticalAlignment.Center, ToolTip = "添加随手记（Enter）" };
        enter.Child = UI.Icon(Ico.Enter, 16, new SolidColorBrush(Pal.Ink), 1.7);
        enter.Clicked += () => AddLines(new[] { input.Text });
        inner.Children.Add(enter);
        Grid.SetColumn(enter, 2);

        var shell = new NoDragBorder
        {
            MinHeight = 44,
            CornerRadius = new CornerRadius(22),
            BorderThickness = new Thickness(1),
            BorderBrush = UI.Edge(Pal.Dark,Pal.Dark?.85:1.0),
            Background = Pal.Pill(0x1C),
            Padding = new Thickness(12,4,9,4),
            Child = inner,
            Margin = new Thickness(0, 0, 0, 0),
        };
        // 4.1.23：回到原版常驻 —— 普通的一行布局，一直在、一直能点（同主窗）
        double hIn = 0;
        try { if (_list != null) hIn = _list.Margin.Left; } catch { }
        shell.Margin = new Thickness(hIn, 0, hIn, 0);
        _formShell = new Grid { Margin = new Thickness(0, 8, 0, 0) };
        _formShell.Background = new SolidColorBrush(Colors.Transparent);
        _formShell.Children.Add(shell);
        input.TextChanged += (_, _) => ph.Visibility = string.IsNullOrEmpty(input.Text) ? Visibility.Visible : Visibility.Collapsed;
        // 3.3.5：输入框聚焦不再描蓝边（和主窗口"添加计划"同一个决定），任何时候都是一条淡边
        _entry=input;
        Writing.Setup(input,shell,enter,Pal,"记一条",()=>AddLines(new[]{input.Text}));
        if(Store.Data.drafts.TryGetValue("memo",out var draft))input.Text=draft;
        input.CaretIndex=input.Text.Length;
        input.TextChanged+=(_,_)=>{if(ReferenceEquals(input,_entry))Store.Draft("memo",input.Text);};
        input.PreviewKeyDown += (_, e) =>
        {
            if(e.Key==Key.V && Keyboard.Modifiers==(ModifierKeys.Control|ModifierKeys.Shift))
            {
                var clip = Clipboard.ContainsText() ? Clipboard.GetText() : null;
                if (clip != null && (clip.Contains("\n") || clip.Contains("\r")) && string.IsNullOrEmpty(input.Text))
                {
                    AddLines(clip.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None));
                    e.Handled = true;
                }
            }
        };


        return _formShell;
    }

    void UpdateCount()
    {
        if (_count == null) return;
        int done = 0;
        foreach (var n in Store.Data.notes) if (n.done) done++;
        _count.Text = done + " / " + Store.Data.notes.Count;
    }

    void Persist()
    {
        Store.Touch();
        UpdateCount();
    }

    void AddLines(string[] lines)
    {
        var added = 0;
        foreach (var raw in lines)
        {
            var t = (raw ?? "").Trim();
            if (t.Length == 0) continue;
            Store.Data.notes.Insert(added, new Note(t));
            added++;
        }
        if (added == 0) return;
        Persist();
        _list?.SetItems(Store.Data.notes);
        _list.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ContextIdle,new Action(()=>_list?.ScrollToTop()));

        _entry.Clear();
        _entry.Focus();
    }

    void ApplyCompact(bool persistSize)
    {
        ApplyCompactVisual();

        if (Store.Data.memoCompact)
        {
            if (Height >= 160) Store.Data.memoExpandedHeight=_expandedH=Height;
            // 3.3.3：折叠后是一条标题条。这里不能只改 Height —— 窗口内容是按 DesignH 等比缩放的，
            // DesignH 留在 150 时，一条 60 高的窗会把整块内容压成 0.3 倍，字和图标都缩成一条残影
            // （用户图 2 的"设计有问题"就是这个）。所以折叠时连 DesignH 一起改到刚好装下一排：
            // 玻璃本体 = 74 - 上下阴影 28 = 46 → 上 8 + 一排 28 + 下 10。
            Height = 74;
        }
        else
        {
            if (Height < 120) Height = Math.Min(SystemParameters.WorkArea.Height, Math.Max(160, _expandedH));
        }
        Rezoom();
        if (persistSize) PersistBounds();
    }

    void ApplyCompactVisual()
    {
        bool compact = Store.Data.memoCompact;
        _lastCompact = compact;
        if (_notesHost != null) _notesHost.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        if (_formShell != null) _formShell.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        // 折叠态：标题收到 15px、计数让位（窄窗里最容易被挤掉的就是右端那颗 ×）
        if (_title != null)
        {
            _title.FontSize = compact ? 15 : 19;
            _title.Margin = new Thickness(compact ? 3 : 4, 0, 0, 0);
        }
        if (_count != null) _count.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        if (_toolsGrid != null) _toolsGrid.Height = compact ? 28 : 40;
        // 折叠/展开各自一套"设计尺寸"，让 ScaleLayer 永远按 1:1 画，内容不再被压扁
        DesignH = compact ? 46 : 150;
        if (Body != null) Body.Margin = new Thickness(PadL, compact ? 8 : PadT, PadR, compact ? 10 : PadB);
        if (_foldTap != null)
        {
            // 4.2.2：折叠箭头改成"转过去"而不是"换一个图标" —— 同一支 ^ 转 180° 就是 v，
            // 260ms 一路转过去（素日 2.0 的 fold 时长），点下去能看见它随窗一起收。
            var icon = UI.Icon(Ico.Up, 15, new SolidColorBrush(Pal.Ink), 1.7);
            icon.RenderTransformOrigin = new Point(.5, .5);
            var rt = new RotateTransform(compact ? 180 : 0);
            icon.RenderTransform = rt;
            _foldTap.Child = icon;
            if (_foldAnimReady)
            {
                rt.Angle = compact ? 0 : 180;
                if (UI.MotionOn)
                    rt.BeginAnimation(RotateTransform.AngleProperty,
                        new DoubleAnimation(compact ? 180 : 0, TimeSpan.FromMilliseconds(UI.Dur.FoldIn)) { EasingFunction = UI.EaseSoft });
                else { rt.Angle = compact ? 180 : 0; }
            }
            _foldAnimReady = true;
            _foldTap.ToolTip = compact ? "展开随手记" : "折叠随手记";
        }
    }

    /// <summary>主窗口调整通透度/模糊/深浅色后，随手记跟着一起变（3.3.3 起它自己没有设置面板）。</summary>
    public void RefreshSkin()
    {
        RefreshGlass();
        _list?.RefreshCardSkin();
    }

    void SyncButtons()
    {
        if (_lock != null){
            _lock.Child = UI.Icon(Store.Data.memoLock ? Ico.Lock : Ico.Unlock, 16,
                new SolidColorBrush(Store.Data.memoLock ? Pal.Blue : Pal.Ink), 1.7);
            _lock.SetBase(Store.Data.memoLock ? Pal.Field : Colors.Transparent);   // 4.2.1：走 SetBase，保住悬停
            _lock.ToolTip=Store.Data.memoLock?"解除位置锁定":"锁定位置与大小";
        }
        if (_pin != null)
        {
            bool top = Store.Data.memoMode == "top";
            _pin.ToolTip=top?"取消置顶":Store.Data.memoMode=="bottom"?"当前固定在底层 · 点击置顶":"置顶显示";
            _pin.Child = UI.Icon(Ico.Pin, 16, new SolidColorBrush(top ? Pal.Blue : Pal.Ink), 1.7);
            _pin.SetBase(top ? Pal.Field : Colors.Transparent);
        }
    }

    public void ApplyMode()
    {
        Topmost = Store.Data.memoMode == "top";
        if (Store.Data.memoMode == "bottom") Native.SendToBottom(this);
        SyncButtons();
    }

    /// <summary>3.4.7：给重点标记小窗重绑用（换深浅色会重建列表，旧引用就作废了）。</summary>
    internal NoteList MemoList => _list;

    public void RefreshTheme()
    {
        ApplyPalette(_app.CurrentPalette);
        ApplyMode();
        UpdateCount();
    }

    public void ResetPosition()
    {
        Width = 364; Height = 364;
        var b = System.Windows.Forms.Screen.PrimaryScreen.WorkingArea;
        Left = b.Left + 80;
        Top = b.Top + 80;
        PersistBounds();
    }

    public void FocusInput(bool explicitEntry=false)
    {
        if (IsCompact) { Store.Data.memoCompact = false; ApplyCompact(true); }
        Activate();
        _entry?.Focus();
    }
}


