using Xslt.XPath.Xdm;
using Xslt.XPath;

namespace Xslt.Transform.Serialization;

/// <summary>Helpers for hosts that need the serialized form of a node outside of a final result tree.</summary>
internal static class NodeSerialization
{
    /// <summary>
    /// Serializes a node as an XML fragment: no XML declaration, a document node as its children (so <c>xsl:message</c> content with
    /// markup keeps its elements, text is escaped). If the node cannot be serialized (for example a character that is not allowed in XML)
    /// the string value is returned.
    /// </summary>
    public static string ToXmlFragment(INode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        try
        {
            using var w = new StringWriter();
            SerializerSink.Serialize(node, SerializationParameters.Default with { OmitXmlDeclaration = true, Method = "xml" }, w);
            return w.ToString();
        }
        catch (XPathErrorException) { return node.StringValue; }
    }
}
