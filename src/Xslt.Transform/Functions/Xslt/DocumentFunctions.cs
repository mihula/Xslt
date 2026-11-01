using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Functions;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;
using Xslt.XPath;

namespace Xslt.Transform.Functions.Defined;

internal static partial class XsltFunctionSet
{
    private const string XmlNamespace = "http://www.w3.org/XML/1998/namespace";
    private static readonly Regex AbsoluteUriRegex = new("^[A-Za-z][A-Za-z0-9+.-]*:", RegexOptions.CultureInvariant);

    private static void RegisterBaseUri(FunctionLibrary l)
    {
        // fn:base-uri with the xml:base rules of the XDM: the XPath library only knows the base URI of the document.
        l.RegisterFn("base-uri", 0, 1, static (c, a) =>
        {
            INode? n;
            if (a.Length == 1)
            {
                if (a[0].Count == 0) return Seq.Empty;
                n = a[0].Count == 1 && a[0][0] is INode an ? an : throw TypeError("fn:base-uri", "the argument must be a single node");
            }
            else
            {
                if (c.ContextItem == null) throw new XPathDynamicException("XPDY0002", "fn:base-uri: the context item is absent");
                n = c.ContextItem as INode ?? throw TypeError("fn:base-uri", "the context item is not a node");
            }
            return NodeBaseUri(n) is { } uri ? XsAnyUri.Of(uri) : Seq.Empty;
        });
    }

    /// <summary>
    /// The base URI of a node: the document's base URI, adjusted down the tree by <c>xml:base</c> attributes on elements.
    /// Namespace nodes have none; every other node takes its parent's.
    /// </summary>
    internal static string? NodeBaseUri(INode node)
    {
        switch (node.Kind)
        {
            case NodeKind.Namespace:
                return null;
            case NodeKind.Document:
                return RootBaseUri(node);
            case NodeKind.Element:
            {
                string? parentBase = node.Parent is { } p ? NodeBaseUri(p) : RootBaseUri(node);
                if (node is XdmNode { Document.EntityBaseUris: { } entityBases } ex && entityBases.TryGetValue(ex.Index, out var entityBase)) parentBase = entityBase;
                foreach (var attr in node.Attributes)
                {
                    if (attr.Name.Local == "base" && attr.Name.Namespace == XmlNamespace)
                        return ResolveAgainst(attr.StringValue.Trim(' ', '\t', '\r', '\n'), parentBase);
                }
                return parentBase;
            }
            default:
                if (node is XdmNode { Kind: NodeKind.ProcessingInstruction, Document.EntityBaseUris: { } piBases } pi && piBases.TryGetValue(pi.Index, out var piBase)) return piBase;
                return node.Parent is { } parent ? NodeBaseUri(parent) : RootBaseUri(node);
        }
    }

    /// <summary>
    /// Base URI overrides of standalone trees made by copying a parentless element: a copy keeps the base URI of the original, while
    /// the XDM stores one base URI per document. Weak, so trees are collected normally.
    /// </summary>
    private static readonly ConditionalWeakTable<XdmDocument, string> BaseUriOverrides = new();

    /// <summary>Gives the standalone tree <paramref name="copy"/> (a copy of <paramref name="original"/> with no parent) the base URI of the original.</summary>
    /// <param name="copy">The standalone copy.</param>
    /// <param name="original">The node that was copied.</param>
    /// <param name="deep">A deep copy also copies an <c>xml:base</c> attribute of the element; that attribute then resolves against the base URI of the tree under construction, so no override is needed.</param>
    internal static void CopyBaseUri(XdmDocument copy, INode original, bool deep)
    {
        if (deep && original.Attributes.Any(a => a.Name.Local == "base" && a.Name.Namespace == XmlNamespace)) return;
        if (NodeBaseUri(original) is { } uri) BaseUriOverrides.AddOrUpdate(copy, uri);
    }

    private static string? RootBaseUri(INode node) =>
        node is XdmNode x ? (BaseUriOverrides.TryGetValue(x.Document, out var o) ? o : x.BaseUri) : null;

    private static string ResolveAgainst(string relative, string? baseUri) =>
        baseUri == null ? relative : BaseUris.TryResolve(baseUri, relative) ?? relative;

    /// <summary>
    /// fn:document-uri: the URI a document was loaded from. Trees built by the transformation (temporary trees carry the base
    /// URI of the instruction that built them) have none.
    /// </summary>
    private static void RegisterDocumentUri(FunctionLibrary l)
    {
        l.RegisterFn("document-uri", 1, 1, static (_, a) =>
        {
            if (a[0].Count == 0) return Seq.Empty;
            if (a[0].Count > 1 || a[0][0] is not INode n) throw TypeError("fn:document-uri", "the argument must be a single node");
            return n is XdmNode { Kind: NodeKind.Document } d && d.BaseUri is { } u && !ConstructedTrees.IsConstructed(d.Document) ? XsAnyUri.Of(u) : Seq.Empty;
        });
    }

    // ---------------------------------------------------------------- document()

    private static void RegisterDocument(FunctionLibrary l)
    {
        l.RegisterFn("document", 1, 2, static (c, a) => Document(c, a));
    }

