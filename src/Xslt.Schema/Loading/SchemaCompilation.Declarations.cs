using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xslt.Schema.Components;
using Xslt.XPath.Schema;
using Xslt.XPath.Xdm;

namespace Xslt.Schema.Loading;

internal sealed partial class SchemaCompilation
{
    private readonly List<(XsdElementDecl Decl, XElement El, SchemaDoc Doc)> _inheritType = [];
    private readonly List<(string Label, List<XsdAttributeUse> Uses, string Kind, SchemaComponent Owner)> _idChecks = [];
    private readonly List<XsdIdentityConstraint> _keyrefs = [];

    // ---------------------------------------------------------------- elements

    private const string ElementChildren = "annotation simpleType complexType unique key keyref";

    private void DefineElement(SchemaDoc doc, XElement el, XsdElementDecl decl, bool global)
    {
        if (global) Check(doc, el, "id name type substitutionGroup default fixed nillable abstract block final", "name", ElementChildren);
        else Check(doc, el, "id name type minOccurs maxOccurs default fixed nillable block form ref", "", ElementChildren);
        string label = decl.Name.ToString();
        var inlineSimple = el.Elements(Xs + "simpleType").FirstOrDefault();
        var inlineComplex = el.Elements(Xs + "complexType").FirstOrDefault();
        bool hasType = el.Attribute("type") != null;
        if (inlineSimple != null && inlineComplex != null) Report("s4s-elt-invalid-content.1", doc, inlineComplex, "element", "complexType");
        if (hasType && (inlineSimple != null || inlineComplex != null)) Report("src-element.3", doc, el, label);

        ISchemaType? type = null;
        if (hasType) type = ResolveType(doc, el, "type", false, out _);
        else if (inlineSimple != null) type = DefineLocalSimple(doc, inlineSimple);
        else if (inlineComplex != null) type = DefineLocalComplex(doc, inlineComplex);
        if (type != null) decl.Type = type;
        else if (!hasType && global && el.Attribute("substitutionGroup") != null) _inheritType.Add((decl, el, doc));
        else decl.Type = AnyType;

        decl.Nillable = ParseBool(doc, el, "nillable", false);
        decl.Abstract = global && ParseBool(doc, el, "abstract", false);
        decl.Default = el.Attribute("default")?.Value;
        decl.Fixed = el.Attribute("fixed")?.Value;
        if (decl.Default != null && decl.Fixed != null) Report("src-element.1", doc, el, label);
        decl.Block = BlockOf(doc, el, DerivationSet.Extension | DerivationSet.Restriction | DerivationSet.Substitution);
        decl.Final = global ? FinalOf(doc, el, DerivationSet.Extension | DerivationSet.Restriction) : DerivationSet.None;
        if (!global) decl.Qualified = decl.Name.Namespace.Length > 0;
        else
        {
            decl.Qualified = true;
            if (el.Attribute("substitutionGroup") is { } sg && TryQName(doc, el, "substitutionGroup", sg.Value, out var hq))
            {
                if (LookupDef(_elements, "element", hq) is { } head) decl.SubstitutionGroup = (XsdElementDecl)head.Component;
                else Report("src-resolve", doc, sg, sg.Value.Trim());
            }
        }
        foreach (var c in el.Elements())
            if (c.Name.Namespace == Xs && c.Name.LocalName is "unique" or "key" or "keyref") DefineConstraint(doc, c, decl);
        _elementDecls.Add(decl);
    }

