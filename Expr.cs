using System;
using System.Collections.Generic;
using System.Globalization;
using static System.Math;

namespace Plotter;

// Preserve the input tree for evaluation. Algebraic cancellations apply only to the display.
internal sealed partial record Expr(string Op, Expr? A=null, Expr? B=null, double N=0)
{
    public static implicit operator Expr(double n) => new("number",N:n);
    readonly int size=1+(A?.size??0)+(B?.size??0);

    internal Func<double,Jet> Compile()
    {
        var left=A?.Compile();
        var right=B?.Compile();
        Func<double,Jet> a=left!, b=right!;
        switch (Op)
        {
            case "number": return _=>N;
            case "x": return x=>new Jet(x,1,0);
            case "pi": return _=>PI;
            case "e": return _=>E;
            case "+": return x=>a(x)+b(x);
            case "-": return x=>a(x)-b(x);
            case "neg": return x=>-a(x);
            case "*": return x=>a(x)*b(x);
            case "/": return x=>a(x)/b(x);
            case "^": return x=>a(x).Power(b(x));
            default:
                var op=Formula.Operation(Op)!;
                return x=>{
                    var input=a(x);
                    return input.Apply(Op,op(input.Value));
                };
        }
    }

    static Expr Power(Expr a,Expr b)
    {
        if (b==0 || a==1) return 1;
        if (b==1) return a;
        if (a.Op=="number" && b.Op=="number" && IsInteger(b.N))
        {
            double n=Pow(a.N,b.N);
            if (IsInteger(n) && Abs(n)<1e15 && n!=0) return n;
        }
        return new("^",a,b);
    }
    static bool IsInteger(double n)=>double.IsInteger(n);

    // Collect equal factors and cancel integer powers in a product or quotient.
    static Expr Product(Expr left,Expr right,bool divide=false)
    {
        var powers=new Dictionary<Expr,double>();
        double num=1,den=1;
        void Factor(Expr item,double k)
        {
            switch (item.Op)
            {
                case "*": case "/":
                    Factor(item.A!,k);
                    Factor(item.B!,item.Op=="*" ? k : -k);
                    return;
                case "^" when item.B!.Op=="number" && IsInteger(item.B.N) && Abs(item.B.N)<100:
                    Factor(item.A!,k*item.B.N);
                    return;
                case "number":
                    double factor=Pow(item.N,Abs(k));
                    if (k>=0) num*=factor;
                    else den*=factor;
                    return;
            }
            powers[item]=powers.GetValueOrDefault(item)+k;
        }
        Factor(left,1);
        Factor(right,divide ? -1 : 1);
        if (den==0 || !double.IsFinite(num) || !double.IsFinite(den))
            return new(divide ? "/" : "*",left,right);
        if (num==0) return 0;
        if (den<0) { num=-num; den=-den; }
        if (IsInteger(num) && IsInteger(den))
        {
            double a=Abs(num),b=den;
            while (b!=0) (a,b)=(b,a%b);
            num/=a; den/=a;
        }
        Expr top=num,bottom=den;
        foreach (var (item,k) in powers)
        {
            if (k==0) continue;
            var term=Power(item,Abs(k));
            if (k>0) top=top==1 ? term : new("*",top,term);
            else bottom=bottom==1 ? term : new("*",bottom,term);
        }
        return bottom==1 ? top : new("/",top,bottom);
    }

    static Expr Sum(Expr left,Expr right)
    {
        if (left==0) return right;
        if (right==0) return left;
        var terms=new Dictionary<Expr,double>();
        void Collect(Expr e,double scale)
        {
            if (e.Op=="+") { Collect(e.A!,scale); Collect(e.B!,scale); return; }
            if (e.Op=="*" && e.A!.Op=="number" && e.B!.Op=="+")
            {
                Collect(e.B,scale*e.A.N);
                return;
            }
            if (e.Op=="*" && e.A!.Op=="number") { Collect(e.B!,scale*e.A.N); return; }
            if (e.Op=="number") { scale*=e.N; e=1; }
            terms[e]=terms.GetValueOrDefault(e)+scale;
        }
        Collect(left,1); Collect(right,1);
        Expr total=0;
        foreach (var (term,k) in terms)
        {
            if (k==0) continue;
            var part=Product(k,term);
            total=total==0 ? part : new("+",total,part);
        }
        return total;
    }
    public static Expr operator +(Expr a,Expr b)=>Sum(a,b);
    public static Expr operator -(Expr a,Expr b)=>Sum(a,-b);
    public static Expr operator -(Expr e)=>Product(-1,e);
    public static Expr operator *(Expr a,Expr b)=>Product(a,b);
    public static Expr operator /(Expr a,Expr b)=>Product(a,b,true);

