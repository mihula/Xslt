using System.Xml.Linq;
using Xslt.Schema.Components;
using Xslt.XPath.Schema;
using Xslt.XPath.Xdm;

namespace Xslt.Schema.Loading;

internal sealed partial class SchemaCompilation
{
    private static bool IsXs(XElement e, string local) => e.Name.Namespace == Xs && e.Name.LocalName == local;

    /// <summary>True for xs:ID and the types derived from it. Walks the base chain by hand: components built elsewhere may carry a default (null-named) QName, which the <c>IsDerivedFrom</c> extension does not tolerate.</summary>
    private static bool IsIdType(ISchemaType? t)
    {
        for (int guard = 0; t != null && guard < 1000; t = t.BaseType, guard++)
            if (t.Name.Local == "ID" && t.Name.Namespace == XsNs) return true;
        return false;
    }

    private static bool SameType(ISchemaType a, ISchemaType b) =>
        ReferenceEquals(a, b) || (!string.IsNullOrEmpty(a.Name.Local) && !string.IsNullOrEmpty(b.Name.Local) && a.Name == b.Name);

    private static bool Derived(ISchemaType t, ISchemaType ancestor)
    {
        for (int guard = 0; t != null && guard < 1000; t = t.BaseType!, guard++)
            if (SameType(t, ancestor)) return true;
        return false;
    }

    // ---------------------------------------------------------------- simple types

    private XsdSimpleType DefineLocalSimple(SchemaDoc doc, XElement el)
    {
        var t = new XsdSimpleType { Name = new QName("", "") };
        Locate(t, doc, el);
        DefineSimpleType(doc, el, t, null);
        return t;
    }

    private void DefineSimpleType(SchemaDoc doc, XElement el, XsdSimpleType t, Def? d)
    {
        Check(doc, el, d != null ? "id name final" : "id", d != null ? "name" : "", "annotation restriction list union");
        t.Final = FinalOf(doc, el, DerivationSet.List | DerivationSet.Union | DerivationSet.Restriction);
        var bodies = el.Elements().Where(e => e.Name.Namespace == Xs && e.Name.LocalName is "restriction" or "list" or "union").ToList();
        if (bodies.Count == 0)
        {
            Report("s4s-elt-missing-content", doc, el, "simpleType", "restriction, list or union");
            t.BaseType = AnySimpleType;
            _simpleTypes.Add(t);
            return;
        }
        var body = bodies[0];
        switch (body.Name.LocalName)
        {
            case "restriction": DefineSimpleRestriction(doc, body, t, d); break;
            case "list": DefineList(doc, body, t); break;
            default: DefineUnion(doc, body, t); break;
        }
        _simpleTypes.Add(t);
    }

    /// <summary>Sets variety, primitive and the list/union parts of <paramref name="t"/> from its base (restriction).</summary>
    private static void ApplyRestriction(XsdSimpleType t, ISchemaType bt)
    {
        t.BaseType = bt;
        t.Derivation = DerivationMethod.Restriction;
        t.Variety = bt.Variety == SimpleTypeVariety.None ? SimpleTypeVariety.Atomic : bt.Variety;
        t.PrimitiveType = bt.PrimitiveType;
        t.ItemType = bt.ItemType;
        t.Members.Clear();
        t.Members.AddRange(bt.MemberTypes);
    }

