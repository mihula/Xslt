using System.Xml;
using System.Xml.Linq;
using Xslt.XPath;
using Xslt.Transform.Compilation;
using Xslt.Transform.Output;
using Xslt.Transform.Runtime;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Instructions;

/// <summary>Resolves the lexical QName computed by xsl:element / xsl:attribute at run time.</summary>
internal static class DynamicQName
{
    public static QName Resolve(string lexical, string? namespaceOverride, IReadOnlyDictionary<string, string> inScope,
        bool isElement, string badNameCode, string noNamespaceCode)
    {
        string s = lexical.Trim();
        int colon = s.IndexOf(':');
        string prefix = colon < 0 ? "" : s[..colon];
        string local = colon < 0 ? s : s[(colon + 1)..];
        if (!XsltNs.IsNCName(local) || (colon >= 0 && !XsltNs.IsNCName(prefix)))
            throw new XsltDynamicException(badNameCode, $"'{lexical}' is not a valid QName");
        if (namespaceOverride != null)
            return namespaceOverride.Length == 0 ? new QName("", local) : new QName(namespaceOverride, local, prefix);
        if (colon < 0)
            return isElement && inScope.TryGetValue("", out var d) ? new QName(d, local) : new QName("", local);
        if (prefix == "xml") return new QName(XsltNs.XmlUri, local, prefix);
        if (!inScope.TryGetValue(prefix, out var uri) || uri.Length == 0)
            throw new XsltDynamicException(noNamespaceCode, $"No namespace is bound to the prefix '{prefix}' in '{lexical}'");
        return new QName(uri, local, prefix);
    }
}

/// <summary><c>xsl:element</c>.</summary>
internal sealed class ElementInstruction(Avt name, Avt? ns, IReadOnlyDictionary<string, string> inScope, QName[] attributeSets, SequenceConstructor body, bool inheritNamespaces = true) : Instruction
{
    public static Instruction Compile(CompileContext cc, XElement el, Scope scope)
    {
        var name = Avt.Compile(cc, CompileContext.RequiredAttr(el, "name"), scope, el);
        var built = new ElementInstruction(name, cc.OptionalAvt(el, "namespace", scope), scope.Ns.Namespaces,
            AttributeSetRefs.Parse(el, "use-attribute-sets", scope), cc.Body(el, scope),
            cc.Options.ProcessorVersion != XsltProcessorVersion.Xslt30 || CompileContext.YesNo(el, "inherit-namespaces", true));
        return cc.Options.EnableSchemaAwareness ? Validation.ValidationDecorators.Element(cc, el, built) : built;   // SC9: the validation types are not even loaded otherwise
    }

    public override void Execute(ExecContext ctx, IResultSink output)
    {
        var q = DynamicQName.Resolve(name.Evaluate(ctx), ns?.Evaluate(ctx), inScope, true, "XTDE0820", "XTDE0830");
        if (q.Namespace == "http://www.w3.org/2000/xmlns/") throw new XsltDynamicException("XTDE0835", "An element cannot be in the xmlns namespace");
        output.StartElement(q);
        if (!inheritNamespaces) output.NoInheritNamespaces();
        AttributeSetRefs.Apply(ctx, attributeSets, output);
        body.Execute(ctx, output);
        output.EndElement();
    }
}

/// <summary><c>xsl:attribute</c>.</summary>
internal sealed class AttributeInstruction(Avt name, Avt? ns, IReadOnlyDictionary<string, string> inScope, XPathExpression? select, SequenceConstructor? body, Avt? separator) : Instruction
{
    public static Instruction Compile(CompileContext cc, XElement el, Scope scope)
    {
        var name = Avt.Compile(cc, CompileContext.RequiredAttr(el, "name"), scope, el);
        var select = cc.OptionalXPath(el, "select", scope);
        if (select != null && el.Nodes().Any()) throw new XsltStaticException("XTSE0840", "xsl:attribute has both select and content");
        var built = new AttributeInstruction(name, cc.OptionalAvt(el, "namespace", scope), scope.Ns.Namespaces, select,
            select == null ? cc.Body(el, scope) : null, cc.OptionalAvt(el, "separator", scope));
        return cc.Options.EnableSchemaAwareness ? Validation.ValidationDecorators.Attribute(cc, el, built) : built;
    }

