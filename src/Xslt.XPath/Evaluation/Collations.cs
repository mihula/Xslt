using System.Globalization;
using System.Text;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Evaluation;

/// <summary>
/// A collation as XSLT needs it for xsl:sort, xsl:for-each-group and xsl:key. Besides ordering it can produce a hash key:
/// two strings are equal under the collation exactly when their keys are ordinally equal, so grouping and key indexes can
/// use dictionaries instead of pairwise comparison (no O(N^2) behaviour).
/// </summary>
public abstract class XPathCollation
{
    /// <summary>The collation URI.</summary>
    public abstract string Uri { get; }
    /// <summary>Orders two strings: negative, zero or positive as <paramref name="a"/> sorts before, equal to or after <paramref name="b"/>.</summary>
    public abstract int Compare(string a, string b);
    /// <summary>Equal strings under the collation produce equal keys.</summary>
    public abstract string Key(string s);
    /// <summary>True when the two strings compare equal under the collation.</summary>
    public virtual bool Equal(string a, string b) => Compare(a, b) == 0;

    /// <summary>Index of the first occurrence of <paramref name="sub"/> in <paramref name="s"/> (-1 if none) and the length of the matching text.</summary>
    public virtual int IndexOf(string s, string sub, out int matchLength)
    {
        // Default for collations whose Key keeps string positions (case folding): search the keys.
        matchLength = sub.Length;
        return Key(s).IndexOf(Key(sub), StringComparison.Ordinal);
    }

    /// <summary>True when <paramref name="s"/> starts with <paramref name="prefix"/> under the collation.</summary>
    public virtual bool StartsWith(string s, string prefix) => Key(s).StartsWith(Key(prefix), StringComparison.Ordinal);
    /// <summary>True when <paramref name="s"/> ends with <paramref name="suffix"/> under the collation.</summary>
    public virtual bool EndsWith(string s, string suffix) => Key(s).EndsWith(Key(suffix), StringComparison.Ordinal);
}

/// <summary>The Unicode codepoint collation (the default of the default).</summary>
public sealed class CodepointCollation : XPathCollation
{
    /// <summary>The shared instance.</summary>
    public static readonly CodepointCollation Instance = new();
    /// <inheritdoc/>
    public override string Uri => DynamicContext.CodepointCollation;
    /// <inheritdoc/>
    public override int Compare(string a, string b) => Xslt.XPath.Xdm.Atomics.CodepointCompare(a, b);
    /// <inheritdoc/>
    public override string Key(string s) => s;
    /// <inheritdoc/>
    public override bool Equal(string a, string b) => string.Equals(a, b, StringComparison.Ordinal);
}

/// <summary>http://www.w3.org/2005/xpath-functions/collation/html-ascii-case-insensitive: ASCII letters fold to lower case, then codepoint order.</summary>
internal sealed class HtmlAsciiCaseInsensitiveCollation : XPathCollation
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
internal sealed class CultureCollation(string uri, CompareInfo info, CompareOptions options, bool upperFirst, bool identical = false, bool backwards = false) : XPathCollation
{
    public override string Uri => uri;

    // backwards=yes (French accent ordering): the secondary (accent) weights are compared from the end of the string
    private bool Backwards => backwards && (options & CompareOptions.IgnoreNonSpace) == 0;

