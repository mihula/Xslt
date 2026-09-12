using System.Text;
using Xslt.XPath;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Security;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.Transform.Tests.Security.Hostile;

/// <summary>
/// Regression tests for the red-team findings of docs/security-redteam.md that concern the compiler and the XML loaders:
/// RT-01 (static expressions run under the policy of the compilation) and RT-06 (DTD attribute defaults count against the entity cap).
/// </summary>
public sealed class RedTeamRegressionTests : IDisposable
{
    private const string SecretXml = "TOP-SECRET-XML", SecretJson = "TOP-SECRET-JSON", SecretText = "TOP-SECRET-TEXT";

    private readonly H.TempTree _tree = new();
    private readonly string _site, _outside;

    public RedTeamRegressionTests()
    {
        _site = _tree.Dir("site");
        _outside = _tree.Dir("outside");
        _tree.File("site/in.xml", "<d>in</d>");
        _tree.File("site/in.txt", "in text");
        _tree.File("outside/secret.xml", $"<secret>{SecretXml}</secret>");
        _tree.File("outside/secret.json", $"{{\"k\":\"{SecretJson}\"}}");
        _tree.File("outside/secret.txt", SecretText);
    }

    public void Dispose() => _tree.Dispose();

    private string Main => H.TempTree.Uri(Path.Combine(_site, "main.xsl"));
    private string OutsideDir => H.TempTree.Uri(_outside + Path.DirectorySeparatorChar);

    public static IEnumerable<object[]> Presets() =>
    [
        [SecurityPolicy.Restricted, "restricted", true],
        [SecurityPolicy.Legacy, "legacy", true],
        [SecurityPolicy.Permissive, "permissive", false],
    ];

    private static string Module(string decls, string body = "<out/>") =>
        $"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{H.Xsl}\">{decls}<xsl:template match=\"/\">{body}</xsl:template></xsl:stylesheet>";

    private string Run(string xsl, SecurityPolicy? policy)
    {
        try { return H.Out(xsl, policy, baseUri: Main); }
        catch (XPathErrorException e) { return e.ErrorCode; }
    }

    // ================================================================ RT-01: static expressions

    /// <summary>The static constructs of XSLT 3.0, each reading <c>{0}</c> (an expression that yields the secret as a string) at compile time and writing it to the result.</summary>
    public static IEnumerable<object[]> StaticConstructs()
    {
        foreach (var preset in Presets())
            foreach (var construct in new[] { "static-variable", "static-param", "use-when", "shadow-attribute", "xml-base" })
                yield return [preset[0], preset[1], preset[2], construct];
    }

    private string StaticSheet(string construct, string expr) => construct switch
    {
        "static-variable" => Module($"<xsl:variable name=\"x\" static=\"yes\" select=\"{expr}\"/>", "<out v=\"{$x}\"/>"),
        "static-param" => Module($"<xsl:param name=\"x\" static=\"yes\" select=\"{expr}\"/>", "<out v=\"{$x}\"/>"),
        "use-when" => Module("", $"<out><xsl:if test=\"true()\" use-when=\"starts-with({expr}, 'TOP-SECRET')\">TOP-SECRET-LEAKED</xsl:if></out>"),
        "shadow-attribute" => Module("", $"<out><xsl:value-of _select=\"'{{{expr}}}'\"/></out>"),
        // xml:base moves the static base URI of the expression; it must not move the readable root
        "xml-base" => Module($"<xsl:variable name=\"x\" static=\"yes\" xml:base=\"{OutsideDir}\" select=\"{expr.Replace("../outside/", "")}\"/>", "<out v=\"{$x}\"/>"),
        _ => throw new ArgumentException(construct),
    };

    [Theory, MemberData(nameof(StaticConstructs))]
    public void RT01_StaticExpression_Doc_FollowsThePolicyOfTheCompilation(SecurityPolicy policy, string name, bool denied, string construct)
    {
        string result = Run(StaticSheet(construct, "string(doc('../outside/secret.xml'))"), policy);
        if (denied) Assert.Equal("XSEC0001", result);
        else Assert.Contains("TOP-SECRET", result);
        _ = name;
    }

