using System.Text;
using Xslt.Transform;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Parsing;
using Xslt.XPath.Security;
using Xslt.XPath.Xdm;
using Xslt.XPath;

namespace Xslt.XQuery.Tests;

/// <summary>Package XQ8: <c>fn:load-xquery-module</c>, standalone library compilation, the options, the error codes, the security switch.</summary>
[Collection("XQuery registry")]
public sealed class XQ8LoadModuleTests : IDisposable
{
    private const string V = "urn:v";   // the module namespace of most tests
    private readonly string _root = Path.Combine(Path.GetTempPath(), "xq8-" + Guid.NewGuid().ToString("N"));

    public XQ8LoadModuleTests() => Directory.CreateDirectory(_root);

    public void Dispose() { try { Directory.Delete(_root, true); } catch (IOException) { } }

    private const string Valid = """
        module namespace v = 'urn:v';
        declare variable $v:a := 'a';
        declare variable $v:ext as xs:integer external := 11;
        declare variable $v:hidden := 'h';
        declare %private variable $v:secret := 's';
        declare function v:f() { 'f' };
        declare function v:f($x) { 'f' || $x };
        declare function v:ext() { $v:ext };
        declare %private function v:hid() { 'x' };
        """;

    private static XQueryCompiler With(params (string Ns, string Text)[] modules)
    {
        var r = new InMemoryModuleResolver();
        foreach (var (ns, text) in modules) r.Add(ns, text);
        return new XQueryCompiler { ModuleResolver = r };
    }

    private static string Run(string query, XQueryCompiler compiler)
    {
        var result = compiler.Compile(query).Evaluate((IItem?)null);
        return string.Join(" ", Enumerable.Range(0, result.Count).Select(i => result[i].StringValue));
    }

    private static string Code(string query, XQueryCompiler compiler)
    {
        try { Run(query, compiler); }
        catch (XPathErrorException e) { return e.ErrorCode; }
        return "no error";
    }

    private const string Ns = "let $m := load-xquery-module('urn:v'";

    // ---------------------------------------------------------------- the result map

    [Fact]
    public void VariablesAndFunctionsAreReturned()
    {
        var c = With((V, Valid));
        Assert.Equal("a 11 f fx 11", Run($"{Ns}) return ($m?variables(QName('urn:v','a')), $m?variables(QName('urn:v','ext')), $m?functions(QName('urn:v','f'))(0)(), $m?functions(QName('urn:v','f'))(1)('x'), $m?functions(QName('urn:v','ext'))(0)())", c));
    }

    [Fact]
    public void PrivateDeclarationsAreNotReturned()
    {
        var c = With((V, Valid));
        Assert.Equal("0 0", Run($"{Ns}) return (count($m?variables(QName('urn:v','secret'))), count($m?functions(QName('urn:v','hid'))))", c));
    }

    [Fact]
    public void ExternalVariableValueAndContextItemAreUsed()
    {
        var c = With((V, "module namespace v = 'urn:v'; declare variable $v:e external; declare variable $v:ctx := .; declare function v:g() { $v:e || '/' || name($v:ctx) };"));
        Assert.Equal("5/z", Run("let $m := load-xquery-module('urn:v', map{'variables': map{QName('urn:v','e'): 5}, 'context-item': <z/>}) return $m?functions(QName('urn:v','g'))(0)()", c));
    }

    [Fact]
    public void EachLoadIsAnIndependentInstance()
    {
        var c = With((V, Valid));
        Assert.Equal("1 2 1 2", Run($"let $a := load-xquery-module('urn:v', map{{'variables': map{{QName('urn:v','ext'): 1}}}}), $b := load-xquery-module('urn:v', map{{'variables': map{{QName('urn:v','ext'): 2}}}}) return ($a?variables(QName('urn:v','ext')), $b?variables(QName('urn:v','ext')), $a?functions(QName('urn:v','ext'))(0)(), $b?functions(QName('urn:v','ext'))(0)())", c));
    }

    [Fact]
    public void VariableOfAnImportedModuleCanBeSupplied()
    {
        var c = With(("urn:inner", "module namespace i = 'urn:inner'; declare variable $i:x as xs:string external;"),
            (V, "module namespace v = 'urn:v'; import module namespace i = 'urn:inner'; declare variable $v:y := $i:x || '!';"));
        Assert.Equal("hi!", Run("load-xquery-module('urn:v', map{'variables': map{QName('urn:inner','x'): 'hi'}})?variables(QName('urn:v','y'))", c));
    }

