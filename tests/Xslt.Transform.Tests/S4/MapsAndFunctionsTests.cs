namespace Xslt.Transform.Tests.S4;

/// <summary>Work package S4: maps, arrays and function items in XSLT 3.0 mode (xsl:map, as= coercion, xsl:copy select, copy-of, snapshot, memoised functions).</summary>
public class MapsAndFunctionsTests
{
    private static readonly XsltCompilerOptions V30 = new() { ProcessorVersion = XsltProcessorVersion.Xslt30 };
    private static readonly XsltCompilerOptions V20 = new() { ProcessorVersion = XsltProcessorVersion.Xslt20 };

    private static string Sheet(string decls, string version = "3.0") =>
        $"<xsl:stylesheet version=\"{version}\" xmlns:xsl=\"{T.XslNs}\" xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" xmlns:map=\"http://www.w3.org/2005/xpath-functions/map\" " +
        $"xmlns:array=\"http://www.w3.org/2005/xpath-functions/array\" xmlns:f=\"urn:f\" exclude-result-prefixes=\"xs map array f\">{decls}</xsl:stylesheet>";

    private static string Body(string body, string extra = "") => Sheet($"{extra}<xsl:template match=\"/\">{body}</xsl:template>");

    private static string Out(string body, string extra = "", string xml = "<doc/>") => T.Out(Body(body, extra), xml, options: V30);
    private static string? Code(string body, string extra = "", string xml = "<doc/>") => T.Code(Body(body, extra), xml, options: V30);

    // ------------------------------------------------------------------ xsl:map

    [Fact]
    public void Map_BuiltFromEntries() =>
        Assert.Equal("<out>red blue 2</out>",
            Out("<xsl:variable name=\"m\" as=\"map(xs:integer, item()*)\"><xsl:map><xsl:map-entry key=\"1\" select=\"'red'\"/><xsl:map-entry key=\"2\">blue</xsl:map-entry></xsl:map></xsl:variable>" +
                "<out><xsl:value-of select=\"$m(1), $m(2), map:size($m)\"/></out>"));

    [Fact]
    public void Map_DuplicateKey_IsXTDE3365() =>
        Assert.Equal("XTDE3365", Code("<xsl:variable name=\"m\"><xsl:map><xsl:map-entry key=\"1\" select=\"1\"/><xsl:map-entry key=\"1\" select=\"2\"/></xsl:map></xsl:variable>"));

    [Fact]
    public void Map_NonMapItem_IsXTTE3375() =>
        Assert.Equal("XTTE3375", Code("<xsl:variable name=\"m\" as=\"item()\"><xsl:map><xsl:sequence select=\"17\"/></xsl:map></xsl:variable>"));

    [Fact]
    public void MapEntry_EmptyKey_IsXPTY0004() =>
        Assert.Equal("XPTY0004", Code("<xsl:variable name=\"m\" as=\"map(*)\"><xsl:map><xsl:map-entry key=\"()\" select=\"1\"/></xsl:map></xsl:variable>"));

    [Fact]
    public void MapEntry_SelectAndContent_IsXTSE3280() =>
        Assert.Equal("XTSE3280", Code("<xsl:variable name=\"m\"><xsl:map><xsl:map-entry key=\"1\" select=\"1\">x</xsl:map-entry></xsl:map></xsl:variable>"));

    [Fact]
    public void Map_InsideElement_IsXTDE0450() =>
        Assert.Equal("XTDE0450", Code("<out><xsl:map><xsl:map-entry key=\"1\" select=\"1\"/></xsl:map></out>"));

    [Fact]
    public void Map_Instructions_AreUnknownInXslt20() =>
        Assert.Equal("XTSE0010", T.Code(Sheet("<xsl:template match=\"/\"><xsl:map/></xsl:template>", "2.0"), options: V20));

    [Fact]
    public void FunctionNamespace_Map_IsReserved() =>
        Assert.Equal("XTSE0080", Code("<out/>", "<xsl:function name=\"map:show\"><xsl:sequence select=\"1\"/></xsl:function>"));

    // ------------------------------------------------------------------ arrays and function items in content

    [Fact]
    public void Array_IsFlattenedInValueOfAndElementContent() =>
        Assert.Equal("<out a=\"1 2 3\">1 2 3</out>", Out("<out a=\"{[1, 2, 3]}\"><xsl:sequence select=\"[1, (2, 3)]\"/></out>"));

