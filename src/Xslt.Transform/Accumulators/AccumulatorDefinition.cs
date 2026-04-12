using System.Runtime.CompilerServices;
using System.Xml.Linq;
using Xslt.Transform.Compilation;
using Xslt.Transform.Modes;
using Xslt.Transform.Patterns;
using Xslt.Transform.Runtime;
using Xslt.Transform.Variables;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Accumulators;

/// <summary>One <c>xsl:accumulator-rule</c>: the patterns it matches, the phase it applies in and how the new value is computed (<c>$value</c> is the old one).</summary>
internal sealed class AccumulatorRule(Pattern[] match, bool endPhase, XPathExpression? select, SequenceConstructor? body)
{
    public Pattern[] Match { get; } = match;
    public bool EndPhase { get; } = endPhase;
    public XPathExpression? Select { get; } = select;
    public SequenceConstructor? Body { get; } = body;
}

/// <summary>One <c>xsl:accumulator</c> declaration (XSLT 3.0 section 18); the winning declaration of a name is the one of highest import precedence.</summary>
internal sealed class AccumulatorDefinition(QName name, int precedence, XPathExpression initial, SeqType? type, bool streamable, AccumulatorRule[] rules)
{
    public static readonly QName ValueName = new("", "value");

    public QName Name { get; } = name;
    public int Precedence { get; } = precedence;
    public XPathExpression Initial { get; } = initial;
    public SeqType? Type { get; } = type;
    public bool Streamable { get; } = streamable;
    /// <summary>The rules in declaration order; of several matching rules the last one applies.</summary>
    public AccumulatorRule[] Rules { get; } = rules;

    private static readonly ConditionalWeakTable<CompileContext, List<AccumulatorDefinition>> Pending = new();

    /// <summary>The <c>xsl:accumulator</c> declaration handler.</summary>
    public static void Compile(CompileContext cc, Declaration d, Scope scope)
    {
        var el = d.Element;
        var name = scope.ResolveQName(CompileContext.RequiredAttr(el, "name"), false, el);
        var type = el.Attribute("as") is { } asAttr ? SeqType.Compile(cc, asAttr.Value, scope, false) : null;
        var initial = cc.XPath(CompileContext.RequiredAttr(el, "initial-value"), scope, el);
        bool streamable = CompileContext.YesNo(el, "streamable", false);
        var rules = new List<AccumulatorRule>();
        foreach (var child in el.Elements())
        {
            if (child.Name != XsltNs.Xsl + "accumulator-rule")
                throw new XsltStaticException("XTSE0010", $"xsl:accumulator may contain only xsl:accumulator-rule, not '{child.Name.LocalName}'");
            var rs = scope.Enter(child);
            var match = Pattern.Compile(cc, CompileContext.RequiredAttr(child, "match"), rs, child);
            var withValue = rs.WithVariable(ValueName);
            var select = cc.OptionalXPath(child, "select", withValue);
            bool hasContent = child.Nodes().Any(n => n is XElement || n is XText t && !string.IsNullOrWhiteSpace(t.Value));
            if (select != null && hasContent) throw new XsltStaticException("XTSE0010", "xsl:accumulator-rule has both a select attribute and content");
            var body = select == null && hasContent ? cc.Body(child, withValue) : null;
            string phase = CompileContext.Attr(child, "phase")?.Trim() ?? "start";
            if (phase is not ("start" or "end")) throw new XsltStaticException("XTSE0020", $"The value '{phase}' of the phase attribute is not start or end");
            rules.Add(new AccumulatorRule(match, phase == "end", select, body));
        }
        if (rules.Count == 0) throw new XsltStaticException("XTSE0010", "xsl:accumulator requires at least one xsl:accumulator-rule");
        Pending.GetOrCreateValue(cc).Add(new AccumulatorDefinition(name, d.Precedence, initial, type, streamable, rules.ToArray()));
    }

    /// <summary>Resolves the declarations of the compilation into the accumulators of the model (XTSE3350 for a name declared twice at the same precedence, XTSE3300 for an unknown name in use-accumulators).</summary>
    public static AccumulatorSet Build(CompileContext cc, ModeTable modes)
    {
        var winners = new Dictionary<QName, AccumulatorDefinition>();
        if (Pending.TryGetValue(cc, out var all))
        {
            foreach (var g in all.GroupBy(a => a.Name))
            {
                int best = g.Max(a => a.Precedence);
                var top = g.Where(a => a.Precedence == best).ToList();
                if (top.Count > 1) throw new XsltStaticException("XTSE3350", $"The accumulator '{g.Key}' is declared more than once with the same import precedence");
                winners[g.Key] = top[0];
            }
        }
        foreach (var mode in modes.Names)
            foreach (var n in modes.Get(mode).UseAccumulators)
                if (!winners.ContainsKey(n)) throw new XsltStaticException("XTSE3300", $"use-accumulators names '{n}', which is not an accumulator");
        return winners.Count == 0 ? AccumulatorSet.Empty : new AccumulatorSet(winners);
    }
}

/// <summary>The accumulators of a stylesheet by name.</summary>
internal sealed class AccumulatorSet(Dictionary<QName, AccumulatorDefinition> byName)
{
    public static readonly AccumulatorSet Empty = new([]);

    public bool TryGet(QName name, out AccumulatorDefinition definition) => byName.TryGetValue(name, out definition!);
    public IEnumerable<AccumulatorDefinition> All => byName.Values;
    public bool IsEmpty => byName.Count == 0;
}
