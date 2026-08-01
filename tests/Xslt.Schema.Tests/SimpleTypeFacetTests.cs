using Xslt.Schema;
using Xslt.Schema.Components;
using Xslt.Schema.SimpleTypes;
using Xslt.XPath.Schema;
using Xslt.XPath.Xdm;

namespace Xslt.Schema.Tests;

public class LengthFacetTests
{
    [Fact]
    public void Length_counts_characters_not_utf16_units()
    {
        var t = St.R("two", "string", f => f.Length = 2);
        Assert.Empty(St.Errors(t));
        Assert.True(St.Ok(t, "ab"));
        Assert.True(St.Ok(t, "\U0001F600\U0001F600"));        // two astral characters, four UTF-16 units
        Assert.Equal("cvc-length-valid", St.Code(t, "a"));
        Assert.Equal("cvc-length-valid", St.Code(t, "abc"));
        Assert.Equal("cvc-length-valid", St.Code(St.R("zero", "string", f => f.Length = 0), "x"));
        Assert.True(St.Ok(St.R("zero2", "string", f => f.Length = 0), ""));
    }

    [Fact]
    public void Min_and_max_length_boundaries()
    {
        var t = St.R("r", "string", f => { f.MinLength = 2; f.MaxLength = 3; });
        Assert.Equal("cvc-minLength-valid", St.Code(t, "a"));
        Assert.True(St.Ok(t, "ab"));
        Assert.True(St.Ok(t, "abc"));
        Assert.Equal("cvc-maxLength-valid", St.Code(t, "abcd"));
    }

    [Fact]
    public void Length_is_measured_after_whitespace_normalisation()
    {
        var t = St.R("tok", "token", f => f.Length = 3);
        Assert.True(St.Ok(t, "  a   b  "));                     // "a b"
        var s = St.R("str", "string", f => f.Length = 3);
        Assert.Equal("cvc-length-valid", St.Code(s, "  a   b  "));
    }

    [Fact]
    public void Binary_length_is_in_octets()
    {
        var hex = St.R("h2", "hexBinary", f => f.Length = 2);
        Assert.True(St.Ok(hex, "0FB7"));
        Assert.Equal("cvc-length-valid", St.Code(hex, "0F"));
        var b64 = St.R("b3", "base64Binary", f => f.Length = 3);
        Assert.True(St.Ok(b64, "AQID"));
        Assert.Equal("cvc-length-valid", St.Code(b64, "AQI="));
    }

    [Fact]
    public void Length_on_anyURI_and_list_items()
    {
        Assert.Equal("cvc-maxLength-valid", St.Code(St.R("u", "anyURI", f => f.MaxLength = 3), "http://x"));
        var list = XsdSimpleTypes.ListOf(St.N("ints"), St.B("int"));
        var l2 = St.R("two", list, f => f.Length = 2);
        Assert.Empty(St.Errors(l2));
        Assert.True(St.Ok(l2, "1 2"));
        Assert.Equal("cvc-length-valid", St.Code(l2, "1"));
        Assert.Equal("cvc-length-valid", St.Code(l2, "1 2 3"));
        Assert.Equal("cvc-length-valid", St.Code(l2, ""));
    }

    [Fact]
    public void Length_facets_do_not_constrain_QName_values()
    {
        var t = St.R("q", "QName", f => f.Length = 1);
        Assert.Empty(St.Errors(t));
        Assert.True(St.V(t, "abc", null).IsValid);
    }
}

public class PatternFacetTests
{
    private static bool M(string pattern, string lexical, string baseType = "string")
    {
        var t = St.R("p", baseType, f => f.Patterns.Add([pattern]));
        Assert.Empty(St.Errors(t));
        return St.Ok(t, lexical);
    }

    [Fact]
    public void Patterns_are_implicitly_anchored()
    {
        Assert.True(M("ab", "ab"));
        Assert.False(M("ab", "abc"));
        Assert.False(M("ab", "xab"));
        Assert.True(M("a|ab", "ab"));            // alternation does not escape the anchors
        Assert.False(M("a|b", "ab"));
        Assert.True(M("", ""));
        Assert.False(M("", "x"));
    }

