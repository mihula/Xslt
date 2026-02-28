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

    // QT3 fn-lower-case-19 / fn-upper-case-19 (dependency unicode-version 7.0, not run by the QT3 runner). The catalog data was produced
    // with a pre-7.0 case table: it keeps U+037F (GREEK CAPITAL LETTER YOT, added in Unicode 7.0) and U+03F3 unchanged. With
    // Unicode >= 7.0 U+037F lower-cases to U+03F3 and U+03F3 upper-cases to U+037F; everything else in U+0370..U+03FF is identical.
    private const string Lower880 = "881,881,883,883,884,885,887,887,888,889,890,891,892,893,894,1011,896,897,898,899,900,901,940,903,941,942,943,907,972,909,973,974,912,945,946,947,948,949,950,951,952,953,954,955,956,957,958,959,960,961,930,963,964,965,966,967,968,969,970,971,940,941,942,943,944,945,946,947,948,949,950,951,952,953,954,955,956,957,958,959,960,961,962,963,964,965,966,967,968,969,970,971,972,973,974,983,976,977,978,979,980,981,982,983,985,985,987,987,989,989,991,991,993,993,995,995,997,997,999,999,1001,1001,1003,1003,1005,1005,1007,1007,1008,1009,1010,1011,952,1013,1014,1016,1016,1010,1019,1019,1020,891,892,893";
    private const string Upper880 = "880,880,882,882,884,885,886,886,888,889,890,1021,1022,1023,894,895,896,897,898,899,900,901,902,903,904,905,906,907,908,909,910,911,921,776,769,913,914,915,916,917,918,919,920,921,922,923,924,925,926,927,928,929,930,931,932,933,934,935,936,937,938,939,902,904,905,906,933,776,769,913,914,915,916,917,918,919,920,921,922,923,924,925,926,927,928,929,931,931,932,933,934,935,936,937,938,939,908,910,911,975,914,920,978,979,980,934,928,975,984,984,986,986,988,988,990,990,992,992,994,994,996,996,998,998,1000,1000,1002,1002,1004,1004,1006,1006,922,929,1017,895,1012,917,1014,1015,1015,1017,1018,1018,1020,1021,1022,1023";

    [Fact]
    public void LowerCase_GreekBlock_MatchesQt3DataExceptUnicode7Additions() =>
        Assert.Equal(Lower880, X.S("string-join(for $c in string-to-codepoints(lower-case(codepoints-to-string(880 to 1023))) return string($c), ',')"));

    [Fact]
    public void UpperCase_GreekBlock_MatchesQt3DataExceptUnicode7Additions() =>
        Assert.Equal(Upper880, X.S("string-join(for $c in string-to-codepoints(upper-case(codepoints-to-string(880 to 1023))) return string($c), ',')"));

    // QT3 K-NormalizeUnicodeFunc-6/7/8 (dependencies NFD, NFKD, NFKC, not run by the QT3 runner) and the FULLY-NORMALIZED form,
    // which F&O makes optional: it raises FOCH0003 here.
    [Theory]
    [InlineData("NFD")]
    [InlineData("NFKD")]
    [InlineData("NFKC")]
    [InlineData("NFC")]
    public void NormalizeUnicode_SupportedForms_LeaveAsciiAlone(string form) => Assert.Equal("true", X.S($"normalize-unicode('foo', '{form}') eq 'foo'"));

    [Fact]
    public void NormalizeUnicode_FullyNormalizedIsUnsupported() => Assert.Equal("FOCH0003", X.Code("normalize-unicode('blah', 'FULLY-NORMALIZED')"));
}
