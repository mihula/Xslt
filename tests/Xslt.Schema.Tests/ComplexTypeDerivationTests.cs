using Xslt.Schema.Components;
using Xslt.Schema.ContentModels;
using Xslt.XPath.Schema;
using static Xslt.Schema.Tests.Cm;

namespace Xslt.Schema.Tests;

public class ParticleRestrictionTests
{
    private static bool Restricts(XsdParticle r, XsdParticle b) => ParticleRestriction.IsValidRestriction(r, b, out _);

    [Fact]
    public void Identical_particles_restrict_each_other() =>
        Assert.True(Restricts(Seq(E("a"), E("b", 0, 1)), Seq(E("a"), E("b", 0, 1))));

    [Fact]
    public void Sequence_dropping_optional_and_narrowing_occurrence()
    {
        var b = Seq(E("a"), E("b", 0, 1), E("c", 0, Unb));
        Assert.True(Restricts(Seq(E("a"), E("c", 1, 3)), b));
        Assert.True(Restricts(Seq(E("a"), E("b"), E("c", 0, 0)), b));
        Assert.True(Restricts(Seq(E("a")), b));
    }

    [Fact]
    public void Sequence_adding_a_particle_or_widening_is_invalid()
    {
        var b = Seq(E("a"), E("b", 0, 1));
        Assert.False(Restricts(Seq(E("a"), E("b"), E("d")), b));
        Assert.False(Restricts(Seq(E("a", 0, 1), E("b")), b));       // a becomes optional: wider
        Assert.False(Restricts(Seq(E("a"), E("b", 0, 2)), b));       // wider maximum
        Assert.False(Restricts(Seq(E("b"), E("a")), b));             // order changed
    }

    [Fact]
    public void Dropping_a_required_base_particle_is_invalid() =>
        Assert.False(Restricts(Seq(E("b")), Seq(E("a"), E("b"))));

    [Fact]
    public void Group_occurrence_must_be_within_base()
    {
        Assert.True(Restricts(Seq(1, 2, E("a")), Seq(0, Unb, E("a"))));
        Assert.False(Restricts(Seq(0, Unb, E("a")), Seq(1, 2, E("a"))));
    }

    [Fact]
    public void Choice_to_choice_with_fewer_branches()
    {
        var b = Choice(E("a"), E("b"), E("c"));
        Assert.True(Restricts(Choice(E("a"), E("c")), b));
        Assert.False(Restricts(Choice(E("a"), E("d")), b));
        Assert.False(Restricts(Choice(E("c"), E("a")), b));          // RecurseLax keeps order
    }

    [Fact]
    public void Sequence_into_choice_maps_each_child()
    {
        var b = Choice(0, 3, E("a"), E("b"));
        Assert.True(Restricts(Seq(E("a"), E("b")), b));              // total range 2 within 0..3
        Assert.False(Restricts(Seq(E("a"), E("b"), E("a"), E("b")), b));
        Assert.False(Restricts(Seq(E("a"), E("x")), b));
    }

    [Fact]
    public void Choice_into_sequence_is_invalid() =>
        Assert.False(Restricts(Choice(E("a"), E("b")), Seq(E("a"), E("b"))));

    [Fact]
    public void All_to_all_is_unordered()
    {
        var b = All(E("a"), E("b", 0, 1), E("c"));
        Assert.True(Restricts(All(E("c"), E("a")), b));
        Assert.False(Restricts(All(E("c")), b));                     // required a is unmapped
        Assert.False(Restricts(All(E("c"), E("a"), E("z")), b));
    }

    [Fact]
    public void Sequence_into_all()
    {
        var b = All(E("a"), E("b", 0, 1));
        Assert.True(Restricts(Seq(E("b"), E("a")), b));
        Assert.False(Restricts(Seq(E("b")), b));
    }

