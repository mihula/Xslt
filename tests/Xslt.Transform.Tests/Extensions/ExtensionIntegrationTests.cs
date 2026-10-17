using System.Text;
using Xslt.Transform.Packages;
using Xslt.XPath.Extensions;
using Xslt.XPath.Xdm;
using Xslt.XPath;

namespace Xslt.Transform.Tests.Extensions;

/// <summary>Package EX3: host extension functions in the XSLT compiler: calls, function-available, use-when, override-extension-function, packages, errors.</summary>
public class ExtensionIntegrationTests
{
    private const string Ns = "urn:acme:fn";
    private static int _calls;
    private static string Fail(Exception e) => throw e;

    private static ExtensionFunctionSet Set() => new ExtensionFunctionSetBuilder()
        .Function(Ns, "upper", (string s) => s.ToUpperInvariant(), o => o.Deterministic())
        .Function(Ns, "twice", (long n) => n * 2, o => o.Deterministic())
        .Function(Ns, "counter", () => (long)Interlocked.Increment(ref _calls))   // not deterministic
        .Function(Ns, "boom", new Func<string, string>(s => Fail(new InvalidOperationException("secret-" + s))))
        .Function(Ns, "code", new Func<string, string>(s => Fail(new XPathDynamicException("ACME0001", "own " + s))))
        .RawFunction(Ns, "count-args", 0, -1, (_, a) => XsInteger.Of(a.Length))
        .Function(Ns, "clash", (string s) => "host:" + s, o => o.Deterministic())
        .Build();

    private static XsltCompilerOptions Opts(XsltProcessorVersion v = XsltProcessorVersion.Xslt20) => new() { ExtensionFunctions = Set(), ProcessorVersion = v };

    private static string Sheet(string body, string version = "2.0", string decls = "") =>
        $"<xsl:stylesheet version=\"{version}\" xmlns:xsl=\"{T.XslNs}\" xmlns:a=\"{Ns}\" xmlns:err=\"http://www.w3.org/2005/xqt-errors\" exclude-result-prefixes=\"a err\">{decls}<xsl:template match=\"/\">{body}</xsl:template></xsl:stylesheet>";

    private static string Out(string body, string version = "2.0", string decls = "") =>
        T.Out(Sheet(body, version, decls), options: Opts(version == "3.0" ? XsltProcessorVersion.Xslt30 : XsltProcessorVersion.Xslt20));

    private static string? Code(string body, string version = "2.0", string decls = "", XsltCompilerOptions? o = null) =>
        T.Code(Sheet(body, version, decls), options: o ?? Opts(version == "3.0" ? XsltProcessorVersion.Xslt30 : XsltProcessorVersion.Xslt20));

    [Fact]
    public void FunctionIsCalledFromTheStylesheet()
    {
        Assert.Equal("ABC 14 3", Out("<xsl:value-of select=\"a:upper('abc'), a:twice(7), a:count-args(1, 2, 3)\"/>"));
        Assert.Equal("ABC", Out("<xsl:value-of select=\"a:upper('abc')\"/>", "3.0"));
    }

    [Fact]
    public void UnregisteredFunctionIsStillXPST0017_AndNoOptionChangesNothing()
    {
        Assert.Equal("XPST0017", T.Code(Sheet("<xsl:value-of select=\"a:upper('x')\"/>")));
        Assert.Equal("XPST0017", T.Code(Sheet("<xsl:value-of select=\"a:upper('x')\"/>"), options: new XsltCompilerOptions { ExtensionFunctions = ExtensionFunctionSet.Empty }));
        Assert.Equal("XPST0017", Code("<xsl:value-of select=\"a:nothing('x')\"/>"));
        Assert.Equal("XPST0017", Code("<xsl:value-of select=\"a:upper('x', 'y')\"/>"));
        Assert.Null(new XsltCompilerOptions().ActiveExtensionFunctions);
        Assert.Null(new XsltCompilerOptions { ExtensionFunctions = ExtensionFunctionSet.Empty }.ActiveExtensionFunctions);
    }

    [Fact]
    public void FunctionAvailableSeesRegisteredFunctions()
    {
        Assert.Equal("true false true false", Out("<xsl:value-of select=\"function-available('a:upper'), function-available('a:nothing'), function-available('a:upper', 1), function-available('a:upper', 2)\"/>"));
        Assert.Equal("yes", Out("<xsl:choose><xsl:when test=\"function-available('a:upper')\">yes</xsl:when><xsl:otherwise>no</xsl:otherwise></xsl:choose>"));
        Assert.Equal("true", Out("<xsl:value-of select=\"function-available('a:count-args', 7)\"/>"));
    }

    [Fact]
    public void FunctionLookupAndFunctionItemsSeeTheFunction()
    {
        Assert.Equal("ABC", Out("<xsl:value-of select=\"function-lookup(QName('urn:acme:fn', 'upper'), 1)('abc')\"/>", "3.0"));
        Assert.Equal("ABC", Out("<xsl:value-of select=\"a:upper#1('abc')\"/>", "3.0"));
    }

