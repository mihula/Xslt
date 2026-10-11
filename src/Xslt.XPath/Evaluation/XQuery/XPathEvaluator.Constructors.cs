using System.Text;
using Xslt.XPath.Ast;
using Xslt.XPath.Parsing;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.XPath.Evaluation;

internal static partial class XPathEvaluator
{
    /// <summary>Computed constructors are package XQ3 (XPathEvaluator.Computed.cs), direct constructors package XQ5.</summary>
    private static ISequence EvalConstructor(XQueryExpr e, DynamicContext c) => e switch
    {
        ComputedConstructor cc => EvalComputed(cc, c),
        DirElem de => EvalDirElem(de, c),
        DirComment dc => ContentBuilder.NewComment(dc.Text),
        DirPI dp => ContentBuilder.NewProcessingInstruction(dp.Target, dp.Content),
        _ => throw NotImplementedXQuery(e),
    };

    private static ISequence EvalDirElem(DirElem e, DynamicContext c)
    {
        var b = ContentBuilder.ForElement(c.Static.Construction, c.Static.BaseUri);
        BuildDirElem(b, e, c);
        return CountConstructed(b.Complete(), c);
    }

    /// <summary>SECREV2-4: charges the nodes of a constructed tree to the run's <c>MaxNodes</c> (nothing without a policy limit: one flag test).</summary>
    private static ISequence CountConstructed(INode node, DynamicContext c)
    {
        if (c.Limits?.Budget is { } budget && node is XdmNode n) budget.CountNodes(n.Document.NodeCount);
        return node;
    }

    private static IEnumerable<(string Prefix, string Uri)> EnclosingNamespaces(NamespaceDecl[] scope)
    {
        foreach (var d in scope) yield return (d.Prefix, d.Uri);
    }

    /// <summary>Drives the content builder with a direct element: nested constructors build in place, literal text is added as text, every enclosed expression is one content value.</summary>
    private static void BuildDirElem(ContentBuilder b, DirElem e, DynamicContext c)
    {
        b.StartElement(e.Name, e.EnclosingScope == null ? null : EnclosingNamespaces(e.EnclosingScope), directChild: true);
        foreach (var d in e.NamespaceDecls) b.AddNamespaceDeclaration(d.Prefix, d.Uri);
        // The xmlns declarations of the constructor are part of the static namespaces of its enclosed expressions (xs:QName("p:l"), cast as xs:QName).
        StaticNamespaces? inner = null, outer = null;
        if (e.NamespaceDecls.Length > 0)
        {
            outer = c.Namespaces;
            inner = (outer ?? StaticContext.Default.Namespaces).Clone();
            foreach (var d in e.NamespaceDecls)
                if (d.Prefix.Length == 0) inner.DefaultElementNamespace = d.Uri; else inner.Add(d.Prefix, d.Uri);
        }
        try
        {
            if (inner != null) c.Namespaces = inner;
            foreach (var a in e.Attributes) { if (inner != null) c.Namespaces = inner; b.AddAttribute(a.Name, DirAttributeValue(a, c)); }
            foreach (var item in e.Content)
            {
                switch (item)
                {
                    case Literal { Value: XsString s }: b.AddText(s.StringValue); break;
                    case DirElem de: BuildDirElem(b, de, c); break;
                    case DirComment dc: b.AddComment(dc.Text); break;
                    case DirPI dp: b.AddProcessingInstruction(dp.Target, dp.Content); break;
                    default: if (inner != null) c.Namespaces = inner; b.AddContent(Eval(item, c)); break;
                }
            }
        }
        finally { if (inner != null) c.Namespaces = outer; }
        b.EndElement();
    }

    private static string DirAttributeValue(DirAttribute a, DynamicContext c)
    {
        if (a.Parts.Length == 0) return "";
        if (a.Parts.Length == 1 && a.Parts[0] is Literal { Value: XsString only }) return only.StringValue;
        var sb = new StringBuilder();
        foreach (var part in a.Parts)
            sb.Append(part is Literal { Value: XsString s } ? s.StringValue : ContentBuilder.JoinAtomized(Eval(part, c)));
        return sb.ToString();
    }
}
