using Xslt.XPath;
using Xslt.Transform.Merge;
using Xslt.XPath.Functions;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Functions.Defined;

/// <summary><c>current-merge-group()</c> and <c>current-merge-key()</c> (XSLT 3.0 section 15.5), registered for XSLT 3.0 stylesheets only.</summary>
internal static partial class XsltFunctionSet
{
    internal static void RegisterMergeAndEvaluate(FunctionLibrary l)
    {
        l.RegisterFn("current-merge-group", 0, 1, static (c, a) => CurrentMergeGroup(c, a));
        l.RegisterFn("current-merge-key", 0, 0, static (c, _) => State(c, "XTDE3510", "current-merge-key").Key);
    }

    private static MergeState State(DynamicContext c, string code, string fn) =>
        c.TryGetVariable(MergeState.VariableName, out var v) && v is MergeState s
            ? s
            : throw new XsltDynamicException(code, $"{fn}() was called but there is no current merge group");

    private static ISequence CurrentMergeGroup(DynamicContext c, ISequence[] a)
    {
        var state = State(c, "XTDE3480", "current-merge-group");
        if (a.Length == 0) return state.All;
        string? name = a[0].Count == 1 ? AtomicString(a[0][0], "current-merge-group") : throw TypeError("current-merge-group", "the source name must be a single string");
        return state.Group(name) ?? throw new XsltDynamicException("XTDE3490", $"current-merge-group: there is no xsl:merge-source named '{name}'");
    }
}
