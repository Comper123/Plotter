using System;
using System.Linq;

namespace Plotter;

internal static class StepTests
{
    internal static void Run()
    {
        // Stay inside the domains of the logarithms and inverse functions, away from the corner at 0.5.
        double[] points=[0.21,0.73];
        foreach (string source in new[]{
            "7","x","x*x","x^3 - 3x + 2","sin(x^2)","2cos(3x)","tan(x)",
            "x*exp(x)","(x+1)/(x-2)","sqrt(x+2)","ln(x)","log(x)","abs(x-0.5)",
            "x^(-2)","2^x","x^x","asin(x)","acos(x)","atan(x)"})
        {
            var tree=new Formula(source).Tree();
            var original=tree.Compile();
            var (first,second)=tree.Formulas();
            foreach (bool orderTwo in new[]{false,true})
            {
                var trace=tree.DeriveSteps(orderTwo);
                if (trace.Result!=(orderTwo ? second : first) || (orderTwo && trace.Input!=first)
                    || trace.Steps.Count==0 || trace.Steps[^1].Result!=trace.Result)
                    throw new Exception($"Inconsistent differentiation steps for {source}, second={orderTwo}");
                if (source=="sin(x^2)" && (trace.Steps.Count<2 ||
                    !trace.Steps.Any(s=>!string.IsNullOrWhiteSpace(s.Substitution))))
                    throw new Exception("Missing intermediate chain rule calculation");

                var final=new Formula(trace.Result).Parse();
                foreach (double x in points)
                    Check(final(x),orderTwo ? original(x).Second : original(x).First,source,x);

                foreach (var step in trace.Steps)
                {
                    if (string.IsNullOrWhiteSpace(step.Title) || string.IsNullOrWhiteSpace(step.Explanation))
                        throw new Exception($"Unexplained step for {source}");
                    var before=new Formula(step.Source).Compile();
                    var after=new Formula(step.Result).Parse();
                    var substitution=string.IsNullOrWhiteSpace(step.Substitution)
                        ? null : new Formula(step.Substitution).Parse();
                    foreach (double x in points)
                    {
                        var value=before(x);
                        double expected=step.IsSimplification ? value.Value : value.First;
                        Check(after(x),expected,step.Source+" → "+step.Result,x);
                        if (substitution!=null) Check(substitution(x),expected,step.Source+" → "+step.Substitution,x);
                    }
                }
            }
        }
    }

    static void Check(double actual,double expected,string expression,double x)
    {
        if (!double.IsFinite(expected) || !(Math.Abs(actual-expected)<=1e-8*Math.Max(1,Math.Abs(expected))))
            throw new Exception($"{expression} at x={x}: expected {expected}, got {actual}");
    }
}
