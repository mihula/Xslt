using Xslt.XPath.Functions;
using Xslt.XPath.Xdm;
using Xslt.XPath;

namespace Xslt.Transform.Tests.Text;

/// <summary>The regex translator behaviours that the XSLT test suite (misc/regex-syntax-xslt20) relies on.</summary>
public class RegexTranslatorTests
{
    private static bool Matches(string pattern, string input, string flags = "") => RegexTranslator.Get(pattern, flags).IsMatch(input);

    private static bool Full(string pattern, string input) => RegexTranslator.Get("^(" + pattern + ")$", "").IsMatch(input);

    private static void AssertInvalid(string pattern)
    {
        var e = Assert.Throws<XPathDynamicException>(() => RegexTranslator.Get(pattern, ""));
        Assert.Equal("FORX0002", e.ErrorCode);
    }

    private static string Astral(int cp) => char.ConvertFromUtf32(cp);

    [Theory]
    [InlineData("\\p{Lu}", 0x1D400, true)]   // MATHEMATICAL BOLD CAPITAL A
    [InlineData("\\p{Lu}", 0x1D41A, false)]  // MATHEMATICAL BOLD SMALL A
    [InlineData("\\p{Ll}", 0x1D41A, true)]
    [InlineData("\\p{L}", 0x20000, true)]    // CJK extension B
    [InlineData("\\P{L}", 0x20000, false)]
    [InlineData("\\P{L}", 0x1F600, true)]    // emoji (So)
    [InlineData("\\p{So}", 0x1F600, true)]
    [InlineData("\\p{S}", 0x1F600, true)]
    [InlineData("\\p{Nd}", 0x1D7CE, true)]   // MATHEMATICAL BOLD DIGIT ZERO
    [InlineData("\\d", 0x1D7CE, true)]
    [InlineData("\\D", 0x1D7CE, false)]
    [InlineData("\\w", 0x1D400, true)]
    [InlineData("\\W", 0x1D400, false)]
    [InlineData("\\W", 0xE0001, true)]       // language tag (Cf)
    [InlineData("\\p{C}", 0xE0001, true)]
    [InlineData("\\p{Co}", 0xF0000, true)]
    [InlineData("[\\p{Lu}]", 0x1D400, true)]
    [InlineData("[^\\p{Lu}]", 0x1D400, false)]
    [InlineData("[^\\p{Lu}]", 0x1D41A, true)]
    public void AstralCharactersHaveTheirUnicodeProperties(string pattern, int codePoint, bool expected) =>
        Assert.Equal(expected, Full(pattern, Astral(codePoint)));

    [Fact]
    public void PropertyEscapeMatchesAWholeAstralCodePointNotAHalf() =>
        Assert.False(Full("\\P{Lu}", "\U0001D400"));

    [Theory]
    [InlineData("\\p{IsOldItalic}", 0x10300, true)]
    [InlineData("\\p{IsOldItalic}", 0x10330, false)]
    [InlineData("\\p{IsGothic}", 0x10330, true)]
    [InlineData("\\p{IsDeseret}", 0x10400, true)]
    [InlineData("\\p{IsByzantineMusicalSymbols}", 0x1D000, true)]
    [InlineData("\\p{IsMusicalSymbols}", 0x1D100, true)]
    [InlineData("\\p{IsMathematicalAlphanumericSymbols}", 0x1D7FF, true)]
    [InlineData("\\p{IsCJKUnifiedIdeographsExtensionB}", 0x20000, true)]
    [InlineData("\\p{IsCJKCompatibilityIdeographsSupplement}", 0x2FA1D, true)]
    [InlineData("\\p{IsTags}", 0xE0001, true)]
    [InlineData("\\p{IsPrivateUse}", 0xF0000, true)]
    [InlineData("\\p{IsPrivateUse}", 0x10FFFD, true)]
    [InlineData("\\p{IsPrivateUse}", 0x1D400, false)]
    [InlineData("\\P{IsGothic}", 0x10330, false)]
    [InlineData("\\P{IsGothic}", 0x10300, true)]
    [InlineData("\\p{IsAdlam}", 0x1E900, true)]
    [InlineData("\\p{IsAdlam}", 0x1E95F, true)]
    [InlineData("\\p{IsAdlam}", 0x1E960, false)]
    [InlineData("\\p{IsBhaiksuki}", 0x11C00, true)]
    [InlineData("\\p{IsBhaiksuki}", 0x11C70, false)]
    [InlineData("\\p{IsMarchen}", 0x11C70, true)]
    [InlineData("\\p{IsMarchen}", 0x11CBF, true)]
    [InlineData("\\p{IsTangut}", 0x17000, true)]
    [InlineData("\\p{IsTangut}", 0x187FF, true)]
    [InlineData("\\p{IsTangut}", 0x18800, false)]
    [InlineData("\\P{IsTangut}", 0x17000, false)]
    [InlineData("[\\p{IsAdlam}\\p{IsMarchen}]", 0x11C80, true)]
    public void AstralBlocks(string pattern, int codePoint, bool expected) =>
        Assert.Equal(expected, Full(pattern, Astral(codePoint)));

