using Xunit;

namespace Xslt.Transform.Tests.Streaming;

/// <summary>"Must stream or fail": the per-construct execution report on <c>XsltExecutable.Streamability</c> and the <c>RequireStreamedExecution</c> option (XSTR0001).</summary>
public class RequireStreamedExecutionTests
{
    private const string Head = "<xsl:stylesheet version='3.0' xmlns:xsl='http://www.w3.org/1999/XSL/Transform'>";

    private static string Sheet(string body) => Head + body + "</xsl:stylesheet>";

    private static string Sd(string name, string body, string streamable = "yes") =>
        $"<xsl:template name='{name}'><xsl:source-document href='a.xml' streamable='{streamable}'>{body}</xsl:source-document></xsl:template>";

    private const string Good = "<xsl:value-of select='sum(root/item/@price)'/>";
    private const string Sorted = "<xsl:value-of select='root/item/@a ! upper-case(.)'/>";

    private static XsltCompilerOptions Opts(bool execution = false, bool require = false, bool analysis = false, XsltProcessorVersion v = XsltProcessorVersion.Xslt30) =>
        new() { ProcessorVersion = v, EnableStreaming = execution, RequireStreamedExecution = require, EnableStreamabilityAnalysis = analysis };

    [Fact]
    public void DefaultIsOff() => Assert.False(new XsltCompilerOptions().RequireStreamedExecution);

    [Fact]
    public void Report_SaysWhichConstructsRunOnTheCursor()
    {
        var r = T.Compile(Sheet(Sd("a", Good) + Sd("b", Sorted) + Sd("c", Good, "no")), Opts(execution: true)).Streamability;
        Assert.Equal(3, r.Entries.Count);
        var a = r.Entries.Single(e => e.Execution == StreamingExecutionStatus.Streamed);
        Assert.Null(a.FallbackReason);
        var b = r.Entries.Single(e => e.Execution == StreamingExecutionStatus.InMemory);
        Assert.Equal("value-of-expression", b.FallbackReason);
        Assert.Single(r.Entries, e => e.Execution == StreamingExecutionStatus.NotApplicable);
        Assert.Single(r.FallbackEntries);
    }

    [Fact]
    public void Report_WithoutStreamingExecution_SaysItIsOff()
    {
        var r = T.Compile(Sheet(Sd("a", Good)), Opts(analysis: true)).Streamability;
        Assert.Equal(StreamingExecutionStatus.InMemory, Assert.Single(r.Entries).Execution);
        Assert.Equal("streaming-execution-off", r.Entries[0].FallbackReason);
    }

    [Fact]
    public void Report_RejectedConstruct_HasTheAnalysisReason()
    {
        var r = T.Compile(Sheet(Sd("bad", "<xsl:value-of select='//item[preceding-sibling::item]'/>")), Opts(execution: true)).Streamability;
        Assert.Equal("analysis-rejected", Assert.Single(r.Entries).FallbackReason);
    }

    [Fact]
    public void Require_AcceptsAStreamedStylesheet_AndTurnsStreamingExecutionOn()
    {
        var exe = T.Compile(Sheet(Sd("a", Good)), Opts(require: true));
        Assert.Equal(StreamingExecutionStatus.Streamed, Assert.Single(exe.Streamability.Entries).Execution);
        Assert.True(exe.Model.StreamingExecution);
    }

    [Fact]
    public void Require_RejectsAFallbackWithTheReason()
    {
        var sheet = Sheet(Sd("a", Good) + Sd("b", Sorted));
        var e = Assert.Throws<XsltStaticException>(() => T.Compile(sheet, Opts(require: true)));
        Assert.Equal("XSTR0001", e.ErrorCode);
        Assert.Contains("value-of-expression", e.Message);
        Assert.Contains("xsl:source-document href='a.xml' (line 1)", e.Message);
        Assert.Contains("1 streamable construct", e.Message);
        // without the option the same stylesheet compiles
        Assert.NotNull(T.Compile(sheet, Opts(execution: true)));
    }

    [Fact]
    public void Require_RejectsARejectedConstruct()
    {
        var e = Assert.Throws<XsltStaticException>(() => T.Compile(Sheet(Sd("bad", "<xsl:value-of select='//item[preceding-sibling::item]'/>")), Opts(require: true)));
        Assert.Equal("XSTR0001", e.ErrorCode);
        Assert.Contains("analysis-rejected", e.Message);
    }

    [Fact]
    public void Require_NoStreamableConstruct_Compiles()
    {
        Assert.NotNull(T.Compile(Sheet("<xsl:template match='/'><out/></xsl:template>"), Opts(require: true)));
        Assert.NotNull(T.Compile(Sheet(Sd("c", Good, "no")), Opts(require: true)));
    }

    [Fact]
    public void Require_IsIgnoredAtXslt20()
    {
        var sheet = Sheet("<xsl:template match='/'><out/></xsl:template>").Replace("version='3.0'", "version='2.0'");
        Assert.NotNull(T.Compile(sheet, Opts(require: true, v: XsltProcessorVersion.Xslt20)));
    }

    private const string Mode = "<xsl:mode name='m' streamable='yes'/>";
    private const string Reached = "<xsl:template match='rec' mode='m'><r><xsl:value-of select='b'/></r></xsl:template>";

    [Fact]
    public void Templates_ReachedByAStreamedApplyTemplates_AreStreamed_OthersAreNot()
    {
        string sd = Sd("main", "<out><xsl:apply-templates select='root/*' mode='m'/></out>");
        var r = T.Compile(Sheet(Mode + sd + Reached), Opts(require: true)).Streamability;
        Assert.All(r.Entries, e => Assert.Equal(StreamingExecutionStatus.Streamed, e.Execution));
        Assert.Equal(2, r.Entries.Count);

        // a streamable mode no streamed construct uses: its rules run in memory, so the option rejects
        string other = "<xsl:mode name='n' streamable='yes'/><xsl:template match='x' mode='n'><x/></xsl:template>";
        var e = Assert.Throws<XsltStaticException>(() => T.Compile(Sheet(Mode + other + sd + Reached), Opts(require: true)));
        Assert.Contains("template-not-reached-by-a-streamed-apply-templates", e.Message);
        Assert.Contains("xsl:template match='x'", e.Message);
        Assert.DoesNotContain("match='rec'", e.Message);
    }

    [Fact]
    public void Accumulators_AreNeverStreamedToday()
    {
        string acc = "<xsl:accumulator name='n' initial-value='0' streamable='yes'><xsl:accumulator-rule match='item' select='$value + 1'/></xsl:accumulator>";
        var e = Assert.Throws<XsltStaticException>(() => T.Compile(Sheet(acc + Sd("a", Good)), Opts(require: true)));
        Assert.Contains("accumulator-not-executed-streamed", e.Message);
    }

    [Fact]
    public void SnapshotCopiesTheOption()
    {
        var o = Opts(require: true);
        var exe = T.Compile(Sheet(Sd("a", Good)), o);
        o.RequireStreamedExecution = false;   // the executable keeps its own copy
        Assert.True(exe.Options!.RequireStreamedExecution);
    }
}
