using System.Globalization;
using System.Text;

namespace Xslt.XPath;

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
