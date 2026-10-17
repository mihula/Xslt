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

    /// <summary>The XSD 1.1 type xs:error: a type with an empty value space (an item type that matches nothing, usable in sequence types and as a cast target; XPath 3.1).</summary>
    public static bool IsErrorType(QName name) => name.Namespace == XsNamespace && name.Local == "error";

    /// <summary>The XSD 1.1 type xs:dateTimeStamp: an xs:dateTime with a timezone. A value of it is an ordinary xs:dateTime item (it has no type tag of its own).</summary>
    public static bool IsStampType(QName name) => name.Namespace == XsNamespace && name.Local == "dateTimeStamp";

    /// <summary>Casts to xs:dateTimeStamp: the xs:dateTime cast, which must then carry a timezone (FORG0001 otherwise).</summary>
    public static IAtomicValue CastToStamp(IAtomicValue a, DynamicContext c)
    {
        var dt = XPathEvaluator.CastAtomic(a, XsType.DateTime, c);
        return dt is XsDateTime { HasTimezone: true } ? dt : throw new XPathDynamicException("FORG0001", "An xs:dateTimeStamp needs a timezone");
    }

    /// <summary>Casts a string (or untyped) value to a list type: whitespace-separated tokens, at least one, each cast to the item type (FORG0001 otherwise).</summary>
    public static ISequence CastToList(IAtomicValue a, XsType itemType, DynamicContext c)
    {
        if (a is not (XsString or XsUntypedAtomic)) throw new XPathDynamicException("XPTY0004", $"Cannot cast {a.Type} to a list type");
        var tokens = a.StringValue.Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0) throw new XPathDynamicException("FORG0001", "A list type needs at least one item");
        var b = new Seq.Builder();
        foreach (var t in tokens) b.Add(XPathEvaluator.CastAtomic(XsString.Of(t), itemType, c));
        return b.ToSequence();
    }
}
