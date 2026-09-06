using XsltRunner;
using Xunit;

namespace XsltRunner.Tests;

/// <summary>T9: the comparison logic of the streaming-execution differential gate.</summary>
public class StreamingDifferentialTests
{
    private static RunFingerprint Fp(string? result = "<a/>", string? code = null, string? msg = null, string[]? messages = null, params (string, string)[] docs) =>
        new(code, msg, result, null, messages ?? [], docs.Select(d => new KeyValuePair<string, string>(d.Item1, d.Item2)).ToList());

    [Fact]
    public void SameRuns_AreIdentical()
    {
        var (k, d) = StreamingDifferential.Compare(Fp(messages: ["m"]), Fp(messages: ["m"]));
        Assert.Equal(DifferentialKind.Identical, k);
        Assert.Empty(d);
    }

    [Fact]
    public void DifferentResult_IsDifferent()
    {
        var (k, d) = StreamingDifferential.Compare(Fp("<a/>"), Fp("<b/>"));
        Assert.Equal(DifferentialKind.Different, k);
        Assert.Single(d);
    }

    [Fact]
    public void DifferentErrorCode_IsDifferent()
    {
        var (k, d) = StreamingDifferential.Compare(Fp(null, "XTDE0540"), Fp(null, "XTDE0541"));
        Assert.Equal(DifferentialKind.Different, k);
        Assert.Contains("error code", d[0]);
    }

    [Fact]
    public void SameErrorCodeDifferentMessage_IsDifferent()
    {
        var (k, _) = StreamingDifferential.Compare(Fp(null, "XTDE0540", "x"), Fp(null, "XTDE0540", "y"));
        Assert.Equal(DifferentialKind.Different, k);
    }

    [Fact]
    public void DifferentMessages_AndResultDocuments_AreDifferent()
    {
        Assert.Equal(DifferentialKind.Different, StreamingDifferential.Compare(Fp(messages: ["a"]), Fp(messages: ["b"])).Kind);
        Assert.Equal(DifferentialKind.Different, StreamingDifferential.Compare(Fp(docs: ("u", "1")), Fp(docs: ("u", "2"))).Kind);
        Assert.Equal(DifferentialKind.Different, StreamingDifferential.Compare(Fp(docs: ("u", "1")), Fp()).Kind);
    }

    [Theory]
    [InlineData("XTDE3365")]
    [InlineData("XTSE3430")]
    public void StreamedRefusal_IsRefusedNotDifferent(string code)
    {
        var (k, d) = StreamingDifferential.Compare(Fp("<a/>"), Fp(null, code, "cannot stream"));
        Assert.Equal(DifferentialKind.Refused, k);
        Assert.Contains(code, d[0]);
    }

    [Fact]
    public void RefusalInBothRuns_IsIdentical()
    {
        Assert.Equal(DifferentialKind.Identical, StreamingDifferential.Compare(Fp(null, "XTSE3430", "m"), Fp(null, "XTSE3430", "m")).Kind);
    }

    [Fact]
    public void SummaryLine_PrintsCounts_AndComparisonsNeverTouchTheBaseline()
    {
        var cs = new[]
        {
            new StreamingComparison("s", "a", DifferentialKind.Identical, [], false),
            new StreamingComparison("s", "b", DifferentialKind.Identical, [], true),
            new StreamingComparison("s", "c", DifferentialKind.Different, ["result: x"], false),
            new StreamingComparison("t", "d", DifferentialKind.Refused, ["refused"], false),
        };
        Assert.Equal("streaming-execution: identical=2 differing=1 streamed-refused=1 ran-streamed=1", StreamingDifferential.SummaryLine(cs));
        var report = StreamingDifferential.Report(cs);
        Assert.Contains("DIFFERENT s/c", report);
        Assert.Contains("REFUSED   t/d", report);
        // a differing test keeps its in-memory status, so it is no regression
        Assert.False(Xslt.Tools.Baseline.BaselineGate.Evaluate(["s/c"], Reporting.Observe([new TestResult("s", "c", Status.Pass)]), _ => true, new HashSet<string>()).Failed);
    }

    [Fact]
    public void GeneratedIdDocumentCounter_IsIgnored()
    {
        Assert.Equal(DifferentialKind.Identical, StreamingDifferential.Compare(Fp("<a href=\"#d53813n3\"/>"), Fp("<a href=\"#d53824n3\"/>")).Kind);
        Assert.Equal(DifferentialKind.Different, StreamingDifferential.Compare(Fp("<a href=\"#d53813n3\"/>"), Fp("<a href=\"#d53824n4\"/>")).Kind);
    }

    [Fact]
    public void Option_ParsesAndIsOffByDefault()
    {
        Assert.False(CliOptions.Parse([]).StreamingExecution);
        Assert.True(CliOptions.Parse(["--xslt", "30", "--streaming-execution"]).StreamingExecution);
    }
}
