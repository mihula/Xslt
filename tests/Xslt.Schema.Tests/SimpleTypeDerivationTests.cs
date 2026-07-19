using Xslt.Schema;
using Xslt.Schema.Components;
using Xslt.Schema.SimpleTypes;
using Xslt.XPath.Schema;
using Xslt.XPath.Xdm;

namespace Xslt.Schema.Tests;

public class FacetRestrictionConstraintTests
{
    [Fact]
    public void Length_facets_must_narrow_the_base()
    {
        var b = St.R("b", "string", f => { f.MinLength = 2; f.MaxLength = 5; });
        Assert.Empty(St.Errors(St.R("ok", b, f => { f.MinLength = 3; f.MaxLength = 4; })));
        Assert.Contains("minLength-valid-restriction", St.Errors(St.R("a", b, f => f.MinLength = 1)));
        Assert.Contains("maxLength-valid-restriction", St.Errors(St.R("b2", b, f => f.MaxLength = 6)));
        var len = St.R("len", "string", f => f.Length = 3);
        Assert.Contains("length-valid-restriction", St.Errors(St.R("c", len, f => f.Length = 4)));
        Assert.Empty(St.Errors(St.R("c2", len, f => f.Length = 3)));
    }

    [Fact]
    public void Length_facet_consistency()
    {
        Assert.Contains("minLength-less-than-equal-to-maxLength", St.Errors(St.R("a", "string", f => { f.MinLength = 5; f.MaxLength = 2; })));
        Assert.Empty(St.Errors(St.R("a2", "string", f => { f.MinLength = 2; f.MaxLength = 2; })));
        Assert.Contains("length-minLength-maxLength", St.Errors(St.R("b", "string", f => { f.Length = 1; f.MinLength = 2; })));
        Assert.Contains("length-minLength-maxLength", St.Errors(St.R("c", "string", f => { f.Length = 5; f.MaxLength = 2; })));
        Assert.Contains("length-valid-restriction", St.Errors(St.R("d", "string", f => f.Length = -1)));
    }

    [Fact]
    public void Bounds_must_narrow_the_base()
    {
        var b = St.R("b", "int", f => { f.MinInclusive = "0"; f.MaxInclusive = "100"; });
        Assert.Empty(St.Errors(St.R("ok", b, f => { f.MinInclusive = "10"; f.MaxInclusive = "90"; })));
        Assert.Empty(St.Errors(St.R("ok2", b, f => { f.MinExclusive = "0"; f.MaxExclusive = "100"; })));
        Assert.Contains("maxInclusive-valid-restriction", St.Errors(St.R("a", b, f => f.MaxInclusive = "101")));
        Assert.Contains("minInclusive-valid-restriction", St.Errors(St.R("b2", b, f => f.MinInclusive = "-1")));
        Assert.Contains("maxExclusive-valid-restriction", St.Errors(St.R("c", b, f => f.MaxExclusive = "102")));
        Assert.Contains("minExclusive-valid-restriction", St.Errors(St.R("d", b, f => f.MinExclusive = "-1")));
        Assert.Contains("minInclusive-valid-restriction", St.Errors(St.R("e", b, f => f.MinInclusive = "200")));   // above the base maximum
    }

    [Fact]
    public void Bounds_of_built_in_derived_types_are_implicit()
    {
        Assert.Contains("maxInclusive-valid-restriction", St.Errors(St.R("a", "byte", f => f.MaxInclusive = "200")));
        Assert.Contains("minInclusive-valid-restriction", St.Errors(St.R("b", "positiveInteger", f => f.MinInclusive = "0")));
        Assert.Contains("minInclusive-valid-restriction", St.Errors(St.R("c", "unsignedInt", f => f.MinInclusive = "-1")));
        Assert.Empty(St.Errors(St.R("d", "byte", f => { f.MinInclusive = "-128"; f.MaxInclusive = "127"; })));
        Assert.Equal("cvc-maxInclusive-valid", St.Code(St.R("e", "byte", f => f.MaxInclusive = "10"), "11"));
    }