    [Fact]
    public void FunctionItem_InAttributeValue_IsFOTY0013() =>
        Assert.Equal("FOTY0013", Code("<out a=\"{map{1:2}}\"/>"));

    // ------------------------------------------------------------------ as= with function types

    [Fact]
    public void FunctionType_CoercesAStylesheetFunctionReference() =>
        Assert.Equal("<out>5</out>",
            Out("<out><xsl:value-of select=\"$g(2)\"/></out>",
                "<xsl:function name=\"f:add3\" as=\"xs:integer\"><xsl:param name=\"x\" as=\"xs:integer\"/><xsl:sequence select=\"$x + 3\"/></xsl:function>" +
                "<xsl:variable name=\"g\" as=\"function(xs:integer) as xs:integer\" select=\"f:add3#1\"/>"));

    [Fact]
    public void FunctionType_WrongArity_IsXPTY0004() =>
        Assert.Equal("XPTY0004",
            Code("<xsl:value-of select=\"f:run(function($a, $b) { 1 })\"/>",
                "<xsl:function name=\"f:run\"><xsl:param name=\"g\" as=\"function(xs:string) as xs:string\"/><xsl:sequence select=\"$g('x')\"/></xsl:function>"));

    [Fact]
    public void StylesheetFunction_HasItsDeclaredSignatureAsAFunctionItem() =>
        Assert.Equal("<out>true false</out>",
            Out("<out><xsl:value-of select=\"f:one#1 instance of function(xs:long) as xs:string, f:one#1 instance of function(xs:string) as xs:string\"/></out>",
                "<xsl:function name=\"f:one\" as=\"xs:string\"><xsl:param name=\"x\" as=\"xs:long\"/><xsl:sequence select=\"string($x)\"/></xsl:function>"));

    [Fact]
    public void AtomicType_AtomizesAnArrayArgument() =>
        Assert.Equal("<out>3</out>",
            Out("<out><xsl:value-of select=\"f:sum([1, 2])\"/></out>",
                "<xsl:function name=\"f:sum\" as=\"xs:integer\"><xsl:param name=\"xs\" as=\"xs:integer*\"/><xsl:sequence select=\"sum($xs)\"/></xsl:function>"));

    // ------------------------------------------------------------------ xsl:copy select, copy-of, snapshot

    [Fact]
    public void Copy_Select_CopiesTheSelectedNode() =>
        Assert.Equal("<out><b>x</b></out>", Out("<out><xsl:copy select=\"/doc/b\"><xsl:value-of select=\".\"/></xsl:copy></out>", "", "<doc><a/><b>x</b></doc>"));

    [Fact]
    public void Copy_Select_MoreThanOneItem_IsXTTE3180() =>
        Assert.Equal("XTTE3180", Code("<out><xsl:copy select=\"/doc/*\"/></out>", "", "<doc><a/><b/></doc>"));

    [Fact]
    public void Copy_Select_IsRejectedInXslt20() =>
        Assert.Equal("XTSE0090", T.Code(Sheet("<xsl:template match=\"/\"><xsl:copy select=\".\"/></xsl:template>", "2.0"), options: V20));

    [Fact]
    public void CopyOf_ReturnsNewNodes() =>
        Assert.Equal("<out>false true</out>", Out("<out><xsl:variable name=\"n\" select=\"/doc/a\"/><xsl:value-of select=\"copy-of($n) is $n, deep-equal(copy-of($n), $n)\"/></out>", "", "<doc><a>1</a></doc>"));

    [Fact]
    public void Snapshot_KeepsTheAncestors() =>
        Assert.Equal("<out>doc a</out>", Out("<out><xsl:variable name=\"s\" select=\"snapshot(/doc/a)\"/><xsl:value-of select=\"name($s/parent::*), name($s)\"/></out>", "", "<doc><a>1</a><b/></doc>"));

    // ------------------------------------------------------------------ memoised functions

    [Fact]
    public void NewEachTimeNo_GivesTheSameNodeForTheSameArguments() =>
        Assert.Equal("<out>2</out>",
            Out("<out><xsl:value-of select=\"count((f:e(1), f:e(2), f:e(1), f:e(2)) | ())\"/></out>",
                "<xsl:function name=\"f:e\" new-each-time=\"no\"><xsl:param name=\"n\"/><e><xsl:value-of select=\"$n\"/></e></xsl:function>"));

