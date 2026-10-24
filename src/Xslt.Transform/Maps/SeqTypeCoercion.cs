using Xslt.XPath.Ast;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;
using Xslt.XPath;

namespace Xslt.Transform.Maps;

/// <summary>
/// Work package S4: the XSLT 3.0 side of <c>as</c> conversion (XSLT 3.0 section 5.4.3, XPath 3.1 section 3.1.5.2) for the types the 2.0 function
/// conversion rules do not know. <see cref="Variables.SeqType"/> calls it in XSLT 3.0 mode only; the 2.0 path is untouched.
/// </summary>
internal static class SeqTypeCoercion
{
    /// <summary>
    /// Function coercion: every item must be a function item, which is wrapped to the expected signature when it does not already match.
    /// A coercion failure is XPTY0004 (the XSLT-specific XTTE0780/XTTE0790 no longer exist in 3.0); a value that is not a function item at all
    /// is reported with <paramref name="errorCode"/>.
    /// </summary>
    public static ISequence CoerceFunctions(SequenceType type, ISequence value, string errorCode, string what)
    {
        foreach (var item in value)
            if (item is not XdmFunctionItem)
                throw new XsltDynamicException(errorCode, $"{what} does not match the required type: a function item is required");
        try { return Coercion.Coerce(value, type, new DynamicContext(), what); }
        catch (XPathDynamicException e) { throw XsltDynamicException.FromXPath(e); }
    }

    /// <summary>
    /// For an atomic target type an array in the value is atomized to its members (XSLT 3.0 5.4.3 step 1: atomization applies to arrays); a map has no
    /// atomized value (FOTY0013). Other target types and values without function items are returned as they are.
    /// </summary>
    public static ISequence AtomizeArrays(SequenceType type, ISequence value)
    {
        if (type.AtomicType == null || type.Map != null || type.Array != null) return value;
        for (int i = 0; i < value.Count; i++)
            if (value[i] is XdmFunctionItem) return ItemRules.ExpandArrays(value);
        return value;
    }
}