    /// <summary>An element particle: a local declaration or a reference to a global one. Null when the reference cannot be resolved.</summary>
    private XsdElementDecl? BuildElementTerm(SchemaDoc doc, XElement el)
    {
        bool hasName = el.Attribute("name") != null, hasRef = el.Attribute("ref") != null;
        if (hasName == hasRef) Report("src-element.2.1", doc, el, el.Attribute("name")?.Value ?? el.Attribute("ref")?.Value ?? "");
        if (hasRef)
        {
            Check(doc, el, "id ref minOccurs maxOccurs name type nillable default fixed form block", "", ElementChildren);
            if (hasName == false)
            {
                foreach (var a in new[] { "type", "nillable", "default", "fixed", "form", "block" })
                    if (el.Attribute(a) != null) Report("src-element.2.2", doc, el, el.Attribute("ref")!.Value.Trim(), a);
                foreach (var c in el.Elements())
                    if (c.Name.Namespace == Xs && c.Name.LocalName is "simpleType" or "complexType" or "unique" or "key" or "keyref")
                        Report("src-element.2.2", doc, c, el.Attribute("ref")!.Value.Trim(), c.Name.LocalName);
            }
            var ra = el.Attribute("ref")!;
            if (!TryQName(doc, el, "ref", ra.Value, out var q)) return null;
            var def = LookupDef(_elements, "element", q);
            if (def == null) { Report("src-resolve", doc, ra, ra.Value.Trim()); return null; }
            return (XsdElementDecl)def.Component;
        }
        string? name = NCNameAttr(doc, el, "name");
        if (name == null) { if (!hasName) return null; name = "_"; }
        bool qualified = ParseForm(doc, el, "form") ?? doc.ElementQualified;
        var decl = new XsdElementDecl { Name = new QName(qualified ? doc.Tns : "", name), Scope = DeclarationScope.Local };
        Locate(decl, doc, el);
        DefineElement(doc, el, decl, false);
        return decl;
    }

    // ---------------------------------------------------------------- attributes

    private void DefineAttribute(SchemaDoc doc, XElement el, XsdAttributeDecl decl, bool global)
    {
        if (global) Check(doc, el, "id name type default fixed", "name", "annotation simpleType");
        else Check(doc, el, "id name type use default fixed form ref", "", "annotation simpleType");
        string label = "@" + decl.Name;
        var inline = el.Elements(Xs + "simpleType").FirstOrDefault();
        bool hasType = el.Attribute("type") != null;
        if (hasType && inline != null) Report("src-attribute.4", doc, el, label);
        ISchemaType? type = null;
        if (hasType) type = ResolveType(doc, el, "type", false, out _);
        else if (inline != null) type = DefineLocalSimple(doc, inline);
        if (type != null && type.Kind != SchemaTypeKind.Simple) { Report("cos-st-restricts.1.1", doc, el, type.Name.Local); type = null; }
        decl.Type = type ?? AnySimpleType;
        decl.Default = el.Attribute("default")?.Value;
        decl.Fixed = el.Attribute("fixed")?.Value;
        if (decl.Default != null && decl.Fixed != null) Report("src-attribute.1", doc, el, label);
        decl.Qualified = decl.Name.Namespace.Length > 0;
        if (decl.Name.Namespace.Length == 0 && decl.Name.Local == "xmlns") Report("no-xmlns", doc, el);
        if (decl.Name.Namespace == XsiNs) Report("no-xsi", doc, el);
        _attributeDecls.Add(decl);
    }

    private XsdAttributeUse? BuildAttributeUse(SchemaDoc doc, XElement el)
    {
        bool hasName = el.Attribute("name") != null, hasRef = el.Attribute("ref") != null;
        if (hasName == hasRef) Report("src-attribute.3.1", doc, el);
        string? useText = el.Attribute("use")?.Value.Trim();
        if (useText != null && useText is not ("optional" or "required" or "prohibited")) Report("s4s-att-invalid-value", doc, el.Attribute("use"), "attribute", "use", useText);
        var use = new XsdAttributeUse { Required = useText == "required", Prohibited = useText == "prohibited" };
        Locate(use, doc, el);
        if (el.Attribute("default") != null && useText != null && useText != "optional") Report("src-attribute.2", doc, el, el.Attribute("name")?.Value ?? el.Attribute("ref")?.Value);
        if (hasRef)
        {
            Check(doc, el, "id ref use default fixed name type form", "", "annotation simpleType");
            if (!hasName)
            {
                foreach (var a in new[] { "type", "form" })
                    if (el.Attribute(a) != null) Report("src-attribute.3.2", doc, el, el.Attribute("ref")!.Value.Trim(), a);
                if (el.Elements(Xs + "simpleType").Any()) Report("src-attribute.3.2", doc, el, el.Attribute("ref")!.Value.Trim(), "simpleType");
            }
            var ra = el.Attribute("ref")!;
            if (!TryQName(doc, el, "ref", ra.Value, out var q)) return null;
            XsdAttributeDecl? decl = null;
            if (LookupDef(_attributes, "attribute", q) is { } def) { EnsureDefined(def); decl = (XsdAttributeDecl)def.Component; }
            else if (q.Namespace == XmlNs) decl = XmlAttribute(q.Local);
            if (decl == null) { Report("src-resolve", doc, ra, ra.Value.Trim()); return null; }
            use.Declaration = decl;
            use.Default = el.Attribute("default")?.Value ?? (el.Attribute("fixed") == null ? decl.Default : null);
            use.Fixed = el.Attribute("fixed")?.Value ?? (el.Attribute("default") == null ? decl.Fixed : null);
            return use;
        }
        string? name = NCNameAttr(doc, el, "name");
        if (name == null) { if (!hasName) return null; name = "_"; }
        bool qualified = ParseForm(doc, el, "form") ?? doc.AttributeQualified;
        var d = new XsdAttributeDecl { Name = new QName(qualified ? doc.Tns : "", name), Scope = DeclarationScope.Local };
        Locate(d, doc, el);
        DefineAttribute(doc, el, d, false);
        use.Declaration = d;
        use.Default = d.Default;
        use.Fixed = d.Fixed;
        return use;
    }

