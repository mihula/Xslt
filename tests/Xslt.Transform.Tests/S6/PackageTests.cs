using System.Text;
using Xslt.Transform.Packages;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Tests.S6;

/// <summary>Work package S6: xsl:package, xsl:use-package, xsl:accept, xsl:expose, xsl:override and the visibility of components.</summary>
public class PackageTests
{
    private const string Xsl = T.XslNs;

    private static string Pkg(string attrs, string body) =>
        $"<xsl:package version=\"3.0\" xmlns:xsl=\"{Xsl}\" xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" xmlns:f=\"urn:f\" exclude-result-prefixes=\"xs f\" {attrs}>{body}</xsl:package>";

    private static string Sheet(string body) =>
        $"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{Xsl}\" xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" xmlns:f=\"urn:f\" exclude-result-prefixes=\"xs f\">{body}</xsl:stylesheet>";

    /// <summary>The library packages by name and version.</summary>
    private sealed class Libs : Dictionary<(string Name, string Version), string>
    {
        public XsltCompilerOptions Options() => new()
        {
            ProcessorVersion = XsltProcessorVersion.Xslt30,
            PackageResolver = name => this.Where(kv => kv.Key.Name == name)
                .Select(kv => new XsltPackageSource(kv.Key.Name, kv.Key.Version, new Uri("file:///test/" + kv.Key.Name.Replace(':', '_') + ".xsl"),
                    () => new MemoryStream(Encoding.UTF8.GetBytes(kv.Value)))).ToList(),
        };
    }

    private static Action<XsltTransformation> Initial(string template = "main") => t => t.InitialTemplate = new QName("", template);

    private static string Out(string main, Libs libs, string xml = "<doc/>", Action<XsltTransformation>? setup = null) =>
        T.Out(main, xml, setup ?? Initial(), libs.Options());

    private static string? Code(string main, Libs libs, string xml = "<doc/>", Action<XsltTransformation>? setup = null) =>
        T.Code(main, xml, setup ?? Initial(), libs.Options());

    private static Libs One(string name, string body, string version = "1.0", string attrs = "") =>
        new() { [(name, version)] = Pkg($"name=\"{name}\" package-version=\"{version}\" {attrs}", body) };

    // ------------------------------------------------------------------ versions

    [Theory]
    [InlineData("1", "1.0", 0)]
    [InlineData("1.0.2", "1.0.10", -1)]
    [InlineData("2.0", "2.0-rc1", 1)]
    [InlineData("0-rc1", "0-rc2", -1)]
    [InlineData("0-rc2", "0", -1)]
    [InlineData("1.2", "1.2.5", -1)]
    public void VersionsAreOrdered(string a, string b, int expected) =>
        Assert.Equal(expected, Math.Sign(PackageVersion.Parse(a)!.CompareTo(PackageVersion.Parse(b)!)));

    [Theory]
    [InlineData("1.", false)]
    [InlineData("34..99", false)]
    [InlineData("-5", false)]
    [InlineData("34E9", false)]
    [InlineData("", false)]
    [InlineData("2.0.0-alpha:beta", false)]
    [InlineData("3.10-alpha", true)]
    [InlineData(" 2.0.5 ", true)]
    public void VersionSyntax(string text, bool valid) => Assert.Equal(valid, PackageVersion.Parse(text) != null);

    [Theory]
    [InlineData("*", "7.1", true)]
    [InlineData("1.3.*", "1.3-beta", true)]
    [InlineData("1.3.*", "1.4", false)]
    [InlineData("1.3+", "2.1", true)]
    [InlineData("1.3+", "1.2", false)]
    [InlineData("to 4.0", "4.0-beta", true)]
    [InlineData("to 4.0", "4.0.1", false)]
    [InlineData("to 3.3.*", "3.3.4621", true)]
    [InlineData("to 3.3.*", "3.4.0", false)]
    [InlineData("1 to 5", "5.0", true)]
    [InlineData("1 to 5", "5.1", false)]
    [InlineData("1 to 5.*", "5.7.2", true)]
    [InlineData("1.0, 3.*", "3.5", true)]
    public void VersionRanges(string range, string version, bool matches) =>
        Assert.Equal(matches, PackageVersion.Range.Parse(range)!.Matches(PackageVersion.Parse(version)!));

