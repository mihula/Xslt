using Xslt.Schema;
using Xslt.Schema.Components;
using Xslt.Schema.SimpleTypes;
using Xslt.XPath.Schema;
using Xslt.XPath.Xdm;

namespace Xslt.Schema.Tests;

internal static class St
{
    public const string Xs = BuiltInSchemaContext.XsNamespace;
    public static ISchemaType B(string local) { Assert.True(BuiltInSimpleTypes.TryGet(new QName(Xs, local), out var t), local); return t; }
    public static QName N(string local) => new("urn:test", local, "t");
    public static SimpleTypeResult V(ISchemaType t, string lexical, Func<string, string?>? ns = null) => XsdSimpleTypes.Validate(t, lexical, ns);
    public static SimpleTypeResult V(string builtIn, string lexical, Func<string, string?>? ns = null) => V(B(builtIn), lexical, ns);
    public static bool Ok(string builtIn, string lexical) => V(builtIn, lexical).IsValid;
    public static bool Ok(ISchemaType t, string lexical) => V(t, lexical).IsValid;

    public static XsdSimpleType R(string name, string baseBuiltIn, Action<FacetSet>? f = null) => XsdSimpleTypes.Restriction(N(name), B(baseBuiltIn), f);
    public static XsdSimpleType R(string name, ISchemaType baseType, Action<FacetSet>? f = null) => XsdSimpleTypes.Restriction(N(name), baseType, f);

    public static string Code(ISchemaType t, string lexical) { var r = V(t, lexical); Assert.False(r.IsValid, $"'{lexical}' unexpectedly valid"); return r.ErrorCode!; }
    public static string[] Errors(XsdSimpleType t) => [.. XsdSimpleTypes.Compile(t).Select(e => e.Code)];

    public static Func<string, string?> Ns(params (string Prefix, string Uri)[] map) => p => map.Where(m => m.Prefix == p).Select(m => m.Uri).FirstOrDefault();
}

public class BuiltInNumericTests
{
    [Theory]
    [InlineData("byte", "-128", true), InlineData("byte", "127", true), InlineData("byte", "128", false), InlineData("byte", "-129", false)]
    [InlineData("short", "32767", true), InlineData("short", "32768", false), InlineData("short", "-32768", true)]
    [InlineData("int", "2147483647", true), InlineData("int", "2147483648", false), InlineData("int", "-2147483648", true)]
    [InlineData("long", "9223372036854775807", true), InlineData("long", "9223372036854775808", false), InlineData("long", "-9223372036854775808", true)]
    [InlineData("unsignedByte", "255", true), InlineData("unsignedByte", "256", false), InlineData("unsignedByte", "-1", false)]
    [InlineData("unsignedShort", "65535", true), InlineData("unsignedShort", "65536", false)]
    [InlineData("unsignedInt", "4294967295", true), InlineData("unsignedInt", "4294967296", false)]
    [InlineData("unsignedLong", "18446744073709551615", true), InlineData("unsignedLong", "18446744073709551616", false)]
    [InlineData("nonNegativeInteger", "0", true), InlineData("nonNegativeInteger", "-1", false), InlineData("nonNegativeInteger", "-0", true)]
    [InlineData("positiveInteger", "1", true), InlineData("positiveInteger", "0", false)]
    [InlineData("nonPositiveInteger", "0", true), InlineData("nonPositiveInteger", "1", false)]
    [InlineData("negativeInteger", "-1", true), InlineData("negativeInteger", "0", false)]
    [InlineData("integer", "+5", true), InlineData("integer", "007", true), InlineData("integer", "1.0", false), InlineData("integer", "", false), InlineData("integer", "1 2", false)]
    [InlineData("integer", "123456789012345678901234567890", true)]
    public void Integer_ranges(string type, string lexical, bool valid) => Assert.Equal(valid, St.Ok(type, lexical));

    [Theory]
    [InlineData("1.5", true), InlineData("+.5", true), InlineData("5.", true), InlineData("-0.0", true), InlineData("1e3", false), InlineData("abc", false), InlineData("", false), InlineData(".", false)]
    [InlineData("  12.50  ", true), InlineData("1,5", false)]
    public void Decimal_lexical_space(string lexical, bool valid) => Assert.Equal(valid, St.Ok("decimal", lexical));

