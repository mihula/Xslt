using System.Xml.Linq;
using Xslt.Transform.Compilation;
using Xslt.Transform.Output;
using Xslt.Transform.Runtime;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Maps;

/// <summary>
/// <c>xsl:map</c> (XSLT 3.0 section 22.1.2): the maps produced by the sequence constructor are merged into one map. A duplicate key is
/// XTDE3365 unless <c>on-duplicates</c> supplies a function combining the two values; an item that is not a map is XTTE3375.
/// </summary>
internal sealed class MapInstruction(XPathExpression? onDuplicates, SequenceConstructor body) : Instruction
{
    public static Instruction Compile(CompileContext cc, XElement el, Scope scope) =>
        new MapInstruction(cc.OptionalXPath(el, "on-duplicates", scope), cc.Body(el.Nodes().Where(n => !(n is XElement e && e.Name == XsltNs.Xsl + "fallback")), scope));

    public override void Execute(ExecContext ctx, IResultSink output) => output.Item(Evaluate(ctx));

    private XdmMap Evaluate(ExecContext ctx)
    {
        var items = body.Evaluate(ctx);
        XdmFunctionItem? combine = null;
        if (onDuplicates != null)
        {
            var f = onDuplicates.Evaluate(ctx.Dc);
            if (f.Count != 1 || f[0] is not XdmFunctionItem fi || fi.Arity != 2)
                throw new XsltDynamicException("XTTE0505", "The on-duplicates attribute of xsl:map must evaluate to a function item of arity 2");
            combine = fi;
        }
        var b = new XdmMap.Builder();
        foreach (var item in items)
        {
            if (item is not XdmMap m) throw new XsltDynamicException("XTTE3375", "The sequence constructor of xsl:map must produce maps only");
            foreach (var e in m.Entries)
            {
                if (b.TryAdd(e.Key, e.Value)) continue;
                if (combine == null) throw new XsltDynamicException("XTDE3365", $"Duplicate key '{e.Key.StringValue}' in xsl:map");
                // the builder has no lookup; rebuild via a throwaway map of the entries added so far
                var existing = b.ToMap().Get(e.Key);
                b.Set(e.Key, combine.Call([existing, e.Value], ctx.Dc));
            }
        }
        return b.ToMap();
    }
}

/// <summary><c>xsl:map-entry</c>: a map with one entry, the key an expression (a single atomic value) and the value the select expression or the content.</summary>
internal sealed class MapEntryInstruction(XPathExpression key, XPathExpression? select, SequenceConstructor? body) : Instruction
{
    public static Instruction Compile(CompileContext cc, XElement el, Scope scope)
    {
        var key = cc.XPath(CompileContext.RequiredAttr(el, "key"), scope, el);
        var select = cc.OptionalXPath(el, "select", scope);
        return new MapEntryInstruction(key, select, select == null ? cc.Body(el.Nodes().Where(n => !(n is XElement e && e.Name == XsltNs.Xsl + "fallback")), scope) : null);
    }

    public override void Execute(ExecContext ctx, IResultSink output)
    {
        var k = Atomics.AtomizeToSequence(key.Evaluate(ctx.Dc));
        if (k.Count != 1 || k[0] is not IAtomicValue ka)
            throw new XsltDynamicException("XPTY0004", $"The key of xsl:map-entry must be a single atomic value, not a sequence of {k.Count} items");
        var value = select != null ? select.Evaluate(ctx.Dc) : body!.Evaluate(ctx);
        output.Item(XdmMap.Empty.Put(ka, value));
    }
}