    private readonly Dictionary<string, XsdAttributeDecl> _xmlAttributes = [];

    /// <summary>The attributes of the XML namespace (xml:lang and friends) when no schema document for it was loaded.</summary>
    private XsdAttributeDecl? XmlAttribute(string local)
    {
        if (_xmlAttributes.TryGetValue(local, out var d)) return d;
        ISchemaType? type = local switch
        {
            "lang" => BuiltIn("language"), "space" => SpaceType(), "base" => BuiltIn("anyURI"), "id" => BuiltIn("ID"), _ => null,
        };
        if (type == null) return null;
        return _xmlAttributes[local] = new XsdAttributeDecl { Name = new QName(XmlNs, local, "xml"), Type = type, Qualified = true };

        static ISchemaType BuiltIn(string n) { BuiltInSchemaContext.Instance.TryGetType(new QName(XsNs, n), out var t); return t; }
        XsdSimpleType SpaceType()
        {
            var t = new XsdSimpleType { Name = new QName("", "") };
            ApplyRestriction(t, BuiltIn("NCName"));
            t.Facets.Enumeration.Add(new EnumerationValue("default"));
            t.Facets.Enumeration.Add(new EnumerationValue("preserve"));
            _simpleTypes.Add(t);
            return t;
        }
    }

    private void DefineAttributeGroup(Def d)
    {
        var g = (XsdAttributeGroup)d.Component;
        Check(d.Doc, d.El, "id name", "name", "annotation attribute attributeGroup anyAttribute");
        if (d.Original != null)
        {
            int self = d.El.Elements(Xs + "attributeGroup").Count(e => e.Attribute("ref") is { } r && TryQName(d.Doc, e, "ref", r.Value, out var q, false) && q == d.Name);
            if (self > 1) Report("src-redefine.7.1", d.Doc, d.El, d.Name.Local);
        }
        CollectAttributes(d.Doc, d.El, g.AttributeUses, d.Name.ToString(), out var wc, "ag", g);
        g.AttributeWildcard = wc;
    }

    private void CollectAttributes(SchemaDoc doc, XElement container, List<XsdAttributeUse> uses, string label, out XsdWildcard? wildcard, string kind, SchemaComponent? owner = null)
    {
        var wildcards = new List<XsdWildcard>();
        XsdWildcard? own = null;
        foreach (var c in container.Elements())
        {
            if (c.Name.Namespace != Xs) continue;
            switch (c.Name.LocalName)
            {
                case "attribute":
                    if (BuildAttributeUse(doc, c) is { } u) AddUse(doc, c, uses, u, label, kind);
                    break;
                case "attributeGroup":
                    Check(doc, c, "id ref", "ref", "annotation");
                    if (c.Attribute("ref") is not { } ra || !TryQName(doc, c, "ref", ra.Value, out var q)) break;
                    var def = LookupDef(_attributeGroups, "attributeGroup", q);
                    if (def == null) { Report("src-resolve", doc, ra, ra.Value.Trim()); break; }
                    EnsureDefined(def);
                    if (def.State == DefState.InProgress) { Report("src-attribute_group.3", doc, c, q.Local); break; }
                    var ag = (XsdAttributeGroup)def.Component;
                    foreach (var gu in ag.AttributeUses) AddUse(doc, c, uses, gu, label, kind);
                    if (ag.AttributeWildcard != null) wildcards.Add(ag.AttributeWildcard);
                    break;
                case "anyAttribute":
                    own = BuildWildcard(doc, c, true);
                    break;
            }
        }
        if (own != null) wildcards.Insert(0, own);
        wildcard = null;
        foreach (var w in wildcards) wildcard = wildcard == null ? w : IntersectWildcards(wildcard, w);
        _idChecks.Add((label, uses, kind, owner ?? new XsdAttributeGroup()));
    }

