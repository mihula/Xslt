using Xslt.XPath.Functions;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Extensions;

/// <summary>Per-function metadata set while registering (<see cref="ExtensionFunctionSetBuilder"/>).</summary>
public sealed class ExtensionFunctionOptions
{
    internal bool IsDeterministic;
    internal bool IsVisibleInDynamicEvaluation;
    internal bool? IsAvailableInUseWhen;
    internal bool IsTrusted;
    internal TimeSpan? CallTimeoutValue;
    internal string? DescriptionText;
    internal string? ReturnTypeText;

    /// <summary>The function has no side effects and depends only on its arguments, so the engine may call it any number of times, in any order, at compile time. Default false.</summary>
    public ExtensionFunctionOptions Deterministic(bool value = true) { IsDeterministic = value; return this; }

    /// <summary>The function can be called from dynamically evaluated code (<c>xsl:evaluate</c>, <c>fn:transform</c>). Default false. The XSLT integration reads it (package EX3/EX4).</summary>
    public ExtensionFunctionOptions VisibleInDynamicEvaluation(bool value = true) { IsVisibleInDynamicEvaluation = value; return this; }

    /// <summary>
    /// The function is trusted by the host to read resources through <see cref="ExtensionContext.ResolveReadAccess"/> and <see cref="ExtensionContext.OpenRead"/>,
    /// which then apply the transformation's security policy. Without it those calls are denied (XEXT0003). Default false (EX4).
    /// </summary>
    public ExtensionFunctionOptions Trusted(bool value = true) { IsTrusted = value; return this; }

    /// <summary>
    /// A time limit for one call, delivered cooperatively through <see cref="ExtensionContext.CancellationToken"/> (linked with the run's token). Synchronous host
    /// code that ignores the token cannot be interrupted; a function that throws <see cref="OperationCanceledException"/> because of it fails with XSEC0003. Default none (EX4).
    /// </summary>
    public ExtensionFunctionOptions CallTimeout(TimeSpan timeout)
    {
        if (timeout <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(timeout), "The call timeout must be positive");
        CallTimeoutValue = timeout; return this;
    }

    /// <summary>Overrides whether a call is allowed in <c>use-when</c>; the default is <c>Deterministic</c> and no use of the context.</summary>
    public ExtensionFunctionOptions AvailableInUseWhen(bool value) { IsAvailableInUseWhen = value; return this; }

    /// <summary>Text shown in <see cref="ExtensionFunctionSet.Describe"/>.</summary>
    public ExtensionFunctionOptions Description(string text) { DescriptionText = text; return this; }

    /// <summary>
    /// Declares the XDM result type (for example <c>xs:string*</c>) of a function that returns <see cref="ISequence"/>, <see cref="XdmSequence"/> or
    /// a raw function; the result is checked against it (XPTY0004). Not allowed for results the mapping types itself.
    /// </summary>
    public ExtensionFunctionOptions Returns(string sequenceType) { ReturnTypeText = sequenceType; return this; }
}

/// <summary>One registered extension function (a delegate, or a raw function that may cover several arities) as the set reports it.</summary>
public sealed class ExtensionFunctionDescriptor
{
    internal ExtensionFunctionDescriptor(QName name, int minArity, int maxArity, IReadOnlyList<string>? parameterTypes, string? returnType, FunctionSignature? signature,
        bool usesContext, bool isRaw, ExtensionFunctionOptions options, XPathFunction function)
    {
        Name = name; MinArity = minArity; MaxArity = maxArity; ParameterTypes = parameterTypes; ReturnType = returnType; Signature = signature;
        UsesContext = usesContext; IsRaw = isRaw; Function = function;
        Deterministic = options.IsDeterministic; VisibleInDynamicEvaluation = options.IsVisibleInDynamicEvaluation; Description = options.DescriptionText;
        Trusted = options.IsTrusted; CallTimeout = options.CallTimeoutValue;
        AvailableInUseWhen = options.IsAvailableInUseWhen ?? (Deterministic && !UsesContext);
    }

    /// <summary>The expanded name.</summary>
    public QName Name { get; }
    public string Namespace => Name.Namespace;
    public string LocalName => Name.Local;
    /// <summary>The smallest arity (for a delegate function the only one).</summary>
    public int MinArity { get; }
    /// <summary>The largest arity; negative for a variadic raw function.</summary>
    public int MaxArity { get; }
    /// <summary>The XDM parameter types as text (<c>xs:string?</c>), without the <see cref="ExtensionContext"/>; null for a raw function without a signature.</summary>
    public IReadOnlyList<string>? ParameterTypes { get; }
    /// <summary>The XDM result type as text, or null for a raw function without a signature.</summary>
    public string? ReturnType { get; }
    /// <summary>The signature registered with <see cref="FunctionLibrary.RegisterSignature"/>, or null (the function item is then untyped).</summary>
    public FunctionSignature? Signature { get; }
    /// <summary>The function receives an <see cref="ExtensionContext"/> and therefore depends on the focus.</summary>
    public bool UsesContext { get; }
    /// <summary>True for a function registered with <c>RawFunction</c>.</summary>
    public bool IsRaw { get; }
    public bool Deterministic { get; }
    public bool VisibleInDynamicEvaluation { get; }
    /// <summary>The function may read through <see cref="ExtensionContext.ResolveReadAccess"/> (EX4).</summary>
    public bool Trusted { get; }
    /// <summary>The per-call time limit, or null (EX4).</summary>
    public TimeSpan? CallTimeout { get; }
    /// <summary>A call is allowed in <c>use-when</c> (availability checks are always possible).</summary>
    public bool AvailableInUseWhen { get; }
    public string? Description { get; }

    internal XPathFunction Function { get; }

    internal bool Covers(int arity) => arity >= MinArity && (MaxArity < 0 || arity <= MaxArity);

    /// <summary>The XPath 3.x expanded name text with the arity or arity range, such as <c>Q{urn:a}f#1</c>.</summary>
    public string DisplayName => MaxArity == MinArity ? $"Q{{{Namespace}}}{LocalName}#{MinArity}" : $"Q{{{Namespace}}}{LocalName}#{MinArity}..{(MaxArity < 0 ? "*" : MaxArity)}";
}
