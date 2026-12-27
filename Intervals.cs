using System;
using System.Collections.Generic;
using System.Linq;
using static System.Math;
using F = System.Func<double,double>;

namespace Plotter;

internal record Interval(double Start, double End, int Sign);

internal sealed class Intervals
{
    internal readonly List<Interval> Monotonicity = [];
    internal readonly List<Interval> Curvature = [];
    internal readonly List<Hit> Inflections = [];

    internal Intervals(F f, double left, double right, List<Hit> hits)
    {
        const int count=2048;
        double h=(right-left)/count;
        if (!(h>0)) return;
        var changes=hits.Where(t=>t.Kind is Kind.Minimum or Kind.Maximum).Select(t=>t.X).ToList();
        var samples=new double[count+1];
        for (int i=0;i<=count;i++) samples[i]=f(left+i*h);
        var edges=new List<double>{left};
        for (int i=0;i<count;i++)
        {
            double a=left+i*h, b=left+(i+1)*h;
            double u=samples[i], v=samples[i+1];
            if (double.IsFinite(u)!=double.IsFinite(v))
            {
                for (int j=0;j<52;j++)
                {
                    double m=(a+b)/2;
                    if (double.IsFinite(f(m))==double.IsFinite(u)) a=m;
                    else b=m;
                }
                edges.Add((a+b)/2);
            }
            else if (double.IsFinite(u) && double.IsFinite(v))
            {
                // A constant stretch ends without a strict extremum.
                if (u!=v && ((i>=2 && samples[i-2]==u && samples[i-1]==u) ||
                    (i+3<=count && samples[i+2]==v && samples[i+3]==v)))
                {
                    double lo=a, hi=b;
                    bool flatLeft=i>=2 && samples[i-2]==u && samples[i-1]==u;
                    for (int j=0;j<48;j++)
                    {
                        double m=(lo+hi)/2;
                        if (flatLeft ? f(m)==u : f(m)!=v) lo=m;
                        else hi=m;
                    }
                    changes.Add((lo+hi)/2);
                }
                // A two-sided pole may have the same sign on both sides.
                if (i>0 && double.IsFinite(samples[i-1]) && Abs(u)>Abs(samples[i-1]) && Abs(u)>=Abs(v)
                    && Abs(u)>2*Min(Abs(samples[i-1]),Abs(v)))
                {
                    double lo=a-h, hi=b, peak=Abs(u);
                    for (int j=0;j<72;j++)
                    {
                        double p=lo+(hi-lo)/3, q=hi-(hi-lo)/3;
                        double l=Abs(f(p)), r=Abs(f(q));
                        peak=Max(peak,Max(l,r));
                        if (l>r) hi=q;
                        else lo=p;
                    }
                    double pole=(lo+hi)/2;
                    if (peak>1e6*Abs(u) && pole>edges[^1]+h*1e-6)
                        edges.Add(pole);
                }
                double delta=Abs(v-u);
                if (delta==0 || (i>0 && delta<Abs(u-samples[i-1])) ||
                    (i+1<count && delta<=Abs(samples[i+2]-v))) continue;
                // At a pole or jump the largest change does not shrink on subdivision.
                for (int j=0;j<40;j++)
                {
                    double m=(a+b)/2, mid=f(m);
                    if (!double.IsFinite(mid)) { a=b=m; break; }
                    if (Abs(mid-u)>Abs(v-mid)) { b=m; v=mid; }
                    else { a=m; u=mid; }
                    if (Abs(v-u)<delta*.001) break;
                }
                if ((a==b || Abs(v-u)>=delta*.25) && (a+b)/2>edges[^1]+h*1e-6) edges.Add((a+b)/2);
            }
        }
        edges.Add(right);
        var turns=changes.Order().ToArray();
        for (int i=1;i<edges.Count;i++)
        {
            double a=edges[i-1], b=edges[i];
            if (b-a<h*1e-7 || !double.IsFinite(f((a+b)/2))) continue;
            var cuts=turns.Where(x=>x>a && x<b).Append(b);
            double start=a;
            foreach (double end in cuts)
            {
                double d=(end-start)/4;
                double change=f(end-d)-f(start+d);
                if (double.IsFinite(change)) Monotonicity.Add(new(start,end,Sign(change)));
                start=end;
            }
            FindCurvature(f,a,b,Max(8,(int)Round((b-a)/h)),turns);
        }
    }

    static double Difference(F f,double x,double h)
    {
        double l=f(x-h), y=f(x), r=f(x+h);
        double diff=(r-y)-(y-l);
        double noise=3e-14*Max(Abs(y),Max(Abs(l),Abs(r)));
        return !double.IsFinite(diff) || Abs(diff)<=noise ? 0 : diff;
    }

    void FindCurvature(F f,double a,double b,int count,double[] turns)
    {
        double h=(b-a)/count;
        int first=Curvature.Count;
        double start=a, previous=0;
        int sign=0;
        for (int i=1;i<count;i++)
        {
            double x=a+i*h;
            int next=Sign(Difference(f,x,h*.75));
            if (next==0) continue;
            if (sign!=0 && next!=sign)
            {
                double lo=previous, hi=x;
                // Refine the change of sign with a symmetric five-point stencil.
                for (int j=0;j<42;j++)
                {
                    double m=(lo+hi)/2;
                    double step=Min(h*.5,Min(m-a,b-m)*.45);
                    double diff=16*Difference(f,m,step)-Difference(f,m,2*step);
                    if (!double.IsFinite(diff) || diff==0) { lo=hi=m; break; }
                    if (Sign(diff)==sign) lo=m;
                    else hi=m;
                }
                double cut=(lo+hi)/2;
                Curvature.Add(new(start,cut,sign));
                if (double.IsFinite(f(cut))) Inflections.Add(new(Kind.Inflection,cut,f(cut)));
                start=cut;
            }
            previous=x;
            sign=next;
        }
        // A V-shaped graph can have zero second differences on both straight pieces.
        if (sign==0 && Curvature.Count==first && turns.Any(x=>x>a && x<b))
            sign=Sign(Difference(f,(a+b)/2,(b-a)*.499999));
        Curvature.Add(new(start,b,sign));
    }
}
