using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Plotter;

static class Tests
{
    internal static void CheckDerivativeView(StackPanel panel, MathEditor input, FrameworkElement view)
    {
        var first=(DerivativeRow)panel.Children[0];
        var second=(DerivativeRow)panel.Children[1];
        var longFormula=second.Result;
        if (longFormula.FormulaWidth<=panel.ActualWidth ||
            second.Viewer.ScrollableWidth<=0)
            throw new Exception("Expected horizontal scrolling for nested quotient");
        foreach (var source in new[]{"1/x","ln(x)","x^4","5","sqrt(1+x^2)","abs(x)","pi*x^2","sin(1/x)",
            "sqrt(x^2+1)/(x+2)","sqrt(x+2)"})
        {
            input.Text=source;
            view.UpdateLayout();
            var (d1,d2)=new Formula(source).Tree().Formulas();
            void Check(MathEditor result,string expected)
            {
                result.SelectAll();
                result.Structure("/");
                if (!result.IsReadOnly || result.SelectedText!=expected || result.Navigate(Key.Back))
                    throw new Exception("Read-only derivative: "+source);
                result.Select(0,0);
                if (result.ActualWidth+1<result.FormulaWidth || result.ActualHeight+1<result.FormulaHeight)
                    throw new Exception("Clipped derivative: "+source);
            }
            Check(first.Result,d1);
            Check(second.Result,d2);
        }
        var layout=new MathLayout("2^(x+1)^2",1,Brushes.Black,18);
        if (!layout.Slots.Any(s=>s.Start==1 && s.End==9)) throw new Exception("Nested exponent");
        var radical=new MathLayout("sqrt(x)^3",1,Brushes.Black,18);
        if (!radical.Slots.Any(s=>s.Start==0 && s.End==7)) throw new Exception("Radical boundary");
        var nested=new MathLayout("abs(pi/x)",1,Brushes.Black,18);
        if (!nested.Slots.Any(s=>s.Inside==4 && s.Last==8) || nested.Fractions.Count!=1)
            throw new Exception("Absolute value around fraction");
        var oldWidth=first.Result.FormulaWidth;
        first.Result.FontSize=30;
        if (first.Result.FormulaWidth<=oldWidth) throw new Exception("Math layout zoom");
        first.Result.FontSize=18;
        if(first.Result.FormulaHeight<40 || second.Result.FormulaHeight<40)
            throw new Exception("Expected stacked fractions");
    }

