using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace SheerNote;
internal sealed partial class LibraryWindow : GlassWindow
{
    readonly AppHost host;
    Store store=>host.Store;
    Palette p=>Pal;
    readonly Grid body=new();

    readonly DispatcherTimer delay=new(){Interval=TimeSpan.FromMilliseconds(110)};
    readonly List<Tap> hits=new();
    TextBox query;
    StackPanel cards;
    TextBlock count;
    ScrollViewer scroll;
    int tab,limit=32;
    double keep;
    SolidColorBrush Ink=>p.B(p.Ink);
    SolidColorBrush Secondary=>p.B(Palette.Mix(p.Ink,p.Muted,.62));
    Brush surface=>p.Pill(0x10);
    Brush Edge=>Palette.Acrylic?p.B(p.Edge):UI.Edge(p.Dark,.64);
    Brush Wash=>p.B(Color.FromArgb(p.Dark?(byte)42:(byte)24,p.Blue.R,p.Blue.G,p.Blue.B));
    public LibraryWindow(AppHost app):base(app.Store,"library",app.CurrentPalette)
    {
        host=app;
        Title="清笺 SheerNote · 资料库";
        WindowStartupLocation=WindowStartupLocation.Manual;
        DesignW=430;DesignH=534;MinW=330;MinH=375;
        Width=Math.Min(458,SystemParameters.WorkArea.Width);
        Height=Math.Min(562,SystemParameters.WorkArea.Height);
        PadL=PadR=20;PadT=16;PadB=17;
        Body.Margin=new Thickness(PadL,PadT,PadR,PadB);
        Body.Children.Add(body);
        FontFamily=UI.UiFont;
        IsVisibleChanged+=(_,_)=>{if(!IsVisible){delay.Stop();CloseDates(false);}else UI.RiseIn(body,8);};
        delay.Tick+=(_,_)=>{delay.Stop();ShowRows();};
        Closed+=(_,_)=>delay.Stop();
        PreviewKeyDown+=(_,e)=>{
            if(_dates!=null){DateKey(e);return;}
            if(e.Key==Key.Escape){SoftHide();e.Handled=true;}
            else if(e.Key==Key.F&&Keyboard.Modifiers==ModifierKeys.Control){Open(0);e.Handled=true;}
            else if(e.Key==Key.Z&&Keyboard.Modifiers==ModifierKeys.Control&&Keyboard.FocusedElement is not TextBox){host.UndoLatest();e.Handled=true;}
            else if(tab!=2&&(e.Key==Key.Down||e.Key==Key.Up)&&hits.Count>0){
                int index=hits.IndexOf(Keyboard.FocusedElement as Tap);
                index+=e.Key==Key.Down?1:-1;
                if(index<0&&query!=null)query.Focus();
                else{var hit=hits[Math.Clamp(index,0,hits.Count-1)];hit.Focus();hit.BringIntoView();}
                e.Handled=true;
            }
        };
    }
    TextBlock Caption(string text,double size=14,bool strong=false)
    {
        var b=UI.T(text,size,Ink,strong?600:400);b.TextWrapping=TextWrapping.Wrap;
        b.VerticalAlignment=VerticalAlignment.Center;return b;
    }
    Tap Button(string text,Action click,bool on=false)
    {
        var t=Caption(text,14,on);t.HorizontalAlignment=HorizontalAlignment.Center;
        if(on)t.Foreground=p.B(p.Blue);
        var b=new Tap(p.Hover,15){Padding=new Thickness(11,7,11,7),Margin=new Thickness(0,2,6,2),
            Background=on?Wash:surface,Child=t,ToolTip=text,BorderThickness=new Thickness(1),BorderBrush=on?p.B(p.Blue):Edge};
        b.Clicked+=click;
        // 4.2.2：原来的 MouseEnter→Opacity .82 是"变暗"，跟全应用那套"悬停浮方底 + 图标微放大"不是一回事，
        // 页签被按下去的反馈还不如一颗小 × 明显。删掉，交给 Tap 自己的悬停底与按压缩放。
        return b;
    }

    bool _closing;

