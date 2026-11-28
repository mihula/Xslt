using System.Text;
using System.Text.RegularExpressions;
using Xslt.XPath.Security;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Functions;

/// <summary>String, regex and codepoint functions of F&amp;O. Only the Unicode codepoint collation is supported.</summary>
internal static class StringFunctions
{
    public static void Register(FunctionLibrary l)
    {
        l.RegisterFn("concat", 2, -1, static (c, a) =>
        {
            if (LimitChecks.MaxString(c) is { } max) return ConcatLimited(a, max);
            if (a.Length == 2) return XsString.Of(ConcatArg(a[0]) + ConcatArg(a[1]));
            var sb = new StringBuilder();
            foreach (var s in a) sb.Append(ConcatArg(s));
            return XsString.Of(sb.ToString());
        });
        l.RegisterFn("string-join", 2, 2, static (c, a) =>
        {
            var parts = Conv.Strings(a[0], "fn:string-join");
            string sep = Conv.StringReq(a[1], "fn:string-join");
            if (LimitChecks.MaxString(c) is { } max) CheckJoin(parts, sep, max);
            return XsString.Of(string.Join(sep, parts));
        });
        l.RegisterFn("string-length", 0, 1, static (c, a) =>
            XsInteger.Of(CodepointLength(a.Length == 0 ? Conv.ContextItem(c).StringValue : Conv.StringOrEmpty(a[0], "fn:string-length"))));
        l.RegisterFn("normalize-space", 0, 1, static (c, a) =>
            XsString.Of(NormalizeSpace(a.Length == 0 ? Conv.ContextItem(c).StringValue : Conv.StringOrEmpty(a[0], "fn:normalize-space"))));
        l.RegisterFn("upper-case", 1, 1, static (_, a) => XsString.Of(FullCaseMapping.ToUpper(Conv.StringOrEmpty(a[0], "fn:upper-case"))));
        l.RegisterFn("lower-case", 1, 1, static (_, a) => XsString.Of(FullCaseMapping.ToLower(Conv.StringOrEmpty(a[0], "fn:lower-case"))));
        l.RegisterFn("substring", 2, 3, static (_, a) => Substring(a));
        l.RegisterFn("substring-before", 2, 3, static (_, a) =>
        {
            string s = Conv.StringOrEmpty(a[0], "fn:substring-before"), t = Conv.StringOrEmpty(a[1], "fn:substring-before");
            int i = t.Length == 0 ? 0 : s.IndexOf(t, StringComparison.Ordinal);
            return XsString.Of(i < 0 ? "" : s[..i]);
        });
        l.RegisterFn("substring-after", 2, 3, static (_, a) =>
        {
            string s = Conv.StringOrEmpty(a[0], "fn:substring-after"), t = Conv.StringOrEmpty(a[1], "fn:substring-after");
            int i = t.Length == 0 ? 0 : s.IndexOf(t, StringComparison.Ordinal);
            return XsString.Of(i < 0 ? "" : s[(i + t.Length)..]);
        });
        l.RegisterFn("contains", 2, 3, static (_, a) =>
            XsBoolean.Of(Conv.StringOrEmpty(a[0], "fn:contains").Contains(Conv.StringOrEmpty(a[1], "fn:contains"), StringComparison.Ordinal)));
        l.RegisterFn("starts-with", 2, 3, static (_, a) =>
            XsBoolean.Of(Conv.StringOrEmpty(a[0], "fn:starts-with").StartsWith(Conv.StringOrEmpty(a[1], "fn:starts-with"), StringComparison.Ordinal)));
        l.RegisterFn("ends-with", 2, 3, static (_, a) =>
            XsBoolean.Of(Conv.StringOrEmpty(a[0], "fn:ends-with").EndsWith(Conv.StringOrEmpty(a[1], "fn:ends-with"), StringComparison.Ordinal)));
        l.RegisterFn("translate", 3, 3, static (_, a) =>
            XsString.Of(Translate(Conv.StringOrEmpty(a[0], "fn:translate"), Conv.StringReq(a[1], "fn:translate"), Conv.StringReq(a[2], "fn:translate"))));
        l.RegisterFn("compare", 2, 3, static (_, a) =>
        {
            var x = Conv.StringOpt(a[0], "fn:compare");
            var y = Conv.StringOpt(a[1], "fn:compare");
            if (x == null || y == null) return Seq.Empty;
            return XsInteger.Of(Atomics.CodepointCompare(x, y));
        });
        l.RegisterFn("codepoints-to-string", 1, 1, static (_, a) => CodepointsToString(a[0]));
        l.RegisterFn("string-to-codepoints", 1, 1, static (c, a) => StringToCodepoints(Conv.StringOrEmpty(a[0], "fn:string-to-codepoints"), LimitChecks.MaxSequence(c)));
        l.RegisterFn("matches", 2, 3, static (c, a) => MatchesGuarded(c, a));
        l.RegisterFn("replace", 3, 4, static (c, a) => ReplaceGuarded(c, a));
        l.RegisterFn("tokenize", 2, 3, static (c, a) => TokenizeGuarded(c, a));
    }

