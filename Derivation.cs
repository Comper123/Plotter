using System;
using System.Collections.Generic;

namespace Plotter;

internal sealed record Derivation(string Input,string Result,IReadOnlyList<DerivationStep> Steps);
internal sealed record DerivationStep(string Title,string Explanation,string Rule,
    string Source,string Substitution,string Result,bool IsSimplification=false)
{
    internal string[] Parameters { get; init; }=[];
}

internal sealed partial record Expr
{
    bool DependsOnX => Op=="x" || A?.DependsOnX==true || B?.DependsOnX==true;
    bool IsSign => Op=="/" && B?.Op=="abs" && B.A==A;

    // The same traversal that computes the derivative reports completed subexpressions.
    internal Derivation DeriveSteps(bool second)
    {
        var source=Simplify();
        if (second) source=source.Differentiate();
        string initial=second ? source.Print() : Print();
        var steps=new List<DerivationStep>();
        if (initial!=source.Print())
            steps.Add(new("Упростим выражение",
                "Запишем функцию в более простой форме. Сохраняем ограничения исходной области определения.",
                "",initial,"",source.Print(),true));
        var seen=new HashSet<Expr>();
        var result=source.Differentiate((node,du,dv,answer)=>{
            if (seen.Add(node)) steps.Add(node.Explain(du,dv,answer));
        });
        return new(initial,result.Print(),steps);
    }

