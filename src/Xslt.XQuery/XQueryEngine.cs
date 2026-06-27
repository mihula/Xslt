namespace Xslt.XQuery;

/// <summary>
/// Host installation point of the XQuery engine, mirroring <c>TransformHookRegistry</c> (package XQ0: empty; XQ8 registers the
/// <c>fn:load-xquery-module</c> hook here). <c>Xslt.Transform</c> does not reference this project; hosts call <see cref="Install"/>.
/// </summary>
public static class XQueryEngine
{
    /// <summary>Installs the XQuery hooks into the XPath library. Nothing to install yet; idempotent.</summary>
    public static void Install() { }
}