    public override void Execute(ExecContext ctx, IResultSink output)
    {
        var q = DynamicQName.Resolve(name.Evaluate(ctx), ns?.Evaluate(ctx), inScope, false, "XTDE0850", "XTDE0860");
        if (q.Namespace.Length == 0 && q.Local == "xmlns") throw new XsltDynamicException("XTDE0855", "An attribute cannot be named xmlns");
        if (q.Namespace == "http://www.w3.org/2000/xmlns/") throw new XsltDynamicException("XTDE0865", "An attribute cannot be in the xmlns namespace");
        string sep = separator?.Evaluate(ctx) ?? (select != null ? " " : "");
        string value = select != null ? Util.JoinAtomized(select.Evaluate(ctx.Dc), sep) : body!.EvaluateString(ctx, sep);
        output.Attribute(q, value);
    }
}

/// <summary><c>xsl:comment</c>.</summary>
internal sealed class CommentInstruction(XPathExpression? select, SequenceConstructor? body) : Instruction
{
    public static Instruction Compile(CompileContext cc, XElement el, Scope scope)
    {
        var select = cc.OptionalXPath(el, "select", scope);
        if (select != null && el.Nodes().Any()) throw new XsltStaticException("XTSE0010", "xsl:comment has both select and content");
        return new CommentInstruction(select, select == null ? cc.Body(el, scope) : null);
    }

    public override void Execute(ExecContext ctx, IResultSink output)
    {
        string value = select != null ? Util.JoinAtomized(select.Evaluate(ctx.Dc), " ") : body!.EvaluateString(ctx, " ");
        output.Comment(FixHyphens(value));
    }

    /// <summary>A comment must not contain "--" or end with "-": a space is inserted (the recoverable behaviour of XSLT 2.0 section 11.4).</summary>
    internal static string FixHyphens(string s)
    {
        if (!s.Contains("--") && !s.EndsWith('-')) return s;
        var sb = new System.Text.StringBuilder(s.Length + 4);
        foreach (char c in s)
        {
            if (c == '-' && sb.Length > 0 && sb[^1] == '-') sb.Append(' ');
            sb.Append(c);
        }
        if (sb.Length > 0 && sb[^1] == '-') sb.Append(' ');
        return sb.ToString();
    }
}

/// <summary><c>xsl:processing-instruction</c>.</summary>
internal sealed class ProcessingInstructionInstruction(Avt name, XPathExpression? select, SequenceConstructor? body) : Instruction
{
    public static Instruction Compile(CompileContext cc, XElement el, Scope scope)
    {
        var name = Avt.Compile(cc, CompileContext.RequiredAttr(el, "name"), scope, el);
        var select = cc.OptionalXPath(el, "select", scope);
        if (select != null && el.Nodes().Any()) throw new XsltStaticException("XTSE0010", "xsl:processing-instruction has both select and content");
        return new ProcessingInstructionInstruction(name, select, select == null ? cc.Body(el, scope) : null);
    }

    public override void Execute(ExecContext ctx, IResultSink output)
    {
        string target = name.Evaluate(ctx).Trim();
        if (!XsltNs.IsNCName(target) || target.Equals("xml", StringComparison.OrdinalIgnoreCase))
            throw new XsltDynamicException("XTDE0890", $"'{target}' is not a valid processing instruction name");
        string data = select != null ? Util.JoinAtomized(select.Evaluate(ctx.Dc), " ") : body!.EvaluateString(ctx, " ");
        output.ProcessingInstruction(target, data.TrimStart().Replace("?>", "? >"));
    }
}
