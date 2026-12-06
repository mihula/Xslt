using Xslt.XPath.Ast;
using Xslt.XPath.Xdm.Streaming;
using Xslt.XPath.Xdm;
using Xslt.XPath;

namespace Xslt.Xdm;

/// <summary>
/// Lightweight handle onto a node of a <see cref="StreamingCursor"/>. See the design notes in StreamingCursor.cs for
/// the validity rules: text/comment/PI handles die when the cursor moves; element/document handles live while the
/// element is open; attribute handles live while their owner is open. Every member except identity operations
/// (<see cref="CompareDocumentOrder"/>, <see cref="IsSameNode"/>, <see cref="IsAlive"/>, <see cref="Kind"/>) throws
/// XPathDynamicException XTDE3365 on a dead handle.
/// </summary>
public sealed class StreamNode : ItemBase, INode, IEquatable<StreamNode>
{
    internal readonly StreamingCursor Cursor;
    internal readonly StackFrame Frame;   // element/document: own frame; other kinds: parent (owner) frame
    internal readonly int FrameSerial;
    internal readonly int Gen;
    private readonly QName _name;
    private readonly long _seq;
    private readonly int _position;
    private readonly string? _value;

    internal StreamNode(StreamingCursor cursor, NodeKind kind, QName name, long seq, int gen, StackFrame frame, int serial, int position, string? value)
    {
        Cursor = cursor; Kind = kind; _name = name; _seq = seq; Gen = gen; Frame = frame; FrameSerial = serial; _position = position; _value = value;
    }

    /// <summary>The node kind.</summary>
    public NodeKind Kind { get; }

    /// <summary>Global document-order sequence number (unique per cursor).</summary>
    public long SequenceNumber => _seq;

    /// <summary>False once the cursor has moved past the node: its members then throw.</summary>
    public bool IsAlive => Frame.Serial == FrameSerial
        && (Kind is NodeKind.Document or NodeKind.Element or NodeKind.Attribute || Cursor.Generation == Gen && Cursor.HasCurrent);

    internal void EnsureAlive() { if (!IsAlive) throw Errors.Stale(); }

    /// <summary>True if this is the node the cursor is positioned on right now.</summary>
    public bool IsCurrentNode => Cursor.IsCurrent(this);

    /// <summary>The node name; throws when the node is no longer alive.</summary>
    public QName Name { get { EnsureAlive(); return _name; } }
    /// <summary>True for elements, attributes and processing instructions.</summary>
    public bool HasName { get { EnsureAlive(); return Kind is NodeKind.Element or NodeKind.Attribute or NodeKind.ProcessingInstruction; } }

    /// <summary>1-based position among all siblings at the time the node was reached (0 for attributes).</summary>
    public int Position { get { EnsureAlive(); return _position; } }

    /// <summary>The depth of the node below the document node.</summary>
    public int Depth
    {
        get
        {
            EnsureAlive();
            return Kind is NodeKind.Document or NodeKind.Element ? Frame.Depth : Frame.Depth + 1;
        }
    }

    /// <inheritdoc/>
    public INode? Parent => ParentHandle();

    internal StreamNode? ParentHandle()
    {
        EnsureAlive();
        switch (Kind)
        {
            case NodeKind.Document: return null;
            case NodeKind.Element: return Cursor.HandleFor(Cursor.FrameAt(Frame.Depth - 1));
            default: return Cursor.HandleFor(Frame);
        }
    }

    internal StackFrame ParentFrame => Kind == NodeKind.Element ? Cursor.FrameAt(Frame.Depth - 1) : Frame;

    /// <inheritdoc/>
    public override string StringValue
    {
        get
        {
            EnsureAlive();
            switch (Kind)
            {
                case NodeKind.Attribute: return _value!;
                case NodeKind.Text:
                case NodeKind.Comment:
                case NodeKind.ProcessingInstruction:
                    return Cursor.CurrentValueString(this);
                default:
                    throw Errors.Unsupported("the string value of an element or document node (it would consume the subtree and invalidate later nodes; use StreamingCursor.ConsumeStringValue() or Materialize())");
            }
        }
    }

    /// <inheritdoc/>
    public IAtomicValue TypedValue => Kind is NodeKind.Comment or NodeKind.ProcessingInstruction
        ? new XsString(StringValue)
        : new XsUntypedAtomic(StringValue);

    /// <summary>Forward-only; only while this node is the current node, and invalidates what it walks past.</summary>
    public IEnumerable<INode> Children => StreamAxes.Child(this);

    /// <summary>Only while this element is the current node.</summary>
    public IEnumerable<INode> Attributes => StreamAxes.Attribute(this);

    internal IEnumerable<INode> Select(Axis axis) => StreamAxes.Select(this, axis);

    /// <summary>Bounded materialization of just this node's subtree (requires <see cref="StreamingOptions.SubtreeBuffering"/>).
    /// Consumes the subtree from the stream; the returned document contains the element as its only child.</summary>
    public XdmDocument Materialize() => Cursor.Materialize(this);

    /// <summary>True when this element handle's subtree was already consumed (Consume*, Materialize*, CopyTo); such a handle cannot be consumed again.</summary>
    public bool IsConsumed => Frame.Serial == FrameSerial && Kind is NodeKind.Document or NodeKind.Element && Frame.Consumed;

    /// <summary>Throws XTDE3365 unless this handle is the cursor's current node and not yet consumed.</summary>
    public void RequireCurrent() { EnsureAlive(); Cursor.RequireCurrent(this); }

    /// <summary>Bounded window (subtree plus ancestor skeleton); see <see cref="StreamingCursor.MaterializeWindow"/>. Consumes the node.</summary>
    internal StreamWindow MaterializeWindow(StreamWindowOptions? options = null) { RequireCurrent(); return Cursor.MaterializeWindow(options); }

    /// <summary>Streams this node to a sink without building a tree (consumes an element).</summary>
    internal void CopyTo(IStreamContentSink sink) { RequireCurrent(); Cursor.CopyCurrentTo(sink); }

    /// <summary>Consumes this element and returns its string value.</summary>
    public string ConsumeStringValue() { RequireCurrent(); return Cursor.ConsumeStringValue(); }

    /// <summary>Consumes this element and pushes its string value to a sink.</summary>
    internal void ConsumeStringValueTo(IStreamContentSink sink) { RequireCurrent(); Cursor.ConsumeStringValueTo(sink); }

    /// <inheritdoc/>
    public int CompareDocumentOrder(INode other)
    {
        if (other is not StreamNode o) throw new NotSupportedException("Cannot order nodes of different implementations");
        return ReferenceEquals(o.Cursor, Cursor) ? _seq.CompareTo(o._seq) : Cursor.Id.CompareTo(o.Cursor.Id);
    }

    /// <inheritdoc/>
    public bool IsSameNode(INode other) => other is StreamNode o && ReferenceEquals(o.Cursor, Cursor) && o._seq == _seq && o.Kind == Kind;
    /// <summary>True when both are the same node of the same cursor.</summary>
    public bool Equals(StreamNode? o) => o is not null && IsSameNode(o);
    /// <inheritdoc/>
    public override bool Equals(object? o) => o is StreamNode n && Equals(n);
    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Cursor.Id, _seq);
    /// <inheritdoc/>
    public override string ToString() => $"{Kind}@{_seq}";
}