    // RT-05: a regular-expression match of a budget that a token or deadline can stop runs in slices (LimitChecks.RegexTimeout); a slice that times out runs the whole function again with a longer one.
    private static ISequence MatchesGuarded(DynamicContext c, ISequence[] a)
    {
        var rx = Rx(c, a, "fn:matches", 2);
        string input = Conv.StringOrEmpty(a[0], "fn:matches");
        try { return XsBoolean.Of(rx.IsMatch(input)); }
        catch (RegexMatchTimeoutException e) when (LimitChecks.RegexRetry(c, e)) { return LimitChecks.Retried(c, a, static (c, a) => MatchesGuarded(c, a)); }
        catch (RegexMatchTimeoutException e) { throw LimitChecks.RegexBudget(c, e); }
    }

    private static ISequence ReplaceGuarded(DynamicContext c, ISequence[] a)
    {
        try { return Replace(c, a); }
        catch (RegexMatchTimeoutException e) when (LimitChecks.RegexRetry(c, e)) { return LimitChecks.Retried(c, a, static (c, a) => ReplaceGuarded(c, a)); }
        catch (RegexMatchTimeoutException e) { throw LimitChecks.RegexBudget(c, e); }
    }

    private static ISequence TokenizeGuarded(DynamicContext c, ISequence[] a)
    {
        try { return Tokenize(c, a); }
        catch (RegexMatchTimeoutException e) when (LimitChecks.RegexRetry(c, e)) { return LimitChecks.Retried(c, a, static (c, a) => TokenizeGuarded(c, a)); }
        catch (RegexMatchTimeoutException e) { throw LimitChecks.RegexBudget(c, e); }
    }

    private static string ConcatArg(ISequence s)
    {
        int n = s.Count;
        if (n == 0) return "";
        if (n > 1) throw Conv.TypeError("fn:concat", "a sequence of more than one item is not allowed as an argument");
        return Atomics.AtomizeItem(s[0]).StringValue;
    }

    internal static int CodepointLength(string s)
    {
        int n = s.Length;
        for (int i = 0; i + 1 < s.Length; i++)
            if (char.IsHighSurrogate(s[i]) && char.IsLowSurrogate(s[i + 1])) { n--; i++; }
        return n;
    }

    private static bool HasSurrogate(string s)
    {
        foreach (char c in s) if (char.IsSurrogate(c)) return true;
        return false;
    }

