using Xslt.XPath.Xdm;

using Xslt.XPath.Extensions;
using Xslt.XPath;
namespace Xslt;

/// <summary>
/// What a host function may read of the evaluation: the focus and a few dynamic context values. A function receives it when its first
/// parameter is declared as <see cref="ExtensionContext"/>; such a function depends on the focus. The type wraps the engine's dynamic
/// context so the engine can evolve; it must not be kept after the call.
/// </summary>
public sealed class ExtensionContext
{
    private readonly DynamicContext _context;

    private readonly IServiceProvider? _setServices;
    private ExtensionRunHost? _host;
    private ExtensionCallState? _call;
    private bool _looked;

    internal ExtensionContext(DynamicContext context, QName functionName, IServiceProvider? services)
    {
        _context = context; FunctionName = functionName; _setServices = services;
    }

    // Looked up on first use: a function that never asks pays nothing.
    private void Look()
    {
        if (_looked) return;
        _looked = true;
        if (_context.TryGetVariable(ExtensionCallState.VariableName, out var c)) _call = c as ExtensionCallState;
        if (_context.TryGetVariable(ExtensionRunHost.VariableName, out var h)) _host = h as ExtensionRunHost;
    }

    /// <summary>The context item; throws XPDY0002 when it is absent.</summary>
    public IItem ContextItem => _context.ContextItem ?? throw new XPathDynamicException("XPDY0002", "The context item is absent");
    /// <summary>True when a context item exists.</summary>
    public bool HasContextItem => _context.ContextItem != null;
    /// <summary>The context position; throws XPDY0002 when the context item is absent.</summary>
    public int Position => _context.ContextItem != null ? _context.Position : throw new XPathDynamicException("XPDY0002", "The context item is absent");
    /// <summary>The context size; throws XPDY0002 when the context item is absent.</summary>
    public int Size => _context.ContextItem != null ? _context.Size : throw new XPathDynamicException("XPDY0002", "The context item is absent");
    /// <summary>The static base URI, or null.</summary>
    public string? StaticBaseUri => _context.Static.BaseUri;
    /// <summary>The current date and time (stable during one evaluation).</summary>
    public DateTimeOffset CurrentDateTime => _context.CurrentDateTime;
    /// <summary>The implicit timezone in minutes from UTC.</summary>
    public int ImplicitTimezoneMinutes => _context.ImplicitTimezoneMinutes;
    /// <summary>The service provider of this call: the one the host set on the transformation (<c>XsltTransformation.ServiceProvider</c>) when there is one, else the one of the function set, or null.</summary>
    public IServiceProvider? Services { get { Look(); return _host?.Services ?? _setServices; } }
    /// <summary>The provider of the function set only (singleton factories are given this one).</summary>
    internal IServiceProvider? SetServices => _setServices;

    /// <summary>An instance kept for the rest of the run under <paramref name="key"/>; null when there is no run (no host object).</summary>
    internal object? PerTransformation(object key, Func<object> create)
    {
        Look();
        return _host?.GetOrCreate(key, create);
    }

    /// <summary>The expanded name of the function being called.</summary>
    public QName FunctionName { get; }

    /// <summary>
    /// Cooperative cancellation of this call: the token of the transformation (<c>XsltTransformation.CancellationToken</c>), linked with the call
    /// timeout of the function (<see cref="ExtensionFunctionOptions.CallTimeout"/>) when one is set. <c>CancellationToken.None</c> outside a transformation.
    /// A host function that does I/O or loops is expected to observe it; throwing <see cref="OperationCanceledException"/> ends the run (XSEC0004) or,
    /// when only the call timeout expired, fails with XSEC0003. Neither can be caught by <c>xsl:try</c>.
    /// </summary>
    public CancellationToken CancellationToken
    {
        get { Look(); return _call?.Token ?? _host?.Token ?? CancellationToken.None; }
    }

    /// <summary>True when the function was registered with <see cref="ExtensionFunctionOptions.Trusted"/>.</summary>
    public bool IsTrusted { get { Look(); return _call?.Trusted ?? false; } }

    /// <summary>
    /// A service from the per-transformation provider, falling back to the provider of the function set. Instances obtained from the transformation
    /// provider are kept for the rest of the run (one per type and transformation); the engine never creates instances itself. Null when unavailable.
    /// </summary>
    /// <param name="serviceType">The type of the service.</param>
    /// <returns>The service, or <c>null</c> when none is available.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="serviceType"/> is <c>null</c>.</exception>
    public object? GetService(Type serviceType)
    {
        ArgumentNullException.ThrowIfNull(serviceType);
        Look();
        return _host?.Resolve(serviceType) ?? _setServices?.GetService(serviceType);
    }