    [Fact]
    public void ImportedFunctionsAreNotInTheResult()
    {
        var c = With(("urn:inner", "module namespace i = 'urn:inner'; declare function i:f() { 1 };"),
            (V, "module namespace v = 'urn:v'; import module namespace i = 'urn:inner'; declare function v:g() { i:f() + 1 };"));
        Assert.Equal("0 2", Run("let $m := load-xquery-module('urn:v') return (count($m?functions(QName('urn:inner','f'))), $m?functions(QName('urn:v','g'))(0)())", c));
    }

    [Fact]
    public void CircularImportOfTheLoadedModuleWorks()
    {
        var c = With(("urn:a", "module namespace a = 'urn:a'; import module namespace b = 'urn:b'; declare function a:ok() { b:ok() };"),
            ("urn:b", "module namespace b = 'urn:b'; import module namespace a = 'urn:a'; declare function b:ok() { 'ok' };"));
        Assert.Equal("ok", Run("load-xquery-module('urn:a')?functions(QName('urn:a','ok'))(0)()", c));
        Assert.Equal("self", Run("load-xquery-module('urn:s')?variables(QName('urn:s','v'))", With(("urn:s", "module namespace s = 'urn:s'; import module namespace t = 'urn:s'; declare variable $s:v := 'self';"))));
    }

    [Fact]
    public void ModuleSettingsApplyToItsFunctions()
    {
        var c = With((V, "module namespace v = 'urn:v'; declare default order empty greatest; declare function v:o($s) { for $i in 1 to 3 let $x := subsequence($s, $i, 1) order by $x return count($x) };"));
        Assert.Equal("1 1 0", Run("load-xquery-module('urn:v')?functions(QName('urn:v','o'))(1)((7,8))", c));
        var d = With((V, "module namespace v = 'urn:v'; declare decimal-format v:de decimal-separator = ',' grouping-separator = '.'; declare function v:n($i) { format-number($i, '#.###,##', 'v:de') };"));
        Assert.Equal("1.234.567,76", Run("load-xquery-module('urn:v')?functions(QName('urn:v','n'))(1)(1234567.765)", d));
    }

    [Fact]
    public void LoadsItselfThroughAVariable()
    {
        var c = With(("urn:self", "module namespace s = 'urn:self'; declare variable $s:b as xs:boolean external; declare variable $s:v := if ($s:b) then load-xquery-module('urn:self', map{'variables': map{QName('urn:self','b'): false()}}) else 'end';"));
        Assert.Equal("end", Run("load-xquery-module('urn:self', map{'variables': map{QName('urn:self','b'): true()}})?variables(QName('urn:self','v'))?variables(QName('urn:self','v'))", c));
    }

    [Fact]
    public void EndlessSelfLoadingIsABoundedError()
    {
        var c = With(("urn:loop", "module namespace s = 'urn:loop'; declare variable $s:v := load-xquery-module('urn:loop');"));
        Assert.Equal("XQDY9001", Code("load-xquery-module('urn:loop')", c));
    }

    // ---------------------------------------------------------------- errors and options

    [Fact]
    public void ErrorCodes()
    {
        var c = With((V, Valid), ("urn:bad", "module namespace b = 'urn:bad'; declare function b:f( { }"), ("urn:main", "1 + 1"),
            ("urn:other", "module namespace o = 'urn:different'; declare variable $o:x := 1;"),
            ("urn:ext", "module namespace e = 'urn:ext'; declare variable $e:x external;"),
            ("urn:err", "module namespace e = 'urn:err'; declare variable $e:x := 1 div 0;"));
        Assert.Equal("FOQM0001", Code("load-xquery-module('')", c));
        Assert.Equal("FOQM0001", Code("load-xquery-module('', map{})", c));
        Assert.Equal("FOQM0002", Code("load-xquery-module('urn:nowhere')", c));
        Assert.Equal("FOQM0002", Code("load-xquery-module('urn:other')", c));          // target namespace differs
        Assert.Equal("FOQM0003", Code("load-xquery-module('urn:bad')", c));
        Assert.Equal("FOQM0003", Code("load-xquery-module('urn:main')", c));          // not a library module
        Assert.Equal("FOQM0005", Code("load-xquery-module('urn:v', map{'variables': map{QName('urn:v','ext'): 'x'}})", c));
        Assert.Equal("FOQM0005", Code("load-xquery-module('urn:v', map{'variables': map{QName('urn:v','ext'): 1}})", With((V, "module namespace v='urn:v'; declare variable $v:ext as element() external;"))));
        Assert.Equal("XPDY0002", Code("load-xquery-module('urn:ext')", c));            // external without a value
        Assert.Equal("FOAR0001", Code("load-xquery-module('urn:err')", With(("urn:err", "module namespace e = 'urn:err'; declare variable $e:x := 1 div xs:decimal(0);"))));
        Assert.Equal("FOER0000", Code("load-xquery-module('urn:v2')", With(("urn:v2", "module namespace e = 'urn:v2'; declare variable $e:x := error();"))));
    }

