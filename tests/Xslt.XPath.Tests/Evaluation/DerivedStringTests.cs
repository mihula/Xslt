using Xslt.XPath.Xdm;

namespace Xslt.XPath.Tests.Evaluation;

public class DerivedStringTests
{
    [Theory]
    [InlineData("xs:normalizedString(concat('a', codepoints-to-string((9)), 'b', codepoints-to-string((10)), 'c  d'))", "a b c  d")]
    [InlineData("xs:token(concat('  a ', codepoints-to-string((9)), ' b   c '))", "a b c")]
    [InlineData("xs:language('en-US')", "en-US")]
    [InlineData("xs:language(' de ')", "de")]
    [InlineData("xs:NMTOKEN(' a.b-c ')", "a.b-c")]
    [InlineData("xs:NMTOKEN('1abc')", "1abc")]
    [InlineData("xs:Name('a:b')", "a:b")]
    [InlineData("xs:NCName(' abc ')", "abc")]
    [InlineData("xs:ID('x1')", "x1")]
    [InlineData("xs:IDREF('x1')", "x1")]
    [InlineData("xs:ENTITY('e')", "e")]
    [InlineData("xs:string(xs:token('  a  b '))", "a b")]
    [InlineData("xs:token(12)", "12")]
    [InlineData("xs:NCName(xs:token('abc'))", "abc")]
    [InlineData("'abc' cast as xs:NCName", "abc")]
    [InlineData("xs:untypedAtomic('  abc ') cast as xs:token", "abc")]
    public void Constructors_ApplyWhitespaceFacet(string expr, string expected) => Assert.Equal(expected, X.S(expr));

    [Theory]
    [InlineData("xs:language('')")]
    [InlineData("xs:language('toolongsubtag-x')")]
    [InlineData("xs:language('a_b')")]
    [InlineData("xs:language('123')")]
    [InlineData("xs:NMTOKEN('a b')")]
    [InlineData("xs:NMTOKEN('')")]
    [InlineData("xs:Name('1a')")]
    [InlineData("xs:Name('')")]
    [InlineData("xs:NCName('a:b')")]
    [InlineData("xs:NCName('')")]
    [InlineData("xs:NCName('1a')")]
    [InlineData("xs:ID('a b')")]
    [InlineData("xs:IDREF('a:b')")]
    [InlineData("xs:ENTITY('-a')")]
    [InlineData("xs:NCName(xs:Name('a:b'))")]
    public void InvalidLexical_RaisesFORG0001(string expr) => Assert.Equal("FORG0001", X.Code(expr));

    [Theory]
    [InlineData("xs:token('a') instance of xs:string", true)]
    [InlineData("xs:token('a') instance of xs:normalizedString", true)]
    [InlineData("xs:normalizedString('a') instance of xs:token", false)]
    [InlineData("xs:NCName('a') instance of xs:Name", true)]
    [InlineData("xs:NCName('a') instance of xs:token", true)]
    [InlineData("xs:NCName('a') instance of xs:NMTOKEN", false)]
    [InlineData("xs:ID('a') instance of xs:NCName", true)]
    [InlineData("xs:IDREF('a') instance of xs:ID", false)]
    [InlineData("xs:ENTITY('a') instance of xs:IDREF", false)]
    [InlineData("xs:language('en') instance of xs:token", true)]
    [InlineData("xs:language('en') instance of xs:Name", false)]
    [InlineData("'a' instance of xs:token", false)]
    [InlineData("xs:token('a') instance of xs:anyAtomicType", true)]
    [InlineData("xs:string(xs:token('a')) instance of xs:token", false)]
    [InlineData("'a' instance of xs:NOTATION", false)]
    [InlineData("'a b' castable as xs:NCName", false)]
    [InlineData("' ab ' castable as xs:NCName", true)]
    [InlineData("'' castable as xs:token", true)]
    [InlineData("() castable as xs:token?", true)]
    public void SubtypeRelationsAndCastable(string expr, bool expected) => Assert.Equal(expected ? "true" : "false", X.S(expr));

    [Theory]
    [InlineData("xs:token('a') eq 'a'", "true")]
    [InlineData("xs:NCName('a') = xs:token('a')", "true")]
    [InlineData("xs:token('a') lt xs:NCName('b')", "true")]
    [InlineData("fn:concat(xs:token('a'), xs:NCName('b'))", "ab")]
    [InlineData("fn:string-length(xs:token(' abc '))", "3")]
    [InlineData("fn:max((xs:NCName('a'), xs:NCName('c')))", "c")]
    [InlineData("fn:min((xs:token('b'), xs:token('a')))", "a")]
    [InlineData("fn:deep-equal(xs:NCName('a'), 'a')", "true")]
    [InlineData("fn:distinct-values((xs:token('a'), 'a'))", "a")]
    public void BehavesAsString(string expr, string expected) => Assert.Equal(expected, X.S(expr));

    [Fact]
    public void ConstructorOfEmptySequence_IsEmpty() => Assert.Equal("", X.S("xs:token(())"));

    [Fact]
    public void ResultCarriesDerivedTypeTag()
    {
        var v = (IAtomicValue)X.Eval("xs:NCName('a')")[0];
        Assert.Equal(XsType.NcName, v.Type);
        Assert.IsType<XsString>(v);
    }

    [Theory]
    [InlineData("schema-element(notBound:x)", "XPST0081")]
    [InlineData("schema-attribute(notBound:x)", "XPST0081")]
    [InlineData("schema-element(undeclared)", "XPST0008")]
    [InlineData("schema-attribute(undeclared)", "XPST0008")]
    [InlineData("document-node(schema-element(notBound:x))", "XPST0081")]
    [InlineData("document-node(schema-element(undeclared))", "XPST0008")]
    [InlineData("(.) instance of schema-element(undeclared)", "XPST0008")]
    public void SchemaKindTests_UnboundPrefixBeforeMissingDeclaration(string expr, string code) =>
        Assert.Equal(code, X.Code(expr, "<r/>"));
}
