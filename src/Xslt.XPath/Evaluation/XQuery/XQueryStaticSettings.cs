namespace Xslt.XPath.Evaluation;

/// <summary>
/// The XQuery static-context settings that come from prolog declarations (package XQ1) and that the evaluator of later packages reads from
/// <see cref="StaticContext.XQuery"/>: constructors read the construction mode and the copy-namespaces modes, <c>order by</c> the empty order,
/// <c>unordered</c> the ordering mode. The parser tracks the same record while it reads the prolog (<c>ParserCore.Settings</c>) because the
/// boundary-space declaration is applied at parse time to direct constructors (package XQ5).
/// </summary>
internal sealed record XQueryStaticSettings(
    bool BoundarySpacePreserve = false,
    bool OrderingOrdered = true,
    bool EmptyGreatest = false,
    bool ConstructionPreserve = false,
    bool CopyNamespacesPreserve = true,
    bool CopyNamespacesInherit = true)
{
    /// <summary>The XQuery defaults: strip boundary space, ordered, empty least, construction strip, preserve and inherit namespaces.</summary>
    public static readonly XQueryStaticSettings Default = new();
}
