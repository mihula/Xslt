using System.Buffers;
using System.Xml;

namespace Xslt.XPath.Xdm.Streaming;

// ============================================================================================================
// STREAMING CURSOR - design notes (read these before using; they are deliberately blunt about the limits)
//
// What it is
//   A forward-only, pull-based cursor over an XML token source (default: System.Xml.XmlReader with
//   DtdProcessing.Prohibit). It never builds a tree. The *current* node is exposed via a lightweight handle
//   (StreamNode) that is only valid while the cursor has not moved past it.
//
// Window state (everything the cursor remembers)
//   * An ancestor stack of pooled StackFrame objects (reused, never re-allocated after warm-up). Each frame holds
//     the element QName (strings come from the reader's NameTable, so no per-node string allocation), a global
//     sequence number, the 1-based child position / element position within its parent, child counters (so the
//     number of preceding siblings seen so far is known), and a scratch 64-bit mask for drivers (StreamSelect).
//   * Attributes are NOT snapshotted: they are re-read lazily from the reader while the cursor is positioned on
//     the element (StreamNode.Attributes / GetAttribute). After the cursor leaves the element they cannot be read.
//   * In-scope namespaces are likewise answered by the reader and only for the current element.
//   * Text of the current text node lives in a shared char buffer rented from ArrayPool (adjacent text/CDATA/
//     whitespace tokens are merged into one XDM text node using one token of look-ahead).
//
// Handle validity (the "generation counter")
//   Every cursor movement bumps a generation. Text/comment/PI handles are valid while the generation equals the one
//   they were created in. Element/document handles are valid while their pooled frame has not been popped (a frame
//   serial number detects reuse), i.e. while the cursor is still inside that element: that is what makes
//   `parent`, `ancestor` and `ancestor-or-self` work from the stack. Attribute handles carry their value and are
//   valid while their owner element is open. Touching a dead handle throws XPathDynamicException XTDE3365
//   ("streaming: node no longer available").
//
// Axes
//   Supported (forward consumption only): child, descendant, descendant-or-self, self, attribute, parent, ancestor,
//   ancestor-or-self, following-sibling. child/descendant/following-sibling DRIVE the cursor: they are only
//   available while the node is the current node and invalidate the nodes they walk past.
//   preceding, preceding-sibling, following and reverse-document-order sorting throw XTSE3430. The escape hatch is
//   StreamNode.Materialize() (requires StreamingOptions.SubtreeBuffering): it builds an ordinary XdmDocument for
//   ONLY the current subtree with XdmTreeBuilder (bounded materialization). Inside that fragment every axis works,
//   but "preceding" of the streamed node itself is still unavailable - the fragment has no past.
//
// String value
//   The string value of an element/document is NOT available through StringValue (it throws XTSE3430): producing it
//   consumes the whole subtree, which would silently invalidate later nodes. Call StreamingCursor.ConsumeText()/
//   ConsumeStringValue() explicitly (pooled buffer, cursor ends at the element's end tag) or Materialize().
//
// Allocation honesty
//   MoveNext(), Skip(), MatchesName(), NameMatcher and text reading perform no managed allocation on the
//   matching path *after warm-up*, relying on (a) XmlReader's NameTable atomization of element names and (b) pooled
//   frames/buffers. Not allocation free: creating a StreamNode handle (Current), reading a comment/PI/attribute
//   Value (XmlReader hands out strings), and whatever XmlReader itself allocates internally. XmlReader exposes
//   strings, not spans; a span-based tokenizer is the documented extension point IStreamTokenSource.
//
// Other limits
//   * Not thread-safe. Elements' `xmlns` declarations are not nodes (namespace axis is not supported).
//   * Document order: attributes follow their element, before its children (sequence numbers reserve space).
//   * XmlReader normalizes CDATA/whitespace tokens; whitespace-only text outside the root is dropped; with
//     StripWhitespace whitespace-only text (CDATA included) is dropped.
//   * Entities/DTDs are rejected by the reader (DtdProcessing.Prohibit).
// ============================================================================================================

/// <summary>Options of a <see cref="StreamingCursor"/>.</summary>
public sealed class StreamingOptions
{
    /// <summary>Drop whitespace-only text nodes. Default false.</summary>
    public bool StripWhitespace { get; set; }
    /// <summary>Allow <see cref="StreamNode.Materialize"/> (bounded subtree buffering). Default false.</summary>
    public bool SubtreeBuffering { get; set; }
    /// <summary>Snapshot the attributes and namespace declarations of every element when it is entered, so that
    /// <see cref="StreamingCursor.MaterializeWindow"/> can build the skeleton of the ancestor chain. Costs a few small
    /// allocations per element (the default path stays allocation free). Default false.</summary>
    internal bool TrackAncestors { get; set; }
}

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

