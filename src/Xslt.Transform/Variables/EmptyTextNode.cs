using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.Transform.Variables;

/// <summary>
/// A zero-length text node. XSLT 2.0 requires <c>xsl:text/</c> and <c>xsl:value-of select="''"</c> to return one when a sequence
/// constructor evaluates to a sequence, but the XDM tree builder never stores empty text, so this node lives outside any tree
/// (no parent, no children). It disappears as soon as it is added to element content, like any zero-length text node.
/// </summary>
internal sealed class EmptyTextNode : ItemBase, INode
{
    private static long _counter;
    private readonly long _id = Interlocked.Increment(ref _counter);

    public NodeKind Kind => NodeKind.Text;
    public QName Name => default;
    public bool HasName => false;
    public INode? Parent => null;
    public IEnumerable<INode> Children => [];
    public IEnumerable<INode> Attributes => [];
    public override string StringValue => "";
    public IAtomicValue TypedValue => new XsUntypedAtomic("");

    // Not in any tree: ordered by creation among its own kind, and after every real node.
    public int CompareDocumentOrder(INode other) => other is EmptyTextNode o ? _id.CompareTo(o._id) : 1;

    public bool IsSameNode(INode other) => ReferenceEquals(this, other);
}
