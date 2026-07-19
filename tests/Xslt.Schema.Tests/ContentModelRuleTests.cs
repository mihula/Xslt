using Xslt.Schema.Components;
using Xslt.Schema.ContentModels;
using static Xslt.Schema.Tests.Cm;

namespace Xslt.Schema.Tests;

public class UniqueParticleAttributionTests
{
    private static bool Ambiguous(XsdParticle p, ContentModelFactory? f = null) =>
        Codes((f ?? Factory()).CheckContentModel(Type("t", p))).Contains(ContentModelCodes.NonAmbiguous);

    [Fact] public void Optional_then_same_name_is_ambiguous() => Assert.True(Ambiguous(Seq(E("a", 0, 1), E("a"))));
    [Fact] public void Choice_of_same_name_is_ambiguous() => Assert.True(Ambiguous(Choice(E("a"), E("a"))));
    [Fact] public void Star_then_same_name_is_ambiguous() => Assert.True(Ambiguous(Seq(E("a", 0, Unb), E("a"))));
    [Fact] public void Common_prefix_in_choice_branches_is_ambiguous() => Assert.True(Ambiguous(Choice(Seq(E("a"), E("b")), Seq(E("a"), E("c")))));
    [Fact] public void Bounded_repeat_then_same_name_is_ambiguous() => Assert.True(Ambiguous(Seq(E("a", 1, 2), E("a"))));
    [Fact] public void Repeated_group_whose_body_can_be_skipped_is_ambiguous() => Assert.True(Ambiguous(Seq(0, Unb, E("a", 0, 1), E("a"))));

    [Fact] public void Distinct_names_are_fine() => Assert.False(Ambiguous(Seq(E("a", 0, 1), E("b"), E("c", 0, Unb))));
    [Fact] public void Exact_counter_then_same_name_is_deterministic() => Assert.False(Ambiguous(Seq(E("a", 2, 2), E("a"))));
    [Fact] public void Disjoint_choice_branches_are_fine() => Assert.False(Ambiguous(Choice(Seq(E("a"), E("b")), Seq(E("c"), E("d")))));
    [Fact] public void Star_of_choice_is_fine() => Assert.False(Ambiguous(Seq(0, Unb, Choice(E("a"), E("b")))));
    [Fact] public void Star_of_star_with_the_same_particle_is_fine() => Assert.False(Ambiguous(Seq(0, Unb, E("a", 0, Unb))));

    [Fact]
    public void Sequence_a_star_b_then_a_is_fine_because_b_intervenes() =>
        Assert.False(Ambiguous(Seq(E("a", 0, Unb), E("b"), E("a"))));

    [Fact]
    public void Wildcard_overlapping_a_later_element_is_ambiguous()
    {
        Assert.True(Ambiguous(Seq(E("a", 0, 1), Any())));
        Assert.True(Ambiguous(Seq(Any(0, Unb), E("a"))));
    }

    [Fact]
    public void Wildcard_not_overlapping_element_namespace_is_fine()
    {
        var other = WildcardOperations.Other("urn:t");
        var inTarget = P(Elem("a", ns: "urn:t", global: false), 0, 1);
        Assert.False(Ambiguous(Seq(inTarget, Any(w: other))));
        var noNs = E("a", 0, 1);
        Assert.False(Ambiguous(Seq(noNs, Any(w: Wild(NamespaceConstraintVariety.Enumeration, ProcessContents.Strict, "urn:q")))));
    }

    [Fact]
    public void Two_wildcards_overlap_unless_namespaces_are_disjoint()
    {
        var a = Wild(NamespaceConstraintVariety.Enumeration, ProcessContents.Strict, "urn:a");
        var b = Wild(NamespaceConstraintVariety.Enumeration, ProcessContents.Strict, "urn:b");
        Assert.False(Ambiguous(Choice(Any(w: a), Any(w: b))));
        Assert.True(Ambiguous(Choice(Any(w: a), Any(w: Wild(NamespaceConstraintVariety.Any)))));
        Assert.True(Ambiguous(Choice(Any(w: WildcardOperations.Other("urn:x")), Any(w: WildcardOperations.Other("urn:y")))));
    }

