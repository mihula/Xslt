using System.Text;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;
using Xslt.XPath.Security;

namespace Xslt.Transform.Tests.Functions;

public class XsltFunctionTests
{
    private const string XsAttrs = "xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" exclude-result-prefixes=\"xs\"";

    private static string Value(string select, string xml = "<doc/>", string attrs = "", Action<XsltTransformation>? setup = null) =>
        T.Out(T.Body($"<xsl:value-of select=\"{select}\"/>", attrs), xml, setup, new XsltCompilerOptions { ProcessorVersion = XsltProcessorVersion.Xslt20 });

    // ---------------------------------------------------------------- base-uri / static-base-uri / document-uri

    [Fact]
    public void StaticBaseUriIsTheStylesheetModule() =>
        Assert.Equal("file:///test/main.xsl", Value("static-base-uri()"));

    [Fact]
    public void XmlBaseOnTheStylesheetElementChangesTheStaticBaseUri() =>
        Assert.Equal("http://example.org/a/", Value("static-base-uri()", attrs: "xml:base=\"http://example.org/a/\""));

    [Fact]
    public void XmlBaseOnAnInstructionIsResolvedAgainstTheEnclosingBase() =>
        Assert.Equal("http://example.org/a/sub/",
            T.Out(T.Body("<xsl:if test=\"true()\" xml:base=\"sub/\"><xsl:value-of select=\"static-base-uri()\"/></xsl:if>", "xml:base=\"http://example.org/a/\"")));

    [Fact]
    public void BaseUriOfASourceElementFollowsXmlBase() =>
        Assert.Equal("http://x.org/a/ http://x.org/a/b/ http://x.org/c/",
            T.Out(T.Body("<xsl:value-of select=\"base-uri(/doc), base-uri(/doc/e), base-uri(/doc/f)\"/>"),
                "<doc xml:base=\"http://x.org/a/\"><e xml:base=\"b/\"/><f xml:base=\"/c/\"/></doc>"));

    [Fact]
    public void BaseUriOfAttributeAndTextIsTheParentsBase() =>
        Assert.Equal("http://x.org/a/ http://x.org/a/",
            T.Out(T.Body("<xsl:value-of select=\"base-uri(/doc/@k), base-uri(/doc/text())\"/>"), "<doc xml:base=\"http://x.org/a/\" k=\"v\">t</doc>"));

    [Fact]
    public void BaseUriOfASchemeThatDotNetMisreadsIsKept() =>
        Assert.Equal("d://tests/",
            T.Out(T.Body("<xsl:variable name=\"t\" xml:base=\"d://tests/\"><a/></xsl:variable><xsl:value-of select=\"base-uri($t)\"/>")));

    [Fact]
    public void TemporaryTreeHasTheBaseUriOfTheVariable() =>
        Assert.Equal("http://x.org/main/",
            T.Out(T.Body("<xsl:variable name=\"t\" xml:base=\"/main/\"><a/></xsl:variable><xsl:value-of select=\"base-uri($t)\"/>", "xml:base=\"http://x.org/\"")));

    [Fact]
    public void ElementConstructedInATemporaryTreeCanOverrideTheBase() =>
        Assert.Equal("http://x.org/main/",
            T.Out(T.Body("<xsl:variable name=\"t\" xml:base=\"/xxx/\"><e xml:base=\"/main/\"/></xsl:variable><xsl:value-of select=\"base-uri($t/e)\"/>", "xml:base=\"http://x.org/\"")));

    [Fact]
    public void TemporaryTreeHasNoDocumentUri() =>
        Assert.Equal("[]",
            T.Out(T.Body("<xsl:variable name=\"t\" xml:base=\"http://x.org/\"><a/></xsl:variable><xsl:value-of select=\"concat('[', document-uri($t), ']')\"/>")));

    [Fact]
    public void LoadedDocumentHasADocumentUri() =>
        Assert.Equal("file:///test/a.xml",
            Value("document-uri(document('a.xml'))", setup: t =>
                t.DocumentResolver = uri => XdmTreeBuilder.Load(new MemoryStream(Encoding.UTF8.GetBytes("<a/>")), uri).Root));

