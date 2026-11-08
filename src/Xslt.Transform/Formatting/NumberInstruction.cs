using System.Globalization;
using System.Numerics;
using System.Xml.Linq;
using Xslt.Transform.Compilation;
using Xslt.Transform.Output;
using Xslt.Transform.Patterns;
using Xslt.Transform.Runtime;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.Transform.Formatting;

/// <summary><c>xsl:number</c> (XSLT 2.0 section 12): computes a place marker (from <c>value</c> or from the position of a node) and formats it.</summary>
internal sealed class NumberInstruction : Instruction
{
    private enum Level { Single, Multiple, Any }

    private readonly XPathExpression? _value;
    private readonly XPathExpression? _select;
    private readonly Level _level;
    private readonly Pattern[]? _count;
    private readonly Pattern[]? _from;
    private readonly Avt? _format, _lang, _letterValue, _ordinal, _groupingSeparator, _groupingSize;

    private NumberInstruction(XElement el, CompileContext cc, Scope scope)
    {
        _value = cc.OptionalXPath(el, "value", scope);
        _select = cc.OptionalXPath(el, "select", scope);
        string level = (CompileContext.Attr(el, "level") ?? "single").Trim();
        _level = level switch
        {
            "single" => Level.Single,
            "multiple" => Level.Multiple,
            "any" => Level.Any,
            _ => throw new XsltStaticException("XTSE0020", $"Invalid level '{level}' on xsl:number"),
        };
        foreach (string attribute in new[] { "count", "from" })
        {
            if (CompileContext.Attr(el, attribute) is not { } text) continue;
            if (System.Text.RegularExpressions.Regex.IsMatch(text, @"(?<![\w.-])current-group\s*\("))
                throw new XsltStaticException("XTSE1060", "current-group() must not be used in a pattern");
            if (System.Text.RegularExpressions.Regex.IsMatch(text, @"(?<![\w.-])current-grouping-key\s*\("))
                throw new XsltStaticException("XTSE1070", "current-grouping-key() must not be used in a pattern");
        }
        if (CompileContext.Attr(el, "count") is { } count) _count = Pattern.Compile(cc, count, scope, el);
        if (CompileContext.Attr(el, "from") is { } from) _from = Pattern.Compile(cc, from, scope, el);
        if (_value != null && (_select != null || el.Attribute("level") != null || _count != null || _from != null))
            throw new XsltStaticException("XTSE0975", "xsl:number has a value attribute together with select, level, count or from");
        _backwardsCompatible = IsBackwardsCompatible(el);
        _format = cc.OptionalAvt(el, "format", scope);
        _lang = cc.OptionalAvt(el, "lang", scope);
        _letterValue = cc.OptionalAvt(el, "letter-value", scope);
        _ordinal = cc.OptionalAvt(el, "ordinal", scope);
        _groupingSeparator = cc.OptionalAvt(el, "grouping-separator", scope);
        _groupingSize = cc.OptionalAvt(el, "grouping-size", scope);
        // XSLT 3.0 (S5b): start-at, a list of integers added to the place markers (the schema accepts the attribute only in 3.0 mode).
        _startAt = cc.Options.ProcessorVersion == XsltProcessorVersion.Xslt30 ? cc.OptionalAvt(el, "start-at", scope) : null;   // a 3.0 stylesheet in 2.0 mode (forwards-compatible) ignores it
        if (_startAt is { IsConstant: true } constant && ParseStartAt(constant.Constant) == null)
            throw new XsltStaticException("XTSE0020", $"Invalid start-at '{constant.Constant}' on xsl:number");
    }

    private readonly Avt? _startAt;

