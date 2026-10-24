using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.XPath.Tests.Evaluation;

public class FunctionTests
{
    // ------------------------------------------------------------ string(), number(), boolean()

    [Theory]
    [InlineData("string(12)", "12")]
    [InlineData("string(())", "")]
    [InlineData("string(/root/a[1])", "x")]
    [InlineData("string(true())", "true")]
    [InlineData("string(1.5e0)", "1.5")]
    [InlineData("string(xs:double('NaN'))", "NaN")]
    [InlineData("string(1e6)", "1.0E6")]
    [InlineData("string(123456.5e0)", "123456.5")]
    [InlineData("string(0.000001e0)", "0.000001")]
    [InlineData("string(1e-7)", "1.0E-7")]
    [InlineData("number('12')", "12")]
    [InlineData("number('abc')", "NaN")]
    [InlineData("number(())", "NaN")]
    [InlineData("number(true())", "1")]
    [InlineData("number('  3.5 ')", "3.5")]
    [InlineData("number('1e2')", "100")]
    [InlineData("number('')", "NaN")]
    [InlineData("number(/root/a[1]/@id)", "1")]
    [InlineData("number(/root/a[1])", "NaN")]
    [InlineData("number(xs:QName('a'))", "NaN")]
    [InlineData("boolean('false')", "true")]
    [InlineData("boolean(0)", "false")]
    [InlineData("boolean(/root)", "true")]
    [InlineData("boolean(())", "false")]
    [InlineData("boolean(xs:double('NaN'))", "false")]
    [InlineData("boolean((/root, 1))", "true")]
    [InlineData("not(1)", "false")]
    [InlineData("not(())", "true")]
    [InlineData("true()", "true")]
    [InlineData("false()", "false")]
    public void ConversionFunctions(string xpath, string expected) => Assert.Equal(expected, X.S(xpath, X.Doc));

    [Theory]
    [InlineData("boolean((1,2))", "FORG0006")]
    [InlineData("string((1,2))", "XPTY0004")]
    [InlineData("number((1,2))", "XPTY0004")]
    [InlineData("not((1,2))", "FORG0006")]
    public void ConversionFunctionErrors(string xpath, string code) => Assert.Equal(code, X.Code(xpath));

    [Fact]
    public void ZeroArgContextFunctions()
    {
        Assert.Equal("x", X.At(X.Doc, "/root/a[1]", "string()"));
        Assert.Equal("1", X.At(X.Doc, "/root/a[1]", "string-length()"));
        Assert.Equal("a", X.At(X.Doc, "/root/a[1]", "name()"));
        Assert.Equal("a", X.At(X.Doc, "/root/a[1]", "local-name()"));
        Assert.Equal("NaN", X.At(X.Doc, "/root/a[1]", "number()"));
        Assert.Equal("1", X.At(X.Doc, "/root/a[1]/@id", "number()"));
        Assert.Equal("a b", X.At("<r><a>  a   b </a></r>", "/r/a", "normalize-space()"));
        Assert.Equal("root", X.At(X.Doc, "/root/a[1]", "root()/*/name()"));
    }

    // ------------------------------------------------------------ cardinality / sequences

