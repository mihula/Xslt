using System.Buffers;
using System.Xml;

namespace Xslt.XPath.Xdm.Streaming;

/// <summary>Minimal push receiver for streamed content (the shape of the XSLT result sink without the XSLT dependency):
/// the streaming copy/window routines write to it; Xslt.Transform adapts its <c>IResultSink</c>.
/// Attributes and namespaces directly follow <see cref="StartElement"/>.</summary>
internal interface IStreamContentSink
{
    void StartElement(QName name);
    void Attribute(QName name, string value);
    void Namespace(string prefix, string uri);
    void EndElement();
    void Text(string value);
    void Comment(string value);
    void ProcessingInstruction(string target, string data);
}

/// <summary>Limits of a window (null = unlimited). Nodes counts elements, attributes, text, comment and PI nodes (ancestor skeleton
/// included); Characters counts text, comment, PI-data and attribute-value characters.</summary>
internal sealed class StreamWindowOptions
{
    public bool WithAncestors { get; set; } = true;
    public long? MaxNodes { get; set; }
    public long? MaxCharacters { get; set; }
}

/// <summary>Size of a materialised window.</summary>
internal readonly record struct StreamWindowStats(long Nodes, long Characters, int AncestorCount);

/// <summary>A bounded window: <see cref="Document"/> holds the skeleton of the ancestor chain (names, attributes, namespace
/// declarations; no siblings) around the full subtree of <see cref="Element"/>, which is the node the cursor was on.</summary>
internal sealed class StreamWindow
{
    public StreamWindow(XdmDocument document, XdmNode element, long sequenceNumber, StreamWindowStats stats)
    { Document = document; Element = element; SequenceNumber = sequenceNumber; Stats = stats; }
    public XdmDocument Document { get; }
    public XdmNode Element { get; }
    /// <summary>The cursor's document-order sequence number of the window element (for generate-id consistency).</summary>
    public long SequenceNumber { get; }
    public StreamWindowStats Stats { get; }
}

/// <summary>Raised (code STRM0001) when a window exceeds its limits. The cursor is unusable afterwards (finished).</summary>
internal sealed class StreamWindowLimitException : XPathDynamicException
{
    public StreamWindowLimitException(string message) : base("STRM0001", message) { }
}

internal sealed class TreeBuilderSink(XdmTreeBuilder b) : IStreamContentSink
{
    public void StartElement(QName name) => b.StartElement(name);
    public void Attribute(QName name, string value) => b.Attribute(name, value);
    public void Namespace(string prefix, string uri) => b.Namespace(prefix, uri);
    public void EndElement() => b.EndElement();
    public void Text(string value) => b.Text(value);
    public void Comment(string value) => b.Comment(value);
    public void ProcessingInstruction(string target, string data) => b.ProcessingInstruction(target, data);
}

/// <summary>Pooled ancestor-stack frame. Internal: exposed to drivers through StreamNode / StreamSelect.</summary>
internal sealed class StackFrame
{
    public NodeKind Kind;
    public QName Name;
    public long Seq;
    public int Serial;
    public int Depth;
    public bool Empty;
    public int EnterGen;
    public int Position;
    public int ElementPosition;
    public int ChildCount;
    public int ElementCount;
    public ulong StateMask;
    public bool Consumed;
    public List<(QName Name, string Value)>? Attrs;      // only with StreamingOptions.TrackAncestors
    public List<(string Prefix, string Uri)>? NsDecls;
}

internal static class Errors
{
    public static XPathDynamicException Stale() => new("XTDE3365", "streaming: node no longer available (the cursor has moved past it)");
    public static XPathDynamicException Consumed() => new("XTDE3365", "streaming: the node has already been consumed (a streamed node can be consumed once)");
    public static XPathDynamicException NoCurrent() => new("XTDE3365", "streaming: the cursor has no current node");
    public static XPathDynamicException Streamability(string msg) => new("XTSE3430", "streaming: " + msg);
    public static XPathDynamicException Unsupported(string what) => new("XTSE3430", $"streaming: {what} is not streamable; consume it explicitly or materialize the subtree");
}