    [Fact]
    public void Caret_and_dollar_are_ordinary_characters()
    {
        Assert.True(M("^a$", "^a$"));
        Assert.False(M("^a$", "a"));
        Assert.True(M("a^b", "a^b"));
        Assert.True(M("[^a]", "b"));
        Assert.False(M("[^a]", "a"));
        Assert.True(M("[a$^]", "$"));
    }

    [Fact]
    public void Dot_does_not_match_line_breaks_and_the_end_is_the_end()
    {
        Assert.True(M(".", "x"));
        Assert.False(M(".", "\n"));
        Assert.False(M("a", "a\n"));             // no implicit trailing newline allowance
    }

    [Theory]
    [InlineData(@"\d{3}-\d{2}", "123-45", true), InlineData(@"\d{3}-\d{2}", "123-4", false)]
    [InlineData(@"[a-c]{2,3}", "ab", true), InlineData(@"[a-c]{2,3}", "a", false), InlineData(@"[a-c]{2,3}", "abcc", false)]
    [InlineData(@"a+b*c?", "aab", true), InlineData(@"(ab)+", "ababab", true), InlineData(@"(ab)+", "aba", false)]
    [InlineData(@"\p{Lu}\p{Ll}+", "Hello", true), InlineData(@"\p{Lu}\p{Ll}+", "hello", false)]
    [InlineData(@"\P{L}+", "123", true), InlineData(@"\P{L}+", "12a", false)]
    [InlineData(@"\p{IsBasicLatin}+", "abc", true), InlineData(@"\p{IsBasicLatin}+", "é", false)]
    [InlineData(@"[a-z-[aeiou]]+", "xyz", true), InlineData(@"[a-z-[aeiou]]+", "xay", false)]
    [InlineData(@"[a-z-[m-p]]", "q", true), InlineData(@"[a-z-[m-p]]", "n", false)]
    [InlineData(@"\i\c*", "abc:d-1", true), InlineData(@"\i\c*", "1abc", false)]
    [InlineData(@"\I\C", "1-", false), InlineData(@"\I\C", "1 ", true)]
    [InlineData(@"\s\S", " x", true), InlineData(@"\w+", "ab1", true), InlineData(@"\w+", "ab_1", false)]
    [InlineData(@"a\.b", "a.b", true), InlineData(@"a\.b", "axb", false), InlineData(@"\(x\)", "(x)", true), InlineData(@"\\", "\\", true)]
    [InlineData(@"[\-a]", "-", true), InlineData(@"[a\]]", "]", true), InlineData(@"\n", "\n", true)]
    [InlineData(@"x{0}", "", true), InlineData(@"x{2}", "xx", true), InlineData(@"x{2,}", "xxxx", true), InlineData(@"x{2,}", "x", false)]
    public void Pattern_edge_cases(string pattern, string lexical, bool match)
    {
        // "\n" matches a newline only when the whitespace is preserved; the string base preserves it.
        Assert.Equal(match, M(pattern, lexical));
    }

