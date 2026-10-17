using System.Text;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;
using Xslt.XPath;

namespace Xslt.Transform.Tests.Compilation;

public class LoadingTests
{
    // ---------------------------------------------------------------- document element forms

    [Fact]
    public void XslTransformIsASynonymForXslStylesheet() =>
        Assert.Equal("ok", T.Out($"<xsl:transform version=\"2.0\" xmlns:xsl=\"{T.XslNs}\"><xsl:template match=\"/\">ok</xsl:template></xsl:transform>"));

    [Fact]
    public void SimplifiedStylesheet_LiteralResultElementWithXslVersion() =>
        Assert.Equal("<out n=\"1\">x</out>", T.Out($"<out xsl:version=\"2.0\" xmlns:xsl=\"{T.XslNs}\" n=\"{{count(/doc)}}\">x</out>"));

    [Fact]
    public void SimplifiedStylesheet_CanUseInstructions() =>
        Assert.Equal("<ul><li>a</li><li>b</li></ul>", T.Out(
            $"<ul xsl:version=\"2.0\" xmlns:xsl=\"{T.XslNs}\"><xsl:for-each select=\"/doc/i\"><li><xsl:value-of select=\".\"/></li></xsl:for-each></ul>",
            "<doc><i>a</i><i>b</i></doc>"));

    [Fact]
    public void NonXsltRootWithoutXslVersion_IsXTSE0150() =>
        Assert.Equal("XTSE0150", T.Code("<out/>"));

    [Fact]
    public void MissingVersion_IsXTSE0010() =>
        Assert.Equal("XTSE0010", T.Code($"<xsl:stylesheet xmlns:xsl=\"{T.XslNs}\"/>"));

    [Fact]
    public void WrongXslRoot_IsXTSE0010() =>
        Assert.Equal("XTSE0010", T.Code($"<xsl:template version=\"2.0\" xmlns:xsl=\"{T.XslNs}\"/>"));

    [Fact]
    public void NotWellFormed_IsXTSE0010() => Assert.Equal("XTSE0010", T.Code("<a><b></a>"));

    [Fact]
    public void TopLevel_NoNamespaceElement_IsXTSE0130() =>
        Assert.Equal("XTSE0130", T.Code(T.Sheet("<data/>")));

    [Fact]
    public void TopLevel_ForeignNamespaceElementIsIgnored() =>
        Assert.Equal("ok", T.Out(T.Sheet("<d:data xmlns:d=\"urn:d\"/><xsl:template match=\"/\">ok</xsl:template>")));

    [Fact]
    public void TopLevel_UnknownXslElement_IsXTSE0010() =>
        Assert.Equal("XTSE0010", T.Code(T.Sheet("<xsl:bogus/>")));

    [Fact]
    public void Template_NeedsMatchOrName() =>
        Assert.Equal("XTSE0500", T.Code(T.Sheet("<xsl:template/>")));

    [Fact]
    public void Template_ModeWithoutMatch_IsXTSE0500() =>
        Assert.Equal("XTSE0500", T.Code(T.Sheet("<xsl:template name=\"n\" mode=\"m\"/>")));

    [Fact]
    public void Template_DuplicateName_IsXTSE0660() =>
        Assert.Equal("XTSE0660", T.Code(T.Sheet("<xsl:template name=\"n\"/><xsl:template name=\"n\"/>")));

    [Fact]
    public void Template_InvalidPriority_IsXTSE0530() =>
        Assert.Equal("XTSE0530", T.Code(T.Sheet("<xsl:template match=\"a\" priority=\"high\"/>")));

    [Theory]
    [InlineData("1 + 1")]
    [InlineData(".")]
    [InlineData("a|")]
    public void Template_InvalidPattern(string pattern)
    {
        string? code = T.Code(T.Sheet($"<xsl:template match=\"{pattern}\"/>"), options: new XsltCompilerOptions { ProcessorVersion = XsltProcessorVersion.Xslt20 });
        Assert.True(code is "XTSE0340" or "XPST0003", code);
    }

    [Fact]
    public void XPathUnboundPrefix_IsXPST0081() =>
        Assert.Equal("XPST0081", T.CodeOfBody("<xsl:value-of select=\"nope:x\"/>"));

    [Fact]
    public void XPathUnknownFunction_IsXPST0017() =>
        Assert.Equal("XPST0017", T.CodeOfBody("<xsl:value-of select=\"nope()\"/>"));

    [Fact]
    public void XPathDynamicError_KeepsItsOwnCode() =>
        Assert.Equal("FOAR0001", T.CodeOfBody("<xsl:value-of select=\"1 idiv 0\"/>"));

