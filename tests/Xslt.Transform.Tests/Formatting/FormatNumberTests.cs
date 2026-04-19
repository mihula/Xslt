namespace Xslt.Transform.Tests.Formatting;

public class FormatNumberTests
{
    private const string Xs = "xmlns:xs='http://www.w3.org/2001/XMLSchema'";

    private static readonly XsltCompilerOptions V20 = new() { ProcessorVersion = XsltProcessorVersion.Xslt20 };   // S4a: these tests pin the XSLT 2.0 formatting path
    private static string Fmt(string call, string declarations = "") =>
        T.Out(T.Sheet($"{declarations}<xsl:template match='/'><xsl:value-of select=\"{call}\"/></xsl:template>", Xs), options: V20);

    private static string? FmtCode(string call, string declarations = "") =>
        T.Code(T.Sheet($"{declarations}<xsl:template match='/'><xsl:value-of select=\"{call}\"/></xsl:template>", Xs), options: V20);

    // ---------------------------------------------------------------- pictures

    [Theory]
    [InlineData("1234.5", "#,##0.00", "1,234.50")]
    [InlineData("1234567", "#,###", "1,234,567")]
    [InlineData("12345678", "#,###,#00", "12,345,678")]
    [InlineData("12345678", "###,##,###", "123,45,678")]
    [InlineData("5", "000", "005")]
    [InlineData("0", "#", "0")]
    [InlineData("0", "0.0", "0.0")]
    [InlineData("1234", "#", "1234")]
    [InlineData("3.14159", "0.###", "3.142")]
    [InlineData("3.1", "0.0##", "3.1")]
    [InlineData("3", "0.0##", "3.0")]
    [InlineData("-5", "#", "-5")]
    [InlineData("-5", "#;(#)", "(5)")]
    [InlineData("5", "#;(#)", "5")]
    [InlineData("-5", "$#", "-$5")]
    [InlineData("-5", "[#]", "-[5]")]
    [InlineData("12", "#.00 USD", "12.00 USD")]
    [InlineData("0.125", "0.0%", "12.5%")]
    [InlineData("0.5", "0%", "50%")]
    [InlineData("0.5", "0‰", "500‰")]
    [InlineData("0.125", "0.00", "0.12")]
    [InlineData("0.135", "0.00", "0.14")]
    [InlineData("2.5", "0", "2")]
    [InlineData("3.5", "0", "4")]
    [InlineData("-2.5", "0", "-2")]
    [InlineData("0.00001", "0.00", "0.00")]
    [InlineData("-0.00001", "0.00", "-0.00")]
    [InlineData("99.995", "0.00", "100.00")]
    [InlineData("1e15", "#,##0", "1,000,000,000,000,000")]
    [InlineData("1.5e-3", "0.0000", "0.0015")]
    [InlineData("xs:float('1.5')", "0.0", "1.5")]
    [InlineData("xs:decimal('123456789012345678.123456789')", "0.000000000", "123456789012345678.123456789")]
    [InlineData("123456789012345678901234567890", "#,##0", "123,456,789,012,345,678,901,234,567,890")]
    [InlineData("xs:untypedAtomic('2.5')", "0.0", "2.5")]
    public void Pictures(string value, string picture, string expected) => Assert.Equal(expected, Fmt($"format-number({value}, '{picture}')"));

    [Fact]
    public void EmptySequenceIsNaN() => Assert.Equal("NaN", Fmt("format-number((), '0')"));

    [Theory]
    [InlineData("xs:double('NaN')", "NaN")]
    [InlineData("xs:double('INF')", "Infinity")]
    [InlineData("xs:double('-INF')", "-Infinity")]
    public void SpecialValues(string value, string expected) => Assert.Equal(expected, Fmt($"format-number({value}, '0')"));

    [Fact]
    public void InfinityKeepsPrefixAndSuffix() => Assert.Equal("(Infinity)", Fmt("format-number(xs:double('INF'), '(0)')"));

    [Fact]
    public void NaNHasNoPrefixOrSuffix() => Assert.Equal("NaN", Fmt("format-number(xs:double('NaN'), '(0)')"));

    // ---------------------------------------------------------------- decimal formats

    [Fact]
    public void NamedFormatChangesSeparators() =>
        Assert.Equal("1.234,50", Fmt("format-number(1234.5, '#.##0,00', 'eu')",
            "<xsl:decimal-format name='eu' decimal-separator=',' grouping-separator='.'/>"));

    [Fact]
    public void UnnamedFormatIsTheDefault() =>
        Assert.Equal("1 234,5", Fmt("format-number(1234.5, '# ##0,0')",
            "<xsl:decimal-format decimal-separator=',' grouping-separator=' '/>"));

    [Fact]
    public void NamedFormatDoesNotChangeUnnamedOne() =>
        Assert.Equal("1,234.5", Fmt("format-number(1234.5, '#,##0.0')", "<xsl:decimal-format name='x' decimal-separator='_'/>"));

    [Fact]
    public void ZeroDigitSelectsTheDigitSet() =>
        Assert.Equal("١٢٣", Fmt("format-number(123, '٠٠٠')", "<xsl:decimal-format zero-digit='٠'/>"));

    [Fact]
    public void MinusInfinityAndNaNSymbols() =>
        Assert.Equal("~5 inf none", Fmt("concat(format-number(-5, '0'), ' ', format-number(xs:double('INF'), '0'), ' ', format-number(xs:double('NaN'), '0'))",
            "<xsl:decimal-format minus-sign='~' infinity='inf' NaN='none'/>"));

