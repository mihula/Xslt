using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Functions;

/// <summary>The constructor function <c>xs:numeric($arg)</c> of the union type <c>xs:numeric</c> (XPath 3.1): numeric values are returned as they are, anything else is cast to xs:double.</summary>
internal sealed class NumericConstructorModule : IFunctionModule
{
    public void Register(FunctionRegistry r)
    {
        r.Register(new QName(FunctionLibrary.XsNamespace, "numeric"), 1, 1, static (c, a) =>
        {
            var s = a[0];
            if (s.Count == 0) return Seq.Empty;
            if (s.Count > 1) throw Conv.TypeError("xs:numeric", "a sequence of more than one item is not allowed as the argument");
            var v = Atomics.AtomizeItem(s[0]);
            return AtomicTypes.IsNumeric(v) ? v : XPathEvaluator.CastAtomic(v, XsType.Double, c);
        }, XPathLanguageVersion.XPath31);
    }
}
