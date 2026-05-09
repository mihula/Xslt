namespace Xslt.Transform;

/// <summary>Lets a host (a test runner, an application using only the XPath library) switch on <c>fn:transform</c> for every XPath evaluation in the process.</summary>
public static class XsltFnTransform
{
    /// <summary>Registers the XSLT engine as the process-wide <c>fn:transform</c> implementation (idempotent).</summary>
    public static void Register() => Functions.FnTransformHook.RegisterDefault();
}
