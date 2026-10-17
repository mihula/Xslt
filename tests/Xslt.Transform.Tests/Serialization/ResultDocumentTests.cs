using Xslt.XPath.Xdm;
using Xslt.XPath.Security;
using Xslt.XPath;

namespace Xslt.Transform.Tests.Serialization;

public class ResultDocumentTests
{
    private static readonly Uri BaseOut = new("file:///out/main.xml");

    private sealed record Captured(Uri Uri, XdmResult Result);

    private static (XdmResult Principal, List<Captured> Docs) Run(string declarations, string body)
    {
        var docs = new List<Captured>();
        var r = T.Run(T.Sheet(declarations + $"<xsl:template match=\"/\">{body}</xsl:template>"), setup: t =>
        {
            t.BaseOutputUri = BaseOut;
            t.ResultDocumentHandler = (u, d) => docs.Add(new Captured(u, d));
        });
        return (r, docs);
    }

    private static string? Code(string declarations, string body)
    {
        try { Run(declarations, body); return null; }
        catch (XPathErrorException e) { return e.ErrorCode; }
    }

    [Fact]
    public void RelativeHrefIsResolvedAgainstTheBaseOutputUri()
    {
        var (principal, docs) = Run("<xsl:output omit-xml-declaration=\"yes\"/>", "<p/><xsl:result-document href=\"sub/a.xml\"><a/></xsl:result-document>");
        Assert.Equal("<p/>", principal.Serialize());
        var d = Assert.Single(docs);
        Assert.Equal("file:///out/sub/a.xml", d.Uri.AbsoluteUri);
        Assert.Equal("<a/>", d.Result.Serialize(d.Result.Serialization with { OmitXmlDeclaration = true }));
        Assert.Equal("file:///out/sub/a.xml", d.Result.Root.BaseUri);
    }

    [Fact]
    public void HrefIsAnAttributeValueTemplate()
    {
        var (_, docs) = Run("", "<xsl:for-each select=\"1 to 3\"><xsl:result-document href=\"r{.}.xml\"><n><xsl:value-of select=\".\"/></n></xsl:result-document></xsl:for-each>");
        Assert.Equal(["file:///out/r1.xml", "file:///out/r2.xml", "file:///out/r3.xml"], docs.Select(d => d.Uri.AbsoluteUri));
    }

    [Fact]
    public void ResultDocumentWithoutHrefIsThePrincipalResult()
    {
        var (principal, docs) = Run("<xsl:output omit-xml-declaration=\"yes\"/>", "<xsl:result-document><only/></xsl:result-document>");
        Assert.Empty(docs);
        Assert.Equal("<only/>", principal.Serialize());
    }

    [Fact]
    public void ResultDocumentWithoutHrefFollowedByImplicitContentIsXTDE1490() =>
        Assert.Equal("XTDE1490", Code("", "<xsl:result-document><only/></xsl:result-document><also/>"));

    [Fact]
    public void WhitespaceOnlyImplicitContentDoesNotCountAsAPrincipalResult() =>
        Assert.Null(Code("", "<xsl:text> </xsl:text><xsl:result-document><only/></xsl:result-document>"));

    [Fact]
    public void TwoResultDocumentsWithTheSameUriAreXTDE1490()
    {
        Assert.Equal("XTDE1490", Code("", "<xsl:result-document href=\"a.xml\"><a/></xsl:result-document><xsl:result-document href=\"./a.xml\"><b/></xsl:result-document>"));
        Assert.Equal("XTDE1490", Code("", "<xsl:result-document><a/></xsl:result-document><xsl:result-document href=\"\"><b/></xsl:result-document>"));
        Assert.Equal("XTDE1490", Code("", "<xsl:result-document><a/></xsl:result-document><xsl:result-document href=\"main.xml\"><b/></xsl:result-document>"));
    }

    [Fact]
    public void ResultDocumentInTemporaryOutputStateIsXTDE1480()
    {
        Assert.Equal("XTDE1480", Code("", "<xsl:variable name=\"v\"><xsl:result-document href=\"a.xml\"><a/></xsl:result-document></xsl:variable>"));
        // XSLT 3.0 allows it where simple content is built (xsl:attribute, xsl:message, ...).
        Assert.Null(Code("", "<x><xsl:attribute name=\"a\"><xsl:result-document href=\"a.xml\"><a/></xsl:result-document></xsl:attribute></x>"));
        Assert.Null(Code("", "<xsl:variable name=\"v\" select=\"1\"/><xsl:message><xsl:result-document href=\"a.xml\"><a/></xsl:result-document></xsl:message>"));
    }

