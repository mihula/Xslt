using Xslt.Transform.Compilation;
using Xslt.Transform;

namespace Xslt;

/// <summary>A compiled stylesheet. Immutable and safe to share between threads; each run uses its own <see cref="XsltTransformation"/>.</summary>
public sealed class XsltExecutable
{
    internal StylesheetModel Model { get; }

    internal SecurityPolicy Policy { get; }
    internal string? BaseUri { get; }
    /// <summary>The options the stylesheet was compiled with (the package resolver, for fn:transform), when known.</summary>
    internal XsltCompilerOptions? Options { get; init; }
    internal bool HasDefaultInitialTemplate => Model.NamedTemplates.ContainsKey(new Xslt.Xdm.QName(XsltNs.Uri, "initial-template", "xsl"));

    internal XsltExecutable(StylesheetModel model, SecurityPolicy policy, string? baseUri) { Model = model; Policy = policy; BaseUri = baseUri; }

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
    /// <param name="inputLocation">The absolute <c>file:</c> URI of the input document; it is also the base URI of the parsed document.</param>
    /// <param name="token">Cancels the transformation.</param>
    /// <returns>The result of the transformation.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="inputLocation"/> is <c>null</c>.</exception>
    /// <exception cref="ArgumentException"><paramref name="inputLocation"/> is not an absolute <c>file:</c> URI.</exception>
    public XdmResult Transform(Uri inputLocation, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(inputLocation);
        if (!inputLocation.IsAbsoluteUri || !inputLocation.IsFile) throw new ArgumentException($"The input location must be an absolute file: URI, not '{inputLocation}'", nameof(inputLocation));
        using var stream = File.OpenRead(inputLocation.LocalPath);
        return Transform(stream, inputLocation, token);
    }

    /// <summary>As <see cref="Transform(Uri, CancellationToken)"/> for a document read from <paramref name="input"/>; <paramref name="baseUri"/> (default: none) is its base URI. <paramref name="token"/> also stops the parse of the input (<c>XSEC0004</c>, polled every 256 reads).</summary>
    /// <param name="input">The stream with the input XML document.</param>
    /// <param name="baseUri">The base URI of the input document, or <c>null</c> for none.</param>
    /// <param name="token">Cancels the parse of the input and the transformation.</param>
    /// <returns>The result of the transformation.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="input"/> is <c>null</c>.</exception>
    public XdmResult Transform(Stream input, Uri? baseUri = null, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        // The token also stops the parse of the input (a null budget, and so no polling, when it cannot be cancelled)
        var budget = XPath.Security.ExecutionBudget.Create(null, null, token);
        var options = budget == null ? null : new XdmTreeBuilderOptions { Budget = budget };
        input = XPath.Security.PollingStream.Wrap(input, token);   // one enormous text node, comment or attribute is a single read of the reader: poll the stream as well
        var doc = baseUri == null ? XdmTreeBuilder.Load(input, (string?)null, options) : XdmTreeBuilder.Load(input, baseUri, options);
        return Transform(doc.Root, token);
    }

    /// <summary>As <see cref="Transform(Uri, CancellationToken)"/> with <paramref name="input"/> (a node or any item) as the initial context item.</summary>
    /// <param name="input">The initial context item.</param>
    /// <param name="token">Cancels the transformation.</param>
    /// <returns>The result of the transformation.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="input"/> is <c>null</c>.</exception>
    public XdmResult Transform(IItem input, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        var t = CreateTransformation();
        t.InitialContextItem = input;
        return t.Transform(token);
    }

    /// <summary>Creates the per-run state (cheap).</summary>
    public XsltTransformation CreateTransformation() => new(this);
}
