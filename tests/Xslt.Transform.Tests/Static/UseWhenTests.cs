using Xslt.XPath.Xdm;

namespace Xslt.Transform.Tests.Static;

/// <summary>XSLT 2.0 section 3.12: conditional element inclusion, evaluated statically while the stylesheet is loaded.</summary>
public class UseWhenTests
{
    private static string Out(string declarations, string xml = "<doc/>", XsltCompilerOptions? options = null) =>
        T.Out(T.Sheet(declarations), xml, options: options ?? new XsltCompilerOptions { ProcessorVersion = XsltProcessorVersion.Xslt20 });

    [Fact]
    public void FalseExcludesTheElement_TrueKeepsIt()
    {
        string sheet =
            "<xsl:template match=\"/\">[<xsl:value-of select=\"'a'\" use-when=\"true()\"/>][<xsl:value-of select=\"'b'\" use-when=\"false()\"/>]</xsl:template>";
        Assert.Equal("[a][]", Out(sheet));
    }

    [Fact]
    public void TopLevelDeclarationsCanBeExcluded() =>
        Assert.Equal("second", Out(
            "<xsl:template match=\"/\" use-when=\"false()\">first</xsl:template><xsl:template match=\"/\">second</xsl:template>"));

    [Fact]
    public void LiteralResultElementsUseTheXslPrefixedAttribute() =>
        Assert.Equal("<out><b/></out>", T.Out(T.Body("<out><a xsl:use-when=\"false()\"/><b xsl:use-when=\"true()\"/></out>")));

    [Fact]
    public void ExcludedSubtreesAreNotAnalysed()
    {
        // Unknown attribute, unknown instruction and bad XPath inside an excluded element are not errors.
        Assert.Equal("ok", T.Out(T.Body(
            "ok<xsl:if test=\"1 +\" bogus=\"1\" use-when=\"false()\"><xsl:no-such-instruction/></xsl:if>")));
    }

    [Fact]
    public void ExcludedIncludeIsNeverRetrieved()
    {
        string main = T.Sheet("<xsl:include href=\"missing.xsl\" use-when=\"false()\"/><xsl:template match=\"/\">ok</xsl:template>");
        Assert.Equal("ok", T.Out(main, options: T.Resolver([])));
    }

    [Fact]
    public void IncludedModuleIsOptionalThroughUseWhen()
    {
        var files = new Dictionary<string, string>
        {
            ["file:///test/part.xsl"] = T.Sheet("<xsl:template name=\"t\">from part</xsl:template>"),
        };
        string main = T.Sheet(
            "<xsl:include href=\"part.xsl\" use-when=\"true()\"/><xsl:template match=\"/\"><xsl:call-template name=\"t\"/></xsl:template>");
        Assert.Equal("from part", T.Out(main, options: T.Resolver(files)));
    }

    [Theory]
    [InlineData("system-property('xsl:version') = '2.0'", true)]
    [InlineData("system-property('xsl:is-schema-aware') = 'no'", true)]
    [InlineData("system-property('xsl:no-such-property') = ''", true)]
    [InlineData("element-available('xsl:value-of')", true)]
    [InlineData("element-available('xsl:no-such-instruction')", false)]
    [InlineData("function-available('concat')", true)]
    [InlineData("function-available('concat', 3)", true)]
    [InlineData("function-available('no-such-function')", false)]
    [InlineData("type-available('xs:integer')", true)]
    [InlineData("type-available('xs:no-such-type')", false)]
    [InlineData("doc-available('anything.xml')", false)]
    [InlineData("string-length('abc') = 3", true)]
    public void AvailabilityFunctionsAndLibrary(string condition, bool included)
    {
        string sheet = $"<xsl:stylesheet version=\"2.0\" xmlns:xsl=\"{T.XslNs}\" xmlns:xs=\"http://www.w3.org/2001/XMLSchema\">" +
            $"<xsl:template match=\"/\">[<xsl:value-of select=\"'x'\" use-when=\"{condition}\"/>]</xsl:template></xsl:stylesheet>";
        Assert.Equal(included ? "[x]" : "[]", T.Out(sheet, options: new XsltCompilerOptions { ProcessorVersion = XsltProcessorVersion.Xslt20 }));
    }

    [Fact]
    public void ConditionsSeeTheNamespacesInScopeOfTheElement() =>
        Assert.Equal("[x]", T.Out(T.Body("[<xsl:value-of select=\"'x'\" xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" use-when=\"type-available('xs:string')\"/>]")));

    [Fact]
    public void XPathDefaultNamespaceApplies() =>
        Assert.Equal("[x]", T.Out(T.Body(
            "[<xsl:value-of select=\"'x'\" use-when=\"'a' instance of string\" xpath-default-namespace=\"http://www.w3.org/2001/XMLSchema\"/>]")));

    [Fact]
    public void StaticBaseUriIsTheModuleUri() =>
        Assert.Equal("[x]", T.Out(T.Body("[<xsl:value-of select=\"'x'\" use-when=\"ends-with(static-base-uri(), 'main.xsl')\"/>]")));

    [Fact]
    public void StaticParametersAreVariables()
    {
        var options = new XsltCompilerOptions { ProcessorVersion = XsltProcessorVersion.Xslt20 };
        options.StaticParameters[new QName("", "mode")] = XsString.Of("fast");
        string body = "<xsl:template match=\"/\"><xsl:value-of select=\"'F'\" use-when=\"$mode = 'fast'\"/><xsl:value-of select=\"'S'\" use-when=\"$mode = 'slow'\"/></xsl:template>";
        Assert.Equal("F", Out(body, options: options));
    }

    [Fact]
    public void UnknownVariable_IsXPST0008() =>
        Assert.Equal("XPST0008", T.Code(T.Body("<xsl:value-of select=\"1\" use-when=\"$undeclared\"/>")));

    [Fact]
    public void ContextItemIsAbsent_IsXPDY0002() =>
        Assert.Equal("XPDY0002", T.Code(T.Body("<xsl:value-of select=\"1\" use-when=\"boolean(.)\"/>")));

    [Fact]
    public void SyntaxError_IsXPST0003() =>
        Assert.Equal("XPST0003", T.Code(T.Body("<xsl:value-of select=\"1\" use-when=\"1 +\"/>")));

    [Fact]
    public void UnknownFunction_IsXPST0017() =>
        Assert.Equal("XPST0017", T.Code(T.Body("<xsl:value-of select=\"1\" use-when=\"burnish(1)\"/>")));

    [Fact]
    public void UnknownFunctionGuardedByFunctionAvailable()
    {
        // The guard is false, so the expression with the unknown function never runs and never needs to compile.
        string body = "<xsl:template match=\"/\"><xsl:value-of select=\"burnish('x', 5)\" use-when=\"function-available('burnish', 2)\"/>fallback</xsl:template>";
        Assert.Equal("fallback", Out(body));
    }

    [Fact]
    public void FunctionLibraryOfUseWhenDoesNotSeeStylesheetVariables() =>
        Assert.Equal("XPST0008", T.Code(T.Sheet(
            "<xsl:variable name=\"v\" select=\"1\"/><xsl:template match=\"/\"><xsl:value-of select=\"1\" use-when=\"$v = 1\"/></xsl:template>")));
}