    DerivationStep Explain(Expr du,Expr dv,Expr answer)
    {
        string source=Print(),result=answer.Print();
        DerivationStep Step(string name,string explanation,string rule="",string substitution="") =>
            new(name,explanation,rule,source,substitution,result) {
                Parameters=substitution=="" ? [] : Parameters(du,dv)
            };

        if (Op=="x") return Step("Производная переменной","При изменении x на единицу значение x тоже меняется на единицу.");
        if (!DependsOnX) return Step("Производная постоянной","Это выражение не зависит от x, поэтому его производная равна нулю.","(c)′ = 0");
        if (IsSign) return Step("Локально постоянная функция",
            "При положительном u отношение равно 1, при отрицательном равно −1. На каждом таком участке производная равна нулю. При u = 0 деление невозможно.",
            "(u/abs(u))′ = 0");

        Expr a=A!, b=B!;
        string x=a.Print(), p=du.Print();
        string Factor(Expr e) => e.Op=="+" || e.Print().StartsWith('-') ? "("+e.Print()+")" : e.Print();
        string PowerOf(Expr e,string n)=>e.Print(5)+"^"+n;
        DerivationStep Chain(string name,string operation,string rule,string substitution)
        {
            string explanation=operation+(a.Op=="x" ? " Здесь u = x, поэтому u′ = 1." :
                " По правилу цепочки умножаем результат на производную внутренней функции u.");
            return Step(a.Op=="x" ? name : name+" и правило цепочки",explanation,rule,substitution);
        }
        switch (Op)
        {
            case "+":
                return Step("Сумма и разность","Дифференцируем каждое слагаемое и сохраняем его знак.",
                    "(u + v)′ = u′ + v′",$"{p} + {Factor(dv)}");
            case "*" when !a.DependsOnX || !b.DependsOnX:
                var constant=!a.DependsOnX ? a : b;
                var inner=!a.DependsOnX ? dv : du;
                return Step("Постоянный множитель","Оставляем постоянный коэффициент и умножаем его на производную зависящего от x множителя.",
                    "(c·u)′ = c·u′",$"{Factor(constant)}·{Factor(inner)}");
            case "*":
                return Step("Правило произведения","Умножаем производную первого множителя на второй. Прибавляем первый множитель, умноженный на производную второго.",
                    "(u·v)′ = u′·v + u·v′",$"{Factor(du)}·{Factor(b)} + {Factor(a)}·{Factor(dv)}");
            case "/" when dv==0:
                return Step("Деление на постоянную","Знаменатель имеет нулевую производную. Делим производную числителя на тот же ненулевой знаменатель.",
                    "(u/c)′ = u′/c",$"({p})/({b.Print()})");
            case "/":
                return Step("Правило частного","Из произведения u′ и v вычитаем произведение u и v′. Делим разность на квадрат знаменателя. Знаменатель должен быть ненулевым.",
                    "(u/v)′ = (u′·v − u·v′)/v^2",
                    $"({Factor(du)}·{Factor(b)} - {Factor(a)}·{Factor(dv)})/({PowerOf(b,"2")})");
            case "^" when dv==0:
                string n=b.Print();
                return Chain("Степенная функция","Выносим показатель в качестве множителя и уменьшаем его на единицу.",
                    "(u^n)′ = n·u^(n−1)·u′",$"{Factor(b)}·{PowerOf(a,"("+n+" - 1)")}·{Factor(du)}");
            case "^" when a.Op=="e":
                return Step("Экспонента","Экспонента сохраняется. Умножаем её на производную показателя степени.",
                    "(e^v)′ = e^v·v′",$"{source}·{Factor(dv)}");
            case "^" when !a.DependsOnX:
                return Step("Показательная функция","Сохраняем степень с положительным основанием, умножаем на натуральный логарифм основания и на производную показателя.",
                    "(a^v)′ = a^v·ln(a)·v′",$"{source}·ln({x})·{Factor(dv)}");
            case "^":
                return Step("Логарифмическое дифференцирование",
                    "При u > 0 берём логарифм степени и получаем v·ln(u). Находим производную этого произведения и умножаем её на исходную степень.",
                    "(u^v)′ = u^v·(v′·ln(u) + (v·u′)/u)",
                    $"{source}·({Factor(dv)}·ln({x}) + ({Factor(b)}·{Factor(du)})/({x}))");
            case "sin": return Chain("Синус","Производная синуса по его аргументу равна косинусу.",
                "(sin(u))′ = cos(u)·u′",$"cos({x})·{Factor(du)}");
            case "cos": return Chain("Косинус","Производная косинуса по его аргументу равна синусу с обратным знаком.",
                "(cos(u))′ = −sin(u)·u′",$"-sin({x})·{Factor(du)}");
            case "tan": case "tg": return Chain("Тангенс","Берём величину, обратную квадрату косинуса аргумента.",
                "(tan(u))′ = u′/cos(u)^2",$"({p})/cos({x})^2");
            case "sqrt": return Chain("Квадратный корень","При положительном аргументе берём единицу, делённую на удвоенный корень.",
                "(sqrt(u))′ = u′/(2·sqrt(u))",$"({p})/(2·sqrt({x}))");
            case "abs": return Chain("Модуль","При u > 0 производная модуля по аргументу равна 1, при u < 0 равна −1. При u = 0 нужна отдельная проверка.",
                "(abs(u))′ = (u·u′)/abs(u)",$"({Factor(a)}·{Factor(du)})/abs({x})");
            case "ln": return Chain("Натуральный логарифм","Для положительного аргумента берём обратную величину.",
                "(ln(u))′ = u′/u",$"({p})/({x})");
            case "lg": case "log": return Chain("Десятичный логарифм","Переходим к натуральному логарифму и делим его производную на ln(10).",
                "(log(u))′ = u′/(u·ln(10))",$"({p})/(({x})·ln(10))");
            case "exp": return Chain("Экспонента","Производная экспоненты по её аргументу равна самой экспоненте.",
                "(exp(u))′ = exp(u)·u′",$"exp({x})·{Factor(du)}");
            case "asin": case "acos":
                string minus=Op=="acos" ? "-" : "";
                return Chain(Op=="acos" ? "Арккосинус" : "Арксинус",
                    "Для аргумента между −1 и 1 делим "+(Op=="acos" ? "−1" : "1")+" на корень из разности единицы и квадрата аргумента.",
                    $"({Op}(u))′ = {minus}u′/sqrt(1−u^2)",$"{minus}({p})/sqrt(1 - {PowerOf(a,"2")})");
            case "atan": return Chain("Арктангенс","Делим единицу на сумму единицы и квадрата аргумента.",
                "(atan(u))′ = u′/(1+u^2)",$"({p})/(1 + {PowerOf(a,"2")})");
            default: throw new FormatException("Неизвестное правило дифференцирования");
        }
    }

    string[] Parameters(Expr du,Expr dv)
    {
        var a=A!;
        var b=B!;
        string u="u = "+a.Print(),up="u′ = "+du.Print();
        if(B==null) return a.Op=="x" ? [] : [u,up];
        string v="v = "+b.Print(),vp="v′ = "+dv.Print();
        return Op switch
        {
            "*" when !a.DependsOnX=>["c = "+a.Print(),"u = "+b.Print(),"u′ = "+dv.Print()],
            "*" when !b.DependsOnX=>["c = "+b.Print(),u,up],
            "/" when dv==0=>[u,up,"c = "+b.Print()],
            "^" when dv==0 && a.Op=="x"=>[],
            "^" when dv==0=>[u,up,"n = "+b.Print()],
            "^" when a.Op=="e"=>[v,vp],
            "^" when !a.DependsOnX=>["a = "+a.Print(),v,vp],
            _=>[u,up,v,vp]
        };
    }
}
