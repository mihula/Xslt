using Xslt.Transform.Compilation;
using Xslt.Transform.Modes;
using Xslt.XPath.Xdm;

namespace Xslt.Transform;

/// <summary>The <c>use-accumulators</c> attribute of xsl:source-document and xsl:merge-source: a whitespace-separated list of accumulator names, or <c>#all</c>.</summary>
internal static class SourceDocumentAccumulators
{
    /// <summary>The accumulators named, or null for <c>#all</c>.</summary>
    public static QName[]? Parse(string value, Scope scope)
    {
        var tokens = value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Contains("#all")) return null;
        return tokens.Select(t => ModeSyntax.ResolveEQName(t, scope, "XTSE0020")).Distinct().ToArray();
    }
}
