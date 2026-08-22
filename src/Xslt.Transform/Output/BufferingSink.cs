using Xslt.Transform.Populated;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Output;

/// <summary>
/// Records the events pushed to it so that they can be replayed into another sink or thrown away (work package S3): the output of the
/// body of <c>xsl:try</c> is held here and only reaches the real sink when the body succeeds, and the content of a sequence constructor that
/// holds <c>xsl:on-empty</c> / <c>xsl:on-non-empty</c> is held here until it is known whether anything was produced. Events are replayed exactly as
/// they came (not as built nodes), so namespaces and text merging behave as if the instructions had written to the real sink.
/// </summary>
internal sealed class BufferingSink : IResultSink
{
    private enum Op { Start, Attr, Ns, NoInherit, End, Text, Raw, Comment, Pi, Item, ElType, TypedAttr }

    private readonly record struct Event(Op Op, QName Name, string A, string B, IItem? Item);

    private readonly List<Event> _events = [];
    private int _depth;
    private bool _significant;

    /// <summary>
    /// True once anything but zero-length text and empty document nodes was received at the top level of the buffered content
    /// (attributes and namespaces count: they belong to the content of the element being constructed).
    /// </summary>
    public bool HasSignificantContent => _significant;

    public int Count => _events.Count;

    /// <summary>True when this buffer stands in for a final result tree, so that <c>xsl:result-document</c> inside it is still in "final output state" (XTDE1480).</summary>
    public bool FinalOutputState { get; init; }

    public void StartElement(QName name) { _events.Add(new(Op.Start, name, "", "", null)); if (_depth++ == 0) _significant = true; }
    public void Attribute(QName name, string value) { _events.Add(new(Op.Attr, name, value, "", null)); if (_depth == 0) _significant = true; }
    public void Namespace(string prefix, string uri) { _events.Add(new(Op.Ns, default, prefix, uri, null)); if (_depth == 0) _significant = true; }
    public void NoInheritNamespaces() => _events.Add(new(Op.NoInherit, default, "", "", null));
    // SC9: schema type annotations travel through the buffer in the Item slot (no field added to the event record).
    public void ElementType(Xslt.XPath.Schema.ISchemaType type, bool nilled) => _events.Add(new(Op.ElType, default, "", "", new AnnotationCarrier(type, nilled)));
    public void TypedAttribute(QName name, string value, Xslt.XPath.Schema.ISchemaType type) { _events.Add(new(Op.TypedAttr, name, value, "", new AnnotationCarrier(type, false))); if (_depth == 0) _significant = true; }
    public void EndElement() { _events.Add(new(Op.End, default, "", "", null)); _depth--; }
    public void Text(string value) { _events.Add(new(Op.Text, default, value, "", null)); if (_depth == 0 && value.Length > 0) _significant = true; }
    public void RawText(string value) { _events.Add(new(Op.Raw, default, value, "", null)); if (_depth == 0 && value.Length > 0) _significant = true; }
    public void Comment(string value) { _events.Add(new(Op.Comment, default, value, "", null)); if (_depth == 0) _significant = true; }
    public void ProcessingInstruction(string target, string data) { _events.Add(new(Op.Pi, default, target, data, null)); if (_depth == 0) _significant = true; }

    public void Item(IItem item)
    {
        // S9a: inside an element a function item is an error right here (XTDE0450), not when the buffer is replayed: by then the start of the
        // element has already reached the real sink, and an enclosing xsl:try could no longer roll it back (si-lre-258).
        if (_depth > 0 && item is XdmFunctionItem)
            foreach (var x in Maps.ItemRules.Flatten(item)) if (x is XdmFunctionItem) throw Maps.ItemRules.NotInTree(x);
        _events.Add(new(Op.Item, default, "", "", item));
        // In complex content an atomic value becomes a text node, so a zero-length string is as empty as a zero-length text node (S8c).
        if (_depth == 0 && !ConditionalContent.IsEmptyForOnEmpty(item) && !(item is IAtomicValue && item.StringValue.Length == 0)) _significant = true;
    }

    /// <summary>Pushes everything recorded so far to <paramref name="target"/>.</summary>
    public void Replay(IResultSink target)
    {
        foreach (var e in _events)
        {
            switch (e.Op)
            {
                case Op.Start: target.StartElement(e.Name); break;
                case Op.Attr: target.Attribute(e.Name, e.A); break;
                case Op.Ns: target.Namespace(e.A, e.B); break;
                case Op.NoInherit: target.NoInheritNamespaces(); break;
                case Op.ElType: { var c = (AnnotationCarrier)e.Item!; target.ElementType(c.Type, c.Nilled); break; }
                case Op.TypedAttr: { var c = (AnnotationCarrier)e.Item!; target.TypedAttribute(e.Name, e.A, c.Type); break; }
                case Op.End: target.EndElement(); break;
                case Op.Text: target.Text(e.A); break;
                case Op.Raw: target.RawText(e.A); break;
                case Op.Comment: target.Comment(e.A); break;
                case Op.Pi: target.ProcessingInstruction(e.A, e.B); break;
                case Op.Item: target.Item(e.Item!); break;
            }
        }
    }
}

/// <summary>SC9: carries a type annotation through <see cref="BufferingSink"/> in the item slot of its event record.</summary>
internal sealed class AnnotationCarrier(Xslt.XPath.Schema.ISchemaType type, bool nilled) : ItemBase
{
    public Xslt.XPath.Schema.ISchemaType Type { get; } = type;
    public bool Nilled { get; } = nilled;
    public override string StringValue => "";
}