    [Fact]
    public void Bound_consistency_and_single_value()
    {
        Assert.Contains("minInclusive-less-than-equal-to-maxInclusive", St.Errors(St.R("a", "int", f => { f.MinInclusive = "5"; f.MaxInclusive = "4"; })));
        Assert.Empty(St.Errors(St.R("a2", "int", f => { f.MinInclusive = "5"; f.MaxInclusive = "5"; })));
        Assert.Contains("minExclusive-less-than-equal-to-maxExclusive", St.Errors(St.R("b", "int", f => { f.MinExclusive = "5"; f.MaxExclusive = "4"; })));
        Assert.Contains("minExclusive-less-than-maxInclusive", St.Errors(St.R("c", "int", f => { f.MinExclusive = "5"; f.MaxInclusive = "5"; })));
        Assert.Contains("minInclusive-less-than-maxExclusive", St.Errors(St.R("d", "int", f => { f.MinInclusive = "5"; f.MaxExclusive = "5"; })));
        Assert.Contains("src-single-facet-value", St.Errors(St.R("e", "int", f => { f.MaxInclusive = "5"; f.MaxExclusive = "6"; })));
        Assert.Contains("src-single-facet-value", St.Errors(St.R("f", "int", f => { f.MinInclusive = "1"; f.MinExclusive = "0"; })));
        Assert.Contains("maxInclusive-valid-restriction", St.Errors(St.R("g", "int", f => f.MaxInclusive = "abc")));          // not a valid int
        Assert.Contains("maxInclusive-valid-restriction", St.Errors(St.R("h", "int", f => f.MaxInclusive = "2147483648")));
    }

    [Fact]
    public void Digit_facets_must_narrow_the_base()
    {
        var b = St.R("b", "decimal", f => { f.TotalDigits = 5; f.FractionDigits = 2; });
        Assert.Empty(St.Errors(St.R("ok", b, f => { f.TotalDigits = 4; f.FractionDigits = 1; })));
        Assert.Contains("totalDigits-valid-restriction", St.Errors(St.R("a", b, f => f.TotalDigits = 6)));
        Assert.Contains("fractionDigits-valid-restriction", St.Errors(St.R("c", b, f => f.FractionDigits = 3)));
        Assert.Contains("fractionDigits-totalDigits", St.Errors(St.R("d", "decimal", f => { f.TotalDigits = 2; f.FractionDigits = 3; })));
        Assert.Contains("fractionDigits-totalDigits", St.Errors(St.R("e", b, f => f.TotalDigits = 1)));            // effective fraction 2 > total 1
        Assert.Contains("totalDigits-valid-restriction", St.Errors(St.R("f", "decimal", f => f.TotalDigits = 0)));
        Assert.Empty(St.Errors(St.R("g", "decimal", f => f.FractionDigits = 0)));
    }

    [Fact]
    public void Fixed_facets_cannot_change()
    {
        var b = St.R("b", "string", f => { f.Length = 3; f.Fixed.Add("length"); f.WhiteSpace = WhiteSpaceHandling.Replace; f.Fixed.Add("whiteSpace"); });
        Assert.Empty(St.Errors(St.R("same", b, f => f.Length = 3)));
        Assert.Contains("length-valid-restriction", St.Errors(St.R("a", b, f => f.Length = 4)));
        Assert.Contains("whiteSpace-valid-restriction", St.Errors(St.R("c", b, f => f.WhiteSpace = WhiteSpaceHandling.Collapse)));
        var nb = St.R("nb", "int", f => { f.MaxInclusive = "10"; f.Fixed.Add("maxInclusive"); });
        Assert.Contains("maxInclusive-valid-restriction", St.Errors(St.R("d", nb, f => f.MaxInclusive = "9")));
        Assert.Empty(St.Errors(St.R("e", nb, f => f.MaxInclusive = "10")));
        var dd = St.R("dd", "decimal", f => { f.TotalDigits = 5; f.Fixed.Add("totalDigits"); });
        Assert.Contains("totalDigits-valid-restriction", St.Errors(St.R("g", dd, f => f.TotalDigits = 4)));
    }

