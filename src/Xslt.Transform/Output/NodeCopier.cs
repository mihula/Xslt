using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.Transform.Output;

/// <summary>Deep-copies nodes into a sink (used by xsl:copy-of, xsl:copy, sequence-constructor node items and serialization).</summary>
internal static class NodeCopier
{
    private const string XmlNs = "http://www.w3.org/XML/1998/namespace";

    /// <summary>Copies <paramref name="node"/> and its subtree. <paramref name="copyNamespaces"/> controls whether in-scope namespaces of copied elements are emitted.</summary>
    public static void Copy(IResultSink sink, INode node, bool copyNamespaces, bool preserve = false)
    {
        switch (node.Kind)
        {
            case NodeKind.Document:
                foreach (var c in node.Children) Copy(sink, c, copyNamespaces, preserve);
                break;
            case NodeKind.Element:
                CopyElement(sink, node, null, copyNamespaces, preserve);
                break;
            case NodeKind.Attribute:
                if (preserve && node is XdmNode { TypeAnnotation: { } at }) sink.TypedAttribute(node.Name, node.StringValue, at);
                else sink.Attribute(node.Name, node.StringValue);
                break;
            case NodeKind.Text: sink.Text(node.StringValue); break;
            case NodeKind.Comment: sink.Comment(node.StringValue); break;
            case NodeKind.ProcessingInstruction: sink.ProcessingInstruction(node.Name.Local, node.StringValue); break;
            case NodeKind.Namespace: sink.Namespace(node.Name.Local, node.StringValue); break;
        }
    }

    /// <summary>The sink behind transparent wrappers: final-output-state checks (xsl:result-document, conditional content) must see the real sink.</summary>
    public static IResultSink Unwrap(IResultSink sink)
    {
        while (sink.Wrapped is { } inner) sink = inner;
        return sink;
    }

    /// <summary>Copies only the element start (name, namespaces); attributes and children are the caller's business.</summary>
    public static void StartElementCopy(IResultSink sink, INode element, bool copyNamespaces)
    {
        sink.StartElement(element.Name);
        if (copyNamespaces) EmitNamespaces(sink, element, null);
    }

    private static Dictionary<string, string>? ScopeOf(INode element)
    {
        if (element is not XdmNode xn) return null;
        var d = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (p, u) in xn.InScopeNamespaces())
            if (p != "xml") d[p] = u;
        return d;
    }

    private static Dictionary<string, string>? EmitNamespaces(IResultSink sink, INode element, Dictionary<string, string>? parentScope)
    {
        var scope = ScopeOf(element);
        if (scope == null) return null;
        foreach (var kv in scope)
        {
            if (parentScope != null && parentScope.TryGetValue(kv.Key, out var pu) && pu == kv.Value) continue;
            sink.Namespace(kv.Key, kv.Value);
        }
        if (parentScope != null)
            foreach (var kv in parentScope)
                if (kv.Key.Length == 0 && !scope.ContainsKey("")) sink.Namespace("", "");
        return scope;
    }

    private static void CopyElement(IResultSink sink, INode element, Dictionary<string, string>? parentScope, bool copyNamespaces, bool preserve)
    {
        sink.StartElement(element.Name);
        Dictionary<string, string>? scope = null;
        if (copyNamespaces) scope = EmitNamespaces(sink, element, parentScope);
        if (preserve && element is XdmNode { TypeAnnotation: { } et } xe) sink.ElementType(et, xe.IsNilled);
        foreach (var a in element.Attributes)
        {
            if (preserve && a is XdmNode { TypeAnnotation: { } at }) sink.TypedAttribute(a.Name, a.StringValue, at);
            else sink.Attribute(a.Name, a.StringValue);
        }
        foreach (var c in element.Children)
        {
            if (c.Kind == NodeKind.Element) CopyElement(sink, c, scope, copyNamespaces, preserve);
            else Copy(sink, c, copyNamespaces, preserve);
        }
        sink.EndElement();
    }
}