    [Fact]
    public void NestedResultDocumentsAreAllowed()
    {
        var (_, docs) = Run("", "<xsl:result-document href=\"outer.xml\"><o><xsl:result-document href=\"inner.xml\"><i/></xsl:result-document></o></xsl:result-document>");
        Assert.Equal(["inner.xml", "outer.xml"], docs.Select(d => Path.GetFileName(d.Uri.LocalPath)));
        Assert.Equal("<o/>", docs[1].Result.Serialize(docs[1].Result.Serialization with { OmitXmlDeclaration = true }));
    }

    [Fact]
    public void FormatSelectsANamedOutputDefinition()
    {
        var (_, docs) = Run("<xsl:output name=\"t\" method=\"text\"/><xsl:output name=\"x\" indent=\"yes\" omit-xml-declaration=\"yes\"/>",
            "<xsl:result-document href=\"t.txt\" format=\"t\"><a>text</a></xsl:result-document><xsl:result-document href=\"x.xml\" format=\"x\"><a><b/></a></xsl:result-document>");
        Assert.Equal("text", docs[0].Result.Serialize());
        Assert.Equal("<a>\n  <b/>\n</a>", docs[1].Result.Serialize());
    }

    [Fact]
    public void FormatMayBeAnAttributeValueTemplateAndAnEqName()
    {
        var (_, docs) = Run("<xsl:output name=\"t\" method=\"text\"/><xsl:output name=\"Q{urn:q}n\" method=\"text\" encoding=\"us-ascii\"/>",
            "<xsl:result-document href=\"a\" format=\"{'t'}\"><a>1</a></xsl:result-document><xsl:result-document href=\"b\" format=\"Q{{urn:q}}n\"><a>2</a></xsl:result-document>");
        Assert.Equal("1", docs[0].Result.Serialize());
        Assert.Equal("us-ascii", docs[1].Result.Serialization.Encoding);
    }

    [Fact]
    public void UnknownFormatIsXTDE1460()
    {
        Assert.Equal("XTDE1460", Code("", "<xsl:result-document href=\"a\" format=\"nope\"><a/></xsl:result-document>"));
        Assert.Equal("XTDE1460", Code("", "<xsl:variable name=\"f\" select=\"'nope'\"/><xsl:result-document href=\"a\" format=\"{$f}\"><a/></xsl:result-document>"));
    }

    [Fact]
    public void SerializationAttributesOverrideTheOutputDefinition()
    {
        var (_, docs) = Run("<xsl:output omit-xml-declaration=\"yes\" cdata-section-elements=\"a\"/>",
            "<xsl:result-document href=\"r.xml\" method=\"xml\" indent=\"{'yes'}\" cdata-section-elements=\"b\" doctype-system=\"d.dtd\" omit-xml-declaration=\"no\"><a>x<b>y</b></a></xsl:result-document>");
        var p = docs[0].Result.Serialization;
        Assert.True(p.Indent);
        Assert.False(p.OmitXmlDeclaration);
        Assert.Equal(2, p.CdataSectionElements.Count);
        Assert.Equal("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<!DOCTYPE a SYSTEM \"d.dtd\">\n<a><![CDATA[x]]><b><![CDATA[y]]></b></a>", docs[0].Result.Serialize());
    }

    [Fact]
    public void ZeroLengthDoctypeAttributesOverrideTheDeclaration()
    {
        var (_, docs) = Run("<xsl:output doctype-system=\"d.dtd\"/>", "<xsl:result-document href=\"r.xml\" doctype-system=\"\"><a/></xsl:result-document>");
        Assert.Null(docs[0].Result.Serialization.DoctypeSystem);
        Assert.Equal("<?xml version=\"1.0\" encoding=\"UTF-8\"?><a/>", docs[0].Result.Serialize());
    }

    [Fact]
    public void OutputVersionOverridesTheVersion()
    {
        var (_, docs) = Run("", "<xsl:result-document href=\"r.xml\" output-version=\"1.1\"><a/></xsl:result-document>");
        Assert.Equal("1.1", docs[0].Result.Serialization.Version);
    }