    private static string NormalizeSpace(string s)
    {
        int a = 0, b = s.Length;
        while (a < b && IsWs(s[a])) a++;
        while (b > a && IsWs(s[b - 1])) b--;
        bool clean = true;
        for (int i = a; i < b; i++)
        {
            char c = s[i];
            if (IsWs(c) && (c != ' ' || (i + 1 < b && IsWs(s[i + 1])))) { clean = false; break; }
        }
        if (clean) return a == 0 && b == s.Length ? s : s.Substring(a, b - a);
        var sb = new StringBuilder(b - a);
        bool pendingSpace = false;
        for (int i = a; i < b; i++)
        {
            if (IsWs(s[i])) { pendingSpace = true; continue; }
            if (pendingSpace) { sb.Append(' '); pendingSpace = false; }
            sb.Append(s[i]);
        }
        return sb.ToString();
    }

    private static bool IsWs(char c) => c == ' ' || c == '\t' || c == '\n' || c == '\r';

    private static ISequence Substring(ISequence[] a)
    {
        string s = Conv.StringOrEmpty(a[0], "fn:substring");
        double start = Conv.DoubleReq(a[1], "fn:substring");
        double len = a.Length > 2 ? Conv.DoubleReq(a[2], "fn:substring") : double.PositiveInfinity;
        double from = CoreFunctions.RoundHalfUp(start);
        double to = a.Length > 2 ? from + CoreFunctions.RoundHalfUp(len) : double.PositiveInfinity;
        if (double.IsNaN(from) || double.IsNaN(to)) return XsString.Empty;
        if (!HasSurrogate(s))
        {
            // 1-based positions p with from <= p < to
            double lo = Math.Max(from, 1), hi = Math.Min(to, s.Length + 1);
            if (hi <= lo) return XsString.Empty;
            return XsString.Of(s.Substring((int)lo - 1, (int)(hi - lo)));
        }
        var sb = new StringBuilder();
        int pos = 0;
        foreach (var r in s.EnumerateRunes())
        {
            pos++;
            if (pos >= from && pos < to) sb.Append(r.ToString());
        }
        return XsString.Of(sb.ToString());
    }

    private static string Translate(string s, string map, string trans)
    {
        var sb = new StringBuilder(s.Length);
        if (map.Length > 16 && s.Length > 16)
        {
            // Large map and input: one pass over the map builds the lookup (first occurrence wins), then O(1) per input character.
            var transRunes = new List<Rune>();
            foreach (var t in trans.EnumerateRunes()) transRunes.Add(t);
            var lookup = new Dictionary<int, int>();   // rune value -> index into trans, -1 = delete
            int pos = 0;
            foreach (var m in map.EnumerateRunes())
            {
                lookup.TryAdd(m.Value, pos < transRunes.Count ? pos : -1);
                pos++;
            }
            foreach (var r in s.EnumerateRunes())
            {
                if (!lookup.TryGetValue(r.Value, out int ti)) sb.Append(r.ToString());
                else if (ti >= 0) sb.Append(transRunes[ti].ToString());
            }
            return sb.ToString();
        }
        foreach (var r in s.EnumerateRunes())
        {
            int idx = -1, k = 0;
            foreach (var m in map.EnumerateRunes())
            {
                if (m == r) { idx = k; break; }
                k++;
            }
            if (idx < 0) { sb.Append(r.ToString()); continue; }
            k = 0;
            foreach (var t in trans.EnumerateRunes())
            {
                if (k == idx) { sb.Append(t.ToString()); break; }
                k++;
            }
        }
        return sb.ToString();
    }

    private static ISequence CodepointsToString(ISequence arg)
    {
        var sb = new StringBuilder(arg.Count);
        for (int i = 0; i < arg.Count; i++)
        {
            var v = Atomics.AtomizeItem(arg[i]);
            long cp = v switch
            {
                XsInteger n => n.Value,
                XsUntypedAtomic => ((XsInteger)Atomics.Cast(v, XsType.Integer)).Value,
                _ => throw Conv.TypeError("fn:codepoints-to-string", $"expected xs:integer but found {v.Type}"),
            };
            bool valid = cp == 9 || cp == 10 || cp == 13 || (cp >= 0x20 && cp <= 0xD7FF) || (cp >= 0xE000 && cp <= 0xFFFD) || (cp >= 0x10000 && cp <= 0x10FFFF);
            if (!valid) throw new XPathDynamicException("FOCH0001", $"Codepoint {cp} is not a valid XML character");
            if (cp >= 0x10000) sb.Append(char.ConvertFromUtf32((int)cp)); else sb.Append((char)cp);
        }
        return XsString.Of(sb.ToString());
    }

