using Xslt.Schema.Components;
using Xslt.XPath.Schema;
using Xslt.XPath.Xdm;

namespace Xslt.Schema.ContentModels;

/// <summary>
/// Schema-component constraints of complex types, element and attribute declarations (XSD 1.0): Complex Type Definition Properties Correct (3.4.6),
/// Derivation Valid (Extension) and (Restriction, Complex) (3.4.6), content model rules (Unique Particle Attribution, Element Declarations Consistent, <c>xs:all</c>),
/// final/block, substitution groups, value constraints. The checks work on effective components (see <see cref="DerivationBuilders"/>) and return diagnostics;
/// nothing throws and nothing is modified. Lexical validity of default/fixed values is delegated to <see cref="ValueValidator"/> (the simple-type package) when set.
/// </summary>
internal sealed class ComplexTypeChecker
{
    private readonly ContentModelFactory _factory;

    public ComplexTypeChecker(ContentModelFactory factory) { _factory = factory; }

    /// <summary>Optional: returns false when a default or fixed value is not a valid lexical form of the given simple type. When null the lexical check is skipped.</summary>
    public Func<ISchemaType, string, bool>? ValueValidator { get; set; }

    public IReadOnlyList<ContentModelDiagnostic> Check(XsdComplexType type)
    {
        var d = new List<ContentModelDiagnostic>();
        if (!CheckBaseChain(type, d)) return d;
        CheckContentConsistency(type, d);
        CheckAttributes(type, d);
        if (type.BaseType is { } b) CheckDerivation(type, b, d);
        d.AddRange(_factory.CheckContentModel(type));
        return d;
    }

    // ---------------------------------------------------------------- ct-props-correct

    private static bool CheckBaseChain(XsdComplexType type, List<ContentModelDiagnostic> d)
    {
        var seen = new HashSet<ISchemaType>(ReferenceEqualityComparer.Instance);
        for (ISchemaType? t = type; t != null; t = t.BaseType)
            if (!seen.Add(t))
            {
                d.Add(new(ContentModelCodes.CtPropsCircular, $"The type {type} is its own base type", type));
                return false;
            }
        return true;
    }

    private static void CheckContentConsistency(XsdComplexType t, List<ContentModelDiagnostic> d)
    {
        switch (t.Content)
        {
            case ComplexContentKind.Empty:
                if (t.Particle is not null) d.Add(new(ContentModelCodes.CtPropsContent, "A type with empty content has a particle", t));
                break;
            case ComplexContentKind.Simple:
                if (t.SimpleContentType is null) d.Add(new(ContentModelCodes.CtPropsContent, "Simple content without a simple type", t));
                if (t.Particle is not null) d.Add(new(ContentModelCodes.CtPropsContent, "Simple content has a particle", t));
                break;
            case ComplexContentKind.ElementOnly:
                if (t.Mixed) d.Add(new(ContentModelCodes.CtPropsContent, "Element-only content is flagged mixed", t));
                break;
            case ComplexContentKind.Mixed:
                if (!t.Mixed) d.Add(new(ContentModelCodes.CtPropsContent, "Mixed content is not flagged mixed", t));
                break;
        }
        if (t.Content != ComplexContentKind.Simple && t.SimpleContentType is not null)
            d.Add(new(ContentModelCodes.CtPropsContent, "Only simple content has a simple content type", t));
    }

    private static bool IsIdType(ISchemaType t)
    {
        int guard = 0;
        for (var x = t; x != null && guard++ < 1000; x = x.BaseType)
            if (x.Name.Namespace == BuiltInSchemaContext.XsNamespace && x.Name.Local == "ID") return true;
        return false;
    }

    private void CheckAttributes(XsdComplexType t, List<ContentModelDiagnostic> d)
    {
        var names = new HashSet<QName>();
        int ids = 0;
        foreach (var u in t.AttributeUses)
        {
            if (u.Prohibited) continue;
            if (!names.Add(u.Declaration.Name))
                d.Add(new(ContentModelCodes.CtPropsDuplicateAttribute, $"Attribute '{u.Declaration.Name}' is used twice in {t}", u));
            if (u.Declaration.Type is { } at && IsIdType(at)) ids++;
            d.AddRange(CheckAttributeUse(u));
        }
        if (ids > 1) d.Add(new(ContentModelCodes.CtPropsMultipleId, $"{t} has more than one attribute of type ID", t));
    }

