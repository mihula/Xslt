using Xslt.XPath.Evaluation;
using Xslt.XPath.Functions;
using Xslt.XPath.Xdm;
using Xslt.XPath;

namespace Xslt.Transform.Grouping;

/// <summary><c>current-group()</c> and <c>current-grouping-key()</c>.</summary>
internal static class GroupFunctions
{
    /// <summary>
    /// XSLT 2.0: outside xsl:for-each-group (and for the grouping key of positional grouping) both functions return the empty
    /// sequence. XSLT 3.0 makes this a dynamic error (XTDE1061 and XTDE1071): flip this when the 3.0 mode exists.
    /// </summary>
    private static bool AbsentIsError(DynamicContext c) => DynamicState.From(c).Run.Model.ProcessorVersion == XsltProcessorVersion.Xslt30;

    public static void Register(FunctionLibrary l)
    {
        l.RegisterFn("current-group", 0, 0, static (c, _) =>
            (c.InvokedThroughItem is { Local: "current-group" } && AbsentIsError(c)
                ? throw new XPathDynamicException("XTDE1061", "current-group() cannot be called through a function item") : DynamicState.From(c).CurrentGroup)
            ?? (AbsentIsError(c) ? throw new XPathDynamicException("XTDE1061", "current-group() was called but there is no current group") : Seq.Empty));
        l.RegisterFn("current-grouping-key", 0, 0, static (c, _) =>
            (ISequence?)(c.InvokedThroughItem is { Local: "current-grouping-key" } && AbsentIsError(c)
                ? throw new XPathDynamicException("XTDE1071", "current-grouping-key() cannot be called through a function item") : DynamicState.From(c).CurrentGroupingKey)
            ?? (AbsentIsError(c) ? throw new XPathDynamicException("XTDE1071", "current-grouping-key() was called but there is no current grouping key") : Seq.Empty));
    }
}