    /// <summary>The combining marks that follow each base character, in order (the secondary weights of a decomposed string).</summary>
    private static List<string> MarkRuns(string s)
    {
        var runs = new List<string>();
        var current = new StringBuilder();
        bool any = false;
        foreach (char ch in s.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) current.Append(ch);
            else
            {
                if (any) runs.Add(current.ToString());
                current.Clear();
                any = true;
            }
        }
        if (any) runs.Add(current.ToString());
        return runs;
    }

    private int CompareBackwardsSecondary(string a, string b)
    {
        var ra = MarkRuns(a); var rb = MarkRuns(b);
        for (int i = 1; i <= Math.Min(ra.Count, rb.Count); i++)
        {
            int c = string.CompareOrdinal(ra[^i], rb[^i]);
            if (c != 0) return Norm(c);
        }
        return 0;
    }

    public override int Compare(string a, string b)
    {
        if (Backwards)
        {
            int primary = Norm(info.Compare(a, b, options | CompareOptions.IgnoreNonSpace | CompareOptions.IgnoreCase));
            if (primary != 0) return primary;
            int secondary = CompareBackwardsSecondary(a, b);
            if (secondary != 0) return secondary;
        }
        int r;
        if (!upperFirst) r = Norm(info.Compare(a, b, options));
        else
        {
            int c = info.Compare(a, b, options | CompareOptions.IgnoreCase);
            if (c != 0) return Norm(c);
            // Equal ignoring case: the default tertiary order puts lower case first, upper-first reverses that tie-break.
            r = -Norm(info.Compare(a, b, options));
        }
        // strength=identical: strings that compare equal at every level still differ when their canonical decompositions differ
        if (r == 0 && identical) r = Xslt.XPath.Xdm.Atomics.CodepointCompare(a.Normalize(NormalizationForm.FormD), b.Normalize(NormalizationForm.FormD));
        return r;
    }

    public override string Key(string s)
    {
        string key = Convert.ToHexString(info.GetSortKey(s, upperFirst ? options | CompareOptions.IgnoreCase : options).KeyData);
        if (Backwards) key = Convert.ToHexString(info.GetSortKey(s, options | CompareOptions.IgnoreNonSpace | CompareOptions.IgnoreCase).KeyData) + "|" + string.Join('|', Enumerable.Reverse(MarkRuns(s))) + "|" + key;
        // upper case first: the case pattern breaks the tie between strings that are equal ignoring case (upper case sorts before lower case)
        if (upperFirst) key += "|" + string.Concat(s.Select(static ch => char.IsUpper(ch) ? '0' : '1'));
        return key + (identical ? "|" + s.Normalize(NormalizationForm.FormD) : "");
    }

    private bool Numeric => (options & CompareOptions.NumericOrdering) != 0;

    /// <summary>
    /// A numeric collation compares whole numbers, so a match may not begin or end inside a run of digits of the string searched
    /// ("Chapter-10" does not occur in "Chapter-100", "Chapter-1" does in "Chapter-001").
    /// </summary>
    private bool BoundariesOk(string s, int start, int length) =>
        !Numeric || ((start == 0 || start >= s.Length || !(char.IsAsciiDigit(s[start]) && char.IsAsciiDigit(s[start - 1])))
            && (start + length >= s.Length || length == 0 || !(char.IsAsciiDigit(s[start + length - 1]) && char.IsAsciiDigit(s[start + length]))));

    public override int IndexOf(string s, string sub, out int matchLength)
    {
        // Linguistic matching: try every substring length at each start (matches may differ in length, e.g. ligatures).
        // With ignorable characters (alternate=blanked/shifted) a match starts at a character that counts: leading ignorables stay outside it.
        bool skipIgnorable = (options & CompareOptions.IgnoreSymbols) != 0 && info.Compare(sub, "", options) != 0;
        for (int i = 0; i <= s.Length; i++)
        {
            if (skipIgnorable && i < s.Length && info.Compare(s.AsSpan(i, 1), "", options) == 0) continue;
            for (int len = 0; i + len <= s.Length; len++)
                if (info.Compare(s.AsSpan(i, len), sub, options) == 0 && BoundariesOk(s, i, len)) { matchLength = len; return i; }
        }
        matchLength = 0;
        return -1;
    }

    // CompareInfo.IsPrefix/IsSuffix reject CompareOptions.NumericOrdering (ArgumentException); Compare accepts it, so scan lengths.
    public override bool StartsWith(string s, string prefix)
    {
        if ((options & (CompareOptions.NumericOrdering | CompareOptions.IgnoreSymbols)) == 0) return info.IsPrefix(s, prefix, options);
        for (int len = 0; len <= s.Length; len++)
            if (info.Compare(s.AsSpan(0, len), prefix, options) == 0 && BoundariesOk(s, 0, len)) return true;
        return false;
    }

    public override bool EndsWith(string s, string suffix)
    {
        if ((options & (CompareOptions.NumericOrdering | CompareOptions.IgnoreSymbols)) == 0) return info.IsSuffix(s, suffix, options);
        for (int start = s.Length; start >= 0; start--)
            if (info.Compare(s.AsSpan(start), suffix, options) == 0 && BoundariesOk(s, start, s.Length - start)) return true;
        return false;
    }

    private static int Norm(int c) => c < 0 ? -1 : c > 0 ? 1 : 0;
}

