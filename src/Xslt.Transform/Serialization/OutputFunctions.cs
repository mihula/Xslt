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
        l.RegisterFn("current-output-uri", 0, 0, static (c, _) =>
            DynamicState.From(c).Run.Transformation.BaseOutputUri is { } uri ? XsAnyUri.Of(uri.AbsoluteUri) : XdmSequence.Empty);
    }
}
