using System.Text.RegularExpressions;

namespace Qt3Runner;

/// <summary>
/// Classification of tests at the XQuery level (<c>--xquery 31</c>) into the buckets of docs/xquery-design.md section 3.
/// Buckets are disjoint, checked in this order: X (skipped, with the skip reason), L (<c>fn-load-xquery-module</c>), M (module tests),
/// S (serialization assertions or serialization sets), Q-accidental (XQuery-only error tests that pass while the query starts with a
/// construct the XPath grammar rejects, so XPST0003 satisfies the test by accident), Q (XQuery-only tests; the thing to flip), R (tests
/// shared with the XPath level, re-run through the XQuery front end; protects against front-end regressions).
/// </summary>
public static class XQueryLevel
{
    public static readonly string[] BucketOrder = ["Q", "Q-accidental", "R", "S", "M", "L", "X"];

    private static readonly Regex SpecToken = new(@"^(?<fam>[A-Z]{2})(?<ver>\d\d)(?<plus>\+?)$", RegexOptions.Compiled);

    private static readonly Regex UnknownToXPath = new(
        @"^(xquery|declare|import|module|typeswitch|try|validate|ordered|unordered)\b|^<|^\(#|^``\[|^(element|attribute|document|text|comment|processing-instruction|namespace)\s*[\{a-zA-Z]",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static string Classify(TestSet set, TestCase tc, SupportTable support, TestResult r)
    {
        if (r.Status == Status.Skip) return "X";
        if (set.Name == "fn-load-xquery-module") return "L";
        if (tc.HasModule || set.Name == "prod-ModuleImport") return "M";
        if (set.Name.StartsWith("method-", StringComparison.Ordinal) || set.Name == "prod-OptionDecl.serialization" || (tc.Result != null && UsesSerialization(tc.Result))) return "S";
        if (IsXQueryOnly(set, tc, support))
            return r.Status == Status.Pass && ExpectsOnlyErrors(tc.Result) && FirstTokenUnknownToXPath(QueryText(tc)) ? "Q-accidental" : "Q";
        return "R";
    }

    private static bool UsesSerialization(Assertion a) =>
        a.Kind is "serialization-matches" or "assert-serialization" or "assert-serialization-error" || a.Children.Any(UsesSerialization);

    /// <summary>True when the test cannot run at the XPath 3.1 level: no satisfied spec alternative names an XP version we have, or the text is a prolog/module.</summary>
    private static bool IsXQueryOnly(TestSet set, TestCase tc, SupportTable support)
    {
        foreach (var d in set.Dependencies.Concat(tc.Dependencies))
        {
            if (d.Type != "spec" || !d.Satisfied) continue;
            bool xp = d.Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Any(t =>
            {
                var m = SpecToken.Match(t);
                if (!m.Success || m.Groups["fam"].Value != "XP") return false;
                int v = int.Parse(m.Groups["ver"].Value);
                return m.Groups["plus"].Length > 0 ? 31 >= v : 31 == v;
            });
            if (!xp) return true;
        }
        var text = QueryText(tc);
        return text != null && support.XQueryProlog.IsMatch(text);
    }

    /// <summary>
    /// True when the spec dependencies name an XQuery version (<c>XQ10+</c>, <c>XP31 XQ31</c>, ...) or no spec is stated at all. A spec dependency of
    /// the test case narrows the one of its set, so when the test states its own, only that one counts.
    /// </summary>
    public static bool NamesXQuery(TestSet set, TestCase tc)
    {
        var own = tc.Dependencies.Where(d => d.Type == "spec" && d.Satisfied).ToList();
        var specs = own.Count > 0 ? own : set.Dependencies.Where(d => d.Type == "spec" && d.Satisfied).ToList();
        if (specs.Count == 0) return true;
        return specs.Any(d => d.Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Any(t => SpecToken.Match(t) is { Success: true } m && m.Groups["fam"].Value == "XQ"));
    }

    private static string? QueryText(TestCase tc)
    {
        if (tc.Test != null) return tc.Test;
        try { return tc.TestFile != null ? File.ReadAllText(tc.TestFile) : null; }
        catch (IOException) { return null; }
    }

    private static bool ExpectsOnlyErrors(Assertion? a) =>
        a != null && (a.Kind == "error" || (a.Kind is "any-of" or "all-of" && a.Children.Count > 0 && a.Children.All(c => ExpectsOnlyErrors(c))));

    /// <summary>First token of the query after leading whitespace and (nested) XQuery comments.</summary>
    public static bool FirstTokenUnknownToXPath(string? text)
    {
        if (text == null) return false;
        int i = 0;
        while (i < text.Length)
        {
            if (char.IsWhiteSpace(text[i])) { i++; continue; }
            if (text.AsSpan(i).StartsWith("(:"))
            {
                int depth = 0;
                for (; i < text.Length - 1; i++)
                {
                    if (text[i] == '(' && text[i + 1] == ':') { depth++; i++; }
                    else if (text[i] == ':' && text[i + 1] == ')') { depth--; i++; if (depth == 0) { i++; break; } }
                }
                continue;
            }
            break;
        }
        return i < text.Length && UnknownToXPath.IsMatch(text[i..]);
    }
}