/// <summary>
/// Forward-only, pull-based cursor over an XML token source that exposes the current node without building a tree.
/// Call <see cref="MoveNext"/> to advance in document order (document node first); inspect the current node through the
/// <c>Current*</c> members or the <see cref="Current"/> handle. Dispose it to return pooled buffers (and the source, if owned).
/// Not thread-safe. See the design notes above for handle validity, supported axes and allocation behaviour.
/// </summary>
public sealed class StreamingCursor : IDisposable
{
    private static int _ids;

    private enum State { Start, Active, Done }

    internal readonly int Id = Interlocked.Increment(ref _ids);
    private readonly IStreamTokenSource _src;
    private readonly bool _owns;
    private readonly StreamingOptions _options;
    private StackFrame[] _frames = new StackFrame[16];
    private int _depth;                 // number of open frames (document frame included)
    private int _gen;
    private long _seq;
    private State _state;
    private bool _pending;              // reader is positioned on a token that has not been processed yet
    private bool _closeCurrent;         // current node is an empty element whose frame is still on the stack
    private bool _has;
    private NodeKind _kind;
    private QName _leafName;
    private long _leafSeq;
    private int _leafPos;
    private char[] _buf;
    private int _bufLen;
    private char[] _scratch = ArrayPool<char>.Shared.Rent(256);
    private StreamNode? _cached;
    private int _cachedGen = -1;

    /// <summary>Cursor over a custom token source; the source is disposed with the cursor when <paramref name="ownsSource"/> is true.</summary>
    internal StreamingCursor(IStreamTokenSource source, StreamingOptions? options = null, bool ownsSource = true)
    {
        _src = source ?? throw new ArgumentNullException(nameof(source));
        _owns = ownsSource;
        _options = options ?? new StreamingOptions();
        _buf = ArrayPool<char>.Shared.Rent(1024);
    }

    /// <summary>Cursor over an existing reader. The reader is disposed with the cursor only when <paramref name="ownsReader"/> is true.</summary>
    public static StreamingCursor Create(XmlReader reader, StreamingOptions? options = null, bool ownsReader = false) =>
        new(new XmlReaderTokenSource(reader, ownsReader), options);

    /// <summary>Cursor over a stream (UTF-8/UTF-16 detected by XmlReader; DTDs prohibited). The stream is disposed with the cursor.</summary>
    public static StreamingCursor Create(Stream stream, StreamingOptions? options = null) =>
        new(XmlReaderTokenSource.Create(stream), options);

    /// <summary>Cursor over an in-memory XML string (mainly for tests and samples).</summary>
    public static StreamingCursor FromString(string xml, StreamingOptions? options = null) =>
        new(XmlReaderTokenSource.Create(new StringReader(xml)), options);

    /// <summary>
    /// Lazily yields, in document order, the nodes that the simple location path <paramref name="path"/> selects (for example <c>//order[@status='open']/@id</c>),
    /// reading the document once and skipping subtrees that cannot contribute. The cursor sits on each yielded element while it is current, so cursor accessors
    /// (<see cref="GetAttribute"/>, <see cref="Depth"/>) work inside the loop. Only the streamable subset is accepted: axes child, descendant, descendant-or-self, self and
    /// a final attribute step; predicates <c>[@a]</c>, <c>[@a='literal']</c> and <c>and</c> of those; at most 63 steps. Anything else is rejected with XTSE3430 when
    /// this method is called. Do not move the cursor yourself while enumerating.
    /// </summary>
    public IEnumerable<StreamNode> Select(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (Xslt.XPath.Parsing.XPathParser.Parse(path) is not Xslt.XPath.Ast.Path parsed)
            throw Errors.Streamability("only a location path can be streamed: " + path);
        return StreamSelect.FromPath(this, parsed).AsEnumerable();
    }

    // ------------------------------------------------------------------ state

