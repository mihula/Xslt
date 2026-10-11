using System.Text;
using Xslt.Transform;

namespace Xslt.Consumer.Tests;

/// <summary>The public replacement of the internal PostureProbe: the streamability verdicts of a compiled stylesheet (XsltExecutable.Streamability).</summary>
public class StreamabilityReportTests
{
    private const string Sheet = """
        <xsl:stylesheet version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform">
          <xsl:template name="good"><xsl:source-document href="a.xml" streamable="yes"><xsl:value-of select="sum(//item/@price)"/></xsl:source-document></xsl:template>
          <xsl:template name="bad"><xsl:source-document href="a.xml" streamable="yes"><xsl:value-of select="//item[preceding-sibling::item]"/></xsl:source-document></xsl:template>
        </xsl:stylesheet>
        """;

    private static XsltExecutable Compile(XsltCompilerOptions options) =>
        new XsltCompiler(options).Compile(new Uri("file:///demo/main.xsl"), new MemoryStream(Encoding.UTF8.GetBytes(Sheet)));

    [Fact]
    public void ReportIsEmptyWithoutTheOption()
    {
        var report = Compile(new XsltCompilerOptions { ProcessorVersion = XsltProcessorVersion.Xslt30 }).Streamability;
        Assert.Empty(report.Entries);
        Assert.False(report.AllAccepted);
    }

    [Fact]
    public void ReportListsAcceptedAndRejectedConstructs()
    {
        var report = Compile(new XsltCompilerOptions { ProcessorVersion = XsltProcessorVersion.Xslt30, StreamingExecution = true }).Streamability;
        Assert.Equal(2, report.Entries.Count(e => e.Construct.StartsWith("xsl:source-document", StringComparison.Ordinal)));
        Assert.Contains(report.Entries, e => e.Construct == "xsl:source-document href='a.xml'" && e.Verdict == StreamabilityVerdict.Accepted && e.Line == 2);
        Assert.Contains(report.Entries, e => e.Verdict == StreamabilityVerdict.Rejected && e.Line == 3);
        Assert.False(report.AllAccepted);
    }
}
