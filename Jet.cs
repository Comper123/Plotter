using System;
using static System.Math;

namespace Plotter;

// Forward automatic differentiation through the parsed expression.
internal readonly record struct Jet(double Value,double First,double Second)
{
    public static implicit operator Jet(double n) => new(n,0,0);
    public static Jet operator -(Jet a) => new(-a.Value,-a.First,-a.Second);
    public static Jet operator +(Jet a,Jet b) =>
        new(a.Value+b.Value,a.First+b.First,a.Second+b.Second);
    public static Jet operator -(Jet a,Jet b) => a+(-b);
    public static Jet operator *(Jet a,Jet b) => new(a.Value*b.Value,
        a.First*b.Value+a.Value*b.First,
        a.Second*b.Value+2*a.First*b.First+a.Value*b.Second);
    public static Jet operator /(Jet a,Jet b)
    {
        double value=a.Value/b.Value;
        double first=(a.First-value*b.First)/b.Value;
        return new(value,first,(a.Second-value*b.Second-2*first*b.First)/b.Value);
    }
    Jet Chain(double value,double first,double second) =>
        new(value,first*First,second*First*First+first*Second);
    static Jet Undefined(double value) => new(value,double.NaN,double.NaN);

    internal Jet Power(Jet exponent)
    {
        double n=exponent.Value, y=Pow(Value,n);
        if (!double.IsFinite(y)) return Undefined(y);
        if (exponent.First==0 && exponent.Second==0)
        {
            if (n==0) return 1;
            if (n==1) return this;
            return Chain(y,n*Pow(Value,n-1),n*(n-1)*Pow(Value,n-2));
        }
        if (Value<=0) return Undefined(y);
        var log=exponent*Apply("ln",Log(Value));
        return log.Chain(y,y,y);
    }

    internal Jet Apply(string op,double y)
    {
        double x=Value;
        if (!double.IsFinite(y) || !double.IsFinite(x)) return Undefined(y);
        switch (op)
        {
            case "sin": return Chain(y,Cos(x),-y);
            case "cos": return Chain(y,-Sin(x),-y);
            case "tan": case "tg":
                return Abs(Cos(x))<1e-14 ? Undefined(y) : Chain(y,1+y*y,2*y*(1+y*y));
            case "asin": case "acos":
                double d=(op=="asin" ? 1 : -1)/Sqrt(1-x*x);
                return Chain(y,d,x*d/(1-x*x));
            case "atan":
                double t=1/(1+x*x);
                return Chain(y,t,-2*x*t*t);
            case "sqrt": return Chain(y,.5/y,-.25/(x*y));
            case "abs":
                if (x==0) return First==0 ? new(0,0,Abs(Second)) : Undefined(0);
                return x<0 ? -this : this;
            case "ln": return Chain(y,1/x,-1/(x*x));
            case "log": case "lg": return Chain(y,1/(x*Log(10)),-1/(x*x*Log(10)));
            case "exp": return Chain(y,y,y);
            default: throw new ArgumentException(op);
        }
    }
}
