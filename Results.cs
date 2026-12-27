using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Collections.Generic;
using System.Windows.Threading;

namespace Plotter;

public partial class MainWindow
{
    readonly DispatcherTimer analysisTimer = new() { Interval=TimeSpan.FromMilliseconds(150) };

    void SwitchTab(object sender,RoutedEventArgs e)
    {
        bool spans=sender==SpanButton;
        SpanResults.Visibility=spans ? Visibility.Visible : Visibility.Collapsed;
        Results.Visibility=spans ? Visibility.Collapsed : Visibility.Visible;
        foreach (var button in new[]{SpanButton,PointButton})
        {
            button.Background=button==sender ? Graph.BrushOf("#6353E4") : Brushes.White;
            button.Foreground=button==sender ? Brushes.White : Graph.BrushOf("#434962");
        }
        ResultsScroll.ScrollToTop();
    }

    void ShowIntervals(string title,List<Interval> spans,string positive,string negative,string flat)
    {
        var section=new StackPanel();
        SpanResults.Children.Add(new Border { Style=(Style)FindResource("panel"),Child=section,
            Margin=new Thickness(0,0,0,12),Padding=new Thickness(10) });
        section.Children.Add(new TextBlock { Text=title,FontWeight=FontWeights.SemiBold,Margin=new Thickness(2,0,0,5) });
        foreach (var span in spans.Take(100))
        {
            var row=new StackPanel { Margin=new Thickness(2,4,0,4), Background=Brushes.Transparent };
            row.Children.Add(new TextBlock { Text=span.Sign switch { 1=>positive,-1=>negative,_=>flat },
                FontWeight=FontWeights.SemiBold,FontSize=13,
                Foreground=span.Sign switch { 1=>Graph.BrushOf("#007E70"),-1=>Graph.BrushOf("#A04168"),_=>Brushes.DimGray } });
            row.Children.Add(new TextBlock { Text=$"({Graph.Num(span.Start)}; {Graph.Num(span.End)})",
                FontSize=13,TextWrapping=TextWrapping.Wrap });
            row.MouseEnter+=(_,_)=>{ Plot.Highlight=span; Plot.InvalidateVisual(); };
            row.MouseLeave+=(_,_)=>{ Plot.Highlight=null; Plot.InvalidateVisual(); };
            section.Children.Add(row);
        }
        if (spans.Count==0 || spans.Count>100)
            section.Children.Add(new TextBlock { Text=spans.Count==0 ? "Нет данных" : "Показаны первые 100",FontSize=13 });
    }

    void AnalysisClick(object sender,RoutedEventArgs e)
    {
        ResultsPanel.Visibility = ((CheckBox)sender).IsChecked==true ? Visibility.Visible : Visibility.Collapsed;
        QueueAnalysis();
    }

    void QueueAnalysis()
    {
        analysisTimer.Stop();
        Plot.Points.Clear();
        Plot.InvalidateVisual();
        Plot.Highlight=null;
        ResultsScroll.IsEnabled=false;
        if (ResultsPanel.Visibility==Visibility.Visible) analysisTimer.Start();
    }

    void Analyze()
    {
        analysisTimer.Stop();
        Results.Children.Clear();
        SpanResults.Children.Clear();
        InflectionResults.Children.Clear();
        ResultsScroll.IsEnabled=true;
        Plot.Points.Clear();
        Plot.InvalidateVisual();
        Heading.Text="Анализ";
        if (Plot.Selected is not { Visible:true, Eval: {} f } selected || Plot.ActualWidth<=0 || Plot.ActualHeight<=0)
        {
            Range.Text="Выберите видимую функцию с корректной формулой.";
            return;
        }
        Heading.Text=$"Анализ {selected.Name}(x)";
        double left=Plot.LeftX, right=Plot.RightX;
        Range.Text=$"x ∈ [{Graph.Num(left)}; {Graph.Num(right)}]";
        var hits=Analysis.Find(f,left,right);
        var spans=new Intervals(f,left,right,hits);
        ShowIntervals("Монотонность",spans.Monotonicity,"↗  Возрастает","↘  Убывает","Постоянна");
        ShowIntervals("Выпуклость",spans.Curvature,"∪  Выпукла вниз","∩  Выпукла вверх","Прямая");
        hits.AddRange(spans.Inflections);
        var others=Plot.Curves.Where(c=>c!=selected && c.Visible && c.Eval!=null).ToList();
        foreach (var c in others) hits.AddRange(Analysis.Find(f,left,right,c.Eval,c.Name));

        void Group(string title,Kind kind,string empty)
        {
            var items=hits.Where(t=>t.Kind==kind || (kind==Kind.Minimum && t.Kind==Kind.Maximum)).OrderBy(t=>t.X).ToList();
            var section=new StackPanel();
            var target=kind==Kind.Inflection ? InflectionResults : Results;
            target.Children.Add(new Border { Style=(Style)FindResource("panel"),Child=section,
                Margin=new Thickness(0,0,0,12),Padding=new Thickness(9,10,9,8) });
            var header = new StackPanel { Orientation=Orientation.Horizontal,Margin=new Thickness(3,0,0,6) };
            section.Children.Add(header);
            header.Children.Add(new TextBlock { Text="●  ",Foreground=Graph.Marker(kind) });
            header.Children.Add(new TextBlock { Text=$"{title}  ·  {items.Count}",FontWeight=FontWeights.SemiBold });
            foreach (var point in items.Take(100))
            {
                Plot.Points.Add(point);
                var label=point.Kind switch
                {
                    Kind.Minimum => "Мин.  ", Kind.Maximum => "Макс.  ",
                    Kind.Intersection => point.Other+"(x)  ", _ => ""
                };
                label+=kind==Kind.Root ? $"x = {Graph.Num(point.X)}" : $"({Graph.Num(point.X)}; {Graph.Num(point.Y)})";
                var button=new Button { Content=new TextBlock { Text=label,TextWrapping=TextWrapping.Wrap },
                    HorizontalAlignment=HorizontalAlignment.Left,Padding=new Thickness(4,5,4,5),FontSize=13,
                    ToolTip="Перейти к точке" };
                button.Click+=(_,_)=>{
                    StudyPanel.IsExpanded=true;
                    Input.Text=point.X.ToString("G12");
                    Plot.X=point.X;
                    Plot.Reveal(point.Y);
                    RefreshPoint();
                };
                section.Children.Add(button);
            }
            if (items.Count==0 || items.Count>100)
                section.Children.Add(new TextBlock { Text=items.Count==0 ? empty : "Показаны первые 100. Увеличьте масштаб.",
                    Foreground=Graph.BrushOf("#636981"),FontSize=13,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(3) });
        }
        Group("Корни",Kind.Root,"Отдельных корней не найдено");
        Group("Экстремумы",Kind.Minimum,"Локальных экстремумов не найдено");
        Group("Точки перегиба",Kind.Inflection,"Перегибов не найдено");
        Group("Пересечения",Kind.Intersection,others.Count==0 ? "Добавьте ещё один график" : "Отдельных пересечений не найдено");
    }
}
