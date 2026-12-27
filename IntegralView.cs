using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;

namespace Plotter;

public partial class MainWindow
{
    void UpdateIntegral()
    {
        Plot.Region=null;
        Plot.InvalidateVisual();
        if(!IntegralPanel.IsExpanded) return;
        AreaValue.Text="";
        IntegralSteps.IsEnabled=false;
        IntegralValue.Text="Выберите видимую функцию.";
        if(Plot.Selected is not {Visible:true,Eval:{} f} c) return;
        try
        {
            var a=new Formula(Lower.Text).Tree().Bound();
            var b=new Formula(Upper.Text).Tree().Bound();
            var area=Integral.Compute(f,a,b);
            Plot.Region=area;
            IntegralValue.Text=$"∫ {c.Name}(x) dx  ≈  {Graph.Num(area.Value)}";
            AreaValue.Text="Площадь  ≈  "+Graph.Num(area.Area);
            IntegralSteps.IsEnabled=true;
        }
        catch(FormatException ex){ IntegralValue.Text=ex.Message; }
    }

    void ShowIntegral(object sender,RoutedEventArgs e)
    {
        if(Plot.Region is not {} area || Plot.Selected?.Tree is not {} tree) return;
        var dialog=new DerivativeRow.FormulaDialog {
            Owner=this,Title="Plotter — Определённый интеграл",WindowStartupLocation=WindowStartupLocation.CenterOwner,
            Width=Math.Min(760,ActualWidth*.92),Height=Math.Min(785,ActualHeight*.9),
            Content=IntegralSolution(tree,area),ShowInTaskbar=false };
        dialog.Resources.MergedDictionaries.Add(Resources);
        dialog.ShowDialog();
    }

    internal static ScrollViewer IntegralSolution(Expr tree,Integral area)
    {
        var body=new StackPanel { Margin=new Thickness(22) };
        void Line(string text,bool title=false)=>body.Children.Add(new TextBlock {
            Text=text,TextWrapping=TextWrapping.Wrap,FontSize=title?17:14,
            FontWeight=title?FontWeights.SemiBold:FontWeights.Normal,Foreground=Graph.BrushOf(title?"#312C60":"#444A63"),
            Margin=new Thickness(0,title?14:5,0,4) });
        void MathLine(string text)=>body.Children.Add(new DerivativeRow.FormulaViewer {
            Content=new MathEditor { IsReadOnly=true,Text=text,Foreground=Graph.BrushOf("#5344CC"),
                Background=Brushes.Transparent,FontSize=20,HorizontalAlignment=HorizontalAlignment.Left },
            Padding=new Thickness(8),Margin=new Thickness(0,5,0,4),Background=Graph.BrushOf("#F4F3FF") });
        string N(double x)=>Graph.Num(x);
        double a=area.A,b=area.B;
        Line($"1. Интегрируем от {N(a)} до {N(b)}",true);
        MathLine("f(x) = "+tree.Written);
        if(a>b) Line("Верхняя граница меньше нижней. При перестановке границ интеграл меняет знак.");
        if(a==b) Line("Границы совпадают. Длина промежутка, интеграл и площадь равны нулю.");
        else
        {
            var rules=new List<string>();
            Expr? primitive=null;
            try { primitive=tree.Primitive(rules); }
            catch(FormatException) { }
            var F=primitive?.Compile();
            double fa=F?.Invoke(a).Value??double.NaN, fb=F?.Invoke(b).Value??double.NaN;
            if(primitive!=null && Math.Abs(fb-fa-area.Value)<=1e-6*Math.Max(1,area.Area))
            {
                Line("2. Находим первообразную",true);
                foreach(string rule in rules.Distinct()) Line(rule);
                MathLine("F(x) = "+primitive.Written);
                Line("Постоянная интегрирования сократится при вычитании.");
                Line("3. Применяем формулу Ньютона — Лейбница",true);
                Line($"F(a) = F({N(a)}) ≈ {N(fa)}     ·     F(b) = F({N(b)}) ≈ {N(fb)}");
                Line($"F(b) − F(a) ≈ {N(fb)} − ({N(fa)}) ≈ {N(area.Value)}");
            }
            else
            {
                Line("2. Используем составную формулу Симпсона",true);
                Line("Делим промежуток на чётное число частей n. Шаг h = (b − a) / n. На каждой паре частей заменяем график параболой через три точки.");
                Line("Крайние значения берём с весом 1, нечётные с весом 4, остальные с весом 2. Сумму умножаем на h / 3.");
                double h=(b-a)/8;
                var f=tree.Compile();
                Line($"При n = 8 шаг h ≈ {N(h)}. Вклад первых двух частей вычисляем так.");
                Line($"{N(h)} / 3 × ({N(f(a).Value)} + 4 × ({N(f(a+h).Value)}) + ({N(f(a+2*h).Value)})) ≈ {N(h/3*(f(a).Value+4*f(a+h).Value+f(a+2*h).Value))}");
                Line("3. Удваиваем число частей до стабилизации",true);
                foreach(var row in area.History)
                    Line($"n = {row.N}     ·     Интеграл ≈ {N(row.I)}     ·     Площадь ≈ {N(row.S)}");
            }
            Line("4. Сравниваем интеграл и площадь",true);
            double oriented=a>b ? -area.Value : area.Value;
            Line("Для площади берём модуль функции и идём слева направо. Участки ниже оси X тоже дают положительный вклад.");
            Line($"Выше оси ≈ {N((area.Area+oriented)/2)}     ·     Ниже оси ≈ {N((area.Area-oriented)/2)}");
        }
        Line($"Интеграл ≈ {N(area.Value)}     ·     Площадь ≈ {N(area.Area)}",true);
        Line("Численная проверка рассчитана на непрерывные функции. Узкие пики и разрывы могут быть пропущены.");
        return new ScrollViewer { Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Background=Brushes.White };
    }
}