    [Theory]
    [InlineData("INF", true), InlineData("-INF", true), InlineData("NaN", true), InlineData("1E5", true), InlineData("-1.5e-3", true), InlineData("12", true), InlineData("+INF", false), InlineData("inf", false), InlineData("nan", false), InlineData("1e", false), InlineData("0x10", false)]
    public void Double_lexical_space(string lexical, bool valid)
    {
        Assert.Equal(valid, St.Ok("double", lexical));
        Assert.Equal(valid, St.Ok("float", lexical));
    }

    [Theory]
    [InlineData("true", true), InlineData("false", true), InlineData("1", true), InlineData("0", true), InlineData("TRUE", false), InlineData("yes", false), InlineData(" true ", true), InlineData("", false)]
    public void Boolean_lexical_space(string lexical, bool valid) => Assert.Equal(valid, St.Ok("boolean", lexical));

    [Fact]
    public void Typed_values_are_plain_for_built_in_types_and_never_annotated()
    {
        var r = St.V("int", " 42 ");
        Assert.True(r.IsValid);
        var v = Assert.Single(r.Values);
        Assert.IsNotType<XsAnnotated>(v);
        Assert.Equal(XsType.Int, v.Type);
        Assert.Equal("42", r.NormalizedLexical);
    }

    [Fact]
    public void Canonical_lexical_forms()
    {
        Assert.Equal("5.0", St.V("decimal", "+05").CanonicalLexical);
        Assert.Equal("0.5", St.V("decimal", ".5000").CanonicalLexical);
        Assert.Equal("5", St.V("integer", "+05").CanonicalLexical);
        Assert.Equal("1.0E0", St.V("double", "1").CanonicalLexical);
        Assert.Equal("1.25E2", St.V("double", "125").CanonicalLexical);
        Assert.Equal("-1.5E-3", St.V("double", "-0.0015").CanonicalLexical);
        Assert.Equal("0.0E0", St.V("double", "0").CanonicalLexical);
        Assert.Equal("INF", St.V("float", "INF").CanonicalLexical);
        Assert.Equal("NaN", St.V("double", "NaN").CanonicalLexical);
        Assert.Equal("true", St.V("boolean", "1").CanonicalLexical);
        Assert.Equal("false", St.V("boolean", "0").CanonicalLexical);
    }
}

public class BuiltInDateTimeTests
{
    [Theory]
    [InlineData("dateTime", "2020-02-29T12:30:45", true), InlineData("dateTime", "2019-02-29T12:30:45", false), InlineData("dateTime", "2020-01-01T24:00:00", true)]
    [InlineData("dateTime", "2020-01-01T12:00:00Z", true), InlineData("dateTime", "2020-01-01T12:00:00+14:00", true), InlineData("dateTime", "2020-01-01T12:00:00+14:01", false)]
    [InlineData("dateTime", "2020-01-01T12:00:00.123456", true), InlineData("dateTime", "2020-01-01", false), InlineData("dateTime", "2020-1-1T00:00:00", false)]
    [InlineData("dateTime", "0000-01-01T00:00:00", false), InlineData("dateTime", "-0001-01-01T00:00:00", true), InlineData("dateTime", "12020-01-01T00:00:00", true)]
    [InlineData("date", "2020-12-31", true), InlineData("date", "2020-12-32", false), InlineData("date", "2020-12-31-05:00", true), InlineData("date", "0000-01-01", false)]
    [InlineData("time", "23:59:59", true), InlineData("time", "24:00:00", true), InlineData("time", "24:00:01", false), InlineData("time", "23:59:59.9Z", true), InlineData("time", "7:00:00", false)]
    [InlineData("gYear", "2020", true), InlineData("gYear", "0000", false), InlineData("gYear", "20", false), InlineData("gYear", "-0044", true), InlineData("gYear", "2020Z", true)]
    [InlineData("gYearMonth", "2020-02", true), InlineData("gYearMonth", "2020-13", false), InlineData("gYearMonth", "0000-01", false)]
    [InlineData("gMonth", "--12", true), InlineData("gMonth", "--13", false), InlineData("gDay", "---31", true), InlineData("gDay", "---32", false), InlineData("gMonthDay", "--02-29", true), InlineData("gMonthDay", "--02-30", false)]
    [InlineData("duration", "P1Y2M3DT4H5M6.7S", true), InlineData("duration", "-P1D", true), InlineData("duration", "PT0S", true), InlineData("duration", "P", false), InlineData("duration", "PT", false), InlineData("duration", "P1S", false), InlineData("duration", "1Y", false)]
    [InlineData("duration", "P1Y1M1DT1H1M1S", true), InlineData("duration", "P1.5Y", false)]
    public void Lexical_spaces(string type, string lexical, bool valid) => Assert.Equal(valid, St.Ok(type, lexical));