    private void AddUse(SchemaDoc doc, XElement at, List<XsdAttributeUse> uses, XsdAttributeUse u, string label, string kind)
    {
        if (uses.Any(x => x.Declaration.Name == u.Declaration.Name)) Report(kind == "ct" ? "ct-props-correct.4" : "ag-props-correct.2", doc, at, u.Declaration.Name.ToString(), label);
        else uses.Add(u);
    }

    // ---------------------------------------------------------------- groups and particles

    private void DefineGroup(Def d)
    {
        var def = (XsdGroupDefinition)d.Component;
        Check(d.Doc, d.El, "id name", "name", "annotation all choice sequence");
        var body = d.El.Elements().FirstOrDefault(e => e.Name.Namespace == Xs && e.Name.LocalName is "all" or "choice" or "sequence");
        if (body == null) { Report("s4s-elt-missing-content", d.Doc, d.El, "group", "all, choice or sequence"); return; }
        if (d.Original != null)
        {
            var refs = d.El.Descendants(Xs + "group").Where(e => e.Attribute("ref") is { } r && TryQName(d.Doc, e, "ref", r.Value, out var q, false) && q == d.Name).ToList();
            if (refs.Count > 1) Report("src-redefine.6.1.1", d.Doc, d.El, d.Name.Local);
            else if (refs.Count == 1 && (refs[0].Attribute("minOccurs")?.Value.Trim() ?? "1") != "1" || refs.Count == 1 && (refs[0].Attribute("maxOccurs")?.Value.Trim() ?? "1") != "1")
                Report("src-redefine.6.1.2", d.Doc, d.El, d.Name.Local);
        }
        var built = BuildParticle(d.Doc, body, topLevel: true, allowOccurs: false);
        if (built?.Term is XsdModelGroup mg)
        {
            def.Group.Compositor = mg.Compositor;
            def.Group.Particles.AddRange(mg.Particles);
        }
        else if (body.Name.LocalName == "choice") def.Group.Compositor = Compositor.Choice;
        else if (body.Name.LocalName == "all") def.Group.Compositor = Compositor.All;
    }

    private static bool IsParticleName(string n) => n is "element" or "group" or "choice" or "sequence" or "any" or "all";

