namespace Xslt.XPath.Tests.Evaluation;

/// <summary>
/// fn:upper-case / fn:lower-case use the .NET invariant-culture mapping (simple one-to-one Unicode mappings).
/// The one-to-many mappings of SpecialCasing.txt (U+00DF -> SS, U+FB17 -> two Armenian letters, U+0130 -> i + U+0307)
/// are not available from .NET and are deliberately not hand-rolled; see docs/xpath-support.md.
/// </summary>
public class CaseMappingTests
{
    [Theory]
    [InlineData("upper-case('abc xyz')", "ABC XYZ")]
    [InlineData("lower-case('ABC XYZ')", "abc xyz")]
    [InlineData("upper-case('äöüéñ')", "ÄÖÜÉÑ")]
    [InlineData("lower-case('ÄÖÜÉÑ')", "äöüéñ")]
    [InlineData("upper-case('ÿ')", "Ÿ")]
    [InlineData("upper-case('σ')", "Σ")]
    [InlineData("upper-case('привет')", "ПРИВЕТ")]
    [InlineData("lower-case('ПРИВЕТ')", "привет")]
    [InlineData("upper-case(())", "")]
    [InlineData("upper-case('123 -_')", "123 -_")]
    public void SimpleMappings(string expr, string expected) => Assert.Equal(expected, X.S(expr));

    [Fact]
    public void AstralCharacters_AreMapped()
    {
        // U+10428 DESERET SMALL LETTER LONG I <-> U+10400 DESERET CAPITAL LETTER LONG I
        Assert.Equal("true", X.S("upper-case(codepoints-to-string(66600)) = codepoints-to-string(66560)"));
        Assert.Equal("true", X.S("lower-case(codepoints-to-string(66560)) = codepoints-to-string(66600)"));
    }
}
