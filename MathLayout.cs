using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using static System.Math;

namespace Plotter;

// All positions refer to the original editable text, including incomplete expressions.
internal sealed class MathLayout
{
    internal record Box(double Width,double Above,double Below,Action<DrawingContext,double,double> Paint);
    internal record Stop(int Index,double X,double Y,double Height);
    internal readonly List<Stop> Stops=[];
    internal readonly List<(int Top,int Bottom,int End)> Fractions=[];
    internal readonly List<(int Start,int Inside,int Last,int End)> Slots=[];
    readonly string text;
    readonly double dpi;
    readonly Brush ink;
    readonly bool compact;
    internal readonly Box Root;
    internal int Start,End;
    static readonly Brush Selection=Graph.BrushOf("#DCD9FF");
    static readonly Typeface Normal=new("Cambria Math");
    static readonly Typeface Italic=new(new FontFamily("Cambria"),FontStyles.Italic,FontWeights.Normal,FontStretches.Normal);

    internal MathLayout(string source,double scale,Brush brush,double size,bool compact=false)
    {
        text=source;
        dpi=scale;
        ink=brush;
        this.compact=compact;
        Root=Build(0,text.Length,size);
    }

    Box Row(List<Box> parts)
    {
        double w=0,a=0,b=0;
        foreach (var part in parts) { w+=part.Width; a=Max(a,part.Above); b=Max(b,part.Below); }
        return new(w,a,b,(dc,x,y)=>{
            foreach (var part in parts) { part.Paint(dc,x,y); x+=part.Width; }
        });
    }
    Box Anchor(int index,double size)=>new(0,0,0,(_,x,y)=>Stops.Add(new(index,x,y,size)));
    Box Glyph(int i,double size,int length=1)
    {
        char c=text[i];
        if(compact && char.IsWhiteSpace(c)) return Anchor(i,size);
        string display=length==2 ? "π" : (c switch { '*'=>'·','-'=>'−',_=>c }).ToString();
        var t=new FormattedText(display,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,
            c is 'x' or 'х' ? Italic : Normal,size,ink,dpi);
        double pad="+−-=·*".Contains(c) ? size*.12 : .5;
        double w=t.WidthIncludingTrailingWhitespace+2*pad;
        return new(w,size*.63,size*.56,(dc,x,y)=>{
            Stops.Add(new(i,x,y,size));
            if (Start<i+length && End>i) dc.DrawRectangle(Selection,null,new Rect(x,y-size*.57,w,size*1.14));
            dc.DrawText(t,new(x+pad,y-t.Baseline+size*.26));
            Stops.Add(new(i+length,x+w,y,size));
        });
    }
    Box Empty(int index,double size)=>new(size*.72,size*.57,size*.57,(dc,x,y)=>{
        dc.DrawRoundedRectangle(Graph.BrushOf("#E6E4FC"),null,new Rect(x+1,y-size*.46,size*.63,size*.92),2,2);
        Stops.Add(new(index,x+size*.36,y,size));
    });

    // Stretch the delimiters around the actual bounds, including fractions and radicals.
    Box Delimited(int first,int last,Box inner,double size,bool absolute)
    {
        double a=inner.Above, b=inner.Below;
        if(!absolute && a+b<=size*1.25)
            return Row([Glyph(first,size),inner,Glyph(last,size)]);

        double pad=absolute ? size*.24 : size*.43;
        double width=inner.Width+2*pad;
        var pen=new Pen(ink,Math.Max(1,size*.07));
        int inside=first+(absolute ? 4 : 1);
        if(absolute) Slots.Add((first,inside,last,last+1));
        return new(width,a,b,(dc,x,y)=>{
            void Side(double edge,int direction)
            {
                double center=edge+direction*pad*.5;
                if(absolute)
                {
                    dc.DrawLine(pen,new(center,y-a+1),new(center,y+b-1));
                    return;
                }
                var path=new StreamGeometry();
                using(var g=path.Open())
                {
                    double near=edge+direction*pad*.83;
                    double far=edge+direction*pad*.07;
                    g.BeginFigure(new(near,y-a+1),false,false);
                    g.BezierTo(new(far,y-a+(a+b)*.19),new(far,y+b-(a+b)*.19),new(near,y+b-1),true,true);
                }
                dc.DrawGeometry(null,pen,path);
            }
            Stops.Add(new(first,x,y,size));
            if(Start<inside && End>first) dc.DrawRectangle(Selection,null,new Rect(x,y-a,pad,a+b));
            if(Start<=last && End>last) dc.DrawRectangle(Selection,null,new Rect(x+width-pad,y-a,pad,a+b));
            Side(x,1);
            inner.Paint(dc,x+pad,y);
            Side(x+width,-1);
            Stops.Add(new(last+1,x+width,y,size));
        });
    }