    /// <summary>The integers of a start-at value (whitespace separated, signed); null when the value is not such a list.</summary>
    private static BigInteger[]? ParseStartAt(string text)
    {
        var tokens = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0) return null;
        var values = new BigInteger[tokens.Length];
        for (int i = 0; i < tokens.Length; i++)
            if (!BigInteger.TryParse(tokens[i], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out values[i])) return null;
        return values;
    }

    /// <summary>
    /// start-at: place marker i becomes <c>n + start-at[i] - 1</c>; when there are more place markers than integers the last integer is used for the rest.
    /// </summary>
    private List<BigInteger?> ApplyStartAt(ExecContext ctx, List<BigInteger?> numbers)
    {
        if (_startAt == null) return numbers;
        string text = _startAt.Evaluate(ctx);
        var starts = ParseStartAt(text) ?? throw new XsltDynamicException("XTDE0030", $"Invalid start-at '{text}' on xsl:number");
        var shifted = new List<BigInteger?>(numbers.Count);
        for (int i = 0; i < numbers.Count; i++)
            shifted.Add(numbers[i] is { } n ? n + starts[Math.Min(i, starts.Length - 1)] - 1 : null);
        return shifted;
    }

    public static Instruction Compile(CompileContext cc, XElement el, Scope scope) => new NumberInstruction(el, cc, scope);

    private readonly bool _backwardsCompatible;

    /// <summary>
    /// Backwards compatible behavior is on when the effective version of the instruction is below 2.0: the nearest
    /// <c>version</c> attribute of an XSLT element or <c>xsl:version</c> attribute of another element, on the element or an ancestor.
    /// </summary>
    private static bool IsBackwardsCompatible(XElement el)
    {
        foreach (var e in el.AncestorsAndSelf())
        {
            var attr = e.Name.Namespace == XsltNs.Xsl ? e.Attribute("version") : e.Attribute(XsltNs.Xsl + "version");
            if (attr == null) continue;
            return double.TryParse(attr.Value.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && v < 2.0;
        }
        return false;
    }

    public override void Execute(ExecContext ctx, IResultSink output)
    {
        // The attribute value templates are evaluated (and validated) before the place marker is computed.
        string formatText = _format?.Evaluate(ctx) ?? "1";
        var options = Options(ctx);
        var numbers = ApplyStartAt(ctx, _value != null ? FromValue(ctx) : FromPosition(ctx));
        output.Text(ctx.Run.Model.ProcessorVersion == XsltProcessorVersion.Xslt30
            ? FormattingAdapter.FormatNumbers(formatText, numbers, options)   // S4a: the shared numberer of Xslt.XPath
            : NumberFormat.Parse(formatText).Format(numbers, options));
    }

    private NumberingOptions Options(ExecContext ctx)
    {
        string? langText = _lang?.Evaluate(ctx).Trim();
        if (!string.IsNullOrEmpty(langText))
        {
            // A value valid for xml:lang: a language code and optional subtags (RFC 3066 shape).
            if (!System.Text.RegularExpressions.Regex.IsMatch(langText, "^[A-Za-z]{1,8}(-[A-Za-z0-9]{1,8})*$"))
                throw new XsltDynamicException("XTDE0030", $"Invalid lang '{langText}'");
        }
        string lang = NumberWords.PrimaryLanguage(langText);
        string? letterValue = _letterValue?.Evaluate(ctx).Trim();
        if (letterValue != null && letterValue is not ("alphabetic" or "traditional"))
            throw new XsltDynamicException("XTDE0030", $"Invalid letter-value '{letterValue}'");
        string? ordinal = _ordinal?.Evaluate(ctx);
        string? sep = _groupingSeparator?.Evaluate(ctx);
        int size = 0;
        if (_groupingSize != null)
        {
            string sz = _groupingSize.Evaluate(ctx).Trim();
            if (!int.TryParse(sz, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out size) || size < 0)
                throw new XsltDynamicException("XTDE0030", $"Invalid grouping-size '{sz}'");
        }
        return new NumberingOptions(lang, letterValue, ordinal, sep, size);
    }

    // ---------------------------------------------------------------- value attribute

    private List<BigInteger?> FromValue(ExecContext ctx)
    {
        var result = new List<BigInteger?>();
        var items = _value!.Evaluate(ctx.Dc);
        if (_backwardsCompatible)
        {
            // Only the first item counts; an empty sequence is NaN; a value that is not an integer is formatted as "NaN".
            if (items.Count == 0) { result.Add(null); return result; }
            var first = Atomics.AtomizeItem(items[0]);
            result.Add(first switch
            {
                XsInteger i => i.Value,
                XsBigInteger b => b.Value,
                _ => RoundToInteger(ToDouble(first)) is { } r && r.Sign >= 0 ? r : null,
            });
            return result;
        }
        foreach (var item in items)
        {
            var v = Atomics.AtomizeItem(item);
            BigInteger? n = v switch
            {
                XsInteger i => i.Value,
                XsBigInteger b => b.Value,
                _ => RoundToInteger(ToDouble(v)),
            };
            if (n is not { } value || value.Sign < 0)
                throw new XsltDynamicException("XTDE0980", $"The value '{v.StringValue}' of xsl:number cannot be converted to a non-negative integer");
            result.Add(value);
        }
        return result;
    }

    /// <summary>xs:integer(round($d)) as an exact integer; null for NaN and infinity.</summary>
    private static BigInteger? RoundToInteger(double d)
    {
        double r = Math.Floor(d + 0.5);
        return double.IsNaN(r) || double.IsInfinity(r) ? null : new BigInteger(r);
    }

    private static double ToDouble(IAtomicValue v) => v switch
    {
        XsInteger i => i.Value,
        XsDecimal d => d.ToDouble(),
        XsDouble d => d.Value,
        XsFloat f => f.Value,
        XsBoolean b => b.Value ? 1 : 0,
        _ => double.TryParse(v.StringValue.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var x) ? x : double.NaN,
    };

    // ---------------------------------------------------------------- node position

    private List<BigInteger?> FromPosition(ExecContext ctx)
    {
        INode selected;
        if (_select != null)
        {
            var seq = _select.Evaluate(ctx.Dc);
            if (seq.Count != 1 || seq[0] is not INode n)
                throw new XsltDynamicException("XTTE1000", "The select expression of xsl:number must return a single node");
            selected = n;
        }
        else
        {
            if (ctx.ContextItem is not INode n)
                throw new XsltDynamicException("XTTE0990", "xsl:number without value or select requires a node as the context item");
            selected = n;
        }

        var dc = ctx.Dc;
        var holder = ctx.Run.Current;
        // In a pattern, current() is the node being matched.
        bool Matches(Pattern[] patterns, INode n)
        {
            var saved = holder.Value;
            holder.Value = n;
            try { return patterns.Any(p => p.Matches(n, dc)); }
            finally { holder.Value = saved; }
        }
        bool MatchesCount(INode n) => _count != null
            ? Matches(_count, n)
            : n.Kind == selected.Kind && (!selected.HasName || n.Name == selected.Name) && (selected.Kind != NodeKind.Namespace);
        bool MatchesFrom(INode n) => n.Parent == null || (_from != null && Matches(_from, n));

        var result = new List<BigInteger?>();
        switch (_level)
        {
            case Level.Single:
            {
                INode? a = null;
                for (var n = selected; n != null; n = n.Parent) if (MatchesCount(n)) { a = n; break; }
                if (a == null) return result;
                INode? f = null;
                for (var n = selected; n != null; n = n.Parent) if (MatchesFrom(n)) { f = n; break; }
                bool within = false;
                for (var n = a; n != null; n = n.Parent) if (f != null && n.IsSameNode(f)) { within = true; break; }
                if (within) result.Add(1 + PrecedingSiblingCount(a, MatchesCount));
                break;
            }
            case Level.Multiple:
            {
                var chain = new List<INode>();
                for (var n = selected; n != null; n = n.Parent)
                {
                    if (MatchesCount(n)) chain.Add(n);
                    if (MatchesFrom(n)) break;
                }
                chain.Reverse();
                foreach (var n in chain) result.Add(1 + PrecedingSiblingCount(n, MatchesCount));
                break;
            }
            default:
            {
                if (selected is XdmNode xs && _count != null && _count.All(p => p.IsStructural) && (_from == null || _from.All(p => p.IsStructural)))
                {
                    long cached = AnyCountCached(xs, dc);
                    if (cached > 0) result.Add(cached);
                    break;
                }
                long count = 0;
                INode? cur = selected;
                if (selected.Kind == NodeKind.Attribute)
                {
                    // Attributes are not part of the preceding axis: count the attribute itself, continue from its element.
                    if (MatchesCount(selected)) count++;
                    if (!MatchesFrom(selected)) cur = selected.Parent;
                    else cur = null;
                }
                for (; cur != null; cur = PreviousInDocumentOrder(cur))
                {
                    if (MatchesCount(cur)) count++;
                    if (MatchesFrom(cur)) break;
                }
                if (count > 0) result.Add(count);
                break;
            }
        }
        return result;
    }

    /// <summary>
    /// Running counts for level="any" with structural (predicate-free) count and from patterns: <c>Counts[i]</c> is the result of walking
    /// back from node i (in document order, attributes skipped) to the nearest from-match, counting count-matches. Extended lazily,
    /// so n calls over one document cost O(n) pattern matches instead of O(n^2) with a super-linear walk each.
    /// </summary>
    private sealed class AnyCache
    {
        public int[] Counts = [];
        public int Done = -1;
        public int LastNonAttr = -1;
    }

    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<XdmDocument, AnyCache> _anyCaches = new();

    private bool StructuralMatches(Pattern[] patterns, INode n, DynamicContext dc)
    {
        foreach (var p in patterns) if (p.Matches(n, dc)) return true;
        return false;
    }

    private long AnyCountCached(XdmNode selected, DynamicContext dc)
    {
        var doc = selected.Document;
        var cache = _anyCaches.GetValue(doc, _ => new AnyCache());
        bool FromMatch(INode n) => n.Parent == null || (_from != null && StructuralMatches(_from, n, dc));
        lock (cache)
        {
            int target = selected.Index;
            long attrOwn = 0;
            if (selected.Kind == NodeKind.Attribute)
            {
                if (StructuralMatches(_count!, selected, dc)) attrOwn = 1;
                if (FromMatch(selected)) return attrOwn;
                target = ((XdmNode)selected.Parent!).Index;
            }
            if (cache.Counts.Length < doc.NodeCount) Array.Resize(ref cache.Counts, doc.NodeCount);
            for (int j = cache.Done + 1; j <= target; j++)
            {
                var node = doc.GetNode(j);
                if (node.Kind == NodeKind.Attribute) continue;
                int c = StructuralMatches(_count!, node, dc) ? 1 : 0;
                if (cache.LastNonAttr >= 0 && !FromMatch(node)) c += cache.Counts[cache.LastNonAttr];
                cache.Counts[j] = c;
                cache.LastNonAttr = j;
                cache.Done = j;
            }
            return attrOwn + cache.Counts[target];
        }
    }

    private static long PrecedingSiblingCount(INode node, Func<INode, bool> matchesCount)
    {
        if (node.Kind == NodeKind.Attribute || node.Parent == null) return 0;
        long count = 0;
        foreach (var sibling in node.Parent.Children)
        {
            if (sibling.IsSameNode(node)) break;
            if (matchesCount(sibling)) count++;
        }
        return count;
    }

    /// <summary>The node that precedes <paramref name="node"/> in document order (attributes excluded): the deepest last descendant of the previous sibling, else the parent.</summary>
    private static INode? PreviousInDocumentOrder(INode node)
    {
        if (node is XdmNode xn && xn.Kind != NodeKind.Attribute)
        {
            // FINDING SECTEST1-F2: the sibling scan below made level="any" without count cubic (4000 siblings: 204 s). Tree nodes are stored in document order, so the previous node is the previous index, skipping attributes.
            var doc = xn.Document;
            for (int j = xn.Index - 1; j >= 0; j--)
            {
                var candidate = doc.GetNode(j);
                if (candidate.Kind != NodeKind.Attribute) return candidate;
            }
            return null;
        }
        var parent = node.Parent;
        if (parent == null) return null;
        INode? previous = null;
        foreach (var sibling in parent.Children)
        {
            if (sibling.IsSameNode(node)) break;
            previous = sibling;
        }
        if (previous == null) return parent;
        while (true)
        {
            INode? last = null;
            foreach (var child in previous.Children) last = child;
            if (last == null) return previous;
            previous = last;
        }
    }
}