    // ------------------------------------------------------------------ one package

    [Fact]
    public void ExplicitPackage_NamedTemplatesArePrivateUnlessExposed()
    {
        var body = "<xsl:template name=\"main\"><ok/></xsl:template>";
        Assert.Equal("XTDE0040", Code(Pkg("", body), new Libs()));
        Assert.Equal("<ok/>", Out(Pkg("", "<xsl:template name=\"main\" visibility=\"public\"><ok/></xsl:template>"), new Libs()));
        Assert.Equal("<ok/>", Out(Pkg("", body + "<xsl:expose component=\"template\" names=\"main\" visibility=\"public\"/>"), new Libs()));
    }

    [Fact]
    public void ImplicitPackage_NamedTemplatesArePublic() =>
        Assert.Equal("<ok/>", Out(Sheet("<xsl:template name=\"main\"><ok/></xsl:template>"), new Libs()));

    [Fact]
    public void DeclaredModes_UsingAnUndeclaredModeIsXTSE3085()
    {
        string template = "<xsl:template match=\"/\" mode=\"m\"><x/></xsl:template>";
        Assert.Equal("XTSE3085", Code(Pkg("", template), new Libs()));
        Assert.Equal("XTSE3085", Code(Pkg("default-mode=\"nothere\"", ""), new Libs()));
        Assert.Null(Code(Pkg("", "<xsl:mode name=\"m\" visibility=\"public\"/>" + template), new Libs(), setup: t => t.InitialMode = new QName("", "m")));
        Assert.Null(Code(Pkg("declared-modes=\"no\"", template), new Libs(), setup: t => t.InitialMode = new QName("", "m")));
    }

    [Fact]
    public void ModeVisibility_InitialModeMustBePublicExceptTheUnnamedAndTheDefaultMode()
    {
        string rule(string mode) => $"<xsl:template match=\"/\" mode=\"{mode}\"><x/></xsl:template>";
        Assert.Equal("XTDE0045", Code(Pkg("", "<xsl:mode name=\"m\"/>" + rule("m")), new Libs(), setup: t => t.InitialMode = new QName("", "m")));
        Assert.Null(Code(Pkg("", "<xsl:mode name=\"m\" visibility=\"public\"/>" + rule("m")), new Libs(), setup: t => t.InitialMode = new QName("", "m")));
        Assert.Null(Code(Pkg("default-mode=\"m\"", "<xsl:mode name=\"m\"/>" + rule("m")), new Libs(), setup: t => t.InitialMode = new QName("", "#default")));
    }

    [Fact]
    public void Expose_Errors()
    {
        string decl = "<xsl:template name=\"t\"><x/></xsl:template><xsl:function name=\"f:g\" visibility=\"private\"><xsl:sequence select=\"1\"/></xsl:function>";
        Assert.Equal("XTSE3020", Code(Pkg("", decl + "<xsl:expose component=\"template\" names=\"nothere\" visibility=\"public\"/>"), new Libs()));
        Assert.Equal("XTSE3010", Code(Pkg("", decl + "<xsl:expose component=\"function\" names=\"f:g#0\" visibility=\"public\"/>"), new Libs()));
        Assert.Equal("XTSE3025", Code(Pkg("", decl + "<xsl:expose component=\"template\" names=\"t\" visibility=\"abstract\"/>"), new Libs()));
        Assert.Equal("XTSE3022", Code(Pkg("", decl + "<xsl:expose component=\"*\" names=\"t\" visibility=\"public\"/>"), new Libs()));
        Assert.Equal("XTSE3020", Code(Pkg("", decl + "<xsl:expose component=\"function\" names=\"f:g\" visibility=\"private\"/>"), new Libs()));
    }

    [Fact]
    public void MisplacedManifestElements_AreXTSE0010()
    {
        Assert.Equal("XTSE0010", Code(Pkg("", "<xsl:template name=\"main\"><xsl:expose component=\"template\" names=\"*\" visibility=\"public\"/></xsl:template>"), new Libs()));
        Assert.Equal("XTSE0010", Code(Pkg("", "<xsl:stylesheet version=\"3.0\"/>"), new Libs()));
    }