    /// <summary>
    /// <c>document($uris, $base-node?)</c> (XSLT 2.0 section 16.1): each URI is resolved, its fragment identifier removed, the
    /// document fetched like <c>fn:doc</c> (through the transformation's document resolver, so identity is stable per URI and
    /// strip-space applies); a fragment selects the element with that ID. Failures are recovered from (XTRE1160): the URI
    /// contributes no nodes. The result is in document order without duplicates.
    /// </summary>
    private static ISequence Document(DynamicContext c, ISequence[] a)
    {
        const string fn = "document";
        string? explicitBase = null;
        bool hasExplicitBase = false;
        if (a.Length == 2)
        {
            if (a[1].Count != 1 || a[1][0] is not INode baseNode) throw TypeError(fn, "the second argument must be a single node");
            explicitBase = NodeBaseUri(baseNode);
            hasExplicitBase = true;
        }

        var nodes = new List<INode>();
        foreach (var item in a[0])
        {
            if (item is INode node)
            {
                var atoms = Atomics.AtomizeItem(node);
                AddDocument(c, nodes, atoms is IAtomicValue ? AtomicString(atoms, fn) : throw TypeError(fn, "cannot atomize the node"),
                    hasExplicitBase ? explicitBase : NodeBaseUri(node));
            }
            else
            {
                AddDocument(c, nodes, AtomicString(item, fn), hasExplicitBase ? explicitBase : c.Static.BaseUri);
            }
        }

        if (nodes.Count == 0) return Seq.Empty;
        nodes.Sort(static (x, y) => x.CompareDocumentOrder(y));
        var result = new List<IItem>(nodes.Count);
        foreach (var n in nodes)
            if (result.Count == 0 || !((INode)result[^1]).IsSameNode(n)) result.Add(n);
        return Seq.Of(result);
    }

    /// <summary>Percent-encodes characters that are not allowed in a URI reference (spaces, non-ASCII, ...): the value is cast to xs:anyURI, which accepts them.</summary>
    private static string EscapeUri(string s)
    {
        StringBuilder? sb = null;
        for (int i = 0; i < s.Length; i++)
        {
            char ch = s[i];
            bool bad = ch <= 0x20 || ch >= 0x7F || "\"<>\\^`{|}".Contains(ch);
            if (!bad) { sb?.Append(ch); continue; }
            sb ??= new StringBuilder(s, 0, i, s.Length + 8);
            int len = char.IsHighSurrogate(ch) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1]) ? 2 : 1;
            foreach (byte b in Encoding.UTF8.GetBytes(s.Substring(i, len))) sb.Append('%').Append(b.ToString("X2", System.Globalization.CultureInfo.InvariantCulture));
            i += len - 1;
        }
        return sb?.ToString() ?? s;
    }

    private static void AddDocument(DynamicContext c, List<INode> nodes, string uri, string? baseUri)
    {
        uri = EscapeUri(uri);
        string absolute = uri;
        // XSLT 3.0: a relative reference with no base URI to resolve it against is a dynamic error (XTDE1162).
        if (string.IsNullOrEmpty(baseUri) && !AbsoluteUriRegex.IsMatch(uri) && uri.Length > 0 && Holder(c).Run.Model.ProcessorVersion == XsltProcessorVersion.Xslt30)
            throw new XPathDynamicException("XTDE1162", $"document(): no base URI is available to resolve the relative reference '{uri}'");
        if (!AbsoluteUriRegex.IsMatch(uri) && baseUri != null)
        {
            try { absolute = CallLibrary(c, "resolve-uri", XsString.Of(uri), XsString.Of(baseUri)).FirstOrDefault()?.StringValue ?? uri; }
            catch (XPathDynamicException) { return; } // invalid URI or base: recover (XTRE1160)
        }

        int hash = absolute.IndexOf('#');
        string location = hash < 0 ? absolute : absolute[..hash];
        string fragment = hash < 0 ? "" : absolute[(hash + 1)..];

        // A fragment identifier of an XML document is an ID, so it must be an NCName: XTRE1160 (recoverable) in XSLT 2.0 mode, XTDE1160 in 3.0 mode.
        // (An NCName fragment that selects no element returns nothing.)
        if (fragment.Length > 0 && !IsNcName(fragment))
            throw new XPathDynamicException(Holder(c).Run.Model.ProcessorVersion == XsltProcessorVersion.Xslt30 ? "XTDE1160" : "XTRE1160", $"document(): the fragment identifier '{fragment}' is not an NCName");

        ISequence loaded;
        try { loaded = CallLibrary(c, "doc", XsString.Of(location)); }
        catch (XPathDynamicException e) when (e.ErrorCode is "FODC0002" or "FODC0005" or "FODC0006") { return; } // XTRE1160: recover
        if (loaded.Count != 1 || loaded[0] is not INode doc) return;

        if (fragment.Length == 0) { nodes.Add(doc); return; }
        // A fragment identifier selects the element with that ID in the document.
        foreach (var found in CallLibrary(c, "id", XsString.Of(fragment), doc))
            if (found is INode n) nodes.Add(n);
    }
}