    /// <summary>The options this cursor was created with.</summary>
    public StreamingOptions Options => _options;
    /// <summary>The token source's name table (used to atomize names for <see cref="NameMatcher"/>), if any.</summary>
    internal XmlNameTable? NameTable => _src.NameTable;
    internal IStreamTokenSource Source => _src;
    /// <summary>Bumped on every movement; handles of leaf nodes are valid while it is unchanged.</summary>
    public int Generation => _gen;
    /// <summary>True while the cursor is positioned on a node (false before the first move, after Skip/ConsumeText, and at the end).</summary>
    public bool HasCurrent => _has;
    /// <summary>True once the end of the input has been reached or the cursor was disposed.</summary>
    public bool IsFinished => _state == State.Done;
    /// <summary>Kind of the current node. Throws XTDE3365 when there is no current node.</summary>
    public NodeKind CurrentKind => _has ? _kind : throw Errors.NoCurrent();

    /// <summary>Number of ancestors of the current node (document = 0, root element = 1).</summary>
    public int Depth => _has ? (_kind is NodeKind.Document or NodeKind.Element ? Top.Depth : Top.Depth + 1) : throw Errors.NoCurrent();

    /// <summary>1-based position of the current node among all its siblings seen so far (preceding siblings = Position - 1).</summary>
    public int Position => !_has ? throw Errors.NoCurrent()
        : _kind is NodeKind.Document ? 1 : _kind == NodeKind.Element ? Top.Position : _leafPos;

    /// <summary>1-based position of the current element among its element siblings (0 if the current node is not an element).</summary>
    public int ElementPosition => _has && _kind == NodeKind.Element ? Top.ElementPosition : 0;

    /// <summary>Number of children of the innermost open element seen so far (preceding-sibling count for the next child).</summary>
    public int ChildrenSeenInParent => _has ? ParentFrameOfCurrent.ChildCount : 0;

    internal StackFrame Top => _frames[_depth - 1];
    internal StackFrame FrameAt(int depth) => _frames[depth];
    internal StackFrame ParentFrameOfCurrent => _kind == NodeKind.Element ? _frames[_depth - 2] : _frames[_depth - 1];

    /// <summary>The namespace URI of the current element; empty for other kinds. Throws when there is no current node.</summary>
    public string CurrentNamespace => _has ? _kind switch
    {
        NodeKind.Element => Top.Name.Namespace,
        NodeKind.ProcessingInstruction => "",
        _ => "",
    } : throw Errors.NoCurrent();

    /// <summary>The local name of the current element or the target of the current processing instruction; empty for other kinds.</summary>
    public string CurrentLocalName => _has ? _kind switch
    {
        NodeKind.Element => Top.Name.Local,
        NodeKind.ProcessingInstruction => _leafName.Local,
        _ => "",
    } : throw Errors.NoCurrent();

    /// <summary>The prefix of the current element; empty for other kinds.</summary>
    public string CurrentPrefix => _has && _kind == NodeKind.Element ? Top.Name.Prefix : "";

    /// <summary>Name of the current element/PI; default for other kinds.</summary>
    public QName CurrentName => !_has ? throw Errors.NoCurrent()
        : _kind == NodeKind.Element ? Top.Name : _kind == NodeKind.ProcessingInstruction ? _leafName : default;

    /// <summary>Text of the current text node (pooled buffer; valid until the next cursor movement).</summary>
    public ReadOnlySpan<char> CurrentText => _has && _kind == NodeKind.Text ? _buf.AsSpan(0, _bufLen) : throw Errors.Stale();

    // ------------------------------------------------------------------ driver API

    /// <summary>Advances to the next node in document order (document node first; then elements, text, comments, PIs;
    /// attributes are reached through the attribute accessors). Returns false at the end of the input.</summary>
    public bool MoveNext() => Advance(null);

    /// <summary>Like MoveNext but stops (returns false) at the end tag of <paramref name="limit"/> without leaving it.</summary>
    internal bool MoveNextWithin(StackFrame limit) => Advance(limit);

    private bool Advance(StackFrame? limit)
    {
        if (_state == State.Done) return false;
        if (_state == State.Start)
        {
            _state = State.Active;
            var d = Push(NodeKind.Document);
            d.Seq = _seq++;
            d.Position = 1;
            _gen++;
            d.EnterGen = _gen;
            _kind = NodeKind.Document;
            _has = true;
            return true;
        }
        if (_closeCurrent) { Pop(); _closeCurrent = false; }
        _has = false;
        for (; ; )
        {
            StreamTokenKind k;
            if (_pending)
            {
                _pending = false;
                k = _src.Kind;
                if (k == StreamTokenKind.None) { Finish(); return false; }
            }
            else
            {
                if (!_src.Read()) { Finish(); return false; }
                k = _src.Kind;
            }
            switch (k)
            {
                case StreamTokenKind.StartElement:
                    EnterElement();
                    return true;
                case StreamTokenKind.EndElement:
                    if (limit != null && _frames[_depth - 1] == limit) { _pending = true; _gen++; return false; }
                    Pop();
                    break;
                case StreamTokenKind.Text:
                    if (ReadText()) return true;
                    break;
                case StreamTokenKind.Comment:
                    EnterLeaf(NodeKind.Comment, default);
                    return true;
                case StreamTokenKind.ProcessingInstruction:
                    EnterLeaf(NodeKind.ProcessingInstruction, new QName("", _src.LocalName));
                    return true;
            }
        }
    }