    // ------------------------------------------------------------------ xsl:use-package

    private static string LibFunctions() =>
        "<xsl:function name=\"f:pub\" visibility=\"public\" as=\"xs:string\"><xsl:sequence select=\"f:priv() || '!'\"/></xsl:function>" +
        "<xsl:function name=\"f:priv\" visibility=\"private\" as=\"xs:string\"><xsl:sequence select=\"'lib'\"/></xsl:function>" +
        "<xsl:variable name=\"f:v\" visibility=\"public\" select=\"42\"/>" +
        "<xsl:template name=\"f:t\" visibility=\"public\"><t>lib</t></xsl:template>" +
        "<xsl:attribute-set name=\"f:a\" visibility=\"public\"><xsl:attribute name=\"a\" select=\"'1'\"/></xsl:attribute-set>";

    [Fact]
    public void UsePackage_PublicComponentsAreAvailableAndPrivateOnesAreHidden()
    {
        var libs = One("urn:lib", LibFunctions());
        var main = Pkg("", "<xsl:use-package name=\"urn:lib\"/><xsl:template name=\"main\" visibility=\"public\"><out xsl:use-attribute-sets=\"f:a\" v=\"{$f:v}\" p=\"{f:pub()}\"><xsl:call-template name=\"f:t\"/></out></xsl:template>");
        Assert.Equal("<out a=\"1\" v=\"42\" p=\"lib!\"><t>lib</t></out>", Out(main, libs));

        string hidden(string expr) => Pkg("", $"<xsl:use-package name=\"urn:lib\"/><xsl:template name=\"main\" visibility=\"public\"><xsl:sequence select=\"{expr}\"/></xsl:template>");
        Assert.Equal("XPST0017", Code(hidden("f:priv()"), libs));
    }

    [Fact]
    public void UsePackage_NotFound_IsXTSE3000()
    {
        var main = Pkg("", "<xsl:use-package name=\"urn:missing\"/><xsl:template name=\"main\" visibility=\"public\"/>");
        Assert.Equal("XTSE3000", Code(main, new Libs()));
        var libs = One("urn:lib", LibFunctions());
        Assert.Equal("XTSE3000", Code(main.Replace("urn:missing", "urn:lib").Replace("name=\"urn:lib\"", "name=\"urn:lib\" package-version=\"2.*\""), libs));
    }

    [Fact]
    public void UsePackage_TheHighestMatchingVersionIsUsed()
    {
        var libs = new Libs
        {
            [("urn:lib", "1.0")] = Pkg("name=\"urn:lib\" package-version=\"1.0\"", "<xsl:variable name=\"f:v\" visibility=\"public\" select=\"'one'\"/>"),
            [("urn:lib", "2.0")] = Pkg("name=\"urn:lib\" package-version=\"2.0\"", "<xsl:variable name=\"f:v\" visibility=\"public\" select=\"'two'\"/>"),
            [("urn:lib", "3.0")] = Pkg("name=\"urn:lib\" package-version=\"3.0\"", "<xsl:variable name=\"f:v\" visibility=\"public\" select=\"'three'\"/>"),
        };
        string main(string range) => Pkg("", $"<xsl:use-package name=\"urn:lib\" package-version=\"{range}\"/><xsl:template name=\"main\" visibility=\"public\"><xsl:value-of select=\"$f:v\"/></xsl:template>");
        Assert.Equal("three", Out(main("*"), libs));
        Assert.Equal("two", Out(main("1.5 to 2.5"), libs));
        Assert.Equal("one", Out(main("1.*"), libs));
        Assert.Equal("XTSE0020", Code(main("TotallyInvalid"), libs));
    }

