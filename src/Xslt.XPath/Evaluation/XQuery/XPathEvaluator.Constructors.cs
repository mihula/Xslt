using System.Text;
using Xslt.XPath.Ast;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.XPath.Evaluation;

public static partial class XPathEvaluator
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
        return b.Complete();
    }

    private static IEnumerable<(string Prefix, string Uri)> EnclosingNamespaces(NamespaceDecl[] scope)
    {
        foreach (var d in scope) yield return (d.Prefix, d.Uri);
    }

    /// <summary>Drives the content builder with a direct element: nested constructors build in place, literal text is added as text, every enclosed expression is one content value.</summary>
    private static void BuildDirElem(ContentBuilder b, DirElem e, DynamicContext c)
    {
        b.StartElement(e.Name, e.EnclosingScope == null ? null : EnclosingNamespaces(e.EnclosingScope));
        foreach (var d in e.NamespaceDecls) b.AddNamespaceDeclaration(d.Prefix, d.Uri);
        foreach (var a in e.Attributes) b.AddAttribute(a.Name, DirAttributeValue(a, c));
        foreach (var item in e.Content)
        {
            switch (item)
            {
                case Literal { Value: XsString s }: b.AddText(s.StringValue); break;
                case DirElem de: BuildDirElem(b, de, c); break;
                case DirComment dc: b.AddComment(dc.Text); break;
                case DirPI dp: b.AddProcessingInstruction(dp.Target, dp.Content); break;
                default: b.AddContent(Eval(item, c)); break;
            }
        }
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
