using Xslt.XPath.Security;
using Xslt.Transform.Compilation;
using Xslt.XPath;
using Xslt.Transform;

namespace Xslt;

/// <summary>Options for <see cref="XsltCompiler"/>.</summary>
public sealed partial class XsltCompilerOptions
{
    /// <summary>
    /// Opens a stylesheet module referenced by <c>xsl:include</c> / <c>xsl:import</c> (absolute URI). Return null when the
    /// resource cannot be retrieved (XTSE0165). Default: <c>file:</c> URIs are read from the file system, everything else fails.
    /// </summary>
    public Func<Uri, Stream?>? StylesheetResolver { get; set; }

    /// <summary>
    /// Security policy (DTD handling, file and network access, limits, features); see docs/security.md. The executable keeps a copy as the default of its transformations.
    /// The default is the <see cref="SecurityPolicy.Restricted"/> preset: a host that sets nothing gets the secure behaviour. Trusted input:
    /// assign <see cref="SecurityPolicyBuilder.Permissive"/> or <see cref="SecurityPolicyBuilder.Legacy"/>. Null means <see cref="SecurityPolicy.Restricted"/> too.
    /// </summary>
    public SecurityPolicyBuilder Security { get; set; } = SecurityPolicyBuilder.Restricted;

    /// <summary>Values of static parameters (<c>xsl:param static="yes"</c>), known at compile time. Consumed by <c>use-when</c> and static variables.</summary>
    public IDictionary<Xslt.Xdm.QName, Xslt.Xdm.ISequence> StaticParameters { get; } = new Dictionary<Xslt.Xdm.QName, Xslt.Xdm.ISequence>();

    /// <summary>How ambiguous template rule matches are handled (default: recover by using the last matching rule). This is the XSLT 2.0 processor-wide recovery choice and it is combined with the per-mode <c>on-multiple-match</c> of XSLT 3.0 by "either says fail": <see cref="MultipleMatchPolicy.UseLast"/> leaves the decision to the modes (a mode that declares <c>on-multiple-match="fail"</c> still raises XTRE0540), <see cref="MultipleMatchPolicy.Fail"/> makes every mode fail whatever it declares.</summary>
    public MultipleMatchPolicy OnMultipleMatch { get; set; } = MultipleMatchPolicy.UseLast;
}

/// <summary>What to do when two template rules of equal import precedence and priority match the same node (XSLT 2.0 section 6.4).</summary>
public enum MultipleMatchPolicy
{
    /// <summary>Recover by choosing the rule that occurs last in the stylesheet (the default; XSLT 3.0 also uses it for a mode that does not say otherwise). Modes that declare <c>on-multiple-match="fail"</c> still fail.</summary>
    UseLast,
    /// <summary>Raise the dynamic error XTRE0540.</summary>
    Fail,
}

/// <summary>
/// Compiles a stylesheet into an immutable, thread-safe <see cref="XsltExecutable"/>. The options are read when <c>Compile</c> is called: every call works on a snapshot of the
/// <see cref="XsltCompilerOptions"/> object, which also becomes the executable's own copy, so later changes to the options object affect neither a compilation nor an executable. The stylesheet is given as a
/// <see cref="Stream"/> with its base URI, as <see cref="string"/> or <see cref="TextReader"/> (optional base URI) or as a <see cref="Uri"/> to read. Every overload has a <see cref="CancellationToken"/>
/// that stops the compilation with <c>XSEC0004</c> between modules and declarations and inside static expressions (<c>use-when</c>, static variables).
/// </summary>
public sealed class XsltCompiler
{
    private readonly XsltCompilerOptions _options;

    /// <summary>Creates a compiler; the options (default: a new <see cref="XsltCompilerOptions"/>) are copied at every <c>Compile</c> call.</summary>
    /// <param name="options">The compiler options, or <c>null</c> for a new <see cref="XsltCompilerOptions"/> with default values. The object is kept, not copied, until a <c>Compile</c> call snapshots it.</param>
    public XsltCompiler(XsltCompilerOptions? options = null) { _options = options ?? new XsltCompilerOptions(); Transform.Functions.FnTransformHook.RegisterDefault(); Transform.Functions.XsltXmlParserHook.RegisterDefault(); }

    /// <summary>Compiles the principal stylesheet module. Static errors raise <see cref="XsltStaticException"/> (XTSE*, XPST*).</summary>
    /// <param name="baseUri">The base URI of the stylesheet module; relative <c>xsl:include</c> and <c>xsl:import</c> locations are resolved against it.</param>
    /// <param name="stylesheet">The stream with the stylesheet XML.</param>
    /// <returns>The compiled, immutable executable.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="baseUri"/> or <paramref name="stylesheet"/> is <c>null</c>.</exception>
    /// <exception cref="XsltStaticException">The stylesheet has a static error.</exception>
    public XsltExecutable Compile(Uri baseUri, Stream stylesheet) => Compile(baseUri, stylesheet, CancellationToken.None);