    [Fact]
    public void XPathMissingContextItem_IsXPDY0002()
    {
        var tr = T.Compile(T.Sheet("<xsl:template name=\"t\"><xsl:value-of select=\".\"/></xsl:template>")).CreateTransformation();
        tr.InitialTemplate = new QName("", "t");
        Assert.Equal("XPDY0002", Assert.Throws<XsltDynamicException>(() => tr.Transform()).ErrorCode);
    }

    [Fact]
    public void ErrorsAreXPathErrorExceptions()
    {
        Assert.IsAssignableFrom<XPathErrorException>(Assert.Throws<XsltStaticException>(() => T.Compile("<a>")));
        Assert.IsAssignableFrom<XPathErrorException>(Assert.Throws<XsltDynamicException>(() => T.Run(T.Body("<xsl:message terminate=\"yes\"/>"))));
    }

    [Fact]
    public void CurrentFunction_WithoutCurrentItem_IsXTDE1360() =>
        Assert.Equal("XTDE1360", T.Code(
            T.Sheet("<xsl:variable name=\"v\" select=\"current()\"/><xsl:template name=\"t\"><xsl:value-of select=\"$v\"/></xsl:template>"),
            setup: t => { t.InitialContextItem = null; t.InitialTemplate = new QName("", "t"); }));

    // ---------------------------------------------------------------- xsl:include / xsl:import / xml:base

    private static readonly Dictionary<string, string> Files = new()
    {
        ["file:///test/inc.xsl"] = T.Sheet("<xsl:template match=\"b\">B-from-include</xsl:template><xsl:variable name=\"v\" select=\"'inc-var'\"/>"),
        ["file:///test/sub/inc2.xsl"] = T.Sheet("<xsl:include href=\"../inc.xsl\"/>"),
        ["file:///test/imp.xsl"] = T.Sheet("<xsl:template match=\"b\">B-from-import</xsl:template><xsl:template match=\"c\">C-from-import</xsl:template>"),
        ["file:///other/base/inc.xsl"] = T.Sheet("<xsl:template match=\"b\">B-from-xmlbase</xsl:template>"),
        ["file:///test/loop1.xsl"] = T.Sheet("<xsl:include href=\"loop2.xsl\"/>"),
        ["file:///test/loop2.xsl"] = T.Sheet("<xsl:include href=\"loop1.xsl\"/>"),
        ["file:///test/iloop1.xsl"] = T.Sheet("<xsl:import href=\"iloop2.xsl\"/>"),
        ["file:///test/iloop2.xsl"] = T.Sheet("<xsl:import href=\"iloop1.xsl\"/>"),
    };

    private const string Doc = "<doc><b/><c/></doc>";

    [Fact]
    public void Include_InlinesDeclarations() =>
        Assert.Equal("B-from-include", T.Out(T.Sheet("<xsl:include href=\"inc.xsl\"/><xsl:template match=\"/\"><xsl:apply-templates select=\"/doc/b\"/></xsl:template>"), Doc, options: T.Resolver(Files)));

    [Fact]
    public void Include_GlobalVariablesAreVisible() =>
        Assert.Equal("inc-var", T.Out(T.Sheet("<xsl:include href=\"inc.xsl\"/><xsl:template match=\"/\"><xsl:value-of select=\"$v\"/></xsl:template>"), Doc, options: T.Resolver(Files)));

    [Fact]
    public void Include_RelativeHrefIsResolvedAgainstTheIncludingModule() =>
        Assert.Equal("B-from-include", T.Out(T.Sheet("<xsl:include href=\"sub/inc2.xsl\"/><xsl:template match=\"/\"><xsl:apply-templates select=\"/doc/b\"/></xsl:template>"), Doc, options: T.Resolver(Files)));

    [Fact]
    public void Include_SamePrecedenceLaterDeclarationWins()
    {
        // The include is at the position of the template of the same priority: the later one in stylesheet order wins.
        Assert.Equal("B-from-include", T.Out(T.Sheet("<xsl:template match=\"b\">main</xsl:template><xsl:include href=\"inc.xsl\"/><xsl:template match=\"/\"><xsl:apply-templates select=\"/doc/b\"/></xsl:template>"), Doc, options: T.Resolver(Files)));
        Assert.Equal("main", T.Out(T.Sheet("<xsl:include href=\"inc.xsl\"/><xsl:template match=\"b\">main</xsl:template><xsl:template match=\"/\"><xsl:apply-templates select=\"/doc/b\"/></xsl:template>"), Doc, options: T.Resolver(Files)));
    }

    [Fact]
    public void Import_ImportedRulesHaveLowerPrecedence() =>
        Assert.Equal("main|C-from-import", T.Out(T.Sheet(
            "<xsl:import href=\"imp.xsl\"/><xsl:template match=\"b\">main</xsl:template>" +
            "<xsl:template match=\"/\"><xsl:apply-templates select=\"/doc/b\"/>|<xsl:apply-templates select=\"/doc/c\"/></xsl:template>"), Doc, options: T.Resolver(Files)));

