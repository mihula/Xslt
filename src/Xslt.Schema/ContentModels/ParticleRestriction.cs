using Xslt.Schema.Components;
using Xslt.XPath.Schema;

namespace Xslt.Schema.ContentModels;

/// <summary>
/// Particle Valid (Restriction) (XSD 1.0, 3.9.6): is a derived particle a valid restriction of the base particle (the language of the derived content model is
/// a subset of the base's, decided structurally). Implements the cases NameAndTypeOK, NSCompat, NSSubset, Recurse (ordered sequences), RecurseLax (choices),
/// RecurseUnordered (<c>all</c>, sequence into <c>all</c>), MapAndSum (sequence or <c>all</c> into a choice) and NSRecurseCheckCardinality (group into wildcard).
/// Pointless groups (one child, trivial occurrence) are collapsed first. Deviation: an element is also accepted for a base element it can substitute for (the XSD 1.1 rule),
/// which is more lenient than the strict 1.0 name-equality of NameAndTypeOK.
/// </summary>
internal static class ParticleRestriction
{
    private const long Inf = long.MaxValue / 4;

    /// <summary>True when <paramref name="derived"/> is a valid restriction of <paramref name="base"/>; <paramref name="reason"/> names the failed case otherwise.</summary>
    public static bool IsValidRestriction(XsdParticle derived, XsdParticle @base, out string? reason)
    {
        reason = null;
        if (ParticleEquals(derived, @base)) return true;
        var r = Normalize(derived); var b = Normalize(@base);
        var ok = Restricts(r, b, out var why);
        reason = ok ? null : why;
        return ok;
    }

    /// <summary>Structural equality of particles (occurrence, term kind, names, children, wildcards); used by the extension check.</summary>
    public static bool ParticleEquals(XsdParticle? a, XsdParticle? b)
    {
        if (ReferenceEquals(a, b)) return true;
        if (a is null || b is null) return false;
        if (a.MinOccurs != b.MinOccurs || a.MaxOccurs != b.MaxOccurs) return false;
        return TermEquals(a.Term, b.Term);
    }

    private static bool TermEquals(XsdTerm a, XsdTerm b)
    {
        if (ReferenceEquals(a, b)) return true;
        switch (a, b)
        {
            case (XsdElementDecl x, XsdElementDecl y):
                return x.Name == y.Name && TypeDerivation.SameType(x.Type, y.Type) && x.Nillable == y.Nillable && x.Fixed == y.Fixed && x.Default == y.Default && x.Block == y.Block && x.Abstract == y.Abstract;
            case (XsdWildcard x, XsdWildcard y):
                return x.Variety == y.Variety && x.ProcessContents == y.ProcessContents && x.Namespaces.OrderBy(s => s).SequenceEqual(y.Namespaces.OrderBy(s => s));
            case (XsdModelGroup x, XsdModelGroup y):
            {
                if (x.Compositor != y.Compositor) return false;
                var px = Kept(x); var py = Kept(y);
                if (px.Count != py.Count) return false;
                for (int i = 0; i < px.Count; i++) if (!ParticleEquals(px[i], py[i])) return false;
                return true;
            }
            default: return false;
        }
    }

    /// <summary>Effective total range of a particle: min and max number of element items it can match (unbounded saturates).</summary>
    public static (long Min, long Max) TotalRange(XsdParticle p)
    {
        long cmin, cmax;
        switch (p.Term)
        {
            case XsdModelGroup g:
            {
                var kids = Kept(g);
                if (kids.Count == 0) { cmin = 0; cmax = 0; }
                else if (g.Compositor == Compositor.Choice)
                {
                    cmin = kids.Min(k => TotalRange(k).Min);
                    cmax = kids.Max(k => TotalRange(k).Max);
                }
                else
                {
                    cmin = 0; cmax = 0;
                    foreach (var k in kids) { var (a, b) = TotalRange(k); cmin = Add(cmin, a); cmax = Add(cmax, b); }
                }
                break;
            }
            default: cmin = 1; cmax = 1; break;
        }
        long pmax = p.MaxOccurs == XsdParticle.Unbounded ? Inf : p.MaxOccurs;
        return (Mul(p.MinOccurs, cmin), Mul(pmax, cmax));
    }

    private static long Add(long a, long b) => Math.Min(Inf, a + b);
    private static long Mul(long a, long b) => a == 0 || b == 0 ? 0 : (a >= Inf || b >= Inf || a > Inf / b) ? Inf : a * b;

