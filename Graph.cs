using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using static System.Math;

namespace Plotter;

sealed class Curve(string name, Brush color)
{
    public string Name => name;
    internal Expr? Tree;
    public Brush Color => color;
    public Func<double,double>? Eval { get; private set; }
    public Func<double,Jet>? Evaluate { get; private set; }
    public bool ShowFirst, ShowSecond;
    public Brush FirstColor { get; init; } = Brushes.DarkOrange;
    public Brush SecondColor { get; init; } = Brushes.DeepPink;
    public void SetFormula(Func<double,Jet>? formula)
    {
        Evaluate=formula;
        Eval=formula==null ? null : x=>formula(x).Value;
    }
    public bool Visible = true;
}

public sealed class Graph : FrameworkElement
{
    internal readonly List<Curve> Curves = [];
    internal Curve? Selected;
    internal bool GridEnabled = true, Tangent;
    internal double X = 1;
    internal Action<double>? Pick;
    internal Action? ViewChanged;
    internal readonly List<Hit> Points = [];
    internal Interval? Highlight;
    internal Integral? Region;
    internal double LeftX => cx-ActualWidth/(2*Scale);
    internal double RightX => cx+ActualWidth/(2*Scale);
    internal void Reveal(double y)
    {
        if (Abs(y-cy)*Scale>ActualHeight/2-45 && Abs(y)<1e10) cy=y;
        InvalidateVisual();
    }
    double cx, cy, zoom = 1;
    double Scale => Min(ActualWidth / 13, ActualHeight / 9) * zoom;
    Point down, last;
    bool moved;
    static readonly Brush Ink = BrushOf("#5C647C");
    static readonly Pen Minor = new(BrushOf("#F2F4F9"),1);
    static readonly Pen Major = new(BrushOf("#E3E7F1"),1);
    static readonly Pen Axis = new(BrushOf("#939BB1"),1.3);
    internal static Brush BrushOf(string hex) => (Brush)new BrushConverter().ConvertFromString(hex)!;
    internal static string Num(double n) => double.IsFinite(n) ? (Abs(n)<1e-12 ? "0" : n.ToString("G7")) : "—";