    /// <summary>au-props-correct and a-props-correct for one attribute use.</summary>
    public IReadOnlyList<ContentModelDiagnostic> CheckAttributeUse(XsdAttributeUse u)
    {
        var d = new List<ContentModelDiagnostic>();
        var decl = u.Declaration;
        if (u.Default is not null && u.Fixed is not null)
            d.Add(new(ContentModelCodes.AttributeUseProps, "An attribute use has both default and fixed", u));
        if (decl.Default is not null && decl.Fixed is not null)
            d.Add(new(ContentModelCodes.AttributeProps, "An attribute declaration has both default and fixed", decl));
        if (u.Required && (u.Default ?? decl.Default) is not null)
            d.Add(new(ContentModelCodes.AttributeUseProps + ".default", "A required attribute cannot have a default value", u));
        if (decl.Fixed is { } df && (u.Fixed ?? u.Default) is { } uv && !string.Equals(df, uv, StringComparison.Ordinal))
            d.Add(new(ContentModelCodes.AttributeUseProps + ".2", "The attribute use changes the fixed value of the declaration", u));
        if (decl.Type is { } t)
        {
            if (IsIdType(t) && (decl.Default ?? decl.Fixed ?? u.Default ?? u.Fixed) is not null)
                d.Add(new(ContentModelCodes.AttributeProps + ".3", "An attribute of type ID cannot have a value constraint", decl));
            foreach (var v in new[] { decl.Default, decl.Fixed, u.Default, u.Fixed })
                if (v is not null && ValueValidator is { } vv && !vv(t, v))
                    d.Add(new(ContentModelCodes.AttributeProps + ".2", $"'{v}' is not a valid value of type {t}", decl));
        }
        return d;
    }

    // ---------------------------------------------------------------- derivation

    private void CheckDerivation(XsdComplexType t, ISchemaType b, List<ContentModelDiagnostic> d)
    {
        var method = TypeDerivation.MethodOf(t);
        if ((TypeDerivation.FinalOf(b) & method) != 0)
            d.Add(new(ContentModelCodes.FinalViolation, $"The base type {b} is final for {method}", t));
        if (TypeDerivation.IsAnyType(b)) return;     // everything restricts or extends xs:anyType

        if (b is not XsdComplexType bc)
        {
            // simple base: only simple-content extension is possible
            if (method != DerivationSet.Extension)
                d.Add(new(ContentModelCodes.DerivationOkRestriction, "A complex type cannot restrict a simple type", t));
            else if (t.Content != ComplexContentKind.Simple || t.SimpleContentType is null || !TypeDerivation.SameType(t.SimpleContentType, b))
                d.Add(new(ContentModelCodes.CtExtends, "Extending a simple type requires simple content of that type", t));
            return;
        }
        if (method == DerivationSet.Extension) CheckExtension(t, bc, d); else CheckRestriction(t, bc, d);
    }

    private static string Key(XsdAttributeUse u) => u.Declaration.Name.Namespace + "}" + u.Declaration.Name.Local;

    private void CheckExtension(XsdComplexType t, XsdComplexType b, List<ContentModelDiagnostic> d)
    {
        void Err(string why) => d.Add(new(ContentModelCodes.CtExtends, why, t));
        // 1.2: all base attribute uses are present
        var mine = t.AttributeUses.Where(u => !u.Prohibited).Select(Key).ToHashSet();
        foreach (var bu in b.AttributeUses.Where(u => !u.Prohibited))
            if (!mine.Contains(Key(bu))) Err($"The attribute '{bu.Declaration.Name}' of the base type is missing in the extension");
        // 1.3: base wildcard is a subset of the derived wildcard
        if (b.AttributeWildcard is { } bw && (t.AttributeWildcard is not { } tw || !WildcardOperations.IsSubset(bw, tw)))
            Err("The attribute wildcard of the extension is not a superset of the base type's");
        // 1.4: content
        switch (b.Content)
        {
            case ComplexContentKind.Empty: return;                                   // anything may be added
            case ComplexContentKind.Simple:
                if (t.Content != ComplexContentKind.Simple || t.SimpleContentType is null || !TypeDerivation.SameType(t.SimpleContentType, b.SimpleContentType!))
                    Err("The extension of simple content must keep the simple type of the base");
                return;
            default:
                if (t.Content != b.Content)
                {
                    // an element-only base with an extension that adds nothing may stay element-only; mixedness must always agree
                    Err("The extension and its base type must both be mixed or both be element-only");
                    return;
                }
                if (b.Particle is null || ParticleRestriction.IsEmptiable(b.Particle) && IsEmptyGroup(b.Particle)) return;
                if (t.Particle is null) { Err("The extension drops the content model of the base type"); return; }
                if (ParticleRestriction.ParticleEquals(t.Particle, b.Particle)) return;
                if (t.Particle is { Term: XsdModelGroup { Compositor: Compositor.Sequence } g } p && p.MinOccurs == 1 && p.MaxOccurs == 1
                    && g.Particles.Count > 0 && ParticleRestriction.ParticleEquals(g.Particles[0], b.Particle)) return;
                Err("The content model of the extension is not the base content model followed by additional particles");
                return;
        }
    }

