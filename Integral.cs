using System;
using System.Collections.Generic;
using static System.Math;

namespace Plotter;

internal sealed record Integral(double A,double B,double Value,double Area,List<(int N,double I,double S)> History)
{
    internal static Integral Compute(Func<double,double> f,double a,double b)
    {
        const string invalid="Проверьте область определения и границы.";
        if(!double.IsFinite(b-a)) throw new FormatException(invalid);
        var history=new List<(int,double,double)>();
        if(a==b && double.IsFinite(f(a))) return new(a,b,0,0,history);
        double last=double.NaN,area=double.NaN;
        int stable=0;
        // Use a second, non-dyadic subdivision before accepting convergence.
        foreach(int n in new[]{8,16,32,64,128,256,512,1024,2048,4096,8192,16384,32768,65536})
        {
            (double I,double S) Sum(int count)
            {
                double h=(b-a)/count, sum=0,abs=0;
                for(int i=0;i<=count;i++)
                {
                    double y=f(i==count ? b : a+i*h);
                    if(!double.IsFinite(y)) throw new FormatException(invalid);
                    double weighted=y*(i==0 || i==count ? 1 : i%2==0 ? 2 : 4);
                    sum+=weighted;
                    abs+=Abs(weighted);
                }
                return (sum*h/3,abs*Abs(h)/3);
            }
            var (value,s)=Sum(n);
            history.Add((n,value,s));
            double tol=1e-7*Max(1,s);
            stable=Abs(value-last)<tol && Abs(s-area)<tol ? stable+1 : 0;
            if(n>=128 && stable>=2)
            {
                var check=Sum(n+6);
                if(Abs(check.I-value)<tol && Abs(check.S-s)<tol)
                    return new(a,b,value,s,history);
            }
            last=value; area=s;
        }
        throw new FormatException("Нет сходимости. Проверьте разрывы или уменьшите интервал.");
    }
}

internal sealed partial record Expr
{
    internal double Bound()
    {
        if(DependsOnX) throw new FormatException("Границы не должны содержать x.");
        return Compile()(0).Value;
    }
    internal string Written => Print();
    internal Expr? Primitive(List<string> rules)
    {
        var x=new Expr("x");
        if(!DependsOnX) { rules.Add("Постоянную умножаем на x."); return this*x; }
        if(Op=="x") { rules.Add("Для x получаем половину квадрата x."); return Power(x,2)/2; }
        Expr a=A!,b=B!;
        if(Op is "+" or "-")
        {
            rules.Add("Интегрируем слагаемые отдельно, сохраняя знаки.");
            var l=a.Primitive(rules); var r=b.Primitive(rules);
            if(l==null || r==null) return null;
            return Op=="+" ? l+r : l-r;
        }
        if(Op=="neg" || Op=="*" && (!a.DependsOnX || !b.DependsOnX) || Op=="/" && !b.DependsOnX)
        {
            rules.Add("Выносим постоянный множитель за знак интеграла.");
            if(Op=="neg") return a.Primitive(rules) is {} p ? -p : null;
            var inner=(a.DependsOnX ? a : b).Primitive(rules);
            if(inner==null) return null;
            return Op=="/" ? inner/b : inner*(a.DependsOnX ? b : a);
        }
        if(Op=="/" && !a.DependsOnX)
            return Power(b,-1).Primitive(rules) is {} reciprocal ? a*reciprocal : null;
        var slope=a.Simplify().Differentiate();
        if(slope.DependsOnX || slope==0) return null;
        if(slope!=1) rules.Add("Для линейного аргумента делим первообразную на его постоянную производную.");
        if(Op=="^" && !b.DependsOnX || Op=="sqrt")
        {
            double n=Op=="sqrt" ? .5 : b.Bound();
            if(n==-1)
            {
                rules.Add("Для обратной величины берём натуральный логарифм модуля аргумента.");
                return new Expr("ln",new Expr("abs",a))/slope;
            }
            if(!double.IsFinite(n) || n+1==n) return null;
            rules.Add("Увеличиваем показатель степени на единицу и делим на новый показатель.");
            return Power(a,n+1)/((Expr)(n+1)*slope);
        }
        switch(Op)
        {
            case "sin": rules.Add("Первообразная синуса — косинус со знаком минус."); return -new Expr("cos",a)/slope;
            case "cos": rules.Add("Первообразная косинуса — синус."); return new Expr("sin",a)/slope;
            case "exp": rules.Add("Экспонента сохраняется при интегрировании по её аргументу."); return this/slope;
            default: return null;
        }
    }
}
