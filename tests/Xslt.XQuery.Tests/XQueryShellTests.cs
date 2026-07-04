using Xslt.XPath.Evaluation;
using Xslt.XPath.Parsing;
using Xslt.XPath.Xdm;
using Xslt.XQuery;

namespace Xslt.XQuery.Tests;

public class XQueryShellTests
{
    [Fact]
    public void PrologFreeQueryCompilesThroughTheExpressionFrontEnd()
    {
        var exe = new XQueryCompiler().Compile("1 + 1");
        var result = exe.Evaluate(new DynamicContext());
        Assert.Single(result);
        Assert.Equal("2", result[0].StringValue);
        Assert.False(exe.IsUpdating);
    }

    [Theory]
    [InlineData("xquery version \"3.1\"; 1")]
    [InlineData("declare variable $x := 1; $x")]
    [InlineData("module namespace m = \"urn:m\"; declare function m:f() { 1 };")]
    public void PrologIsNotImplementedYet(string query)
    {
        var ex = Assert.Throws<XPathStaticException>(() => new XQueryCompiler().Compile(query));
        Assert.Equal("XPST0003", ex.ErrorCode);
    }

    [Fact]
    public void ParseModuleIsAStubRaisingXpst0003()
    {
        var ex = Assert.Throws<XPathStaticException>(() => XQueryParser.ParseModule("1"));
        Assert.Equal("XPST0003", ex.ErrorCode);
    }

    [Fact]
    public void InstallIsIdempotent()
    {
        XQueryEngine.Install();
        XQueryEngine.Install();
    }
}