    [Fact]
    public void BaseUriOfNamespaceNodeIsEmpty() =>
        Assert.Equal("0", Value("count(base-uri(/doc/namespace::*[local-name() = 'xml']))", "<doc xml:base=\"http://x.org/\"/>"));

    [Fact]
    public void BaseUriWithoutContextItemIsAnError() =>
        Assert.Equal("XPDY0002", T.Code(T.Sheet("<xsl:template name=\"t\"><xsl:value-of select=\"base-uri()\"/></xsl:template>"), "<doc/>",
            t => { t.InitialContextItem = null; t.InitialTemplate = new QName("", "t"); }));

    // ---------------------------------------------------------------- system-property

    [Theory]
    [InlineData("xsl:version", "2.0")]
    [InlineData("xsl:product-name", "Xslt.Transform")]
    [InlineData("xsl:is-schema-aware", "no")]
    [InlineData("xsl:supports-serialization", "yes")]
    [InlineData("xsl:supports-backwards-compatibility", "yes")]
    [InlineData("xsl:xpath-version", "2.0")]
    [InlineData("xsl:xsd-version", "1.0")]
    [InlineData("xsl:Version", "")]
    [InlineData("xsl:unknown", "")]
    public void SystemProperty(string name, string expected) => Assert.Equal(expected, Value($"system-property('{name}')"));

    [Fact]
    public void SystemPropertyVendorsAreStrings() =>
        Assert.Equal("true true true", Value("(string-length(system-property('xsl:vendor')) gt 0) , (system-property('xsl:vendor-url') instance of xs:string), (system-property('xsl:product-version') castable as xs:decimal)", attrs: XsAttrs));

    [Fact]
    public void SystemPropertyWithoutPrefixIsEmpty() =>
        Assert.Equal("", T.Out(T.Body("<xsl:value-of select=\"system-property('version')\"/>", "xmlns=\"http://www.w3.org/1999/XSL/Transform\"")));

    [Fact]
    public void SystemPropertyAcceptsAnotherPrefixForTheXsltNamespace() =>
        Assert.Equal("2.0", Value("system-property('x:version')", attrs: "xmlns:x=\"http://www.w3.org/1999/XSL/Transform\""));

    [Fact]
    public void SystemPropertyAcceptsAnEqName() =>
        Assert.Equal("2.0", Value("system-property('Q{http://www.w3.org/1999/XSL/Transform}version')"));

    [Fact]
    public void SystemPropertyWithUndeclaredPrefixIsXTDE1390() =>
        Assert.Equal("XTDE1390", T.CodeOfBody("<xsl:value-of select=\"system-property('nope:version')\"/>"));

    [Fact]
    public void SystemPropertyWithInvalidNameIsXTDE1390() =>
        Assert.Equal("XTDE1390", T.CodeOfBody("<xsl:value-of select=\"system-property('1 2')\"/>"));

    // ---------------------------------------------------------------- generate-id

    [Fact]
    public void GenerateIdIsStableAndDistinguishesNodes() =>
        Assert.Equal("true true false",
            Value("generate-id(/doc/a) = generate-id(/doc/a), generate-id(/doc/a[1]) = generate-id(/doc/*[1]), generate-id(/doc/a) = generate-id(/doc/b)", "<doc><a/><b/></doc>"));

    [Fact]
    public void GenerateIdOfEmptySequenceIsEmptyString() => Assert.Equal("[]", Value("concat('[', generate-id(()), ']')"));

    [Fact]
    public void GenerateIdIsAnNcName() =>
        Assert.Equal("true", Value("generate-id(/doc) castable as xs:NCName", attrs: XsAttrs));

    [Fact]
    public void GenerateIdUsesTheContextItemByDefault() =>
        Assert.Equal("true", Value("generate-id() = generate-id(.)"));

