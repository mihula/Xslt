using Xslt.XPath.Xdm;

namespace Xslt.Transform.Tests.S8e;

/// <summary>S8e: error codes and behaviours of XSLT 3.0 mode found through the W3C error, static, mode, namespace and result-document sets.</summary>
public class S8eTests
{
    private static readonly XsltCompilerOptions V30 = new() { ProcessorVersion = XsltProcessorVersion.Xslt30 };
    private static readonly XsltCompilerOptions V20 = new() { ProcessorVersion = XsltProcessorVersion.Xslt20 };

    private static string Sheet(string decls, string version = "3.0") =>
        $"<xsl:stylesheet version=\"{version}\" xmlns:xsl=\"{T.XslNs}\" xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" xmlns:f=\"urn:f\" xmlns:exsl=\"http://exslt.org/common\" exclude-result-prefixes=\"#all\">{decls}</xsl:stylesheet>";

    private static string? Code(string decls, string version = "3.0", XsltCompilerOptions? options = null, string xml = "<doc/>") =>
        T.Code(Sheet(decls, version), xml, options: options ?? V30);

    private static string Out(string decls, string xml = "<doc/>") => T.Out(Sheet(decls), xml, options: V30);

    [Fact]
    public void StripAndPreserveSameNameTest_IsXTSE0270_In30() =>
        Assert.Equal("XTSE0270", Code("<xsl:strip-space elements=\"doc\"/><xsl:preserve-space elements=\"doc\"/><xsl:template match=\"/\"/>"));

    [Fact]
    public void ParameterWithoutDefault_AndRequiredType_IsXTDE0700_In30_AndXTDE0610_In20()
    {
        const string decls = "<xsl:template match=\"/\"><xsl:apply-templates select=\"doc\"/></xsl:template><xsl:template match=\"doc\"><xsl:param name=\"p\" as=\"xs:integer\"/>x</xsl:template>";
        Assert.Equal("XTDE0700", Code(decls));
        Assert.Equal("XTDE0610", Code(decls, "2.0", V20));
    }

    [Fact]
    public void FunctionArgumentTypeError_IsXPTY0004_In30_AndXTTE0790_In20()
    {
        const string decls = "<xsl:function name=\"f:g\"><xsl:param name=\"x\" as=\"xs:date\"/><xsl:sequence select=\"$x\"/></xsl:function><xsl:template match=\"/\"><xsl:sequence select=\"f:g(2)\"/></xsl:template>";
        Assert.Equal("XPTY0004", Code(decls));
        Assert.Equal("XTTE0790", Code(decls, "2.0", V20));
    }

    [Fact]
    public void CurrentGroup_OutsideGrouping_IsXTDE1061_In30() =>
        Assert.Equal("XTDE1061", Code("<xsl:template match=\"/\"><xsl:value-of select=\"current-group()\"/></xsl:template>"));

    [Fact]
    public void CurrentGroupingKey_OutsideGrouping_IsXTDE1071_In30() =>
        Assert.Equal("XTDE1071", Code("<xsl:template match=\"/\"><xsl:value-of select=\"current-grouping-key()\"/></xsl:template>"));

    [Fact]
    public void DynamicCallOfCurrent_IsXTDE1360() =>
        Assert.Equal("XTDE1360", Code("<xsl:variable name=\"f\" select=\"current#0\"/><xsl:template match=\"/\"><xsl:sequence select=\"$f()\"/></xsl:template>"));

    [Fact]
    public void FormatNumberWithUnknownDecimalFormat_IsFODF1280_In30() =>
        Assert.Equal("FODF1280", Code("<xsl:template match=\"/\"><xsl:value-of select=\"format-number(1, '0', 'nope')\"/></xsl:template>"));

    [Fact]
    public void DocumentWithRelativeUriAndNoBase_IsXTDE1162()
    {
        var code = Code("<xsl:variable name=\"t\" as=\"text()\"><xsl:value-of select=\"'abcd.xml'\"/></xsl:variable><xsl:template match=\"/\"><xsl:copy-of select=\"document($t)\"/></xsl:template>");
        Assert.Equal("XTDE1162", code);
    }

    [Fact]
    public void MergeSourcesWithTheSameName_AreXTSE3190() =>
        Assert.Equal("XTSE3190", Code("<xsl:template match=\"/\"><xsl:merge><xsl:merge-source name=\"a\" select=\"1 to 3\"><xsl:merge-key select=\".\"/></xsl:merge-source>" +
            "<xsl:merge-source name=\"a\" select=\"1 to 3\"><xsl:merge-key select=\".\"/></xsl:merge-source><xsl:merge-action>x</xsl:merge-action></xsl:merge></xsl:template>"));