    private static List<XsdParticle> Kept(XsdModelGroup g) => g.Particles.Where(p => p.MaxOccurs != 0).ToList();

    // A particle with its occurrence bounds, possibly replacing the ones of the source (pointless-group collapse).
    private readonly record struct P(int Min, int Max, XsdTerm Term, XsdParticle Source)
    {
        public long MaxL => Max == XsdParticle.Unbounded ? Inf : Max;
        public XsdParticle ToParticle() => new() { MinOccurs = Min, MaxOccurs = Max, Term = Term };
    }

    private static P Normalize(XsdParticle p)
    {
        var cur = new P(p.MinOccurs, p.MaxOccurs, p.Term, p);
        while (cur.Term is XsdModelGroup g)
        {
            var kids = Kept(g);
            if (kids.Count != 1) break;
            var c = kids[0];
            if (cur.Min == 1 && cur.Max == 1) cur = new P(c.MinOccurs, c.MaxOccurs, c.Term, c);
            else if (c.MinOccurs == 1 && c.MaxOccurs == 1) cur = new P(cur.Min, cur.Max, c.Term, cur.Source);
            else break;
        }
        return cur;
    }

    private static bool RangeOk(P r, P b) => r.Min >= b.Min && (b.Max == XsdParticle.Unbounded || (r.Max != XsdParticle.Unbounded && r.Max <= b.Max));

    private static bool RangeOk((long Min, long Max) r, P b) => r.Min >= b.Min && (b.Max == XsdParticle.Unbounded || r.Max <= b.Max);

    private static bool Restricts(P r, P b, out string? why)
    {
        why = null;
        if (r.Term is XsdElementDecl re)
        {
            switch (b.Term)
            {
                case XsdElementDecl be: return RangeOk(r, b) ? NameAndTypeOk(re, be, out why) : Fail("occurrence range", out why);
                case XsdWildcard bw: return bw.Allows(re.Name.Namespace) && RangeOk(r, b) ? true : Fail("NSCompat", out why);
                case XsdModelGroup: return RestrictsGroup(Wrap(r), b, out why);
            }
        }
        if (r.Term is XsdWildcard rw)
        {
            switch (b.Term)
            {
                case XsdWildcard bw:
                    return WildcardOperations.IsSubset(rw, bw) && WildcardOperations.IsSameOrStronger(rw.ProcessContents, bw.ProcessContents) && RangeOk(r, b)
                        ? true : Fail("NSSubset", out why);
                case XsdModelGroup: return RestrictsGroup(Wrap(r), b, out why);
                default: return Fail("a wildcard cannot restrict an element", out why);
            }
        }
        var rg = (XsdModelGroup)r.Term;
        switch (b.Term)
        {
            case XsdWildcard bw:
            {
                if (!RangeOk(TotalRange(r.ToParticle()), b)) return Fail("NSRecurseCheckCardinality range", out why);
                return AllLeavesAllowed(rg, bw) ? true : Fail("NSRecurseCheckCardinality namespaces", out why);
            }
            case XsdModelGroup: return RestrictsGroup(r, b, out why);
            default: return Fail("a group cannot restrict an element", out why);
        }
    }

    private static bool Fail(string reason, out string? why) { why = reason; return false; }

    private static P Wrap(P single)
    {
        var g = new XsdModelGroup { Compositor = Compositor.Sequence };
        g.Particles.Add(single.ToParticle());
        return new P(1, 1, g, single.Source);
    }

    private static bool AllLeavesAllowed(XsdModelGroup g, XsdWildcard w)
    {
        foreach (var k in Kept(g))
        {
            switch (k.Term)
            {
                case XsdElementDecl e: if (!w.Allows(e.Name.Namespace)) return false; break;
                case XsdWildcard kw: if (!WildcardOperations.IsSubset(kw, w) || !WildcardOperations.IsSameOrStronger(kw.ProcessContents, w.ProcessContents)) return false; break;
                case XsdModelGroup kg: if (!AllLeavesAllowed(kg, w)) return false; break;
            }
        }
        return true;
    }