    [Theory, MemberData(nameof(StaticConstructs))]
    public void RT01_StaticExpression_JsonDoc_FollowsThePolicyOfTheCompilation(SecurityPolicy policy, string name, bool denied, string construct)
    {
        string result = Run(StaticSheet(construct, "string(json-doc('../outside/secret.json')?k)"), policy);
        if (denied) Assert.Equal("XSEC0001", result);
        else Assert.Contains("TOP-SECRET", result);
        _ = name;
    }

    [Theory, MemberData(nameof(StaticConstructs))]
    public void RT01_StaticExpression_UnparsedText_FollowsThePolicyOfTheCompilation(SecurityPolicy policy, string name, bool denied, string construct)
    {
        string result = Run(StaticSheet(construct, "string(unparsed-text('../outside/secret.txt'))"), policy);
        if (denied) Assert.Equal("XSEC0001", result);
        else Assert.Contains("TOP-SECRET", result);
        _ = name;
    }

    [Fact]
    public void RT01_DefaultOptions_AStaticExpressionCannotReadOutsideTheStylesheetDirectory() =>
        Assert.Equal("XSEC0001", Run(StaticSheet("static-variable", "string(doc('../outside/secret.xml'))"), null));

    [Theory, MemberData(nameof(Presets))]
    public void RT01_StaticExpression_ReadsBelowTheStylesheetDirectory(SecurityPolicy policy, string name, bool denied)
    {
        Assert.Equal("<out v=\"in\"/>", Run(StaticSheet("static-variable", "string(doc('in.xml'))"), policy));
        Assert.Equal("<out v=\"in text\"/>", Run(StaticSheet("static-variable", "unparsed-text('in.txt')"), policy));
        // a document is loaded once per compilation
        Assert.Equal("<out v=\"true\"/>", Run(StaticSheet("static-variable", "doc('in.xml') is doc('in.xml')"), policy));
        _ = (name, denied);
    }

