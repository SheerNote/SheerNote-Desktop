using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace SheerNote;

internal static class Writing
{
    public static void NewLine(TextBox input)
    {
        int start=input.SelectionStart;
        input.SelectedText=Environment.NewLine;
        input.CaretIndex=Math.Min(input.Text.Length,start+Environment.NewLine.Length);
        input.ScrollToEnd();
    }
    public static void Setup(TextBox input,Border shell,Tap enter,Palette pal,string name,Action submit)
    {
        input.AcceptsReturn=true;input.TextWrapping=TextWrapping.Wrap;
        input.MinLines=1;input.MaxLines=4;input.VerticalScrollBarVisibility=ScrollBarVisibility.Hidden;
        var help="Enter 提交 · Shift+Enter 换行";
        if(input.Name=="memoInput")help+=" · Ctrl+Shift+V 按行批量添加";
        System.Windows.Automation.AutomationProperties.SetHelpText(input,help);
        System.Windows.Automation.AutomationProperties.SetName(input,name);

        enter.Width=30;enter.Height=30;
        enter.Child=UI.Icon(Ico.Enter,18,pal.B(pal.Ink),1.85);
        enter.CornerRadius=new CornerRadius(12);
        enter.MouseEnter+=(_,_)=>enter.Child=UI.Icon(Ico.Enter,18,pal.B(pal.Blue),2);
        enter.MouseLeave+=(_,_)=>enter.Child=UI.Icon(Ico.Enter,18,pal.B(pal.Ink),1.85);
        input.PreviewKeyDown+=(_,e)=>{
            if(e.Key==Key.Enter){
                e.Handled=true;
                if(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))NewLine(input);else if(!e.IsRepeat)submit();
            }

        };
        shell.Cursor=Cursors.IBeam;
        shell.PreviewMouseLeftButtonDown+=(_,e)=>{
            if(!input.IsMouseOver&&!enter.IsMouseOver){input.Focus();input.CaretIndex=input.Text.Length;e.Handled=true;}
        };
        var edge=shell.BorderBrush;
        input.GotKeyboardFocus+=(_,_)=>shell.BorderBrush=pal.B(Palette.Mix(pal.Ink,pal.Blue,.56));
        input.LostKeyboardFocus+=(_,_)=>shell.BorderBrush=edge;
    }
}

public sealed partial class AppHost
{
    LibraryWindow _library;
    internal string ActiveDay=>_planner.SelectedDay;
    bool _batch;
    string _lastQuery="";
    internal string Query {get=>_lastQuery;set=>_lastQuery=value;}
    internal void EnableKeys(GlassWindow w)
    {
        w.PreviewKeyDown+=(_,e)=>{
            if(Keyboard.Modifiers!=ModifierKeys.Control)return;
            if(e.Key==Key.D&&Keyboard.FocusedElement is not System.Windows.Controls.Primitives.TextBoxBase){
                var notes=(w==_memo?_memo.MemoList:_planner.PlanList).SelectedNotes;
                if(notes.Count>0){
                    string source=w==_memo?"memo":ActiveDay;
                    OpenLibrary(0);
                    _library.Schedule(source,notes);
                    e.Handled=true;
                }
            }
            if(e.Key==Key.F){OpenLibrary(0);e.Handled=true;}
            if(e.Key==Key.Z&&Keyboard.FocusedElement is not System.Windows.Controls.Primitives.TextBoxBase){
                UndoLatest();e.Handled=true;
            }
            if(e.Key==Key.S){Store.Flush();e.Handled=true;}
        };
    }
    internal void CommitOpenEdits()
    {
        _planner?.PlanList?._editingRow?.CommitEdit();
        _memo?.MemoList?._editingRow?.CommitEdit();
    }
    void WireWorkspace()
    {
        Store.Edited+=()=>{
            _planner?.ClearFlash();_memo?.ClearFlash();
            if(_batch)return;
            var revision=Store.Revision;
            var target=(GlassWindow)(_memo?.IsActive==true?_memo:_planner);
            _app.Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(()=>{
                if(Store.Revision==revision&&target!=null&&target.IsVisible)
                    target.Flash("记录已更新",UndoLatest);
                _library?.Reload();
            }));
        };
        Store.WriteProblem+=msg=>{
            if(_planner?.IsVisible==true)_planner.Flash("检查数据与备份",()=>OpenLibrary(2),"未保存");
            if(_memo?.IsVisible==true)_memo.Flash("检查数据与备份",()=>OpenLibrary(2),"未保存");
            if(_tray!=null)_tray.Text="清笺 · 保存失败，请检查数据目录";
        };
        Store.WriteRecovered+=()=>{
            _planner?.ClearFlash();_memo?.ClearFlash();
            if(_tray!=null)_tray.Text="清笺 SheerNote";
        };
    }
    internal void OpenLibrary(int page)
    {
        CommitOpenEdits();
        // 4.1.5：资料库也是一层浮面，开它就把计划管理 / 设置面板收掉（三层叠一起读不出字）
        CloseAuxForLibrary();
        if(_library==null){
            _library=new LibraryWindow(this);
            _library.Closed+=(_,_)=>_library=null;
        }
        _library.Topmost=_planner.Topmost||_memo?.Topmost==true;
        _library.PlaceBy(_memo?.IsActive==true?_memo:_planner);
        _library.Open(page);
    }
    internal void ReloadWindows(bool restored=false)
    {
        _mark?.Hide();
        if(restored){_planner.RefreshTheme();_memo?.RefreshTheme();}
        _planner.ReloadData();_memo?.ReloadData();_library?.Reload();
    }

    internal void DataEdited(string message,string day=null,int uid=0)
    {
        _batch=true;
        long before=Store.Revision;
        try{Store.Touch();ReloadWindows();}
        finally{_batch=false;}
        if(day!=null)Locate(day,uid);
        GlassWindow target=day=="memo"||(_memo?.IsActive==true&&day==null)?_memo:_planner;
        if(before!=Store.Revision&&target!=null)target.Flash(message,UndoLatest);
    }

    /// <summary>
    /// 4.1.6：计划管理面板改成"点即生效"，每次动一下都要落盘。
    /// 这里只做两件事：记一帧撤销（Store.Touch 里的 Track）+ 排队写盘；
    /// 不 ReloadWindows（那会把正在开着的面板自己关掉）、也不弹"记录已更新"（每敲一个字弹一次太吵）。
    /// 列表行由面板自己 Rebuild 那一处，所以也不广播。
    /// </summary>
    internal void DataTouched()
    {
        bool prev=_batch;
        _batch=true;
        try{Store.Touch();}
        finally{_batch=prev;}
    }
    internal void Locate(string day,int uid)
    {
        var n=Store.Data.At(day).FirstOrDefault(t=>t.uid==uid);
        if(n==null)return;
        if(n.gid!=null&&Store.Data.groups.TryGetValue(n.gid,out var group))group.folded=false;
        if(day=="memo"){OpenMemo();_memo.ReloadData();_memo.MemoList.Reveal(uid);}
        else if(SheerNote.Store.IsDay(day,out var dt)){ShowPlanner();_planner.Jump(dt,uid);}
    }
    internal void UndoLatest()
    {
        CommitOpenEdits();
        _planner.ClearFlash();_memo?.ClearFlash();
        if(!Store.Undo()){_planner.Flash("暂无撤销");return;}
        ReloadWindows();
        GlassWindow w=_memo?.IsActive==true?_memo:_planner;
        w.Flash("已撤销");
    }
}

