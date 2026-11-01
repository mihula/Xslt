using System.Collections;
using Xslt.XPath.Schema;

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
    /// <summary>Elements (by index) for which some namespace prefixes of their ancestors are not in scope (a direct child constructor does not inherit the namespaces its parent merely uses in its names); null when there are none.</summary>
    internal Dictionary<int, string[]>? HiddenNamespaces { get; set; }
    /// <summary>Elements read from an external entity, by node index: the entity's URI is their base URI (before any xml:base); null when there are none.</summary>
    public IReadOnlyDictionary<int, string>? EntityBaseUris { get; internal set; }

    /// <summary>
    /// Schema type annotations (see <see cref="XdmAnnotations"/>): one reference that is null for every document built without a schema, so
    /// untyped documents pay eight bytes and no per-node storage; the builder only creates it when the first annotated node is added.
    /// </summary>
    internal XdmAnnotations? Annotations { get; set; }
    /// <summary>True when any node carries a schema type annotation.</summary>
    public bool HasTypeAnnotations => Annotations != null;
    /// <summary>The schema type of a node, or null when it is not annotated (untyped).</summary>
    internal ISchemaType? GetTypeAnnotation(int index) => Annotations is { } a ? a.Types[a.Ids[index]] : null;
    /// <summary>True when the element is nilled.</summary>
    public bool IsNilled(int index) => Annotations?.Nilled is { } n && n[index];

    /// <summary>Creation counter used to order nodes of different trees stably.</summary>
    public int Id { get; }
    /// <summary>The base URI of the document node; null when unknown.</summary>
    public string? BaseUri { get; set; }
    /// <summary>True for a document that has a base URI but was not retrieved from a location (fn:parse-xml): fn:document-uri() is then empty.</summary>
    public bool NoDocumentUri { get; set; }
    /// <summary>The number of nodes in the tree.</summary>
    public int NodeCount => Kind.Length;
    /// <summary>The document node (or the standalone root when the tree was built with <see cref="XdmTreeBuilderOptions.StandaloneRoot"/>).</summary>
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

    /// <summary>The node with the given index in document order.</summary>
    public XdmNode GetNode(int index) => new(this, index);

    /// <summary>A document that shares this document's immutable node arrays but carries no schema type annotations (<c>input-type-annotations="strip"</c>); the node indexes are the same.</summary>
    internal XdmDocument WithoutAnnotations() => new(Kind, Name, Parent, End, ValStart, ValLen, AttrCount, TextChars, MiscChars, Names, NsDecls, NsDeclList, BaseUri)
    {
        IdAttributes = IdAttributes, IdRefAttributes = IdRefAttributes, NoInheritNamespaces = NoInheritNamespaces, HiddenNamespaces = HiddenNamespaces, EntityBaseUris = EntityBaseUris, NoDocumentUri = NoDocumentUri,
    };
}

/// <summary>
/// Annotation storage of a validated <see cref="XdmDocument"/>: <see cref="Ids"/> has one entry per node, an index into <see cref="Types"/>
/// where 0 (a null type) means not annotated (xs:untyped for elements, xs:untypedAtomic for attributes), so a zero-initialised array is the untyped state.
/// </summary>
internal sealed class XdmAnnotations(int[] ids, ISchemaType?[] types, BitArray? nilled)
{
    public readonly int[] Ids = ids;
    /// <summary>The distinct annotation types; entry 0 is null.</summary>
    public readonly ISchemaType?[] Types = types;
    /// <summary>Nilled elements (xsi:nil true) by node index; null when none.</summary>
    public readonly BitArray? Nilled = nilled;
}