    [Fact]
    public void UsePackage_AcceptChangesTheVisibility()
    {
        var libs = One("urn:lib", LibFunctions());
        string main(string accept, string expr = "f:pub()") => Pkg("", $"<xsl:use-package name=\"urn:lib\">{accept}</xsl:use-package><xsl:template name=\"main\" visibility=\"public\"><xsl:sequence select=\"{expr}\"/></xsl:template>");
        Assert.Equal("XPST0017", Code(main("<xsl:accept component=\"function\" names=\"f:pub#0\" visibility=\"hidden\"/>"), libs));
        Assert.Equal("lib!", Out(main("<xsl:accept component=\"function\" names=\"f:*\" visibility=\"public\"/>"), libs));
        Assert.Equal("XTSE3040", Code(main("<xsl:accept component=\"function\" names=\"f:priv#0\" visibility=\"public\"/>"), libs));
        Assert.Equal("XTSE3030", Code(main("<xsl:accept component=\"function\" names=\"f:nothere#0\" visibility=\"public\"/>"), libs));
    }

    [Fact]
    public void UsePackage_ComponentsAreNotPassedOnUnlessAccepted()
    {
        var libs = new Libs
        {
            [("urn:lib", "1.0")] = Pkg("name=\"urn:lib\"", LibFunctions()),
            [("urn:mid", "1.0")] = Pkg("name=\"urn:mid\"", "<xsl:use-package name=\"urn:lib\"/>"),
            [("urn:mid2", "1.0")] = Pkg("name=\"urn:mid2\"", "<xsl:use-package name=\"urn:lib\"><xsl:accept component=\"*\" names=\"*\" visibility=\"public\"/></xsl:use-package>"),
        };
        string main(string mid) => Pkg("", $"<xsl:use-package name=\"{mid}\"/><xsl:template name=\"main\" visibility=\"public\"><xsl:value-of select=\"f:pub()\"/></xsl:template>");
        Assert.Equal("XPST0017", Code(main("urn:mid"), libs));
        Assert.Equal("lib!", Out(main("urn:mid2"), libs));
    }

    [Fact]
    public void UsePackage_HomonymousComponentsAreXTSE3050()
    {
        var libs = new Libs
        {
            [("urn:a", "1.0")] = Pkg("name=\"urn:a\"", "<xsl:function name=\"f:x\" visibility=\"public\"><xsl:sequence select=\"1\"/></xsl:function>"),
            [("urn:b", "1.0")] = Pkg("name=\"urn:b\"", "<xsl:function name=\"f:x\" visibility=\"public\"><xsl:sequence select=\"2\"/></xsl:function>"),
        };
        string both = "<xsl:use-package name=\"urn:a\"><xsl:accept component=\"function\" names=\"f:x#0\" visibility=\"public\"/></xsl:use-package>" +
                      "<xsl:use-package name=\"urn:b\"><xsl:accept component=\"function\" names=\"f:x#0\" visibility=\"public\"/></xsl:use-package>";
        Assert.Equal("XTSE3050", Code(Pkg("", both + "<xsl:template name=\"main\" visibility=\"public\"><xsl:value-of select=\"f:x()\"/></xsl:template>"), libs));
        // declared in the package itself and accepted from a used package
        Assert.Equal("XTSE3050", Code(Pkg("", "<xsl:use-package name=\"urn:a\"/><xsl:function name=\"f:x\"><xsl:sequence select=\"3\"/></xsl:function><xsl:template name=\"main\" visibility=\"public\"/>"), libs));
    }

    [Fact]
    public void UsedPackage_HasItsOwnGlobalVariablesKeysAndUnnamedMode()
    {
        var libs = new Libs
        {
            [("urn:lib", "1.0")] = Pkg("name=\"urn:lib\"",
                "<xsl:mode/><xsl:variable name=\"f:v\" select=\"'lib'\"/><xsl:key name=\"k\" match=\"i\" use=\"@id\"/>" +
                "<xsl:template match=\"i\"><lib/></xsl:template>" +
                "<xsl:function name=\"f:show\" visibility=\"public\"><xsl:param name=\"d\" as=\"node()\"/><xsl:sequence select=\"$f:v || count(key('k', 'a', $d))\"/></xsl:function>" +
                "<xsl:template name=\"f:apply\" visibility=\"public\"><xsl:apply-templates select=\"/doc/i\"/></xsl:template>"),
        };
        var main = Pkg("", "<xsl:use-package name=\"urn:lib\"/><xsl:mode/><xsl:variable name=\"f:v\" select=\"'main'\"/><xsl:key name=\"k\" match=\"i\" use=\"@x\"/>" +
            "<xsl:template match=\"i\"><main/></xsl:template>" +
            "<xsl:template name=\"main\" visibility=\"public\"><out><xsl:value-of select=\"$f:v, f:show(/), count(key('k', 'a'))\"/><xsl:apply-templates select=\"/doc/i\"/><xsl:call-template name=\"f:apply\"/></out></xsl:template>");
        Assert.Equal("<out>main lib1 1<main/><lib/></out>", Out(main, libs, "<doc><i id=\"a\" x=\"a\"/></doc>"));
    }

