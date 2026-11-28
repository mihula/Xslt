using System.Text.RegularExpressions;
using Xslt.XPath.Security;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Functions.Misc31;

/// <summary>fn:analyze-string (F&amp;O 3.0): the input split into fn:match / fn:non-match children, with fn:group elements for captures.</summary>
internal static class AnalyzeString
{
    private const string Fn = "fn:analyze-string";
    private static readonly QName ResultName = new(FunctionLibrary.FnNamespace, "analyze-string-result");
    private static readonly QName MatchName = new(FunctionLibrary.FnNamespace, "match");
    private static readonly QName NonMatchName = new(FunctionLibrary.FnNamespace, "non-match");
    private static readonly QName GroupName = new(FunctionLibrary.FnNamespace, "group");
    private static readonly QName NrName = new("", "nr");

    /// <summary>SC11c: in a schema-aware context that declares <c>fn:analyze-string-result</c> (the schema of F&amp;O) the result is validated, so that its nodes carry the schema's types (<c>schema-element(fn:match)</c>); otherwise it is returned untyped.</summary>
    internal static ISequence Typed(DynamicContext c, ISequence result)
    {
        if (c.Schema is Xslt.XPath.Schema.ISchemaNodeValidator v && result is INode n && c.Schema.TryGetElement(ResultName, out _))
            return (ISequence)v.Validate(n, "strict", null);
        return result;
    }

    public static ISequence Run(DynamicContext c, ISequence[] a)
    {
        try { return RunCore(c, a); }
        catch (RegexMatchTimeoutException e) when (LimitChecks.RegexRetry(c, e)) { return LimitChecks.Retried(c, a, static (c, a) => Run(c, a)); }   // RT-05: slice of a cancellable budget
        catch (RegexMatchTimeoutException e) { throw LimitChecks.RegexBudget(c, e); }
    }

    private static ISequence RunCore(DynamicContext c, ISequence[] a)
    {
        string input = Conv.StringOrEmpty(a[0], Fn);
        string pattern = Conv.StringReq(a[1], Fn);
        string flags = a.Length > 2 ? Conv.StringReq(a[2], Fn) : "";
        var rx = RegexTranslator.Get(pattern, flags, LimitChecks.RegexTimeout(c), c.Limits?.Budget);
        if (rx.IsMatch("")) throw new XPathDynamicException("FORX0003", "The pattern matches a zero-length string");

        var b = new XdmTreeBuilder(null, new XdmTreeBuilderOptions { StandaloneRoot = true, MaxNodes = LimitChecks.MaxNodes(c) });
        b.StartElement(ResultName);
        b.Namespace("", FunctionLibrary.FnNamespace);
        int last = 0;
        for (var m = rx.Match(input); m.Success; m = m.NextMatch())
        {
            if (m.Index > last) NonMatch(b, input[last..m.Index]);
            b.StartElement(MatchName);
            EmitMatch(b, input, m, rx);
            b.EndElement();
            last = m.Index + m.Length;
        }
        if (last < input.Length) NonMatch(b, input[last..]);
        b.EndElement();
        return Typed(c, b.Complete().Root);
    }

    private static void NonMatch(XdmTreeBuilder b, string text)
    {
        b.StartElement(NonMatchName);
        b.Text(text);
        b.EndElement();
    }

    private static void EmitMatch(XdmTreeBuilder b, string input, Match m, Regex rx)
    {
        var groups = new List<(int Nr, int Start, int End)>();
        foreach (int nr in rx.GetGroupNumbers())
        {
            if (nr == 0) continue;
            var g = m.Groups[nr];
            if (g.Success) groups.Add((nr, g.Index, g.Index + g.Length));
        }
        groups.Sort(static (x, y) => x.Nr.CompareTo(y.Nr));
        int i = 0;
        Emit(b, input, groups, ref i, m.Index, m.Index + m.Length);
    }

    private static void Emit(XdmTreeBuilder b, string input, List<(int Nr, int Start, int End)> groups, ref int i, int from, int to)
    {
        int cursor = from;
        while (i < groups.Count)
        {
            var g = groups[i];
            if (g.Start < cursor) { i++; continue; }   // overlaps an earlier sibling (an earlier iteration of a repeated group)
            if (g.End > to) break;
            if (g.Start > cursor) b.Text(input[cursor..g.Start]);
            b.StartElement(GroupName);
            b.Attribute(NrName, g.Nr.ToString(System.Globalization.CultureInfo.InvariantCulture));
            i++;
            Emit(b, input, groups, ref i, g.Start, g.End);
            b.EndElement();
            cursor = g.End;
        }
        if (cursor < to) b.Text(input[cursor..to]);
    }
}
