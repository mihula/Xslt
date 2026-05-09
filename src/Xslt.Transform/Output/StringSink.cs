using System.Text;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Output;

/// <summary>
/// Evaluates a sequence constructor as simple content (xsl:attribute, xsl:comment, xsl:processing-instruction, xsl:value-of
/// with content, xsl:message): zero-length text nodes are dropped, adjacent text nodes merge, every item is atomized to a
/// string and the strings are joined with <c>separator</c>.
/// </summary>
internal sealed class StringSink(string separator) : IResultSink
{
    private readonly StringBuilder _sb = new();
    private int _items;
    private bool _lastWasText;
    private int _depth;
    private StringBuilder? _element;

    public string Result() => _sb.ToString();

    private void Add(string s)
    {
        if (_items > 0) _sb.Append(separator);
        _sb.Append(s);
        _items++;
        _lastWasText = false;
    }

    public void StartElement(QName name)
    {
        if (_depth++ == 0) _element = new StringBuilder();
    }

    public void Attribute(QName name, string value)
    {
        if (_depth == 0) Add(value);
    }

    public void Namespace(string prefix, string uri)
    {
        if (_depth == 0) Add(uri);
    }

    public void EndElement()
    {
        if (--_depth == 0) { Add(_element!.ToString()); _element = null; }
    }

    public void Text(string value)
    {
        if (value.Length == 0) return;
        if (_depth > 0) { _element!.Append(value); return; }
        if (_lastWasText) { _sb.Append(value); return; }
        Add(value);
        _lastWasText = true;
    }

    public void Comment(string value) { if (_depth == 0) Add(value); }
    public void ProcessingInstruction(string target, string data) { if (_depth == 0) Add(data); }

    public void Item(IItem item)
    {
        if (item is XdmFunctionItem)
        {
            foreach (var x in Maps.ItemRules.Flatten(item)) { if (x is XdmFunctionItem) throw Maps.ItemRules.NotAtomizable(x); Item(x); }
            return;
        }
        if (_depth > 0) { _element!.Append(item.StringValue); return; }
        if (item is INode { Kind: NodeKind.Text })   // a text node of the sequence merges with its neighbours like one that an instruction wrote
        {
            Text(item.StringValue);
            return;
        }
        Add(item.StringValue);
    }
}
