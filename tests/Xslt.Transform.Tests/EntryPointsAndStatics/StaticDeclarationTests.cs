using Xslt.XPath.Xdm;
using Xslt.XPath;

namespace Xslt.Transform.Tests.EntryPointsAndStatics;

/// <summary>Static parameters and variables, shadow attributes, 3.0 use-when and system properties.</summary>
public class StaticDeclarationTests
{
    private static readonly XsltCompilerOptions V20 = new() { ProcessorVersion = XsltProcessorVersion.Xslt20 };

    private static XsltCompilerOptions V30() => new() { ProcessorVersion = XsltProcessorVersion.Xslt30 };

    private static string Sheet(string decls) =>
        $"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{T.XslNs}\" xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" exclude-result-prefixes=\"xs\">{decls}</xsl:stylesheet>";

    private static string Out(string decls, XsltCompilerOptions? o = null) => T.Out(Sheet(decls), options: o ?? V30());

    private static string? Code(string decls, XsltCompilerOptions? o = null) => T.Code(Sheet(decls), options: o ?? V30());

    [Fact]
    public void StaticVariable_IsUsableInTextAndUseWhen() =>
        Assert.Equal("<r>5</r>", Out("<xsl:variable name=\"n\" static=\"yes\" select=\"5\"/><xsl:template match=\"/\" use-when=\"$n = 5\"><r><xsl:value-of select=\"$n\"/></r></xsl:template>"));

    [Fact]
    public void UseWhen_False_ExcludesTemplate() =>
        Assert.Equal("<r>b</r>", Out("<xsl:variable name=\"n\" static=\"yes\" select=\"5\"/>" +
            "<xsl:template match=\"/\" use-when=\"$n = 4\"><r>a</r></xsl:template><xsl:template match=\"/\" use-when=\"$n = 5\"><r>b</r></xsl:template>"));

    [Fact]
    public void StaticParam_TakesTheSuppliedValue()
    {
        var o = V30();
        o.StaticParameters[new QName("", "p")] = XsString.Of("supplied");
        Assert.Equal("<r>supplied</r>", Out("<xsl:param name=\"p\" static=\"yes\" select=\"'default'\"/><xsl:template match=\"/\"><r><xsl:value-of select=\"$p\"/></r></xsl:template>", o));
    }

    [Fact]
    public void StaticParam_DefaultsWhenNotSupplied() =>
        Assert.Equal("<r>default</r>", Out("<xsl:param name=\"p\" static=\"yes\" select=\"'default'\"/><xsl:template match=\"/\"><r><xsl:value-of select=\"$p\"/></r></xsl:template>"));

    [Fact]
    public void StaticParam_Required_NotSupplied_IsXTDE0050() =>
        Assert.Equal("XTDE0050", Code("<xsl:param name=\"p\" static=\"yes\" required=\"yes\"/><xsl:template match=\"/\"/>"));

    [Fact]
    public void StaticVariable_UsedBeforeDeclaration_IsXPST0008() =>
        Assert.Equal("XPST0008", Code("<xsl:variable name=\"a\" static=\"yes\" select=\"$b\"/><xsl:variable name=\"b\" static=\"yes\" select=\"1\"/><xsl:template match=\"/\"/>"));

    [Fact]
    public void StaticDeclaredTwice_IsXTSE3450() =>
        Assert.Equal("XTSE3450", Code("<xsl:variable name=\"a\" static=\"yes\" select=\"1\"/><xsl:variable name=\"a\" static=\"yes\" select=\"2\"/><xsl:template match=\"/\"/>"));

    [Theory]
    [InlineData("<xsl:param name=\"p\" static=\"YES\" select=\"1\"/>", "XTSE0020")]
    [InlineData("<xsl:param name=\"p\" static=\"yes\">text</xsl:param>", "XTSE0010")]
    [InlineData("<xsl:variable name=\"p\" static=\"yes\" select=\"1\">text</xsl:variable>", "XTSE0620")]
    [InlineData("<xsl:param name=\"p\" static=\"yes\" select=\"1\" visibility=\"private\"/>", "XTSE0090")]
    [InlineData("<xsl:param name=\"p\" static=\"yes\" as=\"xs:integer\"/>", "XTDE0700")]
    public void StaticDeclaration_Errors(string decl, string code) => Assert.Equal(code, Code(decl + "<xsl:template match=\"/\"/>"));

    [Fact]
    public void StaticOnLocalParam_IsXTSE0020() =>
        Assert.Equal("XTSE0020", Code("<xsl:template match=\"/\"><xsl:param name=\"p\" static=\"yes\" select=\"1\"/></xsl:template>"));

    [Fact]
    public void StaticAttribute_Xslt20_IsXTSE0090() =>
        Assert.Equal("XTSE0090", T.Code(T.Sheet("<xsl:variable name=\"n\" static=\"yes\" select=\"5\"/><xsl:template match=\"/\"/>"), options: V20));

