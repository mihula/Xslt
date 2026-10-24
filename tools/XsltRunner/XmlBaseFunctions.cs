using Xslt.XPath.Evaluation;
using Xslt.XPath.Functions;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;
using Xslt.XPath;

namespace XsltRunner;

/// <summary>
/// The function library assertions are evaluated with: the standard XPath library, except that <c>fn:base-uri</c> applies <c>xml:base</c>
/// attributes down the tree, as the XDM and the XSLT engine's own <c>fn:base-uri</c> do. The plain XPath library knows only the base URI of
/// the document (result-document-0102 asserts the base URI of an element with <c>xml:base</c>).
/// </summary>
public static class XmlBaseFunctions
{
    private const string XmlNamespace = "http://www.w3.org/XML/1998/namespace";

    internal static readonly FunctionLibrary Library = Create();

    private static FunctionLibrary Create() =>
        FunctionLibrary.Default.Clone().Register(new QName(FunctionLibrary.FnNamespace, "base-uri"), 0, 1, static (c, a) =>
        {
            INode n;
            if (a.Length == 1)
            {
                if (a[0].Count == 0) return Seq.Empty;
                n = a[0].Count == 1 && a[0][0] is INode an ? an : throw new XPathDynamicException("XPTY0004", "fn:base-uri: the argument must be a single node");
            }
            else
            {
                if (c.ContextItem == null) throw new XPathDynamicException("XPDY0002", "fn:base-uri: the context item is absent");
                n = c.ContextItem as INode ?? throw new XPathDynamicException("XPTY0004", "fn:base-uri: the context item is not a node");
            }
            return NodeBaseUri(n) is { } uri ? XsAnyUri.Of(uri) : Seq.Empty;
        });

    /// <summary>The document's base URI, adjusted down the tree by <c>xml:base</c> attributes; namespace nodes have none.</summary>
    public static string? NodeBaseUri(INode node)
    {
        switch (node.Kind)
        {
            case NodeKind.Namespace:
                return null;
            case NodeKind.Document:
                return (node as XdmNode)?.BaseUri;
            case NodeKind.Element:
            {
                var parentBase = ParentOrRootBase(node);
                foreach (var attr in node.Attributes)
                    if (attr.Name.Local == "base" && attr.Name.Namespace == XmlNamespace)
                        return Resolve(attr.StringValue.Trim(' ', '\t', '\r', '\n'), parentBase);
                return parentBase;
            }
            default:
                return ParentOrRootBase(node);
        }
    }

    private static string? ParentOrRootBase(INode node) =>
        node.Parent is { } p ? NodeBaseUri(p) : (node as XdmNode)?.BaseUri;

    private static string Resolve(string relative, string? baseUri)
    {
        if (baseUri == null) return relative;
        try
        {
            if (FunctionLibrary.Default.TryGet(new QName(FunctionLibrary.FnNamespace, "resolve-uri"), 2, out var resolve))
                return resolve(new DynamicContext(), [XsString.Of(relative), XsString.Of(baseUri)]).FirstOrDefault()?.StringValue ?? relative;
        }
        catch (XPathDynamicException) { /* unusable base or reference: keep the reference as written */ }
        return relative;
    }
}
