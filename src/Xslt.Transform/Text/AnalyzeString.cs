using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xslt.Transform.Compilation;
using Xslt.Transform.Output;
using Xslt.Transform.Runtime;
using Xslt.XPath.Functions;
using Xslt.XPath.Xdm;
using Xslt.XPath;

namespace Xslt.Transform.Text;

/// <summary>
/// The current captured substrings (what <c>regex-group()</c> returns): set while the content of
/// <c>xsl:matching-substring</c> runs, empty everywhere else. Bound as a reserved variable like the current item, so the XPath
/// function can reach it through the dynamic context.
/// </summary>
internal sealed class RegexGroupHolder : ISequence
{
    void ISequence.Seal() { }
    public static readonly QName VariableName = new("urn:xslt-transform:internal", "regex-group");

    public Match? Match;

    /// <summary>The holder of the run on this thread (a transformation runs on one thread); lets pattern matching reset the captured substrings cheaply.</summary>
    [ThreadStatic]
    public static RegexGroupHolder? Active;

    public int Count => 0;
    public IItem this[int index] => throw new ArgumentOutOfRangeException(nameof(index));
    public IEnumerator<IItem> GetEnumerator() { yield break; }
    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
}

/// <summary><c>xsl:analyze-string</c> (XSLT 2.0 section 15.2).</summary>
internal sealed class AnalyzeStringInstruction(
    XPathExpression select, Avt regex, Avt? flags, SequenceConstructor? matching, SequenceConstructor? nonMatching) : Instruction
{
    public static Instruction Compile(CompileContext cc, XElement el, Scope scope)
    {
        var select = cc.XPath(CompileContext.RequiredAttr(el, "select"), scope, el);
        var regex = cc.OptionalAvt(el, "regex", scope) ?? throw new XsltStaticException("XTSE0010", "xsl:analyze-string requires the attribute 'regex'");
        var flags = cc.OptionalAvt(el, "flags", scope);

        SequenceConstructor? matching = null, nonMatching = null;
        bool fallbackSeen = false;
        foreach (var child in el.Nodes())
        {
            if (child is not XElement ce || ce.Name.Namespace != XsltNs.Xsl)
                throw new XsltStaticException("XTSE0010", "xsl:analyze-string may only contain xsl:matching-substring, xsl:non-matching-substring and xsl:fallback");
            switch (ce.Name.LocalName)
            {
                case "matching-substring":
                    if (matching != null || nonMatching != null || fallbackSeen)
                        throw new XsltStaticException("XTSE0010", "xsl:matching-substring must come first and only once in xsl:analyze-string");
                    matching = cc.Body(ce, scope.Enter(ce));
                    break;
                case "non-matching-substring":
                    if (nonMatching != null || fallbackSeen)
                        throw new XsltStaticException("XTSE0010", "xsl:non-matching-substring must come once, before xsl:fallback");
                    nonMatching = cc.Body(ce, scope.Enter(ce));
                    break;
                case "fallback":
                    fallbackSeen = true; // only used by processors that do not know the instruction
                    break;
                default:
                    throw new XsltStaticException("XTSE0010", $"xsl:{ce.Name.LocalName} is not allowed in xsl:analyze-string");
            }
        }
        if (matching == null && nonMatching == null)
            throw new XsltStaticException("XTSE1130", "xsl:analyze-string needs xsl:matching-substring or xsl:non-matching-substring");
        return new AnalyzeStringInstruction(select, regex, flags, matching, nonMatching);
    }

    public override void Execute(ExecContext ctx, IResultSink output)
    {
        var sel = select.Evaluate(ctx.Dc);
        bool v30 = ctx.Run.Model.ProcessorVersion == XsltProcessorVersion.Xslt30;   // S4a: XSLT 3.0 accepts an empty input and a regex that matches the empty string
        if (v30 && sel.Count == 0) return;
        if (sel.Count != 1) throw new XsltDynamicException("XPTY0004", "The select expression of xsl:analyze-string must be a single xs:string");
        var atom = Atomics.AtomizeItem(sel[0]);
        if (atom is not (XsString or XsUntypedAtomic or XsAnyUri))
            throw new XsltDynamicException("XPTY0004", "The select expression of xsl:analyze-string must be a single xs:string");
        string input = atom.StringValue;
        if (v30 && input.Length == 0) return;   // F&O analyze-string: the empty input has no matches

        string pattern = regex.Evaluate(ctx);
        string flagText = flags?.Evaluate(ctx) ?? "";
        // RT-05: under a budget that a token or deadline can stop (and a policy without RegexMatchTimeout) the match runs in slices, see LimitChecks.RegexTimeout; a slice that times out runs the split again.
        var parts = new List<(string Text, Match? Match)>();
        try
        {
            for (;;)
            {
                Regex rx;
                var timeout = global::Xslt.XPath.Security.LimitChecks.RegexTimeout(ctx.Dc);   // null unless the policy sets RegexMatchTimeout or a token or deadline slices the match
                try { rx = ctx.Run.Model.ProcessorVersion == XsltProcessorVersion.Xslt30 ? RegexTranslator.Get(pattern, flagText, XPathLanguageVersion.XPath31, false, timeout, ctx.Dc.Limits?.Budget) : RegexTranslator.Get(pattern, flagText, timeout, ctx.Dc.Limits?.Budget); }   // S4a: 3.0 regex syntax in 3.0 mode
                catch (XPathDynamicException e) when (e.ErrorCode == "FORX0001") { throw new XsltDynamicException("XTDE1145", e.Message); }
                catch (XPathDynamicException e) when (e.ErrorCode == "FORX0002") { throw new XsltDynamicException("XTDE1140", e.Message); }
                // Split the input into the sequence of matching and non-matching substrings.
                try
                {
                    if (!v30 && rx.IsMatch("")) throw new XsltDynamicException("XTDE1150", $"The regular expression '{pattern}' matches a zero-length string");
                    int last = 0;
                    for (var m = rx.Match(input); m.Success; m = m.NextMatch())
                    {
                        if (m.Index > last) parts.Add((input.Substring(last, m.Index - last), null));
                        parts.Add((m.Value, m));
                        last = m.Index + m.Length;
                    }
                    if (last < input.Length) parts.Add((input.Substring(last), null));
                    break;
                }
                catch (RegexMatchTimeoutException e) when (global::Xslt.XPath.Security.LimitChecks.RegexRetry(ctx.Dc, e)) { parts.Clear(); }
            }
        }
        catch (RegexMatchTimeoutException e) { throw global::Xslt.XPath.Security.LimitChecks.RegexBudget(ctx.Dc, e); }
        finally { ctx.Dc.Limits?.Budget?.RegexLevel = 0; }
        if (parts.Count == 0) return;

        var dc = ctx.Dc;
        var holder = ctx.Run.Current;
        var groups = ctx.Run.RegexGroups;
        var savedItem = dc.ContextItem; int savedPos = dc.Position, savedSize = dc.Size;
        var savedCurrent = holder.Value;
        var savedMatch = groups.Match;
        try
        {
            for (int i = 0; i < parts.Count; i++)
            {
                var (text, match) = parts[i];
                var body = match != null ? matching : nonMatching;
                if (body == null) continue;
                var item = XsString.Of(text);
                dc.ContextItem = item; dc.Position = i + 1; dc.Size = parts.Count;
                holder.Value = item;
                groups.Match = match;
                body.Execute(ctx, output);
            }
        }
        finally
        {
            dc.ContextItem = savedItem; dc.Position = savedPos; dc.Size = savedSize;
            holder.Value = savedCurrent;
            groups.Match = savedMatch;
        }
    }
}
