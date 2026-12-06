using Xslt.Transform.Serialization;
using Xslt.XPath.Xdm;
using Xslt.Transform;

namespace Xslt;

/// <summary>A result tree (a document node) together with the serialization parameters that apply to it.</summary>
public sealed class XdmResult
{
    internal XdmResult(XdmDocument document, OutputParameters output)
    {
        Document = document; Output = output;
    }

    /// <summary>The result tree.</summary>
    public XdmDocument Document { get; }
    /// <summary>The document node of <see cref="Document"/>.</summary>
    public XdmNode Root => Document.Root;
    /// <summary>
    /// The result as a sequence: the items of <see cref="ResultSequence"/> when the run delivered items (the initial function, <c>build-tree="no"</c>, the json and adaptive methods),
    /// otherwise the one document node of <see cref="Document"/>.
    /// </summary>
    public XdmSequence Items => ResultSequence is { } items ? items.ToXdm() : XdmSequence.Of(Root);
    /// <summary>The XSLT output definition that applies to this result (<c>xsl:output</c>, overridden by <c>xsl:result-document</c>), with absent versus specified kept apart.</summary>
    internal OutputParameters Output { get; }

    /// <summary>
    /// The effective serialization parameters of this result (the stylesheet's <c>xsl:output</c> with its defaults resolved: an unspecified method reads as <c>xml</c>, an unspecified
    /// <c>omit-xml-declaration</c> as false) as the one public parameter type of the library. A new object on every call: changing it changes nothing; pass it to
    /// <see cref="Serialize(Xslt.SerializationParameters)"/> to serialize with a changed copy.
    /// </summary>
    public Xslt.SerializationParameters Serialization => ItemSerialization.ToSer31(Output);

    /// <summary>
    /// The items the invocation delivered before they were wrapped in <see cref="Document"/>: the result of the initial function
    /// (<see cref="XsltTransformation.InitialFunction"/>); null for the other entry points.
    /// </summary>
    public ISequence? ResultSequence { get; internal set; }

    /// <summary>The recorded events of the tree (kept for results built by a final result sink: they carry disable-output-escaping); null otherwise.</summary>
    internal IReadOnlyList<SerEvent>? Events { get; init; }

    /// <summary>True for a result that was not built as a tree (<c>build-tree="no"</c>, the json and adaptive methods): <see cref="ResultSequence"/> holds the items and <see cref="Document"/> only a wrapper.</summary>
    internal bool ItemMode { get; init; }

    /// <summary>
    /// True for a result that was serialized incrementally while the transformation ran (<see cref="XsltTransformation.TransformTo(TextWriter)"/>, T11):
    /// <see cref="Document"/> is then empty and <see cref="Serialize()"/> is not available because the text has already been written.
    /// </summary>
    public bool IsStreamed { get; internal init; }

    private void ThrowIfStreamed()
    {
        if (IsStreamed) throw new InvalidOperationException("This result was written to the output while the transformation ran (XsltTransformation.TransformTo); it holds no tree to serialize");
    }

    /// <summary>Serializes with the stylesheet's xsl:output parameters.</summary>
    public string Serialize()
    {
        using var w = new StringWriter();
        Serialize(w);
        return w.ToString();
    }

    /// <summary>Serializes <see cref="Output"/> to the writer with the stylesheet's output definition; <see cref="Serialize()"/> returns the text instead.</summary>
    /// <param name="writer">The writer that receives the serialized output.</param>
    /// <exception cref="InvalidOperationException">The result was written to the output while the transformation ran, so it holds no tree to serialize.</exception>
    public void Serialize(TextWriter writer) => Write(Output, writer);

    /// <summary>The most characters <see cref="Serialize()"/> may write (<c>MaxOutputCharacters</c> of the run that made this result), counting what the serializer adds (indentation); null: no limit.</summary>
    internal long? SerializedLimit { get; set; }

    private void Write(OutputParameters parameters, TextWriter writer)
    {
        ThrowIfStreamed();
        if (SerializedLimit is { } limit && parameters.Indent) writer = new Transform.Output.LimitedTextWriter(writer, limit);   // only indentation adds text that the tree count cannot see; no wrapper (no allocation) otherwise
        if (ItemMode && ResultSequence != null) ItemSerialization.Write(ResultSequence, parameters, writer);
        else if (parameters.IsItemMethod) ItemSerialization.Write(XdmSequence.Of(Root), parameters, writer);
        else if (Events != null) Serializer.Write(Events, parameters, writer);
        else SerializerSink.Serialize(Root, parameters, writer);
    }

    /// <summary>Serializes with explicit parameters (for example without the XML declaration).</summary>
    /// <param name="parameters">The serialization parameters to use instead of the stylesheet's.</param>
    /// <returns>The serialized output.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="parameters"/> is <c>null</c>.</exception>
    /// <exception cref="InvalidOperationException">The result was written to the output while the transformation ran, so it holds no tree to serialize.</exception>
    public string Serialize(Xslt.SerializationParameters parameters)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        return Serialize(ItemSerialization.FromSer31(parameters));
    }

    /// <summary>Serializes with an XSLT output definition (internal: tests and the engine).</summary>
    internal string Serialize(OutputParameters parameters)
    {
        using var w = new StringWriter();
        Write(parameters, w);
        return w.ToString();
    }
}
