namespace Xslt.XPath.Xdm.Nodes;

/// <summary>Lightweight handle (document + index) onto a node of an <see cref="XdmDocument"/>. Equality is by (document, index).</summary>
public sealed class XdmNode : ItemBase, INode, IEquatable<XdmNode>
{
    private const byte KAttr = (byte)NodeKind.Attribute;

    public XdmDocument Document { get; }
    public int Index { get; }

    internal XdmNode(XdmDocument doc, int index) { Document = doc; Index = index; }

    public NodeKind Kind => (NodeKind)Document.Kind[Index];

    public QName Name
    {
        get
        {
            int n = Document.Name[Index];
            return n < 0 ? default : Document.Names[n];
        }
    }

    public bool HasName => Document.Name[Index] >= 0;

    public string? BaseUri => Document.BaseUri;

    public XdmNode Root => new(Document, 0);

    public INode? Parent
    {
        get
        {
            int p = Document.Parent[Index];
            return p < 0 ? null : new XdmNode(Document, p);
        }
    }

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

    public IAtomicValue TypedValue => Document.Annotations is not null && TypedAtomization.IsAnnotated(this)
        ? TypedAtomization.Single(this)   // schema-annotated element or attribute (opt-in: untyped documents never take this branch)
        : Kind is NodeKind.Comment or NodeKind.ProcessingInstruction
            ? new XsString(StringValue)
            : new XsUntypedAtomic(StringValue);

    /// <summary>The schema type annotation of this node, or null when it is not annotated (untyped: xs:untyped / xs:untypedAtomic).</summary>
    internal Schema.ISchemaType? TypeAnnotation => Document.GetTypeAnnotation(Index);

    /// <summary>True when this element is nilled (xsi:nil="true" validated against a nillable declaration).</summary>
    public bool IsNilled => Document.IsNilled(Index);

    public int CompareDocumentOrder(INode other)
    {
        if (other is NamespaceNode ns) return -ns.CompareDocumentOrder(this);
        if (other is not XdmNode o) throw new NotSupportedException("Cannot order nodes of different implementations");
        if (ReferenceEquals(o.Document, Document)) return Index.CompareTo(o.Index);
        return Document.Id.CompareTo(o.Document.Id);
    }

    public bool IsSameNode(INode other) => other is XdmNode o && ReferenceEquals(o.Document, Document) && o.Index == Index;

    public bool Equals(XdmNode? o) => o is not null && ReferenceEquals(o.Document, Document) && o.Index == Index;
    public override bool Equals(object? o) => o is XdmNode n && Equals(n);
    public override int GetHashCode() => HashCode.Combine(Document.Id, Index);
    public override string ToString() => $"{Kind}#{Index}";

    // ------------------------------------------------------------------ children / attributes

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

    public IEnumerable<INode> Descendants()
    {
        var d = Document;
        int e = d.End[Index];
        for (int j = Index + 1; j < e; j++)
            if (d.Kind[j] != KAttr) yield return new XdmNode(d, j);
    }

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

    public IEnumerable<INode> AncestorsOrSelf()
    {
        yield return this;
        foreach (var n in Ancestors()) yield return n;
    }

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
