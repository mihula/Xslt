using System.Text;
using System.Text.RegularExpressions;
using Xslt.XPath.Security;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Functions;

/// <summary>
/// Work package X8: the XPath 3.0/3.1 regex functions. <c>matches</c>, <c>replace</c> and <c>tokenize</c> are registered again for
/// versions 3.0 and later (shadowing the 2.0 entries in <c>StringFunctions</c>, which stay untouched) so that they use the 3.x
/// regular expression syntax (non-capturing groups, the <c>q</c> flag); <c>fn:analyze-string</c> is new in 3.0.
/// </summary>
internal sealed class RegexFunctionsModule : IFunctionModule
{
    private const XPathLanguageVersion V30 = XPathLanguageVersion.XPath30;
    private const string FnNs = FunctionLibrary.FnNamespace;

    public void Register(FunctionRegistry r)
    {
        r.RegisterFn("matches", 2, 3, static (c, a) => Matches(c, a), V30);
        r.RegisterFn("replace", 3, 4, static (c, a) => Replace(c, a), V30);
        r.RegisterFn("tokenize", 1, 3, static (c, a) => Tokenize(c, a), V30);
        r.RegisterFn("analyze-string", 2, 3, static (c, a) => AnalyzeString(c, a), V30);
    }

    private static bool HasQ(ISequence[] a, int flagsIndex, string fn) => a.Length > flagsIndex && Conv.StringReq(a[flagsIndex], fn).Contains('q');

    private static Regex Rx(DynamicContext c, ISequence[] a, string fn, int flagsIndex)
    {
        string pattern = Conv.StringReq(a[1], fn);
        string flags = a.Length > flagsIndex ? Conv.StringReq(a[flagsIndex], fn) : "";
        return RegexTranslator.Get(pattern, flags, c.Static.LanguageVersion, c.Static.Xsd11, LimitChecks.RegexTimeout(c), c.Limits?.Budget);
    }

    private static ISequence Matches(DynamicContext c, ISequence[] a)
    {
        var rx = Rx(c, a, "fn:matches", 2);
        string input = Conv.StringOrEmpty(a[0], "fn:matches");
        try { return XsBoolean.Of(rx.IsMatch(input)); }
        catch (RegexMatchTimeoutException e) when (LimitChecks.RegexRetry(c, e)) { return LimitChecks.Retried(c, a, static (c, a) => Matches(c, a)); }   // RT-05: slice of a cancellable budget
        catch (RegexMatchTimeoutException e) { throw LimitChecks.RegexBudget(c, e); }
    }

    private static ISequence Replace(DynamicContext c, ISequence[] a)
    {
        try { return ReplaceCore(c, a); }
        catch (RegexMatchTimeoutException e) when (LimitChecks.RegexRetry(c, e)) { return LimitChecks.Retried(c, a, static (c, a) => Replace(c, a)); }
        catch (RegexMatchTimeoutException e) { throw LimitChecks.RegexBudget(c, e); }
    }

    private static ISequence ReplaceCore(DynamicContext c, ISequence[] a)
    {
        string input = Conv.StringOrEmpty(a[0], "fn:replace");
        var rx = Rx(c, a, "fn:replace", 3);
        string repl = Conv.StringReq(a[2], "fn:replace");
        if (rx.IsMatch("")) throw new XPathDynamicException("FORX0003", "The pattern matches a zero-length string");
        // Flag q: the replacement is a literal string as well ($ and \ have no special meaning).
        bool literal = HasQ(a, 3, "fn:replace");
        if (!literal) ValidateReplacement(repl);
        if (LimitChecks.MaxString(c) is { } max) return XsString.Of(ReplaceLimited(rx, input, repl, literal, max));
        if (literal) return XsString.Of(rx.Replace(input, _ => repl));
        int groups = rx.GetGroupNumbers().Length - 1;
        return XsString.Of(rx.Replace(input, m => Expand(m, repl, groups)));
    }

    /// <summary>Replace with a string length limit: the growing result is checked before each piece is appended (XSEC0002).</summary>
    internal static string ReplaceLimited(Regex rx, string input, string repl, bool literal, long max)
    {
        LimitChecks.String(input.Length, max);
        int groups = rx.GetGroupNumbers().Length - 1;
        var sb = new StringBuilder();
        int last = 0;
        for (var m = rx.Match(input); m.Success; m = m.NextMatch())
        {
            sb.Append(input, last, m.Index - last);
            string piece = literal ? repl : Expand(m, repl, groups);
            LimitChecks.String((long)sb.Length + piece.Length, max);
            sb.Append(piece);
            last = m.Index + m.Length;
        }
        sb.Append(input, last, input.Length - last);
        LimitChecks.String(sb.Length, max);
        return sb.ToString();
    }

    private static void ValidateReplacement(string r)
    {
        for (int i = 0; i < r.Length; i++)
        {
            if (r[i] == '\\')
            {
                if (i + 1 >= r.Length || (r[i + 1] != '\\' && r[i + 1] != '$')) throw new XPathDynamicException("FORX0004", "Invalid replacement string");
                i++;
            }
            else if (r[i] == '$')
            {
                if (i + 1 >= r.Length || r[i + 1] < '0' || r[i + 1] > '9') throw new XPathDynamicException("FORX0004", "Invalid replacement string");
            }
        }
    }

    private static string Expand(Match m, string r, int groupCount)
    {
        if (r.IndexOf('$') < 0 && r.IndexOf('\\') < 0) return r;
        var sb = new StringBuilder();
        for (int i = 0; i < r.Length; i++)
        {
            char ch = r[i];
            if (ch == '\\') sb.Append(r[++i]);
            else if (ch == '$')
            {
                int num = r[++i] - '0';
                while (i + 1 < r.Length && r[i + 1] >= '0' && r[i + 1] <= '9' && num * 10 + (r[i + 1] - '0') <= groupCount)
                    num = num * 10 + (r[++i] - '0');
                if (num <= groupCount) sb.Append(m.Groups[num].Value);
            }
            else sb.Append(ch);
        }
        return sb.ToString();
    }

