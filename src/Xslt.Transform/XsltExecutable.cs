using Xslt.Transform.Compilation;

namespace Xslt.Transform;

/// <summary>A compiled stylesheet. Immutable and safe to share between threads; each run uses its own <see cref="XsltTransformation"/>.</summary>
public sealed class XsltExecutable
{
    internal StylesheetModel Model { get; }

    internal XPath.SecurityPolicy Policy { get; }
    internal string? BaseUri { get; }
    /// <summary>The options the stylesheet was compiled with (the package resolver, for fn:transform), when known.</summary>
    internal XsltCompilerOptions? Options { get; init; }
    internal bool HasDefaultInitialTemplate => Model.NamedTemplates.ContainsKey(new Xslt.XPath.Xdm.QName(XsltNs.Uri, "initial-template", "xsl"));

    internal XsltExecutable(StylesheetModel model, XPath.SecurityPolicy policy, string? baseUri) { Model = model; Policy = policy; BaseUri = baseUri; }

    private StreamabilityReport? _streamability;

    /// <summary>
    /// The streamability verdicts of this stylesheet's constructs (XSLT 3.0): which template rules of streamable modes, accumulators and <c>xsl:source-document</c>
    /// instructions the analysis accepts. Empty unless the stylesheet was compiled at XSLT 3.0 with <see cref="XsltCompilerOptions.EnableStreamabilityAnalysis"/> or
    /// <see cref="XsltCompilerOptions.EnableStreaming"/> set; with only the latter nothing is thrown for a rejected construct, the report says so. Each entry also says whether the construct
    /// runs on the streaming cursor or falls back to memory and why (<see cref="StreamabilityEntry.Execution"/>), which is what
    /// <see cref="XsltCompilerOptions.RequireStreamedExecution"/> checks.
    /// </summary>
    public StreamabilityReport Streamability => _streamability ??= StreamabilityReport.From(Model);

    /// <summary>
    /// Convenience for the common run: parses the <c>file:</c> document at <paramref name="inputLocation"/> (DTDs prohibited), uses it as the initial context item and transforms. The host named the file,
    /// so it is not checked against the policy (as with <see cref="XsltCompiler.Compile(Uri, CancellationToken)"/>); use <see cref="CreateTransformation"/> for anything else (parameters, mode, resolvers).
    /// </summary>
    public XdmResult Transform(Uri inputLocation, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(inputLocation);
        if (!inputLocation.IsAbsoluteUri || !inputLocation.IsFile) throw new ArgumentException($"The input location must be an absolute file: URI, not '{inputLocation}'", nameof(inputLocation));
        using var stream = File.OpenRead(inputLocation.LocalPath);
        return Transform(stream, inputLocation, token);
    }

    /// <summary>As <see cref="Transform(Uri, CancellationToken)"/> for a document read from <paramref name="input"/>; <paramref name="baseUri"/> (default: none) is its base URI. <paramref name="token"/> also stops the parse of the input (<c>XSEC0004</c>, polled every 256 reads).</summary>
    public XdmResult Transform(Stream input, Uri? baseUri = null, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        // RT-05: the token also stops the parse of the input (a null budget, and so no polling, when it cannot be cancelled)
        var budget = XPath.Security.ExecutionBudget.Create(null, null, token);
        var options = budget == null ? null : new XPath.Xdm.XdmTreeBuilderOptions { Budget = budget };
        input = XPath.Security.PollingStream.Wrap(input, token);   // one enormous text node, comment or attribute is a single read of the reader: poll the stream as well
        var doc = baseUri == null ? XPath.Xdm.XdmTreeBuilder.Load(input, (string?)null, options) : XPath.Xdm.XdmTreeBuilder.Load(input, baseUri, options);
        return Transform(doc.Root, token);
    }

    /// <summary>As <see cref="Transform(Uri, CancellationToken)"/> with <paramref name="input"/> (a node or any item) as the initial context item.</summary>
    public XdmResult Transform(XPath.Xdm.IItem input, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        var t = CreateTransformation();
        t.InitialContextItem = input;
        return t.Transform(token);
    }

    /// <summary>Creates the per-run state (cheap).</summary>
    public XsltTransformation CreateTransformation() => new(this);
}