    [Fact]
    public void UsedPackage_HasNoGlobalContextItem()
    {
        var libs = One("urn:lib", "<xsl:variable name=\"f:v\" visibility=\"public\" select=\"count(//*)\"/>");
        var main = Pkg("", "<xsl:use-package name=\"urn:lib\"/><xsl:template name=\"main\" visibility=\"public\"><xsl:value-of select=\"$f:v\"/></xsl:template>");
        Assert.Equal("XPDY0002", Code(main, libs));
        var required = One("urn:lib", "<xsl:global-context-item use=\"required\"/>");
        Assert.Equal("XTTE0590", Code(Pkg("", "<xsl:use-package name=\"urn:lib\"/><xsl:template name=\"main\" visibility=\"public\"/>"), required));
    }

    [Fact]
    public void ImportedModule_CannotUseAPackage()
    {
        var libs = One("urn:lib", LibFunctions());
        var options = libs.Options();
        options.StylesheetResolver = uri => uri.AbsoluteUri.EndsWith("imported.xsl", StringComparison.Ordinal)
            ? new MemoryStream(Encoding.UTF8.GetBytes(Sheet("<xsl:use-package name=\"urn:lib\"/>"))) : null;
        string main(string directive) => Pkg("", $"<xsl:{directive} href=\"imported.xsl\"/><xsl:template name=\"main\" visibility=\"public\"/>");
        Assert.Equal("XTSE3008", T.Code(main("import"), "<doc/>", Initial(), options));
        Assert.Null(T.Code(main("include"), "<doc/>", Initial(), options));
    }

    // ------------------------------------------------------------------ xsl:override

    private static string Base() =>
        "<xsl:function name=\"f:fn\" visibility=\"public\" as=\"xs:string\"><xsl:param name=\"x\" as=\"xs:string\"/><xsl:sequence select=\"'base:' || $x\"/></xsl:function>" +
        "<xsl:function name=\"f:caller\" visibility=\"public\" as=\"xs:string\"><xsl:sequence select=\"f:fn('c')\"/></xsl:function>" +
        "<xsl:template name=\"f:t\" visibility=\"public\"><xsl:param name=\"p\" as=\"xs:string\" select=\"'d'\"/><t>base-<xsl:value-of select=\"$p\"/></t></xsl:template>" +
        "<xsl:template name=\"f:calls\" visibility=\"public\"><xsl:call-template name=\"f:t\"/></xsl:template>" +
        "<xsl:variable name=\"f:v\" visibility=\"public\" select=\"10\"/>" +
        "<xsl:variable name=\"f:uses\" visibility=\"public\" select=\"$f:v * 2\"/>" +
        "<xsl:attribute-set name=\"f:a\" visibility=\"public\"><xsl:attribute name=\"x\" select=\"'base'\"/></xsl:attribute-set>" +
        "<xsl:template name=\"f:abs\" visibility=\"abstract\"/>" +
        "<xsl:function name=\"f:final\" visibility=\"final\"><xsl:sequence select=\"1\"/></xsl:function>";

    private static string UseBase(string overrides, string accept = "") =>
        $"<xsl:use-package name=\"urn:base\">{accept}<xsl:override>{overrides}</xsl:override></xsl:use-package>";

