using System.Xml;
using Xslt.XPath.Ast;

namespace Xslt.XPath.Xdm.Streaming;

/// <summary>
/// Precomputed node test. Names are atomized in the reader's NameTable so that matching is a reference comparison;
/// it falls back to ordinal string comparison (still allocation free) if the reader uses another table.
/// The principal node kind is Element, or Attribute for the attribute axis.
/// </summary>
internal readonly struct NameMatcher
{
    private readonly NodeTestKind _kind;
    private readonly NodeKind _principal;
    private readonly string? _ns;
    private readonly string? _local;

    private NameMatcher(NodeTestKind kind, NodeKind principal, string? ns, string? local)
    {
        _kind = kind; _principal = principal; _ns = ns; _local = local;
    }

    public string? Namespace => _ns;
    public string? Local => _local;

    internal static NameMatcher Create(NodeTest test, XmlNameTable? table = null, bool attributeAxis = false)
    {
        string? A(string? s) => s == null ? null : table?.Add(s) ?? s;
        var principal = attributeAxis ? NodeKind.Attribute : NodeKind.Element;
        switch (test.Kind)
        {
            case NodeTestKind.Name:
                return new(test.Kind, principal, A(test.Name.Namespace), A(test.Name.Local));
            case NodeTestKind.NsWildcard:
                return new(test.Kind, principal, null, A(test.Local));
            case NodeTestKind.PrefixWildcard:
                return new(test.Kind, principal, A(test.Namespace), null);
            case NodeTestKind.PI:
                return new(test.Kind, principal, null, A(test.Local ?? (string.IsNullOrEmpty(test.Name.Local) ? null : test.Name.Local)));
            case NodeTestKind.Element:
            case NodeTestKind.Attribute:
                return string.IsNullOrEmpty(test.Name.Local)
                    ? new(test.Kind, principal, null, null)
                    : new(test.Kind, principal, A(test.Name.Namespace), A(test.Name.Local));
            default:
                return new(test.Kind, principal, null, null);
        }
    }

    private static bool Eq(string? a, string b) => ReferenceEquals(a, b) || string.Equals(a, b);

    /// <summary>Tests a node given by kind and (for elements/attributes/PIs) its name parts.</summary>
    public bool Matches(NodeKind kind, string ns, string local)
    {
        switch (_kind)
        {
            case NodeTestKind.Name: return kind == _principal && Eq(_local, local) && Eq(_ns, ns);
            case NodeTestKind.Wildcard: return kind == _principal;
            case NodeTestKind.NsWildcard: return kind == _principal && Eq(_local, local);
            case NodeTestKind.PrefixWildcard: return kind == _principal && Eq(_ns, ns);
            case NodeTestKind.AnyNode: return true;
            case NodeTestKind.Text: return kind == NodeKind.Text;
            case NodeTestKind.Comment: return kind == NodeKind.Comment;
            case NodeTestKind.NamespaceNode: return kind == NodeKind.Namespace;
            case NodeTestKind.PI: return kind == NodeKind.ProcessingInstruction && (_local == null || Eq(_local, local));
            case NodeTestKind.Document: return kind == NodeKind.Document;
            case NodeTestKind.Element: return kind == NodeKind.Element && (_local == null || Eq(_local, local) && Eq(_ns, ns));
            case NodeTestKind.Attribute: return kind == NodeKind.Attribute && (_local == null || Eq(_local, local) && Eq(_ns, ns));
            default: return false;
        }
    }

    /// <summary>Span variant for token sources that expose spans (no string needed).</summary>
    public bool MatchesSpan(NodeKind kind, ReadOnlySpan<char> ns, ReadOnlySpan<char> local)
    {
        switch (_kind)
        {
            case NodeTestKind.Name: return kind == _principal && local.SequenceEqual(_local) && ns.SequenceEqual(_ns);
            case NodeTestKind.NsWildcard: return kind == _principal && local.SequenceEqual(_local);
            case NodeTestKind.PrefixWildcard: return kind == _principal && ns.SequenceEqual(_ns);
            case NodeTestKind.PI: return kind == NodeKind.ProcessingInstruction && (_local == null || local.SequenceEqual(_local));
            case NodeTestKind.Element:
            case NodeTestKind.Attribute:
                return kind == (_kind == NodeTestKind.Element ? NodeKind.Element : NodeKind.Attribute) && (_local == null || local.SequenceEqual(_local) && ns.SequenceEqual(_ns));
            default: return Matches(kind, "", "");
        }
    }

    /// <summary>Tests the cursor's current (non-attribute) node.</summary>
    public bool Matches(StreamingCursor c) => c.HasCurrent && Matches(c.CurrentKind, c.CurrentNamespace, c.CurrentLocalName);
}
