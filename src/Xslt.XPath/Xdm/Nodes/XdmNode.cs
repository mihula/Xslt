using Xslt.XPath.Xdm.Nodes;
using Xslt.XPath.Xdm;
using Xslt.XPath;
namespace Xslt.Xdm;

/// <summary>Lightweight handle (document + index) onto a node of an <see cref="XdmDocument"/>. Equality is by (document, index).</summary>
public sealed class XdmNode : ItemBase, INode, IEquatable<XdmNode>
{
    private const byte KAttr = (byte)NodeKind.Attribute;

    /// <summary>The tree the node is in.</summary>
    public XdmDocument Document { get; }
    /// <summary>The position of the node in document order within <see cref="Document"/>.</summary>
    public int Index { get; }

    internal XdmNode(XdmDocument doc, int index) { Document = doc; Index = index; }

    /// <inheritdoc/>
    public NodeKind Kind => (NodeKind)Document.Kind[Index];

    /// <inheritdoc/>
    public QName Name
    {
        get
        {
            int n = Document.Name[Index];
            return n < 0 ? default : Document.Names[n];
        }
    }

    /// <inheritdoc/>
    public bool HasName => Document.Name[Index] >= 0;

    /// <summary>The base URI of the document the node is in; null when unknown.</summary>
    public string? BaseUri => Document.BaseUri;

    /// <summary>The root of the tree the node is in.</summary>
    public XdmNode Root => new(Document, 0);

    /// <inheritdoc/>
    public INode? Parent
    {
        get
        {
            int p = Document.Parent[Index];
            return p < 0 ? null : new XdmNode(Document, p);
        }
    }

    /// <inheritdoc/>
    public override string StringValue
    {
        get
        {
            var d = Document;
            int i = Index;
            return (NodeKind)d.Kind[i] switch
            {
                NodeKind.Document or NodeKind.Element => new string(d.TextChars, d.ValStart[i], d.ValLen[i]),
                NodeKind.Text => new string(d.TextChars, d.ValStart[i], d.ValLen[i]),
                _ => new string(d.MiscChars, d.ValStart[i], d.ValLen[i]),
            };
        }
    }

    /// <inheritdoc/>
    public IAtomicValue TypedValue => Document.Annotations is not null && TypedAtomization.IsAnnotated(this)
        ? TypedAtomization.Single(this)   // schema-annotated element or attribute (opt-in: untyped documents never take this branch)
        : Kind is NodeKind.Comment or NodeKind.ProcessingInstruction
            ? new XsString(StringValue)
            : new XsUntypedAtomic(StringValue);

    /// <summary>The schema type annotation of this node, or null when it is not annotated (untyped: xs:untyped / xs:untypedAtomic).</summary>
    internal XPath.Schema.ISchemaType? TypeAnnotation => Document.GetTypeAnnotation(Index);

    /// <summary>True when this element is nilled (xsi:nil="true" validated against a nillable declaration).</summary>
    public bool IsNilled => Document.IsNilled(Index);

    /// <inheritdoc/>
    public int CompareDocumentOrder(INode other)
    {
        if (other is NamespaceNode ns) return -ns.CompareDocumentOrder(this);
        if (other is not XdmNode o) throw new NotSupportedException("Cannot order nodes of different implementations");
        if (ReferenceEquals(o.Document, Document)) return Index.CompareTo(o.Index);
        return Document.Id.CompareTo(o.Document.Id);
    }

    /// <inheritdoc/>
    public bool IsSameNode(INode other) => other is XdmNode o && ReferenceEquals(o.Document, Document) && o.Index == Index;

