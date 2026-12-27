using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Plotter;

public partial class DerivationView : UserControl
{
    readonly Expr expression;
    readonly Curve curve;
    Derivation calculation=null!;
    int index;
    bool second;
    static readonly Brush Accent=Graph.BrushOf("#5949D6");
    static readonly Brush Ink=Graph.BrushOf("#232840");
    static readonly Brush Pale=Graph.BrushOf("#EFEDFF");

    internal static void Show(Window owner,Curve curve,Expr expression,bool second)
    {
        var view=new DerivationView(curve,expression,second);
        var dialog=new DerivativeRow.FormulaDialog {
            Owner=owner,Title=$"Plotter — Дифференцирование {curve.Name}(x)",Content=view,ShowInTaskbar=false,
            WindowStartupLocation=WindowStartupLocation.CenterOwner,
            Width=Math.Min(850,owner.ActualWidth*.94),Height=Math.Min(875,owner.ActualHeight*.92),
            MinWidth=600,MinHeight=470
        };
        dialog.Resources.MergedDictionaries.Add(owner.Resources);
        dialog.ShowDialog();
    }

    internal DerivationView(Curve curve,Expr expression,bool second)
    {
        this.expression=expression;
        this.curve=curve;
        InitializeComponent();
        LoadOrder(second);
    }

    void LoadOrder(bool orderTwo)
    {
        second=orderTwo;
        index=0;
        calculation=expression.DeriveSteps(second);
        // On large trees build one step at a time until the reader requests the full list.
        if (calculation.Steps.Count>20) Single.IsChecked=true;
        First.Background=second ? Brushes.White : Accent;
        First.Foreground=second ? Ink : Brushes.White;
        Second.Background=second ? Accent : Brushes.White;
        Second.Foreground=second ? Brushes.White : Ink;
        Prompt.Text=second ? "Берём найденную первую производную и дифференцируем её ещё раз по x."
            : "Найдём производную исходной функции по x.";
        var name=curve.Name;
        Given.Content=Formula(name+(second ? "′(x) = " : "(x) = ")+calculation.Input,20,Ink);
        Answer.Content=Formula(name+(second ? "″(x) = " : "′(x) = ")+calculation.Result,21,
            second ? curve.SecondColor : curve.FirstColor);
        Restriction.Text=expression.DomainHint()??"";
        Restriction.Visibility=Restriction.Text.Length==0 ? Visibility.Collapsed : Visibility.Visible;
        Copy.Content="Копировать ответ";
        Display();
    }

    static ScrollViewer Formula(string text,double size,Brush color)
    {
        var box=new MathEditor {
            IsReadOnly=true,MaxLength=0,IsUndoEnabled=false,FontSize=size,Foreground=color,Background=Brushes.Transparent,
            HorizontalAlignment=HorizontalAlignment.Left,Text=text,ToolTip="Двойной щелчок выделяет всю запись. Ctrl+C копирует текст."
        };
        AutomationProperties.SetName(box,text);
        return new DerivativeRow.FormulaViewer { Content=box, MaxHeight=148 };
    }

    static Border Card(int number,DerivationStep step)
    {
        var content=new StackPanel();
        var heading=new DockPanel();
        heading.Children.Add(new Border { Background=Pale,CornerRadius=new CornerRadius(14),MinWidth=28,Height=28,
            Child=new TextBlock { Text=number.ToString(),Foreground=Accent,FontWeight=FontWeights.SemiBold,
                VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center } });
        heading.Children.Add(new TextBlock { Text=step.Title, FontSize=16,FontWeight=FontWeights.SemiBold,
            Margin=new Thickness(10,0,0,0),VerticalAlignment=VerticalAlignment.Center,TextWrapping=TextWrapping.Wrap });
        content.Children.Add(heading);
        var details=new StackPanel { Margin=new Thickness(38,3,0,0) };
        if (step.Rule!="") details.Children.Add(Formula(step.Rule,17,Accent));
        details.Children.Add(new TextBlock { Text=step.Explanation,TextWrapping=TextWrapping.Wrap,
            Margin=new Thickness(0,4,0,8),Foreground=Graph.BrushOf("#4A526C"),LineHeight=21 });
        if(step.Parameters.Length>0)
        {
            var parameters=new WrapPanel();
            foreach(string binding in step.Parameters)
            {
                var formula=Formula(binding,17,Ink);
                formula.Margin=new Thickness(0,0,22,7);
                parameters.Children.Add(formula);
            }
            details.Children.Add(parameters);
        }

        string source=step.IsSimplification ? step.Source : $"({step.Source})′";
        bool showWork=step.Substitution.Length>0 && step.Substitution!=step.Result;
        var work=new StackPanel();
        var line=Formula(source+" = "+(showWork ? step.Substitution : step.Result),19,Ink);
        work.Children.Add(line);
        if (showWork)
        {
            var simplified=Formula("= "+step.Result,19,Ink);
            simplified.Margin=new Thickness(0,4,0,0);
            work.Children.Add(simplified);
        }
        details.Children.Add(new Border { Background=Graph.BrushOf("#F7F8FC"),Padding=new Thickness(10,6,10,6),
            CornerRadius=new CornerRadius(7),Child=work });
        content.Children.Add(details);
        return new Border { Background=Brushes.White, BorderBrush=Graph.BrushOf("#DFE2ED"),
            BorderThickness=new Thickness(1), Padding=new Thickness(15,12,15,14), CornerRadius=new CornerRadius(11),
            Margin=new Thickness(0,0,0,12),Child=content };
    }

    void Display()
    {
        bool single=Single.IsChecked==true;
        var steps=calculation.Steps;
        Cards.Children.Clear();
        if(single) Cards.Children.Add(Card(index+1,steps[index]));
        else for(int i=0;i<steps.Count;i++) Cards.Children.Add(Card(i+1,steps[i]));
        Scroll.ScrollToHome();
        Navigation.Visibility=single ? Visibility.Visible : Visibility.Collapsed;
        Counter.Text=$"Шаг {index+1} из {steps.Count}";
        Previous.IsEnabled=index>0;
        Next.IsEnabled=index+1<steps.Count;
        Next.Opacity=Next.IsEnabled ? 1 : .45;
        Previous.Opacity=Previous.IsEnabled ? 1 : .45;
        Summary.Visibility=!single || !Next.IsEnabled ? Visibility.Visible : Visibility.Collapsed;
    }
    void Move(int delta)
    {
        int next=index+delta;
        if(next<0 || next>=calculation.Steps.Count) return;
        index=next;
        Display();
    }
    internal bool Navigate(Key key)
    {
        if (Single.IsChecked!=true || key is not (Key.Left or Key.Right)) return false;
        Move(key==Key.Left ? -1 : 1);
        return true;
    }
    void ChangeOrder(object sender,RoutedEventArgs e)=>LoadOrder(sender==Second);
    void ChangeMode(object sender,RoutedEventArgs e) { index=0; Display(); }
    void Back(object sender,RoutedEventArgs e)=>Move(-1);
    void Forward(object sender,RoutedEventArgs e)=>Move(1);
    void CopyResult(object sender,RoutedEventArgs e)
    {
        try { Clipboard.SetText(calculation.Result); Copy.Content="Скопировано"; }
        catch (System.Runtime.InteropServices.ExternalException) { Copy.Content="Повторить"; }
    }
}