    [Theory]
    [InlineData("count((1,(2,3)))", "3")]
    [InlineData("empty(())", "true")]
    [InlineData("empty((1))", "false")]
    [InlineData("exists(())", "false")]
    [InlineData("exists(/root/a)", "true")]
    [InlineData("distinct-values((1,2,1,3,2))", "1 2 3")]
    [InlineData("distinct-values(('a','b','a'))", "a b")]
    [InlineData("count(distinct-values((1, 1.0, 1e0)))", "1")]
    [InlineData("count(distinct-values((1, '1')))", "2")]
    [InlineData("count(distinct-values((xs:double('NaN'), xs:double('NaN'))))", "1")]
    [InlineData("distinct-values(/root/a/@id)", "1 2")]
    [InlineData("count(distinct-values(()))", "0")]
    [InlineData("reverse((1,2,3))", "3 2 1")]
    [InlineData("count(reverse(()))", "0")]
    [InlineData("subsequence((1,2,3,4,5), 2, 3)", "2 3 4")]
    [InlineData("subsequence((1,2,3,4,5), 4)", "4 5")]
    [InlineData("subsequence((1,2,3), 0)", "1 2 3")]
    [InlineData("subsequence((1,2,3), -1, 3)", "1")]
    [InlineData("subsequence((1,2,3), 1.5, 1)", "2")]
    [InlineData("count(subsequence((1,2,3), 2, 0))", "0")]
    [InlineData("subsequence((1,2,3,4,5), 1.5, 2.6)", "2 3 4")]
    [InlineData("count(subsequence((1,2,3), xs:double('NaN')))", "0")]
    [InlineData("subsequence((1,2,3), 2, 1 div 0e0)", "2 3")]
    [InlineData("insert-before((1,2,3), 2, 'x')", "1 x 2 3")]
    [InlineData("insert-before((1,2), 0, 9)", "9 1 2")]
    [InlineData("insert-before((1,2), 10, 9)", "1 2 9")]
    [InlineData("insert-before((), 1, (7,8))", "7 8")]
    [InlineData("insert-before((1,2), 3, (7,8))", "1 2 7 8")]
    [InlineData("remove((1,2,3), 2)", "1 3")]
    [InlineData("remove((1,2), 5)", "1 2")]
    [InlineData("remove((1,2), 0)", "1 2")]
    [InlineData("count(remove((1), 1))", "0")]
    [InlineData("index-of((10,20,30,20), 20)", "2 4")]
    [InlineData("count(index-of(('a','b'), 'c'))", "0")]
    [InlineData("index-of((1,'a'), 'a')", "2")]
    [InlineData("index-of((1, 2.0, 3), 2)", "2")]
    [InlineData("count(index-of((xs:double('NaN')), xs:double('NaN')))", "0")]
    [InlineData("unordered((3,1,2))", "3 1 2")]
    [InlineData("zero-or-one(())", "")]
    [InlineData("zero-or-one(5)", "5")]
    [InlineData("one-or-more((1,2))", "1 2")]
    [InlineData("exactly-one(1)", "1")]
    [InlineData("data(/root/a[1])", "x")]
    [InlineData("count(data(/root/a))", "2")]
    [InlineData("data(/root/a) instance of xs:untypedAtomic+", "true")]
    [InlineData("data((1,'a'))", "1 a")]
    public void SequenceFunctions(string xpath, string expected) => Assert.Equal(expected, X.S(xpath, X.Doc));

    [Theory]
    [InlineData("zero-or-one((1,2))", "FORG0003")]
    [InlineData("one-or-more(())", "FORG0004")]
    [InlineData("exactly-one(())", "FORG0005")]
    [InlineData("exactly-one((1,2))", "FORG0005")]
    [InlineData("index-of((1,2), (1,2))", "XPTY0004")]
    [InlineData("insert-before((1), 'a', 2)", "XPTY0004")]
    [InlineData("subsequence((1,2), 'a')", "XPTY0004")]
    public void SequenceFunctionErrors(string xpath, string code) => Assert.Equal(code, X.Code(xpath));

    [Theory]
    [InlineData("deep-equal((1,2,3),(1,2,3))", "true")]
    [InlineData("deep-equal((1,2),(1,3))", "false")]
    [InlineData("deep-equal((1,2),(1,2,3))", "false")]
    [InlineData("deep-equal(1, 1.0)", "true")]
    [InlineData("deep-equal('a', 1)", "false")]
    [InlineData("deep-equal((), ())", "true")]
    [InlineData("deep-equal(xs:double('NaN'), xs:double('NaN'))", "true")]
    [InlineData("deep-equal(/root/a[1], /root/a[1])", "true")]
    [InlineData("deep-equal(/root/a[1], /root/a[2])", "false")]
    [InlineData("deep-equal(/root/a[1], 'x')", "false")]
    [InlineData("deep-equal(/root/a[1]/@id, /root/a[1]/@id)", "true")]
    [InlineData("deep-equal(/root/a, /root/a)", "true")]
    [InlineData("deep-equal(/root/a[1], /root/b)", "false")]
    public void DeepEqual(string xpath, string expected) => Assert.Equal(expected, X.S(xpath, X.Doc));

