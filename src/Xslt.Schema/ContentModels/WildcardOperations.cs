using Xslt.Schema.Components;

namespace Xslt.Schema.ContentModels;

/// <summary>
/// Namespace-constraint algebra of wildcards (XSD 1.0, 3.10.6): intersection, union, subset and overlap. The empty string stands for "absent" (no namespace).
/// A <see cref="NamespaceConstraintVariety.Not"/> wildcard lists the excluded namespaces, as the component model does: <c>##other</c> of a schema with target
/// namespace x is <c>Not {x, ""}</c> (XSD 1.0 does not match unqualified names), of a schema without target namespace <c>Not {""}</c>.
/// XSD 1.0 can only express those two shapes of negation, so a result with any other excluded set is "not expressible" and the operation returns null.
/// The result's processContents is the one of the first operand.
/// </summary>
internal static class WildcardOperations
{
    public static XsdWildcard Any(ProcessContents pc = ProcessContents.Strict) => new() { Variety = NamespaceConstraintVariety.Any, ProcessContents = pc };

    public static XsdWildcard Enumeration(ProcessContents pc, params string[] namespaces)
    {
        var w = new XsdWildcard { Variety = NamespaceConstraintVariety.Enumeration, ProcessContents = pc };
        w.Namespaces.AddRange(namespaces.Distinct());
        return w;
    }

    /// <summary><c>##other</c> relative to <paramref name="targetNamespace"/> ("" for a schema without target namespace).</summary>
    public static XsdWildcard Other(string targetNamespace, ProcessContents pc = ProcessContents.Strict)
    {
        var w = new XsdWildcard { Variety = NamespaceConstraintVariety.Not, ProcessContents = pc };
        if (targetNamespace.Length > 0) w.Namespaces.Add(targetNamespace);
        w.Namespaces.Add("");
        return w;
    }

    /// <summary>Strength order of processContents: strict is stronger than lax, lax than skip.</summary>
    public static bool IsSameOrStronger(ProcessContents derived, ProcessContents @base) => Rank(derived) >= Rank(@base);

    private static int Rank(ProcessContents p) => p switch { ProcessContents.Strict => 2, ProcessContents.Lax => 1, _ => 0 };

    /// <summary>Wildcard intersection (attribute wildcard intersection, 3.10.6); null when not expressible.</summary>
    public static XsdWildcard? Intersect(XsdWildcard a, XsdWildcard b)
    {
        var (v, set) = IntersectSets(a, b);
        return Make(v, set, a.ProcessContents);
    }

    /// <summary>Wildcard union (attribute wildcard union, 3.10.6); null when not expressible.</summary>
    public static XsdWildcard? Union(XsdWildcard a, XsdWildcard b)
    {
        var (v, set) = UnionSets(a, b);
        return Make(v, set, a.ProcessContents);
    }

    /// <summary>Namespace subset (Wildcard Subset, 3.10.6, namespace part only): every namespace allowed by <paramref name="a"/> is allowed by <paramref name="b"/>.</summary>
    public static bool IsSubset(XsdWildcard a, XsdWildcard b)
    {
        if (b.Variety == NamespaceConstraintVariety.Any) return true;
        switch (a.Variety)
        {
            case NamespaceConstraintVariety.Any: return false;
            case NamespaceConstraintVariety.Enumeration:
                return b.Variety == NamespaceConstraintVariety.Enumeration
                    ? a.Namespaces.All(b.Namespaces.Contains)
                    : a.Namespaces.All(n => !b.Namespaces.Contains(n));
            default: // Not(A) is a subset of Not(B) only when B is a subset of A
                return b.Variety == NamespaceConstraintVariety.Not && b.Namespaces.All(a.Namespaces.Contains);
        }
    }

    /// <summary>True when at least one namespace is allowed by both wildcards (used by the Unique Particle Attribution check).</summary>
    public static bool Overlaps(XsdWildcard a, XsdWildcard b)
    {
        var (v, set) = IntersectSets(a, b);
        return !(v == NamespaceConstraintVariety.Enumeration && set.Count == 0);
    }

    private static (NamespaceConstraintVariety, HashSet<string>) IntersectSets(XsdWildcard a, XsdWildcard b)
    {
        var sa = new HashSet<string>(a.Namespaces); var sb = new HashSet<string>(b.Namespaces);
        if (a.Variety == NamespaceConstraintVariety.Any) return (b.Variety, sb);
        if (b.Variety == NamespaceConstraintVariety.Any) return (a.Variety, sa);
        if (a.Variety == NamespaceConstraintVariety.Enumeration && b.Variety == NamespaceConstraintVariety.Enumeration)
        { sa.IntersectWith(sb); return (NamespaceConstraintVariety.Enumeration, sa); }
        if (a.Variety == NamespaceConstraintVariety.Enumeration) { sa.ExceptWith(sb); return (NamespaceConstraintVariety.Enumeration, sa); }
        if (b.Variety == NamespaceConstraintVariety.Enumeration) { sb.ExceptWith(sa); return (NamespaceConstraintVariety.Enumeration, sb); }
        sa.UnionWith(sb);
        return (NamespaceConstraintVariety.Not, sa);
    }

    private static (NamespaceConstraintVariety, HashSet<string>) UnionSets(XsdWildcard a, XsdWildcard b)
    {
        var sa = new HashSet<string>(a.Namespaces); var sb = new HashSet<string>(b.Namespaces);
        if (a.Variety == NamespaceConstraintVariety.Any || b.Variety == NamespaceConstraintVariety.Any) return (NamespaceConstraintVariety.Any, []);
        if (a.Variety == NamespaceConstraintVariety.Enumeration && b.Variety == NamespaceConstraintVariety.Enumeration)
        { sa.UnionWith(sb); return (NamespaceConstraintVariety.Enumeration, sa); }
        if (a.Variety == NamespaceConstraintVariety.Not && b.Variety == NamespaceConstraintVariety.Not)
        { sa.IntersectWith(sb); return Norm(sa); }
        if (a.Variety == NamespaceConstraintVariety.Not) { sa.ExceptWith(sb); return Norm(sa); }
        sb.ExceptWith(sa);
        return Norm(sb);

        static (NamespaceConstraintVariety, HashSet<string>) Norm(HashSet<string> excluded) =>
            excluded.Count == 0 ? (NamespaceConstraintVariety.Any, excluded) : (NamespaceConstraintVariety.Not, excluded);
    }

    private static XsdWildcard? Make(NamespaceConstraintVariety v, HashSet<string> set, ProcessContents pc)
    {
        if (v == NamespaceConstraintVariety.Not && !IsExpressibleNegation(set)) return null;
        var w = new XsdWildcard { Variety = v, ProcessContents = pc };
        if (v != NamespaceConstraintVariety.Any) w.Namespaces.AddRange(set.OrderBy(s => s, StringComparer.Ordinal));
        return w;
    }

    /// <summary>XSD 1.0 negations: {""} (not absent) or {x, ""} (not x and not absent) for one namespace x.</summary>
    private static bool IsExpressibleNegation(HashSet<string> excluded) => excluded.Contains("") && excluded.Count <= 2;
}
