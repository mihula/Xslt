using System.Text;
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
    private StringBuilder? _text;

    public ISequence Result()
    {
        FlushText();
        return _items.ToSequence();
    }

    private void FlushText()
    {
        if (_text == null || _text.Length == 0) return;
        var tree = new TreeSink();
        tree.Text(_text.ToString());
        _items.Add(tree.Complete().GetNode(1));
        _text.Clear();
    }

    private void Standalone(Action<TreeSink> build)
    {
        FlushText();
        var tree = new TreeSink();
        build(tree);
        _items.Add(tree.Complete().GetNode(1));
    }

    public void StartElement(QName name)
    {
        if (_depth == 0) { FlushText(); _tree = new TreeSink(); }
        _tree!.StartElement(name);
        _depth++;
    }

    public void Attribute(QName name, string value)
    {
        if (_depth > 0) { _tree!.Attribute(name, value); return; }
        // A free-standing attribute node: hang it on a scratch element and return the attribute node.
        FlushText();
        var t = new TreeSink();
        t.StartElement(new QName("", "scratch"));
        t.Attribute(name, value);
        t.EndElement();
        _items.Add(t.Complete().GetNode(2));
    }

    public void Namespace(string prefix, string uri)
    {
        if (_depth > 0) { _tree!.Namespace(prefix, uri); return; }
        throw new XsltDynamicException("XTDE0420", "A free-standing namespace node cannot be constructed here");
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
        if (value.Length == 0) return;
        if (_depth > 0) { _tree!.Text(value); return; }
        (_text ??= new StringBuilder()).Append(value);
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
        FlushText();
        _items.Add(item);
    }
}
