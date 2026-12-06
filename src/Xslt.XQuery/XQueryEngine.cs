using Xslt.XPath;
using Xslt.XQuery;

namespace Xslt;

/// <summary>
/// Host installation point of the XQuery engine, mirroring <c>TransformHookRegistry</c>. <c>Xslt.Transform</c> does not reference this project; a host that wants
/// <c>fn:load-xquery-module</c> in stylesheets (the XSLT <c>xquery_invocation</c> feature) or in XPath expressions calls <see cref="Install"/>. Without it the function raises FOQM0006.
/// </summary>
public static class XQueryEngine
{
    /// <summary>
    /// Installs <c>fn:load-xquery-module</c> into the XPath library: the process-wide default loader (contexts that have none) and the factory the XSLT engine uses to give every run a
    /// loader bound to the run's security policy and execution budget. Calling it again replaces the previous installation.
    /// </summary>
    /// <param name="moduleResolver">Finds the modules (trusted by the host, outside the security policy). Null: location hints are read as files through the policy of the run.</param>
    public static void Install(IModuleResolver? moduleResolver = null)
    {
        XQueryHookRegistry.Default = new XQueryModuleHost(moduleResolver);
        XQueryHookRegistry.RunFactory = (policy, budget) => new XQueryModuleHost(moduleResolver, policy, budget);
        XQueryHookRegistry.ScopedRunFactory = (policy, budget, access) => new XQueryModuleHost(moduleResolver, policy, budget, null, access);
    }

    /// <summary>Removes the installation (the function raises FOQM0006 again).</summary>
    public static void Uninstall()
    {
        XQueryHookRegistry.Default = null;
        XQueryHookRegistry.RunFactory = null;
        XQueryHookRegistry.ScopedRunFactory = null;
    }
}
