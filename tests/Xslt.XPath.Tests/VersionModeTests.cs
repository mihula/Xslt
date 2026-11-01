using Xslt.XPath.Evaluation;
using Xslt.XPath.Functions;
using Xslt.XPath.Parsing;
using Xslt.XPath.Tests.Evaluation;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Tests;

/// <summary>
/// Language version modes (docs/architecture.md, "Language versions and function modules"): XPath 2.0 stays strictly 2.0. One negative test per
/// syntax and function row the later work packages add; each new 3.x feature extends this file.
/// </summary>
public class VersionModeTests
{
    private static StaticContext Sc(XPathLanguageVersion v) => StaticContext.Default.WithLanguageVersion(v);

    private static XdmSequence Run(string xpath, XPathLanguageVersion v) => XPathExpression.Compile(xpath, Sc(v)).Evaluate((IItem?)null);

    private static string Code(string xpath, XPathLanguageVersion v)
    {
        try { Run(xpath, v); }
        catch (XPathDynamicException e) { return e.ErrorCode; }
        catch (XPathStaticException e) { return e.ErrorCode; }
        return "NO-ERROR";
    }

    private static string Value(string xpath, XPathLanguageVersion v) => X.Str(Run(xpath, v));

    // ---------------------------------------------------------------- the version property

    [Fact]
    public void DefaultIsXPath20()
    {
        Assert.Equal(XPathLanguageVersion.XPath20, StaticContext.Default.LanguageVersion);
        Assert.Equal(XPathLanguageVersion.XPath20, StaticContext.CreateBuilder().Build().LanguageVersion);
    }

    [Theory]
    [InlineData(XPathLanguageVersion.XPath30)]
    [InlineData(XPathLanguageVersion.XPath31)]
    public void WithLanguageVersionReturnsCopy(XPathLanguageVersion v)
    {
        var a = StaticContext.Default;
        var b = a.WithLanguageVersion(v);
        Assert.Equal(XPathLanguageVersion.XPath20, a.LanguageVersion);
        Assert.Equal(v, b.LanguageVersion);
        Assert.Equal(v, StaticContext.CreateBuilder().LanguageVersion(v).Build().LanguageVersion);
    }

    [Fact]
    public void FeatureTableIsDerivedFromTheVersion()
    {
        Assert.Equal(LanguageFeatures.None, LanguageFeatureTable.For(XPathLanguageVersion.XPath20));
        var f30 = LanguageFeatureTable.For(XPathLanguageVersion.XPath30);
        var f31 = LanguageFeatureTable.For(XPathLanguageVersion.XPath31);
        Assert.True(f30.HasFlag(LanguageFeatures.StringConcat | LanguageFeatures.SimpleMap | LanguageFeatures.LetExpression));
        Assert.False(f30.HasFlag(LanguageFeatures.MapConstructor));
        Assert.False(f30.HasFlag(LanguageFeatures.ArrowOperator));
        Assert.True(f31.HasFlag(f30));
        Assert.True(f31.HasFlag(LanguageFeatures.MapConstructor | LanguageFeatures.ArrowOperator | LanguageFeatures.Lookup));
        Assert.Equal(f31, StaticContext.Default.WithLanguageVersion(XPathLanguageVersion.XPath31).Features);
        Assert.Equal(LanguageFeatures.None, StaticContext.Default.Features);
    }

    [Fact]
    public void VersionIsFixedInTheCompiledExpression()
    {
        // The same text compiles to different outcomes side by side in one process.
        var e30 = XPathExpression.Compile("'a' || 'b'", Sc(XPathLanguageVersion.XPath30));
        Assert.Equal("XPST0003", Code("'a' || 'b'", XPathLanguageVersion.XPath20));
        Assert.Equal("ab", X.Str(e30.Evaluate((IItem?)null)));
        Assert.Equal(XPathLanguageVersion.XPath30, e30.StaticContext.LanguageVersion);
    }

    // ---------------------------------------------------------------- 2.0 rejects 3.x syntax (one row each)

