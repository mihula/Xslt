using System.Runtime.CompilerServices;
using Xslt.XPath.Security;

namespace Xslt.XPath.Evaluation;

/// <summary>
/// The host services of one context lineage (LIM4a to LIM4c): the <c>fn:transform</c> hook, the security state (policy and caches), the resource limits, the XQuery loader and global variables, the two resolvers and the other hooks.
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

    /// <summary>LIM4c: the resolver of <c>fn:doc</c> and friends; null: documents are loaded from the file system (see <c>DynamicContext.DocumentResolver</c>).</summary>
    public Func<string, Xdm.INode?>? DocumentResolver { get; init; }

    /// <summary>LIM4c: the resolver of <c>fn:collection</c>; null: no collections.</summary>
    public Func<string?, Xdm.ISequence?>? CollectionResolver { get; init; }

    /// <summary>LIM4c: the host hook for <c>fn:serialize</c>; null: the default.</summary>
    public ISerializerHook? Serializer { get; init; }

    /// <summary>LIM4c: the host hook for <c>fn:unparsed-text</c> and friends; null: the default.</summary>
    public IUnparsedTextResolver? UnparsedText { get; init; }

    /// <summary>LIM4c: the host hook for <c>fn:environment-variable</c>; null: the default.</summary>
    public IEnvironmentProvider? Environment { get; init; }

    /// <summary>LIM4c: the host hook for <c>fn:parse-xml</c>; null: the registry default.</summary>
    public IXmlParserHook? XmlParser { get; init; }

    /// <summary>LIM4c: the resolver of named function references; null: the default.</summary>
    public IFunctionItemResolver? FunctionItems { get; init; }

    /// <summary>LIM4c: receives <c>fn:trace</c> output; null: discard.</summary>
    public Action<string, Xdm.ISequence>? TraceHandler { get; init; }

    /// <summary><see cref="Security"/> and <see cref="Limits"/> change together (invariant I4): the limits of a policy are only meaningful with its state.</summary>
    public HostServices WithSecurity(SecurityState? state, RunLimits? limits) => this with { Security = state, Limits = limits };

    /// <summary>One allocation for a whole run (no chain of <c>with</c>); <paramref name="xqueryLoader"/> is the loader of the XQuery engine when the host installed it.</summary>
    public static HostServices ForRun(ITransformHook? transform, SecurityState? state, RunLimits? limits, IXQueryModuleLoader? xqueryLoader = null,
        Func<string, Xdm.INode?>? documentResolver = null, Func<string?, Xdm.ISequence?>? collectionResolver = null, IUnparsedTextResolver? unparsedText = null) =>
        new() { Transform = transform, Security = state, Limits = limits, XQueryLoader = xqueryLoader, DocumentResolver = documentResolver, CollectionResolver = collectionResolver, UnparsedText = unparsedText };

    public bool Equals(HostServices? other) => ReferenceEquals(this, other);
    public override int GetHashCode() => RuntimeHelpers.GetHashCode(this);
}