    [Fact]
    public void Facets_must_apply_to_the_variety_and_primitive()
    {
        Assert.Contains("cos-applicable-facets", St.Errors(St.R("a", "int", f => f.Length = 1)));
        Assert.Contains("cos-applicable-facets", St.Errors(St.R("b", "boolean", f => f.MaxLength = 1)));
        Assert.Contains("cos-applicable-facets", St.Errors(St.R("c", "date", f => f.TotalDigits = 1)));
        var list = XsdSimpleTypes.ListOf(St.N("ints"), St.B("int"));
        Assert.Contains("cos-applicable-facets", St.Errors(St.R("d", list, f => f.MaxInclusive = "5")));
        Assert.Contains("whiteSpace-valid-restriction", St.Errors(St.R("e", list, f => f.WhiteSpace = WhiteSpaceHandling.Preserve)));
        Assert.Empty(St.Errors(St.R("e2", list, f => f.WhiteSpace = WhiteSpaceHandling.Collapse)));
        var u = XsdSimpleTypes.UnionOf(St.N("u"), St.B("int"), St.B("string"));
        Assert.Contains("cos-applicable-facets", St.Errors(St.R("f", u, f => f.MinLength = 1)));
        Assert.Contains("cos-applicable-facets", St.Errors(St.R("g", u, f => f.WhiteSpace = WhiteSpaceHandling.Collapse)));
        Assert.Empty(St.Errors(St.R("h", u, f => f.Enumeration.Add(new("1")))));
    }
}

public class DerivationConstraintTests
{
    [Fact]
    public void Base_must_be_a_usable_simple_type()
    {
        Assert.Contains("cos-st-restricts.1.1", St.Errors(St.R("a", "anySimpleType")));
        Assert.Contains("cos-st-restricts.1.1", St.Errors(St.R("b", "anyAtomicType")));
        Assert.Contains("cos-st-restricts.1.1", St.Errors(St.R("c", "anyType")));
        Assert.Contains("cos-st-restricts.1.1", St.Errors(new XsdSimpleType { Name = St.N("nobase") }));
        Assert.Empty(St.Errors(St.R("ok", "string")));
    }

    [Fact]
    public void Final_blocks_derivation()
    {
        var b = St.R("b", "string");
        b.Final = DerivationSet.Restriction;
        Assert.Contains("cos-st-restricts.final", St.Errors(St.R("a", b)));
        var l = St.R("l", "int"); l.Final = DerivationSet.List;
        Assert.Contains("cos-st-restricts.final", St.Errors(XsdSimpleTypes.ListOf(St.N("list"), l)));
        var m = St.R("m", "int"); m.Final = DerivationSet.Union;
        Assert.Contains("cos-st-restricts.final", St.Errors(XsdSimpleTypes.UnionOf(St.N("un"), m, St.B("string"))));
        var ok = St.R("ok", "int"); ok.Final = DerivationSet.Restriction | DerivationSet.List;
        Assert.Empty(St.Errors(XsdSimpleTypes.UnionOf(St.N("un2"), ok)));
    }

    [Fact]
    public void List_items_must_be_atomic_or_unions_of_atomic()
    {
        var inner = XsdSimpleTypes.ListOf(St.N("inner"), St.B("int"));
        Assert.Contains("cos-list-of-atomic", St.Errors(XsdSimpleTypes.ListOf(St.N("outer"), inner)));
        Assert.Contains("cos-list-of-atomic", St.Errors(XsdSimpleTypes.ListOf(St.N("noitem"), null!)));
        Assert.Contains("cos-list-of-atomic", St.Errors(XsdSimpleTypes.ListOf(St.N("cx"), St.B("anyType"))));
        var uList = XsdSimpleTypes.UnionOf(St.N("ul"), inner, St.B("int"));
        Assert.Contains("cos-list-of-atomic", St.Errors(XsdSimpleTypes.ListOf(St.N("listOfUnionWithList"), uList)));
        var uAtomic = XsdSimpleTypes.UnionOf(St.N("ua"), St.B("int"), St.B("string"));
        Assert.Empty(St.Errors(XsdSimpleTypes.ListOf(St.N("listOfUnion"), uAtomic)));
        Assert.Empty(St.Errors(XsdSimpleTypes.ListOf(St.N("listOfBuiltInIds"), St.B("ID"))));
        Assert.Empty(St.Errors(XsdSimpleTypes.ListOf(St.N("listOfUser"), St.R("small", "int", f => f.MaxInclusive = "9"))));
    }

    [Fact]
    public void Unions_need_simple_members()
    {
        Assert.Contains("cos-no-circular-unions", St.Errors(XsdSimpleTypes.UnionOf(St.N("empty"))));
        Assert.Contains("src-union-memberTypes-or-simpleTypes", St.Errors(XsdSimpleTypes.UnionOf(St.N("cx"), St.B("anyType"), St.B("int"))));
    }

