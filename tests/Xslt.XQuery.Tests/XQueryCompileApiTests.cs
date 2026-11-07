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
    public void StreamOverload_UsesTheBaseUri_AndLeavesTheCompilerUnchanged()
    {
        var c = new XQueryCompiler { StaticBaseUri = "file:///orig/" };
        var baseUri = new Uri("file:///other/q.xq");
        using var s = new MemoryStream(System.Text.Encoding.UTF8.GetBytes("string(static-base-uri())"));
        var r = c.Compile(s, baseUri).Evaluate(new DynamicContext());
        Assert.Equal("file:///other/q.xq", r[0].StringValue);
        Assert.Equal("file:///orig/", c.StaticBaseUri);
        s.Position = 0;
        Assert.Equal("file:///orig/", c.Compile(s, (Uri?)null).Evaluate(new DynamicContext())[0].StringValue);
    }

    [Fact]
    public void StreamOverload_HonoursACancelledToken()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        using var s = new MemoryStream("1"u8.ToArray());
        Assert.Equal("XSEC0004", Code(() => new XQueryCompiler().Compile(s, new Uri("file:///x/q.xq"), cts.Token)));
    }

    [Fact]
    public void UriOverload_ReadsTheFile_AndItsLocationIsTheBaseUri()
    {
        string path = Path.Combine(Path.GetTempPath(), "xq-" + Guid.NewGuid().ToString("N") + ".xq");
        File.WriteAllText(path, "string(static-base-uri())");
        try
        {
            var location = new Uri(path);
            Assert.Equal(location.AbsoluteUri, new XQueryCompiler().Compile(location).Evaluate(new DynamicContext())[0].StringValue);
        }
        finally { File.Delete(path); }
        Assert.Throws<ArgumentException>(() => new XQueryCompiler().Compile(new Uri("http://example.org/q.xq")));
        Assert.Throws<ArgumentException>(() => new XQueryCompiler().Compile(new Uri("q.xq", UriKind.Relative)));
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
