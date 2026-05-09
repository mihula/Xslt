namespace Xslt.XPath.Xdm.Nodes;

/// <summary>
/// Immutable XDM tree in struct-of-arrays form. Nodes are numbered in document order:
/// an element is followed by its attributes, then by its children's subtrees. Hence a node's
/// subtree is the index range (i, End[i]) and document order is index order.
/// </summary>
public sealed class XdmDocument
{
    private static int _counter;

    internal readonly byte[] Kind;
    internal readonly int[] Name;       // index into Names (-1 = none)
    internal readonly int[] Parent;     // -1 for root
    internal readonly int[] End;        // exclusive end of the subtree (attributes included)
    internal readonly int[] ValStart;   // text/attr/comment/PI: offset of value; element/document: offset of descendant-text slice
    internal readonly int[] ValLen;
    internal readonly int[] AttrCount;  // elements only
    internal readonly char[] TextChars; // text nodes only, in document order (so element string-values are slices)
    internal readonly char[] MiscChars; // attribute / comment / PI values
    internal readonly QName[] Names;
    internal readonly Dictionary<int, (int Start, int Count)> NsDecls;
    internal readonly List<(string Prefix, string Uri)> NsDeclList;
    /// <summary>Indexes of attribute nodes declared as ID (resp. IDREF/IDREFS) by a DTD; null when the document carries no such type information.</summary>
    internal HashSet<int>? IdAttributes { get; set; }
    internal HashSet<int>? IdRefAttributes { get; set; }
    /// <summary>Elements whose in-scope namespaces do not include those of their parent (inherit-namespaces="no" on the parent constructor); null when there are none.</summary>
    internal HashSet<int>? NoInheritNamespaces { get; set; }
    /// <summary>Elements read from an external entity, by node index: the entity's URI is their base URI (before any xml:base); null when there are none.</summary>
    public IReadOnlyDictionary<int, string>? EntityBaseUris { get; internal set; }

    /// <summary>Creation counter used to order nodes of different trees stably.</summary>
    public int Id { get; }
    public string? BaseUri { get; set; }
    /// <summary>True for a document that has a base URI but was not retrieved from a location (fn:parse-xml): fn:document-uri() is then empty.</summary>
    public bool NoDocumentUri { get; set; }
    public int NodeCount => Kind.Length;
    public XdmNode Root => new(this, 0);

    internal XdmDocument(byte[] kind, int[] name, int[] parent, int[] end, int[] valStart, int[] valLen, int[] attrCount,
        char[] textChars, char[] miscChars, QName[] names,
        Dictionary<int, (int, int)> nsDecls, List<(string, string)> nsDeclList, string? baseUri)
    {
        Kind = kind; Name = name; Parent = parent; End = end; ValStart = valStart; ValLen = valLen; AttrCount = attrCount;
        TextChars = textChars; MiscChars = miscChars; Names = names; NsDecls = nsDecls; NsDeclList = nsDeclList;
        BaseUri = baseUri;
        Id = Interlocked.Increment(ref _counter);
    }

    public XdmNode GetNode(int index) => new(this, index);
}
