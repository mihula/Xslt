using Xslt.Transform.Serialization;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.Transform;

/// <summary>A result tree (a document node) together with the serialization parameters that apply to it.</summary>
public sealed class XdmResult
{
    public XdmResult(XdmDocument document, SerializationParameters serialization)
    {
        Document = document; Serialization = serialization;
    }

    /// <summary>The result tree.</summary>
    public XdmDocument Document { get; }
    /// <summary>The document node of <see cref="Document"/>.</summary>
    public XdmNode Root => Document.Root;
    /// <summary>The result as a sequence (one document node).</summary>
    public XdmSequence Items => XdmSequence.Of(Root);
    public SerializationParameters Serialization { get; }

    /// <summary>
    /// The items the invocation delivered before they were wrapped in <see cref="Document"/>: the result of the initial function
    /// (<see cref="XsltTransformation.InitialFunction"/>); null for the other entry points.
    /// </summary>
    public ISequence? ResultSequence { get; internal set; }

    /// <summary>The recorded events of the tree (kept for results built by a final result sink: they carry disable-output-escaping); null otherwise.</summary>
    internal IReadOnlyList<SerEvent>? Events { get; init; }

    /// <summary>True for a result that was not built as a tree (<c>build-tree="no"</c>, the json and adaptive methods): <see cref="ResultSequence"/> holds the items and <see cref="Document"/> only a wrapper.</summary>
    internal bool ItemMode { get; init; }

    /// <summary>Serializes with the stylesheet's xsl:output parameters.</summary>
    public string Serialize()
    {
        using var w = new StringWriter();
        Serialize(w);
        return w.ToString();
    }

    public void Serialize(TextWriter writer) => Write(Serialization, writer);

    private void Write(SerializationParameters parameters, TextWriter writer)
    {
        if (ItemMode && ResultSequence != null) ItemSerialization.Write(ResultSequence, parameters, writer);
        else if (parameters.IsItemMethod) ItemSerialization.Write(XdmSequence.Of(Root), parameters, writer);
        else if (Events != null) Serializer.Write(Events, parameters, writer);
        else SerializerSink.Serialize(Root, parameters, writer);
    }

    /// <summary>Serializes with explicit parameters (for example without the XML declaration).</summary>
    public string Serialize(SerializationParameters parameters)
    {
        using var w = new StringWriter();
        Write(parameters, w);
        return w.ToString();
    }
}
