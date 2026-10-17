using Xslt.Transform;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Security;
using Xslt.XPath.Xdm;
using Xslt.XPath;

namespace Xslt.XQuery.Tests;

/// <summary>Package XQ6: library modules, import module, resolvers, visibility, cycles, static errors. Assertions are on error codes.</summary>
public sealed class XQ6ModuleTests : IDisposable
{
    private const string A = "urn:a", B = "urn:b", C = "urn:c";
    private readonly string _root = Path.Combine(Path.GetTempPath(), "xq6-" + Guid.NewGuid().ToString("N"));

    public XQ6ModuleTests() => Directory.CreateDirectory(Path.Combine(_root, "sub"));

    public void Dispose() { try { Directory.Delete(_root, true); } catch (IOException) { } }

    private static XQueryCompiler With(InMemoryModuleResolver r) => new() { ModuleResolver = r };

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

    // ---------------------------------------------------------------- basics

    [Fact]
    public void ImportedFunctionAndVariableAreAvailable()
    {
        var r = new InMemoryModuleResolver().Add(A, "module namespace a = 'urn:a'; declare variable $a:v := 40; declare function a:f($x) { $x + $a:v };");
        Assert.Equal("42", Run("import module namespace a = 'urn:a'; a:f(2)", With(r)));
        Assert.Equal("40", Run("import module namespace a = 'urn:a'; $a:v", With(r)));
    }

    [Fact]
    public void ImportWithoutPrefixStillImports()
    {
        var r = new InMemoryModuleResolver().Add(A, "module namespace a = 'urn:a'; declare function a:f() { 1 };");
        Assert.Equal("1", Run("import module 'urn:a'; declare namespace a = 'urn:a'; a:f()", With(r)));
    }

    [Fact]
    public void LocationHintsSelectModulesAndAllModulesOfTheNamespaceAreLoaded()
    {
        var r = new InMemoryModuleResolver()
            .Add(A, "module namespace a = 'urn:a'; declare function a:f($x) { $x };", "http://example.com/a1.xqm")
            .Add(A, "module namespace a = 'urn:a'; declare function a:f($x, $y) { $x + $y };", "http://example.com/a2.xqm");
        Assert.Equal("1 3", Run("import module namespace a = 'urn:a' at 'http://example.com/a1.xqm', 'http://example.com/a2.xqm'; a:f(1), a:f(1, 2)", With(r)));
    }

    [Fact]
    public void ImportOfANamespaceMakesPublicDeclarationsOfAllItsLoadedModulesVisible()
    {
        // XQuery 3.1 4.12.2: b imports a (module a2) but the main module imports only b and a's namespace through another route.
        var r = new InMemoryModuleResolver()
            .Add(A, "module namespace a = 'urn:a'; declare function a:one() { 1 };", "http://e/a1.xqm")
            .Add(A, "module namespace a = 'urn:a'; declare function a:two() { 2 };", "http://e/a2.xqm")
            .Add(B, "module namespace b = 'urn:b'; import module namespace a = 'urn:a' at 'http://e/a2.xqm'; declare function b:f() { a:two() };");
        Assert.Equal("2 1", Run("import module namespace b = 'urn:b'; import module namespace a = 'urn:a' at 'http://e/a1.xqm'; b:f(), a:one()", With(r)));
        // Visible because a's namespace is imported and a2 is loaded by b.
        Assert.Equal("2", Run("import module namespace b = 'urn:b'; import module namespace a = 'urn:a' at 'http://e/a1.xqm'; a:two()", With(r)));
    }

    [Fact]
    public void ImportsAreNotTransitive()
    {
        var r = new InMemoryModuleResolver()
            .Add(B, "module namespace b = 'urn:b'; import module namespace c = 'urn:c'; declare function b:f() { c:g() };")
            .Add(C, "module namespace c = 'urn:c'; declare function c:g() { 'c' };");
        Assert.Equal("c", Run("import module namespace b = 'urn:b'; b:f()", With(r)));
        Assert.Equal("XPST0081", Code("import module namespace b = 'urn:b'; c:g()", With(r)));
        Assert.Equal("XPST0017", Code("import module namespace b = 'urn:b'; declare namespace c = 'urn:c'; c:g()", With(r)));
    }