    [Fact]
    public void Import_AfterOtherDeclarations_IsXTSE0200()
    {
        // XSLT 2.0 rule; XSLT 3.0 mode lets xsl:import appear anywhere (S1, W3C tests static-021 and use-when-0137).
        var options = T.Resolver(Files);
        options.ProcessorVersion = XsltProcessorVersion.Xslt20;
        Assert.Equal("XTSE0200", T.Code(T.Sheet("<xsl:variable name=\"x\" select=\"1\"/><xsl:import href=\"imp.xsl\"/>"), options: options));
    }

    [Fact]
    public void Include_Circular_IsXTSE0180() =>
        Assert.Equal("XTSE0180", T.Code(T.Sheet("<xsl:include href=\"loop1.xsl\"/>"), options: T.Resolver(Files)));

    [Fact]
    public void Import_Circular_IsXTSE0210() =>
        Assert.Equal("XTSE0210", T.Code(T.Sheet("<xsl:import href=\"iloop1.xsl\"/>"), options: T.Resolver(Files)));

    [Fact]
    public void Include_Missing_IsXTSE0165() =>
        Assert.Equal("XTSE0165", T.Code(T.Sheet("<xsl:include href=\"nothing.xsl\"/>"), options: T.Resolver(Files)));

    [Fact]
    public void Include_WithoutHref_IsXTSE0010() =>
        Assert.Equal("XTSE0010", T.Code(T.Sheet("<xsl:include/>"), options: T.Resolver(Files)));

    [Fact]
    public void XmlBase_ChangesTheBaseOfIncludeHref() =>
        Assert.Equal("B-from-xmlbase", T.Out(T.Sheet("<xsl:include href=\"inc.xsl\" xml:base=\"file:///other/base/\"/><xsl:template match=\"/\"><xsl:apply-templates select=\"/doc/b\"/></xsl:template>"), Doc, options: T.Resolver(Files)));

    [Fact]
    public void XmlBase_IsTheStaticBaseUriOfXPathExpressions()
    {
        string xsl = T.Sheet("<xsl:template match=\"/\"><xsl:value-of select=\"static-base-uri()\"/>|<a xml:base=\"file:///x/y/\"><xsl:value-of select=\"static-base-uri()\"/></a></xsl:template>");
        Assert.Equal("file:///test/main.xsl|<a xml:base=\"file:///x/y/\">file:///x/y/</a>", T.Out(xsl));
    }

