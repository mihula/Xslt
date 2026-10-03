using System.Numerics;
using System.Xml.Linq;
using Xslt.Schema.Components;
using Xslt.XPath.Schema;
using Xslt.XPath.Xdm;

namespace Xslt.Schema.Loading;

internal sealed partial class SchemaCompilation
{
    private static readonly Dictionary<string, HashSet<string>> WordSets = [];

    private const int MaxWordSets = 1024;

    private static HashSet<string> Words(string s)
    {
        lock (WordSets)
        {
            // SECREV2 (suspected): a cache keyed by text that schemas supply must not grow without bound in a long-lived host; the entries are cheap to rebuild.
            if (!WordSets.TryGetValue(s, out var set))
            {
                if (WordSets.Count >= MaxWordSets) WordSets.Clear();
                WordSets[s] = set = new(s.Split(' ', StringSplitOptions.RemoveEmptyEntries), StringComparer.Ordinal);
            }
            return set;
        }
    }

    private const string Facets = "minExclusive minInclusive maxExclusive maxInclusive totalDigits fractionDigits length minLength maxLength enumeration whiteSpace pattern";

    /// <summary>
    /// The structural part of the schema for schemas: the attributes (no namespace) allowed on <paramref name="el"/> and the required ones, the children allowed
    /// and xs:annotation only first. Unknown or misplaced items are s4s-* diagnostics; foreign-namespace attributes are ignored.
    /// </summary>
    private void Check(SchemaDoc doc, XElement el, string allowed, string required, string children)
    {
        string name = el.Name.LocalName;
        var allow = Words(allowed);
        foreach (var a in el.Attributes())
        {
            if (a.IsNamespaceDeclaration || a.Name.Namespace != XNamespace.None) continue;
            if (!allow.Contains(a.Name.LocalName)) Report("s4s-att-not-allowed", doc, a, name, a.Name.LocalName);
        }
        foreach (var r in Words(required))
            if (el.Attribute(r) == null) Report("s4s-att-must-appear", doc, el, name, r);
        var kids = Words(children);
        bool first = true;
        foreach (var c in el.Elements())
        {
            string local = c.Name.LocalName;
            if (c.Name.Namespace != Xs || !kids.Contains(local)) Report("s4s-elt-invalid-content.1", doc, c, name, local);
            else if (local == "annotation" && !first && name is not ("schema" or "redefine")) Report("s4s-elt-invalid-content.2", doc, c, name);
            first = false;
        }
    }

