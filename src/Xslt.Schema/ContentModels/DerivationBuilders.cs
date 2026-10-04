using Xslt.Schema.Components;

namespace Xslt.Schema.ContentModels;

/// <summary>Complete attribute uses and wildcard of a complex type after resolving attribute groups and the derivation from the base type.</summary>
internal sealed class AttributeResolution
{
    public List<XsdAttributeUse> Uses { get; } = [];
    public XsdWildcard? Wildcard { get; set; }
    public List<ContentModelDiagnostic> Diagnostics { get; } = [];
}

/// <summary>
/// Helpers for the loader (SC3) to compute the <em>effective</em> content of a derived complex type, the way the checks in <see cref="ComplexTypeChecker"/> expect it:
/// <see cref="XsdComplexType.Particle"/>, <see cref="XsdComplexType.AttributeUses"/> and <see cref="XsdComplexType.AttributeWildcard"/> hold the complete values
/// of the component (including what is inherited from the base type), not just the explicit part of the schema document.
/// </summary>
internal static class DerivationBuilders
{
    /// <summary>
    /// The effective particle of a type derived by extension (XSD 1.0, 3.4.2): the base particle alone when nothing is added, the explicit particle when the base
    /// has none, otherwise a <c>sequence</c> of the two (occurrence 1,1). Restriction needs no helper: the explicit particle is the effective one.
    /// </summary>
    public static XsdParticle? ExtendParticle(XsdParticle? baseParticle, XsdParticle? explicitParticle)
    {
        bool noBase = baseParticle is null || IsEmptyGroup(baseParticle);
        bool noExplicit = explicitParticle is null || IsEmptyGroup(explicitParticle);
        if (noExplicit) return noBase ? explicitParticle ?? baseParticle : baseParticle;
        if (noBase) return explicitParticle;
        var seq = new XsdModelGroup { Compositor = Compositor.Sequence };
        seq.Particles.Add(baseParticle!);
        seq.Particles.Add(explicitParticle!);
        return new XsdParticle { MinOccurs = 1, MaxOccurs = 1, Term = seq };
    }

    private static bool IsEmptyGroup(XsdParticle p) => p.Term is XsdModelGroup { Compositor: not Compositor.Choice } g && g.Particles.Count == 0;

    /// <summary>
    /// Resolves the attribute uses and the attribute wildcard of a type: the own uses plus the (already flattened) attribute groups, then the derivation from
    /// <paramref name="baseType"/>. Extension keeps every base use; restriction keeps the base uses that the own uses neither redeclare nor prohibit.
    /// Wildcards: the complete wildcard is the intersection of the own and the groups' wildcards; extension unites it with the base's, restriction ignores the base's.
    /// Violations (duplicate names, wildcards that cannot be expressed) are reported in <see cref="AttributeResolution.Diagnostics"/>.
    /// </summary>
    public static AttributeResolution ResolveAttributes(IEnumerable<XsdAttributeUse> ownUses, IEnumerable<XsdAttributeGroup> groups, XsdWildcard? ownWildcard,
        XsdComplexType? baseType, DerivationMethod method)
    {
        var res = new AttributeResolution();
        var explicitUses = new List<XsdAttributeUse>(ownUses);
        var wildcards = new List<XsdWildcard>();
        if (ownWildcard is not null) wildcards.Add(ownWildcard);
        foreach (var g in groups)
        {
            explicitUses.AddRange(g.AttributeUses);
            if (g.AttributeWildcard is not null) wildcards.Add(g.AttributeWildcard);
        }

        var ownNames = new HashSet<Xslt.XPath.Xdm.QName>();
        foreach (var u in explicitUses)
            if (!ownNames.Add(u.Declaration.Name))
                res.Diagnostics.Add(new(ContentModelCodes.CtPropsDuplicateAttribute, $"Attribute '{u.Declaration.Name}' is used more than once", u));

        if (baseType is not null)
            foreach (var bu in baseType.AttributeUses)
            {
                if (method == DerivationMethod.Extension)
                {
                    if (!ownNames.Contains(bu.Declaration.Name)) res.Uses.Add(bu);
                }
                else if (!ownNames.Contains(bu.Declaration.Name) && !bu.Prohibited) res.Uses.Add(bu);
            }
        foreach (var u in explicitUses) if (!u.Prohibited) res.Uses.Add(u);

        XsdWildcard? complete = null;
        foreach (var w in wildcards)
        {
            if (complete is null) { complete = w; continue; }
            complete = WildcardOperations.Intersect(complete, w);
            if (complete is null) { res.Diagnostics.Add(new(ContentModelCodes.WildcardIntersect, "The attribute wildcards cannot be intersected")); break; }
        }
        if (method == DerivationMethod.Extension && baseType?.AttributeWildcard is { } bw)
        {
            if (complete is null) complete = bw;
            else
            {
                var u = WildcardOperations.Union(complete, bw);
                if (u is null) res.Diagnostics.Add(new(ContentModelCodes.WildcardUnion, "The attribute wildcards cannot be united with the base type's"));
                else complete = u;
            }
        }
        res.Wildcard = complete;
        return res;
    }
}