    [Fact]
    public void Element_restricted_by_type_nillable_and_fixed()
    {
        var baseT = Restrict("Base", Str);
        var narrow = Restrict("Narrow", baseT);
        var be = Elem("a", baseT, global: false);
        Assert.True(Restricts(Seq(P(Elem("a", narrow, global: false))), Seq(P(be))));
        Assert.False(Restricts(Seq(P(Elem("a", Str, global: false))), Seq(P(be))));         // wider type
        var nil = Elem("a", baseT, global: false); nil.Nillable = true;
        Assert.False(Restricts(Seq(P(nil)), Seq(P(be))));
        Assert.True(Restricts(Seq(P(be)), Seq(P(nil))));
        var fx = Elem("a", baseT, global: false); fx.Fixed = "1";
        Assert.False(Restricts(Seq(P(be)), Seq(P(fx))));
        var fx2 = Elem("a", baseT, global: false); fx2.Fixed = "1";
        Assert.True(Restricts(Seq(P(fx2)), Seq(P(fx))));
        var blocked = Elem("a", baseT, global: false); blocked.Block = DerivationSet.Extension;
        Assert.False(Restricts(Seq(P(be)), Seq(P(blocked))));                                // base blocks more than derived
    }

    [Fact]
    public void Element_into_wildcard()
    {
        var w = Wild(NamespaceConstraintVariety.Enumeration, ProcessContents.Strict, "urn:a");
        Assert.True(Restricts(Seq(P(Elem("x", ns: "urn:a", global: false))), Seq(Any(0, Unb, w: w))));
        Assert.False(Restricts(Seq(P(Elem("x", ns: "urn:b", global: false))), Seq(Any(0, Unb, w: w))));
        Assert.False(Restricts(Seq(E("x", 1, 3)), Seq(Any(0, 2, w: Wild(NamespaceConstraintVariety.Any)))));   // range
        Assert.True(Restricts(Seq(E("x", 1, 2)), Seq(Any(0, 2, w: Wild(NamespaceConstraintVariety.Any)))));
    }

    [Fact]
    public void Wildcard_into_wildcard_checks_namespaces_and_process_contents()
    {
        var any = Wild(NamespaceConstraintVariety.Any, ProcessContents.Lax);
        var en = Wild(NamespaceConstraintVariety.Enumeration, ProcessContents.Strict, "urn:a");
        Assert.True(Restricts(Seq(Any(w: en)), Seq(Any(w: any))));
        Assert.False(Restricts(Seq(Any(w: any)), Seq(Any(w: en))));
        var skip = Wild(NamespaceConstraintVariety.Enumeration, ProcessContents.Skip, "urn:a");
        Assert.False(Restricts(Seq(Any(w: skip)), Seq(Any(w: any))));          // skip is weaker than lax
    }

    [Fact]
    public void Group_into_wildcard_needs_every_leaf_allowed_and_total_range()
    {
        var w = Wild(NamespaceConstraintVariety.Enumeration, ProcessContents.Strict, "urn:a");
        var okGroup = Seq(P(Elem("x", ns: "urn:a", global: false)), P(Elem("y", ns: "urn:a", global: false)));
        Assert.True(Restricts(okGroup, Seq(Any(0, 5, w: w))));
        Assert.False(Restricts(okGroup, Seq(Any(0, 1, w: w))));                // two items exceed max 1
        Assert.False(Restricts(Seq(E("x"), E("y")), Seq(Any(0, 5, w: w))));
    }

    [Fact]
    public void Wildcard_cannot_restrict_an_element() =>
        Assert.False(Restricts(Seq(Any()), Seq(E("a"))));

    [Fact]
    public void Pointless_groups_are_collapsed()
    {
        Assert.True(Restricts(Seq(Seq(E("a"))), Seq(E("a"))));
        Assert.True(Restricts(Seq(E("a")), Seq(Seq(E("a")))));
        Assert.True(Restricts(Seq(Choice(E("a"))), Seq(E("a"), E("b", 0, 1))));
    }

    [Fact]
    public void Emptiable_and_total_range()
    {
        Assert.True(ParticleRestriction.IsEmptiable(Seq(E("a", 0, 1), E("b", 0, Unb))));
        Assert.False(ParticleRestriction.IsEmptiable(Seq(E("a", 0, 1), E("b"))));
        Assert.True(ParticleRestriction.IsEmptiable(Choice(E("a"), E("b", 0, 1))));
        Assert.False(ParticleRestriction.IsEmptiable(Choice(E("a"), E("b"))));
        Assert.Equal((2L, 4L), ParticleRestriction.TotalRange(Seq(E("a", 1, 2), E("b", 1, 2))));
        Assert.Equal((1L, 2L), ParticleRestriction.TotalRange(Choice(E("a", 1, 1), E("b", 1, 2))));
        Assert.Equal((0L, 6L), ParticleRestriction.TotalRange(Seq(0, 3, E("a", 0, 2))));
    }
}