    [Fact]
    public void Timezones_survive_in_the_typed_value_and_canonical_form()
    {
        var r = St.V("dateTime", "2020-01-01T12:00:00+05:30");
        var dt = Assert.IsType<XsDateTime>(Assert.Single(r.Values));
        Assert.Equal(330, dt.TimezoneMinutes);
        Assert.Equal("2020-01-01T12:00:00+05:30", r.CanonicalLexical);
        Assert.Null(Assert.IsType<XsDateTime>(St.V("dateTime", "2020-01-01T12:00:00").Values[0]).TimezoneMinutes);
    }
}

public class BuiltInStringTests
{
    [Fact]
    public void Whitespace_per_string_type()
    {
        Assert.Equal(" a\tb\n c ", St.V("string", " a\tb\n c ").NormalizedLexical);
        Assert.Equal(" a b  c ", St.V("normalizedString", " a\tb\n c ").NormalizedLexical);
        Assert.Equal("a b c", St.V("token", " a\tb\n  c ").NormalizedLexical);
        Assert.Equal("abc", St.V("NCName", "  abc ").NormalizedLexical);
        Assert.Equal(" a\tb ", St.V("anySimpleType", " a\tb ").NormalizedLexical);
    }

    [Theory]
    [InlineData("language", "en", true), InlineData("language", "en-GB", true), InlineData("language", "x-klingon", true), InlineData("language", "toolongsubtag-x", false), InlineData("language", "e n", false), InlineData("language", "", false)]
    [InlineData("NCName", "abc", true), InlineData("NCName", "a:b", false), InlineData("NCName", "1a", false), InlineData("NCName", "a-b.c_d", true), InlineData("NCName", "", false)]
    [InlineData("Name", "a:b", true), InlineData("Name", ":a", true), InlineData("Name", "1a", false), InlineData("Name", "a b", false)]
    [InlineData("NMTOKEN", "1abc", true), InlineData("NMTOKEN", "a:b", true), InlineData("NMTOKEN", "a b", false), InlineData("NMTOKEN", "", false)]
    [InlineData("ID", "abc", true), InlineData("ID", "1abc", false), InlineData("IDREF", "x1", true), InlineData("IDREF", "x:1", false), InlineData("ENTITY", "ent", true), InlineData("ENTITY", "1", false)]
    [InlineData("anyURI", "http://example.com/a%20b", true), InlineData("anyURI", "", true), InlineData("anyURI", "relative/path#frag", true)]
    [InlineData("hexBinary", "0FB7", true), InlineData("hexBinary", "0fb7", true), InlineData("hexBinary", "0FB", false), InlineData("hexBinary", "0G", false), InlineData("hexBinary", "", true)]
    [InlineData("base64Binary", "AQID", true), InlineData("base64Binary", "AQI=", true), InlineData("base64Binary", "AQ", false), InlineData("base64Binary", "A*ID", false), InlineData("base64Binary", "", true)]
    public void Lexical_spaces(string type, string lexical, bool valid) => Assert.Equal(valid, St.Ok(type, lexical));

    [Fact]
    public void Binary_canonical_forms()
    {
        Assert.Equal("0FB7", St.V("hexBinary", "0fb7").CanonicalLexical);
        Assert.Equal("AQID", St.V("base64Binary", " AQ ID ").CanonicalLexical);
    }