    [Fact]
    public void DeepEqualAcrossDocumentsIgnoresAttributeOrderCommentsAndPIs()
    {
        var a = XdmTreeBuilder.Parse("<r><a x='1' y='2'>t<!--c--><?p d?></a><b/></r>").Root;
        var b = XdmTreeBuilder.Parse("<r><a y='2' x='1'>t</a><b/></r>").Root;
        var c = XdmTreeBuilder.Parse("<r><a y='2' x='9'>t</a><b/></r>").Root;
        var d = XdmTreeBuilder.Parse("<r><a y='2' x='1'>t2</a><b/></r>").Root;
        var vars = new Dictionary<QName, ISequence>
        {
            [new QName("", "a")] = a, [new QName("", "b")] = b, [new QName("", "c")] = c, [new QName("", "d")] = d,
        };
        Assert.Equal("true", X.S("deep-equal($a, $b)", vars: vars));
        Assert.Equal("false", X.S("deep-equal($a, $c)", vars: vars));
        Assert.Equal("false", X.S("deep-equal($a, $d)", vars: vars));
        Assert.Equal("false", X.S("deep-equal($a/r/a, $a/r/b)", vars: vars));
    }

    // ------------------------------------------------------------ aggregates

    [Theory]
    [InlineData("sum((1,2,3))", "6")]
    [InlineData("sum(())", "0")]
    [InlineData("sum((), 'none')", "none")]
    [InlineData("count(sum((), ()))", "0")]
    [InlineData("sum((1.5, 2))", "3.5")]
    [InlineData("sum((1, 2e0))", "3")]
    [InlineData("sum(/root/a/@id)", "3")]
    [InlineData("sum((1,2)) instance of xs:integer", "true")]
    [InlineData("sum((1.5,2)) instance of xs:decimal", "true")]
    [InlineData("avg((1,2,3,4))", "2.5")]
    [InlineData("count(avg(()))", "0")]
    [InlineData("avg((1,2))", "1.5")]
    [InlineData("avg((2,4,6))", "4")]
    [InlineData("avg((1e0, 2e0)) instance of xs:double", "true")]
    [InlineData("min((3,1,2))", "1")]
    [InlineData("max((3,1,2))", "3")]
    [InlineData("max(('a','c','b'))", "c")]
    [InlineData("min(('b','a'))", "a")]
    [InlineData("count(min(()))", "0")]
    [InlineData("max((1, 2.5))", "2.5")]
    [InlineData("max((1, 2e0)) instance of xs:double", "true")]
    [InlineData("min((1, xs:double('NaN')))", "NaN")]
    [InlineData("max(/root/a/@id)", "2")]
    [InlineData("min((5, 3.5, 4))", "3.5")]
    [InlineData("max((true(), false()))", "true")]
    public void Aggregates(string xpath, string expected) => Assert.Equal(expected, X.S(xpath, X.Doc));

    [Theory]
    [InlineData("sum(('a'))", "FORG0006")]
    [InlineData("avg(('a','b'))", "FORG0006")]
    [InlineData("max(('a', 1))", "FORG0006")]
    [InlineData("min((1, 'a'))", "FORG0006")]
    [InlineData("sum(/root/a)", "FORG0001")]
    [InlineData("max((xs:QName('a'), xs:QName('b')))", "FORG0006")]
    public void AggregateErrors(string xpath, string code) => Assert.Equal(code, X.Code(xpath, X.Doc));

    // ------------------------------------------------------------ numeric

    [Theory]
    [InlineData("abs(-5)", "5")]
    [InlineData("abs(-1.5)", "1.5")]
    [InlineData("count(abs(()))", "0")]
    [InlineData("abs(-1.5e0)", "1.5")]
    [InlineData("abs(xs:untypedAtomic('-3'))", "3")]
    [InlineData("ceiling(1.2)", "2")]
    [InlineData("ceiling(-1.2)", "-1")]
    [InlineData("ceiling(5)", "5")]
    [InlineData("ceiling(1.2e0)", "2")]
    [InlineData("count(ceiling(()))", "0")]
    [InlineData("floor(1.8)", "1")]
    [InlineData("floor(-1.2)", "-2")]
    [InlineData("floor(1.8e0)", "1")]
    [InlineData("round(2.5)", "3")]
    [InlineData("round(2.4)", "2")]
    [InlineData("round(-2.5)", "-2")]
    [InlineData("round(-2.6)", "-3")]
    [InlineData("round(2.5e0)", "3")]
    [InlineData("round(-2.5e0)", "-2")]
    [InlineData("string(round(-0.5e0))", "-0")]
    [InlineData("round(0.49999999999999994e0)", "0")]
    [InlineData("round(5)", "5")]
    [InlineData("round(xs:double('NaN'))", "NaN")]
    [InlineData("round(xs:double('INF'))", "INF")]
    [InlineData("count(round(()))", "0")]
    [InlineData("round-half-to-even(0.5)", "0")]
    [InlineData("round-half-to-even(1.5)", "2")]
    [InlineData("round-half-to-even(2.5)", "2")]
    [InlineData("round-half-to-even(-2.5)", "-2")]
    [InlineData("round-half-to-even(35612.25, 2)", "35612.25")]
    [InlineData("round-half-to-even(3.567812e3, 2)", "3567.81")]
    [InlineData("round-half-to-even(1234.5678, -2)", "1200")]
    [InlineData("round-half-to-even(2.675, 2)", "2.68")]
    [InlineData("round-half-to-even(25, -1)", "20")]
    [InlineData("round-half-to-even(5, -1)", "0")]
    [InlineData("round-half-to-even(7)", "7")]
    public void NumericFunctions(string xpath, string expected) => Assert.Equal(expected, X.S(xpath));

