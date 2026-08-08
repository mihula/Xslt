using Xslt.Transform.Serialization;
using Xslt.XPath.Security;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.Transform.Output;

/// <summary>
/// SEC5: a final result sink that enforces <c>SecurityLimits.MaxOutputCharacters</c>. It counts the characters of the text, attribute values,
/// comments and processing instruction data that reach the result (the markup of tags is not counted) and throws XSEC0002 as soon as the limit
/// is passed, before the event is forwarded. It is only created when the policy sets the limit (<see cref="FinalSinks.Limit"/>), so the default
/// path has no wrapper and no counter. The count is per final result (the principal result, or one <c>xsl:result-document</c>).
/// </summary>
internal sealed class LimitedFinalSink(IFinalResultSink inner, long max) : IFinalResultSink
{
    private long _count;

    public bool HasContent => inner.HasContent;
    public XdmResult Complete(SerializationParameters parameters) => inner.Complete(parameters);

    private void Count(long n)
    {
        _count += n;
        if (_count > max) throw SecurityPolicyException.LimitExceeded($"The output exceeds the limit of {max} characters (MaxOutputCharacters)");
    }

    public void StartElement(QName name) => inner.StartElement(name);
    public void Attribute(QName name, string value) { Count(value.Length); inner.Attribute(name, value); }
    public void Namespace(string prefix, string uri) => inner.Namespace(prefix, uri);
    public void NoInheritNamespaces() => inner.NoInheritNamespaces();
    public void EndElement() => inner.EndElement();
    public void Text(string value) { Count(value.Length); inner.Text(value); }
    public void RawText(string value) { Count(value.Length); inner.RawText(value); }
    public void Comment(string value) { Count(value.Length); inner.Comment(value); }
    public void ProcessingInstruction(string target, string data) { Count(data.Length); inner.ProcessingInstruction(target, data); }

    public void Item(IItem item)
    {
        // A node is copied as a whole: its string value (the text it contains) is what counts. Maps, arrays and functions have no text form here.
        if (item is IAtomicValue atom) Count(atom.StringValue.Length);
        else if (item is INode node) Count(node.StringValue.Length);
        inner.Item(item);
    }
}
