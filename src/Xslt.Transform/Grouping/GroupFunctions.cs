using Xslt.XPath.Functions;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Grouping;

/// <summary><c>current-group()</c> and <c>current-grouping-key()</c>.</summary>
internal static class GroupFunctions
{
    /// <summary>
    /// XSLT 2.0: outside xsl:for-each-group (and for the grouping key of positional grouping) both functions return the empty
    /// sequence. XSLT 3.0 makes this a dynamic error (XTDE1061 and XTDE1071): flip this when the 3.0 mode exists.
    /// </summary>
    private const bool AbsentIsError = false;

    private static bool AbsentIsErrorFor(Xslt.XPath.Evaluation.DynamicContext c) =>
        AbsentIsError || Xslt.Transform.Functions.Defined.XsltFunctionSet.Holder(c).Run.Model.ProcessorVersion == XsltProcessorVersion.Xslt30;

    public static void Register(FunctionLibrary l)
    {
        l.RegisterFn("current-group", 0, 0, static (c, _) =>
            DynamicState.From(c).CurrentGroup
            ?? (AbsentIsErrorFor(c) ? throw new XPathException("XTDE1061", "current-group() was called but there is no current group") : Seq.Empty));
        l.RegisterFn("current-grouping-key", 0, 0, static (c, _) =>
            (ISequence?)DynamicState.From(c).CurrentGroupingKey
            ?? (AbsentIsErrorFor(c) ? throw new XPathException("XTDE1071", "current-grouping-key() was called but there is no current grouping key") : Seq.Empty));
    }
}