    [Fact]
    public void ShadowAttribute_IsEvaluatedStatically() =>
        Assert.Equal("<r>3</r>", Out("<xsl:variable name=\"n\" static=\"yes\" select=\"'x'\"/><xsl:template match=\"/\"><xsl:variable name=\"x\" select=\"3\"/><r><xsl:value-of _select=\"${$n}\"/></r></xsl:template>"));

    [Fact]
    public void ShadowAttribute_WinsOverPlainAttribute() =>
        Assert.Equal("<r>2</r>", Out("<xsl:template match=\"/\"><r><xsl:value-of select=\"1\" _select=\"{'2'}\"/></r></xsl:template>"));

    [Fact]
    public void ShadowAttribute_OnLiteralResultElement_IsAnOrdinaryAttribute() =>
        Assert.Equal("<r _a=\"x\"/>", Out("<xsl:template match=\"/\"><r _a=\"x\"/></xsl:template>"));

    [Fact]
    public void ShadowUseWhen_Works() =>
        Assert.Equal("<r>3</r>", Out("<xsl:variable name=\"V\" static=\"yes\" select=\"3\"/>" +
            "<xsl:template match=\"/\" _use-when=\"$V = {'3'}\"><r>3</r></xsl:template><xsl:template match=\"/\" _use-when=\"$V = {'4'}\"><r>4</r></xsl:template>"));

    [Fact]
    public void ShadowAttribute_Xslt20_IsXTSE0090() =>
        Assert.Equal("XTSE0090", T.Code(T.Sheet("<xsl:template match=\"/\"><xsl:value-of _select=\"1\"/></xsl:template>"), options: V20));

    [Theory]
    [InlineData("xsl:version", "3.0")]
    [InlineData("xsl:xpath-version", "3.1")]
    public void SystemProperty_Xslt30(string name, string expected) =>
        Assert.Equal($"<r>{expected}</r>", Out($"<xsl:template match=\"/\"><r><xsl:value-of select=\"system-property('{name}')\"/></r></xsl:template>"));

    [Fact]
    public void SystemProperty_Xslt20Mode_Reports20() =>
        Assert.Equal("<r>2.0</r>", T.Out(T.Body("<r><xsl:value-of select=\"system-property('xsl:version')\"/></r>"), options: V20));

    [Fact]
    public void SystemProperty_InUseWhen_Is30() =>
        Assert.Equal("<r>b</r>", Out("<xsl:template match=\"/\" use-when=\"system-property('xsl:version') = '2.0'\"><r>a</r></xsl:template>" +
            "<xsl:template match=\"/\" use-when=\"system-property('xsl:version') = '3.0'\"><r>b</r></xsl:template>"));

    [Fact]
    public void AvailableSystemProperties_ListsVersion() =>
        Assert.Equal("<r>true</r>", Out("<xsl:template match=\"/\"><r><xsl:value-of select=\"exists(available-system-properties()[. = xs:QName('xsl:version')])\"/></r></xsl:template>"));

    [Fact]
    public void AvailableSystemProperties_IsNotAvailableInXslt20() =>
        Assert.Equal("XPST0017", T.Code(T.Body("<xsl:value-of select=\"available-system-properties()\"/>"), options: V20));

    // ------------------------------------------------------------------ modules: static declarations in document order

    private static string ModuleSheet(string decls) => $"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{T.XslNs}\">{decls}</xsl:stylesheet>";

    private static string RunModules(string main, params (string Name, string Text)[] modules)
    {
        var files = modules.ToDictionary(m => "file:///test/" + m.Name, m => m.Text);
        return T.Out(main, options: new XsltCompilerOptions
        {
            ProcessorVersion = XsltProcessorVersion.Xslt30,
            StylesheetResolver = uri => files.TryGetValue(uri.AbsoluteUri, out var s) ? new MemoryStream(System.Text.Encoding.UTF8.GetBytes(s)) : null,
        });
    }

    private static string? CodeModules(string main, params (string Name, string Text)[] modules)
    {
        try { RunModules(main, modules); return null; }
        catch (Xslt.XPath.XPathErrorException e) { return e.ErrorCode; }
    }

    private const string StaticOne = "<xsl:variable name=\"p\" static=\"yes\" select=\"1\"/>";

    [Fact]
    public void IncludedStaticVariable_IsVisibleToUseWhenAfterTheInclude() =>
        Assert.Equal("<r>ok</r>", RunModules(
            ModuleSheet("<xsl:include href=\"a.xsl\"/><xsl:template match=\"/\" use-when=\"$p = 1\"><r>ok</r></xsl:template>"),
            ("a.xsl", ModuleSheet(StaticOne))));

