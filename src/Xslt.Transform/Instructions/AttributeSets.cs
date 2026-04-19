using System.Xml.Linq;
using Xslt.Transform.Compilation;
using Xslt.Transform.Output;
using Xslt.Transform.Runtime;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Instructions;

/// <summary>One <c>xsl:attribute-set</c> declaration: the attribute instructions plus the sets it uses.</summary>
internal sealed class AttributeSetPart(QName[] uses, Instruction[] attributes, int precedence)
{
    public QName[] Uses { get; } = uses;
    public Instruction[] Attributes { get; } = attributes;
    public int Precedence { get; } = precedence;

    /// <summary>S6: the package that contains the declaration (null: the stylesheet has one package).</summary>
    public Packages.PackageHandle? Owner { get; set; }

    /// <summary>S6: part of an abstract attribute set that no using package overrode; applying it is the dynamic error XTDE3052.</summary>
    public bool IsAbstract { get; set; }
}

/// <summary>All declarations of one attribute-set name, merged in precedence order (later ones win because later attributes overwrite earlier ones).</summary>
internal sealed class AttributeSet(QName name, AttributeSetPart[] parts)
{
    public QName Name { get; } = name;
    public AttributeSetPart[] Parts { get; } = parts;

    /// <summary>Handler for the top-level xsl:attribute-set declaration.</summary>
    public static void CompileDeclaration(CompileContext cc, Declaration d, Scope scope)
    {
        var el = d.Element;
        var name = scope.ResolveQName(CompileContext.RequiredAttr(el, "name"), false, el);
        var uses = AttributeSetRefs.Parse(el, "use-attribute-sets", scope);
        var attrs = new List<Instruction>();
        foreach (var child in el.Elements())
        {
            if (child.Name != XsltNs.Xsl + "attribute")
                throw new XsltStaticException("XTSE0010", "xsl:attribute-set may only contain xsl:attribute");
            attrs.Add(AttributeInstruction.Compile(cc, child, scope.Enter(child)));
        }
        if (!cc.AttributeSets.TryGetValue(name, out var list)) cc.AttributeSets[name] = list = [];
        list.Add(new AttributeSetPart(uses, attrs.ToArray(), d.Precedence));
    }

    internal void Apply(ExecContext ctx, IResultSink output, Stack<QName> active)
    {
        if (active.Contains(Name)) throw new XsltDynamicException("XTDE0640", $"Circular reference in attribute set '{Name}'");
        active.Push(Name);
        foreach (var part in Parts)
        {
            if (part.IsAbstract) throw new XsltDynamicException("XTDE3052", $"The abstract attribute set {Name} was used, but no package overrides it");
            using var inPackage = ctx.Run.EnterPackage(part.Owner);
            // Only global variables and parameters are visible in an attribute set: use the global bindings with the caller's focus.
            var global = new ExecContext(ctx.Run, ctx.Run.GlobalContext.WithFocus(ctx.Dc.ContextItem, ctx.Dc.Position, ctx.Dc.Size), ctx.Mode, ctx.Rule, ctx.Matched);
            AttributeSetRefs.Apply(global, part.Uses, output, active);
            foreach (var a in part.Attributes) a.Execute(global, output);
        }
        active.Pop();
    }
}

/// <summary>Parsing and application of <c>use-attribute-sets</c> lists.</summary>
internal static class AttributeSetRefs
{
    public static readonly QName[] None = [];

    public static QName[] Parse(XElement el, XName attribute, Scope scope)
    {
        var a = el.Attribute(attribute);
        if (a == null) return None;
        var list = new List<QName>();
        foreach (var tok in a.Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            list.Add(scope.ResolveQName(tok, false, el, "XTSE0710"));
        scope.Cc.NoteAttributeSetUse(list);
        return list.ToArray();
    }

    public static void Apply(ExecContext ctx, QName[] names, IResultSink output, Stack<QName>? active = null)
    {
        if (names.Length == 0) return;
        active ??= new Stack<QName>();
        foreach (var n in names)
        {
            if (!ctx.Run.Model.AttributeSets.TryGetValue(n, out var set))
                throw new XsltDynamicException("XTSE0710", $"The attribute set '{n}' is not defined");
            set.Apply(ctx, output, active);
        }
    }
}
