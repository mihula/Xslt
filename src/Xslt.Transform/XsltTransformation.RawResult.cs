namespace Xslt.Transform;

public sealed partial class XsltTransformation
{
    /// <summary>
    /// Delivers the principal result as the raw sequence of items instead of building a document (<c>fn:transform</c> with
    /// <c>delivery-format</c> "raw"): <see cref="XdmResult.ResultSequence"/> holds the items. XSLT 3.0 mode only.
    /// </summary>
    /// <remarks>Runtime-only switch of the run; it is not a compile option and not an output parameter of the stylesheet. Read the items from <see cref="XdmResult.ResultSequence"/> or <see cref="XdmResult.Items"/>.</remarks>
    public bool RawResult { get; set; }

    /// <summary>The global dynamic context of the last run: function items the run delivers must be called in it, not in the caller's context.</summary>
    internal Xslt.XPath.Evaluation.DynamicContext? RunGlobalContext { get; private set; }
}
