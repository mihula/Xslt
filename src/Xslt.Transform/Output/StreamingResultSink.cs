using Xslt.Transform.Serialization;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.Transform.Output;

/// <summary>
/// T11: a final result sink that serializes incrementally to a <see cref="TextWriter"/> instead of building a result tree (docs/streaming-execution.md,
/// section 9). It is a <see cref="FixupSink"/> (namespace fixup and atomic-value separation as for every final result), feeds the events to the same
/// <see cref="Serializer"/> code the in-memory path uses, and so produces the same characters, with bounded buffering: adjacent text is merged (like
/// <c>Serializer.Prepare</c>), one start tag is held until the next event shows whether the element is empty, and events before the first element or
/// non-whitespace text are held until the output method is known (auto-detection when the method is not specified). Nothing else is retained.
/// Only for parameter sets accepted by <see cref="Eligibility"/>.
/// </summary>
internal sealed class StreamingResultSink : FixupSink, IFinalResultSink
{
    private const string XhtmlNs = "http://www.w3.org/1999/xhtml";

    private readonly Func<TextWriter> _open;   // called when the first output is written (not for a result that turns out to be handled elsewhere)
    private TextWriter? _w;
    private readonly SerializationParameters _p;
    private Serializer? _serializer;
    private readonly List<(SerEvent Event, bool NextIsEnd)> _held = [];   // before the method is known
    private readonly System.Text.StringBuilder _text = new();
    private SerEvent? _start;                                            // a start tag waiting for the next event
    private bool _hasContent;

    public StreamingResultSink(Func<TextWriter> open, SerializationParameters parameters) { _open = open; _p = parameters; }

    /// <summary>
    /// Whether a final result with these parameters can be serialized incrementally; otherwise the reason. Indentation (<c>indent="yes"</c>) needs to know
    /// whether an element has text children before its start tag is written, which is unbounded lookahead, except for the text method, which never indents.
    /// The json and adaptive methods and <c>build-tree="no"</c> keep the result as a sequence of items; an invalid parameter value is reported by the
    /// in-memory path.
    /// </summary>
    public static bool Eligibility(SerializationParameters p, out string reason)
    {
        reason = "";
        if (p.IsItemMethod) reason = "item-method";
        else if (p.BuildTreeRaw == false) reason = "build-tree-no";
        else if (p.InvalidValue != null) reason = "invalid-parameter";
        else if (p.IndentRaw == true && p.MethodRaw != "text") reason = "indent";
        return reason.Length == 0;
    }

    public bool HasContent => _hasContent;

    public XdmResult Complete(SerializationParameters parameters)
    {
        FlushText();
        FlushStart(false);
        if (_serializer == null) Commit(_p.MethodRaw ?? "xml");
        _serializer!.Finish();
        _w!.Flush();
        return new XdmResult(new TreeSink(null).Complete(), parameters) { IsStreamed = true };
    }

    protected override void EmitStartElement(QName name, IReadOnlyList<(string Prefix, string Uri)> namespaces, IReadOnlyList<(QName Name, string Value)> attributes) =>
        Add(SerRecorder.Start(name, namespaces, attributes));

    protected override void EmitEndElement() => Add(new SerEvent(SerKind.End));
    protected override void EmitText(string value) => Add(new SerEvent(SerKind.Text, Value: value));
    protected override void EmitRawText(string value) => Add(new SerEvent(SerKind.RawText, Value: value));
    protected override void EmitComment(string value) => Add(new SerEvent(SerKind.Comment, Value: value));
    protected override void EmitProcessingInstruction(string target, string data) => Add(new SerEvent(SerKind.ProcessingInstruction, new QName("", target), Value: data));

    private void Add(SerEvent e)
    {
        if (e.Kind is not SerKind.Text || !string.IsNullOrWhiteSpace(e.Value)) _hasContent = true;
        if (e.Kind == SerKind.Text) { _text.Append(e.Value); return; }   // merged with the adjacent text, as Serializer.Prepare does
        FlushText();
        Process(e);
    }

    private void FlushText()
    {
        if (_text.Length == 0) return;
        var value = _text.ToString();
        _text.Clear();
        Process(new SerEvent(SerKind.Text, Value: value));
    }

    private void FlushStart(bool nextIsEnd)
    {
        if (_start is not { } s) return;
        _start = null;
        Feed(s, nextIsEnd);
    }

    private void Process(SerEvent e)
    {
        FlushStart(e.Kind == SerKind.End);
        if (e.Kind == SerKind.Start) { _start = e; return; }
        Feed(e, false);
    }

    private void Feed(SerEvent e, bool nextIsEnd)
    {
        if (_serializer == null)
        {
            // Until the first element or non-whitespace text the output method may still be undecided: hold the events.
            if (e.Kind == SerKind.Start) Commit(_p.MethodRaw ?? DetectStart(e));
            else if (e.Kind is SerKind.Text or SerKind.RawText && !string.IsNullOrWhiteSpace(e.Value)) Commit(_p.MethodRaw ?? "xml");
            else { _held.Add((e, nextIsEnd)); return; }
        }
        _serializer!.Step(_serializer.PrepareMarkup(e), false, nextIsEnd);
    }

    private string DetectStart(SerEvent e)
    {
        if (e.Name.Namespace == XhtmlNs && e.Name.Local == "html") return _p.ImplicitXhtmlAsXml ? "xml" : "xhtml";
        if (e.Name.Namespace.Length == 0 && e.Name.Local.Equals("html", StringComparison.OrdinalIgnoreCase)) return "html";
        return "xml";
    }

    private void Commit(string method)
    {
        _w = _open();
        _serializer = Serializer.ForStreaming(_p, method, _w);
        _serializer.Begin(true);
        foreach (var (h, end) in _held) _serializer.Step(_serializer.PrepareMarkup(h), false, end);
        _held.Clear();
    }
}