    [Fact]
    public void LibraryNamespaceDeclarationsAreNotVisibleInTheImporter()
    {
        var r = new InMemoryModuleResolver().Add(A, "module namespace a = 'urn:a'; declare namespace hidden = 'urn:h'; declare function a:f() { <hidden:x/> };");
        Assert.Equal("XPST0081", Code("import module namespace a = 'urn:a'; <hidden:y/>", With(r)));
        Assert.Equal("x", Run("import module namespace a = 'urn:a'; local-name(a:f())", With(r)));
    }

    [Fact]
    public void ImportedFunctionsRunInTheirOwnStaticContext()
    {
        var r = new InMemoryModuleResolver().Add(A,
            "module namespace a = 'urn:a'; declare default function namespace 'http://www.w3.org/2005/xpath-functions/math'; declare base-uri 'http://lib/'; declare function a:base() { fn:static-base-uri() }; " +
            "declare function a:pi() { fn:floor(pi()) };");
        // the library's default function namespace does not leak into the main module; its base URI is its own
        Assert.Equal("http://lib/", Run("declare base-uri 'http://main/'; import module namespace a = 'urn:a'; a:base()", With(r)));
        Assert.Equal("3", Run("import module namespace a = 'urn:a'; a:pi()", With(r)));
        Assert.Equal("XPST0017", Code("import module namespace a = 'urn:a'; pi()", With(r)));
    }

    [Fact]
    public void PrivateDeclarationsAreInvisibleToImporters()
    {
        var r = new InMemoryModuleResolver().Add(A,
            "module namespace a = 'urn:a'; declare %private function a:p() { 1 }; declare %private variable $a:pv := 2; " +
            "declare function a:pub() { a:p() + $a:pv }; declare variable $a:v := 5;");
        Assert.Equal("3", Run("import module namespace a = 'urn:a'; a:pub()", With(r)));
        Assert.Equal("XPST0017", Code("import module namespace a = 'urn:a'; a:p()", With(r)));
        Assert.Equal("XPST0008", Code("import module namespace a = 'urn:a'; $a:pv", With(r)));
        Assert.Equal("5", Run("import module namespace a = 'urn:a'; $a:v", With(r)));
    }

    [Fact]
    public void PrivateVariablesOfTwoModulesInOneNamespaceDoNotCollide()
    {
        var r = new InMemoryModuleResolver()
            .Add(A, "module namespace a = 'urn:a'; declare %private variable $a:x := 'one'; declare function a:f() { $a:x };", "http://e/1.xqm")
            .Add(A, "module namespace a = 'urn:a'; declare %private variable $a:x := 'two'; declare function a:g() { $a:x };", "http://e/2.xqm");
        Assert.Equal("one two", Run("import module namespace a = 'urn:a' at 'http://e/1.xqm', 'http://e/2.xqm'; a:f(), a:g()", With(r)));
    }

    // ---------------------------------------------------------------- errors

    [Fact]
    public void ModuleNotFoundIsXQST0059()
    {
        Assert.Equal("XQST0059", Code("import module namespace a = 'urn:a'; 1", With(new InMemoryModuleResolver())));
        Assert.Equal("XQST0059", Code("import module namespace a = 'urn:a'; 1", new XQueryCompiler()));
    }

    [Fact]
    public void TargetNamespaceMismatchAndMainModuleAreXQST0059()
    {
        Assert.Equal("XQST0059", Code("import module namespace a = 'urn:a'; 1", With(new InMemoryModuleResolver().Add(A, "module namespace b = 'urn:b'; declare function b:f() { 1 };"))));
        Assert.Equal("XQST0059", Code("import module namespace a = 'urn:a'; 1", With(new InMemoryModuleResolver().Add(A, "1 + 1"))));
    }

