using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using static System.Math;

namespace Plotter;

// Keep the native TextBox input, clipboard and undo stack. The visible surface is typeset.
internal sealed class MathEditor : TextBox
{
    MathLayout? layout;
    MathLayout Layout => layout ??= new MathLayout(Text,VisualTreeHelper.GetDpi(this).PixelsPerDip,Foreground,FontSize,IsReadOnly);
    internal double FormulaWidth => Layout.Root.Width+2*Inset;
    internal double FormulaHeight => Layout.Root.Above+Layout.Root.Below+4;
    internal double AxisOffset => (Layout.Root.Above-Layout.Root.Below)/2;
    double Inset=>IsReadOnly ? 3 : 9;
    double scroll;
    int anchor;
    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property==FontSizeProperty || e.Property==ForegroundProperty || e.Property==IsReadOnlyProperty)
        {
            layout=null;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }
    public MathEditor()
    {
        Template=(ControlTemplate)Application.Current.MainWindow.FindResource("MathTemplate");
        Cursor=Cursors.IBeam;
        ClipToBounds=true;
        FontSize=22;
        Foreground=Graph.BrushOf("#222638");
        Background=Graph.BrushOf("#F5F5FC");
        MaxLength=256;
        TextChanged+=(_,_)=>{ layout=null; scroll=0; InvalidateMeasure(); InvalidateVisual(); };
        SelectionChanged+=(_,_)=>InvalidateVisual();
        IsKeyboardFocusedChanged+=(_,_)=>InvalidateVisual();
        PreviewTextInput+=(_,e)=>{
            if (IsReadOnly) return;
            if (e.Text is "/" or "÷" or "^" or "√")
            {
                Structure(e.Text);
                e.Handled=true;
            }
            else if (e.Text=="(" && SelectionLength==0 && Text[..CaretIndex].EndsWith("sqrt",StringComparison.OrdinalIgnoreCase))
            {
                int i=CaretIndex;
                SelectedText="()";
                CaretIndex=i+1;
                e.Handled=true;
            }
        };
    }
    internal void Structure(string symbol)
    {
        if (IsReadOnly) return;
        int i=SelectionStart;
        string selected=SelectedText;
        bool has=selected.Length>0;
        string fragment;
        int offset;
        if (symbol=="√")
        {
            fragment="sqrt("+selected+")";
            offset=has ? fragment.Length : 5;
        }
        else if (symbol=="^")
        {
            fragment=(has ? "("+selected+")" : i==0 ? "x" : "")+"^()";
            offset=fragment.Length-1;
        }
        else
        {
            bool empty=!has && (i==0 || "+-−=(*/·^".Contains(Text[i-1]));
            fragment=(has ? "("+selected+")" : empty ? "()" : "")+"/()";
            offset=empty ? 1 : fragment.Length-1;
        }
        if(Text.Length-selected.Length+fragment.Length>MaxLength) return;
        SelectedText=fragment;
        CaretIndex=i+offset;
    }
    protected override Size MeasureOverride(Size constraint)
    {
        base.MeasureOverride(constraint);
        var root=Layout.Root;
        if (IsReadOnly) return new Size(FormulaWidth,FormulaHeight);
        return new Size(Min(constraint.Width,Max(60,FormulaWidth)),Max(39,root.Above+root.Below+12));
    }
    protected override void OnRender(DrawingContext dc)
    {
        var l=Layout;
        var root=l.Root;
        dc.DrawRoundedRectangle(Background,IsKeyboardFocused ? new Pen(Graph.BrushOf("#8678F1"),1) : null,
            new Rect(.5,.5,Max(0,ActualWidth-1),Max(0,ActualHeight-1)),6,6);
        l.Start=SelectionStart;
        l.End=l.Start+SelectionLength;
        l.Stops.Clear();
        var drawing=new DrawingGroup();
        using(var inner=drawing.Open()) root.Paint(inner,0,(ActualHeight+root.Above-root.Below)/2);
        var caret=l.Stops.MinBy(p=>Abs(p.Index-CaretIndex))!;
        if(!IsReadOnly)
        {
            if(caret.X-scroll>ActualWidth-18) scroll=caret.X-ActualWidth+18;
            scroll=Clamp(Min(scroll,caret.X),0,Max(0,FormulaWidth-ActualWidth));
        }
        dc.PushTransform(new TranslateTransform(Inset-scroll,0));
        dc.DrawDrawing(drawing);
        if(!IsReadOnly && IsKeyboardFocused && SelectionLength==0)
            dc.DrawLine(new Pen(Graph.BrushOf("#5140DA"),1.6),new(caret.X,caret.Y-caret.Height*.54),new(caret.X,caret.Y+caret.Height*.54));
        dc.Pop();
    }

    int Hit(Point point)
    {
        double Distance(MathLayout.Stop p)=>Pow(point.X-Inset+scroll-p.X,2)+Pow(point.Y-p.Y,2);
        return Layout.Stops.MinBy(Distance)?.Index??Text.Length;
    }
    protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        Focus();
        e.Handled=true;
        if(e.ClickCount>=2) { SelectAll(); return; }
        anchor=Hit(e.GetPosition(this));
        CaretIndex=anchor;
        CaptureMouse();
    }
    protected override void OnPreviewMouseMove(MouseEventArgs e)
    {
        if(!IsMouseCaptured || e.LeftButton!=MouseButtonState.Pressed) return;
        int at=Hit(e.GetPosition(this));
        Select(Min(at,anchor),Abs(at-anchor));
        e.Handled=true;
    }
    protected override void OnPreviewMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if(IsMouseCaptured) ReleaseMouseCapture();
        e.Handled=true;
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if(e.Handled || Keyboard.Modifiers!=ModifierKeys.None || SelectionLength!=0) return;
        e.Handled=Navigate(e.Key);
    }
    internal bool Navigate(Key key)
    {
        int i=CaretIndex;
        var l=Layout;
        if(IsReadOnly) return false;
        if(key==Key.Back)
        {
            foreach(var slot in l.Slots)
            {
                if(i==slot.End && slot.Last<slot.End)
                {
                    CaretIndex=slot.Last;
                    return true;
                }
                if(i!=slot.Inside || slot.End<=slot.Start) continue;
                if(slot.Last!=slot.Inside)
                {
                    CaretIndex=slot.Start;
                    return true;
                }
                int from=slot.Start;
                if(from>=2 && Text[(from-2)..from]=="()" && Text[from]=='/') from-=2;
                Select(from,slot.End-from);
                SelectedText="";
                return true;
            }
        }
        if(key is Key.Down or Key.Up or Key.Tab)
        {
            var current=l.Slots.Where(s=>i>=s.Inside && i<=s.Last && s.End>i)
                .OrderBy(s=>s.End-s.Start).FirstOrDefault();
            if(key==Key.Tab && current.End>0 && Text[current.Start] is not ('/' or '÷'))
            { CaretIndex=current.End; return true; }
            foreach(var (top,bottom,end) in l.Fractions)
            {
                if(i>=top && i<bottom && key!=Key.Up) { CaretIndex=bottom; return true; }
                if(i>=bottom && i<end && key==Key.Up) { CaretIndex=top; return true; }
            }
            if(current.End>0 && key!=Key.Up) { CaretIndex=current.End; return true; }
        }
        if(key is Key.Right or Key.Left && l.Stops.Count>0)
        {
            var indices=l.Stops.Select(p=>p.Index);
            CaretIndex=key==Key.Right ? indices.Where(k=>k>i).DefaultIfEmpty(Text.Length).Min()
                : indices.Where(k=>k<i).DefaultIfEmpty(0).Max();
            return true;
        }
        return false;
    }
}