    [Fact]
    public void ValidationStrict_IsXTSE1660_EvenWhenAttributeNameIsMissing() =>
        Assert.Equal("XTSE1660", Code("<xsl:template match=\"/\"><xsl:element validation=\"strict\"><x/></xsl:element></xsl:template>"));

    [Fact]
    public void ValidationLax_IsAccepted_In30() =>
        Assert.Equal("<elem>2.2</elem>", Out("<xsl:template match=\"/\"><xsl:element name=\"elem\" validation=\"lax\">2.2</xsl:element></xsl:template>"));

    [Fact]
    public void ExslNodeSet_IsAvailable_In30() =>
        Assert.Equal("3", Out("<xsl:template match=\"/\"><xsl:variable name=\"t\"><a/><a/><a/></xsl:variable><xsl:value-of select=\"count(exsl:node-set($t)/a)\"/></xsl:template>"));

    [Fact]
    public void ParseXml_IsAvailable_InStaticVariables() =>
        Assert.Equal("3", Out("<xsl:variable name=\"t\" static=\"yes\" select=\"parse-xml('&lt;d>&lt;e/>&lt;e/>&lt;e/>&lt;/d>')\"/><xsl:template match=\"/\"><xsl:value-of select=\"count($t//e)\"/></xsl:template>"));

    [Fact]
    public void GlobalVariable_IsOutOfScopeInItsOwnDeclaration() =>
        Assert.Equal("XPST0008", Code("<xsl:variable name=\"v\" select=\"function() { $v }\"/><xsl:template match=\"/\"/>"));

    [Fact]
    public void TextOnlyCopy_DoesNotCopyNamespaceNodes_In30() =>
        Assert.Equal("<out><s/></out>", Out(
            "<xsl:mode name=\"s\" on-no-match=\"text-only-copy\"/><xsl:variable name=\"n\" as=\"namespace-node()\"><xsl:namespace name=\"a\">urn:a</xsl:namespace></xsl:variable>" +
            "<xsl:template match=\"/\"><out><s><xsl:apply-templates select=\"$n\" mode=\"s\"/></s></out></xsl:template>"));

    [Fact]
    public void ElementAvailable_IsTrueForEveryXsltElement_In30() =>
        Assert.Equal("true true true", Out("<xsl:template match=\"/\"><xsl:value-of select=\"element-available('xsl:stylesheet'), element-available('xsl:when'), element-available('xsl:with-param')\"/></xsl:template>"));

    [Fact]
    public void AvailableSystemProperties_IsAvailableInStaticContext() =>
        Assert.Equal("true", Out("<xsl:variable name=\"p\" static=\"yes\" select=\"exists(available-system-properties())\"/><xsl:template match=\"/\"><xsl:value-of select=\"$p\"/></xsl:template>"));

    [Fact]
    public void InheritNamespacesNo_UndeclaresTheDefaultNamespaceOnChildren() =>
        Assert.Equal("<d xmlns=\"urn:x\"><x:s xmlns:x=\"urn:x\" xmlns=\"\"><e/></x:s></d>",
            T.Out(Sheet("<xsl:template match=\"/\"><xsl:element name=\"d\" namespace=\"urn:x\" inherit-namespaces=\"no\"><x:s xmlns:x=\"urn:x\"><e/></x:s></xsl:element></xsl:template>")
                .Replace("xmlns:f=", "xmlns:x=\"urn:x\" xmlns:f="), options: V30));

    [Fact]
    public void CurrentOutputUri_IsEmptyInsideADynamicallyCalledInlineFunction_EvenWithAFocusChange() =>
        Assert.Equal("true", T.Out(Sheet("<xsl:variable name=\"f\" select=\"function() { (1) ! empty(current-output-uri()) }\"/><xsl:template match=\"/\"><xsl:value-of select=\"$f()\"/></xsl:template>"),
            options: V30, setup: t => t.BaseOutputUri = new Uri("file:///test/out.xml")));

