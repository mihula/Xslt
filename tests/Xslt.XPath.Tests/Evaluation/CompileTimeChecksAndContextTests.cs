using Xslt.XPath.Evaluation;
using Xslt.XPath.Functions;
using Xslt.XPath.Parsing;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Tests.Evaluation;

public class CompileTimeChecksAndContextTests
{
    private static readonly StaticContext WithCustomFn = StaticContext.CreateBuilder()
        .AddNamespace("f", "urn:f")
        .AddFunction(new QName("urn:f", "answer"), 0, 0, (_, _) => XsInteger.Of(42))
        .Build();

    // ---- (a) explicit DynamicContext.Namespaces / .Functions must not hide the expression's static context

    [Fact]
    public void ExplicitNamespacesOverride_StillUsesStaticContextFunctions()
    {
        var e = XPathExpression.Compile("f:answer()", WithCustomFn);
        var ctx = new DynamicContext { Namespaces = new StaticNamespaces() };
        Assert.Equal("42", X.Str(e.Evaluate(ctx)));
    }

    [Fact]
    public void ExplicitNamespacesOverride_IsUsedForCastsAndWinsForItsFacet()
    {
        var ns = new StaticNamespaces();
        ns.Add("q", "urn:q");
        var e = XPathExpression.Compile("f:answer() + string-length(namespace-uri-from-QName(xs:QName('q:x')))", WithCustomFn);
        var ctx = new DynamicContext { Namespaces = ns };
        Assert.Equal("47", X.Str(e.Evaluate(ctx)));
    }

    [Fact]
    public void ExplicitFunctionsOverride_StillUsesStaticContextNamespacesAndBaseUri()
    {
        var sc = StaticContext.CreateBuilder().AddNamespace("p", "urn:p").BaseUri("http://example.com/dir/").Build();
        var e = XPathExpression.Compile("(count(/r/p:x), static-base-uri())", sc);
        var ctx = new DynamicContext(X.Parse("<r xmlns:q='urn:p'><q:x/></r>")) { Functions = FunctionLibrary.Default };
        Assert.Equal("1 http://example.com/dir/", X.Str(e.Evaluate(ctx)));
    }

    [Fact]
    public void ExplicitStaticOnContext_StillWinsOverExpressionStatic()
    {
        var e = XPathExpression.Compile("f:answer()", WithCustomFn);
        var ctx = new DynamicContext { Static = WithCustomFn.WithFunction(new QName("urn:f", "answer"), 0, 0, (_, _) => XsInteger.Of(7)) };
        Assert.Equal("7", X.Str(e.Evaluate(ctx)));
    }

    // ---- (b) error type hierarchy

    [Fact]
    public void BothExceptionTypes_ShareXPathErrorExceptionBase()
    {
        var stat = Assert.Throws<XPathStaticException>(() => XPathExpression.Compile("1 +"));
        var dyn = Assert.Throws<XPathDynamicException>(() => X.Eval("1 div 0"));
        Assert.IsAssignableFrom<XPathErrorException>(stat);
        Assert.IsAssignableFrom<XPathErrorException>(dyn);
        Assert.Equal("XPST0003", stat.ErrorCode);
        Assert.Equal("FOAR0001", dyn.ErrorCode);
    }

    [Fact]
    public void CatchingTheBase_HandlesStaticAndDynamicErrors()
    {
        foreach (var (xpath, code) in new[] { ("1 +", "XPST0003"), ("1 div 0", "FOAR0001"), ("nosuch()", "XPST0017") })
        {
            try { XPathExpression.Compile(xpath).Evaluate(new DynamicContext()); Assert.Fail("expected an error"); }
            catch (XPathErrorException e) { Assert.Equal(code, e.ErrorCode); }
        }
    }

    [Fact]
    public void ExistingCatchSites_KeepTheirMeaning()
    {
        // A dynamic-error handler must not swallow static errors, and the old catch order still compiles.
        try { XPathExpression.Compile("1 +"); }
        catch (XPathDynamicException) { Assert.Fail("static errors are not XPathDynamicException"); }
        catch (XPathStaticException e) { Assert.Equal("XPST0003", e.ErrorCode); }
    }

    // ---- (d) XPST0051 / XPST0008 at compile time

    [Theory]
    [InlineData("1 cast as xs:nosuch", "XPST0051")]
    [InlineData("1 castable as xs:nosuch", "XPST0051")]
    [InlineData("1 instance of xs:nosuch", "XPST0051")]
    [InlineData("1 treat as xs:nosuch", "XPST0051")]
    [InlineData("1 cast as xs:anyAtomicType", "XPST0080")]
    [InlineData("1 cast as xs:NOTATION", "XPST0080")]
    [InlineData("1 castable as xs:NOTATION", "XPST0080")]
    public void UnknownTypeNames_AreRejectedByCompile(string xpath, string code)
    {
        var ex = Assert.Throws<XPathStaticException>(() => XPathExpression.Compile(xpath));
        Assert.Equal(code, ex.ErrorCode);
    }

    [Fact]
    public void UnknownTypeInUnreachableBranch_IsStillRejectedAtCompileTime()
    {
        Assert.Throws<XPathStaticException>(() => XPathExpression.Compile("if (true()) then 1 else (2 cast as xs:nosuch)"));
        Assert.Throws<XPathStaticException>(() => XPathExpression.Compile("for $x in (1, 2) return $x instance of xs:nosuch"));
        Assert.Throws<XPathStaticException>(() => XPathExpression.Compile("//a[. cast as xs:nosuch]"));
    }

    [Theory]
    [InlineData("1 cast as xs:integer")]
    [InlineData("'a' instance of xs:anyAtomicType")]
    [InlineData("'a' instance of xs:NOTATION")]
    [InlineData("'a' instance of xs:token")]
    [InlineData("() castable as xs:NCName?")]
    public void KnownTypeNames_Compile(string xpath) => XPathExpression.Compile(xpath);

    [Fact]
    public void UndeclaredVariable_IsXPST0008AtCompileTime_WhenVariablesAreDeclared()
    {
        var sc = StaticContext.Default.WithVariableNames("a");
        XPathExpression.Compile("$a + 1", sc);
        var ex = Assert.Throws<XPathStaticException>(() => XPathExpression.Compile("$a + $b", sc));
        Assert.Equal("XPST0008", ex.ErrorCode);
        ex = Assert.Throws<XPathStaticException>(() => XPathExpression.Compile("for $x in 1 return ($x, $y)", sc));
        Assert.Equal("XPST0008", ex.ErrorCode);
        XPathExpression.Compile("for $x in $a return some $y in $x satisfies $y = $x", sc);
    }

    [Fact]
    public void UndeclaredVariable_WithoutDeclaredSet_IsRuntimeXPST0008()
    {
        var e = XPathExpression.Compile("$unknown"); // the host may still bind it at evaluation time
        var ex = Assert.Throws<XPathDynamicException>(() => e.Evaluate(new DynamicContext()));
        Assert.Equal("XPST0008", ex.ErrorCode);
    }
}
