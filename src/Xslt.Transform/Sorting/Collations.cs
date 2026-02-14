using System.Globalization;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Sorting;

/// <summary>
/// A collation as XSLT needs it for xsl:sort, xsl:for-each-group and xsl:key. Besides ordering it can produce a hash key:
/// two strings are equal under the collation exactly when their keys are ordinally equal, so grouping and key indexes can
/// use dictionaries instead of pairwise comparison (no O(N^2) behaviour).
/// </summary>
internal abstract class XsltCollation
{
    public abstract string Uri { get; }
    public abstract int Compare(string a, string b);
    /// <summary>Equal strings under the collation produce equal keys.</summary>
    public abstract string Key(string s);
    public virtual bool Equal(string a, string b) => Compare(a, b) == 0;
}

/// <summary>The Unicode codepoint collation (the default of the default).</summary>
internal sealed class CodepointCollation : XsltCollation
{
    public static readonly CodepointCollation Instance = new();
    public override string Uri => DynamicContext.CodepointCollation;
    public override int Compare(string a, string b) => Xslt.XPath.Xdm.Atomics.CodepointCompare(a, b);
    public override string Key(string s) => s;
    public override bool Equal(string a, string b) => string.Equals(a, b, StringComparison.Ordinal);
}

/// <summary>http://www.w3.org/2005/xpath-functions/collation/html-ascii-case-insensitive: ASCII letters fold to lower case, then codepoint order.</summary>
internal sealed class HtmlAsciiCaseInsensitiveCollation : XsltCollation
{
    public const string UriValue = "http://www.w3.org/2005/xpath-functions/collation/html-ascii-case-insensitive";
    public static readonly HtmlAsciiCaseInsensitiveCollation Instance = new();
    public override string Uri => UriValue;
    public override string Key(string s)
    {
        int i = 0;
        for (; i < s.Length; i++) if (s[i] is >= 'A' and <= 'Z') break;
        if (i == s.Length) return s;
        return string.Create(s.Length, s, static (span, src) =>
        {
            for (int k = 0; k < span.Length; k++) { char c = src[k]; span[k] = c is >= 'A' and <= 'Z' ? (char)(c + 32) : c; }
        });
    }
    public override int Compare(string a, string b) => Xslt.XPath.Xdm.Atomics.CodepointCompare(Key(a), Key(b));
}

/// <summary>A linguistic collation built on the .NET culture data: a culture, comparison options and an optional upper-first rule.</summary>
internal sealed class CultureCollation(string uri, CompareInfo info, CompareOptions options, bool upperFirst) : XsltCollation
{
    public override string Uri => uri;

    public override int Compare(string a, string b)
    {
        if (!upperFirst) return Norm(info.Compare(a, b, options));
        int c = info.Compare(a, b, options | CompareOptions.IgnoreCase);
        if (c != 0) return Norm(c);
        // Equal ignoring case: the default tertiary order puts lower case first, upper-first reverses that tie-break.
        return -Norm(info.Compare(a, b, options));
    }

    public override string Key(string s) => Convert.ToHexString(info.GetSortKey(s, options).KeyData);

    private static int Norm(int c) => c < 0 ? -1 : c > 0 ? 1 : 0;
}

/// <summary>The collations known to the processor, looked up by URI.</summary>
internal static class Collations
{
    public static XsltCollation Codepoint => CodepointCollation.Instance;

    /// <summary>
    /// Resolves a collation URI (relative URIs against <paramref name="baseUri"/>). Returns null when the URI names no collation
    /// this processor supports.
    /// </summary>
    public static XsltCollation? TryResolve(string uri, string? baseUri)
    {
        uri = uri.Trim();
        if (uri.Length == 0) return null;
        string full = uri;
        if (!System.Uri.TryCreate(uri, UriKind.Absolute, out _))
        {
            if (string.IsNullOrEmpty(baseUri) || !System.Uri.TryCreate(baseUri, UriKind.Absolute, out var b)
                || !System.Uri.TryCreate(b, uri, out var abs)) return null;
            full = abs.OriginalString;
        }
        if (full == DynamicContext.CodepointCollation) return CodepointCollation.Instance;
        if (full == HtmlAsciiCaseInsensitiveCollation.UriValue) return HtmlAsciiCaseInsensitiveCollation.Instance;
        const string uca = "http://www.w3.org/2013/collation/UCA";
        if (full == uca || full.StartsWith(uca + "?", StringComparison.Ordinal)) return TryUca(full, full.Length > uca.Length ? full[(uca.Length + 1)..] : "");
        return null;
    }

    /// <summary>Resolves a whitespace-separated list of candidate URIs (the form of <c>default-collation</c>): the first supported one wins.</summary>
    public static XsltCollation? TryResolveList(string list, string? baseUri)
    {
        foreach (var u in list.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            if (TryResolve(u, baseUri) is { } c) return c;
        return null;
    }

    /// <summary>
    /// The collation implied by <c>lang</c> and <c>case-order</c> (implementation-defined when no collation is given): culture
    /// ordering of the language, lower case first unless <paramref name="caseOrder"/> is <c>upper-first</c>.
    /// </summary>
    public static XsltCollation ForLang(string? lang, string? caseOrder)
    {
        var culture = CultureOf(lang);
        bool upper = caseOrder == "upper-first";
        return new CultureCollation($"urn:xslt-transform:collation:{culture.Name}:{caseOrder}", culture.CompareInfo, CompareOptions.None, upper);
    }

    private static CultureInfo CultureOf(string? lang)
    {
        if (string.IsNullOrWhiteSpace(lang)) return CultureInfo.InvariantCulture;
        try { return CultureInfo.GetCultureInfo(lang.Trim()); }
        catch (CultureNotFoundException) { return CultureInfo.InvariantCulture; }
    }

    private static XsltCollation? TryUca(string uri, string query)
    {
        string? lang = null, strength = null, caseFirst = null, fallback = null;
        bool numeric = false;
        foreach (var part in query.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            int eq = part.IndexOf('=');
            if (eq < 0) return null;
            string k = part[..eq], v = Uri_Unescape(part[(eq + 1)..]);
            switch (k)
            {
                case "lang": lang = v; break;
                case "strength": strength = v; break;
                case "caseFirst": caseFirst = v; break;
                case "fallback": fallback = v; break;
                case "numeric": numeric = v == "yes"; break;
                case "alternate" or "backwards" or "normalization" or "maxVariable" or "reorder": break;
                default:
                    if (fallback == "no") return null;
                    break;
            }
        }
        if (strength is not (null or "primary" or "secondary" or "tertiary" or "quaternary" or "identical")) return null;
        var options = CompareOptions.None;
        if (strength == "primary") options |= CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;
        else if (strength == "secondary") options |= CompareOptions.IgnoreCase;
        if (numeric) options |= CompareOptions.NumericOrdering;
        var culture = CultureOf(lang);
        return new CultureCollation(uri, culture.CompareInfo, options, caseFirst == "upper");
    }

    private static string Uri_Unescape(string s) => System.Uri.UnescapeDataString(s);
}
