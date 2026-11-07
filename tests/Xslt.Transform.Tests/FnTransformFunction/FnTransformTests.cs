using Xslt.XPath.Security;

namespace Xslt.Transform.Tests.FnTransformFunction;

/// <summary>Fn:transform through the XSLT engine, stream-available, FODF1280.</summary>
public class FnTransformTests
{
    private static readonly XsltCompilerOptions V30 = new() { Security = SecurityPolicyBuilder.Legacy, ProcessorVersion = XsltProcessorVersion.Xslt30 };

    private static string Sheet(string body) =>
        $"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{T.XslNs}\" xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" exclude-result-prefixes=\"xs\">" +
        $"<xsl:template match=\"/\">{body}</xsl:template></xsl:stylesheet>";

    private static string Out(string body) => T.Out(Sheet(body), "<doc/>", options: V30);
    private static string? Code(string body) => T.Code(Sheet(body), "<doc/>", options: V30);

    // an XPath string literal holding a stylesheet; its quotes are the single quote, so the attribute quotes inside are doubled quotes of the XML text
    private const string Inner =
        "'&lt;xsl:stylesheet version=&quot;3.0&quot; xmlns:xsl=&quot;http://www.w3.org/1999/XSL/Transform&quot;>&lt;xsl:template match=&quot;/&quot;>&lt;r>&lt;xsl:value-of select=&quot;.&quot;/>&lt;/r>&lt;/xsl:template>&lt;/xsl:stylesheet>'";

    [Fact]
    public void Transform_StylesheetText_DeliversDocument() =>
        Assert.Equal("<out><r>x</r></out>",
            Out("<out><xsl:sequence select=\"transform(map{'stylesheet-text': " + Inner + ", 'source-node': parse-xml('&lt;a>x&lt;/a>')})?output\"/></out>"));

    [Fact]
    public void Transform_Serialized_IsAString() =>
        Assert.Equal("<out>true</out>",
            Out("<out><xsl:sequence select=\"transform(map{'stylesheet-text': " + Inner + ", 'source-node': parse-xml('&lt;a>x&lt;/a>'), 'delivery-format': 'serialized'})?output instance of xs:string\"/></out>"));

    [Fact]
    public void Transform_NoStylesheet_IsFOXT0002() =>
        Assert.Equal("FOXT0002", Code("<xsl:sequence select=\"transform(map{})\"/>"));

    [Fact]
    public void Transform_ExclusiveStylesheetOptions_IsFOXT0002() =>
        Assert.Equal("FOXT0002", Code("<xsl:sequence select=\"transform(map{'stylesheet-text': " + Inner + ", 'stylesheet-location': 'x.xsl'})\"/>"));

    [Fact]
    public void Transform_WrongOptionType_IsXPTY0004() =>
        Assert.Equal("XPTY0004", Code("<xsl:sequence select=\"transform(map{'stylesheet-text': " + Inner + ", 'xslt-version': '3.0'})\"/>"));

    [Fact]
    public void Transform_UnavailableProcessorProperty_IsFOXT0001() =>
        Assert.Equal("FOXT0001", Code("<xsl:sequence select=\"transform(map{'stylesheet-text': " + Inner + ", 'requested-properties': map{QName('http://www.w3.org/1999/XSL/Transform', 'vendor'): 'Nobody'}})\"/>"));

    [Fact]
    public void StreamAvailable_MissingFile_IsFalse() =>
        Assert.Equal("<out>false</out>", Out("<out><xsl:value-of select=\"stream-available('does-not-exist.xml')\"/></out>"));

    [Fact]
    public void CurrentOutputUri_InsideAnInlineFunctionBody_IsEmptyEvenThroughOtherFocusChanges() =>
        Assert.Equal("<out>true</out>",
            Out("<xsl:variable name=\"f\" select=\"function() { (1, 2) ! current-output-uri() }\"/><out><xsl:value-of select=\"empty($f())\"/></out>"));

    [Fact]
    public void ExtensionNamespaceThatIsReserved_IsXTSE0085() =>
        Assert.Equal("XTSE0085", T.Code(
            "<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"" + T.XslNs + "\" xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" extension-element-prefixes=\"xs\"><xsl:template match=\"/\"/></xsl:stylesheet>", "<doc/>", options: V30));

    [Fact]
    public void UnknownDecimalFormat_IsFODF1280() =>
        Assert.Equal("FODF1280", Code("<xsl:value-of select=\"format-number(1, '0', 'nosuch')\"/>"));
}
