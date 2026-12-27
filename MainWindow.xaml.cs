using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace Plotter;

public partial class MainWindow : Window
{
    static readonly string[] ColorsList = ["#6452E5","#009C89","#ED664A","#247ED7","#CB4297","#AB7700"];
    int serial;

    public MainWindow()
    {
        InitializeComponent();
        Width=Math.Min(Width,SystemParameters.WorkArea.Width);
        Height=Math.Min(Height,SystemParameters.WorkArea.Height);
        SetupKeys();
        IntegralPanel.Expanded+=(_,_)=>{ StudyPanel.IsExpanded=false; UpdateIntegral(); };
        IntegralPanel.Collapsed+=(_,_)=>UpdateIntegral();
        StudyPanel.Expanded+=(_,_)=>IntegralPanel.IsExpanded=false;
        Lower.TextChanged+=(_,_)=>UpdateIntegral();
        Upper.TextChanged+=(_,_)=>UpdateIntegral();
        Plot.Pick = x => { if(!IntegralPanel.IsExpanded) StudyPanel.IsExpanded=true; Input.Text = x.ToString("G9"); };
        Add("2sin(x)");
        Add("x^2/4-2");
        Plot.ViewChanged = QueueAnalysis;
        Plot.SizeChanged += (_,_) => QueueAnalysis();
        analysisTimer.Tick += (_,_) => Analyze();
        SelectCurve(Plot.Curves[0]);
    }
    void Add(string expression)
    {
        int id = serial++;
        var c = new Curve(id<5 ? "fghpq"[id].ToString() : "f"+(id+1), Graph.BrushOf(ColorsList[id%ColorsList.Length]))
        {
            FirstColor=Graph.BrushOf(id%2==0 ? "#C35810" : "#1471C1"),
            SecondColor=Graph.BrushOf(id%2==0 ? "#BE3384" : "#008089")
        };
        Plot.Curves.Add(c);
        var card = new Border { Style=(Style)FindResource("panel"), Padding=new Thickness(10,8,7,11),
            Margin=new Thickness(0,0,0,10), Tag=c };
        var stack = new StackPanel();
        card.Child = stack;
        var header = new DockPanel();
        stack.Children.Add(header);
        var toggle = new Button { Content="●", Foreground=c.Color, FontSize=20, Padding=new Thickness(3,0,8,0),
            ToolTip="Скрыть или показать график" };
        var remove = new Button { Content="×", FontSize=18, Padding=new Thickness(7,0,7,0), ToolTip="Удалить функцию" };
        DockPanel.SetDock(remove,Dock.Right);
        header.Children.Add(toggle);
        header.Children.Add(remove);
        header.Children.Add(new TextBlock { Text=c.Name+"(x)", Foreground=c.Color, FontWeight=FontWeights.SemiBold,
            VerticalAlignment=VerticalAlignment.Center, Cursor=Cursors.Hand });
        var box = new MathEditor { Margin=new Thickness(3,5,3,0), MinWidth=60,
            ToolTip="/ — дробь, ^ — степень. Tab или → — выйти из поля, ↑ и ↓ — части дроби" };
        BindEditor(c,box);
        stack.Children.Add(box);
        var error = new TextBlock { Foreground=Brushes.Firebrick, FontSize=12, TextWrapping=TextWrapping.Wrap, Visibility=Visibility.Collapsed };
        stack.Children.Add(error);
        var options=new StackPanel { Margin=new Thickness(4,6,0,0) };
        stack.Children.Add(options);
        Expr? expressionTree=null;
        TextBox AddDerivative(bool first)
        {
            var color=first ? c.FirstColor : c.SecondColor;
            var label=new StackPanel { Orientation=Orientation.Horizontal };
            label.Children.Add(new System.Windows.Shapes.Line {
                X1=0,X2=28,Y1=8,Y2=8,Stroke=color,StrokeThickness=2.3,
                StrokeDashCap=PenLineCap.Round,StrokeDashArray=first ? new DoubleCollection{3,2} : new DoubleCollection{0,2},
                Margin=new Thickness(2,0,6,0) });
            string name=c.Name+(first ? "′(x)" : "″(x)");
            label.Children.Add(new TextBlock { Text=name+" =",Foreground=color,FontWeight=FontWeights.SemiBold });
            var check=new CheckBox { Content=label,Width=92,Cursor=Cursors.Hand,
                VerticalContentAlignment=VerticalAlignment.Center,ToolTip=first ? "Первая производная" : "Вторая производная" };
            check.Checked+=Changed;
            check.Unchecked+=Changed;
            void Changed(object sender,RoutedEventArgs e)
            {
                if (first) c.ShowFirst=check.IsChecked==true;
                else c.ShowSecond=check.IsChecked==true;
                if (Plot.Selected!=c) SelectCurve(c);
                else RefreshPoint();
            }
            var row=new DerivativeRow(check,name,color,()=>{
                if (expressionTree!=null) DerivationView.Show(this,c,expressionTree,!first);
            });
            options.Children.Add(row);
            return row.Result;
        }
        var firstResult=AddDerivative(true);
        var secondResult=AddDerivative(false);
        var domain=new TextBlock { Margin=new Thickness(4,4,0,0),FontSize=11,Foreground=Graph.BrushOf("#636981"),
            TextWrapping=TextWrapping.Wrap,Visibility=Visibility.Collapsed };
        stack.Children.Add(domain);
        card.MouseLeftButtonDown += (_,_) => box.Focus();
        box.GotKeyboardFocus += (_,_) => SelectCurve(c);
        box.TextChanged += (_,_) =>
        {
            c.SetFormula(null);
            expressionTree=null;
            domain.Visibility=Visibility.Collapsed;
            error.Text = "";
            if (box.Text.Contains("()")) error.Text="Заполните пустое поле";
            else if (!string.IsNullOrWhiteSpace(box.Text))
                try {
                    var tree=new Formula(box.Text).Tree();
                    c.Tree=tree;
                    c.SetFormula(tree.Compile());
                    (firstResult.Text,secondResult.Text)=tree.Formulas();
                    expressionTree=tree;
                    if (tree.DomainHint() is {} hint)
                    {
                        domain.Text=hint;
                        domain.Visibility=Visibility.Visible;
                    }
                }
                catch (FormatException ex) { error.Text = ex.Message; }
            options.Visibility=c.Eval==null ? Visibility.Collapsed : Visibility.Visible;
            if (error.Text.Length>0) firstResult.Text=secondResult.Text="—";
            error.Visibility = error.Text.Length==0 ? Visibility.Collapsed : Visibility.Visible;
            QueueAnalysis();
            UpdateIntegral();
            RefreshPoint();
        };
        toggle.Click += (_,_) =>
        {
            c.Visible = !c.Visible;
            options.IsEnabled=c.Visible;
            toggle.Content = c.Visible ? "●" : "○";
            SelectCurve(c.Visible ? c : Plot.Selected==c ? Plot.Curves.FirstOrDefault(v=>v.Visible) : Plot.Selected);
        };
        remove.Click += (_,_) =>
        {
            editors.Remove(c);
            Plot.Curves.Remove(c);
            Rows.Children.Remove(card);
            SelectCurve(Plot.Selected==c ? Plot.Curves.FirstOrDefault(v=>v.Visible) : Plot.Selected);
        };
        Rows.Children.Add(card);
        box.Text = expression;
        if (expression=="") { box.Focus(); box.BringIntoView(); }
    }
    void SelectCurve(Curve? c)
    {
        Plot.Selected = c;
        UpdateIntegral();
        if (c!=null) activeEditor=editors[c];
        QueueAnalysis();
        foreach (Border row in Rows.Children)
            row.BorderBrush = row.Tag==c ? c!.Color : Graph.BrushOf("#DFE2ED");
        RefreshPoint();
    }
    void RefreshPoint()
    {
        if (Plot == null) return;
        var c = Plot.Selected;
        string name = c?.Name ?? "f";
        var x = Plot.X;
        var data=double.IsFinite(x) ? c?.Evaluate?.Invoke(x) : null;
        Value.Foreground = c?.Color ?? Brushes.Gray;
        Value.Text = $"{name}(x)     {Graph.Num(data?.Value ?? double.NaN)}";
        Slope.Text = $"{name}′(x)    {Graph.Num(data?.First ?? double.NaN)}";
        Second.Text = $"{name}″(x)   {Graph.Num(data?.Second ?? double.NaN)}";
        Slope.Foreground=c?.FirstColor ?? Brushes.Gray;
        Second.Foreground=c?.SecondColor ?? Brushes.Gray;
        Plot.InvalidateVisual();
    }
    void PointChanged(object sender, TextChangedEventArgs e)
    {
        if (Plot==null) return;
        Plot.X = double.TryParse(Input.Text.Replace(',','.'),System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture,out var x) ? x : double.NaN;
        RefreshPoint();
    }
    void AddClick(object sender,RoutedEventArgs e) => Add("");
    void GridClick(object sender,RoutedEventArgs e) { Plot.GridEnabled=((CheckBox)sender).IsChecked==true; Plot.InvalidateVisual(); }
    void TangentClick(object sender,RoutedEventArgs e) { Plot.Tangent=((CheckBox)sender).IsChecked==true; Plot.InvalidateVisual(); }
    void ZoomIn(object sender,RoutedEventArgs e) => Plot.Zoom(1.4);
    void ZoomOut(object sender,RoutedEventArgs e) => Plot.Zoom(1/1.4);
    void Reset(object sender,RoutedEventArgs e) => Plot.Reset();
    void HelpClick(object sender,RoutedEventArgs e) => MessageBox.Show(this,
        "F11 — переключить полноэкранный режим, Esc — выйти из него. Ctrl+N — добавить функцию, Enter — перейти к следующей.\n\n" +
        "Нажмите / для дроби, ^ для степени или √ на панели для корня. Стрелки ↑ и ↓ переключают части дроби. Tab или → в конце поля возвращает к основной строке. Двойной щелчок выделяет формулу. Копирование и вставка работают в текстовой записи.\n\n" +
        "Введите формулу, например 2sin(x), x^3 - 3x или 1/(x-2).\n" +
        "Доступны +, -, *, /, ^, скобки, pi, π, e, sqrt, abs, exp, ln, log (по основанию 10), sin, cos, tan, asin, acos, atan. Углы в радианах.\n\n" +
        "Выберите поле функции, затем щёлкните на плоскости или введите x. Цветной кружок скрывает и показывает кривую.\n\n" +
        "Панель «Анализ» ищет отдельные корни, локальные минимумы и максимумы выбранной функции, а также пересечения с другими видимыми графиками. Область поиска — текущий интервал x. Нажмите на результат, чтобы выбрать точку.\n\n" +
        "На вкладке «Промежутки» наведите курсор на строку для подсветки. ∪ — наклон растёт, ∩ — наклон убывает. Розовые кольца отмечают смену выпуклости. Границы промежутков показаны без включения концов.\n\n" +
        "Включите f′(x) и f″(x) под формулой. Штрихи показывают первую производную, точки — вторую. Нажмите «Шаги» для разбора правил, подстановок и упрощений. В режиме «По одному шагу» перемещайтесь стрелками ← и →.\n\n" +
        "Двойной щелчок по производной выделяет её формулу. Ctrl+C копирует её как текст. Кнопка справа открывает увеличенный вид. Ctrl и колесо меняют масштаб формулы, Shift и колесо прокручивают её по горизонтали. Ограничения области определения сохраняются и после упрощения.\n\n" +
        "Поиск приближённый. Прочерк означает, что значение недоступно. Близкие точки, разрывы и быстрые колебания могут быть пропущены. Попробуйте увеличить масштаб.",
        "Справка по Plotter");
    void Export(object sender,RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog { FileName="График.png", Filter="PNG|*.png" };
        if (dialog.ShowDialog(this)!=true) return;
        try { SaveImage(Plot,dialog.FileName,2); }
        catch (Exception ex) { MessageBox.Show(this,ex.Message,"Не удалось сохранить график"); }
    }
    static void SaveImage(FrameworkElement view,string path,int scale)
    {
        var bitmap = new RenderTargetBitmap((int)view.ActualWidth*scale,(int)view.ActualHeight*scale,
            96*scale,96*scale,PixelFormats.Pbgra32);
        bitmap.Render(view);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bitmap));
        using var file = File.Create(path);
        png.Save(file);
    }
    [STAThread]
    public static void Main(string[] args)
    {
        var app = new Application();
        var window = new MainWindow();
        if (args.Contains("--test"))
        {
            Tests.Run();
            var math=window.editors[window.Plot.Curves[0]];
            math.SelectAll();
            math.Structure("/");
            if (math.Text!="(2sin(x))/()" || math.CaretIndex!=11) throw new Exception("Fraction");
            math.SelectedText="3";
            math.Clear();
            math.Structure("/");
            math.SelectedText="x";
            math.CaretIndex=2;
            if (!math.Navigate(Key.Down) || math.CaretIndex!=5) throw new Exception("Denominator");
            math.Structure("√");
            if (math.Text!="(x)/(sqrt())" || math.CaretIndex!=10) throw new Exception("Nested root");
            math.SelectedText="x";
            math.CaretIndex=11;
            math.Structure("^");
            math.SelectedText="2";
            math.CaretIndex=14;
            if (!math.Navigate(Key.Tab) || math.CaretIndex!=15 || !math.Navigate(Key.Tab) || math.CaretIndex!=16 ||
                !math.Navigate(Key.Tab) || math.CaretIndex!=17) throw new Exception("Nested navigation");
            math.Clear();
            math.Structure("√");
            if (!math.Navigate(Key.Back) || math.Text!="") throw new Exception("Remove root");
            math.Text="sqrt(x^2+1)/(x+2)";
            if (Math.Abs(window.Plot.Curves[0].Eval!(0)-.5)>1e-8) throw new Exception("Typeset evaluation");
            window.SetFullscreen(true);
            if (window.WindowState!=WindowState.Maximized || window.WindowStyle!=WindowStyle.None)
                throw new Exception("Fullscreen");
            window.SetFullscreen(false);
            if (window.WindowState!=WindowState.Normal || window.WindowStyle!=WindowStyle.SingleBorderWindow)
                throw new Exception("Restore");
            var editor=new TextBox { Text="x+1",MaxLength=256 };
            editor.SelectAll();
            Insert(editor,"sin(#)");
            if (editor.Text!="sin(x+1)") throw new Exception("Selection");
            editor.SelectAll();
            Insert(editor,"^2");
            if (editor.Text!="(sin(x+1))²") throw new Exception("Power");
            editor.Clear();
            Insert(editor,"sqrt(#)");
            if (editor.Text!="sqrt(x)" || editor.SelectedText!="x") throw new Exception("Template");
            window.SetFullscreen(true);
            var card=(StackPanel)((Border)window.Rows.Children[0]).Child;
            var switches=(StackPanel)card.Children[3];
            foreach (DerivativeRow row in switches.Children) row.Toggle.IsChecked=true;
            if (!window.Plot.Curves[0].ShowFirst || !window.Plot.Curves[0].ShowSecond)
                throw new Exception("Derivative controls");
            var view = (FrameworkElement)window.Content;
            view.Measure(new Size(1340,740));
            view.Arrange(new Rect(0,0,1340,740));
            view.UpdateLayout();
            Tests.CheckDerivativeView(switches,math,view);
            window.Analyze();
            view.UpdateLayout();
            SaveImage(view,"preview.png",1);
            var demo=new DerivationView(window.Plot.Curves[0],new Formula("sin(x^2)").Tree(),false);
            demo.Resources.MergedDictionaries.Add(window.Resources);
            void DrawSteps()
            {
                demo.Measure(new Size(830,826));
                demo.Arrange(new Rect(0,0,830,826));
                demo.UpdateLayout();
            }
            DrawSteps();
            SaveImage(demo,"steps.png",1);
            demo.Second.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            DrawSteps();
            SaveImage(demo,"steps-second.png",1);
            demo.Single.IsChecked=true;
            demo.Single.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(demo.Cards.Children.Count!=1 || demo.Summary.Visibility==Visibility.Visible)
                throw new Exception("Single step mode");
            if(!demo.Navigate(Key.Right) || demo.Previous.IsEnabled==false || !demo.Navigate(Key.Left) || demo.Previous.IsEnabled)
                throw new Exception("Step navigation");
            for(int i=0;i<10 && demo.Next.IsEnabled;i++) demo.Next.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(demo.Summary.Visibility!=Visibility.Visible) throw new Exception("Missing answer");
            DrawSteps();
            SaveImage(demo,"steps-single.png",1);
            math.Text="2sin(x)";
            foreach (DerivativeRow row in switches.Children) row.Toggle.IsChecked=false;
            window.Lower.Text="-pi";
            window.Upper.Text="pi";
            window.IntegralPanel.IsExpanded=true;
            view.UpdateLayout();
            window.Analyze();
            view.UpdateLayout();
            SaveImage(view,"integral.png",1);
            var solution=IntegralSolution(window.Plot.Selected!.Tree!,window.Plot.Region!);
            solution.Measure(new Size(740,720));
            solution.Arrange(new Rect(0,0,740,720));
            solution.UpdateLayout();
            SaveImage(solution,"integral-steps.png",1);
            return;
        }
        window.SetFullscreen(true);
        app.Run(window);
    }
}
