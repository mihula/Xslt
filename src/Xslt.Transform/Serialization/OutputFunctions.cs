using Xslt.Transform.Grouping;
using Xslt.XPath.Functions;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Serialization;

/// <summary>Functions about final result trees.</summary>
internal static class OutputFunctions
{
    public static void Register(FunctionLibrary l)
    {
        // current-output-uri(): the base output URI of the transformation (empty when the host supplied none).
        // Called through a function item (a dynamic invocation) it has no current output URI (XSLT 3.0 bug 30411).
        l.RegisterFn("current-output-uri", 0, 0, static (c, _) =>
            c.InDynamicInvocation ? XdmSequence.Empty : CurrentOutputUri(DynamicState.From(c).Run));
    }

    /// <summary>The URI of the current final result tree: empty in temporary output state, or when the host supplied no base output URI.</summary>
    private static ISequence CurrentOutputUri(Runtime.RunState run)
    {
        if (run.TemporaryDepth > 0) return XdmSequence.Empty;
        if (run.ResultUri is { } uri) return XsAnyUri.Of(uri);
        return run.Transformation.BaseOutputUri is { } b ? XsAnyUri.Of(b.AbsoluteUri) : XdmSequence.Empty;
    }
}
