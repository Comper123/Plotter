using System;
using System.Collections.Generic;
using static System.Math;
using F = System.Func<double,double>;

namespace Plotter;

internal enum Kind { Root, Minimum, Maximum, Intersection, Inflection }
internal record Hit(Kind Kind, double X, double Y, string? Other = null);

internal static class Analysis
{
    // Intersections are isolated roots of the difference.
    internal static List<Hit> Find(F f, double left, double right, F? other = null, string? name = null)
    {
        const int count = 2048;
        double h = (right-left)/count;
        var hits = new List<Hit>();
        double Eval(double x) => other == null ? f(x) : f(x)-other(x);
        double At(int i) => left+i*h;
        var ys = new double[count+1];
        for (int i=0;i<=count;i++) ys[i]=Eval(At(i));

        void Root(double x, double scale)
        {
            var y = Eval(x);
            if (!double.IsFinite(y) || Abs(y)>1e-8*Min(1,scale)) return;
            hits.Add(new(other==null ? Kind.Root : Kind.Intersection,x,other==null ? 0 : f(x),name));
        }
        void Crossing(double a, double b, double u, double v)
        {
            if (!double.IsFinite(u) || !double.IsFinite(v) || u==0 || v==0 || Sign(u)==Sign(v)) return;
            double scale = Max(Abs(u),Abs(v));
            for (int j=0;j<60;j++)
            {
                double mid = (a+b)/2;
                if (mid==a || mid==b) break;
                double t = Eval(mid);
                if (!double.IsFinite(t)) return;
                if (t==0) { Root(mid,scale); return; }
                if (Sign(t)==Sign(u)) { a=mid; u=t; }
                else { b=mid; v=t; }
            }
            // A sign change across a pole has no small residual.
            Root(Abs(u)<Abs(v) ? a : b,scale);
        }
        // Approach a domain boundary from the side where the function exists.
        void Boundary(double inside, double outside, double y)
        {
            double edge=inside;
            for (int j=0;j<80;j++)
            {
                double mid=(edge+outside)/2;
                if (mid==edge || mid==outside) break;
                if (double.IsFinite(Eval(mid))) edge=mid;
                else outside=mid;
            }
            if (edge==inside) return;
            double end=Eval(edge);
            if (end==0) Root(edge,0);
            else Crossing(inside,edge,y,end);
        }
        for (int i=0;i<=count;i++)
        {
            double x=At(i), y=ys[i];
            if (!double.IsFinite(y)) continue;
            double l=i==0 ? double.NaN : ys[i-1], r=i==count ? double.NaN : ys[i+1];
            if (y==0 && l!=0 && r!=0) Root(x,0);
            if (y!=0 && i>0 && !double.IsFinite(l)) Boundary(x,At(i-1),y);
            if (y!=0 && i<count && !double.IsFinite(r)) Boundary(x,At(i+1),y);
            Crossing(At(i-1),x,l,y);
            if (!double.IsFinite(l) || !double.IsFinite(r)) continue;
            int direction = l>y && y<=r ? 1 : l<y && y>=r ? -1 : 0;
            if (direction==0) continue;

            // Refine a local turn, including corners and even-multiplicity roots.
            double a=At(i-1), b=At(i+1), best=x, value=y;
            for (int j=0;j<80;j++)
            {
                double p=a+(b-a)/3, q=b-(b-a)/3;
                if (p>=q) break;
                double u=Eval(p), v=Eval(q);
                if (!double.IsFinite(u) || !double.IsFinite(v)) { value=double.NaN; break; }
                if (direction*u < direction*value) { best=p; value=u; }
                if (direction*v < direction*value) { best=q; value=v; }
                if (direction*u<direction*v) b=q;
                else if (direction*u>direction*v) a=p;
                else { a=p; b=q; }
            }
            double before=Eval(best-h/4), after=Eval(best+h/4);
            if (!double.IsFinite(value) || !double.IsFinite(before) || !double.IsFinite(after)
                || direction*(before-value)<=0 || direction*(after-value)<=0) continue;
            double near = Max(Abs(Eval(best-h*1e-5)-value),Abs(Eval(best+h*1e-5)-value));
            if (!(near < .1*Max(Abs(before-value),Abs(after-value)))) continue;
            if (other==null) hits.Add(new(direction==1 ? Kind.Minimum : Kind.Maximum,best,value));
            if (y!=0 && Sign(l)==Sign(r) && l!=0 && r!=0)
            {
                if (Sign(value)==Sign(l) || value==0) Root(best,Min(Abs(l),Abs(r)));
                else if (Sign(y)==Sign(l))
                {
                    Crossing(At(i-1),best,l,value);
                    Crossing(best,At(i+1),value,r);
                }
            }
        }
        hits.Sort((a,b)=>a.X.CompareTo(b.X));
        return hits;
    }
}
