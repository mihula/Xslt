namespace Xslt.XPath.Tests.Evaluation;

public class BinaryTypeTests
{
    [Theory]
    [InlineData("xs:hexBinary('0fb7')", "0FB7")]
    [InlineData("xs:hexBinary('')", "")]
    [InlineData("xs:hexBinary(' 0FB7 ')", "0FB7")]
    [InlineData("xs:base64Binary('DQo=')", "DQo=")]
    [InlineData("xs:base64Binary('D Q o =')", "DQo=")]
    [InlineData("xs:base64Binary(xs:hexBinary('48656C6C6F'))", "SGVsbG8=")]
    [InlineData("xs:hexBinary(xs:base64Binary('SGVsbG8='))", "48656C6C6F")]
    [InlineData("string(xs:hexBinary('ab'))", "AB")]
    [InlineData("xs:hexBinary(xs:untypedAtomic('aB'))", "AB")]
    [InlineData("xs:hexBinary('ab') cast as xs:string", "AB")]
    [InlineData("xs:hexBinary('ab') cast as xs:untypedAtomic", "AB")]
    public void LexicalAndCanonicalForms(string expr, string expected) => Assert.Equal(expected, X.S(expr));

    [Theory]
    [InlineData("xs:hexBinary('0')")]
    [InlineData("xs:hexBinary('0G')")]
    [InlineData("xs:base64Binary('abc')")]
    [InlineData("xs:base64Binary('ab=c')")]
    [InlineData("xs:base64Binary('ab$d')")]
    [InlineData("xs:base64Binary('abd=')")] // non-canonical padding bits
    public void InvalidLexicalIsFORG0001(string expr) => Assert.Equal("FORG0001", X.Code(expr));

    [Theory]
    [InlineData("xs:hexBinary('0A') eq xs:hexBinary('0a')", "true")]
    [InlineData("xs:hexBinary('0A') ne xs:hexBinary('0B')", "true")]
    [InlineData("xs:base64Binary('DQo=') eq xs:base64Binary('DQo=')", "true")]
    [InlineData("xs:hexBinary('0A') = xs:hexBinary('0A')", "true")]
    [InlineData("xs:hexBinary('0A') instance of xs:hexBinary", "true")]
    [InlineData("xs:hexBinary('0A') instance of xs:base64Binary", "false")]
    [InlineData("xs:hexBinary('0A') instance of xs:anyAtomicType", "true")]
    [InlineData("xs:hexBinary('') eq xs:hexBinary('')", "true")]
    public void Equality(string expr, string expected) => Assert.Equal(expected, X.S(expr));

    [Theory]
    [InlineData("xs:hexBinary('0A') lt xs:hexBinary('0B')")]
    [InlineData("xs:hexBinary('0A') eq xs:base64Binary('DQo=')")]
    [InlineData("xs:hexBinary('0A') + 1")]
    [InlineData("xs:hexBinary('0A') cast as xs:integer")]
    [InlineData("xs:hexBinary('0A') = '0A'")]
    [InlineData("1 cast as xs:hexBinary")]
    [InlineData("xs:base64Binary('DQo=') cast as xs:double")]
    public void UndefinedOperationsAreXPTY0004(string expr) => Assert.Equal("XPTY0004", X.Code(expr));

    [Fact]
    public void EbvIsFORG0006() => Assert.Equal("FORG0006", X.Code("boolean(xs:hexBinary('0A'))"));

    [Fact]
    public void DistinctValuesAndDeepEqual()
    {
        Assert.Equal("1", X.S("count(distinct-values((xs:hexBinary('0A'), xs:hexBinary('0a'))))"));
        Assert.Equal("true", X.S("deep-equal(xs:hexBinary('0A'), xs:hexBinary('0a'))"));
    }
}