    [Fact]
    public void GenerateIdDiffersAcrossDocuments() =>
        Assert.Equal("true", Value("generate-id(/doc) != generate-id(document('other.xml'))", setup: t =>
            t.DocumentResolver = _ => XdmTreeBuilder.Parse("<doc/>").Root));

    [Fact]
    public void GenerateIdOfAttributesAndNamespaceNodesDiffers() =>
        Assert.Equal("true", Value("count(distinct-values((generate-id(/doc), generate-id(/doc/@a), generate-id(/doc/namespace::p)))) = 3", "<doc xmlns:p=\"urn:p\" a=\"1\"/>"));

    [Fact]
    public void GenerateIdOfNonNodeIsATypeError() =>
        Assert.Equal("XPTY0004", T.CodeOfBody("<xsl:value-of select=\"generate-id(1)\"/>"));

    // ---------------------------------------------------------------- availability

    [Fact]
    public void ElementAvailableForImplementedInstructions() =>
        Assert.Equal("true true true false false false",
            Value("element-available('xsl:value-of'), element-available('xsl:analyze-string'), element-available('xsl:variable'), element-available('xsl:template'), element-available('xsl:nonsense'), element-available('value-of')"));

    [Fact]
    public void ElementAvailableWithAnotherPrefix() =>
        Assert.Equal("true", Value("element-available('x:choose')", attrs: "xmlns:x=\"http://www.w3.org/1999/XSL/Transform\""));

    [Fact]
    public void ElementAvailableWithInvalidNameIsXTDE1440() =>
        Assert.Equal("XTDE1440", T.CodeOfBody("<xsl:value-of select=\"element-available('nope:x')\"/>"));

    [Fact]
    public void FunctionAvailableForLibraryAndXsltFunctions() =>
        Assert.Equal("true true true true true false false",
            Value("function-available('concat'), function-available('fn:substring'), function-available('current'), function-available('document'), function-available('regex-group'), function-available('fn:nonsense'), function-available('xsl:current')", attrs: "xmlns:fn=\"http://www.w3.org/2005/xpath-functions\" exclude-result-prefixes=\"fn\""));  // XSLT 2.0: 'fn' is not predeclared, the stylesheet must bind it

    [Fact]
    public void FunctionAvailableChecksArity() =>
        Assert.Equal("true false true false",
            Value("function-available('substring', 2), function-available('substring', 1), function-available('document', 2), function-available('document', 3)"));

    [Fact]
    public void FunctionAvailableConstructorFunctions() =>
        Assert.Equal("true false",
            Value("function-available('xs:integer', 1), function-available('xs:integer', 2)", attrs: XsAttrs));

    [Fact]
    public void FunctionAvailableUsesTheNamespaceNotThePrefix() =>
        Assert.Equal("false true",
            Value("function-available('fn:implicit-timezone'), function-available('f:implicit-timezone')",
                attrs: "xmlns:fn=\"http://www.w3.org/2003/05/xpath-functions\" xmlns:f=\"http://www.w3.org/2005/xpath-functions\""));

    [Fact]
    public void FunctionAvailableWithInvalidNameIsXTDE1400() =>
        Assert.Equal("XTDE1400", T.CodeOfBody("<xsl:value-of select=\"function-available('nope:f')\"/>"));

    [Fact]
    public void TypeAvailableWithoutSchemaAwareness() =>
        Assert.Equal("true true true true false false false false",
            Value("type-available('xs:integer'), type-available('xs:string'), type-available('xs:untypedAtomic'), type-available('xs:anyType'), type-available('xs:int'), type-available('xs:NCName'), type-available('xs:unknown'), type-available('integer')", attrs: XsAttrs));

    [Fact]
    public void TypeAvailableWithInvalidNameIsXTDE1428() =>
        Assert.Equal("XTDE1428", T.CodeOfBody("<xsl:value-of select=\"type-available('nope:t')\"/>"));

    // ---------------------------------------------------------------- current-dateTime