    [Fact]
    public void Circular_definitions_are_detected()
    {
        var a = new XsdSimpleType { Name = St.N("a"), Derivation = DerivationMethod.Restriction };
        var b = new XsdSimpleType { Name = St.N("b"), Derivation = DerivationMethod.Restriction, BaseType = a };
        a.BaseType = b;
        Assert.Contains("cos-no-circular-definition", St.Errors(a));
        var u = XsdSimpleTypes.UnionOf(St.N("selfunion"), St.B("int"));
        u.Members.Add(u);
        Assert.Contains("cos-no-circular-unions", St.Errors(u));
    }

    [Fact]
    public void Facets_belong_to_restrictions_only()
    {
        var l = XsdSimpleTypes.ListOf(St.N("l"), St.B("int"));
        l.Facets.MaxLength = 3;
        Assert.Contains("cos-applicable-facets", St.Errors(l));
    }

    [Fact]
    public void Compile_installs_the_validator_for_ISchemaType_TryValidate()
    {
        var t = St.R("t", "int", f => f.MaxInclusive = "9");
        Assert.Empty(XsdSimpleTypes.Compile(t));
        Assert.NotNull(t.Validator);
        ISchemaType it = t;
        Assert.True(it.TryValidate("5", null, out var vals, out var err));
        Assert.Null(err);
        Assert.IsType<XsAnnotated>(Assert.Single(vals));
        Assert.False(it.TryValidate("10", null, out vals, out err));
        Assert.Empty(vals);
        Assert.NotNull(err);
        // the variety and primitive of the component are completed by the compile step
        Assert.Equal(XsType.Int, t.PrimitiveType);
        Assert.Equal(SimpleTypeVariety.Atomic, t.Variety);
    }

    [Fact]
    public void Every_error_code_the_package_raises_is_in_the_catalogue()
    {
        var codes = new[]
        {
            "cvc-datatype-valid.1.2.1", "cvc-datatype-valid.1.2.2", "cvc-datatype-valid.1.2.3", "cvc-length-valid", "cvc-minLength-valid", "cvc-maxLength-valid", "cvc-pattern-valid",
            "cvc-enumeration-valid", "cvc-maxInclusive-valid", "cvc-maxExclusive-valid", "cvc-minInclusive-valid", "cvc-minExclusive-valid", "cvc-totalDigits-valid", "cvc-fractionDigits-valid",
            "st-props-correct", "cos-st-restricts.1.1", "cos-list-of-atomic", "cos-applicable-facets", "pattern-valid-syntax", "whiteSpace-valid-restriction",
        };
        foreach (var c in codes) Assert.True(SchemaErrors.TryGet(c, out _), c);
        Assert.Contains("0", SchemaErrors.Format("cvc-minLength-valid", "x", 0, 1));
        // every error returned by the compile checks of this test run's types is catalogued
        var t = St.R("many", "string", f => { f.Length = -1; f.Patterns.Add(["("]); f.MaxInclusive = "1"; f.TotalDigits = 1; });
        foreach (var e in XsdSimpleTypes.Compile(t)) Assert.True(SchemaErrors.TryGet(e.Code, out _), e.Code);
    }
}

public class UnionAndListTests
{
    private static XsdSimpleType Union(string name, params ISchemaType[] members) => XsdSimpleTypes.UnionOf(St.N(name), members);

    [Fact]
    public void Union_tries_members_in_declaration_order()
    {
        var intFirst = Union("is", St.B("int"), St.B("string"));
        var r = St.V(intFirst, "5");
        Assert.Equal(XsType.Int, Assert.Single(r.Values).Type);
        Assert.Same(St.B("int"), r.MemberType);
        var s = St.V(intFirst, "abc");
        Assert.Equal(XsType.String, Assert.Single(s.Values).Type);
        Assert.Same(St.B("string"), s.MemberType);
        var stringFirst = Union("si", St.B("string"), St.B("int"));
        Assert.Equal(XsType.String, St.V(stringFirst, "5").Values[0].Type);       // first member wins even if a later one would also accept
        Assert.Equal(XsType.Decimal, St.V(Union("dd", St.B("decimal"), St.B("double")), "1.5").Values[0].Type);
        Assert.Equal(XsType.Double, St.V(Union("dd2", St.B("decimal"), St.B("double")), "1e3").Values[0].Type);
        Assert.Equal(XsType.Integer, St.V(Union("ii", St.B("integer"), St.B("decimal")), "42").Values[0].Type);
        Assert.Equal(XsType.Decimal, St.V(Union("ii2", St.B("integer"), St.B("decimal")), "42.0").Values[0].Type);
    }