    [Fact]
    public void Substitution_group_members_count_as_names()
    {
        var head = Elem("head");
        var m1 = Elem("m1"); m1.SubstitutionGroup = head;
        var f = Factory(head, m1);
        Assert.True(Ambiguous(Choice(P(head), E("m1")), f));
        Assert.False(Ambiguous(Choice(P(head), E("zzz")), f));
    }

    [Fact]
    public void All_group_with_duplicate_names_is_ambiguous()
    {
        Assert.True(Ambiguous(All(E("a"), E("a"))));
        Assert.False(Ambiguous(All(E("a"), E("b"))));
    }

    [Fact]
    public void Large_counters_do_not_blow_up_the_check()
    {
        Assert.False(Ambiguous(Seq(E("a", 100_000, 100_000), E("b"))));
        Assert.False(Ambiguous(Seq(E("a", 0, 2_000_000), E("b"))));
        Assert.True(Ambiguous(Seq(E("a", 1, 3000), E("a"))));
    }
}

public class ElementConsistencyAndAllRuleTests
{
    [Fact]
    public void Same_name_with_different_types_is_inconsistent()
    {
        var f = Factory();
        var t = Type("t", Seq(E("a", type: Str), Choice(E("b"), E("a", type: Int))));
        Assert.Contains(ContentModelCodes.ElementConsistent, Codes(f.CheckContentModel(t)));
    }

    [Fact]
    public void Same_name_with_the_same_type_is_consistent()
    {
        var t = Type("t", Seq(E("a", type: Str), E("b"), E("a", type: Str)));
        Assert.DoesNotContain(ContentModelCodes.ElementConsistent, Codes(Factory().CheckContentModel(t)));
    }

    [Fact]
    public void Same_name_with_different_anonymous_types_is_inconsistent()
    {
        var t1 = Type("", Seq(E("x"))); var t2 = Type("", Seq(E("x")));
        var t = Type("t", Seq(E("a", type: t1), E("b"), E("a", type: t2)));
        Assert.Contains(ContentModelCodes.ElementConsistent, Codes(Factory().CheckContentModel(t)));
    }

    [Fact]
    public void Substitution_member_with_a_name_clash_is_inconsistent()
    {
        var head = Elem("head", Str);
        var m = Elem("a", Str); m.SubstitutionGroup = head;
        var f = Factory(head, m);
        var t = Type("t", Seq(P(head), E("a", type: Int)));
        Assert.Contains(ContentModelCodes.ElementConsistent, Codes(f.CheckContentModel(t)));
    }

    [Fact]
    public void All_must_be_the_whole_content_model()
    {
        var t = Type("t", Seq(E("x"), All(E("a"), E("b"))));
        Assert.Contains(ContentModelCodes.AllLimitedPlacement, Codes(Factory().CheckContentModel(t)));
        var t2 = Type("t2", Choice(All(E("a"))));
        Assert.Contains(ContentModelCodes.AllLimitedPlacement, Codes(Factory().CheckContentModel(t2)));
    }

    [Fact]
    public void All_particle_occurrence_is_limited()
    {
        var bad = All(E("a")); bad.MaxOccurs = 2;
        Assert.Contains(ContentModelCodes.AllLimitedPlacement, Codes(Factory().CheckContentModel(Type("t", bad))));
        var ok = All(E("a")); ok.MinOccurs = 0;
        Assert.Empty(Factory().CheckContentModel(Type("t2", ok)));
    }

