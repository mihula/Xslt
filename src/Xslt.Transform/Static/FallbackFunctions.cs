using System.Text.RegularExpressions;
using Xslt.Transform.Compilation;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Functions;
using Xslt.XPath.Parsing;
using Xslt.XPath.Xdm;
using Xslt.XPath;

namespace Xslt.Transform.Static;

/// <summary>
/// The fallback error function of backwards-compatible behavior (XSLT 2.0 section 3.8): a call of an unavailable function outside the
/// standard function namespace is not a static error; it raises XTDE1425 when (and only when) it is evaluated.
/// </summary>
internal static partial class FallbackFunctions
{
    [GeneratedRegex(@"Unknown function (?<name>[^\s#]+)#(?<arity>\d+)")]
    private static partial Regex UnknownFunction();

    /// <summary>
    /// If <paramref name="error"/> is XPST0017 for a function that may bind to the fallback, adds the fallback for that name and
    /// arity to <paramref name="context"/> and returns true (the caller compiles the expression again).
    /// </summary>
    public static bool TryRegister(XPathStaticException error, Scope scope, ref StaticContext context)
    {
        if (error.ErrorCode != "XPST0017") return false;
        var m = UnknownFunction().Match(error.Message);
        if (!m.Success) return false;
        string lexical = m.Groups["name"].Value;
        int arity = int.Parse(m.Groups["arity"].Value);
        int colon = lexical.IndexOf(':');
        if (colon < 0) return false; // unprefixed: standard function namespace, a genuine XPST0017
        string prefix = lexical[..colon], local = lexical[(colon + 1)..];
        if (!scope.Ns.Namespaces.TryGetValue(prefix, out var uri) || uri.Length == 0) return false;
        if (uri == FunctionLibrary.FnNamespace) return false;
        string display = lexical;
        context = context.WithFunction(new QName(uri, local, prefix), arity, arity,
            (_, _) => throw new XPathDynamicException("XTDE1425", $"The function {display}#{arity} is not available"));
        return true;
    }
}