    /// <summary>Skips the content of the current element (XmlReader.Skip); the cursor then has no current node and
    /// the element handle becomes stale. No-op for non-element nodes.</summary>
    public void Skip()
    {
        if (!_has || _kind != NodeKind.Element) return;
        var f = Top;
        if (!f.Empty) { _src.SkipSubtree(); _pending = true; }
        Pop();
        _closeCurrent = false;
        _has = false;
        _gen++;
    }

    /// <summary>True when the current element/PI is named (<paramref name="ns"/>, <paramref name="local"/>); no allocation.</summary>
    public bool MatchesName(ReadOnlySpan<char> ns, ReadOnlySpan<char> local)
    {
        if (!_has) return false;
        if (_kind == NodeKind.Element)
        {
            var n = Top.Name;
            return local.SequenceEqual(n.Local) && ns.SequenceEqual(n.Namespace);
        }
        return _kind == NodeKind.ProcessingInstruction && ns.IsEmpty && local.SequenceEqual(_leafName.Local);
    }

    /// <summary>True when the current node passes <paramref name="matcher"/> (element principal node kind).</summary>
    internal bool Matches(in NameMatcher matcher) => _has && matcher.Matches(this);

    /// <summary>Value of attribute (<paramref name="ns"/>, <paramref name="local"/>) of the current element, or null. Allocates the value string.</summary>
    public string? GetAttribute(string local, string ns = "")
    {
        RequireElement();
        return _src.GetAttribute(ns, local);
    }

    /// <summary>Compares an attribute of the current element with a value, without allocating when possible.</summary>
    public bool AttributeEquals(string local, string ns, string value)
    {
        RequireElement();
        return _src.AttributeValueEquals(ns, local, value, _scratch);
    }

    /// <summary>In-scope namespaces of the current element (allocates; current element only).</summary>
    public IDictionary<string, string> GetInScopeNamespaces()
    {
        RequireElement();
        return _src.GetNamespacesInScope();
    }

    /// <summary>The current node as a handle (allocated lazily, cached per position).</summary>
    public StreamNode Current
    {
        get
        {
            if (!_has) throw Errors.NoCurrent();
            if (_cachedGen == _gen && _cached != null) return _cached;
            StreamNode n = _kind is NodeKind.Document or NodeKind.Element
                ? HandleFor(Top)
                : new StreamNode(this, _kind, _leafName, _leafSeq, _gen, Top, Top.Serial, _leafPos, null);
            _cached = n; _cachedGen = _gen;
            return n;
        }
    }

    internal StreamNode HandleFor(StackFrame f) =>
        new(this, f.Kind, f.Name, f.Seq, f.EnterGen, f, f.Serial, f.Position, null);

    internal StreamNode MakeAttribute(StackFrame owner, QName name, string value, long seq) =>
        new(this, NodeKind.Attribute, name, seq, _gen, owner, owner.Serial, 0, value);

    /// <summary>True if <paramref name="n"/> is the node the cursor is positioned on.</summary>
    internal bool IsCurrent(StreamNode n)
    {
        if (!_has || n.Cursor != this) return false;
        return n.Kind is NodeKind.Document or NodeKind.Element
            ? n.Frame.Serial == n.FrameSerial && n.Frame.EnterGen == _gen && ReferenceEquals(Top, n.Frame)
            : n.Gen == _gen;
    }

    // ------------------------------------------------------------------ subtree consumption