    [Theory]
    [InlineData("abs('a')", "XPTY0004")]
    [InlineData("floor('1')", "XPTY0004")]
    [InlineData("abs(xs:integer('-9223372036854775808'))", "FOAR0002")]
    [InlineData("round((1,2))", "XPTY0004")]
    public void NumericFunctionErrors(string xpath, string code) => Assert.Equal(code, X.Code(xpath));

    // ------------------------------------------------------------ node functions

    [Theory]
    [InlineData("name(/root/a[1])", "a")]
    [InlineData("local-name(/root)", "root")]
    [InlineData("name(/)", "")]
    [InlineData("name(())", "")]
    [InlineData("namespace-uri(/root)", "")]
    [InlineData("name(/root/a[1]/@id)", "id")]
    [InlineData("name(/root/text())", "")]
    [InlineData("root(/root/a[1]) is /", "true")]
    [InlineData("count(root(()))", "0")]
    [InlineData("string(node-name(/root/a[1]))", "a")]
    [InlineData("node-name(/root/a[1]) instance of xs:QName", "true")]
    [InlineData("empty(node-name(/))", "true")]
    [InlineData("empty(node-name(()))", "true")]
    [InlineData("empty(base-uri(/))", "true")]
    [InlineData("namespace-uri(/root) instance of xs:anyURI", "true")]
    public void NodeFunctions(string xpath, string expected) => Assert.Equal(expected, X.S(xpath, X.Doc));

    [Theory]
    [InlineData("name(1)", "XPTY0004")]
    [InlineData("name((/root, /root))", "XPTY0004")]
    [InlineData("root(1)", "XPTY0004")]
    public void NodeFunctionErrors(string xpath, string code) => Assert.Equal(code, X.Code(xpath, X.Doc));

    [Fact]
    public void BaseUriOfDocument()
    {
        using var ms = new MemoryStream(System.Text.Encoding.UTF8.GetBytes("<r><a/></r>"));
        var doc = XdmTreeBuilder.Load(ms, "http://example.com/doc.xml").Root;
        var r = Xslt.XPath.Evaluation.XPathEvaluator.Evaluate("base-uri(/r/a)", doc);
        Assert.Equal("http://example.com/doc.xml", X.Str(r));
    }

    [Theory]
    [InlineData("id('x1')/name()", "a")]
    [InlineData("id('x2')/name()", "b")]
    [InlineData("id('x2 x1')/name()", "a b")]
    [InlineData("id(('x1','x2'))/name()", "a b")]
    [InlineData("count(id('nope'))", "0")]
    [InlineData("count(/r/a/id('x2'))", "1")]
    public void IdFunction(string xpath, string expected) =>
        Assert.Equal(expected, X.S(xpath, "<r><a id=\"x1\"/><b xml:id=\"x2\"/></r>"));

    [Theory]
    [InlineData("/r/a/lang('en')", "true")]
    [InlineData("/r/a/lang('EN-us')", "true")]
    [InlineData("/r/a/lang('e')", "false")]
    [InlineData("/r/a/lang('en-US-x')", "false")]
    [InlineData("/r/b/lang('en')", "false")]
    [InlineData("/r/b/lang('fr')", "true")]
    [InlineData("lang('en', /r)", "true")]
    public void LangFunction(string xpath, string expected) =>
        Assert.Equal(expected, X.S(xpath, "<r xml:lang=\"en-US\"><a/><b xml:lang=\"fr\"/></r>"));

