using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.Transform.Output;

/// <summary>
/// Collects the result of a sequence constructor as a sequence of items. Items pushed with <see cref="Item"/> are kept as they are
/// (node identity is preserved, which is what xsl:sequence needs); nodes constructed by element/text/comment/PI/attribute events
/// become new nodes. A constructed top-level node lives in a private tree (its parent is a document node; the XDM requires none).
/// </summary>
internal sealed class SequenceSink : IResultSink
{
    private Seq.Builder _items;
    private TreeSink? _tree;
    private int _depth;

    public ISequence Result()
    {
        return _items.ToSequence();
    }

    private void Standalone(Action<TreeSink> build)
    {
        var tree = new TreeSink();
        build(tree);
        _items.Add(tree.Complete().GetNode(1));
    }

    public void StartElement(QName name)
    {
        if (_depth == 0) _tree = new TreeSink();
        _tree!.StartElement(name);
        _depth++;
    }

    public void Attribute(QName name, string value)
    {
        if (_depth > 0) { _tree!.Attribute(name, value); return; }
        // A free-standing attribute node: hang it on a scratch element and return the attribute node.
        var t = new TreeSink();
        t.StartElement(new QName("", "scratch"));
        t.Attribute(name, value);
        t.EndElement();
        _items.Add(t.Complete().GetNode(2));
    }

    public void Namespace(string prefix, string uri)
    {
        if (_depth > 0) { _tree!.Namespace(prefix, uri); return; }
        _items.Add(Variables.NamespaceNodes.Create(prefix, uri));
    }

    public void EndElement()
    {
        _tree!.EndElement();
        if (--_depth == 0)
        {
            _items.Add(_tree.Complete().GetNode(1));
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
