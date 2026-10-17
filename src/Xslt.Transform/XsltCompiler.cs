using Xslt.XPath.Security;
using Xslt.XPath.Xdm;
using Xslt.Transform.Compilation;
using Xslt.XPath;

namespace Xslt.Transform;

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
    /// The default is the <see cref="SecurityPolicy.Restricted"/> preset (SEC10a): a host that sets nothing gets the secure behaviour. Trusted input:
    /// assign <see cref="SecurityPolicyBuilder.Permissive"/> or <see cref="SecurityPolicyBuilder.Legacy"/>. Null means <see cref="SecurityPolicy.Restricted"/> too.
    /// </summary>
    public SecurityPolicyBuilder Security { get; set; } = SecurityPolicyBuilder.Restricted;

    /// <summary>Values of static parameters (<c>xsl:param static="yes"</c>), known at compile time. Consumed by <c>use-when</c> and static variables (WP-B8).</summary>
    public IDictionary<Xslt.XPath.Xdm.QName, Xslt.XPath.Xdm.ISequence> StaticParameters { get; } = new Dictionary<Xslt.XPath.Xdm.QName, Xslt.XPath.Xdm.ISequence>();

    /// <summary>How ambiguous template rule matches are handled (default: recover by using the last matching rule).</summary>
    public MultipleMatchPolicy OnMultipleMatch { get; set; } = MultipleMatchPolicy.UseLast;
}

/// <summary>What to do when two template rules of equal import precedence and priority match the same node (XSLT 2.0 section 6.4).</summary>
public enum MultipleMatchPolicy
{
    /// <summary>Recover by choosing the rule that occurs last in the stylesheet (the XSLT 3.0 default).</summary>
    UseLast,
    /// <summary>Raise the dynamic error XTRE0540.</summary>
    Fail,
}

/// <summary>Compiles a stylesheet into an immutable, thread-safe <see cref="XsltExecutable"/>.</summary>
public sealed class XsltCompiler
{
    private readonly XsltCompilerOptions _options;

    public XsltCompiler(XsltCompilerOptions? options = null) { _options = options ?? new XsltCompilerOptions(); Functions.FnTransformHook.RegisterDefault(); Functions.XsltXmlParserHook.RegisterDefault(); }

    /// <summary>Compiles the principal stylesheet module. Static errors raise <see cref="XsltStaticException"/> (XTSE*, XPST*).</summary>
    public XsltExecutable Compile(Uri baseUri, Stream stylesheet)
    {
        ArgumentNullException.ThrowIfNull(baseUri);
        ArgumentNullException.ThrowIfNull(stylesheet);
        var security = _options.Security?.Build() ?? XPath.Security.SecurityPolicy.Restricted;
        StylesheetModel model;
        try { model = new StylesheetCompiler(_options, security).Compile(baseUri, stylesheet); }
        catch (XPathErrorException e) when (security.Redaction.RedactPaths && RedactCompileError(e.Message, security, baseUri) != e.Message)
        {
            // SEC9: the error leaves the compiler without absolute host paths.
            string text = RedactCompileError(e.Message, security, baseUri);   // RT-12: the directory of the stylesheet is a root, whatever its spelling
            var redacted = new XPathDynamicException(e.ErrorCode, text.StartsWith(e.ErrorCode + ": ", StringComparison.Ordinal) ? text[(e.ErrorCode.Length + 2)..] : text) { Value = e.Value };
            if (e.ExplicitErrorName is { } en) redacted.ErrorName = en;
            throw e is XsltDynamicException ? XsltDynamicException.FromXPath(redacted) : XsltStaticException.FromXPath(redacted);
        }
        return new XsltExecutable(model, security, baseUri.IsAbsoluteUri ? baseUri.AbsoluteUri : null) { Options = _options };
    }

    private static string RedactCompileError(string message, XPath.Security.SecurityPolicy security, Uri baseUri) =>
        new AccessScope(security, [baseUri.IsAbsoluteUri ? baseUri.AbsoluteUri : null]).Redact(message);
}
