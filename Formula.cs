using System;
using System.Globalization;
using static System.Math;
using F = Plotter.Expr;

namespace Plotter;

sealed class Formula(string source)
{
    readonly string text = Normalize(source);
    static string Normalize(string source)
    {
        var input=source.ToLowerInvariant().Replace(',', '.').Replace('−','-').Replace('х','x').Replace('у','y')
            .Replace('×','*').Replace('·','*').Replace('÷','/')
            .Replace("**","^").Replace("²","^2").Replace("³","^3").Trim();
        if (input.StartsWith("f(x)") && input[4..].TrimStart().StartsWith('='))
            input=input[(input.IndexOf('=')+1)..];
        if (!input.Contains('|')) return input;
        var output=new System.Text.StringBuilder();
        bool open=false;
        foreach (char c in input)
        {
            if (c!='|') output.Append(c);
            else { output.Append(open ? ")" : "abs("); open=!open; }
        }
        if (open) throw new FormatException("Закройте модуль символом |");
        return output.ToString();
    }
    int pos;
    char Current => pos < text.Length ? text[pos] : '\0';
    void Skip() { while (char.IsWhiteSpace(Current)) pos++; }
    bool Eat(char c)
    {
        Skip();
        if (Current != c) return false;
        pos++;
        return true;
    }
    FormatException Error(string message) => new($"{message} (позиция {pos+1})");
    public Func<double,double> Parse()
    {
        var evaluate=Compile();
        return x=>evaluate(x).Value;
    }
    public Func<double,Jet> Compile() => Tree().Compile();
    public F Tree()
    {
        if (source.Length > 256) throw new FormatException("Максимум 256 символов");
        if (Eat('y') && !Eat('=')) throw Error("Ожидается =");
        var f = Sum();
        Skip();
        if (pos != text.Length) throw Error("Лишний символ");
        return f;
    }
    F Sum()
    {
        var f = Product();
        while (true)
        {
            var left = f;
            if (Eat('+')) f = new("+",left,Product());
            else if (Eat('-')) f = new("-",left,Product());
            else return f;
        }
    }
    F Product()
    {
        var f = Unary();
        while (true)
        {
            var left = f;
            if (Eat('/')) f = new("/",left,Unary());
            else if (Eat('*') || Current is '(' or '√' || char.IsLetter(Current))
                f = new("*",left,Unary());
            else return f;
        }
    }
    F Unary()
    {
        if (Eat('-')) return new("neg",Unary());
        if (Eat('+')) return Unary();
        var f = Atom();
        if (!Eat('^')) return f;
        var power = Unary();
        return new("^",f,power);
    }
    F Group()
    {
        if (!Eat('(')) throw Error("Нужна скобка (");
        var f = Sum();
        if (!Eat(')')) throw Error("Нужна скобка )");
        return f;
    }
    F Atom()
    {
        Skip();
        if (Current == '(') return Group();
        if (Eat('√')) return new("sqrt",Atom());
        if (Eat('x')) return new("x");
        if (Eat('π')) return new("pi");
        int start = pos;
        if (char.IsAsciiDigit(Current) || Current == '.')
        {
            while (char.IsAsciiDigit(Current) || Current == '.') pos++;
            if (!double.TryParse(text[start..pos], NumberStyles.AllowDecimalPoint,
                    CultureInfo.InvariantCulture, out double n)) throw Error("Проверьте число");
            return n;
        }
        while (char.IsLetter(Current)) pos++;
        string name = text[start..pos];
        if (name is "pi" or "π") return new("pi");
        if (name == "e") return new("e");
        if (name=="") throw Error("Введите число или x");
        if (Operation(name)==null) throw new FormatException($"Неизвестное имя «{name}»");
        return new(name,Group());
    }
    internal static Func<double,double>? Operation(string name) => name switch
        {
            "sin" => Sin, "cos" => Cos, "tan" or "tg" => Tan,
            "asin" => Asin, "acos" => Acos, "atan" => Atan,
            "sqrt" => Sqrt, "abs" => Abs, "ln" => Log,
            "log" or "lg" => Log10, "exp" => Exp,
            _ => null
        };
}