    private void DefineSimpleRestriction(SchemaDoc doc, XElement r, XsdSimpleType t, Def? d)
    {
        Check(doc, r, "id base", "", "annotation simpleType " + Facets);
        var inline = r.Elements(Xs + "simpleType").FirstOrDefault();
        bool hasBase = r.Attribute("base") != null;
        if (hasBase == (inline != null)) Report("src-simple-type.2", doc, r);
        ISchemaType? bt = null;
        if (hasBase)
        {
            bt = ResolveType(doc, r, "base", true, out var bd);
            if (bd is { State: DefState.InProgress }) { Report("st-props-correct.2", doc, r, t.Name.Local.Length > 0 ? t.Name.ToString() : "(anonymous)"); bt = null; }
        }
        else if (inline != null) bt = DefineLocalSimple(doc, inline);
        if (d?.Original != null && !(hasBase && TryQName(doc, r, "base", r.Attribute("base")!.Value, out var self, false) && self == d.Name))
            Report("src-redefine.5", doc, r, d.Name.Local);
        if (bt != null && bt.Kind != SchemaTypeKind.Simple)
        {
            Report("cos-st-restricts.1.1", doc, r, $"The type \'{bt.Name.Local}\' is not a simple type");
            bt = null;
        }
        bt ??= AnySimpleType;
        if (bt is XsdSimpleType b && (b.Final & DerivationSet.Restriction) != 0)
            Report("st-props-correct.3", doc, r, t.Name.Local.Length > 0 ? t.Name.ToString() : "(anonymous)", b.Name.ToString());
        ApplyRestriction(t, bt);
        ParseFacets(doc, r, t.Facets);
    }

    private void DefineList(SchemaDoc doc, XElement l, XsdSimpleType t)
    {
        Check(doc, l, "id itemType", "", "annotation simpleType");
        var inline = l.Elements(Xs + "simpleType").FirstOrDefault();
        bool hasItem = l.Attribute("itemType") != null;
        if (hasItem == (inline != null)) Report("src-simple-type.3", doc, l);
        ISchemaType? item = null;
        if (hasItem)
        {
            item = ResolveType(doc, l, "itemType", true, out var id);
            if (id is { State: DefState.InProgress }) { Report("st-props-correct.2", doc, l, t.Name.Local.Length > 0 ? t.Name.ToString() : "(anonymous)"); item = null; }
        }
        else if (inline != null) item = DefineLocalSimple(doc, inline);
        t.BaseType = AnySimpleType;
        t.Derivation = DerivationMethod.List;
        t.Variety = SimpleTypeVariety.List;
        t.ItemType = item?.Kind == SchemaTypeKind.Simple ? item : AnySimpleType;
        if (item != null && item.Kind != SchemaTypeKind.Simple) Report("cos-st-restricts.1.1", doc, l, $"The type \'{item.Name.Local}\' is not a simple type");
    }

    private void DefineUnion(SchemaDoc doc, XElement u, XsdSimpleType t)
    {
        Check(doc, u, "id memberTypes", "", "annotation simpleType");
        t.BaseType = AnySimpleType;
        t.Derivation = DerivationMethod.Union;
        t.Variety = SimpleTypeVariety.Union;
        bool any = false;
        if (u.Attribute("memberTypes") is { } mt)
        {
            foreach (var tok in Collapse(mt.Value).Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                any = true;
                if (!TryQName(doc, u, "memberTypes", tok, out var q)) continue;
                ISchemaType? m = null;
                if (TryBuiltIn(q, out var bi)) m = bi;
                else if (LookupDef(_types, "type", q) is { } md)
                {
                    EnsureDefined(md);
                    if (md.State == DefState.InProgress) { Report("st-props-correct.2", doc, u, t.Name.Local.Length > 0 ? t.Name.ToString() : "(anonymous)"); continue; }
                    m = (ISchemaType)md.Component;
                }
                else { Report("src-resolve", doc, mt, tok); continue; }
                if (m.Kind != SchemaTypeKind.Simple) { Report("cos-st-restricts.1.1", doc, u, $"The type \'{m.Name.Local}\' is not a simple type"); continue; }
                t.Members.Add(m);
            }
        }
        foreach (var inline in u.Elements(Xs + "simpleType")) { any = true; t.Members.Add(DefineLocalSimple(doc, inline)); }
        if (!any) Report("src-simple-type.4", doc, u);
    }

