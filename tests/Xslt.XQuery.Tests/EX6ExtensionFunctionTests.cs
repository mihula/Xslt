using Xslt.XPath.Evaluation;
using Xslt.XPath.Extensions;
using Xslt.XPath.Parsing;
using Xslt.XPath.Xdm;
using Xslt.XPath;

namespace Xslt.XQuery.Tests;

/// <summary>Package EX6: host extension functions in XQuery (compiler property, <c>declare function ... external</c>, imported modules, <c>fn:load-xquery-module</c>).</summary>
[Collection("XQuery registry")]
public sealed class EX6ExtensionFunctionTests
{
    private const string Ns = "urn:acme:fn";
    private const string Decl = "declare namespace acme = 'urn:acme:fn'; ";

    private static ExtensionFunctionSet Set() => new ExtensionFunctionSetBuilder()
        .Function(Ns, "slug", (string s) => s.ToLowerInvariant().Replace(' ', '-'), o => o.VisibleInDynamicEvaluation())
        .Function(Ns, "internal", (string s) => "internal:" + s)
        .Function(Ns, "add", (long a, long b) => a + b)
        .Function(Ns, "boom", (string s) => ThrowIt(s))
        .Build();

    private static string ThrowIt(string s) => throw new InvalidOperationException(s);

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

    private static XQueryCompiler WithSet(InMemoryModuleResolver? r = null) => new() { ExtensionFunctions = Set(), ModuleResolver = r };

    [Fact]
    public void CallFromQueryBody() => Assert.Equal("hello-world", Run(Decl + "acme:slug('Hello World')", WithSet()));

    [Fact]
    public void TypedArgumentsAndNamedReference() =>
        Assert.Equal("5 7", Run(Decl + "acme:add(2, 3), (acme:add#2)(3, 4)", WithSet()));

    [Fact]
    public void FunctionLookupFindsHostFunction() =>
        Assert.Equal("1", Run("count(function-lookup(QName('urn:acme:fn', 'slug'), 1))", WithSet()));

    [Fact]
    public void WithoutSetFunctionIsUnknown() => Assert.Equal("XPST0017", Code(Decl + "acme:slug('x')", new XQueryCompiler()));

    [Fact]
    public void UnregisteredNameOrArityIsStaticError()
    {
        Assert.Equal("XPST0017", Code(Decl + "acme:nothing('x')", WithSet()));
        Assert.Equal("XPST0017", Code(Decl + "acme:slug('x', 'y')", WithSet()));
    }

    [Fact]
    public void SetFromStaticContextBuilderWorks()
    {
        var c = new XQueryCompiler { StaticContext = StaticContext.CreateBuilder().LanguageVersion(XPathLanguageVersion.XQuery31).AddExtensionFunctions(Set()).Build() };
        Assert.Equal("a-b", Run(Decl + "acme:slug('A B')", c));
    }

    [Fact]
    public void HostFailureIsCatchableAsXEXT0001() =>
        Assert.Equal("XEXT0001", Run(Decl + "try { acme:boom('x') } catch * { local-name-from-QName($err:code) }", WithSet()));

    [Fact]
    public void ArgumentTypeErrorIsReported() =>
        Assert.Contains(Code(Decl + "acme:add('a', 1)", WithSet()), new[] { "XPTY0004", "FORG0001" });

    // ------------------------------------------------------------ declare function ... external

    [Fact]
    public void ExternalDeclarationBindsByNameAndArity() =>
        Assert.Equal("a-b", Run(Decl + "declare function acme:slug($s as xs:string) as xs:string external; acme:slug('A B')", WithSet()));

    [Fact]
    public void ExternalDeclarationUnderOtherPrefix() =>
        Assert.Equal("7", Run("declare namespace z = 'urn:acme:fn'; declare function z:add($a, $b) external; z:add(3, 4)", WithSet()));

    [Fact]
    public void ExternalDeclarationWithoutBindingIsXPST0017()
    {
        Assert.Equal("XPST0017", Code(Decl + "declare function acme:nothing($s) external; 1", WithSet()));
        Assert.Equal("XPST0017", Code(Decl + "declare function acme:slug($a, $b) external; 1", WithSet()));   // wrong arity
        Assert.Equal("XPST0017", Code(Decl + "declare function acme:slug($s) external; 1", new XQueryCompiler()));   // no set at all
    }

