using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.Transform.Output;

/// <summary>
/// Collects the result of a sequence constructor as a sequence of items. Items pushed with <see cref="Item"/> are kept as they are
/// (node identity is preserved, which is what xsl:sequence needs); nodes constructed by element/text/comment/PI/attribute events
/// become new nodes. A constructed top-level node is the root of its own standalone tree (no parent, as the XDM requires).
/// </summary>
internal class SequenceSink(string? baseUri = null) : IResultSink
{
    private Seq.Builder _items;
    private TreeSink? _tree;
    private int _depth;
    private readonly string? _baseUri = baseUri;

    /// <summary>The trees this sink builds: a plain <see cref="TreeSink"/>; <see cref="LimitedSequenceSink"/> counts nodes and characters (RT-07).</summary>
    protected virtual TreeSink NewTree(string? baseUri, bool standaloneRoot) => new TreeSink(baseUri, standaloneRoot);

    /// <summary>S9b: the sink collects the result of a template with an <c>as</c> attribute that runs in final output state, where xsl:result-document is allowed (XSLT 3.0 section 24.2).</summary>
    public bool FinalOutputState { get; set; }

    /// <summary>The base URI given to trees constructed by this sink.</summary>
    public string? BaseUri => _baseUri;

    /// <summary>The standalone tree finished by the most recent top-level element (reset by the caller); lets xsl:copy and xsl:copy-of tag copied elements.</summary>
    public XdmDocument? LastCompleted { get; set; }

    /// <summary>XSLT 3.0: a text node written with disable-output-escaping keeps the property (see <see cref="RawTextNodes"/>).</summary>
    public bool KeepRawText { get; set; }

    public void RawText(string value)
    {
        if (!KeepRawText || _depth > 0 || value.Length == 0) { Text(value); return; }
        var t = NewTree(null, true);
        t.Text(value);
        var node = t.Complete().Root;
        RawTextNodes.Mark(node);
        _items.Add(node);
    }

    public ISequence Result()
    {
        return _items.ToSequence();
    }

    private void Standalone(Action<TreeSink> build)
    {
        var tree = NewTree(null, true);
        build(tree);
        _items.Add(tree.Complete().Root);
    }

    public void StartElement(QName name)
    {
        if (_depth == 0) _tree = Annotated ? AnnotationFactory.NewTree(_baseUri, true) : NewTree(_baseUri, true);
        _tree!.StartElement(name);
        _depth++;
    }

    /// <summary>SC9: the sink keeps schema type annotations of the nodes it builds (a schema-aware stylesheet only).</summary>
    public bool Annotated { get; set; }

    void IResultSink.ElementType(Xslt.XPath.Schema.ISchemaType type, bool nilled) => (_tree as IResultSink)?.ElementType(type, nilled);

    void IResultSink.TypedAttribute(QName name, string value, Xslt.XPath.Schema.ISchemaType type)
    {
        if (_depth > 0) { (_tree as IResultSink)!.TypedAttribute(name, value, type); return; }
        if (!Annotated) { Attribute(name, value); return; }
        var t = AnnotationFactory.NewTree(null, true);
        AnnotationFactory.FreeTypedAttribute(t, name, value, type);
        _items.Add(t.Complete().Root);
    }

    public void Attribute(QName name, string value)
    {
        if (_depth > 0) { _tree!.Attribute(name, value); return; }
        // A free-standing attribute node: a tree whose root is the attribute itself (no parent).
        var t = NewTree(null, true);
        t.FreeAttribute(name, value);
        _items.Add(t.Complete().Root);
    }

    public void Namespace(string prefix, string uri)
    {
        if (_depth > 0) { _tree!.Namespace(prefix, uri); return; }
        _items.Add(Variables.NamespaceNodes.Create(prefix, uri));
    }

    public void NoInheritNamespaces() { if (_depth > 0) _tree!.NoInheritNamespaces(); }

    public void EndElement()
    {
        _tree!.EndElement();
        if (--_depth == 0)
        {
            var completed = _tree.Complete();
            LastCompleted = completed;
            _items.Add(completed.Root);
            _tree = null;
        }
    }

    public void Text(string value)
    {
        // A free-standing text node: every text instruction yields a node of its own (text nodes are merged only when a tree is
        // built), and a zero-length one is kept (XSLT 2.0 section 5.7.2).
        if (_depth > 0) { if (value.Length > 0) _tree!.Text(value); return; }
        if (value.Length == 0) { _items.Add(new Variables.EmptyTextNode()); return; }
        Standalone(t => t.Text(value));
    }

    public void Comment(string value)
    {
        if (_depth > 0) { _tree!.Comment(value); return; }
        Standalone(t => t.Comment(value));
    }

    public void ProcessingInstruction(string target, string data)
    {
        if (_depth > 0) { _tree!.ProcessingInstruction(target, data); return; }
        Standalone(t => t.ProcessingInstruction(target, data));
    }

    public void Item(IItem item)
    {
        if (_depth > 0) { _tree!.Item(item); return; }
        _items.Add(item);
    }
}