    [Fact]
    public void OptionTypesAndVersions()
    {
        var c = With((V, Valid));
        Assert.Equal("XPTY0004", Code("load-xquery-module('urn:v', map{'variables': 'v'})", c));
        Assert.Equal("XPTY0004", Code("load-xquery-module('urn:v', map{'variables': map{'wrong': 1}})", c));
        Assert.Equal("XPTY0004", Code("load-xquery-module('urn:v', map{'vendor-options': 42})", c));
        Assert.Equal("XPTY0004", Code("load-xquery-module('urn:v', map{'vendor-options': map{'wrong': 1}})", c));
        Assert.Equal("XPTY0004", Code("load-xquery-module('urn:v', map{'xquery-version': '3.1'})", c));
        Assert.Equal("XPTY0004", Code("load-xquery-module('urn:v', map{'context-item': (1, 2)})", c));
        Assert.Equal("FOQM0006", Code("load-xquery-module('urn:v', map{'xquery-version': 93.7})", c));
        Assert.Equal("a", Run("load-xquery-module('urn:v', map{'xquery-version': 3.1, 'unknown-option': 1, 'vendor-options': map{QName('urn:x','o'): 1}, 'content-type': 'application/xquery'})?variables(QName('urn:v','a'))", c));
    }

    [Fact]
    public void LocationHintsReachTheResolver()
    {
        var r = new InMemoryModuleResolver().Add(V, Valid, "file:///m/v.xqm");
        var c = new XQueryCompiler { ModuleResolver = r };
        Assert.Equal("a", Run("load-xquery-module('urn:v', map{'location-hints': 'file:///m/v.xqm'})?variables(QName('urn:v','a'))", c));
    }

    // ---------------------------------------------------------------- standalone library compilation

    [Fact]
    public void CompileLibrary_ExposesTheModuleAndLoadsIndependentInstances()
    {
        var lib = new XQueryCompiler().CompileLibrary(Valid);
        Assert.Equal(V, lib.TargetNamespace);
        Assert.Contains(lib.ExternalVariables, e => e.Name.Local == "ext" && e.HasDefault);
        var m1 = lib.Load(new DynamicContext(), null, new Dictionary<QName, ISequence> { [new QName(V, "ext")] = XsInteger.Of(1) });
        var m2 = lib.Load(new DynamicContext());
        var vars1 = (XdmMap)m1.Get(XsString.Of("variables"))[0];
        var vars2 = (XdmMap)m2.Get(XsString.Of("variables"))[0];
        Assert.Equal("1", vars1.Get(XsQName.Of(new QName(V, "ext"))).Single().StringValue);
        Assert.Equal("11", vars2.Get(XsQName.Of(new QName(V, "ext"))).Single().StringValue);
    }

    [Fact]
    public void CompileLibrary_RejectsAMainModuleAndStaticErrors()
    {
        Assert.Equal("XPST0003", Assert.Throws<XPathStaticException>(() => new XQueryCompiler().CompileLibrary("1 + 1")).ErrorCode);
        Assert.Equal("XPST0008", Assert.Throws<XPathStaticException>(() => new XQueryCompiler().CompileLibrary("module namespace v = 'urn:v'; declare variable $v:x := $v:nope;")).ErrorCode);
    }

    // ---------------------------------------------------------------- security

    [Fact]
    public void WithoutResolverAndPolicyNoModuleIsFound() =>
        Assert.Equal("FOQM0002", Code("load-xquery-module('urn:v', map{'location-hints': 'file:///x/y.xqm'})", new XQueryCompiler()));