    [Fact]
    public void UseWhen_DeterministicFunctionIsCalledAtCompileTime()
    {
        Assert.Equal("kept", Out("<xsl:if test='true()' use-when=\"a:upper('x') = 'X'\">kept</xsl:if><xsl:if test='true()' use-when=\"a:upper('x') = 'Y'\">dropped</xsl:if>"));
        Assert.Equal("kept", Out("<xsl:if test='true()' use-when=\"function-available('a:upper') and a:twice(2) = 4\">kept</xsl:if>"));
    }

    [Fact]
    public void UseWhen_NonDeterministicFunctionIsAvailableButNotCallable()
    {
        Assert.Equal("kept", Out("<xsl:if test='true()' use-when=\"function-available('a:counter')\">kept</xsl:if>"));
        Assert.Equal("XEXT0003", Code("<xsl:if test='true()' use-when=\"a:counter() gt 0\">x</xsl:if>"));
        // a guarded call is never evaluated
        Assert.Equal("kept", Out("<xsl:if test='true()' use-when=\"function-available('a:counter') and (not(function-available('a:counter')) or true())\">kept</xsl:if>"));
        // raw functions are not deterministic by default
        Assert.Equal("XEXT0003", Code("<xsl:if test='true()' use-when=\"a:count-args(1) = 1\">x</xsl:if>"));
        // outside use-when the call works
        Assert.Equal("1", Out("<xsl:value-of select=\"a:count-args(1)\"/>"));
    }

    [Fact]
    public void UseWhen_StaticVariableCanCallADeterministicFunction()
    {
        Assert.Equal("ABC", Out("<xsl:value-of select=\"$v\"/>", "3.0", "<xsl:variable name=\"v\" static=\"yes\" select=\"a:upper('abc')\"/>"));
    }

    [Fact]
    public void UseWhen_WithoutTheSetFunctionAvailableIsFalse() =>
        Assert.Equal("", T.Out(Sheet("<xsl:if test='true()' use-when=\"function-available('a:upper')\">kept</xsl:if>")));

    [Fact]
    public void BackwardsCompatibleMode_FallbackStaysForUnknownAndWrongArity()
    {
        string sheet(string expr) => Sheet($"<xsl:value-of select=\"{expr}\"/>", "1.0");
        Assert.Equal("ABC", T.Out(sheet("a:upper('abc')"), options: Opts()));
        Assert.Equal("XTDE1425", T.Code(sheet("a:nothing('abc')"), options: Opts()));
        Assert.Equal("XTDE1425", T.Code(sheet("a:upper('abc', 1)"), options: Opts()));
        // function-available guards the fallback, as in W3C extension-functions-0101
        Assert.Equal("ok", T.Out(Sheet("<xsl:choose><xsl:when test=\"function-available('a:nothing')\"><xsl:value-of select=\"a:nothing(1)\"/></xsl:when><xsl:otherwise>ok</xsl:otherwise></xsl:choose>", "1.0"), options: Opts()));
    }

    // ---------------------------------------------------------------- override-extension-function

    private static string Clash(string attrs, string version = "2.0") =>
        $"<xsl:function name=\"a:clash\" {attrs}><xsl:param name=\"s\"/><xsl:sequence select=\"concat('sheet:', $s)\"/></xsl:function>";

    [Fact]
    public void Override_DefaultAndYes_StylesheetFunctionWins()
    {
        const string call = "<xsl:value-of select=\"a:clash('x')\"/>";
        Assert.Equal("sheet:x", Out(call, "2.0", Clash("")));
        Assert.Equal("sheet:x", Out(call, "2.0", Clash("override=\"yes\"")));
        Assert.Equal("sheet:x", Out(call, "3.0", Clash("override-extension-function=\"yes\"")));
    }

    [Fact]
    public void Override_No_HostFunctionWins_AndTheDeclarationIsDropped()
    {
        const string call = "<xsl:value-of select=\"a:clash('x')\"/>";
        Assert.Equal("host:x", Out(call, "2.0", Clash("override=\"no\"")));
        Assert.Equal("host:x", Out(call, "3.0", Clash("override-extension-function=\"no\"")));
        Assert.Equal("host:x", Out("<xsl:value-of select=\"a:clash#1('x')\"/>", "3.0", Clash("override-extension-function=\"no\"")));
        // without a host function of that name the declaration stays in force
        Assert.Equal("sheet:x", T.Out(Sheet(call, "2.0", Clash("override=\"no\""))));
    }

    [Fact]
    public void Override_No_OnlyAppliesToTheSameNameAndArity()
    {
        var decls = "<xsl:function name=\"a:clash\" override-extension-function=\"no\"><xsl:param name=\"s\"/><xsl:param name=\"t\"/><xsl:sequence select=\"'two'\"/></xsl:function>";
        Assert.Equal("two", Out("<xsl:value-of select=\"a:clash('x', 'y')\"/>", "3.0", decls));
    }

    [Fact]
    public void Override_ConflictingAttributesStayXTSE0020()
    {
        Assert.Equal("XTSE0020", Code("", "3.0", Clash("override=\"yes\" override-extension-function=\"no\"")));
    }