    private static bool NameAndTypeOk(XsdElementDecl r, XsdElementDecl b, out string? why)
    {
        why = null;
        if (r.Name != b.Name && !(b.Scope == DeclarationScope.Global && ((ISchemaElementDecl)r).IsSubstitutableFor(b))) return Fail("NameAndTypeOK name", out why);
        if (r.Nillable && !b.Nillable) return Fail("NameAndTypeOK nillable", out why);
        if (b.Fixed is not null && !string.Equals(r.Fixed, b.Fixed, StringComparison.Ordinal)) return Fail("NameAndTypeOK fixed value", out why);
        if ((b.Block & ~r.Block) != 0) return Fail("NameAndTypeOK block", out why);
        foreach (var ic in b.IdentityConstraints)
            if (!r.IdentityConstraints.Any(x => x.Name == ic.Name)) return Fail("NameAndTypeOK identity constraints", out why);
        if (!TypeDerivation.SameType(r.Type, b.Type) && !TypeDerivation.IsValidlyDerivedSimple(r.Type, b.Type)) return Fail("NameAndTypeOK type", out why);
        return true;
    }

    private static bool RestrictsGroup(P r, P b, out string? why)
    {
        why = null;
        var rg = (XsdModelGroup)r.Term; var bg = (XsdModelGroup)b.Term;
        var rk = Kept(rg).Select(Normalize).ToList(); var bk = Kept(bg).Select(Normalize).ToList();
        switch (rg.Compositor, bg.Compositor)
        {
            case (Compositor.Sequence, Compositor.Sequence):
                return RangeOk(r, b) && Ordered(rk, bk, true) ? true : Fail("Recurse", out why);
            case (Compositor.Choice, Compositor.Choice):
                return RangeOk(r, b) && Ordered(rk, bk, false) ? true : Fail("RecurseLax", out why);
            case (Compositor.All, Compositor.All):
            case (Compositor.Sequence, Compositor.All):
                return RangeOk(r, b) && Unordered(rk, bk) ? true : Fail("RecurseUnordered", out why);
            case (Compositor.Sequence, Compositor.Choice):
            case (Compositor.All, Compositor.Choice):
            {
                if (!RangeOk(TotalRange(r.ToParticle()), b)) return Fail("MapAndSum range", out why);
                foreach (var c in rk)
                    if (!bk.Any(x => Restricts(c, x, out _))) return Fail("MapAndSum mapping", out why);
                return true;
            }
            default: return Fail("incompatible compositors", out why);
        }
    }

    /// <summary>Order-preserving injective mapping of every derived child onto a base child; unmapped base children must be emptiable when <paramref name="mustBeEmptiable"/>.</summary>
    private static bool Ordered(List<P> r, List<P> b, bool mustBeEmptiable)
    {
        var memo = new Dictionary<(int, int), bool>();
        bool F(int i, int j)
        {
            if (memo.TryGetValue((i, j), out var v)) return v;
            bool res;
            if (i == r.Count)
            {
                res = true;
                if (mustBeEmptiable) for (int x = j; x < b.Count; x++) if (!Emptiable(b[x])) { res = false; break; }
            }
            else if (j == b.Count) res = false;
            else
            {
                res = (Restricts(r[i], b[j], out _) && F(i + 1, j + 1)) || ((!mustBeEmptiable || Emptiable(b[j])) && F(i, j + 1));
            }
            memo[(i, j)] = res;
            return res;
        }
        return F(0, 0);
    }

    /// <summary>One-to-one mapping (any order) of the derived children onto base children; every unmapped base child must be emptiable.</summary>
    private static bool Unordered(List<P> r, List<P> b)
    {
        var used = new bool[b.Count];
        bool Place(int i)
        {
            if (i == r.Count)
            {
                for (int x = 0; x < b.Count; x++) if (!used[x] && !Emptiable(b[x])) return false;
                return true;
            }
            for (int j = 0; j < b.Count; j++)
            {
                if (used[j] || !Restricts(r[i], b[j], out _)) continue;
                used[j] = true;
                if (Place(i + 1)) return true;
                used[j] = false;
            }
            return false;
        }
        return Place(0);
    }

    /// <summary>The particle can match the empty sequence.</summary>
    public static bool IsEmptiable(XsdParticle p)
    {
        if (p.MinOccurs == 0 || p.MaxOccurs == 0) return true;
        return p.Term is XsdModelGroup g && (g.Compositor == Compositor.Choice
            ? g.Particles.Any(IsEmptiable)
            : g.Particles.All(IsEmptiable));
    }

    private static bool Emptiable(P p) => IsEmptiable(p.ToParticle());
}