    [Fact]
    public void LangWithoutAnyXmlLangIsFalse() => Assert.Equal("false", X.S("lang('en', /r)", "<r/>"));

    // ------------------------------------------------------------ strings

    [Theory]
    [InlineData("concat('a','b','c')", "abc")]
    [InlineData("concat(1,2)", "12")]
    [InlineData("concat('a', ())", "a")]
    [InlineData("concat('a', 'b', 'c', 'd', 'e')", "abcde")]
    [InlineData("concat(/root/a[1], '-', /root/a[2]/@id)", "x-2")]
    [InlineData("string-join(('a','b','c'), '-')", "a-b-c")]
    [InlineData("string-join((), ',')", "")]
    [InlineData("string-join(('a'), ',')", "a")]
    [InlineData("string-join(('a','b'), '')", "ab")]
    [InlineData("string-join(/root/a, '+')", "x+y")]
    [InlineData("substring('motor car', 6)", " car")]
    [InlineData("substring('metadata', 4, 3)", "ada")]
    [InlineData("substring('12345', 1.5, 2.6)", "234")]
    [InlineData("substring('12345', 0, 3)", "12")]
    [InlineData("substring('12345', 5, -3)", "")]
    [InlineData("substring('12345', -3, 5)", "1")]
    [InlineData("substring('12345', xs:double('NaN'), 3)", "")]
    [InlineData("substring('12345', -42, 1 div 0e0)", "12345")]
    [InlineData("substring('12345', xs:double('-INF'), 1 div 0e0)", "")]
    [InlineData("substring((), 1)", "")]
    [InlineData("substring('abc', 2)", "bc")]
    [InlineData("substring('abc', 10)", "")]
    [InlineData("substring('abc', xs:untypedAtomic('2'))", "bc")]
    [InlineData("substring(codepoints-to-string((97, 128512, 98)), 2, 1) = codepoints-to-string(128512)", "true")]
    [InlineData("substring-before('tattoo','attoo')", "t")]
    [InlineData("substring-before('tattoo','tat')", "")]
    [InlineData("substring-before('abc','z')", "")]
    [InlineData("substring-before('abc','')", "")]
    [InlineData("substring-after('tattoo','tat')", "too")]
    [InlineData("substring-after('abc','')", "abc")]
    [InlineData("substring-after('abc','z')", "")]
    [InlineData("substring-after('abcb','b')", "cb")]
    [InlineData("string-length('abc')", "3")]
    [InlineData("string-length(())", "0")]
    [InlineData("string-length('')", "0")]
    [InlineData("string-length(codepoints-to-string((97, 128512)))", "2")]
    [InlineData("normalize-space('  a   b  ')", "a b")]
    [InlineData("normalize-space(())", "")]
    [InlineData("normalize-space(concat('a', codepoints-to-string(9), codepoints-to-string(10), 'b'))", "a b")]
    [InlineData("upper-case('abc')", "ABC")]
    [InlineData("lower-case('ABC')", "abc")]
    [InlineData("upper-case(())", "")]
    // full (SpecialCasing) one-to-many mappings
    [InlineData("string-to-codepoints(upper-case(codepoints-to-string(223)))", "83 83")]
    [InlineData("string-to-codepoints(upper-case(codepoints-to-string((115, 223, 101))))", "83 83 83 69")]
    [InlineData("string-to-codepoints(upper-case(codepoints-to-string(64259)))", "70 70 73")]
    [InlineData("string-to-codepoints(upper-case(codepoints-to-string(64279)))", "1348 1341")]
    [InlineData("string-to-codepoints(upper-case(codepoints-to-string(8064)))", "7944 921")]
    [InlineData("string-to-codepoints(upper-case(codepoints-to-string((329, 120))))", "700 78 88")]
    [InlineData("string-to-codepoints(lower-case(codepoints-to-string(304)))", "105 775")]
    [InlineData("string-to-codepoints(lower-case(codepoints-to-string((65, 304, 66))))", "97 105 775 98")]
    [InlineData("string-to-codepoints(lower-case(codepoints-to-string(223)))", "223")]
    [InlineData("string-to-codepoints(upper-case(codepoints-to-string((233, 128512))))", "201 128512")]
    [InlineData("lower-case(/root/a[1])", "x")]
    [InlineData("translate('bar','abc','ABC')", "BAr")]
    [InlineData("translate('--aaa--','abc-','ABC')", "AAA")]
    [InlineData("translate('abc','a','')", "bc")]
    [InlineData("translate('aab','aa','xy')", "xxb")]
    [InlineData("contains('tattoo','attoo')", "true")]
    [InlineData("contains('abc','')", "true")]
    [InlineData("contains((),'a')", "false")]
    [InlineData("contains('abc',())", "true")]
    [InlineData("contains('abc','d')", "false")]
    [InlineData("starts-with('abc','ab')", "true")]
    [InlineData("starts-with('abc','')", "true")]
    [InlineData("starts-with('abc','bc')", "false")]
    [InlineData("ends-with('abc','bc')", "true")]
    [InlineData("ends-with('abc','x')", "false")]
    [InlineData("ends-with((),'')", "true")]
    [InlineData("compare('a','b')", "-1")]
    [InlineData("compare('b','a')", "1")]
    [InlineData("compare('a','a')", "0")]
    [InlineData("compare('abc','ab')", "1")]
    [InlineData("count(compare('a',()))", "0")]
    [InlineData("codepoints-to-string((72,105))", "Hi")]
    [InlineData("string-to-codepoints('Hi')", "72 105")]
    [InlineData("count(string-to-codepoints(''))", "0")]
    [InlineData("codepoints-to-string(())", "")]
    [InlineData("string-to-codepoints(codepoints-to-string(128512))", "128512")]
    public void StringFunctions(string xpath, string expected) => Assert.Equal(expected, X.S(xpath, X.Doc));