    [Fact]
    public void Override_AFunctionIsReplacedEverywhereAndOriginalReachesTheOverriddenOne()
    {
        var libs = One("urn:base", Base());
        var main = Pkg("", UseBase("<xsl:function name=\"f:fn\" visibility=\"public\" as=\"xs:string\"><xsl:param name=\"x\" as=\"xs:string\"/><xsl:sequence select=\"'over(' || xsl:original($x) || ')'\"/></xsl:function>") +
            "<xsl:template name=\"main\" visibility=\"public\"><xsl:value-of select=\"f:fn('a'), f:caller()\"/></xsl:template>");
        Assert.Equal("over(base:a) over(base:c)", Out(main, libs));
    }

    [Fact]
    public void Override_ANamedTemplateAndXslOriginal()
    {
        var libs = One("urn:base", Base());
        var main = Pkg("", UseBase("<xsl:template name=\"f:t\" visibility=\"public\"><xsl:param name=\"p\" as=\"xs:string\" select=\"'d'\"/><o><xsl:call-template name=\"xsl:original\"><xsl:with-param name=\"p\" select=\"'w'\"/></xsl:call-template></o></xsl:template>") +
            "<xsl:template name=\"main\" visibility=\"public\"><xsl:call-template name=\"f:t\"/><xsl:call-template name=\"f:calls\"/></xsl:template>");
        Assert.Equal("<o><t>base-w</t></o><o><t>base-w</t></o>", Out(main, libs));
    }

    [Fact]
    public void Override_VariablesSeeTheOriginalAndTheLibraryUsesTheOverride()
    {
        var libs = One("urn:base", Base());
        var main = Pkg("", UseBase("<xsl:variable name=\"f:v\" visibility=\"public\" select=\"$xsl:original + 5\"/>") +
            "<xsl:template name=\"main\" visibility=\"public\"><xsl:value-of select=\"$f:v, $f:uses\"/></xsl:template>");
        Assert.Equal("15 30", Out(main, libs));
    }

    [Fact]
    public void Override_AttributeSetsAndAbstractComponents()
    {
        var libs = One("urn:base", Base());
        var main = Pkg("", UseBase("<xsl:attribute-set name=\"f:a\" visibility=\"public\" use-attribute-sets=\"xsl:original\"><xsl:attribute name=\"y\" select=\"'over'\"/></xsl:attribute-set>" +
            "<xsl:template name=\"f:abs\" visibility=\"public\"><impl/></xsl:template>") +
            "<xsl:template name=\"main\" visibility=\"public\"><out xsl:use-attribute-sets=\"f:a\"><xsl:call-template name=\"f:abs\"/></out></xsl:template>");
        Assert.Equal("<out x=\"base\" y=\"over\"><impl/></out>", Out(main, libs));
    }

    [Fact]
    public void AbstractComponent_NotOverridden()
    {
        var libs = One("urn:base", Base());
        // accepted as public it cannot be used: XTDE3052 when it is called
        var main = Pkg("", "<xsl:use-package name=\"urn:base\"><xsl:accept component=\"template\" names=\"f:abs\" visibility=\"public\"/></xsl:use-package><xsl:template name=\"main\" visibility=\"public\"><xsl:call-template name=\"f:abs\"/></xsl:template>");
        Assert.Equal("XTDE3052", Code(main, libs));
        // accepted as abstract the top-level package cannot be executed
        Assert.Equal("XTSE3080", Code(main.Replace("visibility=\"public\"/></xsl:use-package>", "visibility=\"abstract\"/></xsl:use-package>"), libs));
    }

    [Theory]
    [InlineData("<xsl:function name=\"f:final\" visibility=\"public\"><xsl:sequence select=\"2\"/></xsl:function>", "XTSE3060")]
    [InlineData("<xsl:function name=\"f:nothere\"><xsl:sequence select=\"2\"/></xsl:function>", "XTSE3058")]
    [InlineData("<xsl:function name=\"f:fn\" as=\"xs:string\"><xsl:param name=\"x\" as=\"xs:integer\"/><xsl:sequence select=\"'a'\"/></xsl:function>", "XTSE3070")]
    [InlineData("<xsl:function name=\"f:fn\" as=\"xs:integer\"><xsl:param name=\"x\" as=\"xs:string\"/><xsl:sequence select=\"1\"/></xsl:function>", "XTSE3070")]
    [InlineData("<xsl:template name=\"f:t\"><xsl:param name=\"p\" as=\"xs:integer\" select=\"1\"/></xsl:template>", "XTSE3070")]
    [InlineData("<xsl:variable name=\"f:v\" as=\"xs:string\" select=\"'a'\"/>", "XTSE3070")]
    [InlineData("<xsl:variable name=\"f:v\" select=\"1\"/><xsl:variable name=\"f:v\" select=\"2\"/>", "XTSE0630")]
    [InlineData("<xsl:mode name=\"m\"/>", "XTSE0010")]
    public void Override_Errors(string overriding, string code)
    {
        var libs = One("urn:base", Base());
        var main = Pkg("", UseBase(overriding) + "<xsl:template name=\"main\" visibility=\"public\"/>");
        Assert.Equal(code, Code(main, libs));
    }