    private static ISequence Tokenize(DynamicContext c, ISequence[] a)
    {
        try { return TokenizeCore(c, a); }
        catch (RegexMatchTimeoutException e) when (LimitChecks.RegexRetry(c, e)) { return LimitChecks.Retried(c, a, static (c, a) => Tokenize(c, a)); }
        catch (RegexMatchTimeoutException e) { throw LimitChecks.RegexBudget(c, e); }
    }

    private static ISequence TokenizeCore(DynamicContext c, ISequence[] a)
    {
        if (a.Length == 1) // tokenize#1 (3.0): the whitespace-normalized input split at single spaces
        {
            string norm = string.Join(' ', Conv.StringOrEmpty(a[0], "fn:tokenize").Split([' ', '\t', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries));
            if (norm.Length == 0) return Seq.Empty;
            var tb = new Seq.Builder();
            foreach (var t in norm.Split(' ')) tb.Add(XsString.Of(t));
            return tb.ToSequence();
        }
        string input = Conv.StringOrEmpty(a[0], "fn:tokenize");
        var rx = Rx(c, a, "fn:tokenize", 2);
        if (rx.IsMatch("")) throw new XPathDynamicException("FORX0003", "The pattern matches a zero-length string");
        if (input.Length == 0) return Seq.Empty;
        var b = new Seq.Builder();
        int last = 0;
        long maxSeq = LimitChecks.MaxSequence(c) ?? long.MaxValue, produced = 0;
        for (var m = rx.Match(input); m.Success; m = m.NextMatch())
        {
            if (++produced > maxSeq) LimitChecks.Sequence(produced, maxSeq);
            b.Add(XsString.Of(input.Substring(last, m.Index - last)));
            last = m.Index + m.Length;
        }
        if (produced + 1 > maxSeq) LimitChecks.Sequence(produced + 1, maxSeq);
        b.Add(XsString.Of(input.Substring(last)));
        return b.ToSequence();
    }

    /// <summary>fn:analyze-string (F&amp;O 3.1 5.6.5): a parentless fn:analyze-string-result element with fn:match / fn:non-match children and nested fn:group elements.</summary>
    private static ISequence AnalyzeString(DynamicContext c, ISequence[] a)
    {
        try { return AnalyzeStringCore(c, a); }
        catch (RegexMatchTimeoutException e) when (LimitChecks.RegexRetry(c, e)) { return LimitChecks.Retried(c, a, static (c, a) => AnalyzeString(c, a)); }
        catch (RegexMatchTimeoutException e) { throw LimitChecks.RegexBudget(c, e); }
    }

    private static ISequence AnalyzeStringCore(DynamicContext c, ISequence[] a)
    {
        string input = Conv.StringOrEmpty(a[0], "fn:analyze-string");
        var rx = Rx(c, a, "fn:analyze-string", 2);
        if (rx.IsMatch("")) throw new XPathDynamicException("FORX0003", "The pattern matches a zero-length string");
        var parents = RegexTranslator.GroupParents(rx);
        int groupCount = rx.GetGroupNumbers().Length - 1;

        var b = new XdmTreeBuilder(null, new XdmTreeBuilderOptions { StandaloneRoot = true, MaxNodes = LimitChecks.MaxNodes(c) });
        var root = new QName(FnNs, "analyze-string-result", "");
        b.StartElement(root);
        b.Namespace("", FnNs);
        int last = 0;
        for (var m = rx.Match(input); m.Success; m = m.NextMatch())
        {
            if (m.Index > last) TextElement(b, "non-match", input.Substring(last, m.Index - last));
            b.StartElement(new QName(FnNs, "match", ""));
            EmitGroups(b, m, parents, groupCount, 0, m.Index, m.Index + m.Length);
            b.EndElement();
            last = m.Index + m.Length;
        }
        if (last < input.Length) TextElement(b, "non-match", input.Substring(last));
        b.EndElement();
        return Misc31.AnalyzeString.Typed(c, b.Complete().Root);
    }

    private static void TextElement(XdmTreeBuilder b, string local, string text)
    {
        b.StartElement(new QName(FnNs, local, ""));
        b.Text(text);
        b.EndElement();
    }

    /// <summary>
    /// Writes the content of a match (or of the group <paramref name="parent"/>) between <paramref name="from"/> and <paramref name="to"/>:
    /// text, with the directly nested groups that participated in the match as fn:group elements.
    /// </summary>
    private static void EmitGroups(XdmTreeBuilder b, Match m, int[]? parents, int groupCount, int parent, int from, int to)
    {
        int pos = from;
        string whole = m.Groups[0].Value;
        int origin = m.Index;
        for (int g = 1; g <= groupCount; g++)
        {
            int gp = parents != null && g < parents.Length ? parents[g] : 0;
            if (gp != parent) continue;
            var grp = m.Groups[g];
            if (!grp.Success || grp.Index < pos || grp.Index + grp.Length > to) continue;
            if (grp.Index > pos) b.Text(whole.Substring(pos - origin, grp.Index - pos));
            b.StartElement(new QName(FnNs, "group", ""));
            b.Attribute(new QName("", "nr", ""), g.ToString(System.Globalization.CultureInfo.InvariantCulture));
            EmitGroups(b, m, parents, groupCount, g, grp.Index, grp.Index + grp.Length);
            b.EndElement();
            pos = grp.Index + grp.Length;
        }
        if (pos < to) b.Text(whole.Substring(pos - origin, to - pos));
    }
}
