using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Plotter;

// Short equations sit beside their labels. Longer ones use the entire card width.
internal sealed class DerivativeRow : Grid
{
    readonly Button expand;
    readonly Button steps;
    readonly string label;
    internal CheckBox Toggle { get; }
    internal MathEditor Result { get; }
    internal ScrollViewer Viewer { get; }

    internal DerivativeRow(CheckBox toggle,string name,Brush color,Action openSteps)
    {
        Margin=new Thickness(0,4,0,0);
        RowDefinitions.Add(new RowDefinition { Height=GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height=GridLength.Auto });
        ColumnDefinitions.Add(new ColumnDefinition { Width=GridLength.Auto });
        ColumnDefinitions.Add(new ColumnDefinition());
        ColumnDefinitions.Add(new ColumnDefinition { Width=GridLength.Auto });
        ColumnDefinitions.Add(new ColumnDefinition { Width=GridLength.Auto });
        Toggle=toggle;
        label=name;
        Toggle.VerticalAlignment=VerticalAlignment.Center;
        Toggle.HorizontalAlignment=HorizontalAlignment.Left;
        expand=new Button {
            Content="\uE740", FontFamily=new FontFamily("Segoe MDL2 Assets"), FontSize=13,
            Width=26,Height=26,Padding=new Thickness(2),ToolTip="Открыть крупнее",
            Foreground=Graph.BrushOf("#5344CC"), Background=Graph.BrushOf("#F4F3FF")
        };
        AutomationProperties.SetName(expand,"Открыть крупнее "+name);
        expand.Click+=(_,_)=>ShowFormula();
        steps=new Button { Content="Шаги",Width=48,Height=26,FontSize=12,FontWeight=FontWeights.SemiBold,
            Margin=new Thickness(0,0,4,0),Padding=new Thickness(4,2,4,2),ToolTip="Показать шаги вычисления "+name,
            Foreground=Graph.BrushOf("#5344CC"),Background=Graph.BrushOf("#EFEDFF") };
        AutomationProperties.SetName(steps,"Показать шаги "+name);
        steps.Click+=(_,_)=>openSteps();
        SetColumn(steps,2);
        SetColumn(expand,3);
        Children.Add(Toggle);
        Children.Add(steps);
        Children.Add(expand);
        Result=CreateResult(color,18);
        Viewer=new FormulaViewer { Content=Result, MaxHeight=170 };
        Result.TextChanged+=(_,_)=>{
            steps.IsEnabled=Result.Text.Length!=0 && Result.Text!="—";
            Viewer.ScrollToHome();
            InvalidateMeasure();
        };
        Children.Add(Viewer);
    }

    MathEditor CreateResult(Brush color,double size)
    {
        var result=new MathEditor {
            IsReadOnly=true, IsUndoEnabled=false, MaxLength=0, FontSize=size, Foreground=color,
            Background=Brushes.Transparent, VerticalAlignment=VerticalAlignment.Center,
            HorizontalAlignment=HorizontalAlignment.Left,
            ToolTip="Двойной щелчок выделяет всю формулу. Ctrl+C копирует выделение."
        };
        AutomationProperties.SetName(result,label);
        return result;
    }

    protected override Size MeasureOverride(Size available)
    {
        bool stacked=Result.FormulaWidth+Toggle.Width+steps.Width+steps.Margin.Right+expand.Width+2>available.Width || Result.FormulaHeight>Viewer.MaxHeight;
        SetRow(Viewer,stacked ? 1 : 0);
        SetColumn(Viewer,stacked ? 0 : 1);
        SetColumnSpan(Viewer,stacked ? 4 : 1);
        // Move the equals sign to the fraction bar, even with an asymmetric numerator.
        double offset=stacked ? 0 : 2*Result.AxisOffset;
        Toggle.Margin=new Thickness(0,Math.Max(0,offset),0,Math.Max(0,-offset));
        return base.MeasureOverride(available);
    }