    private void ParseFacets(SchemaDoc doc, XElement r, FacetSet fs)
    {
        Dictionary<string, string>? shared = null;
        var seen = new HashSet<string>();
        List<string>? patterns = null;
        fs.PatternTimeout = _options.Security.RegexMatchTimeout;   // RT-09
        foreach (var f in r.Elements())
        {
            if (f.Name.Namespace != Xs) continue;
            string local = f.Name.LocalName;
            if (!Words(Facets).Contains(local)) continue;
            bool multi = local is "pattern" or "enumeration";
            Check(doc, f, multi ? "id value" : "id value fixed", "value", "annotation");
            var va = f.Attribute("value");
            if (va == null) continue;
            string raw = va.Value;
            if (!multi && !seen.Add(local)) { Report("src-single-facet-value", doc, f, $"The facet '{local}' is specified more than once"); continue; }
            if (!multi && ParseBool(doc, f, "fixed", false)) fs.Fixed.Add(local);
            switch (local)
            {
                case "length": fs.Length = FacetInt(doc, f, raw, false); break;
                case "minLength": fs.MinLength = FacetInt(doc, f, raw, false); break;
                case "maxLength": fs.MaxLength = FacetInt(doc, f, raw, false); break;
                case "totalDigits": fs.TotalDigits = FacetInt(doc, f, raw, true); break;
                case "fractionDigits": fs.FractionDigits = FacetInt(doc, f, raw, false); break;
                case "whiteSpace":
                    switch (raw.Trim())
                    {
                        case "preserve": fs.WhiteSpace = WhiteSpaceHandling.Preserve; break;
                        case "replace": fs.WhiteSpace = WhiteSpaceHandling.Replace; break;
                        case "collapse": fs.WhiteSpace = WhiteSpaceHandling.Collapse; break;
                        default: Report("s4s-att-invalid-value", doc, va, "whiteSpace", "value", raw); break;
                    }
                    break;
                case "maxInclusive": fs.MaxInclusive = raw; break;
                case "maxExclusive": fs.MaxExclusive = raw; break;
                case "minInclusive": fs.MinInclusive = raw; break;
                case "minExclusive": fs.MinExclusive = raw; break;
                case "pattern":
                    if (patterns == null) { patterns = []; fs.Patterns.Add(patterns); }
                    patterns.Add(raw);
                    break;
                case "enumeration":
                    var map = f.Attributes().Any(a => a.IsNamespaceDeclaration) ? InScopeNamespaces(f) : shared ??= InScopeNamespaces(r);
                    fs.Enumeration.Add(new EnumerationValue(raw, map));
                    break;
            }
        }
    }

    private int? FacetInt(SchemaDoc doc, XElement f, string raw, bool positive)
    {
        if (TryNonNegative(raw, out var n) && (!positive || n > 0)) return n;
        Report("s4s-att-invalid-value", doc, f.Attribute("value"), f.Name.LocalName, "value", raw);
        return null;
    }

    // ---------------------------------------------------------------- complex types

    private XsdComplexType DefineLocalComplex(SchemaDoc doc, XElement el)
    {
        var t = new XsdComplexType { Name = new QName("", "") };
        Locate(t, doc, el);
        DefineComplexType(doc, el, t, null);
        return t;
    }

    private void DefineComplexType(SchemaDoc doc, XElement el, XsdComplexType ct, Def? d)
    {
        Check(doc, el, d != null ? "id name mixed abstract block final" : "id mixed", d != null ? "name" : "",
            "annotation simpleContent complexContent group all choice sequence attribute attributeGroup anyAttribute");
        ct.Abstract = ParseBool(doc, el, "abstract", false);
        ct.Block = BlockOf(doc, el, DerivationSet.Extension | DerivationSet.Restriction);
        ct.Final = FinalOf(doc, el, DerivationSet.Extension | DerivationSet.Restriction);
        bool mixed = ParseBool(doc, el, "mixed", false);
        string label = ct.Name.Local.Length > 0 ? ct.Name.ToString() : "(anonymous)";
        var simple = el.Elements(Xs + "simpleContent").FirstOrDefault();
        var complex = el.Elements(Xs + "complexContent").FirstOrDefault();
        if (simple != null && complex != null) Report("s4s-elt-invalid-content.1", doc, complex, "complexType", "complexContent");

        if (simple != null) DefineSimpleContent(doc, simple, ct, d, label);
        else if (complex != null) DefineComplexContent(doc, complex, ct, d, label, mixed);
        else
        {
            // Shorthand: a restriction of xs:anyType with the particle and attributes written here.
            ct.BaseType = AnyType;
            ct.Derivation = DerivationMethod.Restriction;
            if (d?.Original != null) Report("src-redefine.5", doc, el, d.Name.Local);
            FillContent(doc, el, ct, mixed, label, false);
        }
        _complexTypes.Add(ct);
    }