    [Fact]
    public void All_children_are_elements_with_max_one()
    {
        Assert.Contains(ContentModelCodes.AllLimitedChildren, Codes(Factory().CheckContentModel(Type("t", All(E("a", 1, 2))))));
        Assert.Contains(ContentModelCodes.AllLimitedChildren, Codes(Factory().CheckContentModel(Type("t", All(Any())))));
        Assert.Contains(ContentModelCodes.AllLimitedChildren, Codes(Factory().CheckContentModel(Type("t", All(Seq(E("a")))))));
        Assert.Empty(Factory().CheckContentModel(Type("t", All(E("a", 0, 1), E("b")))));
    }

    [Fact]
    public void Extending_an_all_type_with_more_particles_violates_all_limits()
    {
        var b = Type("B", All(E("a")));
        var ext = Type("D", DerivationBuilders.ExtendParticle(b.Particle, Seq(E("z"))), baseType: b, method: DerivationMethod.Extension);
        Assert.Contains(ContentModelCodes.AllLimitedPlacement, Codes(Factory().CheckContentModel(ext)));
    }

    [Fact]
    public void Circular_group_is_reported_not_looped()
    {
        var g = new XsdModelGroup { Compositor = Compositor.Sequence };
        g.Particles.Add(P(g));
        var t = Type("t", P(g));
        Assert.Contains(ContentModelCodes.GroupCircular, Codes(Factory().CheckContentModel(t)));
    }

    [Fact]
    public void Min_greater_than_max_is_reported()
    {
        var t = Type("t", Seq(E("a", 3, 2)));
        Assert.Contains(ContentModelCodes.ParticleProps + ".2.1", Codes(Factory().CheckContentModel(t)));
    }

    [Fact]
    public void Max_occurs_zero_removes_the_particle()
    {
        var t = Type("t", Seq(E("a"), E("gone", 0, 0), E("b")));
        Assert.True(Accepts(Factory(), t, "a b"));
        Assert.False(Accepts(Factory(), t, "a gone b"));
    }
}

public class WildcardOperationTests
{
    private static XsdWildcard Any_ => Wild(NamespaceConstraintVariety.Any);
    private static XsdWildcard En(params string[] ns) => Wild(NamespaceConstraintVariety.Enumeration, ProcessContents.Strict, ns);
    private static XsdWildcard Oth(string tns) => WildcardOperations.Other(tns);

    [Fact]
    public void Intersection_matrix()
    {
        Assert.Equal(NamespaceConstraintVariety.Any, WildcardOperations.Intersect(Any_, Any_)!.Variety);
        Assert.Equal(["a"], WildcardOperations.Intersect(Any_, En("a"))!.Namespaces);
        Assert.Equal(["a"], WildcardOperations.Intersect(En("a", "b"), En("a", "c"))!.Namespaces);
        Assert.Empty(WildcardOperations.Intersect(En("a"), En("b"))!.Namespaces);
        // enumeration minus the negated names
        Assert.Equal(["b"], WildcardOperations.Intersect(Oth("a"), En("a", "b", ""))!.Namespaces);
        Assert.Equal(["b"], WildcardOperations.Intersect(En("a", "b", ""), Oth("a"))!.Namespaces);
        // same negation
        var same = WildcardOperations.Intersect(Oth("a"), Oth("a"))!;
        Assert.Equal(NamespaceConstraintVariety.Not, same.Variety);
        Assert.False(same.Allows("a"));
        Assert.False(same.Allows(""));
        Assert.True(same.Allows("b"));
        // different negations cannot be expressed in XSD 1.0
        Assert.Null(WildcardOperations.Intersect(Oth("a"), Oth("b")));
        // not(absent) with not(a) is not(a)
        var w = WildcardOperations.Intersect(Oth(""), Oth("a"))!;
        Assert.False(w.Allows("a"));
        Assert.True(w.Allows("b"));
    }

