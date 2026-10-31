using Xslt.XPath.Security;

namespace Xslt.Transform.Tests.Security.Hostile;

/// <summary>
/// Independent review 2 (docs/security-review-2.md): regression tests of the findings SECREV2-1 to SECREV2-6, all bounded to a few seconds (the original reproductions ran for minutes).
/// Each test runs under the secure preset with some limits replaced; a case without a policy is a control that must keep working.
/// </summary>
[Collection("Timing")]
public sealed class SecurityReview2Tests
{
    private static string Code(string body, SecurityPolicy policy, string decls = "") => H.Code(H.Sheet(body, decls), policy);

    private static string Out(string body, SecurityPolicy? policy, string decls = "") => H.Out(H.Sheet(body, decls), policy);

    // ================================================================ SECREV2-1: quadratic general comparison

    private const string BigSequences = "<xsl:variable name=\"a\" select=\"(1 to 300000) ! (. * 1)\"/><xsl:variable name=\"b\" select=\"(-300000 to -1) ! (. * 1)\"/>";

    [Fact]
    public void SECREV2_1_QuadraticGeneralComparison_IsStoppedByTheWallClock()
    {
        var policy = H.Limited(l => l with { MaxSteps = null, WallClockTimeout = TimeSpan.FromSeconds(2) });
        var sw = System.Diagnostics.Stopwatch.StartNew();
        Assert.Equal("XSEC0003", Code("<xsl:value-of select=\"$a &lt; $b\"/>", policy, BigSequences));
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(20), $"ended after {sw.Elapsed}");
    }

    [Fact]
    public void SECREV2_1_QuadraticGeneralComparison_IsCountedAgainstTheStepBudget()
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        Assert.Equal("XSEC0003", Code("<xsl:value-of select=\"$a &lt; $b\"/>", SecurityPolicy.Restricted, BigSequences));   // 9e10 pairs against 1e8 steps
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(20), $"ended after {sw.Elapsed}");
    }

    [Theory]
    [InlineData("&lt;", "false")]
    [InlineData("&gt;", "true")]
    [InlineData("=", "false")]
    public void SECREV2_1_SmallGeneralComparisons_AreUnchanged(string op, string expected)
    {
        const string decls = "<xsl:variable name=\"a\" select=\"(1 to 50) ! (. * 1)\"/><xsl:variable name=\"b\" select=\"(-50 to -1) ! (. * 1)\"/>";
        string body = $"<xsl:value-of select=\"$a {op} $b\"/>";
        Assert.Equal(expected, Out(body, SecurityPolicy.Restricted, decls));
        Assert.Equal(expected, Out(body, SecurityPolicy.Legacy, decls));
    }

    // ================================================================ SECREV2-2: huge number parse

    [Fact]
    public void SECREV2_2_HugeDecimalAndIntegerStrings_AreRefusedUnderAPolicy()
    {
        const string zeros = "string-join((1 to 1100000) ! '0')";
        foreach (var policy in new[] { SecurityPolicy.Restricted, H.Limited(l => l with { MaxStringLength = null }) })
        {
            Assert.Equal("XSEC0002", Code($"<xsl:value-of select=\"string-length(string(xs:decimal('1' || {zeros})))\"/>", policy));
            Assert.Equal("XSEC0002", Code($"<xsl:value-of select=\"xs:integer('1' || {zeros}) gt 0\"/>", policy));
            Assert.Equal("XSEC0002", Code($"<xsl:value-of select=\"('1' || {zeros}) cast as xs:integer\"/>", policy));
            Assert.Equal("XSEC0002", Code($"<xsl:value-of select=\"xs:long('1' || {zeros}) gt 0\"/>", policy));
        }
    }

    [Fact]
    public void SECREV2_2_NumbersBelowTheBound_StillParse()
    {
        string digits = "string-join((1 to 20000) ! '7')";
        Assert.Equal("20000", Out($"<xsl:value-of select=\"string-length(string(xs:integer({digits})))\"/>", SecurityPolicy.Restricted));
        Assert.Equal("20002", Out($"<xsl:value-of select=\"string-length(string(xs:decimal({digits} || '.5')))\"/>", SecurityPolicy.Restricted));
        Assert.Equal("1234", Out("<xsl:value-of select=\"xs:integer('1234')\"/>", SecurityPolicy.Restricted));
    }

    // ================================================================ SECREV2-3: indentation amplification

    private const int Depth = 5000;   // about 35 000 counted characters, 50 024 997 serialized with indent="yes"

    private static string DeepTree => "parse-xml(string-join((1 to " + Depth + ") ! '&lt;a>') || string-join((1 to " + Depth + ") ! '&lt;/a>'))";

    [Fact]
    public void SECREV2_3_IndentedSerializationOfADeepTree_IsLimited()
    {
        var policy = H.Limited(l => l with { MaxOutputCharacters = 1_000_000 });
        var sw = System.Diagnostics.Stopwatch.StartNew();
        Assert.Equal("XSEC0002", H.Code(H.Sheet("<xsl:copy-of select=\"" + DeepTree + "\"/>", "<xsl:output indent=\"yes\"/>"), policy));
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(20), $"ended after {sw.Elapsed}");
    }

    [Fact]
    public void SECREV2_3_SerializeFunctionWithIndent_IsLimitedByMaxStringLength()
    {
        var policy = H.Limited(l => l with { MaxStringLength = 1_000_000 });
        Assert.Equal("XSEC0002", Code("<xsl:value-of select=\"string-length(serialize(" + DeepTree + ", map{'indent':true()}))\"/>", policy));
        // a small tree, with indentation, serializes as before
        Assert.Equal("&lt;a&gt;\n  &lt;b/&gt;\n&lt;/a&gt;", Out("<xsl:value-of select=\"serialize(parse-xml('&lt;a>&lt;b/>&lt;/a>'), map{'indent':true(), 'omit-xml-declaration':true()})\"/>", SecurityPolicy.Restricted).TrimEnd());
    }

    [Fact]
    public void SECREV2_3_SmallIndentedOutput_IsUnchangedUnderALimit()
    {
        var policy = H.Limited(l => l with { MaxOutputCharacters = 10_000 });
        string sheet = H.Sheet("<r><a><b/></a></r>", "<xsl:output indent=\"yes\"/>");
        Assert.Equal(H.Out(sheet, SecurityPolicy.Legacy), H.Out(sheet, policy));
    }

    // ================================================================ SECREV2-4: uncounted amplifiers

    private static readonly SecurityPolicy SmallNodes = H.Limited(l => l with { MaxNodes = 1000, MaxSequenceLength = 1000 });

    [Fact]
    public void SECREV2_4_AnalyzeString_CountsAgainstMaxNodes()
    {
        Assert.Equal("XSEC0002", Code("<xsl:value-of select=\"count(analyze-string(string-join((1 to 5000) ! 'a'), 'a')/*)\"/>", SmallNodes));
        Assert.Equal("5", Out("<xsl:value-of select=\"count(analyze-string('aaaaa', 'a')/*)\"/>", SmallNodes));
    }

    [Fact]
    public void SECREV2_4_JsonToXml_CountsAgainstMaxNodes()
    {
        Assert.Equal("XSEC0002", Code("<xsl:value-of select=\"count(json-to-xml('[' || string-join((1 to 5000) ! '1', ',') || ']')//*)\"/>", SmallNodes));
        Assert.Equal("4", Out("<xsl:value-of select=\"count(json-to-xml('[1,2,3]')//*)\"/>", SmallNodes));
    }

    [Fact]
    public void SECREV2_4_ParseJson_CountsValuesAndMembers()
    {
        const string ns = "xmlns:array=\"http://www.w3.org/2005/xpath-functions/array\" xmlns:map=\"http://www.w3.org/2005/xpath-functions/map\"";
        Assert.Equal("XSEC0002", Code($"<xsl:value-of {ns} select=\"array:size(parse-json('[' || string-join((1 to 5000) ! '1', ',') || ']'))\"/>", SmallNodes));
        Assert.Equal("XSEC0002", Code($"<xsl:value-of {ns} select=\"map:size(parse-json('{{' || string-join((1 to 5000) ! ('&quot;k' || . || '&quot;:1'), ',') || '}}'))\"/>", SmallNodes));
        Assert.Equal("3", Out($"<xsl:value-of {ns} select=\"array:size(parse-json('[1,2,3]'))\"/>", SmallNodes));
    }

    [Fact]
    public void SECREV2_4_StringToCodepoints_CountsAgainstMaxSequenceLength()
    {
        Assert.Equal("XSEC0002", Code("<xsl:value-of select=\"count(string-to-codepoints(string-join((1 to 5000) ! 'a')))\"/>", SmallNodes));
        Assert.Equal("3", Out("<xsl:value-of select=\"count(string-to-codepoints('abc'))\"/>", SmallNodes));
    }

    [Fact]
    public void SECREV2_4_TreeBuilderLimit_IsAnXsec0002_NotAnOutOfMemory()
    {
        // a policy that sets MaxNodes only (no string or sequence limit): the builder itself stops
        var policy = SecurityPolicy.Restricted with { Limits = new SecurityLimits { MaxNodes = 1000 } };
        Assert.Equal("XSEC0002", Code("<xsl:value-of select=\"count(json-to-xml('[' || string-join((1 to 20000) ! '1', ',') || ']')//*)\"/>", policy));
        Assert.Equal("XSEC0002", Code("<xsl:value-of select=\"count(analyze-string(string-join((1 to 20000) ! 'a'), 'a')/*)\"/>", policy));
    }

    // ================================================================ SECREV2-5: date width modifiers

    [Fact]
    public void SECREV2_5_FormatDateWidthModifier_RespectsMaxStringLength()
    {
        var policy = H.Limited(l => l with { MaxStringLength = 1_000_000 });
        Assert.Equal("XSEC0002", Code("<xsl:value-of select=\"string-length(format-date(xs:date('2000-01-01'), '[Y0001,5000000]'))\"/>", policy));
        Assert.Equal("XSEC0002", Code("<xsl:value-of select=\"string-length(format-dateTime(xs:dateTime('2000-01-01T10:00:00'), '[H01,5000000]'))\"/>", policy));
        Assert.Equal("XSEC0002", Code("<xsl:value-of select=\"string-length(format-time(xs:time('10:00:00'), '[f001,5000000]'))\"/>", policy));
        Assert.Equal("XSEC0002", Code("<xsl:value-of select=\"string-length(format-date(xs:date('2000-01-01'), '[MNn,5000000]'))\"/>", policy));
        // several markers that are each below the limit but not together
        string many = string.Concat(Enumerable.Repeat("[Y0001,400000]", 4));
        Assert.Equal("XSEC0002", Code($"<xsl:value-of select=\"string-length(format-date(xs:date('2000-01-01'), '{many}'))\"/>", policy));
    }

    [Fact]
    public void SECREV2_5_WidthsBelowTheLimit_AndNoPolicy_AreUnchanged()
    {
        var policy = H.Limited(l => l with { MaxStringLength = 1_000_000 });
        Assert.Equal("0000002000", Out("<xsl:value-of select=\"format-date(xs:date('2000-01-01'), '[Y0001,10]')\"/>", policy));
        Assert.Equal("200000", Out("<xsl:value-of select=\"string-length(format-date(xs:date('2000-01-01'), '[Y0001,200000]'))\"/>", policy));
        Assert.Equal("2000", Out("<xsl:value-of select=\"format-date(xs:date('2000-01-01'), '[Y]')\"/>", SecurityPolicy.Legacy));
    }

    // ================================================================ SECREV2-6: caught error text

    [Fact]
    public void SECREV2_6_CaughtFileErrorText_IsRedacted()
    {
        const string catchText = "<xsl:catch xmlns:err=\"http://www.w3.org/2005/xqt-errors\"><xsl:value-of select=\"$err:description\"/></xsl:catch>";
        foreach (var call in new[] { "unparsed-text('missing.txt')", "unparsed-text-lines('missing.txt')", "json-doc('missing.json')" })
        {
            string text = Out($"<xsl:try><xsl:value-of select=\"{call}\"/>{catchText}</xsl:try>", SecurityPolicy.Restricted);
            Assert.DoesNotContain("file:///", text);
            Assert.DoesNotContain("/test/", text);
            Assert.Contains("missing", text);   // the file name stays, so the message is still useful
        }
        // a policy that does not redact keeps the text (the stylesheet author is trusted there)
        string plain = Out($"<xsl:try><xsl:value-of select=\"unparsed-text('missing.txt')\"/>{catchText}</xsl:try>", SecurityPolicy.Restricted with { Redaction = new SecurityRedaction { RedactPaths = false } });
        Assert.Contains("file:///test/missing.txt", plain);
    }
}
