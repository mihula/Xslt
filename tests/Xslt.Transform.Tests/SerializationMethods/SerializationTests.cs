using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;
using Xslt.XPath;

namespace Xslt.Transform.Tests.SerializationMethods;

/// <summary>The XSLT 3.0 serialization surface (methods json and adaptive, item-separator, build-tree, parameter-document, html-version 5, suppress-indentation).</summary>
public class SerializationTests
{
    private static readonly XsltCompilerOptions V20 = new() { ProcessorVersion = XsltProcessorVersion.Xslt20 };

    private static XsltCompilerOptions V30() => new() { ProcessorVersion = XsltProcessorVersion.Xslt30 };

    private static string Sheet(string decls, string version = "3.0") =>
        $"<xsl:stylesheet version=\"{version}\" xmlns:xsl=\"{T.XslNs}\" xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" exclude-result-prefixes=\"xs\">{decls}</xsl:stylesheet>";

    private static string Out(string output, string body, string xml = "<doc/>", Action<XsltTransformation>? setup = null) =>
        T.Out(Sheet(output + $"<xsl:template match=\"/\">{body}</xsl:template>"), xml, setup, V30());

    private static string Full(string output, string body)
    {
        var r = T.Run(Sheet(output + $"<xsl:template match=\"/\">{body}</xsl:template>"), options: V30());
        return r.Serialize();
    }

    /// <summary>The error code raised while compiling, running or serializing, or null.</summary>
    private static string? Code(string output, string body, XsltCompilerOptions? o = null, string version = "3.0")
    {
        try { T.Run(Sheet(output + $"<xsl:template match=\"/\">{body}</xsl:template>", version), options: o ?? V30()).Serialize(); return null; }
        catch (XPathErrorException e) { return e.ErrorCode; }
    }

    // ---------------------------------------------------------------- json and adaptive

    [Fact]
    public void Json_SerializesAMapAndAnArray() =>
        Assert.Equal("{\"a\":1,\"b\":[1,2]}", Out("<xsl:output method=\"json\"/>", "<xsl:sequence select=\"map{'a':1,'b':[1,2]}\"/>"));

    [Fact]
    public void Json_DuplicateNames_AreAnErrorUnlessAllowed()
    {
        const string real = "<xsl:sequence select=\"map{xs:time('23:00:00Z'):'a','23:00:00Z':'b'}\"/>";
        Assert.Equal("SERE0022", Code("<xsl:output method=\"json\" allow-duplicate-names=\"no\"/>", real));
        Assert.Contains("\"23:00:00Z\":\"a\"", Out("<xsl:output method=\"json\" allow-duplicate-names=\"yes\"/>", real));
    }

    [Fact]
    public void Json_CharacterMap_AppliesToStringsAndKeysWithoutEscaping() =>
        Assert.Equal("{\"a\":\"http://x\"}", Out("<xsl:output method=\"json\" use-character-maps=\"m\"/><xsl:character-map name=\"m\"><xsl:output-character character=\"/\" string=\"/\"/></xsl:character-map>",
            "<xsl:sequence select=\"map{'a':'http://x'}\"/>"));

    [Fact]
    public void Json_NodeInsideAMap_UsesTheJsonNodeOutputMethod() =>
        Assert.Equal("{\"a\":\"<p>x<\\/p>\"}", Out("<xsl:output method=\"json\" json-node-output-method=\"xml\"/>", "<xsl:sequence select=\"map{'a':.}\"/>", "<p>x</p>"));

    [Fact]
    public void Adaptive_SerializesMapsArraysAndNodes() =>
        Assert.Equal("map{\"a\":1}|[1,2]|<e/>", Out("<xsl:output method=\"adaptive\" item-separator=\"|\" omit-xml-declaration=\"yes\"/>",
            "<xsl:sequence select=\"map{'a':1}, [1,2]\"/><e/>"));

    [Fact]
    public void Adaptive_CharacterMap_AppliesToStrings() =>
        Assert.Equal("\"a&apos;b\"", Out("<xsl:output method=\"adaptive\" use-character-maps=\"m\"/><xsl:character-map name=\"m\"><xsl:output-character character=\"'\" string=\"&amp;apos;\"/></xsl:character-map>",
            "<xsl:sequence select=\"&quot;a'b&quot;\"/>"));

    [Fact]
    public void XmlMethod_MapInTheResult_IsSENR0001() =>
        Assert.Equal("SENR0001", Code("<xsl:output method=\"xml\"/>", "<xsl:sequence select=\"map{'a':1}\"/>"));

    [Fact]
    public void ResultDocument_Json_AndAdaptive()
    {
        var r = T.Run(Sheet("<xsl:template match=\"/\"><xsl:result-document method=\"json\"><xsl:sequence select=\"map{'k':'v'}\"/></xsl:result-document></xsl:template>"), options: V30());
        Assert.Equal("{\"k\":\"v\"}", r.Serialize());
    }

