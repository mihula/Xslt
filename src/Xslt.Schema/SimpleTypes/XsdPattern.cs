using System.Text;
using System.Text.RegularExpressions;
using Xslt.XPath.Xdm;
using Xslt.XPath.Functions;
using Xslt.XPath;

namespace Xslt.Schema.SimpleTypes;

/// <summary>
/// The XSD 1.0 regular expression dialect of the <c>pattern</c> facet (XSD Part 2, appendix F). It differs from the XPath/F&amp;O dialect
/// in that a pattern is implicitly anchored (the whole lexical form must match), <c>^</c> and <c>$</c> are ordinary characters, and the
/// F&amp;O extensions are not allowed: back-references, non-capturing groups and reluctant quantifiers. The character class grammar
/// (<c>\i \c \I \C</c>, subtraction <c>[a-z-[aeiou]]</c>, <c>\p{..}</c>) is shared and is compiled by <see cref="RegexTranslator"/> in its strict XSD 1.0 mode.
/// </summary>
internal static class XsdPattern
{
    /// <summary>Compiles <paramref name="pattern"/>; false with a message when it is not a valid XSD 1.0 regular expression.</summary>
    public static bool TryCompile(string pattern, out Regex? regex, out string? error) => TryCompile(pattern, null, out regex, out error);

    /// <summary>As above, with a match time limit (RT-09: <c>SchemaSecurityOptions.RegexMatchTimeout</c>); <see cref="IsMatch"/> then raises XSEC0006 for a match that exceeds it.</summary>
    internal static bool TryCompile(string pattern, TimeSpan? matchTimeout, out Regex? regex, out string? error)
    {
        regex = null;
        if (!TryPrepare(pattern, out var prepared, out error)) return false;
        try
        {
            // The group keeps alternations inside the anchors; the translator treats ^ and $ as anchors (no multi-line flag).
            regex = RegexTranslator.Get("^(" + prepared + ")$", "", false, false, true, false, matchTimeout);
            return true;
        }
        catch (XPathDynamicException e) { error = e.Message; return false; }
        catch (ArgumentException e) { error = e.Message; return false; }
    }

    /// <summary>True when the whole of <paramref name="lexical"/> matches the compiled pattern (implicit anchoring is part of the compiled form).</summary>
    public static bool IsMatch(Regex compiled, string lexical)
    {
        try { return compiled.IsMatch(lexical); }
        catch (RegexMatchTimeoutException e) { throw Xslt.XPath.Security.LimitChecks.RegexBudget(e); }   // RT-09
    }

    /// <summary>Rewrites the XSD pattern into the F&amp;O dialect: literal anchors are escaped and F&amp;O-only constructs are rejected.</summary>
    internal static bool TryPrepare(string p, out string prepared, out string? error)
    {
        var sb = new StringBuilder(p.Length + 8);
        error = null;
        prepared = "";
        int classDepth = 0;
        char prev = '\0';          // previous significant (unescaped) character
        for (int i = 0; i < p.Length; i++)
        {
            char c = p[i];
            if (c == '\\')
            {
                if (i + 1 >= p.Length) { error = "A pattern cannot end with a backslash"; return false; }
                char n = p[i + 1];
                if (classDepth == 0 && n >= '1' && n <= '9') { error = "Back-references are not part of the XSD regular expression language"; return false; }
                sb.Append(c).Append(n);
                i++;
                if ((n == 'p' || n == 'P') && i + 1 < p.Length && p[i + 1] == '{')
                {
                    int close = p.IndexOf('}', i + 1);
                    if (close < 0) { error = "Unterminated category escape"; return false; }
                    sb.Append(p, i + 1, close - i);
                    i = close;
                }
                prev = 'x';
                continue;
            }
            if (classDepth > 0)
            {
                if (c == '[' && prev == '-') classDepth++;       // subtraction: [a-z-[aeiou]]
                else if (c == ']') classDepth--;
                sb.Append(c);
                prev = c;
                continue;
            }
            switch (c)
            {
                case '[': classDepth = 1; sb.Append(c); break;
                case '^': sb.Append("\\^"); c = 'x'; break;
                case '$': sb.Append("\\$"); c = 'x'; break;
                case '(':
                    if (i + 1 < p.Length && p[i + 1] == '?') { error = "Non-capturing groups and look-around are not part of the XSD regular expression language"; return false; }
                    sb.Append(c); break;
                case '?':
                    if (prev is '*' or '+' or '?' or '}') { error = "Reluctant quantifiers are not part of the XSD regular expression language"; return false; }
                    sb.Append(c); break;
                default: sb.Append(c); break;
            }
            prev = c;
        }
        if (classDepth != 0) { error = "Unterminated character class"; return false; }
        prepared = sb.ToString();
        return true;
    }
}
