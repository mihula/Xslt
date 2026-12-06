using Xslt;
using Xslt.XPath.Xdm;
using Xslt.Transform;

namespace XsltRunner.Tests;

/// <summary>Keeps the stylesheet example of README.md honest: it must compile and print what the README shows.</summary>
public class ReadmeExampleTests
{
    [Fact]
    public void StylesheetExampleOfTheReadme()
    {
        const string xml = """
            <library>
              <book id="b1" year="1999"><title>Sequences</title><price>12.50</price></book>
              <book id="b2" year="2008"><title>Streams</title><price>30</price></book>
              <book id="b3" year="2015"><title>Trees</title><price>7.25</price></book>
            </library>
            """;
        var doc = XdmTreeBuilder.Parse(xml);

        const string xsl = """
            <xsl:stylesheet version="2.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform">
              <xsl:output method="text"/>
              <xsl:template match="/">
                <xsl:for-each select="library/book">
                  <xsl:sort select="price" data-type="number"/>
                  <xsl:value-of select="concat(title, ': ', format-number(price, '0.00'), '&#10;')"/>
                </xsl:for-each>
              </xsl:template>
            </xsl:stylesheet>
            """;

        var executable = new XsltCompiler().Compile(
            new Uri("file:///stylesheet.xsl"), new MemoryStream(System.Text.Encoding.UTF8.GetBytes(xsl)));
        var run = executable.CreateTransformation();
        run.InitialContextItem = doc.Root;
        Assert.Equal("Trees: 7.25\nSequences: 12.50\nStreams: 30.00\n", run.Transform().Serialize());
    }
}
