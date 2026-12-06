using Xslt.Transform.Runtime;
using Xslt.XPath.Extensions;
using Xslt.Transform;

namespace Xslt;

public sealed partial class XsltTransformation
{
    /// <summary>
    /// The host's service provider for this transformation: extension functions reach it through <c>ExtensionContext.Services</c> and
    /// <c>GetService</c>, which keeps one instance per type for the run. It takes precedence over the provider of the function set; the engine never creates
    /// instances itself. Not inherited by nested transformations (<c>fn:transform</c>). Default null.
    /// </summary>
    public IServiceProvider? ServiceProvider { get; set; }

    /// <summary>The object that carries the run's services to extension functions, or null when the stylesheet was compiled without an active function set (the default path).</summary>
    private ExtensionRunHost? CreateExtensionHost(RunState run) =>
        _executable.Options?.ActiveExtensionFunctions == null
            ? null
            : new ExtensionRunHost(CancellationToken, run.Budget, ServiceProvider, run.Access, text => run.Message(text));
}