    void ShowFormula()
    {
        var enlarged=CreateResult(Result.Foreground,26);
        enlarged.Text=Result.Text;
        var owner=Window.GetWindow(this);
        var panel=new DockPanel { Margin=new Thickness(20) };
        var toolbar=new DockPanel { Margin=new Thickness(0,0,0,14) };
        var title=new TextBlock { Text=label,Foreground=Result.Foreground,FontFamily=new FontFamily("Cambria Math"),
            FontSize=23,VerticalAlignment=VerticalAlignment.Center };
        toolbar.Children.Add(title);
        var actions=new StackPanel { Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right };
        var smaller=new Button { Content="−",ToolTip="Уменьшить",FontSize=16, Width=34 };
        var bigger=new Button { Content="+",ToolTip="Увеличить",FontSize=16, Width=34 };
        var percent=new TextBlock { Text="100%",Width=48,TextAlignment=TextAlignment.Center,VerticalAlignment=VerticalAlignment.Center };
        var copy=new Button { Content="Копировать",Margin=new Thickness(10,0,0,0),
            Background=Graph.BrushOf("#EFEDFF"),Foreground=Graph.BrushOf("#5344CC") };
        int zoom=100;
        void Resize(int step)
        {
            zoom=Math.Clamp(zoom+step,60,240);
            percent.Text=zoom+"%";
            enlarged.FontSize=26*zoom/100d;
            smaller.IsEnabled=zoom>60;
            bigger.IsEnabled=zoom<240;
        }
        smaller.Click+=(_,_)=>Resize(-20);
        bigger.Click+=(_,_)=>Resize(20);
        copy.Click+=(_,_)=>{
            try
            {
                Clipboard.SetText(enlarged.Text);
                copy.Content="Скопировано";
            }
            catch (System.Runtime.InteropServices.ExternalException)
            {
                copy.Content="Повторить";
            }
        };
        actions.Children.Add(smaller);
        actions.Children.Add(percent);
        actions.Children.Add(bigger);
        actions.Children.Add(copy);
        toolbar.Children.Add(actions);
        DockPanel.SetDock(toolbar,Dock.Top);
        panel.Children.Add(toolbar);
        var hint=new TextBlock { Text="Ctrl + колесо — масштаб     Shift + колесо — прокрутка     Esc — закрыть",
            FontSize=12,Foreground=Brushes.DimGray,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,14,0,0) };
        DockPanel.SetDock(hint,Dock.Bottom);
        panel.Children.Add(hint);
        var viewer=new FormulaViewer { Content=enlarged,Background=Graph.BrushOf("#F7F8FC"),Padding=new Thickness(10) };
        enlarged.HorizontalAlignment=HorizontalAlignment.Center;
        enlarged.Background=Brushes.Transparent;
        panel.Children.Add(viewer);
        var dialog=new FormulaDialog {
            Owner=owner,Title="Plotter — "+label,Content=panel,ShowInTaskbar=false,
            WindowStartupLocation=WindowStartupLocation.CenterOwner,
            Width=Math.Clamp(enlarged.FormulaWidth+100,500,Math.Max(500,owner.ActualWidth*.9)),
            Height=Math.Clamp(enlarged.FormulaHeight+190,255,Math.Max(255,owner.ActualHeight*.85)),
            MinWidth=430,MinHeight=230
        };
        dialog.Resources.MergedDictionaries.Add(owner.Resources);
        dialog.Loaded+=(_,_)=>enlarged.Focus();
        dialog.PreviewMouseWheel+=(_,e)=>{
            if (Keyboard.Modifiers!=ModifierKeys.Control) return;
            Resize(20*Math.Sign(e.Delta));
            e.Handled=true;
        };
        dialog.ShowDialog();
    }

    internal sealed class FormulaDialog : Window
    {
        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            base.OnPreviewKeyDown(e);
            HandleShortcut(e);
        }

        internal void HandleShortcut(KeyEventArgs e)
        {
            if (e.Key==Key.Escape)
            {
                e.Handled=true;
                if(!e.IsRepeat) Close();
            }
            else if (Keyboard.Modifiers==ModifierKeys.None && Content is DerivationView view && view.Navigate(e.Key))
                e.Handled=true;
        }
    }

    internal sealed class FormulaViewer : ScrollViewer
    {
        public FormulaViewer()
        {
            HorizontalScrollBarVisibility=VerticalScrollBarVisibility=ScrollBarVisibility.Auto;
            Focusable=false;
        }

        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            if ((Keyboard.Modifiers & ModifierKeys.Shift)!=0 && ScrollableWidth>0)
            {
                ScrollToHorizontalOffset(HorizontalOffset-e.Delta);
                e.Handled=true;
            }
            else if (e.Delta>0 ? VerticalOffset>0 : VerticalOffset<ScrollableHeight)
                base.OnMouseWheel(e);
        }
    }
}