    private static ISequence StringToCodepoints(string s, long? maxSequence)
    {
        if (s.Length == 0) return Seq.Empty;
        var b = new Seq.Builder();
        if (maxSequence is { } max)
        {
            // SECREV2-4: the result may not be longer than MaxSequenceLength; stops (XSEC0002) at the first item past it, so the work and the memory are bounded by the limit.
            long n = 0;
            foreach (var r in s.EnumerateRunes()) { if (++n > max) LimitChecks.Sequence(n, max); b.Add(XsInteger.Of(r.Value)); }
            return b.ToSequence();
        }
        foreach (var r in s.EnumerateRunes()) b.Add(XsInteger.Of(r.Value));
        return b.ToSequence();
    }

    // ------------------------------------------------------------------ regex functions

    /// <summary>The pattern is always argument 1; the optional flags are at <paramref name="flagsIndex"/>.</summary>
    private static Regex Rx(DynamicContext c, ISequence[] a, string fn, int flagsIndex)
    {
        string pattern = Conv.StringReq(a[1], fn);
        string flags = a.Length > flagsIndex ? Conv.StringReq(a[flagsIndex], fn) : "";
        return RegexTranslator.Get(pattern, flags, LimitChecks.RegexTimeout(c), c.Limits?.Budget);
    }

    /// <summary>concat with a string length limit: the total is checked before the result is built (XSEC0002).</summary>
    private static ISequence ConcatLimited(ISequence[] a, long max)
    {
        var parts = new string[a.Length];
        long total = 0;
        for (int i = 0; i < a.Length; i++) { parts[i] = ConcatArg(a[i]); total += parts[i].Length; }
        LimitChecks.String(total, max);
        return XsString.Of(string.Concat(parts));
    }

    /// <summary>string-join with a string length limit: the length of the result is computed before it is built (XSEC0002).</summary>
    internal static void CheckJoin(IReadOnlyList<string> parts, string sep, long max)
    {
        long total = parts.Count > 1 ? (long)sep.Length * (parts.Count - 1) : 0;
        foreach (var p in parts)
        {
            total += p.Length;
            if (total > max) LimitChecks.String(total, max);
        }
        LimitChecks.String(total, max);
    }

    private static ISequence Replace(DynamicContext c, ISequence[] a)
    {
        string input = Conv.StringOrEmpty(a[0], "fn:replace");
        var rx = Rx(c, a, "fn:replace", 3);
        string repl = Conv.StringReq(a[2], "fn:replace");
        if (rx.IsMatch("")) throw new XPathDynamicException("FORX0003", "The pattern matches a zero-length string");
        ValidateReplacement(repl);
        if (LimitChecks.MaxString(c) is { } max) return XsString.Of(RegexFunctionsModule.ReplaceLimited(rx, input, repl, false, max));
        int groups = rx.GetGroupNumbers().Length - 1;
        return XsString.Of(rx.Replace(input, m => Expand(m, repl, groups)));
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
            char c = r[i];
            if (c == '\\') { sb.Append(r[++i]); }
            else if (c == '$')
            {
                int num = r[++i] - '0';
                while (i + 1 < r.Length && r[i + 1] >= '0' && r[i + 1] <= '9' && num * 10 + (r[i + 1] - '0') <= groupCount)
                    num = num * 10 + (r[++i] - '0');
                if (num <= groupCount) sb.Append(m.Groups[num].Value);
            }
            else sb.Append(c);
        }
        return sb.ToString();
    }

    private static ISequence Tokenize(DynamicContext c, ISequence[] a)
    {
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
}
