using Xslt.XPath.Functions;
using Xslt.XPath.Xdm;
using Xslt.XPath;

namespace Xslt;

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
    internal ExtensionStreamability StreamabilityValue;

    /// <summary>Declares the streamability for the streamability analysis (default <see cref="ExtensionStreamability.Unclassified"/>). <see cref="ExtensionStreamability.Motionless"/> requires atomic parameters.</summary>
    /// <param name="value">The declared streamability.</param>
    /// <returns>These options, so calls can be chained.</returns>
    public ExtensionFunctionOptions Streamability(ExtensionStreamability value) { StreamabilityValue = value; return this; }

    /// <summary>The function has no side effects and depends only on its arguments, so the engine may call it any number of times, in any order, at compile time. Default false.</summary>
    /// <param name="value"><c>true</c> to declare the function deterministic.</param>
    /// <returns>These options, so calls can be chained.</returns>
    public ExtensionFunctionOptions Deterministic(bool value = true) { IsDeterministic = value; return this; }

    /// <summary>The function can be called from dynamically evaluated code (<c>xsl:evaluate</c>, <c>fn:transform</c>). Default false. The XSLT integration reads it.</summary>
    /// <param name="value"><c>true</c> to allow calls from dynamically evaluated code.</param>
    /// <returns>These options, so calls can be chained.</returns>
    public ExtensionFunctionOptions VisibleInDynamicEvaluation(bool value = true) { IsVisibleInDynamicEvaluation = value; return this; }

    /// <summary>
    /// The function is trusted by the host to read resources through <see cref="ExtensionContext.ResolveReadAccess"/> and <see cref="ExtensionContext.OpenRead"/>,
    /// which then apply the transformation's security policy. Without it those calls are denied (XEXT0003). Default false.
    /// </summary>
    /// <param name="value"><c>true</c> to trust the function to read resources.</param>
    /// <returns>These options, so calls can be chained.</returns>
    public ExtensionFunctionOptions Trusted(bool value = true) { IsTrusted = value; return this; }

    /// <summary>
    /// A time limit for one call, delivered cooperatively through <see cref="ExtensionContext.CancellationToken"/> (linked with the run's token). Synchronous host
    /// code that ignores the token cannot be interrupted; a function that throws <see cref="OperationCanceledException"/> because of it fails with XSEC0003. Default none.
    /// </summary>
    /// <param name="timeout">The time limit of one call; it must be positive.</param>
    /// <returns>These options, so calls can be chained.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="timeout"/> is zero or negative.</exception>
    public ExtensionFunctionOptions CallTimeout(TimeSpan timeout)
    {
        if (timeout <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(timeout), "The call timeout must be positive");
        CallTimeoutValue = timeout; return this;
    }

    /// <summary>Overrides whether a call is allowed in <c>use-when</c>; the default is <c>Deterministic</c> and no use of the context.</summary>
    /// <param name="value"><c>true</c> to allow calls in <c>use-when</c>, <c>false</c> to forbid them.</param>
    /// <returns>These options, so calls can be chained.</returns>
    public ExtensionFunctionOptions AvailableInUseWhen(bool value) { IsAvailableInUseWhen = value; return this; }

    /// <summary>Text shown in <see cref="ExtensionFunctionSet.Describe"/>.</summary>
    /// <param name="text">The description text.</param>
    /// <returns>These options, so calls can be chained.</returns>
    public ExtensionFunctionOptions Description(string text) { DescriptionText = text; return this; }

    /// <summary>
    /// Declares the XDM result type (for example <c>xs:string*</c>) of a function that returns <see cref="ISequence"/>, <see cref="XdmSequence"/> or
    /// a raw function; the result is checked against it (XPTY0004). Not allowed for results the mapping types itself.
    /// </summary>
    /// <param name="sequenceType">The XDM sequence type as text, for example <c>xs:string*</c>.</param>
    /// <returns>These options, so calls can be chained.</returns>
    public ExtensionFunctionOptions Returns(string sequenceType) { ReturnTypeText = sequenceType; return this; }
}