    [Fact]
    public void CurrentDateTimeIsStableForTheWholeRun()
    {
        string xsl = T.Sheet(
            "<xsl:variable name=\"global\" select=\"current-dateTime()\"/>" +
            "<xsl:template match=\"/\"><xsl:variable name=\"a\" select=\"current-dateTime()\"/>" +
            "<xsl:variable name=\"busy\" select=\"count(for $i in 1 to 300000 return $i)\"/>" +
            "<xsl:for-each select=\"1 to 3\"><xsl:value-of select=\"$a = current-dateTime() and $a = $global and current-date() = xs:date($a) and current-time() = xs:time($a)\"/> </xsl:for-each>" +
            "<xsl:value-of select=\"$busy\"/></xsl:template>", XsAttrs);
        Assert.Equal("truetruetrue300000", T.Out(xsl));
    }

    // ---------------------------------------------------------------- unparsed entities

    [Fact]
    public void UnparsedEntityUriAndPublicIdAreReadFromTheDtd()
    {
        string dir = Path.Combine(Path.GetTempPath(), "xslt-entities-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Combine(dir, "ext.dtd"),
                "<!NOTATION gif SYSTEM \"gif\"><!ENTITY outer SYSTEM \"pics/outer.gif\" NDATA gif><!ENTITY both SYSTEM \"external.gif\" NDATA gif>");
            string xmlPath = Path.Combine(dir, "doc.xml");
            File.WriteAllText(xmlPath,
                "<?xml version=\"1.0\"?><!DOCTYPE doc SYSTEM \"ext.dtd\" [ <!NOTATION gif SYSTEM \"gif\"> " +
                "<!ENTITY inner PUBLIC \"-//Pub//Pic//EN\" \"../up.gif\" NDATA gif> <!ENTITY both SYSTEM \"internal.gif\" NDATA gif> ]><doc/>");
            string baseUri = new Uri(dir + Path.DirectorySeparatorChar).AbsoluteUri;
            string xsl = T.Body(
                "<xsl:value-of select=\"unparsed-entity-uri('inner'), unparsed-entity-public-id('inner'), unparsed-entity-uri('outer'), unparsed-entity-uri('both'), '[', unparsed-entity-uri('none'), ']', unparsed-entity-public-id('outer')\" separator=\"|\"/>");
            string result = T.Out(xsl, "<doc/>", t =>
            {
                t.Security.Dtd = DtdMode.ExternalSubset;   // the external DTD subset is only read on request
                t.InitialContextItem = XdmTreeBuilder.Load(new MemoryStream(File.ReadAllBytes(xmlPath)), new Uri(xmlPath).AbsoluteUri, new XdmTreeBuilderOptions { AllowDtd = true }).Root;
            });
            string parent = new Uri(new Uri(baseUri), "../up.gif").AbsoluteUri;
            Assert.Equal($"{parent}|-//Pub//Pic//EN|{baseUri}pics/outer.gif|{baseUri}internal.gif|[||]|", result);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void UnparsedEntityUriIsAnAnyUri() =>
        Assert.Equal("true", Value("unparsed-entity-uri('x') instance of xs:anyURI", attrs: XsAttrs));

    [Fact]
    public void UnparsedEntityUriWithoutContextItemIsAnError() =>
        Assert.Equal("XTDE1370", T.Code(T.Sheet("<xsl:template name=\"t\"><xsl:value-of select=\"unparsed-entity-uri('x')\"/></xsl:template>"), "<doc/>",
            t => { t.InitialContextItem = null; t.InitialTemplate = new QName("", "t"); }));

    // ---------------------------------------------------------------- unparsed-text

    private static Action<XsltTransformation> Texts(Dictionary<string, string> texts, List<Uri>? requested = null) => t =>
        t.UnparsedTextResolver = uri =>
        {
            requested?.Add(uri);
            return texts.TryGetValue(uri.AbsoluteUri, out var s) ? new StringReader(s) : throw new FileNotFoundException(uri.ToString());
        };

    [Fact]
    public void UnparsedTextReadsTheResourceRelativeToTheStylesheet() =>
        Assert.Equal("hello", Value("unparsed-text('t.txt')", setup: Texts(new() { ["file:///test/t.txt"] = "hello" })));

    [Fact]
    public void UnparsedTextOfEmptySequenceIsEmpty() =>
        Assert.Equal("0", Value("count(unparsed-text(()))", setup: Texts([])));

    [Fact]
    public void UnparsedTextWithEncodingArgumentIsAccepted() =>
        Assert.Equal("hello", Value("unparsed-text('t.txt', 'utf-8')", setup: Texts(new() { ["file:///test/t.txt"] = "hello" })));

    [Fact]
    public void UnparsedTextIsDeterministicWithinARun()
    {
        var requested = new List<Uri>();
        Assert.Equal("true", Value("unparsed-text('t.txt') = unparsed-text('t.txt')", setup: Texts(new() { ["file:///test/t.txt"] = "x" }, requested)));
        Assert.Single(requested);
    }

    [Fact]
    public void UnparsedTextOfMissingResourceIsFOUT1170() =>
        Assert.Equal("FOUT1170", T.Code(T.Body("<xsl:value-of select=\"unparsed-text('missing.txt')\"/>"), "<doc/>", Texts([])));

    [Fact]
    public void UnparsedTextWithFragmentIsFOUT1170() =>
        Assert.Equal("FOUT1170", T.Code(T.Body("<xsl:value-of select=\"unparsed-text('t.txt#frag')\"/>"), "<doc/>", Texts(new() { ["file:///test/t.txt"] = "x" })));

    [Fact]
    public void UnparsedTextWithUnknownEncodingIsFOUT1190() =>
        Assert.Equal("FOUT1190", T.Code(T.Body("<xsl:value-of select=\"unparsed-text('t.txt', 'no-such-encoding')\"/>"), "<doc/>", Texts(new() { ["file:///test/t.txt"] = "x" })));

    [Fact]
    public void UnparsedTextWithInvalidXmlCharactersIsFOUT1190() =>
        Assert.Equal("FOUT1190", T.Code(T.Body("<xsl:value-of select=\"unparsed-text('t.txt')\"/>"), "<doc/>", Texts(new() { ["file:///test/t.txt"] = "a\u0001b" })));

    [Fact]
    public void UnparsedTextAvailable() =>
        Assert.Equal("true false false false",
            Value("unparsed-text-available('t.txt'), unparsed-text-available('missing.txt'), unparsed-text-available('t.txt', 'no-such-encoding'), unparsed-text-available(())",
                setup: Texts(new() { ["file:///test/t.txt"] = "x" })));

    [Fact]
    public void UnparsedTextReadsFilesFromDiskWithEncodingAndByteOrderMark()
    {
        string dir = Path.Combine(Path.GetTempPath(), "xslt-unparsed-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllBytes(Path.Combine(dir, "latin.txt"), Encoding.Latin1.GetBytes("K\u00fcche"));
            File.WriteAllBytes(Path.Combine(dir, "u16.txt"), Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes("K\u00fcche")).ToArray());
            File.WriteAllBytes(Path.Combine(dir, "u8.txt"), Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes("K\u00fcche")).ToArray());
            string baseUri = new Uri(dir + Path.DirectorySeparatorChar).AbsoluteUri;
            var options = new XsltCompilerOptions();
            options.Security.AllowedDirectories.Add(dir);
            string abs = T.Out(T.Body($"<xsl:value-of select=\"unparsed-text('{baseUri}latin.txt', 'iso-8859-1'), unparsed-text('{baseUri}u16.txt'), unparsed-text('{baseUri}u8.txt')\"/>"), options: options);
            Assert.Equal("K\u00fcche K\u00fcche K\u00fcche", abs);
            Assert.Equal("FOUT1190", T.Code(T.Body($"<xsl:value-of select=\"unparsed-text('{baseUri}latin.txt')\"/>"), options: options));
        }
        finally { Directory.Delete(dir, true); }
    }
}