    /// <summary>Consumes the content of the current element and returns its string value in the pooled buffer.
    /// The cursor then has no current node (ancestors stay valid; the next MoveNext continues after the element).
    /// Valid until the next cursor operation. For text nodes returns the text without consuming anything.</summary>
    public ReadOnlySpan<char> ConsumeText()
    {
        if (!_has) throw Errors.NoCurrent();
        if (_kind == NodeKind.Text) return _buf.AsSpan(0, _bufLen);
        if (_kind != NodeKind.Element) throw Errors.Unsupported("string value of this node kind");
        var f = Top;
        f.Consumed = true;
        _bufLen = 0;
        if (f.Empty) return default;
        int d = 0;
        int runStart = -1;   // start in the buffer of the current run of adjacent text tokens (one text node); -1 outside a run
        for (; ; )
        {
            if (!_src.Read()) throw new XmlException("Unexpected end of input");
            if (_src.Kind != StreamTokenKind.Text) EndTextRun(ref runStart);
            switch (_src.Kind)
            {
                case StreamTokenKind.StartElement:
                    if (!_src.IsEmptyElement) d++;
                    break;
                case StreamTokenKind.EndElement:
                    if (d == 0) goto done;
                    d--;
                    break;
                case StreamTokenKind.Text:
                    if (runStart < 0) runStart = _bufLen;
                    AppendToken();
                    break;
            }
        }
    done:
        _pending = true; _has = false; _gen++;
        return _buf.AsSpan(0, _bufLen);
    }

    /// <summary>With StripWhitespace a text node that is only whitespace does not exist, so it is not part of a string value: drops the run that started at <paramref name="runStart"/>.</summary>
    private void EndTextRun(ref int runStart)
    {
        if (runStart >= 0 && _options.StripWhitespace && _buf.AsSpan(runStart, _bufLen - runStart).IndexOfAnyExcept(" \t\r\n") < 0) _bufLen = runStart;
        runStart = -1;
    }

    /// <summary>Allocating variant of <see cref="ConsumeText"/>.</summary>
    public string ConsumeStringValue() => new(ConsumeText());

    internal XdmDocument Materialize(StreamNode node)
    {
        RequireBuffering();
        if (!IsCurrent(node)) throw Errors.Stale();
        var b = new XdmTreeBuilder();
        var sink = new TreeBuilderSink(b);
        SetBudget(null, null);
        switch (_kind)
        {
            case NodeKind.Text: b.Text(new string(_buf, 0, _bufLen)); break;
            case NodeKind.Comment: b.Comment(_src.Value); break;
            case NodeKind.ProcessingInstruction: b.ProcessingInstruction(_leafName.Local, _src.Value); break;
            case NodeKind.Element: WalkElement(sink); break;
            default: throw Errors.Streamability("only element, text, comment and processing-instruction nodes can be materialized");
        }
        return b.Complete();
    }

    private void RequireBuffering()
    {
        if (!_options.SubtreeBuffering)
            throw Errors.Streamability("subtree buffering is not enabled (StreamingOptions.SubtreeBuffering) - cannot materialize a node");
    }

    /// <summary>Materialises the current element's subtree together with a skeleton of its ancestor chain (names, attributes,
    /// namespace declarations; no siblings) as an ordinary document, so the regular evaluator can run on it. Consumes the subtree:
    /// the cursor then has no current node and the element handle is dead. Requires <see cref="StreamingOptions.SubtreeBuffering"/>
    /// (and <see cref="StreamingOptions.TrackAncestors"/> when ancestors are wanted and the element is not the root element).
    /// Throws <see cref="StreamWindowLimitException"/> when a limit is exceeded (the cursor is then finished).</summary>
    internal StreamWindow MaterializeWindow(StreamWindowOptions? options = null)
    {
        RequireBuffering();
        RequireConsumableElement("a window");
        bool anc = options?.WithAncestors ?? true;
        int ancestors = anc ? _depth - 2 : 0;
        if (ancestors > 0 && !_options.TrackAncestors)
            throw Errors.Streamability("ancestor skeletons need StreamingOptions.TrackAncestors");
        var f = Top;
        var b = new XdmTreeBuilder();
        var sink = new TreeBuilderSink(b);
        SetBudget(options?.MaxNodes, options?.MaxCharacters);
        for (int i = 1; i <= ancestors; i++)
        {
            var af = _frames[i];
            sink.StartElement(af.Name);
            Charge(1, 0);
            if (af.NsDecls != null) foreach (var (p, u) in af.NsDecls) sink.Namespace(p, u);
            if (af.Attrs != null) foreach (var (n, v) in af.Attrs) { sink.Attribute(n, v); Charge(1, v.Length); }
        }
        WalkElement(sink);
        for (int i = 0; i < ancestors; i++) sink.EndElement();
        var doc = b.Complete();
        XdmNode el = doc.Root;
        for (int i = 0; i <= ancestors; i++) el = (XdmNode)el.Children.First(c => c.Kind == NodeKind.Element);
        return new StreamWindow(doc, el, f.Seq, new StreamWindowStats(_wNodes, _wChars, ancestors));
    }

