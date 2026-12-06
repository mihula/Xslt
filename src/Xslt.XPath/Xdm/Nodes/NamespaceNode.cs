using Xslt.XPath.Xdm;
using Xslt.XPath;

namespace Xslt.Xdm;

/// <summary>
/// A namespace node, produced only by the (optional, deprecated in XPath 2.0) <c>namespace::</c> axis. The document tree does
/// not store namespace nodes; one is materialised on demand for an (element, prefix) pair. Identity is that pair, so the same
/// prefix on two different elements yields two different nodes. Name: Local = prefix (empty for the default namespace, which
/// has no name); string value = namespace URI. Document order: after its element, before the element's attributes and
/// children, and among the element's namespace nodes by ordinal prefix.
/// </summary>
public sealed class NamespaceNode : ItemBase, INode, IEquatable<NamespaceNode>
{
    /// <summary>The element the namespace node belongs to.</summary>
    public XdmNode Element { get; }
    /// <summary>The prefix; empty for the default namespace.</summary>
    public string Prefix { get; }
    /// <summary>The namespace URI; this is also the string value.</summary>
    public string Uri { get; }

    private bool _parentless;

    internal NamespaceNode(XdmNode element, string prefix, string uri) { Element = element; Prefix = prefix; Uri = uri; }

    /// <summary>
    /// A namespace node without a parent (XQuery <c>namespace p { "uri" }</c>). The tree does not store namespace nodes, so it is materialised on
    /// a private scratch element that stays reachable through <see cref="Element"/> but is not reported as the parent.
    /// </summary>
    internal static NamespaceNode CreateParentless(string prefix, string uri)
    {
        var b = new XdmTreeBuilder(null, new XdmTreeBuilderOptions { StandaloneRoot = true });
        // A default namespace declaration cannot sit on an element in no namespace, so the scratch element takes that namespace.
        b.StartElement(new QName(prefix.Length == 0 ? uri : "", "scratch"));
        b.Namespace(prefix, uri);
        b.EndElement();
        var element = b.Complete().Root;
        foreach (var n in Of(element))
            if (n is NamespaceNode ns && ns.Prefix == prefix) { ns._parentless = true; return ns; }
        throw new InvalidOperationException("Cannot materialise a namespace node");
    }

    /// <inheritdoc/>
    public NodeKind Kind => NodeKind.Namespace;
    /// <inheritdoc/>
    public QName Name => new("", Prefix);
    /// <inheritdoc/>
    public bool HasName => Prefix.Length > 0;
    /// <inheritdoc/>
    public INode? Parent => _parentless ? null : Element;
    /// <inheritdoc/>
    public IEnumerable<INode> Children => [];
    /// <inheritdoc/>
    public IEnumerable<INode> Attributes => [];
    /// <inheritdoc/>
    public override string StringValue => Uri;
    /// <inheritdoc/>
    public IAtomicValue TypedValue => new XsString(Uri);

    /// <summary>The namespace nodes of <paramref name="element"/> in document order (ordinal prefix order).</summary>
    internal static IEnumerable<INode> Of(XdmNode element) =>
        element.InScopeNamespaces()
            .OrderBy(static ns => ns.prefix, StringComparer.Ordinal)
            .Select(ns => (INode)new NamespaceNode(element, ns.prefix, ns.uri));

    /// <inheritdoc/>
    public int CompareDocumentOrder(INode other)
    {
        if (other is NamespaceNode o)
        {
            int c = Element.CompareDocumentOrder(o.Element);
            return c != 0 ? c : string.CompareOrdinal(Prefix, o.Prefix);
        }
        if (other is not XdmNode x) throw new NotSupportedException("Cannot order nodes of different implementations");
        if (!ReferenceEquals(x.Document, Element.Document)) return Element.Document.Id.CompareTo(x.Document.Id);
        // Attributes and descendants of the element have larger indexes; the element itself and everything before it come first.
        return x.Index <= Element.Index ? 1 : -1;
    }

    /// <inheritdoc/>
    public bool IsSameNode(INode other) => other is NamespaceNode o && Element.Equals(o.Element) && o.Prefix == Prefix;
    /// <summary>True when both are the same namespace node (same element and prefix).</summary>
    public bool Equals(NamespaceNode? o) => o is not null && IsSameNode(o);
    /// <inheritdoc/>
    public override bool Equals(object? o) => o is NamespaceNode n && Equals(n);
    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Element, Prefix);
    /// <inheritdoc/>
    public override string ToString() => $"Namespace({Prefix}={Uri})";
}