public class ComplexTypeCheckerTests
{
    private static readonly ContentModelFactory F = Factory();
    private static readonly ComplexTypeChecker C = new(F);

    private static string[] Check(XsdComplexType t) => Codes(C.Check(t)).ToArray();

    private static XsdComplexType Base(bool mixed = false) => Type("Base", Seq(E("a"), E("b", 0, 1)), mixed);

    private static XsdComplexType Ext(XsdComplexType b, XsdParticle? added, bool? mixed = null)
    {
        var t = Type("Ext", DerivationBuilders.ExtendParticle(b.Particle, added), mixed ?? b.Mixed, b, DerivationMethod.Extension);
        return t;
    }

    // ------------------------------------------------------------ extension

    [Fact]
    public void Valid_extension_adds_particles_after_the_base()
    {
        var b = Base();
        Assert.Empty(Check(Ext(b, Seq(E("c")))));
        Assert.Empty(Check(Ext(b, null)));
    }

    [Fact]
    public void Extension_that_replaces_the_base_content_is_invalid()
    {
        var b = Base();
        var t = Type("Ext", Seq(E("x")), false, b, DerivationMethod.Extension);
        Assert.Contains(ContentModelCodes.CtExtends, Check(t));
    }

    [Fact]
    public void Extension_that_drops_the_content_is_invalid()
    {
        var t = Type("Ext", null, false, Base(), DerivationMethod.Extension);
        Assert.Contains(ContentModelCodes.CtExtends, Check(t));
    }

    [Fact]
    public void Extension_may_not_change_mixedness()
    {
        var b = Base();
        var t = Type("Ext", DerivationBuilders.ExtendParticle(b.Particle, Seq(E("c"))), true, b, DerivationMethod.Extension);
        Assert.Contains(ContentModelCodes.CtExtends, Check(t));
        var mb = Base(mixed: true);
        var t2 = Type("Ext2", DerivationBuilders.ExtendParticle(mb.Particle, Seq(E("c"))), false, mb, DerivationMethod.Extension);
        Assert.Contains(ContentModelCodes.CtExtends, Check(t2));
    }

    [Fact]
    public void Extension_of_empty_base_may_add_anything_including_mixed()
    {
        var empty = Type("Empty", null);
        Assert.Empty(Check(Type("Ext", Seq(E("a")), false, empty, DerivationMethod.Extension)));
        Assert.Empty(Check(Type("Ext2", Seq(E("a")), true, empty, DerivationMethod.Extension)));
    }

    [Fact]
    public void Extension_must_keep_base_attributes_and_wildcard()
    {
        var b = Base();
        b.AttributeUses.Add(Attr("id"));
        var t = Ext(b, Seq(E("c")));
        Assert.Contains(ContentModelCodes.CtExtends, Check(t));              // id missing
        t.AttributeUses.Add(b.AttributeUses[0]);
        Assert.Empty(Check(t));
        b.AttributeWildcard = Wild(NamespaceConstraintVariety.Enumeration, ProcessContents.Strict, "urn:a");
        Assert.Contains(ContentModelCodes.CtExtends, Check(t));              // wildcard dropped
        t.AttributeWildcard = Wild(NamespaceConstraintVariety.Enumeration, ProcessContents.Strict, "urn:a", "urn:b");
        Assert.Empty(Check(t));
        t.AttributeWildcard = Wild(NamespaceConstraintVariety.Enumeration, ProcessContents.Strict, "urn:b");
        Assert.Contains(ContentModelCodes.CtExtends, Check(t));              // not a superset
    }

    [Fact]
    public void Final_blocks_extension_and_restriction()
    {
        var b = Base(); b.Final = DerivationSet.Extension;
        Assert.Contains(ContentModelCodes.FinalViolation, Check(Ext(b, Seq(E("c")))));
        var b2 = Base(); b2.Final = DerivationSet.Restriction;
        var r = Type("R", Seq(E("a")), false, b2, DerivationMethod.Restriction);
        Assert.Contains(ContentModelCodes.FinalViolation, Check(r));
        Assert.DoesNotContain(ContentModelCodes.FinalViolation, Check(Ext(b2, Seq(E("c")))));
    }