    private void DefineComplexContent(SchemaDoc doc, XElement cc, XsdComplexType ct, Def? d, string label, bool mixedOnType)
    {
        Check(doc, cc, "id mixed", "", "annotation restriction extension");
        bool mixed = cc.Attribute("mixed") != null ? ParseBool(doc, cc, "mixed", false) : mixedOnType;
        var deriv = cc.Elements().FirstOrDefault(e => e.Name.Namespace == Xs && e.Name.LocalName is "restriction" or "extension");
        if (deriv == null)
        {
            Report("s4s-elt-missing-content", doc, cc, "complexContent", "restriction or extension");
            ct.BaseType = AnyType;
            return;
        }
        bool extension = deriv.Name.LocalName == "extension";
        Check(doc, deriv, "id base", "base", "annotation group all choice sequence attribute attributeGroup anyAttribute");
        var bt = ResolveBaseType(doc, deriv, ct, d, label);
        if (bt != null && bt.Kind != SchemaTypeKind.Complex)
        {
            Report("src-ct.1", doc, deriv, bt.Name.Local);
            bt = null;
        }
        bt ??= AnyType;
        CheckBaseFinal(doc, deriv, bt, extension, label);
        ct.BaseType = bt;
        ct.Derivation = extension ? DerivationMethod.Extension : DerivationMethod.Restriction;
        FillContent(doc, deriv, ct, mixed, label, extension);
    }

    private void DefineSimpleContent(SchemaDoc doc, XElement sc, XsdComplexType ct, Def? d, string label)
    {
        Check(doc, sc, "id", "", "annotation restriction extension");
        var deriv = sc.Elements().FirstOrDefault(e => e.Name.Namespace == Xs && e.Name.LocalName is "restriction" or "extension");
        ct.Content = ComplexContentKind.Simple;
        if (deriv == null)
        {
            Report("s4s-elt-missing-content", doc, sc, "simpleContent", "restriction or extension");
            ct.BaseType = AnyType;
            ct.SimpleContentType = AnySimpleType;
            return;
        }
        bool extension = deriv.Name.LocalName == "extension";
        Check(doc, deriv, "id base", "base", extension ? "annotation attribute attributeGroup anyAttribute"
            : "annotation simpleType " + Facets + " attribute attributeGroup anyAttribute");
        var bt = ResolveBaseType(doc, deriv, ct, d, label);
        ISchemaType? content = null;
        if (bt is XsdComplexType { Content: ComplexContentKind.Simple } bc) content = bc.SimpleContentType;
        else if (bt is XsdComplexType { Content: ComplexContentKind.Mixed } mixedBase && !extension && IsEmptiable(mixedBase.Particle)) content = AnySimpleType; // restriction of mixed content with an emptiable particle: the inline simpleType gives the content type
        else if (bt != null && bt.Kind == SchemaTypeKind.Simple && extension) content = bt;
        else if (bt != null) Report("src-ct.2.1", doc, deriv, bt.Name.Local);
        bt ??= AnyType;
        CheckBaseFinal(doc, deriv, bt, extension, label);
        ct.BaseType = bt;
        ct.Derivation = extension ? DerivationMethod.Extension : DerivationMethod.Restriction;
        content ??= AnySimpleType;
        if (!extension)
        {
            var inline = deriv.Elements(Xs + "simpleType").FirstOrDefault();
            bool facets = deriv.Elements().Any(e => e.Name.Namespace == Xs && Words(Facets).Contains(e.Name.LocalName));
            if (inline != null || facets)
            {
                var baseForFacets = inline != null ? DefineLocalSimple(doc, inline) : content;
                var anon = new XsdSimpleType { Name = new QName("", "") };
                Locate(anon, doc, deriv);
                ApplyRestriction(anon, baseForFacets);
                ParseFacets(doc, deriv, anon.Facets);
                _simpleTypes.Add(anon);
                content = anon;
            }
        }
        ct.SimpleContentType = content;
        CollectAttributes(doc, deriv, ct.AttributeUses, label, out var wc, "ct", ct);
        ct.AttributeWildcard = wc;
    }

