using Xslt.XPath.Evaluation;
using Xslt.XPath.Parsing;
using Xslt.XPath.Xdm;
using Xslt.XQuery;

namespace Xslt.XQuery.Tests;

[Collection("XQuery registry")]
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

    [Fact]
    public void ParseModuleParsesAPrologFreeBody()
    {
        var ast = XQueryParser.ParseModule("1");
        Assert.Empty(ast.Declarations);
        Assert.NotNull(ast.Body);
        Assert.False(ast.IsLibrary);
    }

    [Fact]
    public void InstallIsIdempotent()
    {
        try
        {
            XQueryEngine.Install();
            XQueryEngine.Install();
        }
        finally { XQueryEngine.Uninstall(); }
    }
}