    [Fact]
    public void Simple_content_extension_keeps_the_simple_type()
    {
        var sc = SimpleContentType("S", Str);
        var ok = SimpleContentType("S2", Str, sc);
        ok.AttributeUses.Add(Attr("x"));
        Assert.Empty(Check(ok));
        var bad = SimpleContentType("S3", Int, sc);
        Assert.Contains(ContentModelCodes.CtExtends, Check(bad));
        var overSimple = SimpleContentType("S4", Str, Str);
        Assert.Empty(Check(overSimple));
        var wrong = SimpleContentType("S5", Int, Str);
        Assert.Contains(ContentModelCodes.CtExtends, Check(wrong));
        var restrictSimple = SimpleContentType("S6", Str, Str, DerivationMethod.Restriction);
        Assert.Contains(ContentModelCodes.DerivationOkRestriction, Check(restrictSimple));
    }

    // ------------------------------------------------------------ restriction

    private static XsdComplexType Restr(XsdComplexType b, XsdParticle? p, bool mixed = false) => Type("R", p, mixed, b, DerivationMethod.Restriction);

    [Fact]
    public void Valid_restriction()
    {
        var b = Type("B", Seq(E("a"), E("b", 0, 1), E("c", 0, Unb)));
        Assert.Empty(Check(Restr(b, Seq(E("a"), E("c", 1, 2)))));
    }

    [Fact]
    public void Restriction_adding_an_element_is_invalid()
    {
        var b = Type("B", Seq(E("a")));
        Assert.Contains(ContentModelCodes.ParticleRestrict, Check(Restr(b, Seq(E("a"), E("x")))));
    }

    [Fact]
    public void Restriction_to_empty_needs_an_emptiable_base()
    {
        Assert.Empty(Check(Restr(Type("B", Seq(E("a", 0, 1))), null)));
        Assert.Contains(ContentModelCodes.DerivationOkRestriction + ".5.3", Check(Restr(Type("B", Seq(E("a"))), null)));
        Assert.Empty(Check(Restr(Type("E", null), null)));
        Assert.Contains(ContentModelCodes.DerivationOkRestriction + ".5.3", Check(Restr(SimpleContentType("S", Str), null)));
    }

    [Fact]
    public void Restriction_of_empty_cannot_add_content() =>
        Assert.Contains(ContentModelCodes.DerivationOkRestriction + ".5.2", Check(Restr(Type("E", null), Seq(E("a")))));

    [Fact]
    public void Restriction_may_not_change_mixedness()
    {
        Assert.Contains(ContentModelCodes.DerivationOkRestriction + ".5.2", Check(Restr(Type("B", Seq(E("a", 0, 1))), Seq(E("a")), mixed: true)));
        Assert.Contains(ContentModelCodes.DerivationOkRestriction + ".5.2", Check(Restr(Type("B", Seq(E("a", 0, 1)), true), Seq(E("a")), mixed: false)));
        Assert.Empty(Check(Restr(Type("B", Seq(E("a", 0, 1)), true), Seq(E("a")), mixed: true)));
    }

    [Fact]
    public void Simple_content_restriction_needs_a_derived_simple_type()
    {
        var narrow = Restrict("Narrow", Str);
        var b = SimpleContentType("B", Str);
        Assert.Empty(Check(SimpleContentType("R", narrow, b, DerivationMethod.Restriction)));
        var wide = SimpleContentType("B2", narrow);
        Assert.Contains(ContentModelCodes.DerivationOkRestriction + ".5.1", Check(SimpleContentType("R2", Str, wide, DerivationMethod.Restriction)));
    }

    [Fact]
    public void Simple_content_may_restrict_emptiable_mixed_content()
    {
        var mixedEmptiable = Type("M", Seq(E("a", 0, 1)), true);
        Assert.Empty(Check(SimpleContentType("R", Str, mixedEmptiable, DerivationMethod.Restriction)));
        var mixedRequired = Type("M2", Seq(E("a")), true);
        Assert.Contains(ContentModelCodes.DerivationOkRestriction + ".5.1", Check(SimpleContentType("R2", Str, mixedRequired, DerivationMethod.Restriction)));
    }