    /// <summary>4.2.2：关窗先让内容层淡下去（130ms）再真的 Hide。</summary>
    internal void SoftHide()
    {
        if(_closing||!IsVisible)return;
        _closing=true;
        UI.RiseOut(body,()=>{_closing=false;Hide();});
    }
    void Add(FrameworkElement element,int row){body.Children.Add(element);Grid.SetRow(element,row);}
    internal void UpdateTheme()
    {
        Pal=host.CurrentPalette;
        if(!IsVisible)return;
        var pending=_dates!=null;
        var cursor=_cursor;
        double top=scroll?.VerticalOffset??0;
        Open(tab);
        scroll.ScrollToVerticalOffset(top);
        if(pending)ShowDates(cursor);
    }
    internal void PlaceBy(Window anchor)
    {
        if(IsVisible||anchor?.IsVisible!=true)return;
        var screen=System.Windows.Forms.Screen.FromHandle(new System.Windows.Interop.WindowInteropHelper(anchor).Handle).WorkingArea;
        var dpi=VisualTreeHelper.GetDpi(anchor);
        var left=screen.Left/dpi.DpiScaleX;var right=screen.Right/dpi.DpiScaleX;
        var top=screen.Top/dpi.DpiScaleY;var bottom=screen.Bottom/dpi.DpiScaleY;
        double x=anchor.Left+anchor.ActualWidth+4;
        if(x+Width>right)x=anchor.Left-Width-4;
        Left=Math.Clamp(x,left,Math.Max(left,right-Width));
        Top=Math.Clamp(anchor.Top,top,Math.Max(top,bottom-Height));
    }
    internal void Open(int index)
    {
        CloseDates(false);delay.Stop();hits.Clear();query=null;
        tab=index;limit=32;body.Children.Clear();body.RowDefinitions.Clear();
        Pal=host.CurrentPalette;
        RefreshGlass();
        for(int i=0;i<4;i++)body.RowDefinitions.Add(new RowDefinition{Height=i==3?new GridLength(1,GridUnitType.Star):GridLength.Auto});
        var top=new DockPanel{LastChildFill=true,Margin=new Thickness(0,0,0,9)};
        var close=new Tap(p.Dark?Color.FromArgb(0x22,0xFF,0xFF,0xFF):Color.FromArgb(0x12,0,0,0),9){Width=28,Height=28,ToolTip="关闭",Child=UI.Icon(Ico.Close,18,Ink,2)};
        close.Clicked+=SoftHide;DockPanel.SetDock(close,Dock.Right);top.Children.Add(close);
        var label=Caption("资料库",21,true);label.Background=Brushes.Transparent;
        label.MouseLeftButtonDown+=(_,e)=>{if(e.LeftButton==MouseButtonState.Pressed)BeginDrag(e);};
        top.Children.Add(label);Add(top,0);
        var choices=new WrapPanel();
        choices.Children.Add(Button("查找",()=>Open(0),tab==0));
        choices.Children.Add(Button("回收站",()=>Open(1),tab==1));
        choices.Children.Add(Button("数据与备份",()=>Open(2),tab==2));
        // 4.2.3：这个不是页签，是"撤销上一步"的动作 —— 以前和三个页签长得一模一样，
        // 点下去不变页、只默默撤销，读起来像坏掉的第四个页签。挪开一点、加个说明。
        var undoPill=Button("撤销",()=>{host.UndoLatest();Reload();});
        undoPill.Margin=new Thickness(10,2,6,2);
        undoPill.ToolTip="撤销上一步操作（Ctrl + Z）";
        choices.Children.Add(undoPill);
        Add(choices,1);
        var sub=new StackPanel{Margin=new Thickness(0,10,0,8)};
        if(tab==0){
            query=new TextBox{Text=host.Query,Padding=new Thickness(0,4,0,4),FontSize=15,
                Foreground=Ink,Background=Brushes.Transparent,CaretBrush=Ink,BorderThickness=new Thickness(0)};
            System.Windows.Automation.AutomationProperties.SetHelpText(query,"查找正文、编组或日期 · Enter 定位 · 方向键选择");
            System.Windows.Automation.AutomationProperties.SetName(query,"查找记录");
            var field=new DockPanel();
            var loupe=UI.Icon(Ico.Search,17,Secondary,1.7);loupe.Margin=new Thickness(0,0,9,0);
            field.Children.Add(loupe);
            var clear=new Tap(p.Dark?Color.FromArgb(0x22,0xFF,0xFF,0xFF):Color.FromArgb(0x12,0,0,0),7){Child=UI.Icon(Ico.Close,14,Ink,1.8),Width=23,Height=23,ToolTip="清空查询"};
            clear.Clicked+=()=>{query.Clear();query.Focus();};DockPanel.SetDock(clear,Dock.Right);field.Children.Add(clear);
            field.Children.Add(query);
            var queryFrame=new Border{Child=field,Padding=new Thickness(12,5,9,5),Background=surface,BorderThickness=new Thickness(1),
                BorderBrush=Edge,CornerRadius=new CornerRadius(18)};
            sub.Children.Add(queryFrame);
            query.GotKeyboardFocus+=(_,_)=>queryFrame.BorderBrush=p.B(Palette.Mix(p.Ink,p.Blue,.65));
            query.LostKeyboardFocus+=(_,_)=>queryFrame.BorderBrush=Edge;
            query.TextChanged+=(_,_)=>{host.Query=query.Text;limit=32;keep=0;delay.Stop();delay.Start();};
            query.KeyDown+=(_,e)=>{if(e.Key==Key.Enter){delay.Stop();ShowRows();if(hits.Count>0)ActivateHit(0);e.Handled=true;}};
        }
        count=Caption("",12.5);count.Foreground=Secondary;count.Margin=new Thickness(3,7,0,0);sub.Children.Add(count);Add(sub,2);
        cards=new StackPanel();
        var viewer=new KineticScroll(p){Content=cards};
        scroll=viewer;Add(viewer.View,3);ShowRows();
        bool wasVisible=IsVisible;
        if(!IsVisible)Show();Activate();if(query!=null){query.Focus();query.SelectAll();scroll.ScrollToVerticalOffset(keep);}
        // 4.2.2：页签切换（查找 / 回收站 / 数据与备份）整块内容重建，以前是硬切一下闪；
        // 现在内容层从下方 6px 托一下（160ms），读作"换了一页"，不是"窗口闪了一下"。
        if(wasVisible)UI.RiseIn(body,6,UI.Dur.State);
    }
    internal void Reload(){if(IsVisible)ShowRows();}
    void ActivateHit(int index){if(index>=0&&index<openActions.Count)openActions[index]();}
    readonly List<Action> openActions=new();
    void ShowRows()
    {
        if(cards==null)return;
        hits.Clear();openActions.Clear();cards.Children.Clear();
        if(tab==2){BackupPage();return;}
        int total=0;
        if(tab==0)
        {
            string q=host.Query.Trim();
            foreach(var r in store.Results(q))
            {
                total++;if(total>limit)continue;
                var name=SheerNote.Store.Display(r.Day)+(r.Group.Length>0?" · "+r.Group:"")+(r.Item.done?" · 已完成":"")+(r.Item.hot?" · 重点":"");
                // 4.0.3：点记录只跳转、不关窗；行尾 × 直接把这条计划删掉（可在回收站恢复）
                var day=r.Day;var item=r.Item;
                Result(item,name,()=>{keep=scroll.VerticalOffset;host.Locate(day,item.uid);},q,()=>{
                    store.Data.Remove(store.Data.At(day),item);
                    host.DataEdited("已删除",null,0);
                });
            }
            count.Text=total==0?"没有匹配的记录，试试更短的关键词":total+" 条 · 搜索正文、编组或日期，点行尾 × 删除这条";
        }
        else
        {
            var all=store.Data.trash;
            total=all.Count;
            count.Text=total>0?total+" 条 · 点击记录可恢复到原位置":"回收站为空";
            foreach(var r in all.Take(limit))
            {
                Result(r.item,SheerNote.Store.Display(r.day)+" · "+r.at.ToString("M月d日 HH:mm")+" 移除 · 恢复",()=>{
                    store.Data.Recover(r);
                    host.DataEdited("记录已恢复",r.day,r.item.uid);
                },"");
            }
            if(total>0)cards.Children.Add(Button("清空回收站…",()=>{
                if(MessageBox.Show(this,"清空全部 "+total+" 条回收站记录？将先生成一份本地备份。","清笺",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                Try(()=>{SheerNote.Store.WriteSafe(Path.Combine(SheerNote.Store.Dir,"Backups","before-clear-"+DateTime.Now.ToString("yyyyMMdd-HHmmss-ffff")+".json"),store.Data);
                    store.Data.trash.Clear();store.Touch();ShowRows();});
            }));
        }
        if(total>limit)cards.Children.Add(Button("继续显示",()=>{limit+=32;ShowRows();}));
    }
    /// <summary>
    /// 4.0.3：一条记录原来是"上行日期 / 下行正文"两行 + 右边一颗改期日历图标。
    /// 现在按用户要求改成一行（日期在前、正文紧跟），右边换成一颗 ×（点了就把这条计划删掉，
    /// 走 Store 的回收站，能恢复），改期图标拿掉了。
    /// </summary>
    void Result(Note n,string caption,Action action,string needle,Action remove=null)
    {
        var t=Caption("",15);
        t.TextWrapping=TextWrapping.NoWrap;t.TextTrimming=TextTrimming.CharacterEllipsis;
        t.VerticalAlignment=VerticalAlignment.Center;t.Margin=new Thickness(0);
        // 日期兼标签那一段：小一档、淡一档，跟正文挤在同一行里
        t.Inlines.Add(new Run(caption){FontSize=12.5,Foreground=Secondary});
        t.Inlines.Add(new Run("    "){FontSize=15});
        string text=n.text.Replace('\n',' ').Replace('\r',' ');
        int pos=needle==""?-1:text.IndexOf(needle,StringComparison.OrdinalIgnoreCase);
        if(pos>16){text="…"+text.Substring(pos-12);pos=13;}
        if(pos>=0){
            t.Inlines.Add(new Run(text[..pos]));
            t.Inlines.Add(new Run(text.Substring(pos,needle.Length)){Background=Wash,Foreground=Ink,FontWeight=FontWeights.Bold});
            t.Inlines.Add(new Run(text[(pos+needle.Length)..]));
        }else t.Inlines.Add(new Run(text));
        var panel=new DockPanel{LastChildFill=true};
        var edge=n.color==null?Edge:p.B(Palette.C(n.color));
        var frame=new Border{CornerRadius=new CornerRadius(16),BorderThickness=new Thickness(1),
            BorderBrush=edge,Background=surface,Child=panel,Margin=new Thickness(0,0,0,7)};
        if(remove!=null){
            // 行尾 ×：只删这一条，窗口不关 —— 删完这一行原地消失，方便接着清
            var del=new Tap(p.Dark?Color.FromArgb(0x26,0xFF,0x5F,0x52):Color.FromArgb(0x18,0xDC,0x35,0x25),9){Child=UI.Icon(Ico.Close,13,Secondary,1.9),Width=30,Height=30,
                Margin=new Thickness(0,0,6,0),ToolTip="删除这条记录（可在回收站恢复）"};
            del.Clicked+=remove;
            DockPanel.SetDock(del,Dock.Right);panel.Children.Add(del);
        }
        var card=new Tap(p.Hover,15){Padding=new Thickness(13,9,8,9),Child=t};
        System.Windows.Automation.AutomationProperties.SetName(card,caption+" "+text);
        card.Clicked+=action;frame.MouseEnter+=(_,_)=>frame.BorderBrush=p.B(p.Blue);
        frame.MouseLeave+=(_,_)=>frame.BorderBrush=edge;
        panel.Children.Add(card);cards.Children.Add(frame);hits.Add(card);openActions.Add(action);
    }
    void BackupPage()
    {
        count.Text=store.Problem??(store.Data.All.Count()+" 条记录  ·  "+store.Data.drafts.Count+" 份草稿  ·  "+store.Data.trash.Count+" 条回收站记录");
        void Text(string text,double size=13){var l=Caption(text,size);l.Margin=new Thickness(2,7,5,7);cards.Children.Add(l);}
        void Line(params Tap[] taps){var line=new WrapPanel();foreach(var b in taps)line.Children.Add(b);cards.Children.Add(line);}
        Text("数据位置",15);Text(SheerNote.Store.Dir);
        if(File.Exists(SheerNote.Store.FilePath))Text("最近写入  "+File.GetLastWriteTime(SheerNote.Store.FilePath).ToString("yyyy-MM-dd HH:mm:ss"));
        Line(Button("打开文件夹",()=>Try(()=>{
            Directory.CreateDirectory(SheerNote.Store.Dir);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(SheerNote.Store.Dir){UseShellExecute=true});
        })),Button("立即保存",()=>{
            host.CommitOpenEdits();
            if(store.Flush()){ShowRows();count.Text="已保存到本机 · "+DateTime.Now.ToString("HH:mm:ss");}
            else count.Text=store.Problem;
        }));
        Text("每天首次启动时自动备份已有数据，保留最近 14 份。完整备份含随手记、计划、编组、草稿和回收站。恢复时保留本机外观和窗口设置。");
        Line(Button("完整备份",()=>Export(false),true),Button("导出 Markdown",()=>Export(true)),Button("恢复…",Import));
        Text("空列表常显输入框。已有记录时移到窗口底部，或按 Ctrl + N 输入。按 Ctrl + D 调整选中记录的日期。");
        Text("清笺 " + AppVer() + "   ·   Enter 提交，Shift + Enter 换行。随手记按 Ctrl + Shift + V 批量粘贴。");
    }
    void Try(Action act)
    {
        try{act();}catch(Exception e){MessageBox.Show(this,e.Message,"清笺 · 操作没有完成",MessageBoxButton.OK,MessageBoxImage.Warning);}
    }

    /// <summary>
    /// 4.2.3：界面上显示的版本号改成从程序集读，不再手写。
    /// 之前这里写死成「4.0.3」，之后每个版本发出去都还在显示 4.0.3（版本号漂移）。
    /// </summary>
    static string AppVer()
    {
        try
        {
            var asm = typeof(LibraryWindow).Assembly;
            var info = (System.Reflection.AssemblyInformationalVersionAttribute)
                Attribute.GetCustomAttribute(asm, typeof(System.Reflection.AssemblyInformationalVersionAttribute));
            string v = info?.InformationalVersion;
            if (string.IsNullOrWhiteSpace(v)) v = asm.GetName().Version?.ToString(3);
            if (string.IsNullOrWhiteSpace(v)) return "未知";
            int plus = v.IndexOf('+');          // SourceLink 会在后面拼 git 哈希
            if (plus > 0) v = v.Substring(0, plus);
            return v.Trim();
        }
        catch { return "未知"; }
    }
    void Export(bool md)=>Try(()=>{
        host.CommitOpenEdits();
        var save=new SaveFileDialog{FileName="清笺-"+DateTime.Now.ToString("yyyyMMdd-HHmmss"),Filter=md?"Markdown|*.md":"清笺完整备份|*.json",AddExtension=true,OverwritePrompt=true};
        if(save.ShowDialog(this)!=true)return;
        if(string.Equals(Path.GetFullPath(save.FileName),Path.GetFullPath(SheerNote.Store.FilePath),StringComparison.OrdinalIgnoreCase))throw new IOException("请选择单独的备份文件。");
        if(!md)SheerNote.Store.WriteSafe(save.FileName,store.Data);
        else{
            var text=new StringBuilder("# 清笺\n");
            foreach(var day in store.Find("").GroupBy(x=>x.Day).OrderBy(x=>SheerNote.Store.Display(x.Key))){
                text.AppendLine("\n## "+SheerNote.Store.Display(day.Key)+"\n");
                foreach(var r in day)text.AppendLine("- ["+(r.Item.done?"x":" ")+"] "+(r.Item.hot?"★ ":"")+(r.Group.Length>0?"【"+r.Group+"】 ":"")+r.Item.text.Replace("\n","\n  "));
            }
            File.WriteAllText(save.FileName,text.ToString(),new UTF8Encoding(false));
        }
        count.Text="导出成功 · "+Path.GetFileName(save.FileName);
    });
    void Import()=>Try(()=>{
        var choose=new OpenFileDialog{Filter="清笺完整备份|*.json",CheckFileExists=true,InitialDirectory=SheerNote.Store.Dir};
        if(choose.ShowDialog(this)!=true)return;
        var data=SheerNote.Store.ReadBackup(File.ReadAllText(choose.FileName));
        string description=Path.GetFileName(choose.FileName)+" · "+File.GetLastWriteTime(choose.FileName).ToString("g")+
            "\n备份包含 "+data.All.Count()+" 条记录、"+data.groups.Count+" 个组、"+data.drafts.Count+" 份草稿。"+
            "\n将替换当前的 "+store.Data.All.Count()+" 条记录、编组、草稿和回收站。恢复前会把当前内容另存到 Backups。继续吗？";
        if(MessageBox.Show(this,description,"清笺 · 恢复备份",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
        host.CommitOpenEdits();
        store.Restore(data);host.ReloadWindows(true);count.Text="已恢复 "+data.All.Count()+" 条记录";
    });
}