    int Close(int start,int end)
    {
        int depth=0;
        for(int i=start;i<end;i++)
        {
            if(text[i]=='(') depth++;
            if(text[i]==')' && --depth==0) return i;
        }
        return -1;
    }
    int AtomEnd(int start,int end)
    {
        int i=start;
        while (i<end && ("+-−".Contains(text[i]) || char.IsWhiteSpace(text[i]))) i++;
        if(i==end) return i;
        if(text[i]=='√') return AtomEnd(i+1,end);
        if(char.IsAsciiDigit(text[i]) || text[i] is '.' or ',')
        {
            while(i<end && (char.IsAsciiDigit(text[i]) || text[i] is '.' or ',')) i++;
        }
        else
        {
            if(text[i] is 'x' or 'х' or 'π') i++;
            else
            {
                while(i<end && char.IsLetter(text[i])) i++;
                if(i<end && text[i]=='(')
                {
                    int close=Close(i,end);
                    i=close<0 ? end : close+1;
                }
            }
        }
        if(i<=start) return Min(end,start+1);
        if(i<end && text[i]=='^') return AtomEnd(i+1,end);
        if(i<end && text[i] is '²' or '³') i++;
        return i;
    }
    Box Inside(int start,int end,double size)
    {
        if(start<end && text[start]=='(' && Close(start,end)==end-1)
            return Build(start+1,end-1,size);
        return Build(start,end,size);
    }
    Box Build(int start,int end,double size)
    {
        if(start>=end) return Empty(start,size);
        if(text[start]=='=' && start+1<end)
            return Row([Glyph(start,size),Build(start+1,end,size)]);
        int depth=0,term=start,slash=-1;
        var terms=new List<Box>();
        for(int i=start;i<end;i++)
        {
            char c=text[i];
            if(c=='(') depth++;
            else if(c==')') depth--;
            else if(depth==0 && c is '/' or '÷') slash=i;
            else if(depth==0 && c is '+' or '-' or '−' or '=' && i>term && !"/^*·÷(".Contains(text[i-1]))
            {
                terms.Add(Build(term,i,size));
                terms.Add(Glyph(i,size));
                term=i+1;
            }
        }
        if(term!=start)
        {
            if(term<end) terms.Add(Build(term,end,size));
            return Row(terms);
        }
        if(slash>=start)
        {
            int after=AtomEnd(slash+1,end);
            double small=Max(13,size*.91);
            var top=Inside(start,slash,small);
            var bottom=Inside(slash+1,after,small);
            int topIndex=text[start]=='(' && Close(start,slash)==slash-1 ? start+1 : start;
            int bottomIndex=slash+1<after && text[slash+1]=='(' && Close(slash+1,after)==after-1 ? slash+2 : slash+1;
            Fractions.Add((topIndex,bottomIndex,after));
            Slots.Add((slash,bottomIndex,after-(bottomIndex==slash+2 ? 1 : 0),after));
            double w=Max(top.Width,bottom.Width)+10;
            var fraction=new Box(w,top.Above+top.Below+3,bottom.Above+bottom.Below+3,(dc,x,y)=>{
                top.Paint(dc,x+(w-top.Width)/2,y-3-top.Below);
                bottom.Paint(dc,x+(w-bottom.Width)/2,y+3+bottom.Above);
                dc.DrawLine(new Pen(ink,1.3),new(x+1,y),new(x+w-1,y));
            });
            var parts=new List<Box>{fraction};
            if(after>slash+1 && bottomIndex==slash+2) parts.Add(Anchor(after,size));
            if(after<end) parts.Add(Build(after,end,size));
            return Row(parts);
        }

        var row=new List<Box>();
        for(int i=start;i<end;)
        {
            var rest=text.AsSpan(i,end-i);
            if (rest.StartsWith("pi",StringComparison.OrdinalIgnoreCase))
            {
                row.Add(Glyph(i,size,2));
                i+=2;
                continue;
            }
            if (rest.StartsWith("abs(",StringComparison.OrdinalIgnoreCase) && Close(i+3,end) is int bar && bar>i)
            {
                row.Add(Delimited(i,bar,Build(i+4,bar,size),size,true));
                i=bar+1;
                continue;
            }
            bool root=text[i]=='√' || rest.StartsWith("sqrt(",StringComparison.OrdinalIgnoreCase);
            if(root || text[i]=='^')
            {
                int arg=i+(root && text[i]!='√' ? 4 : 1);
                // A power can itself contain a power, e.g. 2^(x+1)^2.
                // The argument of sqrt stops at its own closing parenthesis.
                int close=arg<end && text[arg]=='(' ? Close(arg,end) : -1;
                int finish=root && close>=0 ? close+1 : AtomEnd(arg,end);
                bool grouped=close>=0 && close==finish-1;
                Slots.Add((i,arg+(grouped?1:0),finish-(grouped?1:0),finish));
                var inner=Inside(arg,finish,root ? size : Max(12,size*.72));
                row.Add(Anchor(i,size));
                if(root)
                {
                    double lead=size*.74, w=lead+inner.Width+4;
                    row.Add(new(w,inner.Above+4,inner.Below+1,(dc,x,y)=>{
                        var pen=new Pen(ink,1.45);
                        double high=y-inner.Above-2;
                        Point p=new(x,y+1);
                        foreach(Point q in new Point[]{new(x+lead*.23,y-1),new(x+lead*.53,y+inner.Below-1),
                            new(x+lead*.89,high),new(x+w,high)})
                        { dc.DrawLine(pen,p,q); p=q; }
                        inner.Paint(dc,x+lead+1,y);
                    }));
                }
                else
                {
                    double above=row.Count>=2 ? row[^2].Above : 0;
                    // Ignore the trailing cursor stop of a grouped base.
                    if (above==0 && row.Count>=3) above=row[^3].Above;
                    double rise=Max(size*.18,above-size*.45)+inner.Below;
                    row.Add(new(inner.Width+1,rise+inner.Above,0,(dc,x,y)=>inner.Paint(dc,x+1,y-rise)));
                }
                if(grouped) row.Add(Anchor(finish,size));
                i=finish;
            }
            else if(text[i]=='(' && Close(i,end) is int last && last>i)
            {
                row.Add(Delimited(i,last,Build(i+1,last,size),size,false));
                i=last+1;
            }
            else row.Add(Glyph(i++,size));
        }
        return Row(row);
    }
}
