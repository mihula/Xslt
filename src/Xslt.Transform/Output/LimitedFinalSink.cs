using Xslt.Transform.Serialization;
using Xslt.XPath.Security;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.Transform.Output;

/// <summary>
/// SEC5: a final result sink that enforces <c>SecurityLimits.MaxOutputCharacters</c>. It counts the characters of the text, attribute values,
/// comments and processing instruction data that reach the result, plus an approximation of the markup (an element counts twice its local name and 5 for
/// the tags, an attribute its name and value and 4, a namespace its prefix and URI and 8), so that empty elements cannot be used to bypass the limit, and throws XSEC0002 as soon as the limit
/// is passed, before the event is forwarded. It is only created when the policy sets the limit (<see cref="FinalSinks.Limit"/>), so the default
/// path has no wrapper and no counter. The count is per final result; today only the principal result is wrapped (<c>xsl:result-document</c> sinks are created in <c>ResultDocument.cs</c>).
/// </summary>
internal sealed class LimitedFinalSink(IFinalResultSink inner, long max) : IFinalResultSink
{
    private long _count;

    public bool HasContent => inner.HasContent;
    public XdmResult Complete(SerializationParameters parameters) => inner.Complete(parameters);

    public void ElementType(Xslt.XPath.Schema.ISchemaType type, bool nilled) => inner.ElementType(type, nilled);
    public void TypedAttribute(QName name, string value, Xslt.XPath.Schema.ISchemaType type) { Count(name.Local.Length + value.Length + 4); inner.TypedAttribute(name, value, type); }

    private void Count(long n)
    {
        _count += n;
        if (_count > max) throw SecurityPolicyException.LimitExceeded($"The output exceeds the limit of {max} characters (MaxOutputCharacters)");
    }

    public void StartElement(QName name) { Count(2L * name.Local.Length + name.Prefix.Length + 5); inner.StartElement(name); }
    public void Attribute(QName name, string value) { Count(name.Local.Length + value.Length + 4); inner.Attribute(name, value); }
    public void Namespace(string prefix, string uri) { Count(prefix.Length + uri.Length + 8); inner.Namespace(prefix, uri); }
    public void NoInheritNamespaces() => inner.NoInheritNamespaces();
    public void EndElement() => inner.EndElement();
    public void Text(string value) { Count(value.Length); inner.Text(value); }
    public void RawText(string value) { Count(value.Length); inner.RawText(value); }
    public void Comment(string value) { Count(value.Length + 7); inner.Comment(value); }
    public void ProcessingInstruction(string target, string data) { Count(target.Length + data.Length + 5); inner.ProcessingInstruction(target, data); }

    public void Item(IItem item)
    {
        // A node is copied as a whole: its string value (the text it contains) is what counts. Maps, arrays and functions have no text form here.
        if (item is IAtomicValue atom) Count(atom.StringValue.Length);
        else if (item is INode node) Count(node.StringValue.Length + 8L);   // 8 for the markup of a node that has no text
        inner.Item(item);
    }
}
