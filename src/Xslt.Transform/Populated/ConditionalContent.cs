using System.Xml.Linq;
using Xslt.Transform.Compilation;
using Xslt.Transform.Output;
using Xslt.Transform.Runtime;
using Xslt.Transform.Serialization;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Populated;

/// <summary>
/// Conditional content construction (XSLT 3.0 section 8.5): <c>xsl:on-empty</c>, <c>xsl:on-non-empty</c> and <c>xsl:where-populated</c>.
/// A sequence constructor that contains an on-empty or on-non-empty instruction is compiled into a single <see cref="ConditionalGroup"/> (by
/// <see cref="Group"/>, called from <see cref="CompileContext.Body(IEnumerable{XNode}, Scope)"/>): the other instructions write to a buffer, and
/// once the constructor is finished the buffer decides which of the conditional instructions run.
/// </summary>
internal static class ConditionalContent
{
    /// <summary>The item is ignored when deciding whether a sequence constructor is empty: a zero-length text node or a document node without children.</summary>
    public static bool IsEmptyForOnEmpty(IItem item) =>
        item is INode n && (n.Kind == NodeKind.Text ? n.StringValue.Length == 0 : n.Kind == NodeKind.Document && !n.Children.Any());

    /// <summary>
    /// The item is discarded by <c>xsl:where-populated</c>: a zero-length string, text node, comment, processing instruction, attribute or
    /// other atomic value of zero length, and a document or element node without children (attributes do not make an element populated).
    /// </summary>
    public static bool IsEmptyForWherePopulated(IItem item)
    {
        if (item is INode n)
            return n.Kind is NodeKind.Document or NodeKind.Element ? !n.Children.Any() : n.StringValue.Length == 0;
        if (item is IAtomicValue) return item.StringValue.Length == 0;
        if (item is XdmMap map) return map.Size == 0;
        if (item is XdmArray array)   // XSLT 3.0: an array is empty when every member is an empty sequence or consists of empty items only
            return array.Members.All(m => m.All(IsEmptyForWherePopulated));
        return false;
    }

    /// <summary>Wraps the instructions of one sequence constructor when it holds xsl:on-empty / xsl:on-non-empty; returns the list unchanged otherwise.</summary>
    public static List<Instruction> Group(List<Instruction> items)
    {
        if (!items.Any(i => i is ConditionalMarker)) return items;
        return [new ConditionalGroup(items.ToArray())];
    }

    public static Instruction CompileOnEmpty(CompileContext cc, XElement el, Scope scope) => ConditionalMarker.Compile(cc, el, scope, onEmpty: true);

    public static Instruction CompileOnNonEmpty(CompileContext cc, XElement el, Scope scope) => ConditionalMarker.Compile(cc, el, scope, onEmpty: false);
}

/// <summary>Holds what an instruction of a conditional group wrote, in the kind of sink the real output is.</summary>
internal sealed class OutputBuffer
{
    private readonly SequenceSink? _sequence;
    private readonly BufferingSink? _events;

    private OutputBuffer(IResultSink real)
    {
        // Instructions behave differently when they write to a sequence (document nodes are kept, base URIs are set): buffer in kind.
        if (real is SequenceSink s) _sequence = new SequenceSink(s.BaseUri) { Annotated = s.Annotated };
        else _events = new BufferingSink { FinalOutputState = NodeCopier.Unwrap(real) is IFinalResultSink or BufferingSink { FinalOutputState: true } };
    }

    public static OutputBuffer For(IResultSink real) => new(real);

    public IResultSink Sink => _sequence ?? (IResultSink)_events!;

    /// <summary>
    /// The number of events (items) a buffer holds back so that xsl:try can still undo them when <c>rollback-output="no"</c> is given: this
    /// processor can recover from an error after a small amount of output but not after a large one (the specification lets a processor fail with XTDE3530 whenever it cannot recover).
    /// </summary>
    public const int RollbackLimit = 1000;

    /// <summary>True when more output was written to the buffer than <see cref="RollbackLimit"/> allows to recover from.</summary>
    public bool ExceedsRollbackLimit => (_events != null ? _events.Count : _sequence!.Result().Count) > RollbackLimit;