    [Fact]
    public void StaticErrorsInTheLibraryAreReported()
    {
        Assert.Equal("XQST0048", Code("import module namespace a = 'urn:a'; 1", With(new InMemoryModuleResolver().Add(A, "module namespace a = 'urn:a'; declare function local:f() { 1 };"))));
        Assert.Equal("XQST0048", Code("import module namespace a = 'urn:a'; 1", With(new InMemoryModuleResolver().Add(A, "module namespace a = 'urn:a'; declare variable $v := 1;"))));
        Assert.Equal("XPST0008", Code("import module namespace a = 'urn:a'; 1", With(new InMemoryModuleResolver().Add(A, "module namespace a = 'urn:a'; declare function a:f() { $nope };"))));
        Assert.Equal("XQST0088", Code("import module namespace a = ''; 1", With(new InMemoryModuleResolver())));
        Assert.Equal("XQST0113", Code("import module namespace a = 'urn:a'; 1", With(new InMemoryModuleResolver().Add(A, "module namespace a = 'urn:a'; declare context item := 1;"))));
    }

    [Fact]
    public void ImportingTheSameNamespaceTwiceIsXQST0047()
    {
        var r = new InMemoryModuleResolver().Add(A, "module namespace a = 'urn:a'; declare function a:f() { 1 };");
        Assert.Equal("XQST0047", Code("import module namespace a = 'urn:a'; import module namespace b = 'urn:a'; 1", With(r)));
    }

    [Fact]
    public void CollidingDeclarationsAreXQST0034AndXQST0049()
    {
        var r = new InMemoryModuleResolver()
            .Add(A, "module namespace a = 'urn:a'; declare function a:f() { 1 }; declare variable $a:v := 1;", "http://e/1.xqm")
            .Add(A, "module namespace a = 'urn:a'; declare function a:f() { 2 };", "http://e/2.xqm")
            .Add(B, "module namespace b = 'urn:b'; declare variable $b:v := 1;", "http://e/3.xqm")
            .Add(B, "module namespace b = 'urn:b'; declare variable $b:v := 2;", "http://e/4.xqm");
        Assert.Equal("XQST0034", Code("import module namespace a = 'urn:a' at 'http://e/1.xqm', 'http://e/2.xqm'; 1", With(r)));
        Assert.Equal("XQST0049", Code("import module namespace b = 'urn:b' at 'http://e/3.xqm', 'http://e/4.xqm'; 1", With(r)));
    }

    // ---------------------------------------------------------------- cycles and initialisation

    [Fact]
    public void CircularImportsAreAllowedInXQuery30AndLater()
    {
        var r = new InMemoryModuleResolver()
            .Add(A, "module namespace a = 'urn:a'; import module namespace b = 'urn:b'; declare function a:f($n) { if ($n le 0) then 'done' else b:g($n - 1) };")
            .Add(B, "module namespace b = 'urn:b'; import module namespace a = 'urn:a'; declare function b:g($n) { a:f($n) };");
        Assert.Equal("done", Run("import module namespace a = 'urn:a'; a:f(5)", With(r)));
    }

    [Fact]
    public void CircularImportsAreXQST0093WhenTheQueryIsXQuery10()
    {
        var r = new InMemoryModuleResolver()
            .Add(A, "module namespace a = 'urn:a'; import module namespace b = 'urn:b'; declare function a:f() { 1 };")
            .Add(B, "module namespace b = 'urn:b'; import module namespace a = 'urn:a'; declare function b:g() { 2 };");
        Assert.Equal("XQST0093", Code("xquery version '1.0'; import module namespace a = 'urn:a'; a:f()", With(r)));
        Assert.Equal("1", Run("xquery version '3.1'; import module namespace a = 'urn:a'; a:f()", With(r)));
    }

    [Fact]
    public void CyclicVariableInitialisationAcrossModulesIsXQDY0054()
    {
        var r = new InMemoryModuleResolver()
            .Add(A, "module namespace a = 'urn:a'; import module namespace b = 'urn:b'; declare variable $a:v := $b:v + 1;")
            .Add(B, "module namespace b = 'urn:b'; import module namespace a = 'urn:a'; declare variable $b:v := $a:v + 1;");
        Assert.Equal("XQDY0054", Code("import module namespace a = 'urn:a'; $a:v", With(r)));
    }