    private XsdParticle? BuildParticle(SchemaDoc doc, XElement el, bool topLevel, bool allowOccurs = true)
    {
        string local = el.Name.LocalName;
        XsdParticle? p;
        switch (local)
        {
            case "element":
            {
                var (min, max) = ParseOccurs(doc, el);
                var term = BuildElementTerm(doc, el);
                if (term == null || max == 0) return null;
                p = new XsdParticle { MinOccurs = min, MaxOccurs = max, Term = term };
                break;
            }
            case "any":
            {
                Check(doc, el, "id namespace processContents minOccurs maxOccurs", "", "annotation");
                var (min, max) = ParseOccurs(doc, el);
                if (max == 0) return null;
                p = new XsdParticle { MinOccurs = min, MaxOccurs = max, Term = BuildWildcard(doc, el, false) };
                break;
            }
            case "group":
            {
                Check(doc, el, "id ref minOccurs maxOccurs", "ref", "annotation");
                var (min, max) = ParseOccurs(doc, el);
                if (el.Attribute("ref") is not { } ra || !TryQName(doc, el, "ref", ra.Value, out var q)) return null;
                var def = LookupDef(_groups, "group", q);
                if (def == null) { Report("src-resolve", doc, ra, ra.Value.Trim()); return null; }
                if (max == 0) return null;
                p = new XsdParticle { MinOccurs = min, MaxOccurs = max, Term = ((XsdGroupDefinition)def.Component).Group };
                break;
            }
            default: // sequence, choice, all
            {
                Check(doc, el, allowOccurs ? "id minOccurs maxOccurs" : "id", "", local == "all" ? "annotation element" : "annotation element group choice sequence any");
                var (min, max) = ParseOccurs(doc, el);
                var comp = local switch { "choice" => Compositor.Choice, "all" => Compositor.All, _ => Compositor.Sequence };
                var group = new XsdModelGroup { Compositor = comp };
                Locate(group, doc, el);
                foreach (var c in el.Elements())
                {
                    if (c.Name.Namespace != Xs || !IsParticleName(c.Name.LocalName) || c.Name.LocalName == "all") continue;
                    if (BuildParticle(doc, c, false) is { } child) group.Particles.Add(child);
                }
                if (comp == Compositor.All)
                {
                    if (!topLevel || max != 1 || min > 1) Report("cos-all-limited.1.2", doc, el);
                    foreach (var child in group.Particles)
                        if (child.Term is not XsdElementDecl || child.MaxOccurs is > 1 or XsdParticle.Unbounded) { Report("cos-all-limited.2", doc, el); break; }
                }
                if (max == 0) return null;
                if (group.Particles.Count == 0 && (comp != Compositor.Choice || min == 0)) return null;
                p = new XsdParticle { MinOccurs = min, MaxOccurs = max, Term = group };
                break;
            }
        }
        Locate(p, doc, el);
        return p;
    }

    private XsdWildcard BuildWildcard(SchemaDoc doc, XElement el, bool attribute)
    {
        if (attribute) Check(doc, el, "id namespace processContents", "", "annotation");
        var w = new XsdWildcard();
        Locate(w, doc, el);
        var pc = el.Attribute("processContents");
        if (pc != null)
        {
            switch (pc.Value.Trim())
            {
                case "strict": w.ProcessContents = ProcessContents.Strict; break;
                case "lax": w.ProcessContents = ProcessContents.Lax; break;
                case "skip": w.ProcessContents = ProcessContents.Skip; break;
                default: Report("s4s-att-invalid-value", doc, pc, el.Name.LocalName, "processContents", pc.Value); break;
            }
        }
        if (el.Attribute("namespace") is { } na)
        {
            var toks = Collapse(na.Value).Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (toks.Length == 1 && toks[0] == "##any") w.Variety = NamespaceConstraintVariety.Any;
            else if (toks.Length == 1 && toks[0] == "##other")
            {
                w.Variety = NamespaceConstraintVariety.Not;
                if (doc.Tns.Length > 0) w.Namespaces.Add(doc.Tns);
                w.Namespaces.Add("");
            }
            else if (toks.Length == 0 || toks.Any(t => t is "##any" or "##other")) Report("s4s-att-invalid-value", doc, na, el.Name.LocalName, "namespace", na.Value);
            else
            {
                w.Variety = NamespaceConstraintVariety.Enumeration;
                foreach (var t in toks)
                {
                    string ns = t == "##targetNamespace" ? doc.Tns : t == "##local" ? "" : t;
                    if (!w.Namespaces.Contains(ns)) w.Namespaces.Add(ns);
                }
            }
        }
        return w;
    }

    /// <summary>Intersection of two attribute wildcards (XSD 1.0 3.10.6); the process contents come from the first.</summary>
    private static XsdWildcard IntersectWildcards(XsdWildcard a, XsdWildcard b)
    {
        var r = new XsdWildcard { ProcessContents = a.ProcessContents, SourceUri = a.SourceUri, Line = a.Line };
        if (a.Variety == NamespaceConstraintVariety.Any) Copy(b);
        else if (b.Variety == NamespaceConstraintVariety.Any) Copy(a);
        else if (a.Variety == NamespaceConstraintVariety.Enumeration && b.Variety == NamespaceConstraintVariety.Enumeration)
        {
            r.Variety = NamespaceConstraintVariety.Enumeration;
            r.Namespaces.AddRange(a.Namespaces.Where(b.Namespaces.Contains));
        }
        else if (a.Variety == NamespaceConstraintVariety.Enumeration || b.Variety == NamespaceConstraintVariety.Enumeration)
        {
            var en = a.Variety == NamespaceConstraintVariety.Enumeration ? a : b;
            var not = en == a ? b : a;
            r.Variety = NamespaceConstraintVariety.Enumeration;
            r.Namespaces.AddRange(en.Namespaces.Where(n => !not.Namespaces.Contains(n)));
        }
        else Copy(a); // two "not" constraints: equal ones intersect to themselves; the unequal case is not expressible and is left to SC4's wildcard operations
        return r;

        void Copy(XsdWildcard w) { r.Variety = w.Variety; r.Namespaces.AddRange(w.Namespaces); }
    }