    private static bool IsEmptyGroup(XsdParticle p) => p.Term is XsdModelGroup g && g.Particles.Count == 0;

    private void CheckRestriction(XsdComplexType t, XsdComplexType b, List<ContentModelDiagnostic> d)
    {
        void Err(string why, string sub = "") => d.Add(new(ContentModelCodes.DerivationOkRestriction + sub, why, t));
        // attributes (rules 2 to 4)
        var derived = t.AttributeUses.Where(u => !u.Prohibited).ToDictionary(Key, u => u);
        var baseUses = b.AttributeUses.Where(u => !u.Prohibited).ToDictionary(Key, u => u);
        foreach (var (key, r) in derived)
        {
            if (baseUses.TryGetValue(key, out var bu))
            {
                if (bu.Required && !r.Required) Err($"Attribute '{r.Declaration.Name}' is required in the base type", ".2.1.1");
                if (r.Declaration.Type is { } rt && bu.Declaration.Type is { } bt && !TypeDerivation.IsValidlyDerivedSimple(rt, bt))
                    Err($"The type of attribute '{r.Declaration.Name}' is not derived from the base attribute's type", ".2.1.2");
                var bf = bu.Fixed ?? bu.Declaration.Fixed;
                if (bf is not null && !string.Equals(bf, r.Fixed ?? r.Declaration.Fixed, StringComparison.Ordinal))
                    Err($"Attribute '{r.Declaration.Name}' must keep the fixed value of the base type", ".2.1.3");
            }
            else if (b.AttributeWildcard is not { } w || !w.Allows(r.Declaration.Name.Namespace))
                Err($"Attribute '{r.Declaration.Name}' is not allowed by the base type", ".2.2");
        }
        foreach (var (key, bu) in baseUses)
            if (bu.Required && !derived.ContainsKey(key))
                Err($"The required attribute '{bu.Declaration.Name}' of the base type is missing", ".3");
        if (t.AttributeWildcard is { } dw)
        {
            if (b.AttributeWildcard is not { } bw) Err("The restriction adds an attribute wildcard the base type does not have", ".4.1");
            else
            {
                if (!WildcardOperations.IsSubset(dw, bw)) Err("The attribute wildcard is not a subset of the base type's", ".4.2");
                if (!WildcardOperations.IsSameOrStronger(dw.ProcessContents, bw.ProcessContents)) Err("The attribute wildcard weakens processContents", ".4.3");
            }
        }

        // content type (rule 5)
        bool baseEmptiable = b.Particle is null || ParticleRestriction.IsEmptiable(b.Particle);
        switch (t.Content)
        {
            case ComplexContentKind.Empty:
                if (b.Content == ComplexContentKind.Simple || (b.Content != ComplexContentKind.Empty && !baseEmptiable))
                    Err("The base type requires content, the restriction is empty", ".5.3");
                break;
            case ComplexContentKind.Simple:
                if (b.Content == ComplexContentKind.Simple)
                {
                    if (t.SimpleContentType is { } rs && b.SimpleContentType is { } bs && !TypeDerivation.IsValidlyDerivedSimple(rs, bs))
                        Err("The simple content type is not derived from the base's", ".5.1");
                }
                else if (!(b.Content == ComplexContentKind.Mixed && baseEmptiable))
                    Err("Simple content can only restrict simple content or emptiable mixed content", ".5.1");
                break;
            default: // element-only or mixed
                if (b.Content != t.Content)
                {
                    Err("The restriction and its base type must both be mixed or both be element-only", ".5.2");
                    break;
                }
                if (t.Particle is null)
                {
                    if (!baseEmptiable) Err("The base content model is not emptiable but the restriction has no particle", ".5.2");
                }
                else if (b.Particle is null)
                {
                    if (!ParticleRestriction.IsEmptiable(t.Particle) || !IsEmptyGroup(t.Particle)) Err("The base type allows no elements", ".5.2");
                }
                else if (!ParticleRestriction.IsValidRestriction(t.Particle, b.Particle, out var why))
                    d.Add(new(ContentModelCodes.ParticleRestrict, $"The content model is not a valid restriction of the base content model ({why})", t));
                break;
        }
    }