/// <summary>
/// The collations known to an XPath/XSLT processor, looked up by URI. <see cref="Default"/> holds the built-in collations (codepoint,
/// html-ascii-case-insensitive, UCA URIs); an instance can be given more collations with <see cref="Register(XPathCollation)"/> or a
/// resolver function, and be injected into a static context with <c>StaticContext.Builder.Collations(registry)</c>.
/// </summary>
public sealed class CollationRegistry
{
    private readonly Dictionary<string, XPathCollation> _byUri = new(StringComparer.Ordinal);
    private readonly List<Func<string, XPathCollation?>> _resolvers = [];

    /// <summary>The shared registry with the built-in collations; registering on it affects the whole process.</summary>
    public static CollationRegistry Default { get; } = new();

    /// <summary>Makes <paramref name="collation"/> available under its <see cref="XPathCollation.Uri"/> (replaces an earlier registration).</summary>
    public CollationRegistry Register(XPathCollation collation)
    {
        ArgumentNullException.ThrowIfNull(collation);
        lock (_byUri) _byUri[collation.Uri] = collation;
        return this;
    }

    /// <summary>Adds a resolver consulted (after exact registrations, before the built-ins) with the absolute collation URI; null = not mine.</summary>
    public CollationRegistry Register(Func<string, XPathCollation?> resolver)
    {
        ArgumentNullException.ThrowIfNull(resolver);
        lock (_byUri) _resolvers.Add(resolver);
        return this;
    }

    /// <summary>
    /// Resolves a collation URI (relative URIs against <paramref name="baseUri"/>). Returns null when the URI names no collation
    /// this processor supports.
    /// </summary>
    public XPathCollation? TryResolve(string uri, string? baseUri)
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
        lock (_byUri)
        {
            if (_byUri.TryGetValue(full, out var reg)) return reg;
            foreach (var r in _resolvers) if (r(full) is { } c) return c;
        }
        return Collations.BuiltIn(full);
    }

    /// <summary>Resolves a whitespace-separated list of candidate URIs (the form of <c>default-collation</c>): the first supported one wins.</summary>
    public XPathCollation? TryResolveList(string list, string? baseUri)
    {
        foreach (var u in list.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            if (TryResolve(u, baseUri) is { } c) return c;
        return null;
    }
}

/// <summary>The built-in collations and helpers; the lookup methods use <see cref="CollationRegistry.Default"/>.</summary>
public static class Collations
{
    /// <summary>The Unicode codepoint collation (the default collation unless a static context says otherwise).</summary>
    public static XPathCollation Codepoint => CodepointCollation.Instance;

    /// <inheritdoc cref="CollationRegistry.TryResolve"/>
    public static XPathCollation? TryResolve(string uri, string? baseUri) => CollationRegistry.Default.TryResolve(uri, baseUri);

    /// <inheritdoc cref="CollationRegistry.TryResolveList"/>
    public static XPathCollation? TryResolveList(string list, string? baseUri) => CollationRegistry.Default.TryResolveList(list, baseUri);

    internal static XPathCollation? BuiltIn(string full)
    {
        if (full == DynamicContext.CodepointCollation) return CodepointCollation.Instance;
        if (full == HtmlAsciiCaseInsensitiveCollation.UriValue) return HtmlAsciiCaseInsensitiveCollation.Instance;
        const string uca = "http://www.w3.org/2013/collation/UCA";
        if (full == uca || full.StartsWith(uca + "?", StringComparison.Ordinal)) return TryUca(full, full.Length > uca.Length ? full[(uca.Length + 1)..] : "");
        return null;
    }