    [Fact]
    public void DefaultLoadingReadsHintsThroughThePolicy()
    {
        string inside = Path.Combine(_root, "m.xqm");
        File.WriteAllText(inside, Valid);
        string outside = Path.Combine(Path.GetTempPath(), "xq8-outside-" + Guid.NewGuid().ToString("N") + ".xqm");
        File.WriteAllText(outside, Valid);
        try
        {
            var policy = SecurityPolicyBuilder.From(SecurityPolicy.Legacy).Also(o => o.AllowedDirectories.Add(_root)).Build();
            var c = new XQueryCompiler { Security = policy, StaticBaseUri = new Uri(Path.Combine(_root, "q.xq")).AbsoluteUri };
            Assert.Equal("a", Run($"load-xquery-module('urn:v', map{{'location-hints': '{new Uri(inside).AbsoluteUri}'}})?variables(QName('urn:v','a'))", c));
            Assert.Equal("a", Run("load-xquery-module('urn:v', map{'location-hints': 'm.xqm'})?variables(QName('urn:v','a'))", c));   // relative to the base URI
            Assert.Equal("XSEC0001", Code($"load-xquery-module('urn:v', map{{'location-hints': '{new Uri(outside).AbsoluteUri}'}})", c));
            Assert.Equal("XSEC0001", Code($"try {{ load-xquery-module('urn:v', map{{'location-hints': '{new Uri(outside).AbsoluteUri}'}}) }} catch * {{ 'caught' }}", c));
        }
        finally { File.Delete(outside); }
    }

    [Fact]
    public void RestrictedPolicySwitchesTheFunctionOff_NotCatchable()
    {
        var c = With((V, Valid));
        c.Security = SecurityPolicy.Restricted;
        Assert.Equal("XSEC0005", Code("load-xquery-module('urn:v')", c));
        Assert.Equal("XSEC0005", Code("try { load-xquery-module('urn:v') } catch * { 'caught' }", c));
        var features = SecurityPolicyBuilder.From(SecurityPolicy.Legacy).Also(o => o.Features = SecurityFeatures.DynamicEvaluation | SecurityFeatures.FnTransform).Build();
        var d = With((V, Valid));
        d.Security = features;
        Assert.Equal("XSEC0005", Code("load-xquery-module('urn:v')", d));
        Assert.True(SecurityPolicy.Permissive.Features.HasFlag(SecurityFeatures.LoadXQueryModule));
        Assert.False(SecurityPolicy.Restricted.Features.HasFlag(SecurityFeatures.LoadXQueryModule));
    }

    [Fact]
    public void ModuleImportsOfALoadedModuleStayUnderThePolicy()
    {
        // The loaded module is found by a host resolver (trusted) but its own import has no resolver and no hint: the policy governs, nothing is found.
        var host = new XQueryModuleHost(new InMemoryModuleResolver().Add(V, "module namespace v = 'urn:v'; import module namespace o = 'urn:o' at 'file:///etc/o.xqm'; declare function v:f() { 1 };"));
        var ctx = new DynamicContext { XQueryLoader = host };
        var e = Assert.Throws<XPathDynamicException>(() => host.LoadModule(V, null, ctx));
        Assert.Equal("FOQM0003", e.ErrorCode);   // XQST0059 inside the module
    }

    [Fact]
    public void NoEngineInstalledMeansFOQM0006InPlainXPath()
    {
        XQueryEngine.Uninstall();
        var e = Assert.Throws<XPathDynamicException>(() => XPathExpression.Compile("load-xquery-module('urn:v')", StaticContext.CreateBuilder().LanguageVersion(XPathLanguageVersion.XPath31).Build()).Evaluate(new DynamicContext()));
        Assert.Equal("FOQM0006", e.ErrorCode);
    }
}

internal static class Fluent
{
    public static T Also<T>(this T value, Action<T> action) { action(value); return value; }
}

/// <summary>The XSLT hook: a stylesheet calls <c>fn:load-xquery-module</c> with the engine registered and without it. Process-wide registry, so these tests do not run in parallel with each other.</summary>
[Collection("XQuery registry")]
public sealed class XQ8XsltHookTests : IDisposable
{
    public XQ8XsltHookTests() => XQueryEngine.Uninstall();
    public void Dispose() => XQueryEngine.Uninstall();

    private const string Module = "module namespace m = 'urn:m'; declare variable $m:v := 'v'; declare function m:twice($x) { $x * 2 };";

    private static string Sheet(string select, string attrs = "") =>
        $"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"http://www.w3.org/1999/XSL/Transform\" {attrs}><xsl:template match=\"/\"><xsl:value-of select=\"{select}\"/></xsl:template></xsl:stylesheet>";

