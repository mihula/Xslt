using Xslt.XPath.Security;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Extensions;

/// <summary>
/// EX4: what the host of one run (an XSLT transformation) makes available to the extension functions called in it: the cancellation token and budget,
/// the per-transformation service provider with its lifetime cache, the policy scope and the message sink. It travels in the dynamic context as a
/// reserved variable (set only when an extension function set is active, so a run without one allocates and binds nothing) and is read by
/// <see cref="ExtensionContext"/> and by the call wrapper of the XSLT integration. A run is single-threaded.
/// </summary>
internal sealed class ExtensionRunHost : ISequence
{
    void ISequence.Seal() { }
    public static readonly QName VariableName = new("urn:xslt-transform:internal", "ext-host");

    private Dictionary<Type, object>? _cache;

    public ExtensionRunHost(CancellationToken token, ExecutionBudget? budget, IServiceProvider? services, AccessScope? access, Action<string>? message)
    {
        Token = token; Budget = budget; Services = services; Access = access; MessageSink = message;
    }

    public CancellationToken Token { get; }
    public ExecutionBudget? Budget { get; }
    /// <summary>The provider the host set on the transformation, or null.</summary>
    public IServiceProvider? Services { get; }
    public AccessScope? Access { get; }
    public Action<string>? MessageSink { get; }

    /// <summary>
    /// Resolves a service through <see cref="Services"/> and keeps the instance for the rest of the run (per-transformation lifetime): the engine only
    /// asks the provider, it never creates an instance itself. Null results are not cached.
    /// </summary>
    public object? Resolve(Type type)
    {
        if (_cache != null && _cache.TryGetValue(type, out var known)) return known;
        var service = Services?.GetService(type);
        if (service != null) (_cache ??= [])[type] = service;
        return service;
    }

    private Dictionary<object, object>? _instances;

    /// <summary>EX2: the per-transformation instance of a host factory registration (the host's factory creates it, once per run).</summary>
    public object GetOrCreate(object key, Func<object> create)
    {
        if (_instances != null && _instances.TryGetValue(key, out var known)) return known;
        var made = create();
        (_instances ??= [])[key] = made;
        return made;
    }

    public int Count => 0;
    public IItem this[int index] => throw new ArgumentOutOfRangeException(nameof(index));
    public IEnumerator<IItem> GetEnumerator() { yield break; }
    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
}

/// <summary>EX4: per-call state bound for the duration of one extension call (the call timeout token, the trust flag of the function).</summary>
internal sealed class ExtensionCallState(CancellationToken token, bool trusted) : ISequence
{
    void ISequence.Seal() { }
    public static readonly QName VariableName = new("urn:xslt-transform:internal", "ext-call");

    public CancellationToken Token { get; } = token;
    public bool Trusted { get; } = trusted;

    public int Count => 0;
    public IItem this[int index] => throw new ArgumentOutOfRangeException(nameof(index));
    public IEnumerator<IItem> GetEnumerator() { yield break; }
    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
}