    /// <summary>
    /// The collation implied by <c>lang</c> and <c>case-order</c> (implementation-defined when no collation is given): culture
    /// ordering of the language, lower case first unless <paramref name="caseOrder"/> is <c>upper-first</c>.
    /// </summary>
    public static XPathCollation ForLang(string? lang, string? caseOrder)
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

    private static XPathCollation? TryUca(string uri, string query)
    {
        string? lang = null, strength = null, caseFirst = null, fallback = null, alternate = null;
        bool numeric = false, caseLevel = false, backwards = false;
        var parts = new List<(string K, string V)>();
        foreach (var part in query.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            int eq = part.IndexOf('=');
            if (eq < 0) return null;
            parts.Add((part[..eq], Uri_Unescape(part[(eq + 1)..])));
        }
        // fallback is read first: it decides whether parameters this processor cannot honour are ignored (yes, the default) or an error (no)
        foreach (var (k, v) in parts) if (k == "fallback") fallback = v;
        if (fallback is not (null or "yes" or "no")) return null;
        bool strict = fallback == "no";
        foreach (var (k, v) in parts)
        {
            switch (k)
            {
                case "lang": lang = v; break;
                case "strength": strength = v; break;
                case "caseFirst":
                    if (strict && v is not ("upper" or "lower" or "no")) return null;
                    caseFirst = v; break;
                case "fallback": break;
                case "numeric":
                    if (strict && v is not ("yes" or "no")) return null;
                    numeric = v == "yes"; break;
                case "alternate":
                    if (strict && v is not ("non-ignorable" or "blanked" or "shifted")) return null;
                    alternate = v; break;
                case "caseLevel":
                    if (strict && v is not ("yes" or "no")) return null;
                    caseLevel = v == "yes"; break;
                case "normalization":
                    if (strict && v is not ("yes" or "no")) return null;
                    break; // .NET compares canonically equivalent strings as equal either way
                case "backwards":
                    if (strict && v is not ("yes" or "no")) return null;
                    backwards = v == "yes";
                    break;
                case "maxVariable" or "reorder":
                    if (strict) return null;   // not implemented (.NET has no equivalent): refuse rather than silently differ
                    break;
                case "version":
                    if (strict && !(System.Text.RegularExpressions.Regex.IsMatch(v, @"^\d+(\.\d+)*$") && int.Parse(v.Split('.')[0]) is >= 6 and <= 16)) return null;
                    break;
                default:
                    if (strict) return null;
                    break;
            }
        }
        if (strength is not (null or "primary" or "secondary" or "tertiary" or "quaternary" or "identical")) { if (strict) return null; strength = null; }
        var options = CompareOptions.None;
        // caseLevel=yes adds a case comparison to a primary/secondary comparison, so case is not ignored.
        if (strength == "primary") options |= CompareOptions.IgnoreNonSpace | (caseLevel ? CompareOptions.None : CompareOptions.IgnoreCase);
        else if (strength == "secondary") options |= caseLevel ? CompareOptions.None : CompareOptions.IgnoreCase;
        // alternate=blanked / shifted: variable elements (white space and punctuation) are ignored at the levels up to tertiary
        // (shifted only keeps them at the quaternary level and above, which .NET cannot express: those strengths compare them).
        if (alternate == "blanked" || (alternate == "shifted" && strength is null or "primary" or "secondary" or "tertiary"))
            options |= CompareOptions.IgnoreSymbols;
        if (numeric) options |= CompareOptions.NumericOrdering;
        var culture = CultureOf(lang);
        return new CultureCollation(uri, culture.CompareInfo, options, caseFirst == "upper", strength == "identical", backwards);
    }

    private static string Uri_Unescape(string s) => System.Uri.UnescapeDataString(s);
}
