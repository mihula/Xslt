using Xunit;

namespace Xslt.Transform.Tests.Streaming;

/// <summary>P6.3-C2: streamable accumulators (XSLT 3.0 18.2.9, 19.10): motionless match, grounded and motionless initial-value and rule bodies, the accumulator-after phase rules.</summary>
public class AccumulatorStreamabilityTests
{
    private const string Head = "<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"http://www.w3.org/1999/XSL/Transform\" xmlns:xs=\"http://www.w3.org/2001/XMLSchema\">";
    private static readonly XsltCompilerOptions On = new() { ProcessorVersion = XsltProcessorVersion.Xslt30, EnableStreamabilityAnalysis = true };

    private static string Acc(string streamable, string initial, string rules, string asType = "xs:integer") =>
        Head + $"<xsl:accumulator name=\"a\" as=\"{asType}\" initial-value=\"{initial}\"{(streamable == "" ? "" : $" streamable=\"{streamable}\"")}>{rules}</xsl:accumulator>" +
        "<xsl:template name=\"main\"><xsl:sequence select=\"1\"/></xsl:template></xsl:stylesheet>";

    private static void Rejected(string xsl)
    {
        var ex = Assert.ThrowsAny<XsltStaticException>(() => T.Compile(xsl, On));
        Assert.Equal("XTSE3430", ex.ErrorCode);
        Assert.True(ex.Message.Contains("accumulator") || ex.Message.Contains("sx-") || ex.Message.Contains("sf-"), ex.Message);
    }

    [Theory]
    [InlineData("fig[caption]", "$value + 2")]                          // match not motionless
    [InlineData("fig[1]", "$value + 2")]                                // positional predicate
    [InlineData("fig", "$value + string-length(caption)")]              // consuming child access
    [InlineData("fig", "$value + count(*)")]
    public void Rule_NotMotionlessOrNotGrounded_IsRejected(string match, string select) =>
        Rejected(Acc("yes", "0", $"<xsl:accumulator-rule match=\"{match}\" select=\"{select}\"/>"));

    [Fact]
    public void InitialValue_Consuming_IsRejected() =>
        Rejected(Acc("yes", "count(//x)", "<xsl:accumulator-rule match=\"x\" select=\"$value + 1\"/>"));

    [Fact]
    public void Rule_StridingResult_IsRejected() =>
        Rejected(Acc("yes", "0", "<xsl:accumulator-rule match=\"fig\" select=\"$value, .\"/>", "item()*"));

    [Fact]
    public void AccumulatorAfter_InStartPhaseRule_IsRejected() =>
        Rejected(Acc("yes", "0", "<xsl:accumulator-rule match=\"fig\" select=\"accumulator-after('a') + 1\"/>"));

    [Theory]
    [InlineData("yes")]
    [InlineData("true")]
    [InlineData("1")]
    public void Streamable_ValueSpellings_AreAnalysed(string value) =>
        Rejected(Acc(value, "0", "<xsl:accumulator-rule match=\"fig\" select=\"$value + count(*)\"/>"));

    [Theory]
    [InlineData("0", "chap", "0")]
    [InlineData("0", "fig", "$value + 1")]
    [InlineData("0", "fig[@alt]", "$value + 1")]
    [InlineData("0", "*", "$value + @amount")]
    [InlineData("0", "text()", "$value + string-length(.)")]
    [InlineData("0", "fig", "$value + count(@*)")]
    [InlineData("0", "fig", "if (@amount lt $value) then xs:integer(@amount) else $value")]
    public void Streamable_GoodRules_AreAccepted(string initial, string match, string select) =>
        Assert.NotNull(T.Compile(Acc("yes", initial, $"<xsl:accumulator-rule match=\"{match}\" select=\"{select}\"/>"), On));

    [Fact]
    public void AttributeResult_AtomizedByAtomicAccumulatorType_IsAccepted() =>
        Assert.NotNull(T.Compile(Acc("yes", "0", "<xsl:accumulator-rule match=\"t\" select=\"if (@amount lt $value) then @amount else $value\"/>", "xs:double"), On));

    [Fact]
    public void AccumulatorAfter_InEndPhaseRule_IsAccepted() =>
        Assert.NotNull(T.Compile(Acc("yes", "0", "<xsl:accumulator-rule match=\"fig\" phase=\"end\" select=\"accumulator-after('a') + 1\"/>"), On));

    [Fact]
    public void Content_Body_IsAnalysed()
    {
        Rejected(Acc("yes", "0", "<xsl:accumulator-rule match=\"fig\"><xsl:sequence select=\"string-length(caption)\"/></xsl:accumulator-rule>"));
        Assert.NotNull(T.Compile(Acc("yes", "0", "<xsl:accumulator-rule match=\"fig\"><xsl:sequence select=\"$value + 1\"/></xsl:accumulator-rule>"), On));
    }

    [Fact]
    public void NotDeclaredStreamable_IsNotAnalysed() =>
        Assert.NotNull(T.Compile(Acc("no", "count(//x)", "<xsl:accumulator-rule match=\"fig[caption]\" select=\"$value + string-length(caption)\"/>"), On));

    [Fact]
    public void AnalysisOff_AcceptsEverything() =>
        Assert.NotNull(T.Compile(Acc("yes", "0", "<xsl:accumulator-rule match=\"fig[caption]\" select=\"$value + string-length(caption)\"/>"),
            new XsltCompilerOptions { ProcessorVersion = XsltProcessorVersion.Xslt30 }));
}
