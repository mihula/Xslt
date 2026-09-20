using Xslt.Transform.Output;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.Transform.Serialization;

/// <summary>
/// A sink that receives a final result (the principal result or the content of <c>xsl:result-document</c>). Being one is what puts an
/// instruction in "final output state" (XTDE1480).
/// </summary>
internal interface IFinalResultSink : IResultSink
{
    /// <summary>True when anything but whitespace text was written.</summary>
    bool HasContent { get; }

    /// <summary>Completes the result and wraps it, with the serialization parameters that apply to it.</summary>
    XdmResult Complete(SerializationParameters parameters);
}

/// <summary>Chooses the sink for a final result (work package S7).</summary>
internal static class FinalSinks
{
    /// <summary>
    /// SEC5: wraps <paramref name="sink"/> so that <c>MaxOutputCharacters</c> is enforced (R2: <paramref name="counter"/> is the counter of the run; RT-10: characters of
    /// <paramref name="characterMap"/> count at their replacement length); returns the sink itself (no wrapper, no counter) when the limit is unset (<paramref name="counter"/> null).
    /// </summary>
    public static IFinalResultSink Limit(IFinalResultSink sink, OutputCounter? counter, IReadOnlyDictionary<int, string>? characterMap = null) =>
        counter != null ? new LimitedFinalSink(sink, counter, characterMap) : sink;

    /// <summary>
    /// XSLT 2.0 mode: the plain tree-building <see cref="FinalResultSink"/> (the 2.0 behaviour is unchanged). XSLT 3.0 mode: a sink that keeps the
    /// items (<see cref="ItemResultSink"/>) when the result is not built as a tree (<c>build-tree="no"</c>, or the <c>json</c> and
    /// <c>adaptive</c> methods), otherwise the tree-building sink behind a <see cref="GuardedFinalSink"/> (item-separator, SENR0001 for a map).
    /// </summary>
    public static IFinalResultSink Create(SerializationParameters p, string? baseUri, bool xslt30, bool schemaAware = false)
    {
        // SC11b: a schema-aware stylesheet builds its result tree with the type annotations (AnnotatingFinalResultSink); the default path is unchanged.
        if (!xslt30) return schemaAware ? AnnotationFactory.NewFinal(baseUri) : new FinalResultSink(baseUri);
        if (p.IsItemMethod || p.BuildTreeRaw == false) return new ItemResultSink(baseUri);
        return new GuardedFinalSink(schemaAware ? AnnotationFactory.NewFinal(baseUri) : new FinalResultSink(baseUri), p.ItemSeparator);
    }
}

/// <summary>
/// Tree-building final result of XSLT 3.0 mode: a map or function item among the top-level items of the result cannot be put in a tree and is
/// reported as the serialization error SENR0001 (the xml, html, xhtml and text methods cannot serialize it); an item-separator is written
/// between the top-level items (before every item but the first), which replaces the single space between adjacent atomic values.
/// </summary>
internal sealed class GuardedFinalSink(IFinalResultSink inner, string? separator) : IFinalResultSink
{
    private int _depth;
    private bool _any;

    public bool HasContent => inner.HasContent;

    public XdmResult Complete(SerializationParameters parameters) => inner.Complete(parameters);

    public void ElementType(Xslt.XPath.Schema.ISchemaType type, bool nilled) => inner.ElementType(type, nilled);
    public void TypedAttribute(QName name, string value, Xslt.XPath.Schema.ISchemaType type) => inner.TypedAttribute(name, value, type);

    private void TopLevelItem()
    {
        if (_depth > 0) return;
        if (_any && separator != null) inner.Text(separator);
        _any = true;
    }

    public void StartElement(QName name) { TopLevelItem(); inner.StartElement(name); _depth++; }
    public void Attribute(QName name, string value) => inner.Attribute(name, value);
    public void Namespace(string prefix, string uri) => inner.Namespace(prefix, uri);
    public void NoInheritNamespaces() => inner.NoInheritNamespaces();
    public void EndElement() { _depth--; inner.EndElement(); }

    public void Text(string value)
    {
        if (value.Length > 0) TopLevelItem();
        inner.Text(value);
    }

    public void RawText(string value)
    {
        if (value.Length > 0) TopLevelItem();
        inner.RawText(value);
    }

    public void Comment(string value) { TopLevelItem(); inner.Comment(value); }
    public void ProcessingInstruction(string target, string data) { TopLevelItem(); inner.ProcessingInstruction(target, data); }

    public void Item(IItem item)
    {
        if (_depth == 0)
        {
            if (item is XdmFunctionItem)
                foreach (var x in Maps.ItemRules.Flatten(item))
                    if (x is XdmFunctionItem) throw new XsltDynamicException("SENR0001", "A map or function item cannot be serialized with this output method");
            if (item is not INode { Kind: NodeKind.Attribute or NodeKind.Namespace }) TopLevelItem();
        }
        inner.Item(item);
    }
}

/// <summary>
/// Final result that is not built as a tree: the items are kept as a sequence (maps, arrays and function items included) and serialized by
/// <see cref="ItemSerialization"/>. <see cref="Complete"/> also offers the items wrapped in a document, for hosts that inspect the tree.
/// </summary>
internal sealed class ItemResultSink(string? baseUri) : IFinalResultSink
{
    private readonly SequenceSink _items = new(baseUri);

    public bool HasContent
    {
        get
        {
            foreach (var i in _items.Result())
                if (!(i is INode { Kind: NodeKind.Text } t && string.IsNullOrWhiteSpace(t.StringValue))) return true;
            return false;
        }
    }

    public XdmResult Complete(SerializationParameters parameters)
    {
        var items = _items.Result();
        var tree = new TreeSink(baseUri);
        foreach (var item in items)
        {
            if (item is XdmFunctionItem) continue;   // maps, arrays and functions have no tree form
            try { tree.Item(item); } catch (XsltDynamicException) { /* an attribute or namespace node cannot be a child of the document */ }
        }
        return new XdmResult(tree.Complete(), parameters) { ResultSequence = items, ItemMode = true };
    }

    public void StartElement(QName name) => _items.StartElement(name);
    public void Attribute(QName name, string value) => _items.Attribute(name, value);
    public void Namespace(string prefix, string uri) => _items.Namespace(prefix, uri);
    public void NoInheritNamespaces() => _items.NoInheritNamespaces();
    public void EndElement() => _items.EndElement();
    public void Text(string value) => _items.Text(value);
    public void Comment(string value) => _items.Comment(value);
    public void ProcessingInstruction(string target, string data) => _items.ProcessingInstruction(target, data);
    public void Item(IItem item) => _items.Item(item);
}