    [Fact]
    public void Union_without_an_accepting_member()
    {
        var u = Union("u", St.B("int"), St.B("boolean"));
        Assert.Equal("cvc-datatype-valid.1.2.3", St.Code(u, "abc"));
        Assert.True(St.Ok(u, "true"));
        Assert.True(St.Ok(u, " 12 "));
    }

    [Fact]
    public void Union_members_apply_their_own_whitespace_and_facets()
    {
        var small = St.R("small", "int", f => f.MaxInclusive = "9");
        var u = Union("u", small, St.B("token"));
        Assert.Equal(XsType.Int, St.V(u, "5").Values[0].Type);
        var big = St.V(u, "  10  ");            // int member rejects (facet), token accepts and collapses
        Assert.Equal(XsType.Token, big.Values[0].Type);
        Assert.Equal("10", big.Values[0].StringValue);
    }

    [Fact]
    public void Union_values_carry_the_label_of_the_accepting_user_member()
    {
        var small = St.R("small", "int", f => f.MaxInclusive = "9");
        var word = St.R("word", "string", f => f.Patterns.Add(["[a-z]+"]));
        var u = Union("u", small, word);
        var a = Assert.IsType<XsAnnotated>(St.V(u, "7").Values[0]);
        Assert.Same(small, a.Annotation);
        var b = Assert.IsType<XsAnnotated>(St.V(u, "abc").Values[0]);
        Assert.Same(word, b.Annotation);
        Assert.False(St.Ok(u, "ABC"));
        Assert.False(St.Ok(u, "12"));
    }

    [Fact]
    public void Nested_unions_are_flattened_in_order()
    {
        var inner = Union("inner", St.B("boolean"), St.B("date"));
        var outer = Union("outer", inner, St.B("int"), St.B("string"));
        Assert.Equal(XsType.Boolean, St.V(outer, "1").Values[0].Type);           // boolean accepts 1 before int
        Assert.Equal(XsType.Date, St.V(outer, "2020-01-01").Values[0].Type);
        Assert.Equal(XsType.Int, St.V(outer, "7").Values[0].Type);
        Assert.Equal(XsType.String, St.V(outer, "x").Values[0].Type);
    }

    [Fact]
    public void Union_enumeration_uses_value_equality_across_members()
    {
        var u = Union("u", St.B("int"), St.B("string"));
        var e = St.R("e", u, f => { f.Enumeration.Add(new("1")); f.Enumeration.Add(new("abc")); });
        Assert.Empty(St.Errors(e));
        Assert.True(St.Ok(e, "1"));
        Assert.True(St.Ok(e, "01"));                // int 1
        Assert.True(St.Ok(e, "abc"));
        Assert.Equal("cvc-enumeration-valid", St.Code(e, "2"));
        Assert.Equal("cvc-enumeration-valid", St.Code(e, "ABC"));
        var s = Union("s", St.B("string"), St.B("int"));
        var e2 = St.R("e2", s, f => f.Enumeration.Add(new("1")));
        Assert.True(St.Ok(e2, "1"));
        Assert.Equal("cvc-enumeration-valid", St.Code(e2, "01"));       // string "01" is not the string "1"
    }

    [Fact]
    public void Union_restriction_inherits_the_members()
    {
        var u = Union("u", St.B("int"), St.B("string"));
        var r = St.R("r", u, f => f.Patterns.Add(["[0-9]+"]));
        Assert.Empty(St.Errors(r));
        Assert.Equal(XsType.Int, St.V(r, "12").Values[0].Type);
        Assert.Equal("cvc-pattern-valid", St.Code(r, "ab"));
        Assert.Equal(2, r.Members.Count);
    }