    [Theory]
    [InlineData("concat('a')", "XPST0017")]
    [InlineData("concat((1,2),'a')", "XPTY0004")]
    [InlineData("string-join((1,2), ',')", "XPTY0004")]
    [InlineData("string-join(('a'), ())", "XPTY0004")]
    [InlineData("substring('abc','x')", "XPTY0004")]
    [InlineData("upper-case((1,2))", "XPTY0004")]
    [InlineData("contains(1,'a')", "XPTY0004")]
    [InlineData("string-length(5)", "XPTY0004")]
    [InlineData("codepoints-to-string(0)", "FOCH0001")]
    [InlineData("codepoints-to-string(55296)", "FOCH0001")]
    [InlineData("codepoints-to-string('a')", "XPTY0004")]
    [InlineData("substring('abc')", "XPST0017")]
    [InlineData("translate('a', (), 'b')", "XPTY0004")]
    public void StringFunctionErrors(string xpath, string code) => Assert.Equal(code, X.Code(xpath));

    // ------------------------------------------------------------ regex

    [Theory]
    [InlineData("matches('abracadabra','bra')", "true")]
    [InlineData("matches('abracadabra','^a.*a$')", "true")]
    [InlineData("matches('abracadabra','^bra')", "false")]
    [InlineData("matches('Hello','hello','i')", "true")]
    [InlineData("matches('Hello','hello')", "false")]
    [InlineData("matches(concat('a', codepoints-to-string(10), 'b'), 'a.b')", "false")]
    [InlineData("matches(concat('a', codepoints-to-string(10), 'b'), 'a.b', 's')", "true")]
    [InlineData("matches('ab','a b','x')", "true")]
    [InlineData("matches('', '')", "true")]
    [InlineData("matches((), 'a')", "false")]
    [InlineData("matches('a.b', 'a\\.b')", "true")]
    [InlineData("matches('axb', 'a\\.b')", "false")]
    [InlineData("matches('ab', 'a$')", "false")]
    [InlineData("matches('x', '[a-z-[x]]')", "false")]
    [InlineData("matches('y', '[a-z-[x]]')", "true")]
    [InlineData("matches(concat('a', codepoints-to-string(10), 'b'), '^b$', 'm')", "true")]
    [InlineData("matches(concat('a', codepoints-to-string(10), 'b'), '^b$')", "false")]
    [InlineData("matches(concat('a', codepoints-to-string(10)), 'a$')", "false")]
    [InlineData("matches('abc', '\\w+')", "true")]
    [InlineData("matches('5', '^\\d$')", "true")]
    [InlineData("matches('a1', '^\\d$')", "false")]
    [InlineData("matches('a b', 'a\\sb')", "true")]
    [InlineData("matches('foo bar', '^\\i\\c*$')", "false")]
    [InlineData("matches('foo_bar', '^\\i\\c*$')", "true")]
    [InlineData("matches('aaa', '^a{2,3}$')", "true")]
    [InlineData("matches('aaaa', '^a{2,3}$')", "false")]
    [InlineData("matches('ab', '(a)(b)\\2')", "false")]
    [InlineData("matches('abb', '(a)(b)\\2')", "true")]
    [InlineData("matches('x', '\\p{L}')", "true")]
    [InlineData("matches('1', '\\p{L}')", "false")]
    [InlineData("matches('a', 'A', 'i')", "true")]
    [InlineData("replace('abracadabra','bra','*')", "a*cada*")]
    [InlineData("replace('abracadabra','a.*a','*')", "*")]
    [InlineData("replace('abracadabra','a.*?a','*')", "*c*bra")]
    [InlineData("replace('abracadabra','^(.)','[$1]')", "[a]bracadabra")]
    [InlineData("replace('darted','^(.*?)d(.*)$','$1c$2')", "carted")]
    [InlineData("replace('abc','b','\\$')", "a$c")]
    [InlineData("replace('abc','b','$0$0')", "abbc")]
    [InlineData("replace('abc','b','$2')", "ac")]
    [InlineData("replace('abc','B','x','i')", "axc")]
    [InlineData("replace('a.b','\\.','-')", "a-b")]
    [InlineData("replace('abc','(b)','[$1$1]')", "a[bb]c")]
    [InlineData("replace((),'a','b')", "")]
    [InlineData("replace('a\\b','\\\\','/')", "a/b")]
    [InlineData("count(tokenize('a b  c', '\\s+'))", "3")]
    [InlineData("tokenize('a,b,,c', ',')", "a b  c")]
    [InlineData("count(tokenize('a,b,,c', ','))", "4")]
    [InlineData("count(tokenize('', ','))", "0")]
    [InlineData("count(tokenize('abracadabra','(ab)|(a)'))", "6")]
    [InlineData("tokenize('abracadabra','(ab)|(a)')[2]", "r")]
    [InlineData("tokenize('a1b2c','\\d')", "a b c")]
    [InlineData("tokenize('aXbxc','x','i')", "a b c")]
    public void RegexFunctions(string xpath, string expected) => Assert.Equal(expected, X.S(xpath));

