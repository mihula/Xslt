using System.Xml.Linq;
using Xslt.Transform.Compilation;
using Xslt.Transform.Runtime;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Sorting;

/// <summary>
/// Hook for <c>xsl:sort</c> (WP-B3). Instructions that accept sort keys (xsl:for-each, xsl:apply-templates) call
/// <see cref="Compile"/> for their children and <see cref="Sort"/> before iterating. WP-A0 only recognises the elements:
/// a stylesheet that uses xsl:sort is rejected with a clear static error rather than silently unsorted.
/// </summary>
internal sealed class Sorter
{
    public static bool IsSort(XNode n) => n is XElement e && e.Name == XsltNs.Xsl + "sort";

    /// <summary>Returns null when <paramref name="parent"/> has no xsl:sort children.</summary>
    public static Sorter? Compile(CompileContext cc, XElement parent, Scope scope)
    {
        if (!parent.Elements(XsltNs.Xsl + "sort").Any()) return null;
        throw new XsltStaticException("XTSE0010", "xsl:sort is not implemented yet (WP-B3)");
    }

    public ISequence Sort(ExecContext ctx, ISequence items) => items;
}
