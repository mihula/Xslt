using System.Xml.Linq;
using Xslt.Transform.Compilation;
using Xslt.Transform.Output;
using Xslt.Transform.Runtime;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Instructions;

/// <summary>A literal result element: attributes are value templates, in-scope namespaces are copied except the excluded ones.</summary>
internal sealed class LiteralResultElement : Instruction
{
    private static readonly HashSet<string> IgnoredXslAttributes =
        ["version", "exclude-result-prefixes", "extension-element-prefixes", "xpath-default-namespace", "default-collation", "use-when", "inherit-namespaces", "validation", "type"];

    private readonly QName _name;
    private readonly (string Prefix, string Uri)[] _namespaces;
    private readonly QName[] _attributeSets;
    private readonly (QName Name, Avt Value)[] _attributes;
    private readonly SequenceConstructor _body;
    private bool _noInherit;   // XSLT 3.0: xsl:inherit-namespaces="no"

    private LiteralResultElement(QName name, (string, string)[] namespaces, QName[] attributeSets, (QName, Avt)[] attributes, SequenceConstructor body)
    {
        _name = name; _namespaces = namespaces; _attributeSets = attributeSets; _attributes = attributes; _body = body;
    }

    public static Instruction Compile(CompileContext cc, XElement el, Scope scope)
    {
        var aliases = cc.Aliases;
        var name = new QName(el.Name.NamespaceName, el.Name.LocalName, el.Annotation<WrittenPrefix>()?.Prefix ?? el.GetPrefixOfNamespace(el.Name.Namespace) ?? "");
        if (aliases.TryMap(name.Namespace, out var aliased)) name = new QName(aliased.Uri, el.Name.LocalName, aliased.Prefix);

        var ns = new List<(string, string)>();
        foreach (var (prefix, uri) in scope.Ns.Namespaces)
        {
            if (prefix == "xml" || uri.Length == 0) continue;
            bool? decision = aliases.Decide(prefix, uri);
            if (decision == false) continue; // a literal namespace URI of xsl:namespace-alias is not copied
            if (decision == null && scope.Ns.ExcludedUris.Contains(uri)) continue;
            ns.Add((prefix, uri));
        }

        var attrs = new List<(QName, Avt)>();
        foreach (var a in el.Attributes())
        {
            if (a.IsNamespaceDeclaration) continue;
            if (a.Name.Namespace == XsltNs.Xsl)
            {
                if (!IgnoredXslAttributes.Contains(a.Name.LocalName) && a.Name.LocalName != "use-attribute-sets" && !Xslt.Transform.Static.XsltSchema.IsStandardAttribute30(a.Name.LocalName, cc.Options.ProcessorVersion) && !Xslt.Transform.Static.XsltSchema.IsS2StandardAttribute(a.Name.LocalName, cc.Options.ProcessorVersion) && !scope.Forwards)
                    throw new XsltStaticException("XTSE0805", $"Unknown XSLT attribute xsl:{a.Name.LocalName} on a literal result element");
                continue;
            }
            var qn = new QName(a.Name.NamespaceName, a.Name.LocalName, a.Name.Namespace == XNamespace.None ? "" : a.Annotation<WrittenPrefix>()?.Prefix ?? el.GetPrefixOfNamespace(a.Name.Namespace) ?? "");
            if (qn.Namespace.Length > 0 && aliases.TryMap(qn.Namespace, out var attrAlias)) qn = new QName(attrAlias.Uri, a.Name.LocalName, attrAlias.Prefix);
            attrs.Add((qn, Avt.Compile(cc, a.Value, scope, el)));
        }

        var sets = AttributeSetRefs.Parse(el, XsltNs.Xsl + "use-attribute-sets", scope);
        return new LiteralResultElement(name, ns.ToArray(), sets, attrs.ToArray(), cc.Body(el, scope))
        { _noInherit = cc.Options.ProcessorVersion == XsltProcessorVersion.Xslt30 && el.Attribute(XsltNs.Xsl + "inherit-namespaces")?.Value.Trim() is "no" or "false" or "0" };
    }

    public override void Execute(ExecContext ctx, IResultSink output)
    {
        output.StartElement(_name);
        foreach (var (p, u) in _namespaces) output.Namespace(p, u);
        if (_noInherit) output.Namespace(FixupSink.NoInheritMarker, "");
        AttributeSetRefs.Apply(ctx, _attributeSets, output);
        foreach (var (n, v) in _attributes) output.Attribute(n, v.Evaluate(ctx));
        _body.Execute(ctx, output);
        output.EndElement();
    }
}
