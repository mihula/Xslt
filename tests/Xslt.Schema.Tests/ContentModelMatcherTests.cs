using System.Diagnostics;
using Xslt.Schema.Components;
using Xslt.Schema.ContentModels;
using static Xslt.Schema.Tests.Cm;

namespace Xslt.Schema.Tests;

public class ContentModelMatcherTests
{
    private static readonly ContentModelFactory F = Factory();

    [Theory]
    [InlineData("a b c", true)]
    [InlineData("a b", false)]
    [InlineData("a c b", false)]
    [InlineData("", false)]
    [InlineData("a b c c", false)]
    public void Sequence_group(string input, bool ok) =>
        Assert.Equal(ok, Accepts(F, Type("t", Seq(E("a"), E("b"), E("c"))), input));

    [Theory]
    [InlineData("a", true)]
    [InlineData("b", true)]
    [InlineData("c", false)]
    [InlineData("a b", false)]
    [InlineData("", false)]
    public void Choice_group(string input, bool ok) =>
        Assert.Equal(ok, Accepts(F, Type("t", Choice(E("a"), E("b"))), input));

    [Theory]
    [InlineData("", true)]
    [InlineData("b", true)]
    [InlineData("a b", true)]
    [InlineData("a", true)]
    [InlineData("b a", false)]
    [InlineData("a a", false)]
    public void Optional_particles(string input, bool ok) =>
        Assert.Equal(ok, Accepts(F, Type("t", Seq(E("a", 0, 1), E("b", 0, 1))), input));

    [Theory]
    [InlineData("a", false)]
    [InlineData("a a", true)]
    [InlineData("a a a", true)]
    [InlineData("a a a a", false)]
    public void Bounded_counter(string input, bool ok) =>
        Assert.Equal(ok, Accepts(F, Type("t", Seq(E("a", 2, 3))), input));

    [Fact]
    public void Unbounded_with_minimum()
    {
        var t = Type("t", Seq(E("a", 2, Unb), E("b")));
        Assert.False(Accepts(F, t, "a b"));
        Assert.True(Accepts(F, t, "a a b"));
        Assert.True(Accepts(F, t, string.Join(' ', Enumerable.Repeat("a", 50)) + " b"));
    }

    [Fact]
    public void Large_max_occurs_uses_a_counter_not_unfolding()
    {
        var t = Type("t", Seq(E("a", 500_000, 1_000_000)));
        var m = F.CreateMatcher();
        m.Start(t);
        for (int i = 1; i <= 499_999; i++) Assert.False(m.TryAccept("a", "").IsError);
        Assert.False(m.CanEnd());
        Assert.False(m.TryAccept("a", "").IsError);
        Assert.True(m.CanEnd());
        Assert.Equal(2, m.Depth);   // sequence frame plus leaf frame, independent of the counter
        for (int i = 500_001; i <= 1_000_000; i++) Assert.False(m.TryAccept("a", "").IsError);
        Assert.True(m.TryAccept("a", "").IsError);
    }

    [Fact]
    public void Large_counters_are_fast()
    {
        var t = Type("t", Seq(E("a", 0, 2_000_000_000)));
        var m = F.CreateMatcher();
        m.Start(t);
        var sw = Stopwatch.StartNew();
        for (int i = 0; i < 300_000; i++) m.TryAccept("a", "");
        Assert.True(sw.ElapsedMilliseconds < 5000);
    }

    [Theory]
    [InlineData("a b c a b c", true)]
    [InlineData("c", true)]
    [InlineData("", true)]
    [InlineData("a b a b c", true)]
    [InlineData("a b", false)]
    [InlineData("a c", false)]
    [InlineData("a b a b", false)]
    public void Nested_unbounded(string input, bool ok)
    {
        // ((a, b)*, c)*  -- the inner group is unambiguous because c ends it
        var t = Type("t", Seq(0, Unb, Seq(0, Unb, E("a"), E("b")), E("c")));
        Assert.Equal(ok, Accepts(F, t, input));
    }

    [Fact]
    public void Group_counter_exact()
    {
        var t = Type("t", Seq(2, 3, E("a"), E("b", 0, 1)));
        Assert.False(Accepts(F, t, "a"));
        Assert.False(Accepts(F, t, "a b"));
        Assert.True(Accepts(F, t, "a a"));
        Assert.True(Accepts(F, t, "a b a"));
        Assert.True(Accepts(F, t, "a b a b a b"));
        Assert.False(Accepts(F, t, "a a a a"));
    }

    [Fact]
    public void Mixed_nested_choice_in_sequence()
    {
        var t = Type("t", Seq(E("h"), Choice(0, Unb, E("p"), E("q")), E("f", 0, 1)));
        Assert.True(Accepts(F, t, "h"));
        Assert.True(Accepts(F, t, "h p q p f"));
        Assert.False(Accepts(F, t, "h f p"));
        Assert.False(Accepts(F, t, "p"));
    }

