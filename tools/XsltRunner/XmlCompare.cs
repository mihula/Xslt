using System.Text;
using System.Xml;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace XsltRunner;

/// <summary>Canonical-ish XML form used by <c>assert-xml</c>: attributes sorted, text and attribute escaping fixed, no insignificant differences.</summary>
public static class XmlCompare
{
    /// <summary>
    /// Appends the canonical form of a node. With <paramref name="ignorePrefixes"/> names are compared by expanded name and namespace
    /// declarations are dropped (assert-xml ignore-prefixes="true"); otherwise prefixes and the in-scope namespaces of every element take part
    /// (a namespace declaration is written where the in-scope set differs from the parent's, as in C14N).
    /// </summary>
    /// <summary>
    /// When set (per thread), whitespace-only text nodes between the children of an element that has element children are left out of the
    /// canonical form. The reference test driver does not treat such whitespace as significant: some expected results are indented (as-1303) and
    /// some are written without whitespace although the source has it (use-package-170).
    /// </summary>
    [ThreadStatic] public static bool IgnoreInterElementWhitespace;

    public static void Canon(INode n, StringBuilder sb, bool ignorePrefixes) => Canon(n, sb, ignorePrefixes, new Dictionary<string, string>());

    private static void Canon(INode n, StringBuilder sb, bool ignorePrefixes, Dictionary<string, string> parentNs)
    {
        switch (n.Kind)
        {
            case NodeKind.Document:
            {
                // The catalog schema compares canonical forms of the parsed expected XML and of the result. A fragment that is a well-formed
                // document (exactly one top-level element, no other text) is parsed as a document, so whitespace around its element is
                // not content. A genuine fragment (several top-level elements, or text next to them) is parsed inside a wrapper
                // element, where every whitespace text node is content and must match exactly.
                var kids = n.Children.ToList();
                var document = kids.Count(c => c.Kind == NodeKind.Element) == 1 && kids.All(c => c.Kind != NodeKind.Text || IsWhitespace(c));
                foreach (var c in kids)
                    if (!(document && c.Kind == NodeKind.Text)) Canon(c, sb, ignorePrefixes, parentNs);
                break;
            }
            case NodeKind.Element:
            {
                var ns = parentNs;
                sb.Append('<').Append(Name(n.Name, ignorePrefixes));
                if (!ignorePrefixes)
                {
                    ns = InScope(n);
                    foreach (var (prefix, uri) in ns.OrderBy(x => x.Key, StringComparer.Ordinal))
                        if (!parentNs.TryGetValue(prefix, out var pu) || pu != uri)
                            sb.Append(prefix.Length == 0 ? " xmlns=\"" : " xmlns:" + prefix + "=\"").Append(Escape(uri)).Append('"');
                    if (parentNs.ContainsKey("") && !ns.ContainsKey("")) sb.Append(" xmlns=\"\"");
                }
                // C14N order: by namespace URI (no namespace first), then local name, both as code point sequences.
                foreach (var at in n.Attributes.OrderBy(x => x.Name.Namespace, StringComparer.Ordinal).ThenBy(x => x.Name.Local, StringComparer.Ordinal))
                {
                    sb.Append(' ').Append(Name(at.Name, ignorePrefixes)).Append("=\"");
                    AppendText(sb, at.StringValue);
                    sb.Append('"');
                }
                sb.Append('>');
                bool skipWs = IgnoreInterElementWhitespace && n.Children.Any(k => k.Kind == NodeKind.Element);
                foreach (var c in n.Children)
                {
                    if (skipWs && c.Kind == NodeKind.Text && IsWhitespace(c)) continue;
                    Canon(c, sb, ignorePrefixes, ns);
                }
                sb.Append("</").Append(Name(n.Name, ignorePrefixes)).Append('>');
                break;
            }
            case NodeKind.Text: AppendText(sb, n.StringValue); break;
            case NodeKind.Comment: sb.Append("<!--").Append(n.StringValue).Append("-->"); break;
            case NodeKind.ProcessingInstruction: sb.Append("<?").Append(n.Name.Local).Append(' ').Append(n.StringValue).Append("?>"); break;
            default: throw new NotSupportedException($"cannot serialize a {n.Kind} node");
        }
    }

    private static bool IsWhitespace(INode c) => c.StringValue.AsSpan().Trim(" \t\r\n").IsEmpty;

    private static Dictionary<string, string> InScope(INode element)
    {
        var d = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var ns in NodeAxes.Namespaces(element))
        {
            if (ns is NamespaceNode nn && nn.Prefix != "xml") d[nn.Prefix] = nn.Uri;
        }
        return d;
    }

    private static string Name(QName q, bool ignorePrefixes) =>
        ignorePrefixes ? Expanded(q) : q.Prefix.Length > 0 ? q.Prefix + ":" + q.Local : q.Local;

    private static string Expanded(QName q) => q.Namespace.Length == 0 ? q.Local : "{" + q.Namespace + "}" + q.Local;

    private static string Escape(string s) { var sb = new StringBuilder(); AppendText(sb, s); return sb.ToString(); }

    private static void AppendText(StringBuilder sb, string s)
    {
        foreach (var ch in s)
            sb.Append(ch switch { '&' => "&amp;", '<' => "&lt;", '>' => "&gt;", '"' => "&quot;", '\r' => "&#13;", _ => ch.ToString() });
    }

    public static string CanonOf(INode n, bool ignorePrefixes)
    {
        var sb = new StringBuilder();
        Canon(n, sb, ignorePrefixes);
        return sb.ToString();
    }

    /// <summary>Parses an XML fragment (zero or more top-level nodes, an XML declaration is allowed) into a document node holding them.</summary>
    public static XdmNode ParseFragment(string fragment)
    {
        var frag = System.Text.RegularExpressions.Regex.Replace(fragment, @"^\s*<\?xml[^>]*\?>\s*", "");
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null };
        using var sr = new StringReader("<root>" + frag + "</root>");
        using var reader = XmlReader.Create(sr, settings);
        var wrapped = XdmTreeBuilder.Load(reader);
        var b = new XdmTreeBuilder();
        foreach (var c in wrapped.Root.Children.First().Children) CopyInto(b, c, false);
        return b.Complete().Root;
    }

    private static void CopyInto(XdmTreeBuilder b, INode n, bool parentHasDefaultNs)
    {
        switch (n.Kind)
        {
            case NodeKind.Element:
                b.StartElement(n.Name);
                var scope = InScope(n);
                foreach (var (prefix, uri) in scope) b.Namespace(prefix, uri);
                if (parentHasDefaultNs && !scope.ContainsKey("")) b.Namespace("", ""); // xmlns="" undeclaration
                foreach (var a in n.Attributes) b.Attribute(a.Name, a.StringValue);
                foreach (var c in n.Children) CopyInto(b, c, scope.ContainsKey(""));
                b.EndElement();
                break;
            case NodeKind.Text: b.Text(n.StringValue); break;
            case NodeKind.Comment: b.Comment(n.StringValue); break;
            case NodeKind.ProcessingInstruction: b.ProcessingInstruction(n.Name.Local, n.StringValue); break;
        }
    }
}