    [Fact]
    public void StaticVariable_IsVisibleInAnImportedModuleDeclaredAfterIt() =>
        Assert.Equal("<r>ok</r>", RunModules(
            ModuleSheet("<xsl:variable name=\"q\" static=\"yes\" select=\"true()\"/><xsl:import href=\"a.xsl\"/><xsl:template match=\"/\" use-when=\"$q\"><r>ok</r></xsl:template>"),
            ("a.xsl", ModuleSheet("<xsl:template name=\"x\" use-when=\"$q\"/>"))));

    [Fact]
    public void ImportMayFollowOtherDeclarations_InXslt30() =>
        Assert.Equal("<r/>", RunModules(ModuleSheet("<xsl:template match=\"/\"><r/></xsl:template><xsl:import href=\"a.xsl\"/>"), ("a.xsl", ModuleSheet(""))));

    [Fact]
    public void StaticDeclaredAgainAtLowerPrecedenceAfterwards_KeepsTheHigherOne() =>
        Assert.Equal("<r>3</r>", RunModules(
            ModuleSheet("<xsl:variable name=\"p\" static=\"yes\" select=\"3\"/><xsl:import href=\"a.xsl\"/><xsl:template match=\"/\"><r><xsl:value-of select=\"$p\"/></r></xsl:template>"),
            ("a.xsl", ModuleSheet(StaticOne))));

    [Fact]
    public void StaticDeclaredAgainAtHigherPrecedence_WithAnotherValue_IsXTSE3450() =>
        Assert.Equal("XTSE3450", CodeModules(
            ModuleSheet("<xsl:import href=\"a.xsl\"/><xsl:variable name=\"p\" static=\"yes\" select=\"3\"/><xsl:template match=\"/\"/>"),
            ("a.xsl", ModuleSheet(StaticOne))));

    [Fact]
    public void StaticDeclaredAgainAtHigherPrecedence_WithTheSameValue_IsAccepted() =>
        Assert.Equal("<r>1</r>", RunModules(
            ModuleSheet("<xsl:import href=\"a.xsl\"/><xsl:variable name=\"p\" static=\"yes\" select=\"1\"/><xsl:template match=\"/\"><r><xsl:value-of select=\"$p\"/></r></xsl:template>"),
            ("a.xsl", ModuleSheet(StaticOne))));

    [Fact]
    public void ShadowAttributeOnInclude_Href() =>
        Assert.Equal("<r>from a</r>", RunModules(
            ModuleSheet("<xsl:variable name=\"n\" static=\"yes\" select=\"'a'\"/><xsl:include _href=\"{$n}.xsl\"/>"),
            ("a.xsl", ModuleSheet("<xsl:template match=\"/\"><r>from a</r></xsl:template>"))));

    [Fact]
    public void StaticVariable_StaticBaseUri_FollowsXmlBase() =>
        Assert.Equal("<r>http://www.example.com/sub</r>", T.Out(
            $"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{T.XslNs}\" xml:base=\"http://www.example.com/dir/\"><xsl:variable name=\"b\" static=\"yes\" select=\"static-base-uri()\" xml:base=\"../sub\"/>" +
            "<xsl:template match=\"/\"><r><xsl:value-of select=\"$b\"/></r></xsl:template></xsl:stylesheet>", options: V30()));

    [Fact]
    public void BooleanSpellings_TrueFalse10_AreReadByXslOutput()
    {
        // omit-xml-declaration="true" must act as "yes" for the serializer, indent="0" as "no".
        var r = T.Run(Sheet("<xsl:output omit-xml-declaration=\"true\" indent=\"0\"/><xsl:template match=\"/\"><r><a/></r></xsl:template>"), options: V30());
        Assert.Equal("<r><a/></r>", r.Serialize());
    }

    [Fact]
    public void BooleanSpellings_InXslt20Mode_AreXTSE0020() =>
        Assert.Equal("XTSE0020", T.Code(T.Sheet("<xsl:output omit-xml-declaration=\"true\"/><xsl:template match=\"/\"><r/></xsl:template>"), options: V20));

    [Fact]
    public void BooleanSpellings_OnSortStable_AreAccepted() =>
        Assert.Equal("<r>123</r>", Out("<xsl:template match=\"/\"><r><xsl:for-each select=\"(3,1,2)\"><xsl:sort select=\".\" stable=\"true\"/><xsl:value-of select=\".\"/></xsl:for-each></r></xsl:template>"));

    [Fact]
    public void ForwardsCompatibility_ThresholdIs30() =>
        // version 3.1 is forwards-compatible in a 3.0 processor, version 3.0 is not (an unknown attribute is an error).
        Assert.Equal("XTSE0090", Code("<xsl:template match=\"/\" bogus=\"1\"/>"));

    [Fact]
    public void ForwardsCompatibility_Version31_IgnoresUnknownAttribute() =>
        Assert.Null(T.Code($"<xsl:stylesheet version=\"3.1\" xmlns:xsl=\"{T.XslNs}\"><xsl:template match=\"/\" bogus=\"1\"/></xsl:stylesheet>", options: V30()));
}
