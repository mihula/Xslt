using System.Runtime.CompilerServices;
using Xslt.XPath.Security;

namespace Xslt.XPath.Evaluation;

/// <summary>
/// The host services of one context lineage (LIM4a): the <c>fn:transform</c> hook, the security state (policy and caches) and the resource limits of the evaluation.
/// A <see cref="DynamicContext"/> holds at most one (<c>null</c>: nothing set, no allocation) and every copy of the context shares it.
/// <b>Immutable by construction</b>: all slots are init-only and every change is <c>with</c>, which allocates a new holder for the context that changed; an existing holder is never written,
/// so contexts on different threads may share one (the caches in the state and the budget are mutable and shared exactly as before). Compared by reference only.
/// </summary>
internal sealed record HostServices
{
    /// <summary>The holder with nothing set; the starting point of <c>with</c> for a context that has none.</summary>
    internal static readonly HostServices Empty = new();

    /// <summary>The host hook for <c>fn:transform</c>; null: the registry default.</summary>
    public ITransformHook? Transform { get; init; }

    /// <summary>The security state of the evaluation (policy plus the caches of the documents and texts the built-in loaders read); null: no policy visible.</summary>
    public SecurityState? Security { get; private init; }

    /// <summary>The limits the evaluator reads and the budget it ticks; null when none of them is set (the flag <c>DynamicContext._limited</c> mirrors this slot).</summary>
    public RunLimits? Limits { get; private init; }

    /// <summary>LIM4b: the loader of <c>fn:load-xquery-module</c> that was set on this lineage explicitly; null: the registry default (see <c>DynamicContext.XQueryLoader</c>).</summary>
    public IXQueryModuleLoader? XQueryLoader { get; init; }

    /// <summary>LIM4b: the variable resolution fallback of XQuery (global and external variables of a query module); null for XPath and XSLT.</summary>
    public Func<Xdm.QName, DynamicContext, Xdm.ISequence?>? GlobalVariables { get; init; }

    /// <summary><see cref="Security"/> and <see cref="Limits"/> change together (invariant I4): the limits of a policy are only meaningful with its state.</summary>
    public HostServices WithSecurity(SecurityState? state, RunLimits? limits) => this with { Security = state, Limits = limits };

    /// <summary>One allocation for a whole run (no chain of <c>with</c>); <paramref name="xqueryLoader"/> is the loader of the XQuery engine when the host installed it.</summary>
    public static HostServices ForRun(ITransformHook? transform, SecurityState? state, RunLimits? limits, IXQueryModuleLoader? xqueryLoader = null) =>
        new() { Transform = transform, Security = state, Limits = limits, XQueryLoader = xqueryLoader };

    public bool Equals(HostServices? other) => ReferenceEquals(this, other);
    public override int GetHashCode() => RuntimeHelpers.GetHashCode(this);
}