    private readonly HashSet<Def> _baseActive = [];

    /// <summary>XSD 1.0 3.9.6 "emptiable": the particle can match no element at all.</summary>
    private static bool IsEmptiable(XsdParticle? p) => p == null || p.MinOccurs == 0 || p.Term switch
    {
        XsdModelGroup { Compositor: Compositor.Choice } g => g.Particles.Any(IsEmptiable),
        XsdModelGroup g => g.Particles.All(IsEmptiable),
        _ => false,
    };

    private ISchemaType? ResolveBaseType(SchemaDoc doc, XElement deriv, XsdComplexType ct, Def? d, string label)
    {
        // A base that is still being defined is only circular when it is on the chain of base types being resolved: a local anonymous type inside
        // the content of type T may legally extend T (the content of T is what is in progress then, its base is done).
        if (d != null) _baseActive.Add(d);
        ISchemaType? bt;
        Def? bd;
        try { bt = ResolveType(doc, deriv, "base", true, out bd); }
        finally { if (d != null) _baseActive.Remove(d); }
        if (d?.Original != null && !(deriv.Attribute("base") is { } ba && TryQName(doc, deriv, "base", ba.Value, out var self, false) && self == d.Name))
            Report("src-redefine.5", doc, deriv, d.Name.Local);
        if (bd is { State: DefState.InProgress } && (ReferenceEquals(bd, d) || _baseActive.Contains(bd)))
        {
            Report("ct-props-correct.3", doc, deriv, label);
            return null;
        }
        return bt;
    }

    private void CheckBaseFinal(SchemaDoc doc, XElement deriv, ISchemaType bt, bool extension, string label)
    {
        if (bt is not XsdComplexType b) return;
        if (extension && (b.Final & DerivationSet.Extension) != 0) Report("cos-ct-extends.1.1", doc, deriv, label, b.Name.ToString());
        if (!extension && (b.Final & DerivationSet.Restriction) != 0) Report("derivation-ok-restriction.1", doc, deriv, label, b.Name.ToString());
    }

    /// <summary>Reads the particle and attribute declarations written inside <paramref name="container"/> (the type, or its extension/restriction) into <paramref name="ct"/> and sets the content kind.</summary>
    private void FillContent(SchemaDoc doc, XElement container, XsdComplexType ct, bool mixed, string label, bool extension)
    {
        XsdParticle? particle = null;
        bool seen = false;
        foreach (var c in container.Elements())
        {
            if (c.Name.Namespace != Xs || c.Name.LocalName is not ("group" or "all" or "choice" or "sequence")) continue;
            if (seen) { Report("s4s-elt-invalid-content.1", doc, c, container.Name.LocalName, c.Name.LocalName); continue; }
            seen = true;
            particle = BuildParticle(doc, c, topLevel: true);
        }
        ct.Particle = particle;
        if (particle != null) ct.Content = mixed ? ComplexContentKind.Mixed : ComplexContentKind.ElementOnly;
        else if (extension) ct.Content = mixed ? ComplexContentKind.Mixed : (ct.BaseType?.ContentKind is { } k and not ComplexContentKind.NotApplicable ? k : ComplexContentKind.Empty);
        else ct.Content = mixed ? ComplexContentKind.Mixed : ComplexContentKind.Empty;
        ct.Mixed = ct.Content == ComplexContentKind.Mixed;
        CollectAttributes(doc, container, ct.AttributeUses, label, out var wc, "ct", ct);
        ct.AttributeWildcard = wc;
    }
}