    [Fact]
    public void Union_matrix()
    {
        Assert.Equal(NamespaceConstraintVariety.Any, WildcardOperations.Union(Any_, En("a"))!.Variety);
        Assert.Equal(["a", "b"], WildcardOperations.Union(En("a"), En("b"))!.Namespaces.Order().ToArray());
        // other(a) united with a set containing a and absent is any
        Assert.Equal(NamespaceConstraintVariety.Any, WildcardOperations.Union(Oth("a"), En("a", ""))!.Variety);
        // set containing only a: other(a) united gives not(absent)
        var u = WildcardOperations.Union(Oth("a"), En("a"))!;
        Assert.True(u.Allows("a"));
        Assert.False(u.Allows(""));
        Assert.True(u.Allows("z"));
        // set with absent only: not expressible
        Assert.Null(WildcardOperations.Union(Oth("a"), En("")));
        // different negations unite to not(absent)
        var nn = WildcardOperations.Union(Oth("a"), Oth("b"))!;
        Assert.True(nn.Allows("a"));
        Assert.True(nn.Allows("b"));
        Assert.False(nn.Allows(""));
        Assert.False(WildcardOperations.Union(Oth("a"), Oth("a"))!.Allows("a"));
    }

    [Fact]
    public void Subset_matrix()
    {
        Assert.True(WildcardOperations.IsSubset(En("a"), Any_));
        Assert.True(WildcardOperations.IsSubset(Any_, Any_));
        Assert.False(WildcardOperations.IsSubset(Any_, En("a")));
        Assert.False(WildcardOperations.IsSubset(Any_, Oth("a")));
        Assert.True(WildcardOperations.IsSubset(En("a"), En("a", "b")));
        Assert.False(WildcardOperations.IsSubset(En("a", "c"), En("a", "b")));
        Assert.True(WildcardOperations.IsSubset(En("b"), Oth("a")));
        Assert.False(WildcardOperations.IsSubset(En("a"), Oth("a")));
        Assert.False(WildcardOperations.IsSubset(En(""), Oth("a")));        // ##other excludes absent
        Assert.True(WildcardOperations.IsSubset(Oth("a"), Oth("a")));
        Assert.False(WildcardOperations.IsSubset(Oth("a"), En("a", "b")));
        Assert.True(WildcardOperations.IsSubset(Oth("a"), Oth("")));        // not a, not absent  within  not absent
        Assert.False(WildcardOperations.IsSubset(Oth(""), Oth("a")));
    }

    [Fact]
    public void Overlap_matrix()
    {
        Assert.True(WildcardOperations.Overlaps(Any_, En("a")));
        Assert.False(WildcardOperations.Overlaps(Any_, En()));
        Assert.True(WildcardOperations.Overlaps(En("a", "b"), En("b")));
        Assert.False(WildcardOperations.Overlaps(En("a"), En("b")));
        Assert.True(WildcardOperations.Overlaps(Oth("a"), En("b")));
        Assert.False(WildcardOperations.Overlaps(Oth("a"), En("a")));
        Assert.True(WildcardOperations.Overlaps(Oth("a"), Oth("b")));
    }

    [Fact]
    public void Process_contents_strength()
    {
        Assert.True(WildcardOperations.IsSameOrStronger(ProcessContents.Strict, ProcessContents.Lax));
        Assert.True(WildcardOperations.IsSameOrStronger(ProcessContents.Lax, ProcessContents.Skip));
        Assert.True(WildcardOperations.IsSameOrStronger(ProcessContents.Skip, ProcessContents.Skip));
        Assert.False(WildcardOperations.IsSameOrStronger(ProcessContents.Skip, ProcessContents.Lax));
        Assert.False(WildcardOperations.IsSameOrStronger(ProcessContents.Lax, ProcessContents.Strict));
    }

    [Fact]
    public void Result_takes_process_contents_of_the_first_operand()
    {
        var a = Wild(NamespaceConstraintVariety.Any, ProcessContents.Lax);
        var b = Wild(NamespaceConstraintVariety.Any, ProcessContents.Skip);
        Assert.Equal(ProcessContents.Lax, WildcardOperations.Intersect(a, b)!.ProcessContents);
        Assert.Equal(ProcessContents.Skip, WildcardOperations.Union(b, a)!.ProcessContents);
    }
}