    [Fact]
    public void Error_leaves_state_unchanged_and_names_expected()
    {
        var t = Type("t", Seq(E("a"), E("b")));
        var m = F.CreateMatcher();
        m.Start(t);
        Assert.True(m.TryAccept("a", "").Kind == MatchKind.Element);
        var bad = m.TryAccept("x", "");
        Assert.True(bad.IsError);
        Assert.Equal(ContentModelCodes.UnexpectedElement, bad.ErrorCode);
        Assert.Equal(["b"], m.GetExpected().Select(e => e.Name!.Value.Local).ToArray());
        Assert.False(m.CanEnd());
        Assert.False(m.TryAccept("b", "").IsError);
        Assert.True(m.CanEnd());
        Assert.Equal(ContentModelCodes.NoElementExpected, m.TryAccept("b", "").ErrorCode);
        Assert.Empty(m.GetExpected());
    }

    [Fact]
    public void Expected_set_includes_optional_followers_and_repeats()
    {
        var t = Type("t", Seq(E("a", 1, Unb), E("b", 0, 1), E("c")));
        var m = F.CreateMatcher();
        m.Start(t);
        Assert.Equal(["a"], Names(m));
        m.TryAccept("a", "");
        Assert.Equal(["a", "b", "c"], Names(m));
        m.TryAccept("b", "");
        Assert.Equal(["c"], Names(m));
    }

    private static string[] Names(ContentModelMatcher m) => m.GetExpected().Select(e => e.Name!.Value.Local).OrderBy(s => s).ToArray();

    [Fact]
    public void Clone_is_independent_and_reset_restarts()
    {
        var t = Type("t", Seq(E("a"), E("b")));
        var m = F.CreateMatcher();
        m.Start(t);
        m.TryAccept("a", "");
        var c = m.Clone();
        Assert.False(c.TryAccept("b", "").IsError);
        Assert.True(c.CanEnd());
        Assert.False(m.CanEnd());
        m.Reset();
        Assert.True(m.TryAccept("b", "").IsError);
        Assert.False(m.TryAccept("a", "").IsError);
        var d = F.CreateMatcher();
        d.CopyStateFrom(m);
        Assert.False(d.TryAccept("b", "").IsError);
        Assert.False(m.CanEnd());
    }

    [Fact]
    public void Empty_and_simple_content_reject_children()
    {
        var m = F.CreateMatcher();
        m.Start(Type("e", null));
        Assert.True(m.CanEnd());
        Assert.Equal(ContentModelCodes.EmptyContentHasElement, m.TryAccept("a", "").ErrorCode);
        m.Start(SimpleContentType("s", Str));
        Assert.True(m.CanEnd());
        Assert.Equal(ContentModelCodes.SimpleContentHasElement, m.TryAccept("a", "").ErrorCode);
        m.Start(Type("mixedEmpty", null, mixed: true));
        Assert.True(m.CanEnd());
        Assert.True(m.TryAccept("a", "").IsError);
    }

    [Fact]
    public void Namespaced_names_are_distinguished()
    {
        var t = Type("t", Seq(P(Elem("a", ns: "urn:x", global: false))));
        Assert.True(Accepts(F, t, "urn:x|a"));
        Assert.False(Accepts(F, t, "a"));
        Assert.False(Accepts(F, t, "urn:y|a"));
    }

    [Fact]
    public void Returned_declaration_is_the_particle_declaration()
    {
        var a = Elem("a", Int, global: false);
        var t = Type("t", Seq(P(a)));
        var m = F.CreateMatcher();
        m.Start(t);
        var r = m.TryAccept("a", "");
        Assert.Same(a, r.Declaration);
    }

    // ------------------------------------------------------------ xs:all

    [Fact]
    public void All_group_any_order_each_once()
    {
        var t = Type("t", All(E("a"), E("b"), E("c", 0, 1)));
        Assert.True(Accepts(F, t, "a b"));
        Assert.True(Accepts(F, t, "b a"));
        Assert.True(Accepts(F, t, "c b a"));
        Assert.False(Accepts(F, t, "a"));          // b missing
        Assert.False(Accepts(F, t, "a a b"));      // duplicate
        Assert.False(Accepts(F, t, "a b d"));
    }

    [Fact]
    public void All_group_optional_as_a_whole()
    {
        var all = All(E("a"), E("b"));
        all.MinOccurs = 0;
        var t = Type("t", all);
        Assert.True(Accepts(F, t, ""));
        Assert.True(Accepts(F, t, "b a"));
        Assert.False(Accepts(F, t, "a"));
    }

    [Fact]
    public void All_group_with_more_than_64_children()
    {
        var kids = Enumerable.Range(0, 70).Select(i => E("e" + i)).ToArray();
        var t = Type("t", All(kids));
        var names = Enumerable.Range(0, 70).Reverse().Select(i => "e" + i).ToList();
        Assert.True(Accepts(F, t, string.Join(' ', names)));
        names.RemoveAt(3);
        Assert.False(Accepts(F, t, string.Join(' ', names)));
        Assert.False(Accepts(F, t, "e69 e69"));
    }

    [Fact]
    public void All_group_expected_lists_unseen_children()
    {
        var t = Type("t", All(E("a"), E("b"), E("c")));
        var m = F.CreateMatcher();
        m.Start(t);
        m.TryAccept("b", "");
        Assert.Equal(["a", "c"], Names(m));
    }