    [Theory]
    [InlineData("let $x := 1 return $x")]
    [InlineData("(1,2) ! (. + 1)")]
    [InlineData("'a' || 'b'")]
    [InlineData("1 || 2")]
    [InlineData("(1,2) => count()")]
    [InlineData("Q{urn:x}name")]
    [InlineData("count#1")]
    [InlineData("function($x) { $x }")]
    [InlineData("count(?)")]
    [InlineData("map { 'a': 1 }")]
    [InlineData("array { 1, 2 }")]
    [InlineData("[1, 2]")]
    [InlineData("switch (1) case 1 return 2 default return 3")]
    [InlineData("0x1F")]
    [InlineData("(1)?a")]
    [InlineData("1 instance of function(*)")]
    [InlineData("1 instance of map(*)")]
    [InlineData("1 instance of array(*)")]
    [InlineData("1 instance of function(xs:integer) as item()")]
    [InlineData("1 instance of (xs:integer)")]
    [InlineData("(abs#1)(1)")]
    [InlineData("(1)(2)")]
    [InlineData("function($x) { $x }(1)")]
    [InlineData("function() as item()* { 1 }")]
    [InlineData("Q{urn:x}*")]
    [InlineData("/Q{urn:x}a")]
    [InlineData("let $x := 1, $y := 2 return $x + $y")]
    [InlineData("concat(?, 'a')")]
    [InlineData("'a' => upper-case()")]
    [InlineData("a#1")]
    public void XPath20RejectsXPath3Syntax(string expr) => Assert.Equal("XPST0003", Code(expr, XPathLanguageVersion.XPath20));

    [Theory]
    [InlineData("for-each((1,2), abs#1)")]
    [InlineData("function-lookup(xs:QName('fn:abs'), 1)")]
    [InlineData("map:size(map{})")]
    [InlineData("array:size([])")]
    [InlineData("math:pi()")]
    [InlineData("fn:for-each((1,2), 1)")]
    [InlineData("fn:filter((1,2), 1)")]
    [InlineData("fn:fold-left((1,2), 0, 1)")]
    [InlineData("fn:apply(1, 2)")]
    [InlineData("fn:parse-json('1')")]
    [InlineData("fn:format-integer(1, '1')")]
    [InlineData("fn:random-number-generator()")]
    public void XPath20RejectsXPath3Functions(string expr)
    {
        var ns = new StaticNamespaces().Add("map", "http://www.w3.org/2005/xpath-functions/map")
            .Add("array", "http://www.w3.org/2005/xpath-functions/array").Add("math", "http://www.w3.org/2005/xpath-functions/math");
        var sc = StaticContext.Default.WithNamespaces(ns);
        var ex = Assert.Throws<XPathStaticException>(() => XPathExpression.Compile(expr, sc));
        Assert.Contains(ex.ErrorCode, new[] { "XPST0017", "XPST0003" });
    }

    // ---------------------------------------------------------------- string concatenation ||

    [Theory]
    [InlineData("'a' || 'b'", "ab")]
    [InlineData("'a' || 'b' || 'c'", "abc")]
    [InlineData("1 + 1 || 2 * 3", "26")]            // || binds weaker than + and *
    [InlineData("() || 'x'", "x")]                   // an empty sequence is the empty string
    [InlineData("1 || 2 = '12'", "true")]            // and tighter than a comparison
    [InlineData("'a' || ('b','c')[1]", "ab")]
    public void ConcatEvaluatesInXPath30And31(string expr, string expected)
    {
        Assert.Equal(expected, Value(expr, XPathLanguageVersion.XPath30));
        Assert.Equal(expected, Value(expr, XPathLanguageVersion.XPath31));
    }

    [Fact]
    public void ConcatRejectsSequencesOfMoreThanOneItem() =>
        Assert.Equal("XPTY0004", Code("(1,2) || 'x'", XPathLanguageVersion.XPath30));

    [Fact]
    public void ConcatIsNotAffectedByDefaultFunctionNamespace()
    {
        var sc = Sc(XPathLanguageVersion.XPath31).WithDefaultFunctionNamespace("urn:other");
        Assert.Equal("ab", X.Str(XPathExpression.Compile("'a' || 'b'", sc).Evaluate((IItem?)null)));
    }

    // ---------------------------------------------------------------- simple map !

