using Xslt.Transform.Accumulators;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Functions;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;
using Xslt.XPath;

namespace Xslt.Transform.Functions.Defined;

/// <summary><c>accumulator-before()</c> and <c>accumulator-after()</c> (XSLT 3.0 section 18.2.4), registered for XSLT 3.0 stylesheets only.</summary>
internal static partial class XsltFunctionSet
{
    internal static void RegisterS5a(FunctionLibrary l)
    {
        l.RegisterFn("accumulator-before", 1, 1, static (c, a) => AccumulatorValue(c, a[0], false));
        l.RegisterFn("accumulator-after", 1, 1, static (c, a) => AccumulatorValue(c, a[0], true));
    }

    private static ISequence AccumulatorValue(DynamicContext c, ISequence nameArg, bool after)
    {
        string fn = after ? "accumulator-after" : "accumulator-before";
        string lexical = StringArg(nameArg, fn) ?? throw TypeError(fn, "the accumulator name must be a string");
        var name = ResolveName(c, lexical, "") ?? throw new XsltDynamicException("XTDE3340", $"{fn}: '{lexical}' is not a valid QName with a declared prefix");
        var run = Holder(c).Run;
        if (!run.Model.Accumulators.TryGet(name, out var definition))
            throw new XsltDynamicException("XTDE3340", $"{fn}: there is no accumulator named '{lexical}'");
        if (c.ContextItem == null) throw new XPathDynamicException("XPDY0002", $"{fn}: there is no context item");
        if (c.ContextItem is not INode node || node.Kind is NodeKind.Attribute or NodeKind.Namespace) throw new XsltDynamicException("XTTE3360", $"{fn}: the context item is not a node, or is an attribute or namespace node");
        return AccumulatorState.For(run).Get(definition, node, after);
    }
}