    [Fact]
    public void List_of_atomic_collapses_whitespace_and_validates_each_item()
    {
        var list = XsdSimpleTypes.ListOf(St.N("ints"), St.B("int"));
        var r = St.V(list, " 1\t2\n 3  ");
        Assert.True(r.IsValid);
        Assert.Equal(["1", "2", "3"], r.Values.Select(v => v.StringValue));
        Assert.All(r.Values, v => Assert.Equal(XsType.Int, v.Type));
        Assert.Equal("1 2 3", r.CanonicalLexical);
        Assert.Equal("1 2 3", r.NormalizedLexical);
        Assert.Empty(St.V(list, "").Values);
        Assert.True(St.Ok(list, ""));
        Assert.Equal("cvc-datatype-valid.1.2.2", St.Code(list, "1 x 3"));
        Assert.Equal("cvc-datatype-valid.1.2.2", St.Code(list, "1 2.5"));
    }

    [Fact]
    public void List_items_of_user_types_are_annotated_per_item()
    {
        var small = St.R("small", "int", f => f.MaxInclusive = "9");
        var list = XsdSimpleTypes.ListOf(St.N("smalls"), small);
        var r = St.V(list, "1 2 3");
        Assert.Equal(3, r.Values.Count);
        Assert.All(r.Values, v => Assert.Same(small, Assert.IsType<XsAnnotated>(v).Annotation));
        Assert.Equal("cvc-datatype-valid.1.2.2", St.Code(list, "1 10"));
    }

    [Fact]
    public void List_of_union()
    {
        var u = Union("u", St.B("int"), St.B("boolean"), St.B("string"));
        var list = XsdSimpleTypes.ListOf(St.N("mixed"), u);
        var r = St.V(list, "1 true foo 2");
        Assert.Equal([XsType.Int, XsType.Boolean, XsType.String, XsType.Int], r.Values.Select(v => v.Type));
        Assert.True(St.Ok(list, "  "));
        var lim = St.R("lim", list, f => { f.MinLength = 2; f.MaxLength = 3; });
        Assert.Empty(St.Errors(lim));
        Assert.Equal("cvc-minLength-valid", St.Code(lim, "1"));
        Assert.True(St.Ok(lim, "1 a"));
        Assert.Equal("cvc-maxLength-valid", St.Code(lim, "1 2 3 4"));
        // a union item that accepts nothing fails the whole list
        var strict = XsdSimpleTypes.ListOf(St.N("s2"), Union("u2", St.B("int"), St.B("boolean")));
        Assert.Equal("cvc-datatype-valid.1.2.2", St.Code(strict, "1 true nope"));
    }

    [Fact]
    public void Union_of_lists_and_atomic()
    {
        var ints = XsdSimpleTypes.ListOf(St.N("ints"), St.B("int"));
        var bools = XsdSimpleTypes.ListOf(St.N("bools"), St.B("boolean"));
        var u = Union("u", ints, bools, St.B("string"));
        var a = St.V(u, "1 2 3");
        Assert.Equal(3, a.Values.Count);
        Assert.Same(ints, a.MemberType);
        var b = St.V(u, "true false");           // "true" is not an int: the second member list accepts
        Assert.Equal([XsType.Boolean, XsType.Boolean], b.Values.Select(v => v.Type));
        Assert.Same(bools, b.MemberType);
        var c = St.V(u, "1 x");                  // neither list: falls to string
        Assert.Equal(XsType.String, Assert.Single(c.Values).Type);
        Assert.Equal("1 x", c.Values[0].StringValue);
        Assert.Equal("1 2 3", a.CanonicalLexical);
    }

    [Fact]
    public void List_enumeration_of_union_items()
    {
        var u = Union("u", St.B("int"), St.B("string"));
        var list = XsdSimpleTypes.ListOf(St.N("l"), u);
        var e = St.R("e", list, f => f.Enumeration.Add(new("1 a")));
        Assert.True(St.Ok(e, "01 a"));
        Assert.False(St.Ok(e, "1 b"));
    }

    [Fact]
    public void Restricting_the_item_type_of_a_list_through_a_user_type_works_with_ID_lists()
    {
        var ids = XsdSimpleTypes.ListOf(St.N("ids"), St.B("ID"));
        Assert.True(St.Ok(ids, "a b c"));
        Assert.Equal("cvc-datatype-valid.1.2.2", St.Code(ids, "a 1b"));
        var lim = St.R("lim", ids, f => f.MinLength = 1);
        Assert.Equal("cvc-minLength-valid", St.Code(lim, " "));
    }
}