    // ---------------------------------------------------------------- element declarations

    /// <summary>e-props-correct for an element declaration: value constraint vs type, ID type, substitution group affiliation, block and final.</summary>
    public IReadOnlyList<ContentModelDiagnostic> CheckElement(XsdElementDecl e)
    {
        var d = new List<ContentModelDiagnostic>();
        if (e.Default is not null && e.Fixed is not null) d.Add(new(ContentModelCodes.ElementProps + ".1", "An element has both default and fixed", e));
        var type = e.Type;
        if ((e.Default ?? e.Fixed) is { } value && type is not null)
        {
            bool ok = type.Kind == SchemaTypeKind.Simple
                || type is XsdComplexType { Content: ComplexContentKind.Simple }
                || type is XsdComplexType { Content: ComplexContentKind.Mixed } mc && (mc.Particle is null || ParticleRestriction.IsEmptiable(mc.Particle));
            if (!ok) d.Add(new(ContentModelCodes.ElementProps + ".2", $"Element '{e.Name}' has a value constraint but its type has no character content", e));
            else if (ValueValidator is { } vv)
            {
                var simple = type is XsdComplexType c ? c.SimpleContentType : type;
                if (simple is not null && !vv(simple, value)) d.Add(new(ContentModelCodes.ElementProps + ".2", $"'{value}' is not a valid value of the type of '{e.Name}'", e));
            }
            if (IsIdType(type is XsdComplexType cc ? cc.SimpleContentType ?? type : type)) d.Add(new(ContentModelCodes.ElementProps + ".5", "An element of type ID cannot have a value constraint", e));
        }
        if ((e.Block & (DerivationSet.List | DerivationSet.Union)) != 0 || (e.Final & ~(DerivationSet.Extension | DerivationSet.Restriction)) != 0)
            d.Add(new(ContentModelCodes.ElementProps + ".block", "block and final of an element only list extension, restriction and substitution", e));
        if (e.SubstitutionGroup is { } head)
        {
            if (e.Scope != DeclarationScope.Global) d.Add(new(ContentModelCodes.SubstitutionGroup, "Only global elements take part in substitution groups", e));
            var seen = new HashSet<XsdElementDecl>(ReferenceEqualityComparer.Instance);
            bool circular = false;
            for (var x = e; x != null; x = x.SubstitutionGroup) if (!seen.Add(x)) { circular = true; break; }
            if (circular) d.Add(new(ContentModelCodes.SubstitutionGroup, $"The substitution group of '{e.Name}' is circular", e));
            else if (type is not null && head.Type is not null)
            {
                if (!TypeDerivation.TryGetMethods(type, head.Type, out _, out _))
                    d.Add(new(ContentModelCodes.SubstitutionGroup, $"The type of '{e.Name}' is not derived from the type of its substitution group head '{head.Name}'", e));
                else if ((head.Final & DerivationSet.Substitution) != 0)
                    d.Add(new(ContentModelCodes.SubstitutionGroup + ".final", $"The head '{head.Name}' is final for substitution", e));
                else if (!TypeDerivation.IsSubstitutionAllowed(e, head))
                    d.Add(new(ContentModelCodes.SubstitutionGroup + ".block", $"'{e.Name}' may not substitute for '{head.Name}' (block)", e));
            }
        }
        return d;
    }
}
