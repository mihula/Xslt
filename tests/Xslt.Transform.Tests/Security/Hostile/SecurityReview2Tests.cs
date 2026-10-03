using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.Transform.Tests.Security.Hostile;

/// <summary>
/// Independent review 2 (docs/security-review-2.md): CONFIRMED bypasses of the default (Restricted) policy. Every test documents a vulnerability and is skipped
/// with the finding id; removing the Skip shows the failure. Each body is bounded (small wall clock, small limits) so that un-skipping it does not hang the run.
/// </summary>
public sealed class SecurityReview2Tests
{
    private static string Run(string body, string decls = "", XsltCompilerOptions? options = null)
    {
        try
        {
            var t = T.Compile(H.Sheet($"<xsl:template match=\"/\">{body}</xsl:template>", decls), options ?? new XsltCompilerOptions(), "file:///test/main.xsl").CreateTransformation();
            t.InitialContextItem = XdmTreeBuilder.Parse("<doc/>").Root;
            var r = t.Transform();
            return H.Serialize(r);
        }
        catch (XPathErrorException e) { return e.ErrorCode; }
    }

    private static XsltCompilerOptions WithWall(double seconds)
    {
        var o = new XsltCompilerOptions();
        o.Security.Limits = o.Security.Limits with { WallClockTimeout = TimeSpan.FromSeconds(seconds) };
        return o;
    }

    [Fact(Skip = "SECREV2-1: a relational general comparison of two 300 000-item sequences is quadratic in one step; neither the step budget nor the wall clock stops it")]
    public void SECREV2_1_QuadraticGeneralComparison_IsStoppedByTheWallClock()
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        string code = Run("<xsl:value-of select=\"$a &lt; $b\"/>",
            "<xsl:variable name=\"a\" select=\"(1 to 300000) ! (. * 1)\"/><xsl:variable name=\"b\" select=\"(-300000 to -1) ! (. * 1)\"/>", WithWall(2));
        Assert.Equal("XSEC0003", code);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(20), $"ended after {sw.Elapsed}");
    }

    [Fact(Skip = "SECREV2-2: MaxStringLength is not applied to the padding of format-date/format-dateTime/format-time width modifiers")]
    public void SECREV2_2_FormatDateWidthModifier_RespectsMaxStringLength()
    {
        var o = new XsltCompilerOptions();
        o.Security.Limits = o.Security.Limits with { MaxStringLength = 1_000_000 };
        Assert.Equal("XSEC0002", Run("<xsl:value-of select=\"string-length(format-date(xs:date('2000-01-01'), '[Y0001,5000000]'))\"/>", options: o));
    }

    [Fact(Skip = "SECREV2-3: serialization with indent=yes of a deep tree is quadratic in the depth; MaxOutputCharacters counts the tree, not the indentation")]
    public void SECREV2_3_IndentedSerializationOfADeepTree_IsLimited()
    {
        var o = new XsltCompilerOptions();
        o.Security.Limits = o.Security.Limits with { MaxOutputCharacters = 1_000_000 };
        const int depth = 5000;   // 35 000 counted characters, 50 024 997 serialized
        var t = T.Compile(H.Sheet("<xsl:output indent=\"yes\"/><xsl:template match=\"/\"><xsl:copy-of select=\"parse-xml(string-join((1 to " + depth + ") ! '&lt;a>') || string-join((1 to " + depth + ") ! '&lt;/a>'))\"/></xsl:template>"),
            o, "file:///test/main.xsl").CreateTransformation();
        t.InitialContextItem = XdmTreeBuilder.Parse("<doc/>").Root;
        var r = t.Transform();
        var ex = Record.Exception(() => { var s = H.Serialize(r); Assert.True(s.Length < 1_000_000, $"serialized {s.Length} characters"); });
        Assert.NotNull(ex);
    }

    [Fact(Skip = "SECREV2-4: json-to-xml, fn:analyze-string and string-to-codepoints build results past MaxNodes / MaxSequenceLength (OutOfMemoryException instead of XSEC0002)")]
    public void SECREV2_4_AnalyzeStringResultTree_CountsAgainstMaxNodes()
    {
        var o = new XsltCompilerOptions();
        o.Security.Limits = o.Security.Limits with { MaxNodes = 1000 };
        Assert.Equal("XSEC0002", Run("<xsl:value-of select=\"count(analyze-string(string-join((1 to 5000) ! 'a'), 'a')/*)\"/>", options: o));
        Assert.Equal("XSEC0002", Run("<xsl:value-of select=\"count(json-to-xml('[' || string-join((1 to 5000) ! '1', ',') || ']')//*)\"/>", options: o));
    }

    [Fact(Skip = "SECREV2-5: xs:decimal / xs:integer constructed from a 10 000 000 character string (below MaxStringLength) is one step that runs for minutes; wall clock cannot interrupt it")]
    public void SECREV2_5_HugeNumberParsing_IsBounded()
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        string code = Run("<xsl:value-of select=\"string-length(string(xs:decimal('1' || string-join((1 to 10000000) ! '0'))))\"/>", options: WithWall(2));
        Assert.True(code is "XSEC0002" or "XSEC0003" or "FORG0001", code);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(20), $"ended after {sw.Elapsed}");
    }

    [Fact(Skip = "SECREV2-6: $err:description of a caught unparsed-text/json-doc FOUT1170 carries the absolute host path, redaction applies only to uncaught errors")]
    public void SECREV2_6_CaughtFileErrorText_IsRedacted()
    {
        string text = Run("<xsl:try><xsl:value-of select=\"unparsed-text('missing.txt')\"/><xsl:catch xmlns:err=\"http://www.w3.org/2005/xqt-errors\"><xsl:value-of select=\"$err:description\"/></xsl:catch></xsl:try>");
        Assert.DoesNotContain("file:///", text);
    }
}