public class ValueSpaceTests
{
    private static IAtomicValue V(string type, string lexical, Func<string, string?>? ns = null) => St.V(type, lexical, ns).Values[0];

    [Fact]
    public void Equality_is_per_primitive_value_space()
    {
        Assert.True(ValueSpace.AreEqual(V("decimal", "1.0"), V("integer", "1")));
        Assert.True(ValueSpace.AreEqual(V("byte", "1"), V("long", "1")));
        Assert.False(ValueSpace.AreEqual(V("float", "1"), V("double", "1")));
        Assert.False(ValueSpace.AreEqual(V("string", "1"), V("int", "1")));
        Assert.True(ValueSpace.AreEqual(V("token", "a"), V("string", "a")));
        Assert.False(ValueSpace.AreEqual(V("string", "a"), V("anyURI", "a")));
        Assert.True(ValueSpace.AreEqual(V("double", "NaN"), V("double", "NaN")));
        Assert.True(ValueSpace.AreEqual(V("double", "0"), V("double", "-0")));
        Assert.True(ValueSpace.AreEqual(V("boolean", "1"), V("boolean", "true")));
        Assert.True(ValueSpace.AreEqual(V("duration", "P1Y"), V("duration", "P12M")));
        Assert.True(ValueSpace.AreEqual(V("date", "2020-01-01Z"), V("date", "2020-01-01+00:00")));
        Assert.False(ValueSpace.AreEqual(V("date", "2020-01-01"), V("date", "2020-01-01Z")));
        Assert.True(ValueSpace.AreEqual(V("time", "24:00:00"), V("time", "00:00:00")));
        Assert.True(ValueSpace.AreEqual(V("gYear", "2020Z"), V("gYear", "2020+00:00")));
        var ns = St.Ns(("a", "urn:x"), ("b", "urn:x"));
        Assert.True(ValueSpace.AreEqual(V("QName", "a:n", ns), V("QName", "b:n", ns)));
        Assert.False(ValueSpace.AreEqual(V("QName", "a:n", ns), V("QName", "a:m", ns)));
    }

    [Fact]
    public void Annotated_values_compare_through_the_label()
    {
        var t = St.R("t", "int", f => f.MaxInclusive = "9");
        var a = St.V(t, "5").Values[0];
        Assert.IsType<XsAnnotated>(a);
        Assert.True(ValueSpace.AreEqual(a, V("integer", "5")));
        Assert.Equal(-1, ValueSpace.TryCompare(a, V("long", "6")));
    }

    [Fact]
    public void Digits_and_code_points()
    {
        Assert.Equal((5, 2), ValueSpace.Digits(V("decimal", "123.4500")));
        Assert.Equal((3, 0), ValueSpace.Digits(V("decimal", "100")));
        Assert.Equal((1, 0), ValueSpace.Digits(V("decimal", "0.0")));
        Assert.Equal((6, 6), ValueSpace.Digits(V("decimal", "0.000123")));
        Assert.Equal((3, 0), ValueSpace.Digits(V("integer", "-123")));
        Assert.Equal(2, ValueSpace.CodePointLength("\U0001F600a"));
        Assert.Equal(1, ValueSpace.CodePointLength("\ud800"));   // lone surrogate counts as one
    }

    [Fact]
    public void Incomparable_values_return_null()
    {
        Assert.Null(ValueSpace.TryCompare(V("string", "a"), V("string", "b")));      // no order on strings
        Assert.Null(ValueSpace.TryCompare(V("int", "1"), V("float", "1")));
        Assert.Null(ValueSpace.TryCompare(V("double", "NaN"), V("double", "1")));
        Assert.Null(ValueSpace.TryCompare(V("dateTime", "2000-01-01T00:00:00"), V("dateTime", "2000-01-01T05:00:00Z")));
        Assert.Equal(-1, ValueSpace.TryCompare(V("dateTime", "2000-01-01T00:00:00"), V("dateTime", "2000-01-02T05:00:00Z")));
        Assert.Equal(1, ValueSpace.TryCompare(V("dateTime", "2000-01-03T00:00:00Z"), V("dateTime", "2000-01-01T05:00:00")));
        Assert.Equal(0, ValueSpace.TryCompare(V("dateTime", "2000-01-01T00:00:00"), V("dateTime", "2000-01-01T00:00:00")));
    }
}