    [Fact]
    public void QName_needs_the_namespace_resolver()
    {
        var ns = St.Ns(("p", "urn:p"), ("", "urn:default"));
        var q = Assert.IsType<XsQName>(Assert.Single(St.V("QName", "p:local", ns).Values));
        Assert.Equal(new QName("urn:p", "local"), q.Value);
        Assert.Equal(new QName("urn:default", "x"), ((XsQName)St.V("QName", "x", ns).Values[0]).Value);   // unprefixed: the default namespace applies
        Assert.Equal(new QName("", "x"), ((XsQName)St.V("QName", "x").Values[0]).Value);                  // no resolver: no namespace
        Assert.False(St.Ok("QName", "p:local"));                                                         // unbound prefix
        Assert.False(St.V("QName", "q:local", ns).IsValid);
        Assert.False(St.V("QName", "p:", ns).IsValid);
        Assert.False(St.V("QName", ":local", ns).IsValid);
        Assert.False(St.V("QName", "a:b:c", ns).IsValid);
        Assert.Equal(new QName("urn:p", "l"), ((XsQName)St.V("QName", "  p:l  ", ns).Values[0]).Value);
    }

    [Fact]
    public void NOTATION_values_are_qnames_and_derived_types_need_an_enumeration()
    {
        var ns = St.Ns(("p", "urn:p"));
        var bare = St.R("notation", BuiltInSimpleTypes.Notation);
        Assert.Contains("cos-notation-enumeration", St.Errors(bare));

        var ok = St.R("img", BuiltInSimpleTypes.Notation, f =>
        {
            f.Enumeration.Add(new EnumerationValue("p:gif", new Dictionary<string, string> { ["p"] = "urn:p" }));
            f.Enumeration.Add(new EnumerationValue("p:jpeg", new Dictionary<string, string> { ["p"] = "urn:p" }));
        });
        Assert.Empty(St.Errors(ok));
        var r = St.V(ok, "p:gif", ns);
        Assert.True(r.IsValid);
        var a = Assert.IsType<XsAnnotated>(Assert.Single(r.Values));
        Assert.Same(ok, a.Annotation);
        Assert.Equal(new QName("urn:p", "gif"), ((XsQName)a.Value).Value);
        Assert.Equal("cvc-enumeration-valid", XsdSimpleTypes.Validate(ok, "p:png", ns).ErrorCode);
        Assert.Equal("cvc-datatype-valid.1.2.1", St.Code(ok, "unbound:gif"));
        // the enumerated value is compared by expanded name, not by prefix
        Assert.True(St.V(ok, "x:gif", St.Ns(("x", "urn:p"))).IsValid);
        Assert.False(St.V(ok, "p:gif", St.Ns(("p", "urn:other"))).IsValid);
    }

    [Fact]
    public void Built_in_list_types()
    {
        var r = St.V(BuiltInSimpleTypes.NmTokens, "  a  b\tc ");
        Assert.True(r.IsValid);
        Assert.Equal(3, r.Values.Count);
        Assert.All(r.Values, v => Assert.Equal(XsType.NmToken, v.Type));
        Assert.Equal("a b c", r.CanonicalLexical);
        Assert.Equal("cvc-minLength-valid", St.Code(BuiltInSimpleTypes.NmTokens, "   "));
        Assert.Equal("cvc-datatype-valid.1.2.2", St.Code(BuiltInSimpleTypes.IdRefs, "ok 1bad"));
        Assert.True(St.V(BuiltInSimpleTypes.IdRefs, "a b").IsValid);
        Assert.True(St.V(BuiltInSimpleTypes.Entities, "e1 e2").IsValid);
        Assert.Equal(SimpleTypeVariety.List, BuiltInSimpleTypes.NmTokens.Variety);
        Assert.True(BuiltInSimpleTypes.TryGet(new QName(St.Xs, "NMTOKENS"), out var t) && ReferenceEquals(t, BuiltInSimpleTypes.NmTokens));
        Assert.True(BuiltInSimpleTypes.TryGet(new QName(St.Xs, "int"), out _));
        Assert.False(BuiltInSimpleTypes.TryGet(new QName("urn:other", "int"), out _));
    }

    [Fact]
    public void Any_simple_type_accepts_everything()
    {
        Assert.True(St.Ok("anySimpleType", "whatever <>& 1 2 3"));
        Assert.True(St.Ok("anyAtomicType", ""));
        Assert.False(St.Ok("anyType", "x"));          // complex type: no lexical space
    }
}