    [Fact]
    public void UseCharacterMapsOfTheInstructionSupplementTheDefinition()
    {
        var (_, docs) = Run("<xsl:output omit-xml-declaration=\"yes\" use-character-maps=\"m1\"/>" +
                            "<xsl:character-map name=\"m1\"><xsl:output-character character=\"a\" string=\"1\"/><xsl:output-character character=\"b\" string=\"2\"/></xsl:character-map>" +
                            "<xsl:character-map name=\"m2\"><xsl:output-character character=\"b\" string=\"B\"/></xsl:character-map>",
            "<xsl:result-document href=\"r.xml\" use-character-maps=\"m2\"><x>abc</x></xsl:result-document>");
        Assert.Equal("<x>1Bc</x>", docs[0].Result.Serialize());
    }

    [Fact]
    public void UnknownCharacterMapOnTheInstructionIsXTSE1590() =>
        Assert.Equal("XTSE1590", Code("", "<xsl:result-document href=\"r.xml\" use-character-maps=\"nope\"><x/></xsl:result-document>"));

    [Fact]
    public void InvalidSerializationAttributeValueIsReportedWhenSerializing()
    {
        var (_, docs) = Run("", "<xsl:result-document href=\"r.xml\" indent=\"{'Yes'}\"><x/></xsl:result-document>");
        Assert.Equal("SEPM0016", Assert.Throws<XsltDynamicException>(() => docs[0].Result.Serialize()).ErrorCode);
    }

    [Fact]
    public void DisabledEscapingSurvivesInResultDocuments()
    {
        var (_, docs) = Run("<xsl:output omit-xml-declaration=\"yes\"/>", "<xsl:result-document href=\"r.xml\"><x><xsl:text disable-output-escaping=\"yes\">&lt;y/></xsl:text></x></xsl:result-document>");
        Assert.Equal("<x><y/></x>", docs[0].Result.Serialize());
        Assert.Equal("<y/>", docs[0].Result.Root.Children.First().Children.First().StringValue);
    }

    [Fact]
    public void WithoutHandlerAFileUriIsWrittenToDisk()
    {
        string dir = Path.Combine(Path.GetTempPath(), "xslt-b6-" + Guid.NewGuid().ToString("N"));
        try
        {
            var baseUri = new Uri(Path.Combine(dir, "main.xml"));
            T.Run(T.Sheet("<xsl:output omit-xml-declaration=\"yes\" encoding=\"iso-8859-1\"/><xsl:template match=\"/\"><xsl:result-document href=\"sub/o.xml\"><a>&#xE9;&#x20AC;</a></xsl:result-document></xsl:template>"),
                setup: t => t.BaseOutputUri = baseUri, options: new XsltCompilerOptions { Security = SecurityPolicyBuilder.Legacy });
            var bytes = File.ReadAllBytes(Path.Combine(dir, "sub", "o.xml"));
            Assert.Equal(new byte[] { (byte)'<', (byte)'a', (byte)'>', 0xE9, (byte)'&', (byte)'#', (byte)'x', (byte)'2', (byte)'0', (byte)'A', (byte)'C', (byte)';', (byte)'<', (byte)'/', (byte)'a', (byte)'>' }, bytes);
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }

    [Fact]
    public void ResultDocumentsInsideFunctionLikeSequenceConstructorsAreXTDE1480() =>
        Assert.Equal("XTDE1480", Code("", "<xsl:variable name=\"s\" as=\"item()*\"><xsl:result-document href=\"a\"><a/></xsl:result-document></xsl:variable>"));

    [Fact]
    public void CurrentOutputUriIsTheBaseOutputUri()
    {
        var (principal, _) = Run("<xsl:output method=\"text\"/>", "<xsl:value-of select=\"current-output-uri()\"/>");
        Assert.Equal("file:///out/main.xml", principal.Serialize());
        Assert.Equal("", T.Run(T.Sheet("<xsl:output method=\"text\"/><xsl:template match=\"/\"><xsl:value-of select=\"string(current-output-uri())\"/></xsl:template>")).Serialize());
    }

    [Fact]
    public void NestedResultDocumentToThePrincipalUriConflictsWithTheImplicitResult() =>
        Assert.Equal("XTDE1490", Code("", "<out><xsl:result-document href=\"one.xml\"><one><xsl:result-document href=\"{current-output-uri()}\"><two/></xsl:result-document></one></xsl:result-document></out>"));
}
