using Xslt.XPath;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Parsing;
using Xslt.XPath.Schema;
using Xslt.XPath.Security;
using Xslt.XPath.Xdm;
using Xslt.XQuery;

namespace Xslt.XQuery.Tests;

/// <summary>
/// RT-05 follow-up: a cancellation token also stops the parsers while they run (XPath, XQuery; the XPath expressions of a stylesheet reach the same parser) and the
/// import chain of an XQuery query between two modules. Before, the token was looked at before and after parsing only. The tests cancel from inside the work
/// (a schema lookup of the parser, a module resolver), so they do not depend on timing: they count the work done after the cancel.
/// </summary>
public sealed class ParserCancellationTests
{
    private const int Items = 400;

    private static string Expression => "concat(" + string.Join(",", Enumerable.Repeat("1 instance of schema-element(a)", Items)) + ")";

    /// <summary>A schema context that cancels at its <paramref name="cancelAt"/>-th lookup (the parser asks it once per <c>schema-element(a)</c>) and counts all lookups.</summary>
    private sealed class CancellingSchema(CancellationTokenSource cts, int cancelAt) : ISchemaContext
    {
        public int Lookups;
        public bool IsSchemaAware => true;
        public bool TryGetType(QName name, out ISchemaType type) { type = null!; return false; }
        public bool TryGetElement(QName name, out ISchemaElementDecl declaration)
        {
            if (++Lookups == cancelAt) cts.Cancel();
            declaration = null!;
            return true;
        }
        public bool TryGetAttribute(QName name, out ISchemaAttributeDecl declaration) { declaration = null!; return false; }
    }

    [Fact]
    public void XPathParser_StopsWithinAFewTokensOfTheCancel()
    {
        using var cts = new CancellationTokenSource();
        var schema = new CancellingSchema(cts, cancelAt: 5);
        var e = Assert.Throws<SecurityPolicyException>(() => XPathParser.Parse(Expression, null, false, XPathLanguageVersion.XPath31, 500, schema, cts.Token));
        Assert.Equal("XSEC0004", e.ErrorCode);
        Assert.True(schema.Lookups < 5 + 60, $"{schema.Lookups} of {Items} lookups were made");
    }

    [Fact]
    public void XQueryParser_StopsWithinAFewTokensOfTheCancel()
    {
        using var cts = new CancellationTokenSource();
        var schema = new CancellingSchema(cts, cancelAt: 5);
        var e = Assert.Throws<SecurityPolicyException>(() => XQueryParser.ParseModule(Expression, null, schema, cts.Token));
        Assert.Equal("XSEC0004", e.ErrorCode);
        Assert.True(schema.Lookups < 5 + 60, $"{schema.Lookups} of {Items} lookups were made");
    }

    [Fact]
    public void WithoutAToken_TheParsersRunToTheEnd()
    {
        using var never = new CancellationTokenSource();
        var schema = new CancellingSchema(never, cancelAt: -1);
        XPathParser.Parse(Expression, null, false, XPathLanguageVersion.XPath31, 500, schema);
        Assert.Equal(Items, schema.Lookups);
        schema = new CancellingSchema(never, cancelAt: -1);
        XPathParser.Parse(Expression, null, false, XPathLanguageVersion.XPath31, 500, schema, never.Token);
        Assert.Equal(Items, schema.Lookups);
    }

    [Fact]
    public void XQueryImportChain_IsCancellableBetweenModules()
    {
        using var cts = new CancellationTokenSource();
        var resolver = new CountingResolver(cts, cancelAt: 5, total: 300);
        var compiler = new XQueryCompiler { ModuleResolver = resolver };
        var e = Assert.Throws<SecurityPolicyException>(() => compiler.Compile("import module namespace m='urn:m0'; 1", cts.Token));
        Assert.Equal("XSEC0004", e.ErrorCode);
        Assert.True(resolver.Calls <= 7, $"the import chain went on for {resolver.Calls} modules after the token was cancelled");
    }

    [Fact]
    public void XQueryLibraryImportChain_IsCancellableBetweenModules()
    {
        using var cts = new CancellationTokenSource();
        var resolver = new CountingResolver(cts, cancelAt: 5, total: 300);
        var compiler = new XQueryCompiler { ModuleResolver = resolver };
        var e = Assert.Throws<SecurityPolicyException>(() => compiler.CompileLibrary("module namespace x='urn:x'; import module namespace m='urn:m0';", null, cts.Token));
        Assert.Equal("XSEC0004", e.ErrorCode);
        Assert.True(resolver.Calls <= 7, $"the import chain went on for {resolver.Calls} modules after the token was cancelled");
    }

    [Fact]
    public void XQueryImportChain_WithoutACancel_Completes()
    {
        var resolver = new CountingResolver(null, cancelAt: -1, total: 50);
        var q = new XQueryCompiler { ModuleResolver = resolver }.Compile("import module namespace m='urn:m0'; 1", CancellationToken.None);
        Assert.NotNull(q);
        Assert.Equal(50, resolver.Calls);
    }

    [Fact]
    public void XQueryImportChain_TooDeep_IsAStaticErrorNotAStackOverflow()
    {
        // 20 000 modules, each importing the next: the loader recursed once per module and ended the process.
        var resolver = new CountingResolver(null, cancelAt: -1, total: 20_000);
        var e = Assert.Throws<XPathStaticException>(() => new XQueryCompiler { ModuleResolver = resolver }.Compile("import module namespace m='urn:m0'; 1"));
        Assert.Equal("XSEC0002", e.ErrorCode);
    }

    private sealed class CountingResolver(CancellationTokenSource? cts, int cancelAt, int total) : IModuleResolver
    {
        public int Calls;

        public IReadOnlyList<XQueryModuleSource> Resolve(string namespaceUri, IReadOnlyList<string> locationHints, string? baseUri)
        {
            int i = int.Parse(namespaceUri["urn:m".Length..]);
            Calls++;
            if (Calls == cancelAt) cts!.Cancel();
            string next = i + 1 < total ? $"import module namespace n='urn:m{i + 1}';" : "";
            string text = $"module namespace m{i}='urn:m{i}'; {next} declare function m{i}:f() {{ 1 }};";
            return [new XQueryModuleSource(text, $"mem:{i}")];
        }
    }
}
