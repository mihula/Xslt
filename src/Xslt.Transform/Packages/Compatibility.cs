using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xslt.Transform.Compilation;

namespace Xslt.Transform.Packages;

/// <summary>XTSE3070: an overriding component must present the same interface as the component it overrides (XSLT 3.0 section 3.6.3.3).</summary>
internal static partial class Compatibility
{
    [GeneratedRegex(@"(?<![\w:}.\-])([A-Za-z_][\w.\-]*):([A-Za-z_][\w.\-]*)")]
    private static partial Regex Prefixed();

    private static readonly XName Param = XsltNs.Xsl + "param";
    private static readonly XName ContextItem = XsltNs.Xsl + "context-item";

    public static void Check(XElement overriding, XElement original, ComponentKind kind)
    {
        switch (kind)
        {
            case ComponentKind.Function: CheckFunction(overriding, original); break;
            case ComponentKind.Template: CheckTemplate(overriding, original); break;
            case ComponentKind.Variable: Same(overriding, original, "as", "item()*", "the declared type of the variable"); break;
        }
    }

    private static void CheckFunction(XElement overriding, XElement original)
    {
        var a = overriding.Elements(Param).ToList();
        var b = original.Elements(Param).ToList();
        for (int i = 0; i < Math.Min(a.Count, b.Count); i++)
            if (TypeOf(a[i], "item()*") != TypeOf(b[i], "item()*")) throw Incompatible($"the type of argument {i + 1}");
        Same(overriding, original, "as", "item()*", "the result type");
        if (Determinism(overriding) != Determinism(original)) throw Incompatible("the new-each-time attribute");
    }

    private static string Determinism(XElement function) => function.Attribute("new-each-time")?.Value.Trim() switch
    {
        null => "maybe",
        "true" or "1" or "yes" => "yes",
        "false" or "0" or "no" => "no",
        var other => other,
    };

    private static void CheckTemplate(XElement overriding, XElement original)
    {
        Same(overriding, original, "as", "item()*", "the result type");
        var overridingParams = overriding.Elements(Param).ToList();
        var originalParams = original.Elements(Param).ToList();
        foreach (var o in originalParams)
        {
            var match = overridingParams.FirstOrDefault(p => ExpandedName(p) == ExpandedName(o));
            if (match == null) continue;   // an overriding template may leave out a parameter (override-t-001)
            if (TypeOf(match, "item()*") != TypeOf(o, "item()*")) throw Incompatible($"the type of the parameter {o.Attribute("name")?.Value}");
            if (Flag(match, "tunnel") != Flag(o, "tunnel")) throw Incompatible($"the tunnel attribute of the parameter {o.Attribute("name")?.Value}");
            if (Flag(match, "required") != Flag(o, "required")) throw Incompatible($"the required attribute of the parameter {o.Attribute("name")?.Value}");
        }
        foreach (var p in overridingParams)
            if (!originalParams.Any(o => ExpandedName(o) == ExpandedName(p)) && Flag(p, "required"))
                throw Incompatible($"the parameter {p.Attribute("name")?.Value}, which is required but not a parameter of the overridden template");
        var a = overriding.Element(ContextItem);
        var b = original.Element(ContextItem);
        string useA = a?.Attribute("use")?.Value.Trim() ?? "optional", useB = b?.Attribute("use")?.Value.Trim() ?? "optional";
        if (useA != useB) throw Incompatible("the use attribute of xsl:context-item");
        string typeA = a == null ? "item()" : TypeOf(a, "item()"), typeB = b == null ? "item()" : TypeOf(b, "item()");
        if (typeA != typeB) throw Incompatible("the required type of the context item");
    }

    private static void Same(XElement overriding, XElement original, string attribute, string defaultValue, string what)
    {
        if (TypeOf(overriding, defaultValue, attribute) != TypeOf(original, defaultValue, attribute)) throw Incompatible(what);
    }

    private static XsltStaticException Incompatible(string what) => new("XTSE3070", $"The signature of the overriding component is not compatible with the overridden one: {what} differs");

    private static bool Flag(XElement el, string attribute) => el.Attribute(attribute)?.Value.Trim() is "yes" or "true" or "1";

    private static string ExpandedName(XElement el) => Normalize(el, el.Attribute("name")?.Value ?? "");

    private static string TypeOf(XElement el, string defaultValue, string attribute = "as") => Normalize(el, el.Attribute(attribute)?.Value ?? defaultValue);

    /// <summary>The text of a type or name with the prefixes replaced by the namespace URIs and the whitespace removed, so that two declarations can be compared.</summary>
    private static string Normalize(XElement context, string text) =>
        Prefixed().Replace(Regex.Replace(text.Trim(), @"\s+", ""), m =>
            context.GetNamespaceOfPrefix(m.Groups[1].Value) is { } ns ? $"Q{{{ns.NamespaceName}}}{m.Groups[2].Value}" : m.Value);
}
