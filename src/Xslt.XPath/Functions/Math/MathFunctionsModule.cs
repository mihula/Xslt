using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;

// The namespace is Mathematics, not Math, so that System.Math stays reachable from every file in Xslt.XPath.Functions.
namespace Xslt.XPath.Functions.Mathematics;

/// <summary>Work package X5: the <c>math:*</c> functions of F&amp;O 3.0 section 4 (namespace http://www.w3.org/2005/xpath-functions/math), available from XPath 3.0.</summary>
internal sealed class MathFunctionsModule : IFunctionModule
{
    /// <summary>The namespace of the math functions.</summary>
    public const string MathNamespace = "http://www.w3.org/2005/xpath-functions/math";

    public void Register(FunctionRegistry registry)
    {
        const XPathLanguageVersion V = XPathLanguageVersion.XPath30;
        QName N(string local) => new(MathNamespace, local);

        registry.Register(N("pi"), 0, 0, static (_, _) => new XsDouble(Math.PI), V);

        Unary(registry, "sqrt", Math.Sqrt);
        Unary(registry, "exp", Math.Exp);
        Unary(registry, "exp10", static x => Math.Pow(10, x));
        Unary(registry, "log", Math.Log);
        Unary(registry, "log10", Math.Log10);
        Unary(registry, "sin", Math.Sin);
        Unary(registry, "cos", Math.Cos);
        Unary(registry, "tan", Math.Tan);
        Unary(registry, "asin", Math.Asin);
        Unary(registry, "acos", Math.Acos);
        Unary(registry, "atan", Math.Atan);

        registry.Register(N("atan2"), 2, 2, static (_, a) =>
            new XsDouble(Math.Atan2(Conv.DoubleReq(a[0], "math:atan2"), Conv.DoubleReq(a[1], "math:atan2"))), V);

        registry.Register(N("pow"), 2, 2, static (_, a) =>
        {
            var x = Conv.DoubleOpt(a[0], "math:pow");
            double y = Conv.DoubleReq(a[1], "math:pow");
            return x == null ? Seq.Empty : new XsDouble(Pow(x.Value, y));
        }, V);

        void Unary(FunctionRegistry r, string local, Func<double, double> f)
        {
            string name = "math:" + local;
            r.Register(N(local), 1, 1, (_, a) =>
            {
                var x = Conv.DoubleOpt(a[0], name);
                return x == null ? Seq.Empty : new XsDouble(f(x.Value));
            }, V);
        }
    }

    // pow(x, 0) is 1 and pow(1, y) is 1 even for NaN; Math.Pow follows IEEE 754-2008 which agrees, but be explicit.
    private static double Pow(double x, double y)
    {
        if (y == 0 || x == 1) return 1;
        return Math.Pow(x, y);
    }
}