    private static string Collapse(string s) => string.Join(' ', s.Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries));

    private bool? ParseForm(SchemaDoc doc, XElement el, string attr)
    {
        var a = el.Attribute(attr);
        if (a == null) return null;
        string v = a.Value.Trim();
        if (v == "qualified") return true;
        if (v == "unqualified") return false;
        Report("s4s-att-invalid-value", doc, a, el.Name.LocalName, attr, a.Value);
        return null;
    }

    private bool ParseBool(SchemaDoc doc, XElement el, string attr, bool dflt)
    {
        var a = el.Attribute(attr);
        if (a == null) return dflt;
        switch (a.Value.Trim())
        {
            case "true" or "1": return true;
            case "false" or "0": return false;
        }
        Report("s4s-att-invalid-value", doc, a, el.Name.LocalName, attr, a.Value);
        return dflt;
    }

    /// <summary>minOccurs and maxOccurs: non-negative integers; maxOccurs may be "unbounded" (<see cref="XsdParticle.Unbounded"/>).</summary>
    private (int Min, int Max) ParseOccurs(SchemaDoc doc, XElement el, bool allowed = true)
    {
        int min = 1, max = 1;
        if (el.Attribute("minOccurs") is { } a)
        {
            if (TryNonNegative(a.Value, out var n)) min = n;
            else Report("s4s-att-invalid-value", doc, a, el.Name.LocalName, "minOccurs", a.Value);
        }
        if (el.Attribute("maxOccurs") is { } b)
        {
            string v = b.Value.Trim();
            if (v == "unbounded") max = XsdParticle.Unbounded;
            else if (TryNonNegative(v, out var n)) max = n;
            else Report("s4s-att-invalid-value", doc, b, el.Name.LocalName, "maxOccurs", b.Value);
        }
        if (max != XsdParticle.Unbounded && min > max && !(max == 0 && el.Attribute("minOccurs") == null))
        {
            Report("p-props-correct.2.1", doc, el, min, max);
            min = max;
        }
        else if (max == 0 && el.Attribute("minOccurs") == null) min = 0;
        return (min, max);
    }

    private static bool TryNonNegative(string text, out int n)
    {
        n = 0;
        string v = text.Trim();
        if (v.StartsWith('+')) v = v[1..];
        if (v.Length == 0 || !v.All(char.IsAsciiDigit)) return false;
        n = BigInteger.Parse(v) > int.MaxValue ? int.MaxValue : int.Parse(v);
        return true;
    }

    /// <summary>A <c>block</c>, <c>final</c> or default list: <c>#all</c> or tokens of the allowed set; <c>#all</c> yields the allowed set.</summary>
    private DerivationSet ParseDerivationSet(SchemaDoc doc, XElement el, string attr, string value, DerivationSet allowedSet)
    {
        string v = Collapse(value);
        if (v == "#all") return allowedSet;
        var set = DerivationSet.None;
        foreach (var tok in v.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var one = tok switch
            {
                "extension" => DerivationSet.Extension, "restriction" => DerivationSet.Restriction, "substitution" => DerivationSet.Substitution,
                "list" => DerivationSet.List, "union" => DerivationSet.Union, _ => DerivationSet.None,
            };
            if (one == DerivationSet.None || (allowedSet & one) == 0) { Report("s4s-att-invalid-value", doc, el.Attribute(attr) ?? (XObject)el, el.Name.LocalName, attr, value); return DerivationSet.None; }
            set |= one;
        }
        return set;
    }

    /// <summary>The block set of a declaration or type: the attribute, else the schema's blockDefault limited to <paramref name="allowedSet"/>.</summary>
    private DerivationSet BlockOf(SchemaDoc doc, XElement el, DerivationSet allowedSet)
    {
        if (el.Attribute("block") is { } a) return ParseDerivationSet(doc, el, "block", a.Value, allowedSet);
        return doc.BlockDefault == null ? DerivationSet.None : ParseDerivationSetQuiet(doc.BlockDefault, allowedSet);
    }

    private DerivationSet FinalOf(SchemaDoc doc, XElement el, DerivationSet allowedSet)
    {
        if (el.Attribute("final") is { } a) return ParseDerivationSet(doc, el, "final", a.Value, allowedSet);
        return doc.FinalDefault == null ? DerivationSet.None : ParseDerivationSetQuiet(doc.FinalDefault, allowedSet);
    }

    /// <summary>A schema default list restricted to the tokens that apply to the component (the invalid tokens were reported once for the schema element).</summary>
    private static DerivationSet ParseDerivationSetQuiet(string value, DerivationSet allowedSet)
    {
        string v = Collapse(value);
        if (v == "#all") return allowedSet;
        var set = DerivationSet.None;
        foreach (var tok in v.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            set |= tok switch
            {
                "extension" => DerivationSet.Extension, "restriction" => DerivationSet.Restriction, "substitution" => DerivationSet.Substitution,
                "list" => DerivationSet.List, "union" => DerivationSet.Union, _ => DerivationSet.None,
            } & allowedSet;
        return set;
    }

    private string? NCNameAttr(SchemaDoc doc, XElement el, string attr)
    {
        var a = el.Attribute(attr);
        if (a == null) return null;
        string v = a.Value.Trim();
        if (IsNCName(v)) return v;
        Report("s4s-att-invalid-value", doc, a, el.Name.LocalName, attr, a.Value);
        return null;
    }

    // ---------------------------------------------------------------- QNames

    private static Dictionary<string, string> InScopeNamespaces(XElement el)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        for (XElement? e = el; e != null; e = e.Parent)
            foreach (var a in e.Attributes())
            {
                if (!a.IsNamespaceDeclaration) continue;
                string prefix = a.Name.Namespace == XNamespace.None ? "" : a.Name.LocalName;
                map.TryAdd(prefix, a.Value);
            }
        map.TryAdd("xml", XmlNs);
        return map;
    }

    /// <summary>Resolves a QName in an attribute value against the in-scope namespaces of <paramref name="el"/> (unprefixed: the default namespace); chameleon documents map the absent namespace to their target namespace.</summary>
    private bool TryQName(SchemaDoc doc, XElement el, string attr, string text, out QName q, bool report = true)
    {
        q = default;
        string t = text.Trim();
        int colon = t.IndexOf(':');
        string prefix = colon < 0 ? "" : t[..colon];
        string local = colon < 0 ? t : t[(colon + 1)..];
        if (!IsNCName(local) || (colon >= 0 && !IsNCName(prefix)))
        {
            if (report) Report("s4s-att-invalid-value", doc, el.Attribute(attr) ?? (XObject)el, el.Name.LocalName, attr, text);
            return false;
        }
        string ns;
        if (colon < 0) ns = el.GetDefaultNamespace().NamespaceName;
        else if (el.GetNamespaceOfPrefix(prefix) is { } n) ns = n.NamespaceName;
        else
        {
            if (report) Report("src-resolve", doc, el.Attribute(attr) ?? (XObject)el, text);
            return false;
        }
        if (ns.Length == 0 && doc.Chameleon) ns = doc.Tns;
        q = new QName(ns, local, prefix);
        if (report) CheckVisible(doc, el, attr, q, t);
        return true;
    }

    private void CheckVisible(SchemaDoc doc, XElement el, string attr, QName q, string text)
    {
        string ns = q.Namespace;
        if (ns == XsNs || ns == XmlNs || ns == doc.Tns || doc.Imports.Namespaces.Contains(ns)) return;
        if (ns.Length == 0) Report("src-resolve.4.1", doc, el.Attribute(attr) ?? (XObject)el, text);
        else Report("src-resolve.4.2", doc, el.Attribute(attr) ?? (XObject)el, text, ns);
    }

    /// <summary>Looks up a top-level definition; inside a redefinition the self reference resolves to the redefined original.</summary>
    private Def? LookupDef(Dictionary<QName, Def> registry, string kind, QName q)
    {
        if (_current is { Original: not null } c && c.Name == q && (c.Kind == kind || (c.IsType && kind == "type"))) return c.Original;
        return registry.TryGetValue(q, out var d) ? d : null;
    }

    private Def? _current;

    /// <summary>Starts (or finds finished) the definition of <paramref name="d"/>; false when it is in progress, which means a circular definition.</summary>
    private bool EnsureDefined(Def d)
    {
        if (d.State == DefState.Done) return true;
        if (d.State == DefState.InProgress) return false;
        d.State = DefState.InProgress;
        var saved = _current;
        _current = d;
        try
        {
            switch (d.Kind)
            {
                case "simpleType": DefineSimpleType(d.Doc, d.El, (XsdSimpleType)d.Component, d); break;
                case "complexType": DefineComplexType(d.Doc, d.El, (XsdComplexType)d.Component, d); break;
                case "element": DefineElement(d.Doc, d.El, (XsdElementDecl)d.Component, true); break;
                case "attribute": DefineAttribute(d.Doc, d.El, (XsdAttributeDecl)d.Component, true); break;
                case "group": DefineGroup(d); break;
                case "attributeGroup": DefineAttributeGroup(d); break;
                default: DefineNotation(d); break;
            }
        }
        finally { _current = saved; d.State = DefState.Done; }
        return true;
    }

    private static readonly ISchemaType AnyType = BuiltInSchemaContext.Instance.AnyType;
    private static readonly ISchemaType AnySimpleType = BuiltInSchemaContext.Instance.AnySimpleType;

    private bool TryBuiltIn(QName q, out ISchemaType type)
    {
        if (_options.BuiltInTypes is { } p && p.TryGetType(q, out type)) return true;
        if (q.Namespace == XsNs && BuiltInSchemaContext.Instance.TryGetType(q, out type)) return true;
        type = null!;
        return false;
    }

    /// <summary>Resolves a type reference (attribute <paramref name="attr"/> of <paramref name="el"/>). Reports src-resolve and returns null when unknown. A named simple or complex type is not yet defined (a shell) unless <paramref name="define"/>.</summary>
    private ISchemaType? ResolveType(SchemaDoc doc, XElement el, string attr, bool define, out Def? def)
    {
        def = null;
        var a = el.Attribute(attr);
        if (a == null || !TryQName(doc, el, attr, a.Value, out var q)) return null;
        if (TryBuiltIn(q, out var builtIn)) return builtIn;
        def = LookupDef(_types, "type", q);
        if (def == null)
        {
            Report("src-resolve", doc, a, a.Value.Trim());
            return null;
        }
        if (define) EnsureDefined(def); // a circular reference leaves def.State == InProgress: the caller reports it with the right id
        return (ISchemaType)def.Component;
    }

    private void DefineNotation(Def d)
    {
        var n = (XsdNotation)d.Component;
        Check(d.Doc, d.El, "id name public system", "name", "annotation");
        n.PublicId = d.El.Attribute("public")?.Value;
        n.SystemId = d.El.Attribute("system")?.Value;
    }
}