    // ------------------------------------------------------------ wildcards

    [Fact]
    public void Wildcard_namespace_constraints()
    {
        XsdComplexType T(XsdWildcard w) => Type("t", Seq(Any(w: w)));
        Assert.True(Accepts(F, T(Wild(NamespaceConstraintVariety.Any)), "urn:q|z"));
        Assert.True(Accepts(F, T(Wild(NamespaceConstraintVariety.Any)), "z"));
        var other = WildcardOperations.Other("urn:t");
        Assert.True(Accepts(F, T(other), "urn:q|z"));
        Assert.False(Accepts(F, T(other), "urn:t|z"));
        Assert.False(Accepts(F, T(other), "z"));               // ##other excludes no-namespace in XSD 1.0
        var local = Wild(NamespaceConstraintVariety.Enumeration, ProcessContents.Strict, "");
        Assert.True(Accepts(F, T(local), "z"));
        Assert.False(Accepts(F, T(local), "urn:t|z"));
        var list = Wild(NamespaceConstraintVariety.Enumeration, ProcessContents.Strict, "urn:a", "urn:b");
        Assert.True(Accepts(F, T(list), "urn:a|z"));
        Assert.True(Accepts(F, T(list), "urn:b|z"));
        Assert.False(Accepts(F, T(list), "urn:c|z"));
    }

    [Theory]
    [InlineData(ProcessContents.Strict)]
    [InlineData(ProcessContents.Lax)]
    [InlineData(ProcessContents.Skip)]
    public void Wildcard_match_reports_process_contents(object pcValue)
    {
        var pc = (ProcessContents)pcValue;
        var t = Type("t", Seq(Any(0, Unb, pc)));
        var m = F.CreateMatcher();
        m.Start(t);
        var r = m.TryAccept("x", "urn:z");
        Assert.Equal(MatchKind.Wildcard, r.Kind);
        Assert.Equal(pc, r.Wildcard!.ProcessContents);
        Assert.Null(r.Declaration);
    }

    [Fact]
    public void Wildcard_after_element_and_with_counter()
    {
        var t = Type("t", Seq(E("a"), Any(1, 3)));
        Assert.False(Accepts(F, t, "a"));
        Assert.True(Accepts(F, t, "a x"));
        Assert.True(Accepts(F, t, "a x y z"));
        Assert.False(Accepts(F, t, "a x y z w"));
    }

    // ------------------------------------------------------------ substitution groups

    [Fact]
    public void Substitution_group_members_are_accepted_for_the_head()
    {
        var head = Elem("head");
        var m1 = Elem("m1"); m1.SubstitutionGroup = head;
        var m2 = Elem("m2"); m2.SubstitutionGroup = m1;     // transitive
        var other = Elem("other");
        var f = Factory(head, m1, m2, other);
        var t = Type("t", Seq(P(head, 1, Unb)));
        Assert.True(Accepts(f, t, "head m1 m2 head"));
        Assert.False(Accepts(f, t, "other"));
        var m = f.CreateMatcher();
        m.Start(t);
        Assert.Same(m2, m.TryAccept("m2", "").Declaration);
        Assert.Contains("m1", Names(m));
    }

    [Fact]
    public void Abstract_head_accepts_only_its_members()
    {
        var head = Elem("head"); head.Abstract = true;
        var m1 = Elem("m1"); m1.SubstitutionGroup = head;
        var f = Factory(head, m1);
        var t = Type("t", Seq(P(head)));
        Assert.True(Accepts(f, t, "m1"));
        Assert.False(Accepts(f, t, "head"));
        var m = f.CreateMatcher();
        m.Start(t);
        Assert.DoesNotContain("head", Names(m));
    }

    [Fact]
    public void Block_substitution_on_head_removes_members()
    {
        var head = Elem("head"); head.Block = DerivationSet.Substitution;
        var m1 = Elem("m1"); m1.SubstitutionGroup = head;
        var f = Factory(head, m1);
        Assert.False(Accepts(f, Type("t", Seq(P(head))), "m1"));
    }

    [Fact]
    public void Local_element_does_not_get_substitutes()
    {
        var head = Elem("head");
        var m1 = Elem("m1"); m1.SubstitutionGroup = head;
        var f = Factory(head, m1);
        var local = Elem("head", global: false);
        Assert.False(Accepts(f, Type("t", Seq(P(local))), "m1"));
    }

    [Fact]
    public void Member_type_derived_with_blocked_method_is_not_substitutable()
    {
        var baseT = Type("B", Seq(E("x")));
        var ext = Type("D", Seq(E("x"), E("y")), baseType: baseT, method: DerivationMethod.Extension);
        var head = Elem("head", baseT); head.Block = DerivationSet.Extension;
        var m1 = Elem("m1", ext); m1.SubstitutionGroup = head;
        var f = Factory(head, m1);
        Assert.False(Accepts(f, Type("t", Seq(P(head))), "m1"));
        head.Block = DerivationSet.None;
        Assert.True(Accepts(Factory(head, m1), Type("t2", Seq(P(head))), "m1"));
    }
}