    [Theory]
    [InlineData("matches('a','(')", "FORX0002")]
    [InlineData("matches('a','a','z')", "FORX0001")]
    [InlineData("matches('a','(?=a)')", "FORX0002")]
    [InlineData("matches('a','[')", "FORX0002")]
    [InlineData("replace('abc','b','$')", "FORX0004")]
    [InlineData("replace('abc','b','\\x')", "FORX0004")]
    [InlineData("replace('abc','','x')", "FORX0003")]
    [InlineData("replace('abc','x*','y')", "FORX0003")]
    [InlineData("tokenize('abc','')", "FORX0003")]
    [InlineData("tokenize('abc','a?')", "FORX0003")]
    [InlineData("matches('a', 'a', 'sq')", "FORX0001")]
    [InlineData("matches(1, 'a')", "XPTY0004")]
    public void RegexErrors(string xpath, string code) => Assert.Equal(code, X.Code(xpath));

    // ------------------------------------------------------------ error / unknown functions

    [Fact]
    public void ErrorFunctionRaisesCodes()
    {
        Assert.Equal("FOER0000", X.Code("error()"));
        Assert.Equal("XYZ", X.Code("error(xs:QName('local:XYZ'), 'boom')"));
        var ex = Assert.Throws<XPathDynamicException>(() => X.Eval("error(xs:QName('local:XYZ'), 'boom')"));
        Assert.Contains("boom", ex.Message);
        // fn:error#1 declares a required xs:QName (F&O 2.0, QT3 K-ErrorFunc-4); #2 and #3 accept the empty sequence.
        Assert.Equal("XPTY0004", X.Code("error(())"));
        Assert.Equal("FOER0000", X.Code("error((), 'boom')"));
        Assert.Equal("XPTY0004", X.Code("error('notaqname')"));
    }

    [Theory]
    [InlineData("nosuch(1)")]
    [InlineData("substring('a')")]
    [InlineData("count()")]
    [InlineData("true(1)")]
    [InlineData("xs:nosuch('a')")]
    public void UnknownFunctionsOrArities(string xpath) => Assert.Equal("XPST0017", X.Code(xpath));

    [Fact]
    public void UnboundFunctionPrefixIsStaticError() => Assert.Equal("XPST0081", X.Code("foo:bar()"));
}
