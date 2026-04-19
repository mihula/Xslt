using System.Xml.Linq;
using Xslt.Transform.Compilation;
using Xslt.Transform.Variables;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Static;

/// <summary>Whether a context item is required, optional or must be absent (the <c>use</c> attribute of <c>xsl:context-item</c> and <c>xsl:global-context-item</c>).</summary>
internal enum ContextItemUse { Required, Optional, Absent }

/// <summary>
/// <c>xsl:context-item</c> (the first child of <c>xsl:template</c>) and <c>xsl:global-context-item</c> (a declaration): the required type of
/// the context item (an item type, no occurrence indicator) and whether one must be supplied. Work package S1.
/// </summary>
internal sealed class ContextItemDeclaration(SeqType? type, ContextItemUse use)
{
    public SeqType? Type { get; } = type;
    public ContextItemUse Use { get; } = use;

    /// <summary>Compiles <paramref name="el"/>, an <c>xsl:context-item</c> or <c>xsl:global-context-item</c>.</summary>
    public static ContextItemDeclaration Compile(CompileContext cc, XElement el, Scope scope, string absentWithTypeCode = "XTSE3088")
    {
        var asAttr = el.Attribute("as");
        var use = el.Attribute("use")?.Value.Trim() switch
        {
            null => ContextItemUse.Optional,
            "required" => ContextItemUse.Required,
            "optional" => ContextItemUse.Optional,
            "absent" => ContextItemUse.Absent,
            var v => throw new XsltStaticException("XTSE0020", $"The value '{v}' of use is not required, optional or absent"),
        };
        SeqType? type = null;
        if (asAttr != null)
        {
            string text = asAttr.Value;
            if (HasOccurrenceIndicator(text)) throw new XsltStaticException("XTSE0020", $"The type '{text}' of xsl:{el.Name.LocalName} must be an item type, without an occurrence indicator");
            CheckNoSchemaTypes(text, scope);
            type = SeqType.Compile(cc, text, scope, false);
            if (use == ContextItemUse.Absent) throw new XsltStaticException(absentWithTypeCode, $"xsl:{el.Name.LocalName} has use=\"absent\" and a required type");
        }
        return new ContextItemDeclaration(type, use);
    }

    /// <summary>A processor without schema awareness knows no schema types: <c>element(*, T)</c> and <c>attribute(*, T)</c> with a T other than a built-in type are XPST0008.</summary>
    private static void CheckNoSchemaTypes(string text, Scope scope)
    {
        foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(text, @"(?:element|attribute)\s*\(\s*[^,()]*,\s*([^)\s?]+)"))
        {
            string name = m.Groups[1].Value;
            int colon = name.IndexOf(':');
            string prefix = colon < 0 ? "" : name[..colon];
            if (!(scope.Ns.Namespaces.TryGetValue(prefix, out var uri) && uri == "http://www.w3.org/2001/XMLSchema"))
                throw new XsltStaticException("XPST0008", $"The schema type '{name}' is not known");
        }
    }

    /// <summary>Removes the XPath comments from <paramref name="text"/> and tests whether the rest ends in <c>?</c>, <c>*</c> or <c>+</c>.</summary>
    internal static bool HasOccurrenceIndicator(string text)
    {
        var sb = new System.Text.StringBuilder();
        int depth = 0;
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '(' && i + 1 < text.Length && text[i + 1] == ':') { depth++; i++; }
            else if (depth > 0 && text[i] == ':' && i + 1 < text.Length && text[i + 1] == ')') { depth--; i++; }
            else if (depth == 0) sb.Append(text[i]);
        }
        string t = sb.ToString().TrimEnd();
        return t.Length > 0 && t[^1] is '?' or '*' or '+';
    }

    /// <summary>
    /// Applies the declaration to the context item supplied at the start of a template body: returns the context item the body sees
    /// (null when <c>use="absent"</c>). A missing required item is XTTE3090, an item of the wrong type XTTE0590.
    /// </summary>
    public IItem? Apply(IItem? supplied, string what, string missingCode = "XTTE3090")
    {
        if (Use == ContextItemUse.Absent) return null;
        if (supplied == null)
        {
            if (Use == ContextItemUse.Required) throw new XsltDynamicException(missingCode, $"{what} requires a context item, but none is present");
            return null;
        }
        if (Type != null && !Type.Matches(Seq.Of(supplied)))
            throw new XsltDynamicException("XTTE0590", $"The context item of {what} does not match the required type {Type.Text}");
        return supplied;
    }

    /// <summary>The leading <c>xsl:context-item</c> child of an <c>xsl:template</c>, compiled and removed from <paramref name="children"/>; null when there is none or in XSLT 2.0 mode.</summary>
    public static ContextItemDeclaration? CompileLeading(CompileContext cc, XElement template, Scope scope, List<XNode> children, bool hasName, bool hasMatch)
    {
        if (cc.Options.ProcessorVersion != XsltProcessorVersion.Xslt30) return null;
        int i = 0;
        while (i < children.Count && children[i] is XText t && string.IsNullOrWhiteSpace(t.Value)) i++;
        if (i >= children.Count || children[i] is not XElement ce || ce.Name != XsltNs.Xsl + "context-item") return null;
        var decl = Compile(cc, ce, scope.Enter(ce));
        // A template that has a match pattern and no name can only be called with a context item: it cannot say that there is none.
        if (decl.Use == ContextItemUse.Absent && hasMatch && !hasName)
            throw new XsltStaticException("XTSE0020", "xsl:context-item use=\"absent\" is not allowed in a template that has a match attribute and no name");
        children.RemoveRange(0, i + 1);
        return decl;
    }

    /// <summary>Handler of the top-level <c>xsl:global-context-item</c>: at most one (or several that agree, as in several modules), XTSE3087 otherwise.</summary>
    public static void CompileGlobal(CompileContext cc, Declaration d, Scope scope)
    {
        var decl = Compile(cc, d.Element, scope, "XTSE3089");
        var existing = cc.StaticDecls.GlobalContextItem;
        static string? Compact(string? text) => text == null ? null : string.Concat(text.Where(c => !char.IsWhiteSpace(c)));   // declarations in several modules agree up to white space
        if (existing != null && (existing.Use != decl.Use || Compact(existing.Type?.Text) != Compact(decl.Type?.Text)))
            throw new XsltStaticException("XTSE3087", "The stylesheet contains inconsistent xsl:global-context-item declarations");
        if (existing != null && d.Element.Parent is { } p && p.Elements(d.Element.Name).Count() > 1)
            throw new XsltStaticException("XTSE3087", "A stylesheet module contains more than one xsl:global-context-item declaration");
        cc.StaticDecls.GlobalContextItem = decl;
    }
}