    /// <summary>As <see cref="Compile(Uri, Stream)"/>; <paramref name="token"/> cancels the compilation with <see cref="SecurityPolicyException"/> (<c>XSEC0004</c>).</summary>
    /// <param name="baseUri">The base URI of the stylesheet module.</param>
    /// <param name="stylesheet">The stream with the stylesheet XML.</param>
    /// <param name="token">Cancels the compilation.</param>
    /// <returns>The compiled, immutable executable.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="baseUri"/> or <paramref name="stylesheet"/> is <c>null</c>.</exception>
    /// <exception cref="XsltStaticException">The stylesheet has a static error.</exception>
    /// <exception cref="SecurityPolicyException">The token was cancelled (<c>XSEC0004</c>).</exception>
    public XsltExecutable Compile(Uri baseUri, Stream stylesheet, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(baseUri);
        ArgumentNullException.ThrowIfNull(stylesheet);
        return CompileCore(baseUri, stylesheet, token, null, budgetKnown: false);
    }

    /// <summary>The budget of a compilation: the token and the <c>WallClockTimeout</c> of the policy; null when neither can stop it.</summary>
    private static global::Xslt.XPath.Security.ExecutionBudget? BudgetOf(SecurityPolicy security, CancellationToken token) =>
        global::Xslt.XPath.Security.ExecutionBudget.Create(null, security.Limits.WallClockTimeout, token);

    private XsltExecutable CompileCore(Uri baseUri, Stream stylesheet, CancellationToken token, global::Xslt.XPath.Security.ExecutionBudget? budget, bool budgetKnown)
    {
        var options = _options.Snapshot(token);
        var security = options.Security?.Build() ?? SecurityPolicy.Restricted;
        options.CompileBudget = budgetKnown ? budget : BudgetOf(security, token);
        options.ThrowIfCancelled();
        if (options.RequireStreamedExecution) options.EnableStreaming = true;
        StylesheetModel model;
        try { model = new StylesheetCompiler(options, security).Compile(baseUri, stylesheet); }
        catch (XPathErrorException e) when (security.Redaction.RedactPaths && RedactCompileError(e.Message, security, baseUri) != e.Message)
        {
            // The error leaves the compiler without absolute host paths.
            string text = RedactCompileError(e.Message, security, baseUri);   // The directory of the stylesheet is a root, whatever its spelling
            var redacted = new XPathDynamicException(e.ErrorCode, text.StartsWith(e.ErrorCode + ": ", StringComparison.Ordinal) ? text[(e.ErrorCode.Length + 2)..] : text) { Value = e.Value };
            if (e.ExplicitErrorName is { } en) redacted.ErrorName = en;
            throw e is XsltDynamicException ? XsltDynamicException.FromXPath(redacted) : XsltStaticException.FromXPath(redacted);
        }
        var executable = new XsltExecutable(model, security, baseUri.IsAbsoluteUri ? baseUri.AbsoluteUri : null) { Options = options };
        if (options.RequireStreamedExecution && options.ProcessorVersion == XsltProcessorVersion.Xslt30) RequireStreamed(executable.Streamability);
        return executable;
    }

    /// <summary>"Must stream or fail": XSTR0001 for the streamable constructs that would run in memory.</summary>
    private static void RequireStreamed(StreamabilityReport report)
    {
        var fallback = report.FallbackEntries;
        if (fallback.Count == 0) return;
        var lines = fallback.Select(e => $"{e.Construct} (line {e.Line}): {e.FallbackReason}");
        throw new XsltStaticException("XSTR0001", $"{fallback.Count} streamable construct(s) would run in memory instead of on the streaming cursor: " + string.Join("; ", lines));
    }

    /// <summary>As <see cref="Compile(Uri, Stream, CancellationToken)"/>, with the stream first like the <see cref="string"/> and <see cref="TextReader"/> overloads (the base URI last).</summary>
    /// <param name="stylesheet">The stream with the stylesheet XML.</param>
    /// <param name="baseUri">The base URI of the stylesheet module.</param>
    /// <param name="token">Cancels the compilation.</param>
    /// <returns>The compiled, immutable executable.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="baseUri"/> or <paramref name="stylesheet"/> is <c>null</c>.</exception>
    /// <exception cref="XsltStaticException">The stylesheet has a static error.</exception>
    /// <exception cref="SecurityPolicyException">The token was cancelled (<c>XSEC0004</c>).</exception>
    public XsltExecutable Compile(Stream stylesheet, Uri baseUri, CancellationToken token = default) => Compile(baseUri, stylesheet, token);