    /// <summary>True when both are the same node of the same tree.</summary>
    public bool Equals(XdmNode? o) => o is not null && ReferenceEquals(o.Document, Document) && o.Index == Index;
    /// <inheritdoc/>
    public override bool Equals(object? o) => o is XdmNode n && Equals(n);
    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Document.Id, Index);
    /// <inheritdoc/>
    public override string ToString() => $"{Kind}#{Index}";

    // ------------------------------------------------------------------ children / attributes

    /// <inheritdoc/>
    public IEnumerable<INode> Children
    {
        get
        {
            var d = Document;
            if (d.Kind[Index] > (byte)NodeKind.Element) yield break; // Document=0, Element=1
            int e = d.End[Index];
            int j = Index + 1 + (d.Kind[Index] == (byte)NodeKind.Element ? d.AttrCount[Index] : 0);
            while (j < e)
            {
                yield return new XdmNode(d, j);
                j = d.End[j];
            }
        }
    }

    /// <inheritdoc/>
    public IEnumerable<INode> Attributes
    {
        get
        {
            var d = Document;
            if (d.Kind[Index] != (byte)NodeKind.Element) yield break;
            int c = d.AttrCount[Index];
            for (int k = 1; k <= c; k++) yield return new XdmNode(d, Index + k);
        }
    }

    // ------------------------------------------------------------------ axes (axis order)

    /// <summary>The descendants in document order (without attributes and without the node itself).</summary>
    public IEnumerable<INode> Descendants()
    {
        var d = Document;
        int e = d.End[Index];
        for (int j = Index + 1; j < e; j++)
            if (d.Kind[j] != KAttr) yield return new XdmNode(d, j);
    }

    /// <summary>The node followed by its descendants in document order.</summary>
    public IEnumerable<INode> DescendantsOrSelf()
    {
        yield return this;
        foreach (var n in Descendants()) yield return n;
    }

    /// <summary>Nearest ancestor first.</summary>
    public IEnumerable<INode> Ancestors()
    {
        var d = Document;
        for (int p = d.Parent[Index]; p >= 0; p = d.Parent[p]) yield return new XdmNode(d, p);
    }

    /// <summary>The node followed by its ancestors, nearest first.</summary>
    public IEnumerable<INode> AncestorsOrSelf()
    {
        yield return this;
        foreach (var n in Ancestors()) yield return n;
    }

    /// <summary>The following siblings in document order.</summary>
    public IEnumerable<INode> FollowingSiblings()
    {
        var d = Document;
        int p = d.Parent[Index];
        if (p < 0 || d.Kind[Index] == KAttr) yield break;
        int pe = d.End[p];
        for (int j = d.End[Index]; j < pe; j = d.End[j]) yield return new XdmNode(d, j);
    }

    /// <summary>Nearest sibling first (reverse document order).</summary>
    public IEnumerable<INode> PrecedingSiblings()
    {
        var d = Document;
        int p = d.Parent[Index];
        if (p < 0 || d.Kind[Index] == KAttr) yield break;
        int j = Index;
        while (j - 1 != p)
        {
            int x = j - 1;
            while (d.Parent[x] != p) x = d.Parent[x];
            if (d.Kind[x] == KAttr) yield break;
            yield return new XdmNode(d, x);
            j = x;
        }
    }

    /// <summary>The nodes after this one in document order that are not descendants (the <c>following</c> axis).</summary>
    public IEnumerable<INode> Following()
    {
        var d = Document;
        int start = d.Kind[Index] == KAttr ? Index + 1 : d.End[Index];
        int n = d.Kind.Length;
        for (int j = start; j < n; j++)
            if (d.Kind[j] != KAttr) yield return new XdmNode(d, j);
    }

    /// <summary>Reverse document order, ancestors and attributes excluded.</summary>
    public IEnumerable<INode> Preceding()
    {
        var d = Document;
        int i = Index;
        for (int j = i - 1; j >= 0; j--)
        {
            if (d.Kind[j] == KAttr || d.End[j] > i) continue;
            yield return new XdmNode(d, j);
        }
    }

    // ------------------------------------------------------------------ namespaces

    /// <summary>True when this element was constructed with inherit-namespaces="no" (copy-namespaces no-inherit): the namespaces of its ancestors are not in scope.</summary>
    internal bool IsNoInheritRoot => Document.NoInheritNamespaces != null && Document.NoInheritNamespaces.Contains(Index);

    /// <summary>In-scope namespaces of an element (including the implicit xml prefix). Empty for other kinds.</summary>
    public IEnumerable<(string prefix, string uri)> InScopeNamespaces()
    {
        var d = Document;
        if (d.Kind[Index] != (byte)NodeKind.Element) yield break;
        var seen = new HashSet<string>();
        HashSet<string>? hidden = null;
        for (int e = Index; e >= 0; e = d.Parent[e])
        {
            if (d.Kind[e] != (byte)NodeKind.Element) continue;
            if (d.NsDecls.TryGetValue(e, out var r))
            {
                for (int k = r.Start; k < r.Start + r.Count; k++)
                {
                    var (prefix, uri) = d.NsDeclList[k];
                    if (hidden != null && hidden.Contains(prefix)) continue;
                    if (!seen.Add(prefix)) continue;
                    if (uri.Length == 0) continue; // undeclaration
                    yield return (prefix, uri);
                }
            }
            if (d.HiddenNamespaces != null && d.HiddenNamespaces.TryGetValue(e, out var hp)) (hidden ??= []).UnionWith(hp);
            if (d.NoInheritNamespaces != null && d.NoInheritNamespaces.Contains(e)) break;   // inherit-namespaces="no" on the parent: nothing above this element is in scope
        }
        if (seen.Add("xml")) yield return ("xml", "http://www.w3.org/XML/1998/namespace");
    }
}
