using Xslt.XPath.Evaluation;
using Xslt.XPath.Security;
using Xslt.XPath;

namespace Xslt.XQuery.Tests;

/// <summary>API step 10c: the compile overloads and the compile-time cancellation token (RT-05) of the query compiler.</summary>
public class XQueryCompileApiTests
{
    private static string? Code(Action a)
    {
        try { a(); return null; }
        catch (XPathErrorException e) { return e.ErrorCode; }
    }

    [Fact]
    public void CancelledToken_StopsCompile_AndCompileLibrary()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var c = new XQueryCompiler();
        Assert.Equal("XSEC0004", Code(() => c.Compile("1 + 1", cts.Token)));
        Assert.Equal("XSEC0004", Code(() => c.Compile(new StringReader("1 + 1"), cts.Token)));
        Assert.Equal("XSEC0004", Code(() => c.CompileLibrary("module namespace m = 'urn:m'; declare function m:f() { 1 };", null, cts.Token)));
        Assert.Null(Code(() => c.Compile("1 + 1", CancellationToken.None)));
    }

    [Fact]
    public void TextReaderOverload_CompilesTheText()
    {
        var result = new XQueryCompiler().Compile(new StringReader("1 + 2")).Evaluate(new DynamicContext());
        Assert.Equal("3", result[0].StringValue);
    }

    [Fact]
    public void Executable_IsNotAffectedByLaterChangesOfTheCompiler()
    {
        var c = new XQueryCompiler { Security = SecurityPolicy.Restricted };
        var exe = c.Compile("1");
        c.Security = SecurityPolicy.Permissive;
        c.StaticBaseUri = "file:///elsewhere/";
        Assert.Equal(SecurityPolicy.Restricted, exe.Security);
        Assert.Null(exe.StaticContext.BaseUri);
    }
}
