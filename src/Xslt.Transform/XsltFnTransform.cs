using Xslt.XPath;
using Xslt.Transform;

namespace Xslt;

/// <summary>Lets a host (a test runner, an application using only the XPath library) switch on <c>fn:transform</c> for every XPath evaluation in the process.</summary>
public static class XsltFnTransform
{
    /// <summary>
    /// Registers the XSLT engine as the process-wide <c>fn:transform</c> implementation (idempotent). An XPath or XQuery evaluation that carries no security policy is then bound by
    /// <see cref="SecurityPolicy.Restricted"/>, which keeps <c>fn:transform</c> switched off (<c>XSEC0005</c>): the function works only where the host gave the evaluation a policy that allows it
    /// (<c>DynamicContext.Security</c>, <c>XQueryCompiler.Security</c>) or registered one with <see cref="Register(SecurityPolicy)"/>.
    /// </summary>
    public static void Register() => Transform.Functions.FnTransformHook.RegisterDefault();

    /// <summary>
    /// Registers the XSLT engine as the process-wide <c>fn:transform</c> implementation and names the policy of an XPath or XQuery evaluation that carries none (replaces an earlier registration).
    /// <c>SecurityPolicy.Permissive</c> or <c>SecurityPolicy.Legacy</c> switch <c>fn:transform</c> on for such evaluations; an evaluation with its own policy keeps it.
    /// </summary>
    public static void Register(SecurityPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(policy);
        Transform.Functions.FnTransformHook.Register(policy);
    }
}