    internal void Reset() { cx = cy = 0; zoom = 1; ViewChanged?.Invoke(); InvalidateVisual(); }
    internal void Zoom(double factor, Point? anchor = null)
    {
        var old = Scale;
        zoom = Clamp(zoom*factor, 0.0001, 10000);
        if (anchor is Point p)
        {
            cx += (p.X-ActualWidth/2)*(1/old-1/Scale);
            cy -= (p.Y-ActualHeight/2)*(1/old-1/Scale);
        }
        ViewChanged?.Invoke();
        InvalidateVisual();
    }
    protected override void OnMouseWheel(MouseWheelEventArgs e) => Zoom(Pow(1.18,e.Delta/120d),e.GetPosition(this));
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        down = last = e.GetPosition(this);
        moved = false;
        CaptureMouse();
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (!IsMouseCaptured) return;
        var p = e.GetPosition(this);
        if (!moved && (p-down).Length < 3) return;
        moved = true;
        cx -= (p.X-last.X)/Scale;
        cy += (p.Y-last.Y)/Scale;
        last = p;
        ViewChanged?.Invoke();
        InvalidateVisual();
    }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (!IsMouseCaptured) return;
        ReleaseMouseCapture();
        if (!moved) Pick?.Invoke(cx+(down.X-ActualWidth/2)/Scale);
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight, s = Scale;
        if (w<120 || h<90) return;
        var bounds = new Rect(0,0,w,h);
        dc.PushClip(new RectangleGeometry(bounds));
        dc.DrawRectangle(Brushes.White,null,bounds);
        double ox = w/2-cx*s, oy = h/2+cy*s;
        double unit = Pow(10, Floor(Log10(60/s)));
        double ratio = 60/s/unit;
        double step = unit*(ratio<=1 ? 1 : ratio<=2 ? 2 : ratio<=5 ? 5 : 10);
        FormattedText Label(string str, Brush color, double size = 12) =>
            new(str,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,new Typeface("Segoe UI"),size,color,
                VisualTreeHelper.GetDpi(this).PixelsPerDip);
        void Lines(bool vertical)
        {
            double origin = vertical ? ox : oy, gap = step*s/5;
            for (double i = Ceiling(-origin/gap); origin+i*gap <= (vertical?w:h); i++)
            {
                double p = Round(origin+i*gap)+.5;
                bool major = i%5 == 0;
                if (GridEnabled && i!=0)
                    dc.DrawLine(major ? Major : Minor,
                        vertical ? new(p,0) : new(0,p), vertical ? new(p,h) : new(w,p));
                if (!major || (!vertical && i==0)) continue;
                var t = Label(Num((vertical?1:-1)*i*step/5),Ink);
                dc.DrawText(t,vertical ? new(p-t.Width/2-(i==0?10:0),Clamp(oy+6,4,h-22))
                    : new(Clamp(ox-9-t.Width,4,w-t.Width-4),p-9));
            }
        }
        Lines(true); Lines(false);
        dc.DrawLine(Axis,new(ox,0),new(ox,h));
        dc.DrawLine(Axis,new(0,oy),new(w,oy));
        if (oy>22 && oy<h) dc.DrawText(Label("x",Ink,15),new(w-19,oy-24));
        if (ox>0 && ox<w-24) dc.DrawText(Label("y",Ink,15),new(ox+9,6));
        if (Region is {} area && Selected?.Eval is {} integrand)
        {
            double left=Max(0,ox+Min(area.A,area.B)*s),right=Min(w,ox+Max(area.A,area.B)*s);
            if(right>left)
            {
                double baseline=Clamp(oy,-1,h+1);
                var shape=new StreamGeometry();
                using(var g=shape.Open())
                {
                    g.BeginFigure(new(left,baseline),true,true);
                    for(double px=left;;px=Min(right,px+.5))
                    {
                        double val=integrand((px-ox)/s);
                        g.LineTo(new(px,double.IsFinite(val) ? Clamp(oy-val*s,-1,h+1) : baseline),true,false);
                        if(px>=right) break;
                    }
                    g.LineTo(new(right,baseline),true,false);
                }
                double split=Clamp(oy,0,h);
                dc.PushClip(new RectangleGeometry(new Rect(0,0,w,split)));
                dc.DrawGeometry(BrushOf("#4900B58A"),null,shape);
                dc.Pop();
                dc.PushClip(new RectangleGeometry(new Rect(0,split,w,h-split)));
                dc.DrawGeometry(BrushOf("#50ED5284"),null,shape);
                dc.Pop();
                foreach(double bound in new[]{area.A,area.B})
                {
                    double p=ox+bound*s;
                    if(p>=0 && p<=w) dc.DrawLine(new Pen(Ink,1.4){DashStyle=DashStyles.Dash},
                        new(p,baseline),new(p,Clamp(oy-integrand(bound)*s,-1,h+1)));
                }
            }
        }
        void Draw(Func<double,double> f, Pen pen, bool derivative=false)
        {
            var path = new StreamGeometry();
            using (var g = path.Open())
            {
                bool connected = false;
                double previous = double.NaN;
                for (double p=0;p<=w;p+=.5)
                {
                    double y = oy-f((p-ox)/s)*s;
                    if (double.IsFinite(y) && y>=-h && y<=2*h)
                    {
                        bool gap=!connected || Abs(y-previous)>h;
                        if (derivative && !gap && Abs(y-previous)>2)
                        {
                            double middle=oy-f((p-.25-ox)/s)*s;
                            gap=!double.IsFinite(middle) || Abs(middle-(y+previous)/2)>.2*Abs(y-previous);
                        }
                        if (gap) g.BeginFigure(new(p,y),false,false);
                        else g.LineTo(new(p,y),true,false);
                        connected = true;
                    }
                    else connected = false;
                    previous = y;
                }
            }
            path.Freeze();
            dc.DrawGeometry(null,pen,path);
        }
        foreach (var c in Curves)
        {
            if (!c.Visible || c.Eval==null || c.Evaluate is not {} eval) continue;
            Draw(c.Eval,new Pen(c.Color,c==Selected?3:2.5));
            if (c.ShowFirst) Draw(x=>eval(x).First,new Pen(c.FirstColor,2.3){DashStyle=DashStyles.Dash},true);
            if (c.ShowSecond) Draw(x=>eval(x).Second,new Pen(c.SecondColor,2.5){DashStyle=DashStyles.Dot,DashCap=PenLineCap.Round},true);
        }
        if (Highlight is {} span && Selected?.Eval is {} active)
        {
            double x1=ox+span.Start*s, x2=ox+span.End*s;
            var strip=new Rect(x1,0,x2-x1,h);
            dc.DrawRectangle(BrushOf("#126352E4"),null,strip);
            dc.PushClip(new RectangleGeometry(strip));
            Draw(active,new Pen(Selected.Color,5));
            dc.Pop();
        }
        foreach (var hit in Points)
        {
            var point = new Point(ox+hit.X*s,oy-hit.Y*s);
            if (!bounds.Contains(point)) continue;
            var brush = Marker(hit.Kind);
            if (hit.Kind==Kind.Inflection)
                dc.DrawEllipse(null,new Pen(brush,2.5),point,8,8);
            else dc.DrawEllipse(brush,new Pen(Brushes.White,1.8),point,5.5,5.5);
        }
        if (Selected is { Visible:true, Eval: {} f } curve && double.IsFinite(X))
        {
            double value = f(X), px = ox+X*s, py = oy-value*s;
            if (Tangent)
            {
                double slope = curve.Evaluate!(X).First;
                if (double.IsFinite(slope)) Draw(x=>value+slope*(x-X),new Pen(Ink,1.6){DashStyle=DashStyles.Dash});
            }
            if (bounds.Contains(new Point(px,py)))
            {
                dc.DrawLine(new Pen(curve.Color,1){DashStyle=DashStyles.Dash},new(px,oy),new(px,py));
                dc.DrawEllipse(curve.Color,new Pen(Brushes.White,2),new(px,py),6,6);
                var t = Label($"({Num(X)};  {Num(value)})",Brushes.White,13);
                bool rising = f(X+1/s)>value;
                bool left = rising == (py>=44);
                double tx = Max(4,Min(left ? px-t.Width-31 : px+11,w-t.Width-24)), ty = py<44 ? py+10 : py-41;
                dc.DrawRoundedRectangle(curve.Color,null,new(tx,ty,t.Width+20,30),7,7);
                dc.DrawText(t,new(tx+10,ty+5));
            }
        }
        dc.Pop();
    }
    internal static Brush Marker(Kind kind) => kind switch
    {
        Kind.Root => Brushes.RoyalBlue,
        Kind.Intersection => Brushes.DarkCyan,
        Kind.Inflection => Brushes.DeepPink,
        _ => Brushes.DarkOrange
    };
}
