using Xslt.XPath.Xdm;

namespace Xslt.XPath.Evaluation;

internal static partial class AtomicTypes
{
    /// <summary>
    /// The built-in list types (xs:NMTOKENS, xs:IDREFS, xs:ENTITIES): XPath 3.0 lets them be targets of <c>cast</c> and <c>castable</c>,
    /// where the result is the sequence of atomic values of the item type.
    /// </summary>
    public static bool TryResolveList(QName name, out XsType itemType)
    {
        itemType = default;
        if (name.Namespace != XsNamespace) return false;
        switch (name.Local)
        {
            case "NMTOKENS": itemType = XsType.NmToken; return true;
            case "IDREFS": itemType = XsType.IdRef; return true;
            case "ENTITIES": itemType = XsType.Entity; return true;
            default: return false;
        }
    }

    /// <summary>Casts a string (or untyped) value to a list type: whitespace-separated tokens, at least one, each cast to the item type (FORG0001 otherwise).</summary>
    public static ISequence CastToList(IAtomicValue a, XsType itemType, DynamicContext c)
    {
        if (a is not (XsString or XsUntypedAtomic)) throw new XPathException("XPTY0004", $"Cannot cast {a.Type} to a list type");
        var tokens = a.StringValue.Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0) throw new XPathException("FORG0001", "A list type needs at least one item");
        var b = new Seq.Builder();
        foreach (var t in tokens) b.Add(XPathEvaluator.CastAtomic(XsString.Of(t), itemType, c));
        return b.ToSequence();
    }
}
