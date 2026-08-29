using Xslt.Transform.Output;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.Transform.Serialization;

/// <summary>
/// Sink that serializes the pushed events: it records the (namespace-fixed-up) events and <see cref="Finish"/> hands them to the
/// <see cref="Serializer"/>, which applies the serialization parameters (method, indentation, DOCTYPE, character maps, ...).
/// </summary>
internal sealed class SerializerSink : FixupSink
{
    private readonly TextWriter _w;
    private readonly SerializationParameters _p;
    private readonly List<SerEvent> _events = [];

    public SerializerSink(TextWriter writer, SerializationParameters parameters)
    {
        _w = writer; _p = parameters;
    }

    /// <summary>Serializes a node (document: its children) with the given parameters.</summary>
    public static void Serialize(INode node, SerializationParameters parameters, TextWriter writer)
    {
        var sink = new SerializerSink(writer, parameters);
        NodeCopier.Copy(sink, node, true);
        sink.Finish();
    }

    /// <summary>Writes the serialized form (an empty result still gets an XML declaration, as the specification requires).</summary>
    public void Finish() => Serializer.Write(_events, _p, _w);

    protected override void EmitStartElement(QName name, IReadOnlyList<(string Prefix, string Uri)> namespaces, IReadOnlyList<(QName Name, string Value)> attributes) =>
        _events.Add(SerRecorder.Start(name, namespaces, attributes));

    protected override void EmitEndElement() => _events.Add(new SerEvent(SerKind.End));
    protected override void EmitText(string value) => _events.Add(new SerEvent(SerKind.Text, Value: value));
    protected override void EmitRawText(string value) => _events.Add(new SerEvent(SerKind.RawText, Value: value));
    protected override void EmitComment(string value) => _events.Add(new SerEvent(SerKind.Comment, Value: value));
    protected override void EmitProcessingInstruction(string target, string data) =>
        _events.Add(new SerEvent(SerKind.ProcessingInstruction, new QName("", target), Value: data));
}

internal static class SerRecorder
{
    public static SerEvent Start(QName name, IReadOnlyList<(string Prefix, string Uri)> namespaces, IReadOnlyList<(QName Name, string Value)> attributes)
    {
        var ns = new (string, string)[namespaces.Count];
        for (int i = 0; i < ns.Length; i++) ns[i] = namespaces[i];
        var at = new (QName, string)[attributes.Count];
        for (int i = 0; i < at.Length; i++) at[i] = attributes[i];
        return new SerEvent(SerKind.Start, name, ns, at);
    }
}

/// <summary>
/// Sink for a final result tree (the principal result and the content of <c>xsl:result-document</c>): builds the tree and, in
/// parallel, records the events so that the serializer sees properties the tree cannot carry (disable-output-escaping). Being
/// an instance of this class is what puts an instruction in "final output state" (XTDE1480).
/// </summary>
internal sealed class FinalResultSink : TreeSink, IFinalResultSink
{
    private readonly List<SerEvent> _events = [];

    public FinalResultSink(string? baseUri = null) : base(baseUri) { }

    /// <summary>True when anything but whitespace text was written to the tree.</summary>
    public bool HasContent => _events.Any(e => e.Kind is not SerKind.Text || !string.IsNullOrWhiteSpace(e.Value));

    protected override void EmitStartElement(QName name, IReadOnlyList<(string Prefix, string Uri)> namespaces, IReadOnlyList<(QName Name, string Value)> attributes)
    {
        _events.Add(SerRecorder.Start(name, namespaces, attributes));
        base.EmitStartElement(name, namespaces, attributes);
    }

    protected override void EmitEndElement() { _events.Add(new SerEvent(SerKind.End)); base.EmitEndElement(); }
    protected override void EmitText(string value) { _events.Add(new SerEvent(SerKind.Text, Value: value)); base.EmitText(value); }
    protected override void EmitRawText(string value) { _events.Add(new SerEvent(SerKind.RawText, Value: value)); base.EmitText(value); }
    protected override void EmitComment(string value) { _events.Add(new SerEvent(SerKind.Comment, Value: value)); base.EmitComment(value); }
    protected override void EmitProcessingInstruction(string target, string data)
    {
        _events.Add(new SerEvent(SerKind.ProcessingInstruction, new QName("", target), Value: data));
        base.EmitProcessingInstruction(target, data);
    }

    /// <summary>Completes the tree and wraps it, with the recorded events, as a result.</summary>
    public XdmResult Complete(SerializationParameters parameters) => new(Complete(), parameters) { Events = _events };
}

/// <summary>
/// SC11b: <see cref="FinalResultSink"/> of a schema-aware stylesheet: the final result tree keeps the type annotations that validation delivers
/// (deviation 5 of SC9), so a host that reads <see cref="XdmResult"/> sees typed nodes. Created only when the compilation is schema-aware.
/// </summary>
internal sealed class AnnotatingFinalResultSink : AnnotatingTreeSink, IFinalResultSink
{
    private readonly List<SerEvent> _events = [];
    private readonly List<bool> _typedChain = [];   // per open element: it and all its ancestors carry a type

    public AnnotatingFinalResultSink(string? baseUri = null) : base(baseUri) { }

    public bool HasContent => _events.Any(e => e.Kind is not SerKind.Text || !string.IsNullOrWhiteSpace(e.Value));

    protected override void EmitStartElement(QName name, IReadOnlyList<(string Prefix, string Uri)> namespaces, IReadOnlyList<(QName Name, string Value)> attributes)
    {
        _events.Add(SerRecorder.Start(name, namespaces, attributes));
        // What lies under an element without a type (a literal result element or xsl:element that strips) is untyped: the specification's strip, and what the
        // W3C tests import-schema-033 and si-copy-023 read; an element that is typed, and everything under a chain of typed elements, keeps its annotations.
        bool typed = HasPendingElementType && (_typedChain.Count == 0 || _typedChain[^1]);
        if (!typed) DropPendingAnnotations();
        _typedChain.Add(typed);
        base.EmitStartElement(name, namespaces, attributes);
    }

    protected override void EmitEndElement() { _events.Add(new SerEvent(SerKind.End)); _typedChain.RemoveAt(_typedChain.Count - 1); base.EmitEndElement(); }
    protected override void EmitText(string value) { _events.Add(new SerEvent(SerKind.Text, Value: value)); base.EmitText(value); }
    protected override void EmitRawText(string value) { _events.Add(new SerEvent(SerKind.RawText, Value: value)); base.EmitText(value); }
    protected override void EmitComment(string value) { _events.Add(new SerEvent(SerKind.Comment, Value: value)); base.EmitComment(value); }
    protected override void EmitProcessingInstruction(string target, string data)
    {
        _events.Add(new SerEvent(SerKind.ProcessingInstruction, new QName("", target), Value: data));
        base.EmitProcessingInstruction(target, data);
    }

    public XdmResult Complete(SerializationParameters parameters) => new(Complete(), parameters) { Events = _events };
}