    /// <summary>Streams the current node (element subtree, text, comment or PI) to <paramref name="sink"/> without building a tree
    /// (the XSLT copy-of semantics: the root element carries its in-scope namespaces). An element is consumed (cursor has no current
    /// node afterwards); a leaf is copied without moving. Document nodes are not supported (XTSE3430).</summary>
    internal void CopyCurrentTo(IStreamContentSink sink)
    {
        if (sink == null) throw new ArgumentNullException(nameof(sink));
        if (!_has) throw Errors.NoCurrent();
        SetBudget(null, null);
        switch (_kind)
        {
            case NodeKind.Text: sink.Text(new string(_buf, 0, _bufLen)); break;
            case NodeKind.Comment: sink.Comment(_src.Value); break;
            case NodeKind.ProcessingInstruction: sink.ProcessingInstruction(_leafName.Local, _src.Value); break;
            case NodeKind.Element: RequireConsumableElement("a copy"); WalkElement(sink); break;
            default: throw Errors.Streamability("a document node cannot be copied while streaming");
        }
    }

    /// <summary>Consumes the current element (or reads the current text node) and pushes its string value to the sink as one text event
    /// (nothing is pushed for an empty value).</summary>
    internal void ConsumeStringValueTo(IStreamContentSink sink)
    {
        if (sink == null) throw new ArgumentNullException(nameof(sink));
        if (_has && _kind == NodeKind.Element) RequireConsumableElement("a string value");
        var s = ConsumeText();
        if (s.Length > 0) sink.Text(new string(s));
    }

    /// <summary>Consumes the current element (or reads the current text node) and appends its string value to <paramref name="sb"/>.</summary>
    public void ConsumeStringValueTo(System.Text.StringBuilder sb)
    {
        if (sb == null) throw new ArgumentNullException(nameof(sb));
        if (_has && _kind == NodeKind.Element) RequireConsumableElement("a string value");
        sb.Append(ConsumeText());
    }

    /// <summary>Throws XTDE3365 unless <paramref name="n"/> is the current node of this cursor and has not been consumed.</summary>
    public void RequireCurrent(StreamNode n)
    {
        if (n == null) throw new ArgumentNullException(nameof(n));
        if (n.Cursor != this) throw Errors.Stale();
        if (n.IsConsumed) throw Errors.Consumed();
        if (!IsCurrent(n)) throw Errors.Stale();
    }

    private void RequireConsumableElement(string what)
    {
        if (!_has) throw Errors.NoCurrent();
        if (_kind != NodeKind.Element) throw Errors.Streamability($"{what} can only be taken of an element");
        if (Top.Consumed) throw Errors.Consumed();
    }

    private long _wNodes, _wChars, _wMaxNodes = long.MaxValue, _wMaxChars = long.MaxValue;

    private void SetBudget(long? maxNodes, long? maxChars)
    {
        _wNodes = 0; _wChars = 0; _wMaxNodes = maxNodes ?? long.MaxValue; _wMaxChars = maxChars ?? long.MaxValue;
    }

    private void Charge(int nodes, int chars)
    {
        _wNodes += nodes; _wChars += chars;
        if (_wNodes > _wMaxNodes || _wChars > _wMaxChars)
        {
            long n = _wNodes, c = _wChars;
            Finish();
            throw new StreamWindowLimitException($"streaming: window exceeds its limit ({n} nodes / {c} characters seen; limits {(_wMaxNodes == long.MaxValue ? "none" : _wMaxNodes.ToString())} / {(_wMaxChars == long.MaxValue ? "none" : _wMaxChars.ToString())})");
        }
    }