    [Fact]
    public void LibraryVariablesAreInitialisedOnDemandInDependencyOrder()
    {
        var r = new InMemoryModuleResolver()
            .Add(A, "module namespace a = 'urn:a'; import module namespace b = 'urn:b'; declare variable $a:late := $b:base * 2; declare variable $a:unused := error();")
            .Add(B, "module namespace b = 'urn:b'; declare variable $b:base := 21;");
        Assert.Equal("42", Run("import module namespace a = 'urn:a'; $a:late", With(r)));
    }

    [Fact]
    public void ExternalVariableOfALibraryIsSuppliedByTheHost()
    {
        var r = new InMemoryModuleResolver().Add(A, "module namespace a = 'urn:a'; declare variable $a:ext external; declare function a:f() { $a:ext * 2 };");
        var exe = With(r).Compile("import module namespace a = 'urn:a'; a:f()");
        var res = exe.Evaluate((IItem?)null, new Dictionary<QName, ISequence> { [new QName(A, "ext")] = XsInteger.Of(21) });
        Assert.Equal("42", res[0].StringValue);
    }

    [Fact]
    public void LibraryContextItemTypeConstrainsTheContextItem()
    {
        var r = new InMemoryModuleResolver().Add(A, "module namespace a = 'urn:a'; declare context item as xs:string external;");
        var exe = With(r).Compile("import module namespace a = 'urn:a'; .");
        Assert.Equal("x", exe.Evaluate(XsString.Of("x"))[0].StringValue);
        Assert.Equal("XPTY0004", Assert.Throws<XPathDynamicException>(() => exe.Evaluate(XsInteger.Of(1))).ErrorCode);
    }

    // ---------------------------------------------------------------- compiler API

    [Fact]
    public void LibraryModuleCannotBeCompiledAsAQuery() =>
        Assert.Equal("XPST0003", Code("module namespace a = 'urn:a'; declare function a:f() { 1 };", new XQueryCompiler()));

    [Fact]
    public void ChangedModuleTextAtTheSameLocationIsNotServedStale()
    {
        var calls = 0;
        var c = new XQueryCompiler { ModuleResolver = new CountingResolver(() => { calls++; return new XQueryModuleSource($"module namespace a = 'urn:a'; declare function a:f() {{ {calls} }};", "http://e/a.xqm"); }) };
        Assert.Equal("1", Run("import module namespace a = 'urn:a' at 'http://e/a.xqm'; a:f()", c));
        Assert.Equal("2", Run("import module namespace a = 'urn:a' at 'http://e/a.xqm'; a:f()", c));
    }

    [Fact]
    public void SameLibraryCompiledByTwoQueriesOfOneCompilerStaysIndependent()
    {
        var c = With(new InMemoryModuleResolver().Add(A, "module namespace a = 'urn:a'; declare variable $a:v := 1; declare function a:f() { $a:v };", "http://e/a.xqm"));
        var q1 = c.Compile("import module namespace a = 'urn:a' at 'http://e/a.xqm'; a:f()");
        var q2 = c.Compile("import module namespace a = 'urn:a' at 'http://e/a.xqm'; a:f() + $a:v");
        Assert.Equal("1", q1.Evaluate((IItem?)null)[0].StringValue);
        Assert.Equal("2", q2.Evaluate((IItem?)null)[0].StringValue);
    }

    private sealed class CountingResolver(Func<XQueryModuleSource> next) : IModuleResolver
    {
        public IReadOnlyList<XQueryModuleSource> Resolve(string namespaceUri, IReadOnlyList<string> locationHints, string? baseUri) => [next()];
    }