    Expr Simplify()
    {
        Expr a=A?.Simplify()!, b=B?.Simplify()!;
        return Op switch
        {
            "+"=>a+b,"-"=>a-b,"neg"=>-a,"*"=>a*b,"/"=>a/b,"^"=>Power(a,b),
            "ln" when a.Op=="e"=>1,
            "abs" when a.Op=="^" && a.B!.Op=="number" && a.B.N%2==0=>a,
            _=> A==null ? this : new(Op,a)
        };
    }

    Expr Differentiate(Action<Expr,Expr,Expr,Expr>? record=null)
    {
        if (size>1500) throw new FormatException("Слишком длинное выражение");
        if (A==null)
        {
            Expr leaf=Op=="x" ? 1 : 0;
            record?.Invoke(this,0,0,leaf);
            return leaf;
        }
        Expr a=A,b=B!;
        var child=record;
        if (record!=null && (!DependsOnX || IsSign)) child=null;
        // A constant coefficient or exponent stays in the parent's rule.
        Expr u=a.Differentiate(child!=null && Op!="+" && !a.DependsOnX ? null : child);
        Expr v=B?.Differentiate(child!=null && Op!="+" && !b.DependsOnX ? null : child) ?? (Expr)0;
        Expr derivative=Op switch
        {
            "+"=>u+v,
            "*"=>u*b+a*v,
            "/" when IsSign=>0,
            "/"=>v==0 ? u/b : (u*b-a*v)/Power(b,2),
            "^" when v==0=>b*Power(a,b-1)*u,
            "^"=>this*(v*(a.Op=="e" ? (Expr)1 : new Expr("ln",a))+b*u/a),
            "sin"=>new Expr("cos",a)*u,
            "cos"=>-new Expr("sin",a)*u,
            "tan" or "tg"=>u/Power(new("cos",a),2),
            "asin" or "acos"=>(Op=="asin" ? u : -u)/new Expr("sqrt",1-Power(a,2)),
            "atan"=>u/(1+Power(a,2)),
            "sqrt"=>u/(2*this),
            "ln"=>u/a,
            "lg" or "log"=>u/(a*new Expr("ln",10)),
            "exp"=>this*u,
            "abs"=>a*u/this,
            _=>throw new FormatException("Неизвестная операция")
        };
        if (derivative.size>1500) throw new FormatException("Слишком длинное выражение");
        record?.Invoke(this,u,v,derivative);
        return derivative;
    }

    internal (string First,string Second) Formulas()
    {
        var first=Simplify().Differentiate();
        return (first.Print(),first.Differentiate().Print());
    }

    internal string? DomainHint()
    {
        if (Op=="abs" && A?.Op=="x") return "Обе производные при x ≠ 0";
        if (Op is "/" or "abs" or "ln" or "log" or "lg" or "sqrt" or "asin" or "acos" or "tan" or "tg"
            || (Op=="^" && (B?.Op!="number" || !IsInteger(B.N)))
            || A?.DomainHint()!=null || B?.DomainHint()!=null)
            return "Только там, где производная существует";
        return null;
    }

    static string Number(double n)
    {
        if (!double.IsFinite(n)) throw new FormatException("Слишком большой коэффициент");
        string text=n.ToString("G15",CultureInfo.InvariantCulture);
        int index=text.IndexOf('E');
        if (index<0) return text;
        int power=int.Parse(text[(index+1)..],CultureInfo.InvariantCulture);
        return "("+text[..index]+"·10^("+power+"))";
    }
    string Print(int parent=0)
    {
        int level=Op switch { "+" or "-"=>1,"*" or "/"=>2,"neg"=>3,"^"=>4,_=>5 };
        string text;
        switch (Op)
        {
            case "number":
                text=Number(N);
                if (N<0) level=3;
                break;
            case "pi": case "e": case "x": text=Op; break;
            case "neg": text="-"+A!.Print(3); break;
            case "-": text=A!.Print()+" - "+B!.Print(2); break;
            case "+":
                string right=B!.Print();
                text=A!.Print()+(right.StartsWith('-') ? " - "+right[1..] : " + "+right);
                break;
            case "*":
                text=A==-1 ? "-"+B!.Print(2) : A!.Print(2)+"·"+B!.Print(2);
                break;
            case "/": text=A!.Print(2)+"/"+B!.Print(3); break;
            case "^": text=A!.Print(5)+"^"+B!.Print(4); break;
            default: text=Op+"("+A!.Print()+")"; break;
        }
        return level<parent ? "("+text+")" : text;
    }
}