    public bool HasSignificantContent
    {
        get
        {
            if (_events != null) return _events.HasSignificantContent;
            var r = _sequence!.Result();
            for (int i = 0; i < r.Count; i++) if (!ConditionalContent.IsEmptyForOnEmpty(r[i])) return true;
            return false;
        }
    }

    public void Flush(IResultSink target)
    {
        if (_events != null) { _events.Replay(target); return; }
        foreach (var item in _sequence!.Result()) target.Item(item);
    }
}

/// <summary><c>xsl:on-empty</c> / <c>xsl:on-non-empty</c>; only ever run by the <see cref="ConditionalGroup"/> that encloses it.</summary>
internal sealed class ConditionalMarker(bool onEmpty, XPathExpression? select, SequenceConstructor? body) : Instruction
{
    public bool OnEmpty { get; } = onEmpty;

    public static Instruction Compile(CompileContext cc, XElement el, Scope scope, bool onEmpty)
    {
        var select = cc.OptionalXPath(el, "select", scope);
        return new ConditionalMarker(onEmpty, select, select == null ? cc.Body(el, scope) : null);
    }

    public override void Execute(ExecContext ctx, IResultSink output)
    {
        if (select != null) { foreach (var item in select.Evaluate(ctx.Dc)) output.Item(item); }
        else body!.Execute(ctx, output);
    }
}

/// <summary>A sequence constructor with xsl:on-empty / xsl:on-non-empty children.</summary>
internal sealed class ConditionalGroup(Instruction[] items) : Instruction
{
    public override void Execute(ExecContext ctx, IResultSink output)
    {
        var parts = new List<object>();
        var current = OutputBuffer.For(output);
        foreach (var i in items)
        {
            // The marker runs at the end but sees the variables that were in scope where it stands: keep a snapshot of the context.
            if (i is ConditionalMarker) { parts.Add(current); parts.Add(((ConditionalMarker)i, ctx.Fork())); current = OutputBuffer.For(output); }
            else i.Execute(ctx, current.Sink);
        }
        parts.Add(current);
        bool populated = parts.OfType<OutputBuffer>().Any(b => b.HasSignificantContent);
        foreach (var part in parts)
        {
            // P6.0b: when nothing significant was written, the buffers hold only zero-length items; they are dropped, otherwise the separators
            // between zero-length strings would still reach the output (si-on-non-empty-044).
            if (part is OutputBuffer b) { if (populated) b.Flush(output); }
            else if (part is ValueTuple<ConditionalMarker, ExecContext> t && t.Item1.OnEmpty != populated) t.Item1.Execute(t.Item2, output);
        }
    }
}

/// <summary>
/// <c>xsl:fork</c> without streaming: each branch (xsl:sequence or xsl:for-each-group) is evaluated in turn against the same focus, and the results
/// are concatenated. The streaming meaning of the instruction (one pass over the input for all branches) is a later phase.
/// </summary>
internal sealed class ForkInstruction(SequenceConstructor branches) : Instruction
{
    public static Instruction Compile(CompileContext cc, XElement el, Scope scope) =>
        // S9a: the xsl:sequence branches of a fork write straight to the output (their content is a sequence constructor, evaluated as such),
        // so xsl:result-document inside them stays in final output state (si-fork-119).
        new ForkInstruction(cc.Body(el.Nodes().Where(n => !(n is XElement e && e.Name == XsltNs.Xsl + "fallback"))
            .SelectMany(n => n is XElement { Name.LocalName: "sequence" } s && s.Name.Namespace == XsltNs.Xsl && s.Attribute("select") == null ? s.Nodes() : [n]), scope));

    public override void Execute(ExecContext ctx, IResultSink output) => branches.Execute(ctx, output);
}

/// <summary><c>xsl:where-populated</c>: the items of the sequence constructor, except those that are empty.</summary>
internal sealed class WherePopulatedInstruction(SequenceConstructor body) : Instruction
{
    public static Instruction Compile(CompileContext cc, XElement el, Scope scope) => new WherePopulatedInstruction(cc.Body(el, scope));

    public override void Execute(ExecContext ctx, IResultSink output)
    {
        foreach (var item in body.Evaluate(ctx))
            if (!ConditionalContent.IsEmptyForWherePopulated(item)) output.Item(item);
    }
}