    /// <summary>See <see cref="GetService(Type)"/>.</summary>
    public T? GetService<T>() where T : class => GetService(typeof(T)) as T;

    /// <summary>Like <see cref="GetService{T}"/> but throws <see cref="InvalidOperationException"/> (reported as XEXT0001) when the service is missing.</summary>
    public T GetRequiredService<T>() where T : class =>
        GetService<T>() ?? throw new InvalidOperationException($"No service of type {typeof(T).FullName} is available");

    /// <summary>Sends text to the message sink of the transformation, as if the stylesheet had run <c>xsl:message</c> (<c>XsltTransformation.MessageHandler</c>). Dropped outside a transformation.</summary>
    /// <param name="text">The message text.</param>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <c>null</c>.</exception>
    public void Message(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        Look();
        _host?.MessageSink?.Invoke(text);
    }

    /// <summary>
    /// Checks a read of <paramref name="uri"/> against the security policy of the transformation and returns the absolute URI to read (a relative URI
    /// is resolved against the static base URI). Only a function registered with <see cref="ExtensionFunctionOptions.Trusted"/> may read at all: any
    /// other function, and any call outside a transformation, fails with XEXT0003 (catchable); a trusted function whose read the policy denies fails
    /// with XSEC0001 (not catchable). The policy only governs what the host code asks it about: nothing forces host code to call this.
    /// </summary>
    /// <param name="uri">The URI to read; a relative URI is resolved against the static base URI.</param>
    /// <returns>The absolute URI to read.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="uri"/> is <c>null</c>.</exception>
    /// <exception cref="XPathDynamicException">The function is not trusted, there is no transformation, or a relative URI cannot be resolved (<c>XEXT0003</c>).</exception>
    /// <exception cref="SecurityPolicyException">The security policy denies the read (<c>XSEC0001</c>).</exception>
    public Uri ResolveReadAccess(Uri uri)
    {
        ArgumentNullException.ThrowIfNull(uri);
        Look();
        var access = Authorize();
        if (!uri.IsAbsoluteUri)
        {
            if (StaticBaseUri is not { } b || !Uri.TryCreate(b, UriKind.Absolute, out var baseUri))
                throw new XPathDynamicException(ExtensionErrorCodes.Denied, $"The relative URI '{uri}' cannot be resolved: there is no absolute static base URI");
            uri = new Uri(baseUri, uri);
        }
        if (access.DenyRead(uri) is { } reason) throw SecurityPolicyException.Denied(reason);
        return uri;
    }

    /// <summary>Opens the resource <paramref name="uri"/> (file, http, https) for reading after <see cref="ResolveReadAccess"/>; the policy also governs redirects and links. Throws <see cref="FileNotFoundException"/> when it does not exist or its scheme is not handled.</summary>
    /// <param name="uri">The URI to read; a relative URI is resolved against the static base URI.</param>
    /// <returns>A stream with the content of the resource.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="uri"/> is <c>null</c>.</exception>
    /// <exception cref="XPathDynamicException">The function is not trusted, there is no transformation, or a relative URI cannot be resolved (<c>XEXT0003</c>).</exception>
    /// <exception cref="SecurityPolicyException">The security policy denies the read (<c>XSEC0001</c>).</exception>
    /// <exception cref="FileNotFoundException">The resource does not exist or its scheme is not handled.</exception>
    public Stream OpenRead(Uri uri)
    {
        var resolved = ResolveReadAccess(uri);
        try { return _host!.Access!.Open(resolved) ?? throw new FileNotFoundException($"'{resolved}' was not found or its scheme is not supported", resolved.ToString()); }
        catch (XPath.Security.AccessDeniedException e) { throw SecurityPolicyException.Denied(e.Message); }
    }

    private XPath.Security.AccessScope Authorize()
    {
        if (!(_call?.Trusted ?? false))
            throw new XPathDynamicException(ExtensionErrorCodes.Denied, $"The extension function {FunctionName} is not registered as trusted and may not read resources through the engine");
        return _host?.Access ?? throw new XPathDynamicException(ExtensionErrorCodes.Denied, "There is no security policy outside a transformation");
    }
}