/// <summary>One registered extension function (a delegate, or a raw function that may cover several arities) as the set reports it.</summary>
public sealed class ExtensionFunctionDescriptor
{
    internal ExtensionFunctionDescriptor(QName name, int minArity, int maxArity, IReadOnlyList<string>? parameterTypes, string? returnType,
        IReadOnlyList<(int Arity, FunctionSignature Signature)> signatures,
        bool usesContext, bool isRaw, ExtensionFunctionOptions options, XPathFunction function)
    {
        Name = name; MinArity = minArity; MaxArity = maxArity; ParameterTypes = parameterTypes; ReturnType = returnType;
        Signatures = signatures; Signature = signatures.Count > 0 ? signatures[^1].Signature : null;
        UsesContext = usesContext; IsRaw = isRaw; Function = function;
        Deterministic = options.IsDeterministic; VisibleInDynamicEvaluation = options.IsVisibleInDynamicEvaluation; Description = options.DescriptionText; Streamability = options.StreamabilityValue;
        Trusted = options.IsTrusted; CallTimeout = options.CallTimeoutValue;
        AvailableInUseWhen = options.IsAvailableInUseWhen ?? (Deterministic && !UsesContext);
    }

    /// <summary>The expanded name.</summary>
    public QName Name { get; }
    /// <summary>The namespace URI of the function name.</summary>
    public string Namespace => Name.Namespace;
    /// <summary>The local part of the function name.</summary>
    public string LocalName => Name.Local;
    /// <summary>The smallest arity (for a delegate function the only one).</summary>
    public int MinArity { get; }
    /// <summary>The largest arity; negative for a variadic raw function.</summary>
    public int MaxArity { get; }
    /// <summary>The XDM parameter types as text (<c>xs:string?</c>) of the largest arity, without the <see cref="ExtensionContext"/>; a <c>params</c> parameter is its item type followed by <c>...</c>; null for a raw function without a signature.</summary>
    public IReadOnlyList<string>? ParameterTypes { get; }
    /// <summary>The XDM result type as text, or null for a raw function without a signature.</summary>
    public string? ReturnType { get; }
    /// <summary>The signature of the largest typed arity registered with <see cref="FunctionLibrary.RegisterSignature"/>, or null (the function item is then untyped).</summary>
    internal FunctionSignature? Signature { get; }

    /// <summary>The signature of every typed arity (one per arity for optional and <c>params</c> functions); arities beyond them (a <c>params</c> function past <c>MaxVariadicArity</c>) are callable but untyped.</summary>
    internal IReadOnlyList<(int Arity, FunctionSignature Signature)> Signatures { get; }
    /// <summary>The function receives an <see cref="ExtensionContext"/> and therefore depends on the focus.</summary>
    public bool UsesContext { get; }
    /// <summary>True for a function registered with <c>RawFunction</c>.</summary>
    public bool IsRaw { get; }
    /// <summary>True when the host declared the function deterministic (the result depends only on the arguments).</summary>
    public bool Deterministic { get; }
    /// <summary>True when <c>xsl:evaluate</c> (dynamically evaluated expressions) may call the function.</summary>
    public bool VisibleInDynamicEvaluation { get; }
    /// <summary>The function may read through <see cref="ExtensionContext.ResolveReadAccess"/>.</summary>
    public bool Trusted { get; }
    /// <summary>The per-call time limit, or null.</summary>
    public TimeSpan? CallTimeout { get; }
    /// <summary>A call is allowed in <c>use-when</c> (availability checks are always possible).</summary>
    public bool AvailableInUseWhen { get; }
    /// <summary>Optional text for tooling; null when none was given.</summary>
    public string? Description { get; }
    /// <summary>The declared streamability (default <see cref="ExtensionStreamability.Unclassified"/>).</summary>
    public ExtensionStreamability Streamability { get; }

    internal XPathFunction Function { get; }

    internal bool Covers(int arity) => arity >= MinArity && (MaxArity < 0 || arity <= MaxArity);

    /// <summary>The XPath 3.x expanded name text with the arity or arity range, such as <c>Q{urn:a}f#1</c>.</summary>
    public string DisplayName => MaxArity == MinArity ? $"Q{{{Namespace}}}{LocalName}#{MinArity}" : $"Q{{{Namespace}}}{LocalName}#{MinArity}..{(MaxArity < 0 ? "*" : MaxArity)}";
}