    [Fact]
    public void ResolverReceivesNamespaceHintsAndBase()
    {
        string? seenNs = null, seenBase = null;
        IReadOnlyList<string>? seenHints = null;
        var c = new XQueryCompiler { StaticBaseUri = "http://main/q.xq", ModuleResolver = new LambdaResolver((ns, h, b) => { seenNs = ns; seenHints = h; seenBase = b; return []; }) };
        Assert.Equal("XQST0059", Code("import module namespace a = 'urn:a' at 'x.xqm', 'y.xqm'; 1", c));
        Assert.Equal("urn:a", seenNs);
        Assert.Equal(["x.xqm", "y.xqm"], seenHints);
        Assert.Equal("http://main/q.xq", seenBase);
    }

    private sealed class LambdaResolver(Func<string, IReadOnlyList<string>, string?, IReadOnlyList<XQueryModuleSource>> f) : IModuleResolver
    {
        public IReadOnlyList<XQueryModuleSource> Resolve(string namespaceUri, IReadOnlyList<string> locationHints, string? baseUri) => f(namespaceUri, locationHints, baseUri);
    }

    // ---------------------------------------------------------------- policy-checked default loading

    private string Write(string relative, string text)
    {
        var path = Path.Combine(_root, relative);
        File.WriteAllText(path, text);
        return path;
    }

    private XQueryCompiler Files(SecurityPolicy? policy) => new() { StaticBaseUri = new Uri(Path.Combine(_root, "main.xq")).AbsoluteUri, Security = policy };

    [Fact]
    public void DefaultLoaderIsOffWithoutAPolicy()
    {
        Write("a.xqm", "module namespace a = 'urn:a'; declare function a:f() { 1 };");
        Assert.Equal("XQST0059", Code("import module namespace a = 'urn:a' at 'a.xqm'; a:f()", Files(null)));
    }

    [Fact]
    public void DefaultLoaderReadsHintsRelativeToTheImporterUnderThePolicy()
    {
        Write("a.xqm", "module namespace a = 'urn:a'; import module namespace b = 'urn:b' at 'sub/b.xqm'; declare function a:f() { b:g() };");
        Write("sub/b.xqm", "module namespace b = 'urn:b'; declare function b:g() { 'from b' };");
        Assert.Equal("from b", Run("import module namespace a = 'urn:a' at 'a.xqm'; a:f()", Files(SecurityPolicy.Legacy)));
    }

    [Fact]
    public void DefaultLoaderDeniesOutsideTheAllowedRootsWithXSEC0001()
    {
        var outside = Path.Combine(Path.GetTempPath(), "xq6-out-" + Guid.NewGuid().ToString("N") + ".xqm");
        File.WriteAllText(outside, "module namespace a = 'urn:a'; declare function a:f() { 1 };");
        try
        {
            var uri = new Uri(outside).AbsoluteUri;
            Assert.Equal("XSEC0001", Code($"import module namespace a = 'urn:a' at '{uri}'; a:f()", Files(SecurityPolicy.Legacy)));
            var deny = new SecurityPolicy { Read = new UriPolicy { Files = FileAccessMode.Deny } };
            Write("a.xqm", "module namespace a = 'urn:a'; declare function a:f() { 1 };");
            Assert.Equal("XSEC0001", Code("import module namespace a = 'urn:a' at 'a.xqm'; a:f()", Files(deny)));
        }
        finally { File.Delete(outside); }
    }

    [Fact]
    public void HostResolverIsTrustedEvenWhenThePolicyDeniesFiles()
    {
        var deny = new SecurityPolicy { Read = new UriPolicy { Files = FileAccessMode.Deny } };
        var c = Files(deny);
        c.ModuleResolver = new InMemoryModuleResolver().Add(A, "module namespace a = 'urn:a'; declare function a:f() { 7 };");
        Assert.Equal("7", Run("import module namespace a = 'urn:a'; a:f()", c));
    }

    [Fact]
    public void MissingFileIsXQST0059()
    {
        Assert.Equal("XQST0059", Code("import module namespace a = 'urn:a' at 'nope.xqm'; 1", Files(SecurityPolicy.Legacy)));
    }
}
