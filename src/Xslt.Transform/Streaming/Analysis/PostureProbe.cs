using Xslt.XPath.Evaluation;
using Xslt.XPath.Parsing;

namespace Xslt.Transform.Streaming.Analysis;

/// <summary>
/// P6.4b: a public entry to the expression walker for conformance measurement against the W3C sweep-and-posture tests (<c>tests/sandp</c>), which
/// assert the posture and sweep of an XPath expression evaluated in a striding context. Not used by the compiler.
/// </summary>
internal static class PostureProbe
{
    /// <summary>
    /// The posture and sweep ("grounded/motionless", ..., "roaming/free-ranging", or "unknown") of <paramref name="xpath"/> with a context item of the given
    /// posture (any case) and a node() context item type (the sandp tests do not narrow the context node kind). Throws on a static error in the expression.
    /// </summary>
    public static string Assess(string xpath, string contextPosture, IReadOnlyDictionary<string, string>? namespaces = null)
    {
        var ns = new StaticNamespaces();
        if (namespaces != null) foreach (var (p, u) in namespaces) ns.Add(p, u);
        var expr = XPathParser.Parse(xpath, ns, false, XPathLanguageVersion.XPath31);
        var posture = Enum.Parse<Posture>(contextPosture, ignoreCase: true);
        var env = new Env(new Compilation.CompileContext(new XsltCompilerOptions { ProcessorVersion = XsltProcessorVersion.Xslt30 }), new ViolationList());
        var r = new PostureSweepAnalyzer().Walk(expr, new Focus(posture, UType.Node), env);
        return r.IsUnknown ? "unknown" : r.IsViolation ? "roaming/free-ranging" : r.ToString();
    }
}