    /// <summary>Compiles the stylesheet in <paramref name="stylesheet"/>; <paramref name="baseUri"/> (default: none, so relative <c>xsl:include</c> locations cannot be resolved) is the base URI of the module.</summary>
    /// <param name="stylesheet">The stylesheet text.</param>
    /// <param name="baseUri">The base URI of the module, or <c>null</c> for none.</param>
    /// <param name="token">Cancels the compilation.</param>
    /// <returns>The compiled, immutable executable.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stylesheet"/> is <c>null</c>.</exception>
    /// <exception cref="XsltStaticException">The stylesheet has a static error.</exception>
    /// <exception cref="SecurityPolicyException">The token was cancelled (<c>XSEC0004</c>).</exception>
    public XsltExecutable Compile(string stylesheet, Uri? baseUri = null, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(stylesheet);
        return CompileText(stylesheet, baseUri, token, BudgetOf(_options.Security?.Build() ?? SecurityPolicy.Restricted, token));   // a string needs no reader: it is not copied
    }

    /// <summary>
    /// Compiles the stylesheet read from <paramref name="stylesheet"/>. It is text, so an <c>encoding</c> in its XML declaration plays no role and is dropped. <paramref name="baseUri"/> is the base URI
    /// of the module (default: none).
    /// </summary>
    /// <param name="stylesheet">The reader with the stylesheet text.</param>
    /// <param name="baseUri">The base URI of the module, or <c>null</c> for none.</param>
    /// <param name="token">Cancels the compilation.</param>
    /// <returns>The compiled, immutable executable.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stylesheet"/> is <c>null</c>.</exception>
    /// <exception cref="XsltStaticException">The stylesheet has a static error.</exception>
    /// <exception cref="SecurityPolicyException">The token was cancelled (<c>XSEC0004</c>).</exception>
    public XsltExecutable Compile(TextReader stylesheet, Uri? baseUri = null, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(stylesheet);
        // The text is read in pieces under the token and the deadline of the policy, the same budget goes on to the compilation, so the deadline covers both
        var budget = BudgetOf(_options.Security?.Build() ?? SecurityPolicy.Restricted, token);
        return CompileText(global::Xslt.XPath.Security.LimitChecks.ReadToEnd(stylesheet, budget), baseUri, token, budget);
    }

    private XsltExecutable CompileText(string text, Uri? baseUri, CancellationToken token, global::Xslt.XPath.Security.ExecutionBudget? budget)
    {
        text = DropDeclaredEncoding(text);
        return CompileCore(baseUri ?? new Uri("", UriKind.Relative), new MemoryStream(System.Text.Encoding.UTF8.GetBytes(text)), token, budget, budgetKnown: true);
    }

    /// <summary>
    /// Compiles the stylesheet at <paramref name="location"/>, which is its base URI. It is opened by the <see cref="XsltCompilerOptions.StylesheetResolver"/> when one is set, else read from the file system
    /// (<c>file:</c> URIs only). The host named it, so it is not checked against the security policy (as with a <see cref="Stream"/> the host opened).
    /// </summary>
    /// <param name="location">The absolute URI of the stylesheet; it is also its base URI.</param>
    /// <param name="token">Cancels the compilation.</param>
    /// <returns>The compiled, immutable executable.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="location"/> is <c>null</c>.</exception>
    /// <exception cref="ArgumentException"><paramref name="location"/> is not absolute, or no <see cref="XsltCompilerOptions.StylesheetResolver"/> is set (or it returns <c>null</c>) and the URI is not a <c>file:</c> URI.</exception>
    /// <exception cref="XsltStaticException">The stylesheet has a static error.</exception>
    /// <exception cref="SecurityPolicyException">The token was cancelled (<c>XSEC0004</c>).</exception>
    public XsltExecutable Compile(Uri location, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(location);
        if (!location.IsAbsoluteUri) throw new ArgumentException("The location of the stylesheet must be an absolute URI", nameof(location));
        Stream? stream = _options.StylesheetResolver?.Invoke(location);
        if (stream == null)
        {
            if (!location.IsFile) throw new ArgumentException($"No StylesheetResolver is set and '{location}' is not a file: URI", nameof(location));
            stream = File.OpenRead(location.LocalPath);
        }
        using (stream) return Compile(location, stream, token);
    }

    private static string DropDeclaredEncoding(string text)
    {
        // The text is already decoded; a declared encoding would make the XML reader decode the UTF-8 bytes handed to it a second time with the wrong table.
        if (!text.StartsWith("<?xml", StringComparison.Ordinal)) return text;
        int end = text.IndexOf("?>", StringComparison.Ordinal);
        if (end < 0) return text;
        return System.Text.RegularExpressions.Regex.Replace(text[..end], "\\s+encoding\\s*=\\s*(\"[^\"]*\"|'[^']*')", "") + text[end..];
    }

    private static string RedactCompileError(string message, SecurityPolicy security, Uri baseUri) =>
        new AccessScope(security, [baseUri.IsAbsoluteUri ? baseUri.AbsoluteUri : null]).Redact(message);
}