    // ---------------------------------------------------------------- errors

    [Fact]
    public void HostException_IsXEXT0001_AndCatchableByXslTry()
    {
        Assert.Equal("XEXT0001", Code("<xsl:value-of select=\"a:boom('k')\"/>", "3.0"));
        Assert.Equal("XEXT0001", Out("<xsl:try><xsl:value-of select=\"a:boom('k')\"/><xsl:catch><xsl:value-of select=\"local-name-from-QName($err:code)\"/></xsl:catch></xsl:try>", "3.0"));
        // the message names the function and the exception type, never the host message
        var msg = Out("<xsl:try><xsl:value-of select=\"a:boom('k')\"/><xsl:catch><xsl:value-of select=\"$err:description\"/></xsl:catch></xsl:try>", "3.0");
        Assert.Contains("InvalidOperationException", msg);
        Assert.DoesNotContain("secret-k", msg);
    }

    [Fact]
    public void HostXPathException_KeepsItsCode()
    {
        Assert.Equal("ACME0001", Code("<xsl:value-of select=\"a:code('k')\"/>", "3.0"));
        Assert.Equal("ACME0001", Out("<xsl:try><xsl:value-of select=\"a:code('k')\"/><xsl:catch><xsl:value-of select=\"local-name-from-QName($err:code)\"/></xsl:catch></xsl:try>", "3.0"));
    }

    // ---------------------------------------------------------------- packages

    private static string Pkg(string attrs, string body) =>
        $"<xsl:package version=\"3.0\" xmlns:xsl=\"{T.XslNs}\" xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" xmlns:a=\"{Ns}\" exclude-result-prefixes=\"xs a\" {attrs}>{body}</xsl:package>";

    private static XsltCompilerOptions PackageOptions(string lib) => new()
    {
        ProcessorVersion = XsltProcessorVersion.Xslt30,
        ExtensionFunctions = Set(),
        PackageResolver = name => name == "urn:lib"
            ? [new XsltPackageSource("urn:lib", "1.0", new Uri("file:///test/lib.xsl"), () => new MemoryStream(Encoding.UTF8.GetBytes(lib)))]
            : [],
    };

    private static string RunPackage(string main, string lib) =>
        T.Out(main, "<doc/>", t => t.InitialTemplate = new QName("", "main"), PackageOptions(lib));

    [Fact]
    public void Packages_UsedPackageAndUsingPackageBothSeeTheFunctions()
    {
        var lib = Pkg("name=\"urn:lib\" package-version=\"1.0\"", "<xsl:function name=\"a:wrap\" visibility=\"public\"><xsl:param name=\"s\"/><xsl:sequence select=\"'[' || a:upper($s) || ']'\"/></xsl:function>");
        var main = Pkg("", "<xsl:use-package name=\"urn:lib\"/><xsl:template name=\"main\" visibility=\"public\"><xsl:value-of select=\"a:wrap('x') || a:upper('y') || function-available('a:upper')\"/></xsl:template>");
        Assert.Equal("[X]Ytrue", RunPackage(main, lib));
    }

    [Fact]
    public void Packages_HostWinsDecisionTravelsWithTheFunction()
    {
        var lib = Pkg("name=\"urn:lib\" package-version=\"1.0\"", "<xsl:function name=\"a:clash\" visibility=\"public\" override-extension-function=\"no\"><xsl:param name=\"s\"/><xsl:sequence select=\"'lib:' || $s\"/></xsl:function>");
        var main = Pkg("", "<xsl:use-package name=\"urn:lib\"/><xsl:template name=\"main\" visibility=\"public\"><xsl:value-of select=\"a:clash('x')\"/></xsl:template>");
        Assert.Equal("host:x", RunPackage(main, lib));
        var lib2 = lib.Replace(" override-extension-function=\"no\"", "");
        Assert.Equal("lib:x", RunPackage(main, lib2));
    }

    // ---------------------------------------------------------------- concurrency and cost

    [Fact]
    public void OneExecutable_RunsConcurrently()
    {
        var exe = T.Compile(Sheet("<xsl:value-of select=\"concat(a:upper('ab'), a:twice(21), string(a:counter() gt 0))\"/>"), Opts());
        var results = new string[16];
        Parallel.For(0, results.Length, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i =>
        {
            for (int k = 0; k < 20; k++)
            {
                var t = exe.CreateTransformation();
                t.InitialContextItem = Xslt.XPath.Xdm.Nodes.XdmTreeBuilder.Parse("<doc/>").Root;
                var r = t.Transform();
                results[i] = r.Serialize(r.Serialization with { OmitXmlDeclaration = true });
            }
        });
        Assert.All(results, r => Assert.Equal("AB42true", r));
    }

    [Fact]
    public void DefaultPath_SameOutputWithAndWithoutTheOption()
    {
        const string body = "<xsl:value-of select=\"string-join(for $i in 1 to 5 return string($i * 2), ',')\"/>";
        Assert.Equal(T.Out(Sheet(body)), T.Out(Sheet(body), options: Opts()));
    }
}
