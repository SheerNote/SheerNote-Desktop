using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace SheerNote;

internal sealed class KineticScroll : ScrollViewer
{
    internal Grid View {get;}=new Grid();
    readonly Border thumb=new Border { Width=3, CornerRadius=new CornerRadius(1.5), Opacity=0 };
    readonly DispatcherTimer idle=new(){Interval=TimeSpan.FromMilliseconds(900)};
    readonly DispatcherTimer frame=new(){Interval=TimeSpan.FromMilliseconds(15)};
    readonly Stopwatch time=new();
    double start,goal;
    public KineticScroll(Palette p)
    {
        VerticalScrollBarVisibility=ScrollBarVisibility.Hidden;
        HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled;
        CanContentScroll=false;
        Background=Brushes.Transparent;
        var overlay=new Canvas{IsHitTestVisible=false};
        var c=p.Ink;
        thumb.Background=p.B(Color.FromArgb(p.Dark?(byte)0x55:(byte)0x44,c.R,c.G,c.B));
        overlay.Children.Add(thumb);
        View.Children.Add(this);View.Children.Add(overlay);
        ScrollChanged+=(_,_)=>Position();
        SizeChanged+=(_,_)=>Position();
        idle.Tick+=(_,_)=>{idle.Stop();Fade(0,280);};
        frame.Tick+=(_,_)=>{
            double t=Math.Min(1,time.Elapsed.TotalMilliseconds/180);
            ScrollToVerticalOffset(start+(goal-start)*(1-Math.Pow(1-t,3)));
            if(t>=1)frame.Stop();
        };
        IsVisibleChanged+=(_,_)=>{if(!IsVisible){frame.Stop();idle.Stop();Fade(0,0);}};
    }
    void Fade(double value,int ms)
    {
        if(ms>0&&UI.MotionOn)UI.Anim(thumb,OpacityProperty,value,ms,UI.Ease);
        else {thumb.BeginAnimation(OpacityProperty,null);thumb.Opacity=value;}
    }
    void Position()
    {
        if(ScrollableHeight<=.5||ViewportHeight<8){thumb.Visibility=Visibility.Collapsed;return;}
        thumb.Visibility=Visibility.Visible;
        double avail=ViewportHeight-6;
        thumb.Height=Math.Min(avail,Math.Max(16,avail*avail/ExtentHeight));
        Canvas.SetLeft(thumb,ActualWidth+4);
        Canvas.SetTop(thumb,3+(avail-thumb.Height)*VerticalOffset/ScrollableHeight);
    }
    protected override void OnPreviewMouseWheel(MouseWheelEventArgs e)
    {
        if(ScrollableHeight<=.5||e.Delta==0){base.OnPreviewMouseWheel(e);return;}
        e.Handled=true;
        start=VerticalOffset;
        goal=Math.Clamp((frame.IsEnabled?goal:start)-Math.Clamp(ViewportHeight*.72,24,68)*e.Delta/120.0,0,ScrollableHeight);
        if(UI.MotionOn){time.Restart();frame.Start();}
        else ScrollToVerticalOffset(goal);
        Position();Fade(1,180);idle.Stop();idle.Start();
    }
}