    [Theory]
    [InlineData(@"(a)\1")]          // back-reference
    [InlineData(@"(?:a)")]          // non-capturing group
    [InlineData(@"a*?")]            // reluctant quantifier
    [InlineData(@"a+?")]
    [InlineData(@"a??")]
    [InlineData(@"a{2}?")]
    [InlineData(@"(a")]
    [InlineData(@"a)")]
    [InlineData(@"[a")]
    [InlineData(@"[z-a]")]
    [InlineData(@"\q")]
    [InlineData(@"\p{NoSuchCategory}")]
    [InlineData(@"a\")]
    public void Invalid_patterns_are_reported_as_schema_errors(string pattern)
    {
        var t = St.R("bad", "string", f => f.Patterns.Add([pattern]));
        Assert.Contains("pattern-valid-syntax", St.Errors(t));
        Assert.Equal("st-props-correct", St.V(t, "a").ErrorCode);       // an erroneous type validates nothing
    }

    [Fact]
    public void Patterns_of_one_step_are_ored_and_steps_are_anded()
    {
        var one = St.R("one", "string", f => f.Patterns.Add(["a+", "b+"]));
        Assert.True(St.Ok(one, "aaa"));
        Assert.True(St.Ok(one, "bb"));
        Assert.Equal("cvc-pattern-valid", St.Code(one, "ab"));

        var step1 = St.R("s1", "string", f => f.Patterns.Add([@"[a-z]+"]));
        var step2 = St.R("s2", step1, f => f.Patterns.Add([@".{3}"]));
        Assert.Empty(St.Errors(step2));
        Assert.True(St.Ok(step2, "abc"));
        Assert.Equal("cvc-pattern-valid", St.Code(step2, "ab"));          // fails the second step
        Assert.Equal("cvc-pattern-valid", St.Code(step2, "ABC"));         // fails the first step (inherited)
    }

    [Fact]
    public void Pattern_sees_the_normalised_lexical_form()
    {
        var t = St.R("t", "token", f => f.Patterns.Add(["a b"]));
        Assert.True(St.Ok(t, "  a \t b  "));
        var i = St.R("i", "int", f => f.Patterns.Add(["[0-9]+"]));
        Assert.True(St.Ok(i, " 12 "));
        Assert.Equal("cvc-pattern-valid", St.Code(i, "+12"));             // lexical, not value, space
    }

    [Fact]
    public void Pattern_on_a_list_applies_to_the_whole_lexical_form()
    {
        var list = XsdSimpleTypes.ListOf(St.N("ints"), St.B("int"));
        var t = St.R("pl", list, f => f.Patterns.Add([@"\d \d"]));
        Assert.True(St.Ok(t, "1 2"));
        Assert.Equal("cvc-pattern-valid", St.Code(t, "1 2 3"));
    }

    [Fact]
    public void Pattern_on_a_union_applies_to_the_original_lexical_form()
    {
        var u = XsdSimpleTypes.UnionOf(St.N("u"), St.B("int"), St.B("string"));
        var t = St.R("pu", u, f => f.Patterns.Add(["[0-9a]+"]));
        Assert.True(St.Ok(t, "12"));
        Assert.True(St.Ok(t, "aa"));
        Assert.Equal("cvc-pattern-valid", St.Code(t, "b"));
    }
}

public class EnumerationAndWhiteSpaceTests
{
    [Fact]
    public void String_enumeration()
    {
        var t = St.R("e", "string", f => { f.Enumeration.Add(new("red")); f.Enumeration.Add(new("green")); });
        Assert.Empty(St.Errors(t));
        Assert.True(St.Ok(t, "red"));
        Assert.Equal("cvc-enumeration-valid", St.Code(t, "Red"));
        Assert.Equal("cvc-enumeration-valid", St.Code(t, " red"));       // string preserves whitespace
        Assert.True(St.Ok(St.R("e2", "token", f => f.Enumeration.Add(new("red"))), "  red "));
    }

    [Fact]
    public void Enumeration_compares_in_the_value_space()
    {
        var t = St.R("n", "decimal", f => { f.Enumeration.Add(new("1.0")); f.Enumeration.Add(new("2")); });
        Assert.True(St.Ok(t, "1"));
        Assert.True(St.Ok(t, "01.000"));
        Assert.True(St.Ok(t, "+2.0"));
        Assert.Equal("cvc-enumeration-valid", St.Code(t, "3"));

        var d = St.R("d", "dateTime", f => f.Enumeration.Add(new("2020-01-01T12:00:00Z")));
        Assert.True(St.Ok(d, "2020-01-01T13:00:00+01:00"));               // same instant
        Assert.Equal("cvc-enumeration-valid", St.Code(d, "2020-01-01T12:00:00"));   // no timezone: not equal

        var dbl = St.R("f", "double", f => f.Enumeration.Add(new("NaN")));
        Assert.True(St.Ok(dbl, "NaN"));
        var zero = St.R("z", "double", f => f.Enumeration.Add(new("0")));
        Assert.True(St.Ok(zero, "-0"));

        var hex = St.R("h", "hexBinary", f => f.Enumeration.Add(new("0fb7")));
        Assert.True(St.Ok(hex, "0FB7"));
    }

    [Fact]
    public void Enumeration_values_must_be_valid_in_the_base()
    {
        var bad = St.R("bad", "int", f => f.Enumeration.Add(new("abc")));
        Assert.Contains("enumeration-valid-restriction", St.Errors(bad));
        var baseT = St.R("b", "int", f => f.MaxInclusive = "10");
        var d = St.R("d", baseT, f => f.Enumeration.Add(new("11")));
        Assert.Contains("enumeration-valid-restriction", St.Errors(d));
    }

    [Fact]
    public void Derived_enumeration_is_anded_with_the_base_enumeration()
    {
        var b = St.R("b", "string", f => { f.Enumeration.Add(new("a")); f.Enumeration.Add(new("b")); f.Enumeration.Add(new("c")); });
        var d = St.R("d", b, f => { f.Enumeration.Add(new("a")); f.Enumeration.Add(new("b")); });
        Assert.Empty(St.Errors(d));
        Assert.True(St.Ok(d, "a"));
        Assert.Equal("cvc-enumeration-valid", St.Code(d, "c"));
        var e = St.R("e", b, f => f.Enumeration.Add(new("z")));
        Assert.Contains("enumeration-valid-restriction", St.Errors(e));
    }

    [Fact]
    public void List_enumeration_members_are_lists()
    {
        var list = XsdSimpleTypes.ListOf(St.N("ints"), St.B("int"));
        var t = St.R("le", list, f => { f.Enumeration.Add(new("1 2")); f.Enumeration.Add(new("3")); });
        Assert.Empty(St.Errors(t));
        Assert.True(St.Ok(t, "1  2"));
        Assert.True(St.Ok(t, "3"));
        Assert.True(St.Ok(t, "01 +2"));
        Assert.Equal("cvc-enumeration-valid", St.Code(t, "2 1"));
        Assert.Equal("cvc-enumeration-valid", St.Code(t, "1"));
    }

    [Fact]
    public void WhiteSpace_facet_and_restriction_order()
    {
        var replace = St.R("r", "string", f => f.WhiteSpace = WhiteSpaceHandling.Replace);
        Assert.Equal("a b", St.V(replace, "a\tb").NormalizedLexical);
        var collapse = St.R("c", "string", f => f.WhiteSpace = WhiteSpaceHandling.Collapse);
        Assert.Equal("a b", St.V(collapse, " a \t b ").NormalizedLexical);
        var preserve = St.R("p", "string", f => f.WhiteSpace = WhiteSpaceHandling.Preserve);
        Assert.Equal(" a ", St.V(preserve, " a ").NormalizedLexical);
        // cannot loosen
        Assert.Contains("whiteSpace-valid-restriction", St.Errors(St.R("l", collapse, f => f.WhiteSpace = WhiteSpaceHandling.Replace)));
        Assert.Contains("whiteSpace-valid-restriction", St.Errors(St.R("l2", "token", f => f.WhiteSpace = WhiteSpaceHandling.Preserve)));
        Assert.Contains("whiteSpace-valid-restriction", St.Errors(St.R("l3", "int", f => f.WhiteSpace = WhiteSpaceHandling.Preserve)));
        Assert.Empty(St.Errors(St.R("t", replace, f => f.WhiteSpace = WhiteSpaceHandling.Collapse)));
        Assert.Equal(WhiteSpaceHandling.Collapse, XsdSimpleTypes.EffectiveWhiteSpace(St.R("t2", replace, f => f.WhiteSpace = WhiteSpaceHandling.Collapse)));
        Assert.Equal(WhiteSpaceHandling.Replace, XsdSimpleTypes.EffectiveWhiteSpace(St.R("t3", replace)));          // inherited
    }

    [Fact]
    public void Whitespace_applies_before_the_facets()
    {
        var t = St.R("t", "string", f => { f.WhiteSpace = WhiteSpaceHandling.Collapse; f.Enumeration.Add(new("a b")); });
        Assert.True(St.Ok(t, "  a   b "));
    }
}

public class BoundFacetTests
{
    [Fact]
    public void Inclusive_and_exclusive_integer_boundaries()
    {
        var t = St.R("r", "int", f => { f.MinInclusive = "-5"; f.MaxInclusive = "5"; });
        Assert.True(St.Ok(t, "-5")); Assert.True(St.Ok(t, "5")); Assert.True(St.Ok(t, "0"));
        Assert.Equal("cvc-minInclusive-valid", St.Code(t, "-6"));
        Assert.Equal("cvc-maxInclusive-valid", St.Code(t, "6"));
        var x = St.R("x", "int", f => { f.MinExclusive = "-5"; f.MaxExclusive = "5"; });
        Assert.Equal("cvc-minExclusive-valid", St.Code(x, "-5"));
        Assert.Equal("cvc-maxExclusive-valid", St.Code(x, "5"));
        Assert.True(St.Ok(x, "-4")); Assert.True(St.Ok(x, "4"));
    }

    [Fact]
    public void Decimal_bounds_are_exact()
    {
        var t = St.R("d", "decimal", f => { f.MinInclusive = "0.1"; f.MaxInclusive = "0.3"; });
        Assert.True(St.Ok(t, "0.1")); Assert.True(St.Ok(t, "0.3")); Assert.True(St.Ok(t, "0.2999999999999999999999999999999"));
        Assert.Equal("cvc-maxInclusive-valid", St.Code(t, "0.3000000000000000000000000000001"));
        Assert.Equal("cvc-minInclusive-valid", St.Code(t, "0.0999999999999999999999999999999"));
        var big = St.R("big", "integer", f => f.MaxInclusive = "123456789012345678901234567890");
        Assert.True(St.Ok(big, "123456789012345678901234567890"));
        Assert.Equal("cvc-maxInclusive-valid", St.Code(big, "123456789012345678901234567891"));
    }

    [Fact]
    public void Float_bounds_and_NaN()
    {
        var t = St.R("f", "double", f => { f.MinInclusive = "-INF"; f.MaxInclusive = "1.5"; });
        Assert.True(St.Ok(t, "-INF")); Assert.True(St.Ok(t, "1.5")); Assert.Equal("cvc-maxInclusive-valid", St.Code(t, "INF"));
        Assert.Equal("cvc-maxInclusive-valid", St.Code(t, "NaN"));      // NaN is unordered: it satisfies no bound
        Assert.True(St.Ok(St.R("n", "double"), "NaN"));
        var fl = St.R("fl", "float", f => f.MaxExclusive = "10");
        Assert.True(St.Ok(fl, "9.999")); Assert.Equal("cvc-maxExclusive-valid", St.Code(fl, "10"));
    }

    [Fact]
    public void Date_bounds()
    {
        var t = St.R("d", "date", f => { f.MinInclusive = "2000-01-01"; f.MaxExclusive = "2001-01-01"; });
        Assert.True(St.Ok(t, "2000-01-01")); Assert.True(St.Ok(t, "2000-12-31"));
        Assert.Equal("cvc-maxExclusive-valid", St.Code(t, "2001-01-01"));
        Assert.Equal("cvc-minInclusive-valid", St.Code(t, "1999-12-31"));
    }

    [Fact]
    public void DateTime_bounds_with_and_without_timezone()
    {
        var t = St.R("dt", "dateTime", f => { f.MinInclusive = "2000-01-01T00:00:00Z"; f.MaxInclusive = "2000-01-05T00:00:00Z"; });
        Assert.True(St.Ok(t, "2000-01-01T00:00:00Z"));
        Assert.True(St.Ok(t, "2000-01-01T01:00:00+01:00"));               // = midnight UTC
        Assert.Equal("cvc-minInclusive-valid", St.Code(t, "2000-01-01T00:59:59+01:00"));   // 23:59:59 UTC the day before
        Assert.True(St.Ok(t, "2000-01-05T00:00:00Z"));
        Assert.Equal("cvc-maxInclusive-valid", St.Code(t, "2000-01-05T01:00:00+00:59"));   // 00:01:00 UTC, one minute late
        // without timezone: ordered against a bound with timezone only when more than 14 hours away from it
        Assert.True(St.Ok(t, "2000-01-03T00:00:00"));
        Assert.Equal("cvc-minInclusive-valid", St.Code(t, "2000-01-01T00:00:00"));          // indeterminate against the lower bound
        Assert.Equal("cvc-minInclusive-valid", St.Code(t, "1999-12-31T00:00:00"));          // definitely before
        Assert.Equal("cvc-maxInclusive-valid", St.Code(t, "2000-01-04T14:00:01"));          // indeterminate against the upper bound
        Assert.Equal("cvc-maxInclusive-valid", St.Code(t, "2000-01-06T00:00:00"));          // definitely after
        var local = St.R("l", "dateTime", f => f.MaxInclusive = "2000-01-01T12:00:00");
        Assert.True(St.Ok(local, "2000-01-01T12:00:00"));
        Assert.True(St.Ok(local, "2000-01-01T00:00:00"));
        Assert.Equal("cvc-maxInclusive-valid", St.Code(local, "2000-01-01T12:00:01"));
        Assert.True(St.Ok(local, "1999-12-31T21:59:59Z"));                    // before the bound's whole 14-hour window
        Assert.Equal("cvc-maxInclusive-valid", St.Code(local, "1999-12-31T22:00:01Z"));
    }

    [Fact]
    public void Time_and_duration_bounds()
    {
        var t = St.R("t", "time", f => { f.MinInclusive = "08:00:00Z"; f.MaxInclusive = "17:00:00Z"; });
        Assert.True(St.Ok(t, "12:00:00Z")); Assert.True(St.Ok(t, "08:00:00Z")); Assert.True(St.Ok(t, "18:00:00+01:00"));
        Assert.Equal("cvc-maxInclusive-valid", St.Code(t, "17:00:01Z"));
        var d = St.R("d", "duration", f => f.MaxInclusive = "P1M");
        Assert.True(St.Ok(d, "P27D"));          // shorter than a month from every reference date
        Assert.True(St.Ok(d, "P1M"));
        Assert.Equal("cvc-maxInclusive-valid", St.Code(d, "P31D"));    // incomparable with P1M (equal from two reference dates)
        Assert.Equal("cvc-maxInclusive-valid", St.Code(d, "P32D"));
        Assert.Equal("cvc-maxInclusive-valid", St.Code(d, "P2M"));
    }

    [Fact]
    public void Duration_order_is_partial()
    {
        Func<string, XsDuration> D = s => (XsDuration)St.V("duration", s).Values[0];
        Assert.Null(ValueSpace.TryCompare(D("P1M"), D("P30D")));
        Assert.Equal(0, ValueSpace.TryCompare(D("P1Y"), D("P12M")));
        Assert.Equal(-1, ValueSpace.TryCompare(D("P1D"), D("P2D")));
        Assert.Equal(-1, ValueSpace.TryCompare(D("P27D"), D("P1M")));
        Assert.Equal(-1, ValueSpace.TryCompare(D("P1M"), D("P32D")));
        Assert.Null(ValueSpace.TryCompare(D("P1M"), D("P31D")));
        Assert.Null(ValueSpace.TryCompare(D("P1Y"), D("P365D")));
        Assert.Equal(1, ValueSpace.TryCompare(D("P1Y"), D("P364D")));
        Assert.Equal(-1, ValueSpace.TryCompare(D("P1Y"), D("P367D")));
        Assert.Equal(-1, ValueSpace.TryCompare(D("-P1D"), D("P0D")));
    }

    [Fact]
    public void String_like_types_have_no_ordering()
    {
        var t = St.R("s", "string", f => f.MaxInclusive = "b");
        Assert.Contains("cos-applicable-facets", St.Errors(t));
        Assert.Contains("cos-applicable-facets", St.Errors(St.R("b", "boolean", f => f.MinInclusive = "0")));
        Assert.Contains("cos-applicable-facets", St.Errors(St.R("h", "hexBinary", f => f.MinInclusive = "00")));
    }
}

public class DigitFacetTests
{
    [Fact]
    public void Total_digits_boundaries_and_normalisation()
    {
        var t = St.R("t", "decimal", f => f.TotalDigits = 5);
        Assert.True(St.Ok(t, "12345")); Assert.True(St.Ok(t, "123.45")); Assert.True(St.Ok(t, "0.00012"));
        Assert.Equal("cvc-totalDigits-valid", St.Code(t, "123456"));
        Assert.Equal("cvc-totalDigits-valid", St.Code(t, "1234.56"));
        Assert.True(St.Ok(t, "00012345"));              // leading zeros do not count
        Assert.True(St.Ok(t, "1.23450000"));            // trailing fraction zeros do not count
        Assert.True(St.Ok(t, "-12345"));
        Assert.True(St.Ok(t, "0"));
        Assert.Equal("cvc-totalDigits-valid", St.Code(t, "100000"));  // trailing zeros of the integer part do count
        Assert.Equal("cvc-totalDigits-valid", St.Code(t, "0.000123"));   // 0.000123: digits "123" but scale 6, total digits 6
    }

    [Fact]
    public void Fraction_digits()
    {
        var t = St.R("f", "decimal", f => f.FractionDigits = 2);
        Assert.True(St.Ok(t, "1.25")); Assert.True(St.Ok(t, "1.250")); Assert.True(St.Ok(t, "7")); Assert.True(St.Ok(t, "-.5"));
        Assert.Equal("cvc-fractionDigits-valid", St.Code(t, "1.255"));
        var z = St.R("z", "decimal", f => f.FractionDigits = 0);
        Assert.True(St.Ok(z, "10.000"));
        Assert.Equal("cvc-fractionDigits-valid", St.Code(z, "10.5"));
    }

    [Fact]
    public void Integer_types_have_no_fraction_digits_to_restrict()
    {
        Assert.Empty(St.Errors(St.R("a", "integer", f => f.TotalDigits = 3)));
        Assert.True(St.Ok(St.R("a2", "integer", f => f.TotalDigits = 3), "-999"));
        Assert.Equal("cvc-totalDigits-valid", St.Code(St.R("a3", "integer", f => f.TotalDigits = 3), "1000"));
        Assert.Empty(St.Errors(St.R("b", "integer", f => f.FractionDigits = 0)));
        Assert.Contains("fractionDigits-valid-restriction", St.Errors(St.R("c", "integer", f => f.FractionDigits = 1)));   // fixed to 0
        Assert.Contains("cos-applicable-facets", St.Errors(St.R("d", "double", f => f.TotalDigits = 3)));
        Assert.Contains("cos-applicable-facets", St.Errors(St.R("e", "string", f => f.FractionDigits = 0)));
    }

    [Fact]
    public void Digits_of_big_decimals()
    {
        var t = St.R("t", "decimal", f => f.TotalDigits = 30);
        Assert.True(St.Ok(t, "123456789012345678901234567890"));
        Assert.Equal("cvc-totalDigits-valid", St.Code(t, "1234567890123456789012345678901"));
        Assert.True(St.Ok(t, "0.123456789012345678901234567890"));
    }
}