    [Fact]
    public void Restriction_attribute_rules()
    {
        var narrow = Restrict("Narrow", Str);
        var b = Type("B", Seq(E("a")));
        b.AttributeUses.Add(Attr("req", required: true));
        b.AttributeUses.Add(Attr("opt"));
        b.AttributeUses.Add(Attr("fx", fixedValue: "7"));

        var good = Restr(b, Seq(E("a")));
        good.AttributeUses.Add(Attr("req", narrow, required: true));
        good.AttributeUses.Add(Attr("fx", fixedValue: "7"));
        good.AttributeUses.Add(Attr("opt", prohibited: true));            // prohibiting an optional attribute is fine
        Assert.Empty(Check(good));

        var missingRequired = Restr(b, Seq(E("a")));
        missingRequired.AttributeUses.Add(Attr("fx", fixedValue: "7"));
        Assert.Contains(ContentModelCodes.DerivationOkRestriction + ".3", Check(missingRequired));

        var prohibitedRequired = Restr(b, Seq(E("a")));
        prohibitedRequired.AttributeUses.Add(Attr("req", prohibited: true, required: true));
        prohibitedRequired.AttributeUses.Add(Attr("fx", fixedValue: "7"));
        Assert.Contains(ContentModelCodes.DerivationOkRestriction + ".3", Check(prohibitedRequired));

        var relaxed = Restr(b, Seq(E("a")));
        relaxed.AttributeUses.Add(Attr("req"));                           // required -> optional
        relaxed.AttributeUses.Add(Attr("fx", fixedValue: "7"));
        Assert.Contains(ContentModelCodes.DerivationOkRestriction + ".2.1.1", Check(relaxed));

        var widened = Restr(b, Seq(E("a")));
        widened.AttributeUses.Add(Attr("req", Builtin("anyAtomicType"), required: true));
        widened.AttributeUses.Add(Attr("fx", fixedValue: "7"));
        Assert.Contains(ContentModelCodes.DerivationOkRestriction + ".2.1.2", Check(widened));

        var otherFixed = Restr(b, Seq(E("a")));
        otherFixed.AttributeUses.Add(Attr("req", required: true));
        otherFixed.AttributeUses.Add(Attr("fx", fixedValue: "8"));
        Assert.Contains(ContentModelCodes.DerivationOkRestriction + ".2.1.3", Check(otherFixed));

        var added = Restr(b, Seq(E("a")));
        added.AttributeUses.Add(Attr("req", required: true));
        added.AttributeUses.Add(Attr("fx", fixedValue: "7"));
        added.AttributeUses.Add(Attr("brandNew"));
        Assert.Contains(ContentModelCodes.DerivationOkRestriction + ".2.2", Check(added));
    }

    [Fact]
    public void Restriction_new_attribute_is_allowed_by_a_base_wildcard()
    {
        var b = Type("B", Seq(E("a")));
        b.AttributeWildcard = Wild(NamespaceConstraintVariety.Enumeration, ProcessContents.Lax, "urn:a");
        var r = Restr(b, Seq(E("a")));
        r.AttributeUses.Add(Attr("x", ns: "urn:a"));
        Assert.Empty(Check(r));
        var r2 = Restr(b, Seq(E("a")));
        r2.AttributeUses.Add(Attr("x", ns: "urn:b"));
        Assert.Contains(ContentModelCodes.DerivationOkRestriction + ".2.2", Check(r2));
    }

    [Fact]
    public void Restriction_attribute_wildcard_rules()
    {
        var b = Type("B", Seq(E("a")));
        var r = Restr(b, Seq(E("a")));
        r.AttributeWildcard = Wild(NamespaceConstraintVariety.Any);
        Assert.Contains(ContentModelCodes.DerivationOkRestriction + ".4.1", Check(r));       // base has none

        b.AttributeWildcard = Wild(NamespaceConstraintVariety.Enumeration, ProcessContents.Lax, "urn:a", "urn:b");
        r.AttributeWildcard = Wild(NamespaceConstraintVariety.Enumeration, ProcessContents.Strict, "urn:a");
        Assert.Empty(Check(r));
        r.AttributeWildcard = Wild(NamespaceConstraintVariety.Enumeration, ProcessContents.Strict, "urn:c");
        Assert.Contains(ContentModelCodes.DerivationOkRestriction + ".4.2", Check(r));
        r.AttributeWildcard = Wild(NamespaceConstraintVariety.Enumeration, ProcessContents.Skip, "urn:a");
        Assert.Contains(ContentModelCodes.DerivationOkRestriction + ".4.3", Check(r));
    }

    [Fact]
    public void Anything_restricts_any_type()
    {
        var t = Type("T", Seq(E("a"), E("b")), false, AnyType, DerivationMethod.Restriction);
        Assert.Empty(Check(t));
        var e = Type("E", Seq(E("a")), false, AnyType, DerivationMethod.Extension);
        Assert.Empty(Check(e));
    }