    [Fact]
    public void Override_TemplateRulesInAPublicMode()
    {
        var libs = One("urn:base", "<xsl:mode name=\"m\" visibility=\"public\"/><xsl:mode/><xsl:template match=\"x\" mode=\"m\"><lib/></xsl:template>" +
            "<xsl:template name=\"f:go\" visibility=\"public\"><xsl:apply-templates select=\"/doc/x\" mode=\"m\"/></xsl:template>");
        var main = Pkg("", UseBase("<xsl:template match=\"x\" mode=\"m\"><over/></xsl:template>", "<xsl:accept component=\"mode\" names=\"m\" visibility=\"public\"/>") +
            "<xsl:template name=\"main\" visibility=\"public\"><xsl:apply-templates select=\"/doc/x\" mode=\"m\"/><xsl:call-template name=\"f:go\"/></xsl:template>");
        Assert.Equal("<over/><over/>", Out(main, libs, "<doc><x/></doc>"));
        // outside xsl:override the package must not add rules to the mode of a used package; in xsl:override the mode must be named
        var outside = Pkg("", "<xsl:use-package name=\"urn:base\"/><xsl:template match=\"x\" mode=\"m\"><over/></xsl:template><xsl:template name=\"main\" visibility=\"public\"/>");
        Assert.Equal("XTSE3050", Code(outside, libs));
        Assert.Equal("XTSE3440", Code(Pkg("", UseBase("<xsl:template match=\"x\"><over/></xsl:template>") + "<xsl:template name=\"main\" visibility=\"public\"/>"), libs));
    }

    [Fact]
    public void Package_CannotBeImportedAndIsUnknownInXslt20()
    {
        var options = new XsltCompilerOptions
        {
            ProcessorVersion = XsltProcessorVersion.Xslt30,
            StylesheetResolver = uri => uri.AbsoluteUri.EndsWith("p.xsl", StringComparison.Ordinal) ? new MemoryStream(Encoding.UTF8.GetBytes(Pkg("", ""))) : null,
        };
        Assert.Equal("XTSE0165", T.Code(Sheet("<xsl:import href=\"p.xsl\"/>"), "<doc/>", null, options));
        Assert.Equal("XTSE0010", T.Code(Pkg("", ""), "<doc/>", null, new XsltCompilerOptions { ProcessorVersion = XsltProcessorVersion.Xslt20 }));
    }

    [Fact]
    public void StripSpace_IsPerPackage()
    {
        var libs = new Libs
        {
            [("urn:lib", "1.0")] = Pkg("name=\"urn:lib\"", "<xsl:strip-space elements=\"*\"/><xsl:function name=\"f:count\" visibility=\"public\"><xsl:sequence select=\"count(doc('d.xml')/*/text())\"/></xsl:function>"),
        };
        var main = Pkg("", "<xsl:use-package name=\"urn:lib\"/><xsl:template name=\"main\" visibility=\"public\"><xsl:value-of select=\"f:count(), count(doc('d.xml')/*/text())\"/></xsl:template>");
        var resolver = new Func<string, INode?>(uri => uri.EndsWith("d.xml", StringComparison.Ordinal) ? Xslt.XPath.Xdm.Nodes.XdmTreeBuilder.Parse("<d> <a/> </d>").Root : null);
        Assert.Equal("0 2", T.Out(main, "<doc/>", t => { t.InitialTemplate = new QName("", "main"); t.DocumentResolver = resolver; }, libs.Options()));
    }
}