    [Fact]
    public void RT01_CompileOnly_TheErrorTextOfALaterDeclaration_CannotCarryFileContent()
    {
        // The second channel of the finding: no run and no output, the content travels in the text of a compile error (XTSE0165 of xsl:include).
        string xsl = Module("<xsl:variable name=\"x\" static=\"yes\" select=\"string(doc('../outside/secret.xml'))\"/><xsl:include _href=\"{$x}.xsl\"/>");
        foreach (var policy in new[] { SecurityPolicy.Restricted, SecurityPolicy.Legacy })
        {
            var e = Assert.ThrowsAny<XPathErrorException>(() => T.Compile(xsl, new XsltCompilerOptions { Security = XsltSecurityOptions.From(policy) }, Main));
            Assert.Equal("XSEC0001", e.ErrorCode);
            Assert.DoesNotContain("TOP-SECRET", e.Message);
        }
        var restricted = Assert.ThrowsAny<XPathErrorException>(() => T.Compile(xsl, new XsltCompilerOptions { Security = XsltSecurityOptions.From(SecurityPolicy.Restricted) }, Main));
        Assert.DoesNotContain(_tree.Root, restricted.Message, StringComparison.OrdinalIgnoreCase);   // RedactPaths
        Assert.DoesNotContain(new Uri(_tree.Root).AbsolutePath, restricted.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void RT01_StaticExpression_ParseXml_UsesTheEntityCapOfThePolicy()
    {
        var sb = new StringBuilder("<!DOCTYPE lolz [<!ENTITY lol 'lollollollollollollollollollol'>");
        for (int i = 1; i <= 9; i++) sb.Append($"<!ENTITY lol{i} '{string.Concat(Enumerable.Repeat($"&lol{(i == 1 ? "" : (i - 1).ToString())};", 10))}'>");
        string laughs = H.AttrEscape(sb.Append("]><lolz>&lol9;</lolz>").ToString());
        var small = H.Limited(l => l with { MaxEntityCharacters = 1000 });
        string doc = H.AttrEscape("<!DOCTYPE a [<!ENTITY e '" + new string('y', 5000) + "'>]><a>&e;</a>");
        // 5000 characters from an entity: within the preset's cap, above a cap of 1000 (before the fix the compile-time parser ignored the policy)
        Assert.Equal("<out v=\"5000\"/>", Run(StaticSheet("static-variable", $"string-length(parse-xml(&quot;{doc}&quot;))"), SecurityPolicy.Restricted));
        Assert.Equal("FODC0006", Run(StaticSheet("static-variable", $"string-length(parse-xml(&quot;{doc}&quot;))"), small));
        Assert.Equal("FODC0006", H.TimeBoxed(TimeSpan.FromSeconds(20), () => Run(StaticSheet("static-variable", $"string-length(parse-xml(&quot;{laughs}&quot;))"), SecurityPolicy.Restricted), "static parse-xml"));
    }

    [Fact]
    public void RT01_StaticExpression_RegexTimeoutOfThePolicyApplies()
    {
        var policy = H.Limited(l => l with { RegexMatchTimeout = TimeSpan.FromMilliseconds(200) });
        string xsl = Module("", "<out><xsl:if test=\"true()\" use-when=\"matches('aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaab', '^(a+)+$')\">x</xsl:if></out>");
        Assert.Equal("XSEC0006", H.TimeBoxed(TimeSpan.FromSeconds(20), () => Run(xsl, policy), "static regex"));
    }

    // ================================================================ RT-06: DTD attribute defaults

    /// <summary>A small document whose DTD gives every <c>a</c> element a default attribute: <paramref name="length"/> x <paramref name="count"/> characters after parsing.</summary>
    private static string AttributeDefaults(int length, int count) =>
        $"<!DOCTYPE r [<!ATTLIST a x CDATA \"{new string('D', length)}\">]><r>{H.Rep("<a/>", count)}</r>";

    [Theory, MemberData(nameof(Presets))]
    public void RT06_Doc_AttributeDefaultsAboveTheEntityCap_AreRefused(SecurityPolicy policy, string name, bool denied)
    {
        // 14 KB of input, 4 000 000 characters of attribute values: above the cap of 1 000 000 that every preset sets
        string uri = H.TempTree.Uri(_tree.File("site/attdef.xml", AttributeDefaults(2000, 2000)));
        string sheet = H.Sheet($"<xsl:value-of select=\"count(doc('{uri}')//a/@x)\"/>");
        Assert.Equal("FODC0002", Run(sheet, policy));
        _ = (name, denied);
    }

    [Theory, MemberData(nameof(Presets))]
    public void RT06_ParseXml_AttributeDefaultsAboveTheEntityCap_AreRefused(SecurityPolicy policy, string name, bool denied)
    {
        string sheet = H.Sheet("<xsl:value-of select=\"count(parse-xml('&lt;!DOCTYPE r [&lt;!ATTLIST a x CDATA &quot;' || string-join((1 to 2000) ! 'D') || '&quot;>]>&lt;r>' || string-join((1 to 2000) ! '&lt;a/>') || '&lt;/r>')//a/@x)\"/>");
        Assert.Equal("FODC0006", Run(sheet, policy));
        _ = (name, denied);
    }

    [Theory, MemberData(nameof(Presets))]
    public void RT06_SourceDocument_AttributeDefaultsAboveTheEntityCap_AreRefused(SecurityPolicy policy, string name, bool denied)
    {
        string uri = H.TempTree.Uri(_tree.File("site/attdef-sd.xml", AttributeDefaults(2000, 2000)));
        string sheet = H.Sheet($"<xsl:source-document href=\"{uri}\"><xsl:value-of select=\"count(//a/@x)\"/></xsl:source-document>");
        Assert.Equal("FODC0002", Run(sheet, policy));
        _ = (name, denied);
    }

    [Fact]
    public void RT06_TheErrorIsAnOrdinaryCatchableDocumentError()
    {
        // Decision S3 = A: a document over the cap is FODC0002/FODC0006 (catchable), not an XSEC code and never an OutOfMemoryException.
        string uri = H.TempTree.Uri(_tree.File("site/attdef2.xml", AttributeDefaults(2000, 2000)));
        Assert.Equal("caught", H.TryCode($"<xsl:value-of select=\"count(doc('{uri}')//a)\"/>", SecurityPolicy.Restricted, baseUri: Main));
    }

    [Fact]
    public void RT06_AttributeDefaultsWithinTheCap_StillLoad_AndTheCapIsConfigurable()
    {
        string uri = H.TempTree.Uri(_tree.File("site/attdef3.xml", AttributeDefaults(100, 50)));
        string sheet = H.Sheet($"<xsl:value-of select=\"sum(doc('{uri}')//a/string-length(@x))\"/>");
        Assert.Equal("5000", Run(sheet, SecurityPolicy.Restricted));
        Assert.Equal("FODC0002", Run(sheet, H.Limited(l => l with { MaxEntityCharacters = 1000 })));
        string big = H.TempTree.Uri(_tree.File("site/attdef4.xml", AttributeDefaults(2000, 2000)));
        string bigSheet = H.Sheet($"<xsl:value-of select=\"sum(doc('{big}')//a/string-length(@x))\"/>");
        Assert.Equal("4000000", Run(bigSheet, H.Limited(l => l with { MaxEntityCharacters = null })));   // the host removed the cap
        // attributes written in the document are not defaults: they are bounded by the size of the input and not counted
        string written = H.TempTree.Uri(_tree.File("site/written.xml", $"<!DOCTYPE r [<!ATTLIST a y CDATA \"d\">]><r>{H.Rep($"<a x=\"{new string('W', 1000)}\"/>", 1500)}</r>"));
        Assert.Equal("1500000", Run(H.Sheet($"<xsl:value-of select=\"sum(doc('{written}')//a/string-length(@x))\"/>"), SecurityPolicy.Restricted));
    }

    [Fact]
    public void RT06_TreeBuilder_WithDtdAllowed_AppliesTheParserDefaultCap()
    {
        // A host that parses with AllowDtd and no policy gets the cap of the XML parser itself (10 000 000 characters from entities), applied to attribute defaults too.
        var options = new XdmTreeBuilderOptions { AllowDtd = true };
        Assert.NotNull(XdmTreeBuilder.Parse(AttributeDefaults(100, 50), options).Root);
        Assert.Throws<System.Xml.XmlException>(() => XdmTreeBuilder.Parse(AttributeDefaults(3000, 4000), options));   // 12 000 000 characters
    }

    // ================================================================ RT-02: fn:transform in a static expression, and without any policy

    [Theory, MemberData(nameof(StaticConstructs))]
    public void RT02_StaticExpression_FnTransform_FollowsTheFeatureSwitchOfTheCompilation(SecurityPolicy policy, string name, bool denied, string construct)
    {
        _ = name;
        string call = "string(transform(map{ 'delivery-format': 'serialized', 'stylesheet-text': '&lt;xsl:stylesheet version=''3.0'' xmlns:xsl=''http://www.w3.org/1999/XSL/Transform''>&lt;xsl:template name=''xsl:initial-template''>TOP-SECRET-RAN&lt;/xsl:template>&lt;/xsl:stylesheet>', 'initial-template': QName('http://www.w3.org/1999/XSL/Transform', 'initial-template') })?output)";
        string result = Run(StaticSheet(construct, call), policy);
        if (policy == SecurityPolicy.Restricted) Assert.Equal("XSEC0005", result);   // the switch of the compilation's policy, not Legacy
        else if (construct != "use-when") Assert.Contains("TOP-SECRET-RAN", result);   // use-when only yields a boolean here
        _ = denied;
    }

    [Fact]
    public void RT02_ContextWithoutAnyPolicy_FnTransform_IsDisabled_NotLegacy()
    {
        _ = new XsltCompiler();   // installs the fn:transform hook
        var sc = StaticContext.CreateBuilder().LanguageVersion(XPathLanguageVersion.XPath31).Build();
        var ctx = new DynamicContext((IItem?)null) { Static = sc };
        var e = Assert.ThrowsAny<XPathErrorException>(() => XPathExpression.Compile("transform(map{ 'stylesheet-text': '<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"http://www.w3.org/1999/XSL/Transform\"/>' })", sc).Evaluate(ctx).First);
        Assert.Equal("XSEC0005", e.ErrorCode);
    }
}