    /// <summary>Walks the current element's subtree from the token source into <paramref name="b"/>; the root carries the in-scope
    /// namespaces. Ends with the cursor having no current node (the element's frame is marked consumed).</summary>
    private void WalkElement(IStreamContentSink b)
    {
        var f = Top;
        f.Consumed = true;
        b.StartElement(f.Name);
        Charge(1, 0);
        bool sawDefault = false;
        foreach (var kv in _src.GetNamespacesInScope())
            if (kv.Key != "xml") { b.Namespace(kv.Key, kv.Value); if (kv.Key.Length == 0) sawDefault = true; }
        if (_src.AttributeCount > 0 && _src.MoveToFirstAttribute())
        {
            do
            {
                if (_src.IsNamespaceDeclaration)
                {
                    // xmlns="" undeclares the default namespace: keep it explicit so ancestors above the element cannot leak one in
                    if (!sawDefault && _src.Prefix.Length == 0 && _src.LocalName == "xmlns" && _src.Value.Length == 0) { b.Namespace("", ""); sawDefault = true; }
                    continue;
                }
                string v = _src.Value;
                b.Attribute(new QName(_src.NamespaceUri, _src.LocalName, _src.Prefix), v);
                Charge(1, v.Length);
            } while (_src.MoveToNextAttribute());
            _src.MoveToElement();
        }
        if (f.Empty) { b.EndElement(); _has = false; _gen++; return; }
        int d = 0;
        bool have = false;   // the token after a text run has been read already
        for (; ; )
        {
            if (!have && !_src.Read()) throw new XmlException("Unexpected end of input");
            have = false;
            switch (_src.Kind)
            {
                case StreamTokenKind.StartElement:
                    b.StartElement(new QName(_src.NamespaceUri, _src.LocalName, _src.Prefix));
                    Charge(1, 0);
                    bool empty = _src.IsEmptyElement;
                    if (_src.AttributeCount > 0 && _src.MoveToFirstAttribute())
                    {
                        do
                        {
                            if (_src.Prefix == "xmlns") b.Namespace(_src.LocalName, _src.Value);
                            else if (_src.Prefix.Length == 0 && _src.LocalName == "xmlns") b.Namespace("", _src.Value);
                            else { string v = _src.Value; b.Attribute(new QName(_src.NamespaceUri, _src.LocalName, _src.Prefix), v); Charge(1, v.Length); }
                        } while (_src.MoveToNextAttribute());
                        _src.MoveToElement();
                    }
                    if (empty) b.EndElement(); else d++;
                    break;
                case StreamTokenKind.EndElement:
                    b.EndElement();
                    if (d == 0) goto done;
                    d--;
                    break;
                case StreamTokenKind.Text:
                {
                    // Adjacent text tokens are one text node; with StripWhitespace a whitespace-only node is not there at all.
                    _bufLen = 0;
                    bool more;
                    do { AppendToken(); more = _src.Read(); } while (more && _src.Kind == StreamTokenKind.Text);
                    if (!more) throw new XmlException("Unexpected end of input");
                    have = true;
                    if (_options.StripWhitespace && _buf.AsSpan(0, _bufLen).IndexOfAnyExcept(" \t\r\n") < 0) break;
                    Charge(1, _bufLen);
                    b.Text(new string(_buf, 0, _bufLen));
                    break;
                }
                case StreamTokenKind.Comment: { string v = _src.Value; Charge(1, v.Length); b.Comment(v); break; }
                case StreamTokenKind.ProcessingInstruction: { string v = _src.Value; Charge(1, v.Length); b.ProcessingInstruction(_src.LocalName, v); break; }
            }
        }
    done:
        _pending = true; _has = false; _gen++;
    }

    internal string CurrentValueString(StreamNode n)
    {
        if (!IsCurrent(n)) throw Errors.Stale();
        return n.Kind == NodeKind.Text ? new string(_buf, 0, _bufLen) : _src.Value;
    }

    // ------------------------------------------------------------------ internals

    private void RequireElement()
    {
        if (!_has || _kind != NodeKind.Element) throw Errors.Streamability("attributes/namespaces are only available while positioned on an element");
    }

    private StackFrame Push(NodeKind kind)
    {
        if (_depth == _frames.Length) Array.Resize(ref _frames, _depth * 2);
        var f = _frames[_depth] ??= new StackFrame();
        f.Kind = kind; f.Depth = _depth; f.Empty = false; f.ChildCount = 0; f.ElementCount = 0; f.StateMask = 0;
        f.Position = 0; f.ElementPosition = 0; f.Name = default; f.Consumed = false;
        f.Attrs?.Clear(); f.NsDecls?.Clear();
        _depth++;
        return f;
    }

    private void Pop()
    {
        var f = _frames[--_depth];
        f.Serial++;
    }

    private void Finish()
    {
        while (_depth > 0) Pop();
        _state = State.Done;
        _has = false;
        _pending = false;
        _gen++;
    }

