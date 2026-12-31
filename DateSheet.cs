using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace SheerNote;

internal sealed partial class LibraryWindow
{
    // Keep a separate browsing cursor. Navigating the calendar never changes the draft.
    Grid _dates;
    DateTime _cursor,_date;
    bool _copy;
    string _source;
    List<Note> _items;
    internal void Schedule(string from,IEnumerable<Note> notes)
    {
        delay.Stop();
        keep=scroll.VerticalOffset;
        _source=from;
        _items=notes.ToList();
        _copy=false;
        _date=SheerNote.Store.IsDay(from,out var day)?day:DateTime.Today;
        ShowDates(_date);
    }
    void ApplyDate()
    {
        host.CommitOpenEdits();
        if(_items.Count==0||!_items.All(n=>store.Data.At(_source).Contains(n))){
            CloseDates();ShowRows();count.Text="原记录已变化，请重新选择";return;
        }
        string to=SheerNote.Store.Key(_date);
        var changed=store.Move(_items,_source,to,_copy);
        Hide();
        if(changed.Count>0)host.DataEdited((_copy?"已复制到 ":"已移至 ")+SheerNote.Store.Display(to),to,changed[0].uid);
    }
    void ChooseDate(DateTime day)
    {
        _date=day.Date;
        ShowDates(_date);
    }
    void CloseDates(bool focus=true)
    {
        if(_dates==null)return;
        Body.Children.Remove(_dates);_dates=null;
        Body.Children[0].Visibility=Visibility.Visible;
        if(focus)query?.Focus();
    }
    void DateKey(KeyEventArgs e)
    {
        switch(e.Key){
            case Key.Escape:CloseDates();break;
            case Key.Left:ShowDates(_cursor.AddDays(-1));break;
            case Key.Right:ShowDates(_cursor.AddDays(1));break;
            case Key.Up:ShowDates(_cursor.AddDays(-7));break;
            case Key.Down:ShowDates(_cursor.AddDays(7));break;
            case Key.PageUp:ShiftMonth(-1);break;
            case Key.PageDown:ShiftMonth(1);break;
            case Key.Home:ShowDates(DateTime.Today);break;
            default:return;
        }
        e.Handled=true;
    }
    void ShiftMonth(int delta)
    {
        try{ShowDates(_cursor.AddMonths(delta));}catch(ArgumentOutOfRangeException){}
    }
    void ShowDates(DateTime day)
    {
        if(day.Year<2||day.Year>9998)day=DateTime.Today;
        _cursor=day.Date;
        CloseDates(false);
        Body.Children[0].Visibility=Visibility.Hidden;
        _dates=new Grid();
        Body.Children.Add(_dates);
        foreach(int height in new[]{44,40,30,0,46,48})
            _dates.RowDefinitions.Add(new RowDefinition{Height=height==0?new GridLength(1,GridUnitType.Star):new GridLength(height)});
        void Row(UIElement element,int index){Grid.SetRow(element,index);_dates.Children.Add(element);}
        Tap Button(string label,string hint,Action action,bool active=false){
            var t=UI.T(label,15,Pal.B(active?Pal.OnAction:Pal.Ink),active?600:500);
            t.HorizontalAlignment=HorizontalAlignment.Center;t.VerticalAlignment=VerticalAlignment.Center;
            var b=new Tap(Pal.Hover,16){Child=t,Margin=new Thickness(3,2,3,2),ToolTip=hint};
            if(active)b.Background=Pal.B(Pal.Blue);
            b.Clicked+=action;return b;
        }
        var title=new DockPanel();
        var cancel=Button("返回","返回资料库 · Esc",()=>CloseDates());
        cancel.Width=65;DockPanel.SetDock(cancel,Dock.Right);title.Children.Add(cancel);
        var heading=UI.T((_source=="memo"?"转为计划":"调整日期")+"  ·  "+_items.Count+" 项",20,Pal.B(Pal.Ink),600);
        heading.VerticalAlignment=VerticalAlignment.Center;title.Children.Add(heading);Row(title,0);
        var nav=new DockPanel();
        void Nav(string label,string hint,int delta,Dock side){
            var b=Button(label,hint,()=>ShiftMonth(delta));b.Width=46;
            DockPanel.SetDock(b,side);nav.Children.Add(b);
        }
        Nav("«","上一年",-12,Dock.Left);Nav("‹","上个月",-1,Dock.Left);
        Nav("»","下一年",12,Dock.Right);Nav("›","下个月",1,Dock.Right);
        var month=UI.T(day.ToString("yyyy 年 M 月"),17,Pal.B(Pal.Ink),600);
        month.VerticalAlignment=VerticalAlignment.Center;month.HorizontalAlignment=HorizontalAlignment.Center;
        nav.Children.Add(month);Row(nav,1);
        var week=new UniformGrid{Rows=1,Columns=7};
        foreach(char c in "一二三四五六日"){
            var t=UI.T(c.ToString(),14,Pal.B(Pal.Ink),500);t.Opacity=.8;
            t.VerticalAlignment=VerticalAlignment.Center;t.HorizontalAlignment=HorizontalAlignment.Center;
            week.Children.Add(t);
        }
        Row(week,2);
        var table=new UniformGrid{Columns=7,Rows=6};
        var first=new DateTime(day.Year,day.Month,1);
        first=first.AddDays(-(((int)first.DayOfWeek+6)%7));
        Tap current=null;
        for(int i=0;i<42;i++){
            var d=first.AddDays(i);
            var b=Button(d.Day.ToString(),d.ToString("yyyy年M月d日"),()=>ChooseDate(d),d==_date);
            b.ToolTip=null;
            System.Windows.Automation.AutomationProperties.SetName(b,d.ToString("yyyy年M月d日"));
            if(d.Month!=day.Month)b.Opacity=.52;
            if(d==DateTime.Today&&d!=_date){b.BorderBrush=Pal.B(Pal.Blue);b.BorderThickness=new Thickness(1);}
            if(d==day)current=b;
            table.Children.Add(b);
        }
        Row(table,3);
        var footer=new UniformGrid{Rows=1,Columns=3,Margin=new Thickness(3,10,3,0)};
        footer.Children.Add(Button("今天","设为今天",()=>ChooseDate(DateTime.Today)));
        footer.Children.Add(Button("明天","设为明天",()=>ChooseDate(DateTime.Today.AddDays(1))));
        var copy=Button("保留副本","保留原记录并复制到所选日期",()=>{_copy=!_copy;ShowDates(_cursor);},_copy);
        copy.BorderThickness=new Thickness(1);copy.BorderBrush=_copy?Pal.B(Pal.Blue):Edge;
        footer.Children.Add(copy);
        Row(footer,4);
        var apply=Button((_copy?"复制到  ":"移至  ")+_date.ToString("yyyy 年 M 月 d 日"),"确认所选日期",ApplyDate);
        apply.Background=Wash;apply.BorderBrush=Pal.B(Pal.Blue);apply.BorderThickness=new Thickness(1);
        apply.Margin=new Thickness(4,8,4,0);Row(apply,5);
        current?.Focus();
    }
}