    [Fact]
    public void Circular_derivation_is_reported()
    {
        var a = Type("A", Seq(E("x")));
        var b = Type("B", Seq(E("x")), false, a, DerivationMethod.Extension);
        a.BaseType = b;
        Assert.Contains(ContentModelCodes.CtPropsCircular, Check(a));
    }

    // ------------------------------------------------------------ ct-props-correct

    [Fact]
    public void Duplicate_attribute_uses_and_multiple_ids_are_reported()
    {
        var t = Type("T", Seq(E("a")));
        t.AttributeUses.Add(Attr("x"));
        t.AttributeUses.Add(Attr("x"));
        Assert.Contains(ContentModelCodes.CtPropsDuplicateAttribute, Check(t));

        var t2 = Type("T2", Seq(E("a")));
        t2.AttributeUses.Add(Attr("i1", Builtin("ID")));
        t2.AttributeUses.Add(Attr("i2", Builtin("ID")));
        Assert.Contains(ContentModelCodes.CtPropsMultipleId, Check(t2));
        var t3 = Type("T3", Seq(E("a")));
        t3.AttributeUses.Add(Attr("i1", Builtin("ID")));
        t3.AttributeUses.Add(Attr("i2", Builtin("IDREF")));
        Assert.DoesNotContain(ContentModelCodes.CtPropsMultipleId, Check(t3));
    }

    [Fact]
    public void Attribute_value_constraint_rules()
    {
        var t = Type("T", Seq(E("a")));
        t.AttributeUses.Add(Attr("req", required: true, defaultValue: "x"));
        Assert.Contains(ContentModelCodes.AttributeUseProps + ".default", Check(t));
        var t2 = Type("T2", Seq(E("a")));
        t2.AttributeUses.Add(Attr("i", Builtin("ID"), defaultValue: "x"));
        Assert.Contains(ContentModelCodes.AttributeProps + ".3", Check(t2));
        var t3 = Type("T3", Seq(E("a")));
        t3.AttributeUses.Add(Attr("v", defaultValue: "x", fixedValue: "y"));
        Assert.Contains(ContentModelCodes.AttributeUseProps, Check(t3));
    }

    [Fact]
    public void Content_kind_consistency()
    {
        var t = Type("T", Seq(E("a")));
        t.Content = ComplexContentKind.Empty;
        Assert.Contains(ContentModelCodes.CtPropsContent, Check(t));
        var m = Type("M", Seq(E("a")), true);
        m.Mixed = false;
        Assert.Contains(ContentModelCodes.CtPropsContent, Check(m));
        var s = SimpleContentType("S", Str);
        s.SimpleContentType = null;
        Assert.Contains(ContentModelCodes.CtPropsContent, Check(s));
    }

    [Fact]
    public void Content_model_errors_surface_through_the_type_check()
    {
        var t = Type("T", Seq(E("a", 0, 1), E("a")));
        Assert.Contains(ContentModelCodes.NonAmbiguous, Check(t));
    }

    // ------------------------------------------------------------ elements, substitution groups

    private static string[] CheckEl(XsdElementDecl e) => Codes(C.CheckElement(e)).ToArray();

    [Fact]
    public void Element_value_constraints_need_character_content()
    {
        var e = Elem("e", Str); e.Default = "x";
        Assert.Empty(CheckEl(e));
        var el = Elem("e", Type("T", Seq(E("a")))); el.Default = "x";
        Assert.Contains(ContentModelCodes.ElementProps + ".2", CheckEl(el));
        var sc = Elem("e", SimpleContentType("S", Str)); sc.Fixed = "x";
        Assert.Empty(CheckEl(sc));
        var mixedOk = Elem("e", Type("M", Seq(E("a", 0, 1)), true)); mixedOk.Default = "x";
        Assert.Empty(CheckEl(mixedOk));
        var mixedBad = Elem("e", Type("M2", Seq(E("a")), true)); mixedBad.Default = "x";
        Assert.Contains(ContentModelCodes.ElementProps + ".2", CheckEl(mixedBad));
        var both = Elem("e"); both.Default = "a"; both.Fixed = "a";
        Assert.Contains(ContentModelCodes.ElementProps + ".1", CheckEl(both));
        var id = Elem("e", Builtin("ID")); id.Default = "a";
        Assert.Contains(ContentModelCodes.ElementProps + ".5", CheckEl(id));
    }