    public static void Run()
    {
        static void CheckIntegral(string expression,double a,double b,double expected,double area,bool analytic=true)
        {
            var tree=new Formula(expression).Tree();
            var result=Integral.Compute(new Formula(expression).Parse(),a,b);
            if(Math.Abs(result.Value-expected)>1e-6 || Math.Abs(result.Area-area)>1e-6) throw new Exception(expression);
            if(!analytic) return;
            var primitive=tree.Primitive([])!.Compile();
            if(!(Math.Abs(primitive(b).Value-primitive(a).Value-expected)<1e-8)) throw new Exception(expression);
        }
        CheckIntegral("x",-2,2,0,4);
        CheckIntegral("x^2",3,0,-9,9);
        CheckIntegral("2sin(x)",-Math.PI,Math.PI,0,8);
        CheckIntegral("1/x",1,Math.E,1,1);
        CheckIntegral("sqrt(x)",0,1,2d/3,2d/3);
        CheckIntegral("exp(-x^2)",0,1,.7468241328,.7468241328,false);
        CheckIntegral("cos(x)",1,1,0,0);
        foreach(var expr in new[]{"1/x","1/(x-0.11)","sqrt(x)"})
        {
            try { Integral.Compute(new Formula(expr).Parse(),-1,1); throw new Exception(expr); }
            catch(FormatException) {}
        }
        StepTests.Run();
        static void Symbolic(string input,string first,string second)
        {
            var result=new Formula(input).Tree().Formulas();
            if (result!=(first,second)) throw new Exception(input+" => "+result);
        }
        Symbolic("2sin(x)","2·cos(x)","-2·sin(x)");
        Symbolic("x^3 - 3x + 8","3·x^2 - 3","6·x");
        Symbolic("x*x + x^2","4·x","4");
        Symbolic("1/x","-1/x^2","2/x^3");
        Symbolic("(x+1)/(x-2)","-3/(x - 2)^2","6/(x - 2)^3");
        Symbolic("ln(x)","1/x","-1/x^2");
        Symbolic("abs(x)","x/abs(x)","0");
        Symbolic("5","0","0");
        Symbolic("e^x","e^x","e^x");
        foreach (var input in new[]{"x^x","(x+1)/(x-2)","sin(x^2)","x*exp(x)","sqrt(x+2)",
            "log(x)","cos(2x+1)","(3x-1)^4","1/(1+x^2)","tg(x)","atan(x)","acos(x)","asin(x)",
            "2^x","ln(abs(x))","x^(-3)","x^(1/2)","-x^3+2x^2-x+1","exp(sin(x))","x^2*sin(x)",
            "0.00000001x^2","pi*x^2","abs(x^2-1)","(x+3)^(sin(x))"})
        {
            var tree=new Formula(input).Tree();
            var (first,second)=tree.Formulas();
            var f=tree.Compile();
            var d1=new Formula(first).Parse();
            var d2=new Formula(second).Parse();
            foreach (double x in new[]{.17,.59,.87})
            {
                var jet=f(x);
                if (!(Math.Abs(jet.First-d1(x))<1e-7 && Math.Abs(jet.Second-d2(x))<1e-7))
                    throw new Exception($"{input} at {x} => {first}, {second}");
            }
        }
        static Intervals Study(string expression,string monotonicity,string curvature,params double[] points)
        {
            var f=new Formula(expression).Parse();
            var spans=new Intervals(f,-3,3,Analysis.Find(f,-3,3));
            string Signs(System.Collections.Generic.List<Interval> list) =>
                new(list.Select(s=>"-0+"[s.Sign+1]).ToArray());
            if (Signs(spans.Monotonicity)!=monotonicity || Signs(spans.Curvature)!=curvature ||
                spans.Inflections.Count!=points.Length ||
                points.Where((x,i)=>Math.Abs(spans.Inflections[i].X-x)>1e-6).Any())
                throw new Exception(expression+" "+Signs(spans.Monotonicity)+" "+Signs(spans.Curvature)+" "+string.Join(", ",spans.Inflections));
            return spans;
        }
        var cubic=Study("x^3-3x","+-+","-+",0);
        if (Math.Abs(cubic.Monotonicity[1].Start+1)>1e-6 || Math.Abs(cubic.Monotonicity[1].End-1)>1e-6)
            throw new Exception("Cubic extrema");
        Study("x^3","+","-+",0);
        Study("(x-0.35)^3","+","-+",.35);
        Study("x^4","-+","+");
        Study("-x^2","+-","-");
        Study("sin(x)","-+-","+-",0);
        Study("cos(x)","+-","+-+",-Math.PI/2,Math.PI/2);
        Study("2x+1","+","0");
        Study("4","0","0");
        Study("abs(x)","-+","+");
        Study("x+abs(x)","0+","+");
        Study("x-abs(x)","+0","-");
        Study("x^5","+","-+",0);
        Study("ln(x)","+","-");
        Study("sqrt(x^2-1)","-+","--");
        Study("1/x","--","-+");
        Study("1/(x-0.123)","--","-+");
        Study("1/(x-0.123)^2","+-","++");
        Study("tan(x)","+++","+-+-",0);
        Study("sqrt(x-0.2)","+","-");
        static void Check(string formula, double limit, string? other, params (Kind kind,double x)[] expected)
        {
            var hits=Analysis.Find(new Formula(formula).Parse(),-limit,limit,
                other==null ? null : new Formula(other).Parse(),"g");
            if (hits.Count!=expected.Length) throw new Exception(formula+" "+string.Join(", ",hits));
            foreach (var (kind,x) in expected)
                if (!hits.Exists(p=>p.Kind==kind && Math.Abs(p.X-x)<1e-6))
                    throw new Exception(formula+" "+kind+" "+x);
        }
        Check("x^2",3,null,(Kind.Minimum,0),(Kind.Root,0));
        Check("(x-0.123)^2",3,null,(Kind.Minimum,.123),(Kind.Root,.123));
        Check("abs(x-0.7)",4,null,(Kind.Minimum,.7),(Kind.Root,.7));
        Check("x^2",3,"2x-1",(Kind.Intersection,1));
        Check("x^2",3,"1",(Kind.Intersection,-1),(Kind.Intersection,1));
        Check("sin(x)",4,null,(Kind.Root,-Math.PI),(Kind.Root,0),(Kind.Root,Math.PI),
            (Kind.Minimum,-Math.PI/2),(Kind.Maximum,Math.PI/2));
        Check("1/(x-0.1)",3,null);
        Check("1/x",3,null);
        Check("tan(x)",2,null,(Kind.Root,0));
        Check("x",3,"x");
        Check("0",3,null);
        Check("sqrt(x)",3,null,(Kind.Root,0));
        Check("sqrt(x-0.1)",3,null,(Kind.Root,.1));
        Check("sqrt(0.1-x)",3,"0",(Kind.Intersection,.1));
        Check("x^3-3x",3,null,(Kind.Maximum,-1),(Kind.Minimum,1),
            (Kind.Root,-Math.Sqrt(3)),(Kind.Root,0),(Kind.Root,Math.Sqrt(3)));
        foreach (var (expression,expected) in new[] {
            ("-x^2",-4d), ("2^3^2",512), ("x^-2",0.25), ("2sin(pi/2)",2),
            ("f(x) = √(х² + 5) ÷ 2",1.5),("2|х−4|",4),("πx",2*Math.PI),("у = х**3",8),
            ("(x+1)(x-1)",3), ("y = 0,5x²",2), ("abs(-2)+sqrt(4)",4), ("ln(e)+log(100)",3)
        })
            if (!(Math.Abs(new Formula(expression).Parse()(2)-expected)<1e-9)) throw new Exception(expression);
        foreach (var bad in new[]{"sin(","x+","unknown(x)","x)","1..2"})
        {
            try { new Formula(bad).Parse(); throw new Exception(bad); }
            catch (FormatException) {}
        }
        static void Derivatives(string expression,double x,double first,double second)
        {
            var result=new Formula(expression).Compile()(x);
            if (!(Math.Abs(first-result.First)<1e-9 && Math.Abs(second-result.Second)<1e-9))
                throw new Exception(expression+" "+result);
        }
        Derivatives("x^2",0,0,2);
        Derivatives("x^3-3x",-2,9,-12);
        Derivatives("2sin(x)",Math.PI/2,0,-2);
        Derivatives("cos(3x)",0,0,-9);
        Derivatives("x*exp(x)",1,2*Math.E,3*Math.E);
        Derivatives("1/x",2,-.25,.25);
        Derivatives("ln(x^2)",-1,-2,-2);
        Derivatives("x^x",1,1,2);
        Derivatives("sqrt(x)",4,.25,-.03125);
        Derivatives("abs(x)",-2,-1,0);
        Derivatives("abs(x^2)",0,0,2);
        Derivatives("atan(x)",1,.5,-.5);
        Derivatives("asin(x)+acos(x)",.5,0,0);
        Derivatives("tg(x)",Math.PI/4,2,4);
        Derivatives("log(x)",1,1/Math.Log(10),-1/Math.Log(10));
        foreach (var expr in new[]{"abs(x)","1/x","ln(x)","sqrt(x)"})
        {
            var data=new Formula(expr).Compile()(0);
            if (double.IsFinite(data.First) || double.IsFinite(data.Second)) throw new Exception(expr);
        }
    }
}