    // ---------------------------------------------------------------- identity constraints

    private static readonly Regex SelectorPath = new(@"^(\.//)?(((child::)?(\.|\*|[\p{L}_][\w.\-]*:\*|[\p{L}_][\w.\-]*(:[\p{L}_][\w.\-]*)?))(/((child::)?(\.|\*|[\p{L}_][\w.\-]*:\*|[\p{L}_][\w.\-]*(:[\p{L}_][\w.\-]*)?)))*)$", RegexOptions.CultureInvariant);
    private static readonly Regex FieldPath = new(@"^(\.//)?(((child::)?(\.|\*|[\p{L}_][\w.\-]*:\*|[\p{L}_][\w.\-]*(:[\p{L}_][\w.\-]*)?))/)*(((child::)?(\.|\*|[\p{L}_][\w.\-]*:\*|[\p{L}_][\w.\-]*(:[\p{L}_][\w.\-]*)?))|((@|attribute::)(\*|[\p{L}_][\w.\-]*:\*|[\p{L}_][\w.\-]*(:[\p{L}_][\w.\-]*)?)))$", RegexOptions.CultureInvariant);

    private static bool ValidXPath(string text, Regex r) =>
        text.Split('|').All(part => r.IsMatch(string.Concat(part.Where(c => !char.IsWhiteSpace(c)))));

    private void DefineConstraint(SchemaDoc doc, XElement c, XsdElementDecl owner)
    {
        string kind = c.Name.LocalName;
        Check(doc, c, kind == "keyref" ? "id name refer" : "id name", kind == "keyref" ? "name refer" : "name", "annotation selector field");
        string? name = NCNameAttr(doc, c, "name");
        var ic = new XsdIdentityConstraint
        {
            Name = new QName(doc.Tns, name ?? "_"),
            Category = kind switch { "key" => IdentityConstraintCategory.Key, "keyref" => IdentityConstraintCategory.KeyRef, _ => IdentityConstraintCategory.Unique },
        };
        Locate(ic, doc, c);
        foreach (var kv in InScopeNamespaces(c)) ic.Namespaces[kv.Key] = kv.Value;
        var selectors = c.Elements(Xs + "selector").ToList();
        if (selectors.Count == 0) Report("s4s-elt-missing-content", doc, c, kind, "selector");
        foreach (var s in selectors.Take(1))
        {
            Check(doc, s, "id xpath", "xpath", "annotation");
            ic.Selector = s.Attribute("xpath")?.Value ?? "";
            if (s.Attribute("xpath") != null && !ValidXPath(ic.Selector, SelectorPath)) Report("c-selector-xpath", doc, s, ic.Selector);
        }
        foreach (var s in selectors.Skip(1)) Report("s4s-elt-invalid-content.1", doc, s, kind, "selector");
        var fields = c.Elements(Xs + "field").ToList();
        if (fields.Count == 0) Report("s4s-elt-missing-content", doc, c, kind, "field");
        foreach (var f in fields)
        {
            Check(doc, f, "id xpath", "xpath", "annotation");
            string x = f.Attribute("xpath")?.Value ?? "";
            if (f.Attribute("xpath") != null && !ValidXPath(x, FieldPath)) Report("c-fields-xpath", doc, f, x);
            ic.Fields.Add(x);
        }
        if (kind == "keyref" && c.Attribute("refer") is { } ra && TryQName(doc, c, "refer", ra.Value, out var rq)) ic.ReferName = rq;
        if (name == null) return;
        if (!_constraints.TryAdd(ic.Name, ic)) { Report("sch-props-correct.2", doc, c, "identity constraint", name); return; }
        owner.IdentityConstraints.Add(ic);
        if (kind == "keyref") _keyrefs.Add(ic);
    }
}