    [Fact]
    public void InheritNamespacesNo_InsideAttributeVariableAndSequenceConstructors_DoesNotLeakTheMarker()
    {
        const string element = "<xsl:element name=\"d\" namespace=\"urn:x\" inherit-namespaces=\"no\"><e/></xsl:element>";
        Assert.Equal("1", Out($"<xsl:template match=\"/\"><xsl:variable name=\"v\" as=\"element()\">{element}</xsl:variable><xsl:value-of select=\"count($v/namespace::*[not(name() = 'xml')])\"/></xsl:template>"));
        Assert.Equal("<out a=\"\"/>", Out($"<xsl:template match=\"/\"><out><xsl:attribute name=\"a\">{element}</xsl:attribute></out></xsl:template>"));
        var adaptive = Out($"<xsl:output method=\"adaptive\"/><xsl:template match=\"/\">{element}</xsl:template>");
        Assert.DoesNotContain("no-inherit", adaptive);
    }

    [Fact]
    public void WarningOnNoMatch_ReportsAWarning_AndNothingWithoutTheAttribute()
    {
        var warnings = new List<string>();
        const string body = "<xsl:template match=\"/\"><xsl:apply-templates select=\"doc\" mode=\"m\"/></xsl:template>";
        T.Run(Sheet("<xsl:mode name=\"m\" warning-on-no-match=\"yes\"/>" + body.Replace("</xsl:template>", "") + "</xsl:template>"), "<doc/>", t => t.WarningHandler = warnings.Add, V30);
        Assert.Single(warnings);
        warnings.Clear();
        T.Run(Sheet("<xsl:mode name=\"m\"/>" + body), "<doc/>", t => t.WarningHandler = warnings.Add, V30);
        Assert.Empty(warnings);
    }

    [Fact]
    public void WarningOnMultipleMatch_ReportsAWarning_ForAmbiguousRules()
    {
        var warnings = new List<string>();
        T.Run(Sheet("<xsl:template match=\"/\"><xsl:apply-templates select=\"doc\"/></xsl:template><xsl:template match=\"doc\">a</xsl:template><xsl:template match=\"doc\">b</xsl:template>"),
            "<doc/>", t => t.WarningHandler = warnings.Add, V30);
        Assert.NotEmpty(warnings);
    }

    [Fact]
    public void XmlParser_ReportsMalformedInputAsFODC0006() =>
        Assert.Equal("FODC0006", Code("<xsl:template match=\"/\"><xsl:sequence select=\"parse-xml('&lt;a>')\"/></xsl:template>"));

    [Fact]
    public void ResultDocumentInsideAttribute_IsAllowed_In30()
    {
        var results = new List<string>();
        var sheet = Sheet("<xsl:template match=\"/\"><out><xsl:attribute name=\"v\"><xsl:result-document href=\"o.xml\"><boo/></xsl:result-document>rrr</xsl:attribute></out></xsl:template>");
        var r = T.Run(sheet, options: V30, setup: t =>
        {
            t.BaseOutputUri = new Uri("file:///test/out.xml");
            t.ResultDocumentHandler = (uri, _) => results.Add(uri.AbsoluteUri);
        });
        Assert.Contains("rrr", r.Serialize());
        Assert.Single(results);
    }

    [Fact]
    public void TryWithRollbackNo_AfterOutput_IsXTDE3530() =>
        Assert.Equal("XTDE3530", Code("<xsl:template match=\"/\"><out><xsl:try rollback-output=\"no\"><a/><xsl:sequence select=\"1 div 0\"/><xsl:catch errors=\"*\"><c/></xsl:catch></xsl:try></out></xsl:template>"));

    [Fact]
    public void ResultDocumentWritingAReadDocument_IsXTDE1500()
    {
        var dir = Path.Combine(Path.GetTempPath(), "s8e-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Combine(dir, "in.xml"), "<x/>");
            var inUri = new Uri(Path.Combine(dir, "in.xml")).AbsoluteUri;
            var sheet = Sheet($"<xsl:template match=\"/\"><xsl:variable name=\"a\" select=\"doc('{inUri}')\"/><xsl:result-document href=\"{inUri}\"><boo/></xsl:result-document></xsl:template>");
            string? code = null;
            try { T.Run(sheet, "<doc/>", t => { t.BaseOutputUri = new Uri("file:///test/out.xml"); t.Security = XsltSecurityOptions.Permissive; }, new XsltCompilerOptions { ProcessorVersion = XsltProcessorVersion.Xslt30, Security = XsltSecurityOptions.Permissive }); }
            catch (XPathErrorException e) { code = e.ErrorCode; }
            Assert.Equal("XTDE1500", code);
        }
        finally { Directory.Delete(dir, true); }
    }
}