    private const string Call = "let $m := load-xquery-module('urn:m') return concat($m?variables(QName('urn:m','v')), $m?functions(QName('urn:m','twice'))(1)(21))";

    private static string Transform(string xsl, Action<XsltTransformation>? setup = null, XsltCompilerOptions? options = null)
    {
        var t = new XsltCompiler(options ?? new XsltCompilerOptions { Security = SecurityPolicyBuilder.Legacy }).Compile(new Uri("file:///test/main.xsl"), new MemoryStream(Encoding.UTF8.GetBytes(xsl))).CreateTransformation();
        t.InitialContextItem = Xslt.XPath.Xdm.Nodes.XdmTreeBuilder.Parse("<doc/>").Root;
        setup?.Invoke(t);
        var r = t.Transform();
        return r.Serialize(new Xslt.XPath.Serialization31.SerializationParameters { OmitXmlDeclaration = true });
    }

    private static string? Code(string xsl, Action<XsltTransformation>? setup = null)
    {
        try { Transform(xsl, setup); return null; }
        catch (XPathErrorException e) { return e.ErrorCode; }
    }

    [Fact]
    public void WithoutAnEngineTheFunctionRaisesFOQM0006() => Assert.Equal("FOQM0006", Code(Sheet(Call)));

    [Fact]
    public void WithTheEngineTheModuleIsLoaded()
    {
        XQueryEngine.Install(new InMemoryModuleResolver().Add("urn:m", Module));
        Assert.Equal("v42", Transform(Sheet(Call)));
    }

    [Fact]
    public void RestrictedRunPolicySwitchesItOff()
    {
        XQueryEngine.Install(new InMemoryModuleResolver().Add("urn:m", Module));
        Assert.Equal("XSEC0005", Code(Sheet(Call), t => t.Security = SecurityPolicyBuilder.From(SecurityPolicy.Restricted)));
        string tried = $"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"http://www.w3.org/1999/XSL/Transform\"><xsl:template match=\"/\"><xsl:try><xsl:value-of select=\"{Call}\"/><xsl:catch>caught</xsl:catch></xsl:try></xsl:template></xsl:stylesheet>";
        Assert.Equal("XSEC0005", Code(tried, t => t.Security = SecurityPolicyBuilder.From(SecurityPolicy.Restricted)));   // not catchable by xsl:try
        Assert.Equal("v42", Transform(tried));
    }

    [Fact]
    public void StaticEvaluationHonoursTheCompilerPolicy()
    {
        XQueryEngine.Install(new InMemoryModuleResolver().Add("urn:m", Module));
        string sheet = "<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"http://www.w3.org/1999/XSL/Transform\"><xsl:variable name=\"v\" static=\"yes\" select=\"load-xquery-module('urn:m')?variables(QName('urn:m','v'))\"/><xsl:template match=\"/\"><xsl:value-of select=\"$v\"/></xsl:template></xsl:stylesheet>";
        Assert.Equal("v", Transform(sheet));
        var off = new XsltCompilerOptions { Security = SecurityPolicyBuilder.Legacy };
        off.Security.Features = SecurityFeatures.DynamicEvaluation | SecurityFeatures.FnTransform;
        Assert.Equal("XSEC0005", Assert.ThrowsAny<XPathErrorException>(() => Transform(sheet, options: off)).ErrorCode);
        var restricted = new XsltCompilerOptions { Security = SecurityPolicyBuilder.From(SecurityPolicy.Restricted) };
        Assert.Equal("XSEC0005", Assert.ThrowsAny<XPathErrorException>(() => Transform(sheet, options: restricted)).ErrorCode);
    }

    [Fact]
    public void WithoutAResolverTheHintIsReadThroughTheRunPolicy()
    {
        XQueryEngine.Install();
        string dir = Path.Combine(Path.GetTempPath(), "xq8x-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Combine(dir, "m.xqm"), Module);
            string hint = new Uri(Path.Combine(dir, "m.xqm")).AbsoluteUri;
            string call = $"load-xquery-module('urn:m', map{{'location-hints': '{hint}'}})?variables(QName('urn:m','v'))";
            Assert.Equal("XSEC0001", Code(Sheet(call), t => t.Security = SecurityPolicyBuilder.From(SecurityPolicy.Legacy)));   // base-relative reads: the hint is outside the stylesheet's directory
            Assert.Equal("v", Transform(Sheet(call), t => t.Security = SecurityPolicyBuilder.From(SecurityPolicy.Permissive)));
        }
        finally { Directory.Delete(dir, true); }
    }
}