    [Fact]
    public void PercentAndPatternSeparatorSymbolsAreConfigurable() =>
        Assert.Equal("50p", Fmt("format-number(0.5, '0p')", "<xsl:decimal-format percent='p'/>"));

    [Fact]
    public void DigitAndPatternSeparatorSymbolsAreConfigurable() =>
        Assert.Equal("(5)", Fmt("format-number(-5, 'X|(X)')", "<xsl:decimal-format digit='X' pattern-separator='|' zero-digit='0'/>"));

    [Fact]
    public void HigherImportPrecedenceWinsPerAttribute()
    {
        var files = new Dictionary<string, string>
        {
            ["file:///test/imp.xsl"] = T.Sheet("<xsl:decimal-format decimal-separator=',' grouping-separator='.'/>"),
        };
        string main = T.Sheet("<xsl:import href='imp.xsl'/><xsl:decimal-format grouping-separator=' '/><xsl:template match='/'><xsl:value-of select=\"format-number(1234.5, '# ##0,0')\"/></xsl:template>");
        Assert.Equal("1 234,5", T.Out(main, options: T.Resolver(files)));
    }

    [Fact]
    public void QualifiedFormatNameUsesTheInScopeNamespaces() =>
        Assert.Equal("1_5", T.Out(T.Sheet("<xsl:decimal-format name='p:f' decimal-separator='_' xmlns:p='urn:p'/><xsl:template match='/' xmlns:q='urn:p'><xsl:value-of select=\"format-number(1.5, '0_0', 'q:f')\"/></xsl:template>", Xs)));

    // ---------------------------------------------------------------- errors

    [Theory]
    [InlineData("0.0.0")]
    [InlineData("0;0;0")]
    [InlineData("0%%")]
    [InlineData("0%‰")]
    [InlineData("abc")]
    [InlineData("a.b")]
    [InlineData("0#")]
    [InlineData("0.#0")]
    [InlineData("0,.0")]
    [InlineData("0.,0")]
    [InlineData("0x0")]
    [InlineData("#;")]
    public void BadPictureIsXtde1310(string picture) => Assert.Equal("XTDE1310", FmtCode($"format-number(1, '{picture}')"));

    [Theory]
    [InlineData("'nosuch'")]
    [InlineData("'1bad'")]
    [InlineData("'undeclared:x'")]
    public void UnknownFormatNameIsXtde1280(string name) => Assert.Equal("XTDE1280", FmtCode($"format-number(1, '0', {name})"));

    [Fact]
    public void ConflictingDeclarationsAtTheSamePrecedenceAreXtse1290() =>
        Assert.Equal("XTSE1290", FmtCode("1", "<xsl:decimal-format decimal-separator=','/><xsl:decimal-format decimal-separator=';'/>"));

    [Fact]
    public void EqualDuplicateDeclarationsAreAllowed() =>
        Assert.Null(FmtCode("1", "<xsl:decimal-format decimal-separator='/'/><xsl:decimal-format decimal-separator='/'/>"));

    [Fact]
    public void ConflictingNamedDeclarationsAreXtse1290() =>
        Assert.Equal("XTSE1290", FmtCode("1", "<xsl:decimal-format name='a' digit='X'/><xsl:decimal-format name='a' digit='Y'/>"));

    [Fact]
    public void DifferentNamesDoNotConflict() =>
        Assert.Null(FmtCode("1", "<xsl:decimal-format name='a' digit='X'/><xsl:decimal-format name='b' digit='Y'/>"));

    [Theory]
    [InlineData("decimal-separator='.' grouping-separator='.'")]
    [InlineData("digit='0'")]
    [InlineData("percent='#'")]
    [InlineData("pattern-separator=','")]
    [InlineData("per-mille='%'")]
    public void NonDistinctSymbolsAreXtse1300(string attrs) => Assert.Equal("XTSE1300", FmtCode("1", $"<xsl:decimal-format {attrs}/>"));

    [Theory]
    [InlineData("zero-digit='x'")]
    [InlineData("zero-digit='1'")]
    public void BadZeroDigitIsXtse1295(string attrs) => Assert.Equal("XTSE1295", FmtCode("1", $"<xsl:decimal-format {attrs}/>"));

    [Theory]
    [InlineData("decimal-separator=''")]
    [InlineData("decimal-separator='ab'")]
    [InlineData("grouping-separator=''")]
    [InlineData("minus-sign='--'")]
    public void CharacterAttributesMustBeASingleCharacter(string attrs) => Assert.Equal("XTSE0020", FmtCode("1", $"<xsl:decimal-format {attrs}/>"));

    [Fact]
    public void StandardAttributesAreAllowedOnTheDeclaration() =>
        Assert.Equal("1,5", Fmt("format-number(1.5, '0,0')",
            "<xsl:decimal-format version='2.0' exclude-result-prefixes='xs' xpath-default-namespace='urn:x' default-collation='http://www.w3.org/2005/xpath-functions/collation/codepoint' decimal-separator=',' grouping-separator='.'/>"));

    [Fact]
    public void UnknownAttributeIsXtse0090() => Assert.Equal("XTSE0090", FmtCode("1", "<xsl:decimal-format exponent-separator='e'/>"));

    [Fact]
    public void NonNumericValueIsATypeError() => Assert.Equal("XPTY0004", FmtCode("format-number('x', '0')"));
}