    [Fact]
    public void NewEachTimeYes_BuildsNewNodes() =>
        Assert.Equal("<out>4</out>",
            Out("<out><xsl:value-of select=\"count((f:e(1), f:e(2), f:e(1), f:e(2)) | ())\"/></out>",
                "<xsl:function name=\"f:e\" new-each-time=\"yes\"><xsl:param name=\"n\"/><e><xsl:value-of select=\"$n\"/></e></xsl:function>"));

    // ------------------------------------------------------------------ analyze-string, regex level

    [Fact]
    public void AnalyzeString_AllowsZeroLengthMatchInXslt30() =>
        Assert.Null(Code("<out><xsl:analyze-string select=\"'ab'\" regex=\"x*\"><xsl:matching-substring/><xsl:non-matching-substring/></xsl:analyze-string></out>"));

    [Fact]
    public void AnalyzeString_ZeroLengthMatch_IsXTDE1150InXslt20() =>
        Assert.Equal("XTDE1150", T.Code(Sheet("<xsl:template match=\"/\"><xsl:analyze-string select=\"'ab'\" regex=\"x*\"><xsl:matching-substring/></xsl:analyze-string></xsl:template>", "2.0"), options: V20));

    [Fact]
    public void AnalyzeString_NonCapturingGroup_IsFine30AndAnErrorIn20() =>
        Assert.Equal(("<out>1</out>", "XTDE1140"),
            (Out("<out><xsl:analyze-string select=\"'ab'\" regex=\"(?:a)b\"><xsl:matching-substring>1</xsl:matching-substring></xsl:analyze-string></out>"),
             T.Code(Sheet("<xsl:template match=\"/\"><xsl:analyze-string select=\"'ab'\" regex=\"(?:a)b\"><xsl:matching-substring/></xsl:analyze-string></xsl:template>", "2.0"), options: V20)));

    [Fact]
    public void FnMatches_UsesTheXPath31RegexSyntaxInXslt30Only() =>
        Assert.Equal(("<out>true</out>", "FORX0002"),
            (Out("<out><xsl:value-of select=\"matches('ab', '(?:a)b')\"/></out>"),
             T.Code(Sheet("<xsl:template match=\"/\"><xsl:value-of select=\"matches('ab', '(?:a)b')\"/></xsl:template>", "2.0"), options: V20)));

    // ------------------------------------------------------------------ formatting adapter

    [Fact]
    public void FormatNumber_UsesTheSharedPictureLogicIn30AndTheOldOneIn20() =>
        Assert.Equal(("<out>.0</out>", "<out>0</out>"),
            (Out("<out><xsl:value-of select=\"format-number(0, '#.#')\"/></out>"),
             T.Out(Sheet("<xsl:template match=\"/\"><out><xsl:value-of select=\"format-number(0, '#.#')\"/></out></xsl:template>", "2.0"), options: V20)));

    [Fact]
    public void FormatNumber_NamedDecimalFormatOfTheStylesheet() =>
        Assert.Equal("<out>1.234,50</out>",
            Out("<out><xsl:value-of select=\"format-number(1234.5, '#.##0,00', 'eu')\"/></out>", "<xsl:decimal-format name=\"eu\" decimal-separator=\",\" grouping-separator=\".\"/>"));

    [Fact]
    public void FormatNumber_UnknownDecimalFormat_IsFODF1280() =>
        Assert.Equal("FODF1280", Code("<xsl:value-of select=\"format-number(1, '0', 'nope')\"/>"));

    [Fact]
    public void FormatNumber_ExponentSeparatorIsAcceptedOnlyIn30() =>
        Assert.Equal(("<out>1.5E2</out>", "XTSE0090"),
            (Out("<out><xsl:value-of select=\"format-number(150, '0.0E0', 'x')\"/></out>", "<xsl:decimal-format name=\"x\" exponent-separator=\"E\"/>"),
             T.Code(Sheet("<xsl:decimal-format exponent-separator=\"E\"/><xsl:template match=\"/\"/>", "2.0"), options: V20)));

    [Fact]
    public void FormatDateTime_FractionalSecondsAreTruncatedIn30() =>
        Assert.Equal("<out>12:00:00.9</out>", Out("<out><xsl:value-of select=\"format-time(xs:time('12:00:00.99'), '[H01]:[m01]:[s01].[f1,1-1]')\"/></out>"));
}