    [Fact]
    public void Value_validator_seam_is_used_when_set()
    {
        var checker = new ComplexTypeChecker(F) { ValueValidator = (_, v) => v != "bad" };
        var e = Elem("e", Str); e.Default = "bad";
        Assert.Contains(ContentModelCodes.ElementProps + ".2", Codes(checker.CheckElement(e)));
        e.Default = "good";
        Assert.Empty(checker.CheckElement(e));
    }

    [Fact]
    public void Substitution_group_type_must_derive_from_the_head_type()
    {
        var baseT = Type("B", Seq(E("a")));
        var ext = Type("D", DerivationBuilders.ExtendParticle(baseT.Particle, Seq(E("z"))), false, baseT, DerivationMethod.Extension);
        var head = Elem("head", baseT);
        var ok = Elem("m", ext); ok.SubstitutionGroup = head;
        Assert.Empty(CheckEl(ok));
        var unrelated = Elem("m2", Type("U", Seq(E("q")))); unrelated.SubstitutionGroup = head;
        Assert.Contains(ContentModelCodes.SubstitutionGroup, CheckEl(unrelated));
        head.Block = DerivationSet.Extension;
        Assert.Contains(ContentModelCodes.SubstitutionGroup + ".block", CheckEl(ok));
        head.Block = DerivationSet.None;
        head.Final = DerivationSet.Substitution;
        Assert.Contains(ContentModelCodes.SubstitutionGroup + ".final", CheckEl(ok));
    }

    [Fact]
    public void Substitution_group_cycle_and_local_member_are_reported()
    {
        var a = Elem("a"); var b = Elem("b");
        a.SubstitutionGroup = b; b.SubstitutionGroup = a;
        Assert.Contains(ContentModelCodes.SubstitutionGroup, CheckEl(a));
        var loc = Elem("l", global: false); loc.SubstitutionGroup = Elem("h");
        Assert.Contains(ContentModelCodes.SubstitutionGroup, CheckEl(loc));
    }

    [Fact]
    public void Abstract_and_nillable_data_are_carried_by_the_declaration()
    {
        var e = Elem("e"); e.Abstract = true; e.Nillable = true;
        Assert.True(((ISchemaElementDecl)e).IsAbstract);
        Assert.True(e.Nillable);
        Assert.Empty(CheckEl(e));
    }
}

public class TypeDerivationTests
{
    [Fact]
    public void Derivation_allowed_honours_final_and_block()
    {
        var b = Type("B", Seq(E("a")));
        var ext = Type("D", DerivationBuilders.ExtendParticle(b.Particle, Seq(E("z"))), false, b, DerivationMethod.Extension);
        var res = Type("R", Seq(E("a")), false, b, DerivationMethod.Restriction);
        Assert.True(TypeDerivation.IsDerivationAllowed(ext, b, DerivationSet.None));
        Assert.True(TypeDerivation.IsDerivationAllowed(b, b, DerivationSet.All));
        Assert.False(TypeDerivation.IsDerivationAllowed(ext, b, DerivationSet.Extension));
        Assert.True(TypeDerivation.IsDerivationAllowed(res, b, DerivationSet.Extension));
        b.Block = DerivationSet.Restriction;
        Assert.False(TypeDerivation.IsDerivationAllowed(res, b, DerivationSet.None));
        b.Block = DerivationSet.None; b.Final = DerivationSet.Restriction;
        Assert.False(TypeDerivation.IsDerivationAllowed(res, b, DerivationSet.None));
        Assert.False(TypeDerivation.IsDerivationAllowed(b, ext, DerivationSet.None));       // not derived
    }

    [Fact]
    public void Union_base_accepts_member_derived_types()
    {
        var u = new XsdSimpleType { Name = new Xslt.XPath.Xdm.QName("", "U"), Variety = SimpleTypeVariety.Union, Derivation = DerivationMethod.Union, BaseType = Builtin("anySimpleType") };
        var narrowInt = Restrict("NI", Int);
        u.Members.Add(Int); u.Members.Add(Str);
        Assert.True(TypeDerivation.IsValidlyDerivedSimple(narrowInt, u));
        Assert.False(TypeDerivation.IsValidlyDerivedSimple(Builtin("boolean"), u));
    }
}

