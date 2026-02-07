using Xslt.Transform.Text;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Functions;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Functions.Defined;

/// <summary>
/// The XSLT-defined functions owned by the text and IO work package (B5): <c>regex-group</c>, <c>document</c>,
/// <c>system-property</c>, <c>generate-id</c>, <c>unparsed-text*</c>, <c>unparsed-entity-*</c>, <c>element-available</c>,
/// <c>function-available</c> and <c>type-available</c>. Called once from <c>XsltFunctions.Register</c>.
/// </summary>
internal static partial class XsltFunctionSet
{
    public static void Register(FunctionLibrary l)
    {
        l.RegisterFn("regex-group", 1, 1, static (c, a) => RegexGroup(c, a[0]));
    }

    private static ISequence RegexGroup(DynamicContext c, ISequence arg)
    {
        if (arg.Count != 1) throw new XPathException("XPTY0004", "regex-group() requires a single xs:integer argument");
        var v = Atomics.AtomizeItem(arg[0]);
        if (v is XsUntypedAtomic) v = Atomics.Cast(v, XsType.Integer);
        if (v is not XsInteger n) throw new XPathException("XPTY0004", "regex-group() requires an xs:integer argument");
        if (!c.TryGetVariable(RegexGroupHolder.VariableName, out var seq) || seq is not RegexGroupHolder { Match: { } m })
            return XsString.Empty;
        if (n.Value < 0 || n.Value >= m.Groups.Count) return XsString.Empty;
        var g = m.Groups[(int)n.Value];
        return g.Success ? XsString.Of(g.Value) : XsString.Empty;
    }
}
