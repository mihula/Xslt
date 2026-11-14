using System.Xml.Linq;
using Xslt.XPath;
using Xslt.Transform.Compilation;
using Xslt.Transform.Output;
using Xslt.Transform.Runtime;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Variables;

/// <summary><c>xsl:document</c>: evaluates its content into a new document node (a temporary tree) and returns that node.</summary>
internal sealed class DocumentInstruction(SequenceConstructor body) : Instruction
{
    public static Instruction Compile(CompileContext cc, XElement el, Scope scope)
    {
        var validation = CompileContext.Attr(el, "validation")?.Trim();
        if (validation is not (null or "strip" or "preserve" or "lax" or "strict" or "#default"))
            throw new XsltStaticException("XTSE0020", $"Invalid validation attribute '{validation}'");
        // S9a: a basic 3.0 processor treats lax like strip (as the other validation attributes do); strict and type stay XTSE1660.
        bool lax30 = validation == "lax" && cc.Options.ProcessorVersion == XsltProcessorVersion.Xslt30;
        if (!cc.Options.EnableSchemaAwareness && ((validation is "lax" && !lax30) || validation is "strict" || el.Attribute("type") != null))
            throw new XsltStaticException("XTSE1660", "Schema validation of constructed documents is not supported (the processor is not schema-aware)");
        var built = new DocumentInstruction(cc.Body(el, scope));
        return cc.Options.EnableSchemaAwareness ? Validation.ValidationDecorators.Document(cc, el, built) : built;
    }

    /// <summary>SC9: the sequence constructor (the validating decorator builds the document itself).</summary>
    internal SequenceConstructor Body => body;

    public override void Execute(ExecContext ctx, IResultSink output) => output.Item(body.BuildTree(ctx).Root);
}

/// <summary><c>xsl:namespace</c>: constructs a namespace node whose name is the prefix and whose string value is the namespace URI.</summary>
internal sealed class NamespaceInstruction(Avt name, XPathExpression? select, SequenceConstructor? body) : Instruction
{
    public static Instruction Compile(CompileContext cc, XElement el, Scope scope)
    {
        var name = Avt.Compile(cc, CompileContext.RequiredAttr(el, "name"), scope, el);
        var select = cc.OptionalXPath(el, "select", scope);
        if (select != null && el.Nodes().Any()) throw new XsltStaticException("XTSE0910", "xsl:namespace has both a select attribute and content");
        return new NamespaceInstruction(name, select, select == null ? cc.Body(el, scope) : null);
    }

    public override void Execute(ExecContext ctx, IResultSink output)
    {
        string prefix = name.Evaluate(ctx).Trim();
        if (prefix.Length > 0 && (!XsltNs.IsNCName(prefix) || prefix == "xmlns"))
            throw new XsltDynamicException("XTDE0920", $"'{prefix}' is not a valid namespace prefix");
        string uri = select != null ? Util.JoinAtomized(select.Evaluate(ctx.Dc), " ") : body!.EvaluateString(ctx, " ");
        if (uri.Length == 0 && prefix.Length > 0) throw new XsltDynamicException("XTDE0930", "The namespace URI of xsl:namespace is a zero-length string");
        if (uri == "http://www.w3.org/2000/xmlns/" || uri.Count(c => c == '#') > 1 || !Uri.TryCreate(uri, UriKind.RelativeOrAbsolute, out _))
            throw new XsltDynamicException("XTDE0905", $"'{uri}' is not a valid namespace URI");
        if (prefix == "xml" ? uri != XsltNs.XmlUri : uri == XsltNs.XmlUri)
            throw new XsltDynamicException("XTDE0925", $"The namespace '{uri}' cannot be bound to the prefix '{prefix}'");
        output.Namespace(prefix, uri);
    }
}

/// <summary>Creation of free-standing namespace nodes (the XDM tree does not store them; one is materialised from a scratch element).</summary>
internal static class NamespaceNodes
{
    public static INode Create(string prefix, string uri)
    {
        var t = new TreeSink();
        // A default namespace node cannot be declared on an element in no namespace, so the scratch element takes that namespace.
        t.StartElement(new QName(prefix.Length == 0 ? uri : "", "scratch"));
        t.Namespace(prefix, uri);
        t.EndElement();
        var doc = t.Complete();
        var element = doc.GetNode(1);
        var nodes = XPathExpression.Compile("namespace::*").Evaluate(element);
        foreach (var item in nodes)
            if (item is INode n && n.Kind == NodeKind.Namespace && n.Name.Local == prefix) return n;
        throw new XsltDynamicException("XTDE0420", $"A namespace node for prefix '{prefix}' cannot be constructed");
    }
}
