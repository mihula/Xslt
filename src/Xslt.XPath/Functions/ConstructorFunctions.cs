using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Functions;

/// <summary>xs:* constructor functions for the supported atomic types.</summary>
internal static class ConstructorFunctions
{
    public static void Register(FunctionLibrary l)
    {
        Add(l, "string", XsType.String);
        Add(l, "boolean", XsType.Boolean);
        Add(l, "integer", XsType.Integer);
        Add(l, "decimal", XsType.Decimal);
        Add(l, "float", XsType.Float);
        Add(l, "double", XsType.Double);
        Add(l, "untypedAtomic", XsType.UntypedAtomic);
        Add(l, "anyURI", XsType.AnyUri);
        Add(l, "QName", XsType.QName);
        foreach (var (n, t) in DateTimeFunctions.ConstructorTypes) Add(l, n, t);
        foreach (var (local, type) in AtomicTypes.ExtraTypeNames) Add(l, local, type);
    }

    private static void Add(FunctionLibrary l, string local, XsType type)
    {
        l.Register(new QName(FunctionLibrary.XsNamespace, local), 1, (c, a) =>
        {
            var s = a[0];
            if (s.Count == 1 && Atomics.IsTyped(s[0])) s = Atomics.AtomizeToSequence(s);   // a schema-annotated node atomizes to zero, one or several values
            if (s.Count == 0) return Seq.Empty;
            if (s.Count > 1) throw Conv.TypeError("xs:" + local, "a sequence of more than one item is not allowed as the argument");
            return XPathEvaluator.CastAtomic(Atomics.AtomizeItem(s[0]), type, c);
        });
    }
}