    [Theory]
    [InlineData("(1,2,3) ! (. * 2)", "2 4 6")]
    [InlineData("(1,2,3) ! position()", "1 2 3")]
    [InlineData("(1,2,3) ! last()", "3 3 3")]
    [InlineData("(1,2) ! (., .)", "1 1 2 2")]        // no de-duplication, no sorting
    [InlineData("() ! 1", "")]
    [InlineData("(1,2,3) ! (. + 1) ! (. * 2)", "4 6 8")]   // left associative
    [InlineData("1 to 3 ! 5", "1 2 3 4 5")]          // ! binds tighter than 'to': 1 to (3 ! 5)
    [InlineData("-(1,2) ! 3", "-3")]                 // and tighter than unary minus: -((1,2) ! 3) is XPTY0004
    public void SimpleMapEvaluatesInXPath30And31(string expr, string expected)
    {
        if (expr.StartsWith("-(")) { Assert.Equal("XPTY0004", Code(expr, XPathLanguageVersion.XPath30)); return; }
        Assert.Equal(expected, Value(expr, XPathLanguageVersion.XPath30));
        Assert.Equal(expected, Value(expr, XPathLanguageVersion.XPath31));
    }

    [Fact]
    public void SimpleMapOverNodesKeepsOrderAndDuplicates()
    {
        var doc = X.Parse(X.Doc);
        var e = XPathExpression.Compile("(/root/a, /root/a) ! string(@id)", Sc(XPathLanguageVersion.XPath30));
        Assert.Equal("1 2 1 2", X.Str(e.Evaluate(doc)));
        var e2 = XPathExpression.Compile("/root/a ! .. ! name()", Sc(XPathLanguageVersion.XPath30));
        Assert.Equal("root root", X.Str(e2.Evaluate(doc)));
    }

    [Fact]
    public void SimpleMapRestoresTheFocus()
    {
        var doc = X.Parse(X.Doc);
        var e = XPathExpression.Compile("((1,2) ! (. * 2)), position(), last()", Sc(XPathLanguageVersion.XPath30));
        Assert.Equal("2 4 1 1", X.Str(e.Evaluate(doc)));
    }

    [Fact]
    public void NotEqualsStillLexes()
    {
        Assert.Equal("true", Value("1 != 2", XPathLanguageVersion.XPath30));
        Assert.Equal("true", Value("1 != 2", XPathLanguageVersion.XPath20));
    }

    [Fact]
    public void SimpleMapIsStaticallyChecked()
    {
        var sc = Sc(XPathLanguageVersion.XPath30).WithVariables([]);
        Assert.Equal("XPST0008", Assert.Throws<XPathStaticException>(() => XPathExpression.Compile("(1,2) ! $nope", sc)).ErrorCode);
        Assert.Equal("XPST0017", Assert.Throws<XPathStaticException>(() => XPathExpression.Compile("1 ! nofn()", sc)).ErrorCode);
    }

    // ---------------------------------------------------------------- function library per version

    [Fact]
    public void LibraryForXPath20IsTheDefault()
    {
        Assert.Same(FunctionLibrary.Default, FunctionLibrary.ForVersion(XPathLanguageVersion.XPath20));
        Assert.Same(FunctionLibrary.Default20, FunctionLibrary.Default);
        Assert.Same(FunctionLibrary.Default20, StaticContext.Default.Functions);
    }

    [Fact]
    public void Library31IsASupersetOfLibrary20AndIsShared()
    {
        var l31 = FunctionLibrary.ForVersion(XPathLanguageVersion.XPath31);
        Assert.Same(l31, FunctionLibrary.Default31);
        Assert.NotSame(FunctionLibrary.Default20, l31);
        foreach (var (name, arity) in new[] { ("abs", 1), ("concat", 2), ("string-join", 2), ("count", 1), ("doc", 1) })
        {
            var q = new QName(FunctionLibrary.FnNamespace, name);
            Assert.True(FunctionLibrary.Default20.TryGet(q, arity, out _), name);
            Assert.True(FunctionLibrary.ForVersion(XPathLanguageVersion.XPath30).TryGet(q, arity, out _), name);
            Assert.True(l31.TryGet(q, arity, out _), name);
        }
    }

    [Fact]
    public void WithLanguageVersionSwitchesTheStandardLibrary()
    {
        Assert.Same(FunctionLibrary.Default31, Sc(XPathLanguageVersion.XPath31).Functions);
        Assert.Same(FunctionLibrary.Default20, Sc(XPathLanguageVersion.XPath31).WithLanguageVersion(XPathLanguageVersion.XPath20).Functions);
        Assert.Same(FunctionLibrary.Default31, StaticContext.CreateBuilder().LanguageVersion(XPathLanguageVersion.XPath31).Build().Functions);
    }