    // ---------------------------------------------------------------- item-separator, build-tree

    [Fact]
    public void ItemSeparator_ReplacesTheSpaceBetweenAtomicValues() =>
        Assert.Equal("1~2~3", Out("<xsl:output method=\"text\" item-separator=\"~\"/>", "<xsl:sequence select=\"1 to 3\"/>"));

    [Fact]
    public void ItemSeparator_IsWrittenBetweenNodesToo() =>
        Assert.Equal("<!--a-->|1|<!--b-->", Out("<xsl:output method=\"xml\" item-separator=\"|\"/>", "<xsl:comment>a</xsl:comment><xsl:sequence select=\"1\"/><xsl:comment>b</xsl:comment>"));

    [Fact]
    public void BuildTreeNo_KeepsTheItems() =>
        Assert.Equal("1~2", Out("<xsl:output method=\"text\" build-tree=\"no\" item-separator=\"~\"/>", "<xsl:sequence select=\"1, 2\"/>"));

    [Fact]
    public void ResultDocument_ItemSeparatorAbsent_OverridesTheOutputDefinition() =>
        Assert.Equal("1 2", T.Run(Sheet("<xsl:output name=\"f\" item-separator=\"|\"/><xsl:template match=\"/\"><xsl:result-document format=\"f\" method=\"text\" item-separator=\"#absent\"><xsl:sequence select=\"1, 2\"/></xsl:result-document></xsl:template>"), options: V30()).Serialize());

    [Fact]
    public void Booleans_TakeTheThreeDotZeroSpellings() =>
        Assert.StartsWith("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>", Full("<xsl:output standalone=\" true \" indent=\"0\"/>", "<r/>"));

    [Fact]
    public void ResultDocument_Avt_BooleanSpellings() =>
        Assert.Equal("<r/>", T.Run(Sheet("<xsl:template match=\"/\"><xsl:result-document omit-xml-declaration=\" true \"><r/></xsl:result-document></xsl:template>"), options: V30()).Serialize());

    // ---------------------------------------------------------------- disable-output-escaping as a property of the text node

    private const string DoeTemplate = "<xsl:template match=\".\" mode=\"doe\" as=\"text()\"><xsl:value-of select=\".\" disable-output-escaping=\"yes\"/></xsl:template>";

    [Fact]
    public void Doe_SurvivesAPassThroughASequence_InXslt30() =>
        Assert.Equal("<out>&lt;</out>", T.Out(Sheet("<xsl:output omit-xml-declaration=\"yes\"/><xsl:template match=\"/\"><out><xsl:apply-templates select=\"'&amp;lt;'\" mode=\"doe\"/></out></xsl:template>" + DoeTemplate), options: V30()));

    [Fact]
    public void Doe_IsIgnoredInAnAttributeValue_InXslt30() =>
        Assert.Equal("<out a=\"&lt;\"/>", T.Out(Sheet("<xsl:output omit-xml-declaration=\"yes\"/><xsl:template match=\"/\"><out><xsl:attribute name=\"a\"><xsl:apply-templates select=\"'&lt;'\" mode=\"doe\"/></xsl:attribute></out></xsl:template>" + DoeTemplate), options: V30()));

    // ---------------------------------------------------------------- html-version 5

    [Fact]
    public void Xhtml5_WritesTheDoctypeAndVoidElements()
    {
        string s = Out("<xsl:output method=\"xhtml\" html-version=\"5.0\" omit-xml-declaration=\"yes\"/>",
            "<html xmlns=\"http://www.w3.org/1999/xhtml\"><head><title/></head><body><br/><p/></body></html>");
        Assert.StartsWith("<!DOCTYPE html>", s);
        Assert.Contains("<br />", s);
        Assert.Contains("<title></title>", s);
        Assert.Contains("<p></p>", s);
        Assert.Contains("<meta charset=\"UTF-8\" />", s);
    }

    [Fact]
    public void Xhtml5_PrefixesOfTheXhtmlNamespaceAreNormalizedAway()
    {
        string s = Out("<xsl:output method=\"xhtml\" html-version=\"5\" omit-xml-declaration=\"yes\"/>",
            "<h:html xmlns:h=\"http://www.w3.org/1999/xhtml\"><h:body><h:p>x</h:p></h:body></h:html>");
        Assert.DoesNotContain("h:", s);
        Assert.Contains("<html xmlns=\"http://www.w3.org/1999/xhtml\">", s);
    }

    [Fact]
    public void Html5_WritesTheDoctypeAfterLeadingComments() =>
        Assert.Matches(@"^<!--c--><!DOCTYPE html><html>", Out("<xsl:output method=\"html\" html-version=\"5\"/>", "<xsl:comment>c</xsl:comment><html><body/></html>"));

