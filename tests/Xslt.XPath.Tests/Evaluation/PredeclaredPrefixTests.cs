using Xslt.XPath.Evaluation;
using Xslt.XPath.Parsing;

namespace Xslt.XPath.Tests.Evaluation;

public class PredeclaredPrefixTests
{
    private static string Code(string xpath, StaticContext sc)
    {
        try { XPathExpression.Compile(xpath, sc); }
        catch (XPathStaticException e) { return e.ErrorCode; }
        return "NO-ERROR";
    }

    [Fact]
    public void Default_FnPrefixIsBound() => Assert.Equal("NO-ERROR", Code("fn:string-length('a')", StaticContext.Default));

    [Fact]
    public void Builder_WithoutPredeclaredFn_UndeclaredFnPrefixIsXPST0081() =>
        Assert.Equal("XPST0081", Code("fn:string-length('a')", StaticContext.CreateBuilder().WithoutPredeclaredPrefix("fn").Build()));

    [Fact]
    public void Builder_WithoutPredeclaredFn_UnprefixedFunctionsStillWork() =>
        Assert.Equal("NO-ERROR", Code("string-length('a')", StaticContext.CreateBuilder().WithoutPredeclaredPrefix("fn").Build()));

    [Fact]
    public void Builder_WithoutPredeclaredFn_ExplicitDeclarationIsHonoured()
    {
        var before = StaticContext.CreateBuilder().WithoutPredeclaredPrefix("fn").AddNamespace("fn", StaticNamespaces.XPathFunctionsNamespace).Build();
        var other = StaticContext.CreateBuilder().AddNamespace("fn", "urn:other").WithoutPredeclaredPrefix("fn").Build(); // rebound: kept
        Assert.Equal("NO-ERROR", Code("fn:string-length('a')", before));
        Assert.Equal("XPST0017", Code("fn:string-length('a')", other));
    }

    [Fact]
    public void Builder_WithoutPredeclaredFn_OtherPrefixesUnaffected() =>
        Assert.Equal("NO-ERROR", Code("xs:integer('1')", StaticContext.CreateBuilder().WithoutPredeclaredPrefix("fn").Build()));

    [Fact]
    public void XmlPrefixCannotBeRemoved() =>
        Assert.Equal("NO-ERROR", Code("@xml:lang", StaticContext.CreateBuilder().WithoutPredeclaredPrefix("xml").Build()));

    [Fact]
    public void WithoutPredeclaredPrefix_OnContext_ReturnsCopy()
    {
        var sc = StaticContext.Default.WithoutPredeclaredPrefix("fn");
        Assert.Equal("XPST0081", Code("fn:true()", sc));
        Assert.Equal("NO-ERROR", Code("fn:true()", StaticContext.Default));
    }

    [Fact]
    public void BeingRemovedPrefixCanBeRebound() =>
        Assert.Equal("NO-ERROR", Code("fn:true()", StaticContext.Default.WithoutPredeclaredPrefix("fn").WithNamespace("fn", StaticNamespaces.XPathFunctionsNamespace)));
}