    private void EnterElement()
    {
        var parent = _frames[_depth - 1];
        var f = Push(NodeKind.Element);
        f.Name = new QName(_src.NamespaceUri, _src.LocalName, _src.Prefix);
        f.Empty = _src.IsEmptyElement;
        parent.ChildCount++; parent.ElementCount++;
        f.Position = parent.ChildCount;
        f.ElementPosition = parent.ElementCount;
        f.Seq = _seq++;
        _seq += _src.AttributeCount;
        _gen++;
        f.EnterGen = _gen;
        _kind = NodeKind.Element;
        _has = true;
        _closeCurrent = f.Empty;
        if (_options.TrackAncestors) Snapshot(f);
    }

    private void Snapshot(StackFrame f)
    {
        if (_src.AttributeCount == 0 || !_src.MoveToFirstAttribute()) return;
        do
        {
            if (_src.Prefix == "xmlns") (f.NsDecls ??= []).Add((_src.LocalName, _src.Value));
            else if (_src.Prefix.Length == 0 && _src.LocalName == "xmlns") (f.NsDecls ??= []).Add(("", _src.Value));
            else (f.Attrs ??= []).Add((new QName(_src.NamespaceUri, _src.LocalName, _src.Prefix), _src.Value));
        } while (_src.MoveToNextAttribute());
        _src.MoveToElement();
    }

    private void EnterLeaf(NodeKind kind, QName name)
    {
        var parent = _frames[_depth - 1];
        parent.ChildCount++;
        _leafPos = parent.ChildCount;
        _leafSeq = _seq++;
        _leafName = name;
        _kind = kind;
        _gen++;
        _has = true;
    }

    /// <summary>Reads the text token(s) at the reader position into the pooled buffer, merging adjacent text tokens.
    /// Leaves the reader on the first non-text token (pending). Returns false if the text is dropped.</summary>
    private bool ReadText()
    {
        _bufLen = 0;
        do
        {
            AppendToken();
        } while (_src.Read() && _src.Kind == StreamTokenKind.Text);
        _pending = true;
        if (_depth == 1 || _options.StripWhitespace)
        {
            if (_buf.AsSpan(0, _bufLen).IndexOfAnyExcept(" \t\r\n") < 0) return false;
        }
        if (_bufLen == 0) return false;
        EnterLeaf(NodeKind.Text, default);
        return true;
    }

    private void AppendToken()
    {
        if (!_src.CanReadValueChunk)
        {
            var s = _src.Value;
            Ensure(s.Length);
            s.CopyTo(0, _buf, _bufLen, s.Length);
            _bufLen += s.Length;
            return;
        }
        for (; ; )
        {
            if (_buf.Length - _bufLen < 256) Ensure(256);
            int n = _src.ReadValueChunk(_buf, _bufLen, _buf.Length - _bufLen);
            if (n == 0) break;
            _bufLen += n;
        }
    }

    private void Ensure(int extra)
    {
        if (_bufLen + extra <= _buf.Length) return;
        var nb = ArrayPool<char>.Shared.Rent(Math.Max(_buf.Length * 2, _bufLen + extra));
        Array.Copy(_buf, nb, _bufLen);
        ArrayPool<char>.Shared.Return(_buf, clearArray: true);
        _buf = nb;
    }

    /// <summary>Releases the reader the cursor owns.</summary>
    public void Dispose()
    {
        if (_buf.Length > 0)
        {
            ArrayPool<char>.Shared.Return(_buf, clearArray: true);
            ArrayPool<char>.Shared.Return(_scratch, clearArray: true);
            _buf = [];
            _scratch = [];
        }
        for (int i = 0; i < _frames.Length; i++) if (_frames[i] != null) _frames[i].Serial++;
        _depth = 0; _has = false; _state = State.Done;
        _gen++;
        if (_owns) _src.Dispose();
    }
}

internal static class Errors
{
    public static XPathDynamicException Stale() => new("XTDE3365", "streaming: node no longer available (the cursor has moved past it)");
    public static XPathDynamicException Consumed() => new("XTDE3365", "streaming: the node has already been consumed (a streamed node can be consumed once)");
    public static XPathDynamicException NoCurrent() => new("XTDE3365", "streaming: the cursor has no current node");
    public static XPathDynamicException Streamability(string msg) => new("XTSE3430", "streaming: " + msg);
    public static XPathDynamicException Unsupported(string what) => new("XTSE3430", $"streaming: {what} is not streamable; consume it explicitly or materialize the subtree");
}