public class DerivationBuilderTests
{
    [Fact]
    public void Extend_particle_cases()
    {
        var b = Seq(E("a")); var e = Seq(E("b"));
        Assert.Same(b, DerivationBuilders.ExtendParticle(b, null));
        Assert.Same(e, DerivationBuilders.ExtendParticle(null, e));
        Assert.Null(DerivationBuilders.ExtendParticle(null, null));
        Assert.Same(b, DerivationBuilders.ExtendParticle(b, Seq()));          // nothing added
        var both = DerivationBuilders.ExtendParticle(b, e)!;
        var g = (XsdModelGroup)both.Term;
        Assert.Equal(Compositor.Sequence, g.Compositor);
        Assert.Same(b, g.Particles[0]);
        Assert.Same(e, g.Particles[1]);
        // and the effective model matches base then extension
        var t = Type("T", both);
        Assert.True(Accepts(Factory(), t, "a b"));
        Assert.False(Accepts(Factory(), t, "b"));
    }

    [Fact]
    public void Attribute_resolution_for_extension_and_restriction()
    {
        var b = Type("B", Seq(E("a")));
        b.AttributeUses.Add(Attr("p"));
        b.AttributeUses.Add(Attr("q", required: true));
        var group = new XsdAttributeGroup { Name = new Xslt.XPath.Xdm.QName("", "G") };
        group.AttributeUses.Add(Attr("g1"));

        var ext = DerivationBuilders.ResolveAttributes([Attr("own")], [group], null, b, DerivationMethod.Extension);
        Assert.Equal(["g1", "own", "p", "q"], ext.Uses.Select(u => u.Declaration.Name.Local).Order().ToArray());
        Assert.Empty(ext.Diagnostics);

        var res = DerivationBuilders.ResolveAttributes([Attr("p", prohibited: true), Attr("q", required: true)], [], null, b, DerivationMethod.Restriction);
        Assert.Equal(["q"], res.Uses.Select(u => u.Declaration.Name.Local).ToArray());

        var dup = DerivationBuilders.ResolveAttributes([Attr("g1")], [group], null, null, DerivationMethod.Restriction);
        Assert.Contains(ContentModelCodes.CtPropsDuplicateAttribute, Codes(dup.Diagnostics));
    }

    [Fact]
    public void Attribute_wildcard_resolution()
    {
        var b = Type("B", Seq(E("a")));
        b.AttributeWildcard = Wild(NamespaceConstraintVariety.Enumeration, ProcessContents.Lax, "urn:a");
        var g = new XsdAttributeGroup { Name = new Xslt.XPath.Xdm.QName("", "G"), AttributeWildcard = Wild(NamespaceConstraintVariety.Enumeration, ProcessContents.Strict, "urn:a", "urn:b") };
        var own = Wild(NamespaceConstraintVariety.Enumeration, ProcessContents.Skip, "urn:b", "urn:a", "urn:c");

        // restriction: own ∩ group, base ignored
        var r = DerivationBuilders.ResolveAttributes([], [g], own, b, DerivationMethod.Restriction);
        Assert.Equal(["urn:a", "urn:b"], r.Wildcard!.Namespaces.Order().ToArray());
        Assert.Equal(ProcessContents.Skip, r.Wildcard.ProcessContents);

        // extension: united with the base wildcard
        var ex = DerivationBuilders.ResolveAttributes([], [], Wild(NamespaceConstraintVariety.Enumeration, ProcessContents.Strict, "urn:z"), b, DerivationMethod.Extension);
        Assert.Equal(["urn:a", "urn:z"], ex.Wildcard!.Namespaces.Order().ToArray());

        // extension inherits the base wildcard when none is declared
        var inh = DerivationBuilders.ResolveAttributes([], [], null, b, DerivationMethod.Extension);
        Assert.Same(b.AttributeWildcard, inh.Wildcard);

        // not expressible intersection
        var g2 = new XsdAttributeGroup { AttributeWildcard = WildcardOperations.Other("urn:x") };
        var g3 = new XsdAttributeGroup { AttributeWildcard = WildcardOperations.Other("urn:y") };
        var bad = DerivationBuilders.ResolveAttributes([], [g2, g3], null, null, DerivationMethod.Restriction);
        Assert.Contains(ContentModelCodes.WildcardIntersect, Codes(bad.Diagnostics));
    }
}
