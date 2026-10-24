using Xslt.XPath.Xdm;

namespace Xslt.XPath.Functions.Formatting;

/// <summary>
/// The decimal formats visible to fn:format-number of the current evaluation: the part of a static context that XPath itself has no
/// place for (XQuery declares them in the prolog, XSLT with xsl:decimal-format). A host (test driver, XQuery or XSLT engine)
/// installs a set around evaluating an expression with <see cref="Use"/>; the scope follows the logical call flow, so concurrent
/// evaluations do not see each other's formats. The key of the unnamed format is the empty string, a named one is "Q{uri}local".
/// </summary>
internal static class DecimalFormatScope
{
    private static readonly AsyncLocal<IReadOnlyDictionary<string, DecimalFormat>?> Current = new();

    /// <summary>Installs <paramref name="formats"/> until the returned scope is disposed.</summary>
    public static IDisposable Use(IReadOnlyDictionary<string, DecimalFormat> formats)
    {
        var previous = Current.Value;
        Current.Value = formats;
        return new Restore(previous);
    }

    /// <summary>The unnamed decimal format of the scope, or the built-in default.</summary>
    public static DecimalFormat Unnamed => Current.Value is { } d && d.TryGetValue("", out var f) ? f : DecimalFormat.Default;

    /// <summary>The named decimal format (FODF1280 when the name is invalid, its prefix undeclared, or no such format exists).</summary>
    public static DecimalFormat Find(string lexicalName, Xslt.XPath.Parsing.StaticNamespaces? namespaces)
    {
        string s = lexicalName.Trim();
        string key;
        if (s.StartsWith("Q{", StringComparison.Ordinal))
        {
            int close = s.IndexOf('}');
            if (close < 0 || !DecimalFormat.IsNCName(s[(close + 1)..])) throw new XPathDynamicException("FODF1280", $"'{lexicalName}' is not a valid decimal format name");
            key = s;
        }
        else
        {
            int colon = s.IndexOf(':');
            string prefix = colon < 0 ? "" : s[..colon], local = colon < 0 ? s : s[(colon + 1)..];
            if (!DecimalFormat.IsNCName(local) || (colon >= 0 && !DecimalFormat.IsNCName(prefix)))
                throw new XPathDynamicException("FODF1280", $"'{lexicalName}' is not a valid decimal format name");
            string uri = "";
            if (colon >= 0 && (namespaces == null || !namespaces.TryResolve(prefix, out uri!) || uri.Length == 0))
                throw new XPathDynamicException("FODF1280", $"The prefix of the decimal format name '{lexicalName}' is not declared");
            key = "Q{" + uri + "}" + local;
        }
        if (Current.Value is { } d && d.TryGetValue(key, out var f)) return f;
        throw new XPathDynamicException("FODF1280", $"No decimal format named '{lexicalName}' is available");
    }

    private sealed class Restore(IReadOnlyDictionary<string, DecimalFormat>? previous) : IDisposable
    {
        public void Dispose() => Current.Value = previous;
    }
}