    [Fact]
    public void HtmlVersion_InvalidValue_IsXTSE0020() =>
        Assert.Equal("XTSE0020", Code("<xsl:output method=\"html\" html-version=\"five\"/>", "<r/>"));

    [Fact]
    public void SuppressIndentation_KeepsTheContentOfTheNamedElementOnOneLine() =>
        Assert.Equal("<a>\n  <p>x<b>y</b></p>\n</a>", Out("<xsl:output indent=\"yes\" suppress-indentation=\"p\" omit-xml-declaration=\"yes\"/>", "<a><p>x<b>y</b></p></a>").Replace("\r\n", "\n"));

    // ---------------------------------------------------------------- parameter-document

    [Fact]
    public void ParameterDocument_SuppliesTheDefaults_AttributesWin()
    {
        const string ns = "http://www.w3.org/2010/xslt-xquery-serialization";
        string doc = $"<output:serialization-parameters xmlns:output=\"{ns}\"><output:method value=\"json\"/><output:indent value=\"no\"/></output:serialization-parameters>";
        string result = Out("<xsl:output parameter-document=\"params.xml\"/>", "<xsl:sequence select=\"map{'a':1}\"/>", setup: t =>
            t.DocumentResolver = uri => uri.EndsWith("params.xml", StringComparison.Ordinal) ? XdmTreeBuilder.Parse(doc).Root : null);
        Assert.Equal("{\"a\":1}", result);
        string overridden = Out("<xsl:output parameter-document=\"params.xml\" method=\"adaptive\"/>", "<xsl:sequence select=\"map{'a':1}\"/>", setup: t =>
            t.DocumentResolver = uri => uri.EndsWith("params.xml", StringComparison.Ordinal) ? XdmTreeBuilder.Parse(doc).Root : null);
        Assert.Equal("map{\"a\":1}", overridden);
    }

    [Fact]
    public void ParameterDocument_Missing_IsSEPM0017() =>
        Assert.Equal("SEPM0017", T.Code(Sheet("<xsl:output parameter-document=\"nowhere.xml\"/><xsl:template match=\"/\"><r/></xsl:template>"), options: V30()));

    // ---------------------------------------------------------------- current-output-uri

    [Fact]
    public void CurrentOutputUri_IsEmptyInTemporaryOutputState()
    {
        string s = Out("", "<xsl:variable name=\"v\"><xsl:value-of select=\"string(current-output-uri())\"/></xsl:variable><r a=\"{current-output-uri()}\" v=\"{$v}\"/>", setup: t => t.BaseOutputUri = new Uri("file:///out/main.xml"));
        Assert.Contains("a=\"file:///out/main.xml\"", s);
        Assert.Contains("v=\"\"", s);
    }

    [Fact]
    public void CurrentOutputUri_ChangesInsideResultDocument()
    {
        var results = new List<string>();
        T.Run(Sheet("<xsl:template match=\"/\"><xsl:result-document href=\"second.xml\"><o><xsl:value-of select=\"current-output-uri()\"/></o></xsl:result-document></xsl:template>"), setup: t =>
        {
            t.BaseOutputUri = new Uri("file:///out/main.xml");
            t.ResultDocumentHandler = (uri, r) => results.Add(r.Serialize());
        }, options: V30());
        Assert.Contains("file:///out/second.xml", Assert.Single(results));
    }

    // ---------------------------------------------------------------- XSLT 2.0 mode stays as it was

    [Fact]
    public void Xslt20_JsonMethod_IsRejected() =>
        Assert.Equal("XTSE1570", T.Code(T.Sheet("<xsl:output method=\"json\"/><xsl:template match=\"/\"><r/></xsl:template>"), options: V20));

    [Fact]
    public void Xslt20_BuildTreeAndJsonNodeOutputMethod_AreRejected()
    {
        Assert.Equal("XTSE0090", T.Code(T.Sheet("<xsl:output build-tree=\"no\"/><xsl:template match=\"/\"><r/></xsl:template>"), options: V20));
        Assert.Equal("XTSE0090", T.Code(T.Sheet("<xsl:output json-node-output-method=\"xml\"/><xsl:template match=\"/\"><r/></xsl:template>"), options: V20));
    }

    [Fact]
    public void Xslt20_HtmlVersionIsAcceptedButIgnored()
    {
        string s = T.Out(T.Sheet("<xsl:output method=\"html\" html-version=\"5\"/><xsl:template match=\"/\"><html><body/></html></xsl:template>"), options: V20);
        Assert.DoesNotContain("<!DOCTYPE", s);
    }

    [Fact]
    public void Xslt20_BooleanSpellingTrue_IsStillRejected() =>
        Assert.Equal("XTSE0020", T.Code(T.Sheet("<xsl:output indent=\"true\"/><xsl:template match=\"/\"><r/></xsl:template>"), options: V20));
}