    /// <summary>
    /// The computation of the W3C tests unicode90-100 to unicode90-107 (misc/unicode-90, <c>unicode90-002.xsl</c>): the number of code points of
    /// (70001 to 74000, 125001 to 127000, 93001 to 102000) that match the pattern. These eight tests need nothing from the heavy generated documents of the set.
    /// </summary>
    [Theory]
    [InlineData(@"\p{IsAdlam}", 96)]
    [InlineData(@"\P{IsAdlam}", 14904)]
    [InlineData(@"\p{IsBhaiksuki}", 112)]
    [InlineData(@"\P{IsBhaiksuki}", 14888)]
    [InlineData(@"\p{IsMarchen}", 80)]
    [InlineData(@"\P{IsMarchen}", 14920)]
    [InlineData(@"\p{IsTangut}", 6144)]
    [InlineData(@"\P{IsTangut}", 8856)]
    public void Unicode90BlockTests_GiveTheCountsOfTheSuite(string pattern, int expected)
    {
        var regex = RegexTranslator.Get(pattern, "");
        int count = Enumerable.Range(70001, 4000).Concat(Enumerable.Range(125001, 2000)).Concat(Enumerable.Range(93001, 9000))
            .Count(cp => regex.IsMatch(Astral(cp)));
        Assert.Equal(expected, count);
    }

    [Fact]
    public void PrivateUseBlockCoversTheBmpAreaToo() => Assert.True(Full("\\p{IsPrivateUse}", ""));

    [Fact]
    public void BmpBlockDoesNotMatchAstralCharacters() => Assert.False(Full("\\p{IsBasicLatin}", "\U0001D400"));

    [Fact]
    public void NegatedBmpBlockMatchesAstralCharacters() => Assert.True(Full("\\P{IsBasicLatin}", "\U0001D400"));

    [Fact]
    public void CaseInsensitiveFlagDoesNotApplyToCategories() =>
        Assert.False(Matches("^\\p{Lu}$", "m", "i"));

    [Theory]
    [InlineData("[^cde-[ag]]", "a", false)]
    [InlineData("[^cde-[ag]]", "g", false)]
    [InlineData("[^cde-[ag]]", "c", false)]
    [InlineData("[^cde-[ag]]", "b", true)]
    [InlineData("[a-z-[aeiou]]", "b", true)]
    [InlineData("[a-z-[aeiou]]", "e", false)]
    [InlineData("[a-z-[^aeiou]]", "e", true)]
    [InlineData("[a-z-[^aeiou]]", "b", false)]
    public void ClassSubtractionAppliesToTheNegatedGroup(string pattern, string input, bool expected) =>
        Assert.Equal(expected, Full(pattern, input));

    [Theory]
    [InlineData("[^-[bc]]")]
    [InlineData("[-[bc]]")]
    public void SubtractionWithoutPositiveGroupIsInvalid(string pattern) => AssertInvalid(pattern);

    [Theory]
    [InlineData("[a-d-b-c]")]
    [InlineData("[a-c-1-4x-z-7-9]")]
    [InlineData("[a-a-x-x]")]
    public void DashBeforeAnotherRangeIsALiteral(string pattern) => Assert.True(Full(pattern + "+", "-"));

    [Fact]
    public void DashBeforeASingleCharacterAfterARangeIsInvalid() => AssertInvalid("[0-9-.]");

    [Fact]
    public void NonCapturingGroupIsAnXPath3Feature()
    {
        AssertInvalid("(?:a)");
        bool matched = RegexTranslator.Get("^(?:a)b$", "", allowNonCapturingGroups: true).IsMatch("ab");
        Assert.True(matched);
    }

    [Fact]
    public void PlainGroupsStillNumberLeftToRight()
    {
        var m = RegexTranslator.Get("(a)(b)", "").Match("ab");
        Assert.Equal("a", m.Groups[1].Value);
        Assert.Equal("b", m.Groups[2].Value);
    }

    [Fact]
    public void DotMatchesAWholeAstralCodePoint() => Assert.True(Full(".", "\U0001D400"));

    [Fact]
    public void LargeInputWithAstralClassIsFast()
    {
        var rx = RegexTranslator.Get("\\p{L}+", "");
        string text = string.Concat(Enumerable.Repeat("abc\U0001D400Α ", 20000));
        var sw = System.Diagnostics.Stopwatch.StartNew();
        int n = rx.Matches(text).Count;
        Assert.Equal(20000, n);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(5), $"took {sw.Elapsed}");
    }
}