    [Fact]
    public void ModuleLoading_FileSystemByDefault()
    {
        string dir = Path.Combine(Path.GetTempPath(), "xslt-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Combine(dir, "lib.xsl"), T.Sheet("<xsl:template match=\"/\">from-disk</xsl:template>"));
            string main = T.Sheet("<xsl:include href=\"lib.xsl\"/>");
            var exe = new XsltCompiler().Compile(new Uri(Path.Combine(dir, "main.xsl")), new MemoryStream(Encoding.UTF8.GetBytes(main)));
            var t = exe.CreateTransformation();
            t.InitialContextItem = XdmTreeBuilder.Parse("<d/>").Root;
            var r = t.Transform();
            Assert.Equal("from-disk", r.Serialize(r.Serialization with { OmitXmlDeclaration = true }));
        }
        finally { Directory.Delete(dir, true); }
    }

    // ---------------------------------------------------------------- strip-space / preserve-space

    private const string Spaces = "<doc>\n <a> </a>\n <b>  x  </b>\n <c xml:space=\"preserve\"> </c>\n</doc>";

    [Fact]
    public void SourceWhitespace_IsKeptByDefault() =>
        Assert.Equal("4|1", T.Out(T.Sheet(
            "<xsl:template match=\"/\"><xsl:value-of select=\"count(/doc/text()), count(/doc/a/text())\" separator=\"|\"/></xsl:template>"), Spaces));

    [Fact]
    public void StripSpace_RemovesWhitespaceOnlyTextNodes() =>
        Assert.Equal("0|0|1", T.Out(T.Sheet(
            "<xsl:strip-space elements=\"*\"/><xsl:template match=\"/\"><xsl:value-of select=\"count(/doc/text()), count(/doc/a/text()), count(/doc/b/text())\" separator=\"|\"/></xsl:template>"), Spaces));

    [Fact]
    public void StripSpace_DoesNotTouchTextWithContent() =>
        Assert.Equal("  x  ", T.Out(T.Sheet(
            "<xsl:strip-space elements=\"*\"/><xsl:template match=\"/\"><xsl:value-of select=\"/doc/b\"/></xsl:template>"), Spaces));

    [Fact]
    public void PreserveSpace_OverridesStripSpaceByPriority() =>
        Assert.Equal("0|1", T.Out(T.Sheet(
            "<xsl:strip-space elements=\"*\"/><xsl:preserve-space elements=\"a\"/>" +
            "<xsl:template match=\"/\"><xsl:value-of select=\"count(/doc/text()), count(/doc/a/text())\" separator=\"|\"/></xsl:template>"), Spaces));

    [Fact]
    public void StripSpace_ByName()
    {
        const string xsl = "<xsl:strip-space elements=\"a\"/><xsl:template match=\"/\"><xsl:value-of select=\"count(/doc/text()), count(/doc/a/text())\" separator=\"|\"/></xsl:template>";
        Assert.Equal("4|0", T.Out(T.Sheet(xsl), Spaces));
    }

    [Fact]
    public void StripSpace_HonoursXmlSpacePreserveOfTheSource() =>
        // W3C strip-space-022: whitespace under xml:space="preserve" is kept; xml:space="default" restores stripping.
        Assert.Equal("1|0", T.Out(T.Sheet(
            "<xsl:strip-space elements=\"*\"/><xsl:template match=\"/\"><xsl:value-of select=\"count(/doc/c/text()), count(/doc/c/d/text())\" separator=\"|\"/></xsl:template>"),
            "<doc><c xml:space=\"preserve\"> <d xml:space=\"default\"> </d></c></doc>"));

    [Fact]
    public void StripSpace_InitialContextNodeMapsToTheStrippedCopy() =>
        Assert.Equal("b", T.Out(T.Sheet(
            "<xsl:strip-space elements=\"*\"/><xsl:template match=\"/\"/><xsl:template match=\"doc\"><xsl:value-of select=\"name(*[2])\"/></xsl:template>"), Spaces,
            setup: t => t.InitialContextItem = ((XdmNode)t.InitialContextItem!).Children.First(c => c.Kind == NodeKind.Element)));

    [Fact]
    public void StripSpace_AppliesToDocumentsFromTheResolver()
    {
        string xsl = T.Sheet("<xsl:strip-space elements=\"*\"/><xsl:template match=\"/\"><xsl:value-of select=\"count(doc('urn:other')/o/text())\"/></xsl:template>");
        string r = T.Out(xsl, setup: t => t.DocumentResolver = uri => uri == "urn:other" ? XdmTreeBuilder.Parse("<o>\n <p/>\n</o>").Root : null);
        Assert.Equal("0", r);
    }

    // ---------------------------------------------------------------- xsl:output

    [Fact]
    public void Output_DefaultSerializationHasAnXmlDeclaration()
    {
        var r = T.Run(T.Body("<a/>"));
        Assert.Equal("<?xml version=\"1.0\" encoding=\"UTF-8\"?><a/>", r.Serialize());
    }

    [Fact]
    public void Output_OmitXmlDeclaration() =>
        Assert.Equal("<a/>", T.Run(T.Sheet("<xsl:output omit-xml-declaration=\"yes\"/><xsl:template match=\"/\"><a/></xsl:template>")).Serialize());

    [Fact]
    public void Output_MethodText() =>
        Assert.Equal("a&b", T.Run(T.Sheet("<xsl:output method=\"text\"/><xsl:template match=\"/\"><x>a&amp;<y>b</y></x></xsl:template>")).Serialize());

    [Fact]
    public void Output_ParametersAreExposedOnTheResult()
    {
        var r = T.Run(T.Sheet("<xsl:output method=\"xml\" encoding=\"ISO-8859-1\" standalone=\"yes\" indent=\"yes\"/><xsl:template match=\"/\"><a/></xsl:template>"));
        Assert.Equal("xml", r.Serialization.Method);
        Assert.Equal("ISO-8859-1", r.Serialization.Encoding);
        Assert.Equal("yes", r.Serialization.Standalone);
        Assert.True(r.Serialization.Indent);
        Assert.Equal("<?xml version=\"1.0\" encoding=\"ISO-8859-1\" standalone=\"yes\"?>\n<a/>", r.Serialize());
    }

    [Fact]
    public void Output_DeclarationsOfOneDefinitionAreMerged() =>
        Assert.Equal("<a/>", T.Run(T.Sheet("<xsl:output omit-xml-declaration=\"yes\"/><xsl:output method=\"xml\"/><xsl:template match=\"/\"><a/></xsl:template>")).Serialize());

    [Fact]
    public void Output_ConflictingValuesOfTheSamePrecedenceAreXTSE1560() =>
        Assert.Equal("XTSE1560", T.Code(T.Sheet("<xsl:output omit-xml-declaration=\"no\" method=\"xml\"/><xsl:output omit-xml-declaration=\"yes\"/><xsl:template match=\"/\"><a/></xsl:template>")));
}