    [Fact]
    public void HostFunctionsSurviveAVersionSwitch()
    {
        var host = new QName("urn:host", "answer");
        var sc = StaticContext.Default.WithFunction(host, 0, 0, (c, a) => XsInteger.Of(42));
        var up = sc.WithLanguageVersion(XPathLanguageVersion.XPath31);
        Assert.True(up.Functions.TryGet(host, 0, out _));
        Assert.True(up.Functions.TryGet(new QName(FunctionLibrary.FnNamespace, "abs"), 1, out _));
        Assert.True(sc.Functions.TryGet(host, 0, out _));
        var b = StaticContext.CreateBuilder().AddFunction(host, 0, 0, (c, a) => XsInteger.Of(42)).LanguageVersion(XPathLanguageVersion.XPath30).Build();
        Assert.True(b.Functions.TryGet(host, 0, out _));
        var b2 = StaticContext.CreateBuilder().LanguageVersion(XPathLanguageVersion.XPath30).AddFunction(host, 0, 0, (c, a) => XsInteger.Of(42)).Build();
        Assert.True(b2.Functions.TryGet(host, 0, out _));
    }

    [Fact]
    public void RegistryHonoursMinVersion()
    {
        var q = new QName("urn:t", "f");
        var lib = new FunctionLibrary();
        new FunctionRegistry(lib, XPathLanguageVersion.XPath20).Register(q, 1, 1, (c, a) => XsInteger.Of(1), XPathLanguageVersion.XPath30);
        Assert.False(lib.TryGet(q, 1, out _));
        new FunctionRegistry(lib, XPathLanguageVersion.XPath30).Register(q, 1, 1, (c, a) => XsInteger.Of(1), XPathLanguageVersion.XPath30);
        Assert.True(lib.TryGet(q, 1, out _));
    }

    [Fact]
    public void EveryPackageHasAModuleStub()
    {
        var names = FunctionModules.All.Select(m => m.GetType().Name).ToHashSet();
        foreach (var n in new[] { "MapFunctionsModule", "ArrayFunctionsModule", "HigherOrderFunctionsModule", "FunctionSignaturesModule",
                     "MathFunctionsModule", "Misc31FunctionsModule", "JsonFunctionsModule", "FormattingFunctionsModule", "RegexFunctionsModule" })
            Assert.Contains(n, names);
    }

    // ---------------------------------------------------------------- DynamicContext hooks

    [Fact]
    public void HooksHaveDefaultsThatRaiseTheRightError()
    {
        var ctx = new DynamicContext();
        Assert.Equal("FOUT1170", Assert.Throws<XPathDynamicException>(() => ctx.UnparsedTextResolver.Retrieve("urn:x", null, ctx)).ErrorCode);
        Assert.Equal("FODC0006", Assert.Throws<XPathDynamicException>(() => ctx.XmlParser.ParseXml("<a/>", null, ctx)).ErrorCode);
        Assert.Equal("SEPM0016", Assert.Throws<XPathDynamicException>(() => ctx.Serializer.Serialize(Seq.Empty, null, ctx)).ErrorCode);
        Assert.Null(ctx.EnvironmentProvider.GetVariable("PATH"));
        Assert.Empty(ctx.EnvironmentProvider.VariableNames);
        Assert.Null(ctx.FunctionItemResolver.Resolve(new QName("urn:x", "f"), 1, ctx));
    }

    [Fact]
    public void HooksAreInheritedByContextCopies()
    {
        var env = new FixedEnv();
        var ctx = new DynamicContext { EnvironmentProvider = env };
        Assert.Same(env, ctx.WithVariable(new QName("", "v"), Seq.Empty).EnvironmentProvider);
        Assert.Same(env, ctx.WithFocus(null, 1, 1).EnvironmentProvider);
    }

    private sealed class FixedEnv : IEnvironmentProvider
    {
        public string? GetVariable(string name) => name == "A" ? "1" : null;
        public IReadOnlyList<string> VariableNames => ["A"];
    }
}