    [Fact]
    public void ExternalDeclaredTypesApplyToResult() =>
        Assert.Equal("XPTY0004", Code(Decl + "declare function acme:slug($s) as xs:integer external; acme:slug('x')", WithSet()));

    // ------------------------------------------------------------ modules

    [Fact]
    public void ImportedModuleInheritsTheSet()
    {
        var r = new InMemoryModuleResolver().Add("urn:m",
            "module namespace m = 'urn:m'; declare namespace acme = 'urn:acme:fn'; declare function m:f($s) { acme:internal($s) };");
        Assert.Equal("internal:q", Run("import module namespace m = 'urn:m'; m:f('q')", WithSet(r)));
    }

    [Fact]
    public void ImportedModuleExternalDeclarationBindsAndIsExported()
    {
        var r = new InMemoryModuleResolver().Add("urn:acme:fn",
            "module namespace a = 'urn:acme:fn'; declare function a:slug($s) external;");
        Assert.Equal("x-y", Run("import module namespace a = 'urn:acme:fn'; a:slug('X Y')", WithSet(r)));
    }

    [Fact]
    public void ImportedModuleWithoutSetFails()
    {
        var r = new InMemoryModuleResolver().Add("urn:m",
            "module namespace m = 'urn:m'; declare namespace acme = 'urn:acme:fn'; declare function m:f($s) { acme:slug($s) };");
        Assert.Equal("XPST0017", Code("import module namespace m = 'urn:m'; m:f('q')", new XQueryCompiler { ModuleResolver = r }));
    }

    [Fact]
    public void LoadedModuleSeesOnlyVisibleFunctions()
    {
        var r = new InMemoryModuleResolver()
            .Add("urn:ok", "module namespace m = 'urn:ok'; declare namespace acme = 'urn:acme:fn'; declare function m:g($s) { acme:slug($s) };")
            .Add("urn:hid", "module namespace m = 'urn:hid'; declare namespace acme = 'urn:acme:fn'; declare function m:g($s) { acme:internal($s) };");
        Assert.Equal("a-b", Run("let $f := fn:load-xquery-module('urn:ok')?functions?(QName('urn:ok', 'g'))?1 return $f('A B')", WithSet(r)));
        // the hidden function is invisible to the loaded module: its compilation fails (FOQM0003)
        Assert.Equal("FOQM0003", Code("fn:load-xquery-module('urn:hid')", WithSet(r)));
    }

    [Fact]
    public void LoadedModuleWithoutSetOnCompilerSeesNothing()
    {
        var r = new InMemoryModuleResolver().Add("urn:ok", "module namespace m = 'urn:ok'; declare namespace acme = 'urn:acme:fn'; declare function m:g($s) { acme:slug($s) };");
        Assert.Equal("FOQM0003", Code("fn:load-xquery-module('urn:ok')", new XQueryCompiler { ModuleResolver = r }));
    }

    [Fact]
    public void CompileLibraryInheritsTheSet()
    {
        var lib = WithSet().CompileLibrary("module namespace m = 'urn:m'; declare namespace acme = 'urn:acme:fn'; declare function m:g($s) { acme:add(1, 2) };");
        Assert.Equal("urn:m", lib.TargetNamespace);
    }

    // ------------------------------------------------------------ default path

    [Fact]
    public void EmptySetChangesNothing()
    {
        var c = new XQueryCompiler { ExtensionFunctions = ExtensionFunctionSet.Empty };
        Assert.Equal("XPST0017", Code(Decl + "acme:slug('x')", c));
        Assert.Equal("3", Run("1 + 2", c));
    }

    [Fact]
    public void ExecutableIsSharedAcrossThreads()
    {
        var exe = WithSet().Compile(Decl + "acme:add(20, 22)");
        var results = new string[16];
        Parallel.For(0, results.Length, i => results[i] = exe.Evaluate((IItem?)null)[0].StringValue);
        Assert.All(results, x => Assert.Equal("42", x));
    }
}
