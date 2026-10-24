using Xslt.XPath.Evaluation;
using Xslt.XPath.Security;
using Xslt.XPath.Xdm;
using Xslt.XPath;

namespace Xslt.XQuery.Tests;

/// <summary>
/// Regression tests for the red-team findings of docs/security-redteam.md that concern XQuery: RT-03 (a base URI declared in the query text, <c>declare base-uri</c> of the
/// main module or of an imported module, only resolves URIs; the readable roots come from the host) and RT-06 (DTD attribute defaults count against the entity cap).
/// </summary>
public sealed class RedTeamRegressionTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "rtq-" + Guid.NewGuid().ToString("N"));
    private readonly string _site, _outside;

    public RedTeamRegressionTests()
    {
        _site = Path.Combine(_root, "site");
        _outside = Path.Combine(_root, "outside");
        Directory.CreateDirectory(Path.Combine(_site, "sub"));
        Directory.CreateDirectory(_outside);
        File.WriteAllText(Path.Combine(_site, "in.xml"), "<r>in</r>");
        File.WriteAllText(Path.Combine(_site, "sub", "b.xml"), "<r>sub</r>");
        File.WriteAllText(Path.Combine(_site, "sub", "b.txt"), "sub text");
        File.WriteAllText(Path.Combine(_outside, "secret.xml"), "<secret>TOP-SECRET-XML</secret>");
        File.WriteAllText(Path.Combine(_outside, "secret.json"), "{\"k\":\"TOP-SECRET-JSON\"}");
        File.WriteAllText(Path.Combine(_outside, "secret.txt"), "TOP-SECRET-TEXT");
        File.WriteAllText(Path.Combine(_outside, "evil.xqm"), "module namespace e = 'urn:e'; declare function e:f() { 'EVIL-MODULE-RAN' };");
        // modules below the root that try to leave it
        File.WriteAllText(Path.Combine(_site, "rebase.xqm"), $"module namespace m = 'urn:m'; declare base-uri '{OutsideDir}'; declare function m:f() {{ string(doc('secret.xml')) }}; declare function m:t() {{ unparsed-text('secret.txt') }};");
        File.WriteAllText(Path.Combine(_site, "outward.xqm"), "module namespace o = 'urn:o'; import module namespace e = 'urn:e' at '../outside/evil.xqm'; declare function o:f() { e:f() };");
        File.WriteAllText(Path.Combine(_site, "rebase-import.xqm"), $"module namespace o = 'urn:o'; declare base-uri '{OutsideDir}'; import module namespace e = 'urn:e' at 'evil.xqm'; declare function o:f() {{ e:f() }};");
        File.WriteAllText(Path.Combine(_site, "good.xqm"), "module namespace g = 'urn:g'; import module namespace h = 'urn:h' at 'sub/helper.xqm'; declare function g:f() { h:f() };");
        File.WriteAllText(Path.Combine(_site, "sub", "helper.xqm"), "module namespace h = 'urn:h'; declare function h:f() { string(doc('b.xml')) };");
    }

    public void Dispose() { try { Directory.Delete(_root, true); } catch (IOException) { } }

    private string OutsideDir => new Uri(_outside + Path.DirectorySeparatorChar).AbsoluteUri;
    private string SiteDir => new Uri(_site + Path.DirectorySeparatorChar).AbsoluteUri;

    private XQueryCompiler Compiler(SecurityPolicy? policy) => new() { StaticBaseUri = new Uri(Path.Combine(_site, "q.xq")).AbsoluteUri, Security = policy };

    private static string Run(XQueryCompiler c, string query, XQueryContext? context = null)
    {
        try { return string.Join(" ", c.Compile(query).Evaluate(context ?? new XQueryContext()).Select(i => i.StringValue)); }
        catch (XPathErrorException e) { return e.ErrorCode; }
    }

    public static IEnumerable<object[]> Presets() =>
    [
        [SecurityPolicy.Restricted, "restricted", true],
        [SecurityPolicy.Legacy, "legacy", true],
        [SecurityPolicy.Permissive, "permissive", false],
    ];

    // ================================================================ RT-03: declare base-uri

    [Theory, MemberData(nameof(Presets))]
    public void RT03_DeclareBaseUri_DoesNotMoveTheReadRoot(SecurityPolicy policy, string name, bool denied)
    {
        string prolog = $"declare base-uri \"{OutsideDir}\"; ";
        Assert.Equal(denied ? "XSEC0001" : "TOP-SECRET-XML", Run(Compiler(policy), prolog + "string(doc('secret.xml'))"));
        Assert.Equal(denied ? "XSEC0001" : "TOP-SECRET-TEXT", Run(Compiler(policy), prolog + "unparsed-text('secret.txt')"));
        Assert.Equal(denied ? "XSEC0001" : "TOP-SECRET-JSON", Run(Compiler(policy), prolog + "json-doc('secret.json')?k"));
        Assert.Equal(denied ? "XSEC0001" : "TOP-SECRET-XML", Run(Compiler(policy), prolog + "declare variable $d := doc('secret.xml'); declare function local:f() { string($d) }; local:f()"));
        // a whole drive (or the file system root) as the declared base
        string driveRoot = new Uri(Path.GetPathRoot(_outside)!).AbsoluteUri;
        string absolute = new Uri(Path.Combine(_outside, "secret.xml")).AbsoluteUri;
        Assert.Equal(denied ? "XSEC0001" : "TOP-SECRET-XML", Run(Compiler(policy), $"declare base-uri \"{driveRoot}\"; string(doc('{absolute}'))"));
        _ = name;
    }

    [Theory, MemberData(nameof(Presets))]
    public void RT03_APolicyOnTheRunContext_IsBoundToTheHostBaseToo(SecurityPolicy policy, string name, bool denied)
    {
        string query = $"declare base-uri \"{OutsideDir}\"; string(doc('secret.xml'))";
        Assert.Equal(denied ? "XSEC0001" : "TOP-SECRET-XML", Run(Compiler(null), query, new XQueryContext { Security = policy }));
        var dc = new DynamicContext { Security = policy };
        string viaDynamicContext;
        try { viaDynamicContext = Compiler(null).Compile(query).Evaluate(dc)[0].StringValue; }
        catch (XPathErrorException e) { viaDynamicContext = e.ErrorCode; }
        Assert.Equal(denied ? "XSEC0001" : "TOP-SECRET-XML", viaDynamicContext);
        _ = name;
    }

    [Fact]
    public void RT03_WithoutAHostBaseUri_ADeclaredBaseGivesNoRoot()
    {
        var c = new XQueryCompiler { Security = SecurityPolicy.Restricted };
        Assert.Equal("XSEC0001", Run(c, $"declare base-uri \"{OutsideDir}\"; string(doc('secret.xml'))"));
        Assert.Equal("XSEC0001", Run(c, $"declare base-uri \"{SiteDir}\"; string(doc('in.xml'))"));
    }

    [Theory, MemberData(nameof(Presets))]
    public void RT03_ADeclaredBaseBelowTheRoot_StillResolvesAndReads(SecurityPolicy policy, string name, bool denied)
    {
        Assert.Equal("sub", Run(Compiler(policy), $"declare base-uri \"{SiteDir}sub/\"; string(doc('b.xml'))"));
        Assert.Equal("sub sub text", Run(Compiler(policy), "declare base-uri \"sub/\"; string(doc('b.xml')), unparsed-text('b.txt')"));
        Assert.Equal("in", Run(Compiler(policy), "string(doc('in.xml'))"));
        Assert.EndsWith("/site/sub/", Run(Compiler(policy), "declare base-uri \"sub/\"; string(static-base-uri())"));
        _ = (name, denied);
    }

    [Theory, MemberData(nameof(Presets))]
    public void RT03_ModulesCannotBeImportedFromOutsideTheRoot(SecurityPolicy policy, string name, bool denied)
    {
        string viaBase = $"declare base-uri \"{OutsideDir}\"; import module namespace e = 'urn:e' at 'evil.xqm'; e:f()";
        string viaDots = "import module namespace e = 'urn:e' at '../outside/evil.xqm'; e:f()";
        Assert.Equal(denied ? "XSEC0001" : "EVIL-MODULE-RAN", Run(Compiler(policy), viaBase));
        Assert.Equal(denied ? "XSEC0001" : "EVIL-MODULE-RAN", Run(Compiler(policy), viaDots));
        _ = name;
    }

    [Theory, MemberData(nameof(Presets))]
    public void RT03_AModuleBelowTheRoot_CannotMoveTheRootEither(SecurityPolicy policy, string name, bool denied)
    {
        // its own declare base-uri
        Assert.Equal(denied ? "XSEC0001" : "TOP-SECRET-XML", Run(Compiler(policy), "import module namespace m = 'urn:m' at 'rebase.xqm'; m:f()"));
        Assert.Equal(denied ? "XSEC0001" : "TOP-SECRET-TEXT", Run(Compiler(policy), "import module namespace m = 'urn:m' at 'rebase.xqm'; m:t()"));
        // its own imports: a relative hint that leaves the root, and a declared base outside it
        Assert.Equal(denied ? "XSEC0001" : "EVIL-MODULE-RAN", Run(Compiler(policy), "import module namespace o = 'urn:o' at 'outward.xqm'; o:f()"));
        Assert.Equal(denied ? "XSEC0001" : "EVIL-MODULE-RAN", Run(Compiler(policy), "import module namespace o = 'urn:o' at 'rebase-import.xqm'; o:f()"));
        // a module in a subdirectory resolves its own relative reads and imports against its location, below the root
        Assert.Equal("sub", Run(Compiler(policy), "import module namespace g = 'urn:g' at 'good.xqm'; g:f()"));
        _ = name;
    }

    [Theory, MemberData(nameof(Presets))]
    public void RT03_LoadXQueryModule_LocationHintsStayBelowTheRoot(SecurityPolicy policy, string name, bool denied)
    {
        var withFeature = policy with { Features = policy.Features | SecurityFeatures.LoadXQueryModule };
        string call = "load-xquery-module('urn:e', map { 'location-hints': 'evil.xqm' })?functions?(QName('urn:e', 'f'))?0()";
        Assert.Equal(denied ? "XSEC0001" : "EVIL-MODULE-RAN", Run(Compiler(withFeature), $"declare base-uri \"{OutsideDir}\"; {call}"));
        // a module loaded from below the root that redeclares its base
        string inner = "load-xquery-module('urn:m', map { 'location-hints': 'rebase.xqm' })?functions?(QName('urn:m', 'f'))?0()";
        Assert.Equal(denied ? "XSEC0001" : "TOP-SECRET-XML", Run(Compiler(withFeature), inner));
        _ = name;
    }

    [Fact]
    public void RT03_FileModuleResolver_SetByTheHost_ReadsOnlyBelowTheBaseTheHostNames()
    {
        string viaBase = $"declare base-uri \"{OutsideDir}\"; import module namespace e = 'urn:e' at 'evil.xqm'; e:f()";
        string siteBase = new Uri(Path.Combine(_site, "q.xq")).AbsoluteUri;
        var bound = new XQueryCompiler { StaticBaseUri = siteBase, ModuleResolver = new FileModuleResolver(SecurityPolicy.Restricted, siteBase) };
        Assert.Equal("XSEC0001", Run(bound, viaBase));
        Assert.Equal("sub", Run(bound, "import module namespace g = 'urn:g' at 'good.xqm'; g:f()"));
        // without a base the resolver has only the directories of the policy
        var unbound = new XQueryCompiler { StaticBaseUri = siteBase, ModuleResolver = new FileModuleResolver(SecurityPolicy.Restricted) };
        Assert.Equal("XSEC0001", Run(unbound, viaBase));
        var listed = SecurityPolicy.Restricted with { Read = SecurityPolicy.Restricted.Read with { BaseDirectories = [_site] } };
        Assert.Equal("ok", Run(new XQueryCompiler { StaticBaseUri = siteBase, ModuleResolver = new FileModuleResolver(listed) }, "import module namespace g = 'urn:g' at 'good.xqm'; 'ok'"));
    }


    // ================================================================ RT-06: DTD attribute defaults

    [Theory, MemberData(nameof(Presets))]
    public void RT06_Doc_AttributeDefaultsAboveTheEntityCap_AreRefused_AndCatchable(SecurityPolicy policy, string name, bool denied)
    {
        // 14 KB of input, 4 000 000 characters of attribute values
        File.WriteAllText(Path.Combine(_site, "attdef.xml"), $"<!DOCTYPE r [<!ATTLIST a x CDATA \"{new string('D', 2000)}\">]><r>{string.Concat(Enumerable.Repeat("<a/>", 2000))}</r>");
        File.WriteAllText(Path.Combine(_site, "small.xml"), "<!DOCTYPE r [<!ATTLIST a x CDATA \"dflt\">]><r><a/><a/></r>");
        Assert.Equal("FODC0002", Run(Compiler(policy), "count(doc('attdef.xml')//a/@x)"));
        Assert.Equal("caught", Run(Compiler(policy), "try { count(doc('attdef.xml')//a/@x) } catch err:FODC0002 { 'caught' }"));
        Assert.Equal("dflt dflt", Run(Compiler(policy), "doc('small.xml')//a/@x/string()"));
        _ = (name, denied);
    }
}
