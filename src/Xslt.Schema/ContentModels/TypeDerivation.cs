using Xslt.Schema.Components;
using Xslt.XPath.Schema;

namespace Xslt.Schema.ContentModels;

/// <summary>Derivation queries over <see cref="ISchemaType"/> that honour <c>final</c> and <c>block</c> (XSD Part 1, 3.4.6 Type Derivation OK, 3.3.6 Substitution Group OK).</summary>
internal static class TypeDerivation
{
    public static bool SameType(ISchemaType a, ISchemaType b) =>
        ReferenceEquals(a, b) || (Named(a) && Named(b) && a.Name == b.Name);

    private static bool Named(ISchemaType t) => t.Name.Local is { Length: > 0 };

    public static bool IsAnyType(ISchemaType t) => t.Name.Namespace == BuiltInSchemaContext.XsNamespace && t.Name.Local == "anyType";

    /// <summary>The derivation method that produced <paramref name="t"/> from its base type (built-in types count as restrictions).</summary>
    public static DerivationSet MethodOf(ISchemaType t) => t switch
    {
        XsdComplexType c => c.Derivation == DerivationMethod.Extension ? DerivationSet.Extension : DerivationSet.Restriction,
        XsdSimpleType s => s.Derivation switch
        {
            DerivationMethod.List => DerivationSet.List,
            DerivationMethod.Union => DerivationSet.Union,
            _ => DerivationSet.Restriction,
        },
        _ => DerivationSet.Restriction,
    };

    public static DerivationSet FinalOf(ISchemaType t) => t switch { XsdComplexType c => c.Final, XsdSimpleType s => s.Final, _ => DerivationSet.None };

    public static DerivationSet BlockOf(ISchemaType t) => t is XsdComplexType c ? c.Block : DerivationSet.None;

    /// <summary>
    /// Walks the base chain from <paramref name="derived"/> to <paramref name="baseType"/>. True when it is reached (or the types are the same, methods = None);
    /// <paramref name="methods"/> collects the derivation methods used and <paramref name="finalViolation"/> is set when a type on the way forbids one of them with <c>final</c>.
    /// </summary>
    public static bool TryGetMethods(ISchemaType derived, ISchemaType baseType, out DerivationSet methods, out bool finalViolation)
    {
        methods = DerivationSet.None; finalViolation = false;
        int guard = 0;
        for (var t = derived; t != null && guard++ < 1000; t = t.BaseType)
        {
            if (SameType(t, baseType)) return true;
            var m = MethodOf(t);
            methods |= m;
            if (t.BaseType is { } b && (FinalOf(b) & m) != 0) finalViolation = true;
        }
        methods = DerivationSet.None; finalViolation = false;
        return false;
    }

    /// <summary>
    /// True when <paramref name="derived"/> is the same as or derives from <paramref name="baseType"/> without using a method in <paramref name="prohibited"/>
    /// (typically the element's <c>block</c>) and without violating a <c>final</c> or the types' own <c>block</c> sets (validation of <c>xsi:type</c>, cvc-elt.4.3).
    /// </summary>
    public static bool IsDerivationAllowed(ISchemaType derived, ISchemaType baseType, DerivationSet prohibited)
    {
        if (!TryGetMethods(derived, baseType, out var methods, out var finalViolation) || finalViolation) return false;
        if ((methods & (prohibited | BlockOf(baseType))) != 0) return false;
        for (var t = derived; t != null && !SameType(t, baseType); t = t.BaseType)
            if (t.BaseType is { } b && (BlockOf(b) & MethodOf(t)) != 0) return false;
        return true;
    }

    /// <summary>
    /// "Validly derived" for the simple types of attribute and element declarations in a restriction: <paramref name="derived"/> is the same type, derives from <paramref name="baseType"/>,
    /// or (union base) derives from one of its members.
    /// </summary>
    public static bool IsValidlyDerivedSimple(ISchemaType derived, ISchemaType baseType)
    {
        if (TryGetMethods(derived, baseType, out _, out _)) return true;
        if (baseType.Variety == SimpleTypeVariety.Union)
            foreach (var m in baseType.MemberTypes)
                if (IsValidlyDerivedSimple(derived, m)) return true;
        return false;
    }

    /// <summary>Substitution Group OK (Transitive), 3.3.6: <paramref name="member"/> may stand in for <paramref name="head"/> (chain through <c>substitutionGroup</c>, the heads' <c>block</c> and the type derivation methods).</summary>
    public static bool IsSubstitutionAllowed(XsdElementDecl member, XsdElementDecl head)
    {
        var seen = new HashSet<XsdElementDecl>();
        for (var d = member; d.SubstitutionGroup is { } h; d = h)
        {
            if (!seen.Add(d)) return false;                                  // circular chain
            if ((h.Block & DerivationSet.Substitution) != 0) return false;
            if (!ReferenceEquals(h, head) && h.Name != head.Name) continue;
            if (!TryGetMethods(member.Type, head.Type, out var methods, out _)) return false;
            return (methods & (head.Block | BlockOf(head.Type)) & (DerivationSet.Extension | DerivationSet.Restriction)) == 0;
        }
        return false;
    }
}
