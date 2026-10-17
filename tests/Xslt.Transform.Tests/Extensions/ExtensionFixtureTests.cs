using System.Text;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Extensions;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;
using XsltRunner;
using Xslt.XPath.Security;
using Xslt.XPath;

namespace Xslt.Transform.Tests.Extensions;

/// <summary>
/// Package EX7: integration of host extension functions across XPath, XSLT 2.0 and 3.0, modules and packages, <c>xsl:evaluate</c> visibility,
/// the streaming fallback, concurrency and security, driven by the runner's <see cref="ExtensionFunctionFixtures"/> (the same functions the runner's
/// fixture mode and its mini catalog use). The unit-level behaviour of each feature is in the EX0..EX5 test classes next to this one.
/// </summary>
public class ExtensionFixtureTests
{
    private const string Fx = ExtensionFunctionFixtures.Namespace;

    private static string Sheet(string body, string decls = "", string version = "3.0") =>
        $"<xsl:stylesheet version=\"{version}\" xmlns:xsl=\"{T.XslNs}\" xmlns:fx=\"{Fx}\" xmlns:err=\"http://www.w3.org/2005/xqt-errors\" xmlns:map=\"http://www.w3.org/2005/xpath-functions/map\" xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" exclude-result-prefixes=\"fx err map xs\">{decls}<xsl:template match=\"/\">{body}</xsl:template></xsl:stylesheet>";

    private static XsltCompilerOptions Opts(ExtensionFunctionSet? set = null, XsltProcessorVersion v = XsltProcessorVersion.Xslt30) =>
        new() { Security = SecurityPolicyBuilder.Legacy, ExtensionFunctions = set ?? ExtensionFunctionFixtures.Set, ProcessorVersion = v };

    private static string Out(string body, string decls = "", string version = "3.0", ExtensionFunctionSet? set = null, XsltProcessorVersion v = XsltProcessorVersion.Xslt30) =>
        T.Out(Sheet(body, decls, version), options: Opts(set, v));

    private static string? Code(string body, string decls = "", ExtensionFunctionSet? set = null, Action<XsltTransformation>? setup = null) =>
        T.Code(Sheet(body, decls), setup: setup, options: Opts(set));

    // ---------------------------------------------------------------- the fixtures themselves

    [Fact]
    public void Fixtures_DescribeListsEveryFunctionAndTheDependencyKeysFollowTheArities()
    {
        var text = ExtensionFunctionFixtures.Set.Describe();
        Assert.Contains($"Q{{{Fx}}}slug(xs:string) as xs:string", text);
        Assert.Contains("[deterministic", text);
        Assert.Contains($"Q{{{Fx}}}sum-weights", text);
        Assert.Contains("motionless", text);
        Assert.Equal(ExtensionFunctionFixtures.Set.Describe(), text);   // deterministic listing

        var keys = ExtensionFunctionFixtures.DependencyKeys(ExtensionFunctionFixtures.Set);
        Assert.Contains($"Q{{{Fx}}}slug#1", keys);
        Assert.Contains($"Q{{{Fx}}}join#1", keys);
        Assert.Contains($"Q{{{Fx}}}join#2", keys);
        Assert.DoesNotContain($"Q{{{Fx}}}join#3", keys);
        Assert.DoesNotContain("Q{http://relaxng.org/ns/structure/1.0}schema-report#1", keys);   // the vendor function of catalog-010 is not pretended
        Assert.Equal([Fx], ExtensionFunctionFixtures.Set.Namespaces);
    }

    [Theory]
    [InlineData(XsltProcessorVersion.Xslt20, "2.0")]
    [InlineData(XsltProcessorVersion.Xslt30, "2.0")]
    [InlineData(XsltProcessorVersion.Xslt30, "3.0")]
    public void Xslt_TheSameFunctionsWorkInEveryProcessorMode(XsltProcessorVersion mode, string version)
    {
        var body = "<xsl:value-of select=\"fx:slug('A B'), fx:round-to(2.675, 2), fx:join(('x','y')), fx:join(('x','y'), '/'), fx:sum-weights((1, 2)), fx:range(3)\"/>";
        Assert.Equal("a-b 2.68 x+y x/y 3 1 2 3", Out(body, version: version, v: mode));
    }

    // ---------------------------------------------------------------- XPath

    private static StaticContext Ctx(ExtensionFunctionSet? set = null) =>
        StaticContext.CreateBuilder().LanguageVersion(XPathLanguageVersion.XPath31).AddNamespace("fx", Fx).AddNamespace("map", "http://www.w3.org/2005/xpath-functions/map")
            .AddExtensionFunctions(set ?? ExtensionFunctionFixtures.Set).Build();

    private static string Xp(string xpath, IItem? focus = null) =>
        string.Join(" ", XPathExpression.Compile(xpath, Ctx()).Evaluate(focus).Select(i => i.StringValue));

    private static string XpCode(string xpath)
    {
        try { Xp(xpath); return "NO-ERROR"; }
        catch (XPathErrorException e) { return e.ErrorCode; }
    }

    [Fact]
    public void XPath_PlainXPathHostSeesTheFunctions()
    {
        Assert.Equal("hello-world", Xp("fx:slug('Hello World')"));
        Assert.Equal("a+b a/b", Xp("fx:join(('a','b')), fx:join(('a','b'), '/')"));
        Assert.Equal("2 3", Xp("let $m := fx:lengths(('ab','abc','ab')) return ($m?ab, $m?abc)"));
        Assert.Equal("x@1/1", Xp("fx:focus()", XsString.Of("x")));
        Assert.Equal("none", Xp("fx:focus()"));
        Assert.Equal("true", Xp("fx:slug#1 instance of function(xs:string) as xs:string"));
        Assert.Equal("true", Xp("exists(function-lookup(QName('" + Fx + "', 'slug'), 1))"));
        Assert.Equal("false", Xp("exists(function-lookup(QName('" + Fx + "', 'slug'), 2))"));
    }

    [Theory]
    [InlineData("fx:slug(1)", "XPTY0004")]
    [InlineData("fx:slug('a', 'b')", "XPST0017")]
    [InlineData("fx:nope()", "XPST0017")]
    [InlineData("fx:to-int(3000000000)", "FORG0001")]
    [InlineData("fx:fail('x')", "XEXT0001")]
    [InlineData("fx:fail-with-code('FXTR0009')", "FXTR0009")]
    public void XPath_ErrorCodes(string xpath, string code) => Assert.Equal(code, XpCode(xpath));

    [Fact]
    public void XPath_OneCompiledExpressionIsSafeAcrossThreads()
    {
        var expr = XPathExpression.Compile("fx:slug(string(.)) || ':' || fx:join(('a','b'), '-') || ':' || fx:focus()", Ctx());
        var results = new string[64];
        Parallel.For(0, results.Length, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i =>
            results[i] = string.Join("", expr.Evaluate(XsString.Of("Item " + i)).Select(x => x.StringValue)));
        for (int i = 0; i < results.Length; i++) Assert.Equal($"item-{i}:a-b:Item {i}@1/1", results[i]);
    }

    // ---------------------------------------------------------------- modules and packages

    private static XsltCompilerOptions Modules(Dictionary<string, string> files) => new()
    {
        ExtensionFunctions = ExtensionFunctionFixtures.Set,
        ProcessorVersion = XsltProcessorVersion.Xslt30,
        StylesheetResolver = uri => files.TryGetValue(uri.AbsoluteUri, out var s) ? new MemoryStream(Encoding.UTF8.GetBytes(s)) : null,
    };

    [Fact]
    public void Modules_IncludedAndImportedModulesSeeTheFunctions()
    {
        var files = new Dictionary<string, string>
        {
            ["file:///test/inc.xsl"] = $"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{T.XslNs}\" xmlns:fx=\"{Fx}\"><xsl:variable name=\"inc\" select=\"fx:slug('Inc Var')\"/></xsl:stylesheet>",
            ["file:///test/imp.xsl"] = $"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{T.XslNs}\" xmlns:fx=\"{Fx}\"><xsl:variable name=\"imp\" select=\"fx:join(('i','m'))\"/></xsl:stylesheet>",
        };
        var main = $"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{T.XslNs}\" xmlns:fx=\"{Fx}\"><xsl:include href=\"inc.xsl\"/><xsl:import href=\"imp.xsl\"/><xsl:template match=\"/\"><xsl:value-of select=\"$inc, $imp\"/></xsl:template></xsl:stylesheet>";
        Assert.Equal("inc-var i+m", T.Out(main, options: Modules(files)));
    }

    private static string Pkg(string attrs, string body) =>
        $"<xsl:package version=\"3.0\" xmlns:xsl=\"{T.XslNs}\" xmlns:fx=\"{Fx}\" xmlns:lib=\"urn:lib\" exclude-result-prefixes=\"fx lib\" {attrs}>{body}</xsl:package>";

    private static string RunPackage(string main, string lib)
    {
        var o = new XsltCompilerOptions
        {
            Security = SecurityPolicyBuilder.Legacy, ProcessorVersion = XsltProcessorVersion.Xslt30,
            ExtensionFunctions = ExtensionFunctionFixtures.Set,
            PackageResolver = name => name == "urn:lib"
                ? [new XsltPackageSource("urn:lib", "1.0", new Uri("file:///test/lib.xsl"), () => new MemoryStream(Encoding.UTF8.GetBytes(lib)))]
                : [],
        };
        return T.Out(main, "<doc/>", t => t.InitialTemplate = new QName("", "main"), o);
    }

    [Fact]
    public void Packages_LibraryUsesUseWhenAndEvaluateWithTheSameFunctions()
    {
        // use-when inside the library calls a deterministic fixture function at compile time; xsl:evaluate inside it sees only the visible ones
        var lib = Pkg("name=\"urn:lib\" package-version=\"1.0\"",
            "<xsl:function name=\"lib:up\" visibility=\"public\"><xsl:param name=\"s\"/><xsl:evaluate xpath=\"'Q{" + Fx + "}upper(.)'\" context-item=\"$s\"/></xsl:function>" +
            "<xsl:function name=\"lib:hidden\" visibility=\"public\"><xsl:param name=\"s\"/><xsl:evaluate xpath=\"'Q{" + Fx + "}hidden-from-evaluate(.)'\" context-item=\"$s\"/></xsl:function>" +
            "<xsl:function name=\"lib:flag\" visibility=\"public\" use-when=\"fx:slug('A B') = 'a-b'\"><xsl:sequence select=\"'static'\"/></xsl:function>");
        var main = Pkg("", "<xsl:use-package name=\"urn:lib\"/><xsl:template name=\"main\" visibility=\"public\"><xsl:value-of select=\"lib:flag(), lib:up('abc')\"/>" +
            "<xsl:try><xsl:value-of select=\"lib:hidden('q')\"/><xsl:catch><xsl:value-of select=\"' ' || local-name-from-QName($err:code)\" xmlns:err=\"http://www.w3.org/2005/xqt-errors\"/></xsl:catch></xsl:try></xsl:template>");
        Assert.Equal("static ABC XTDE3160", RunPackage(main, lib));
    }

    // ---------------------------------------------------------------- xsl:evaluate visibility

    [Fact]
    public void Evaluate_ANameBuiltAtRunTimeStillCannotReachAHiddenFunction()
    {
        // the dynamic expression is data: concatenating the name does not get around the visibility flag
        var viaConcat = "<xsl:evaluate xpath=\"concat('Q{urn:xslt-runner:', 'ext-fixtures}', 'hidden-from-evaluate', '(1 to 2)')\"/>";
        var e = Assert.ThrowsAny<XPathErrorException>(() => Out(viaConcat)); Assert.True(e.ErrorCode == "XTDE3160", e.ErrorCode + ": " + e.Message);
        Assert.Equal("true", Out("<xsl:evaluate xpath=\"'empty(function-lookup(QName(&quot;" + Fx + "&quot;, &quot;hidden-from-evaluate&quot;), 1))'\"/>"));   // lookup finds nothing
        Assert.Equal("hidden:x", Out("<xsl:value-of select=\"fx:hidden-from-evaluate('x')\"/>"));   // static code is unaffected
        Assert.Equal("ABC", Out("<xsl:evaluate xpath=\"'Q{" + Fx + "}upper(&quot;abc&quot;)'\"/>"));
    }

    // ---------------------------------------------------------------- streaming fallback (EX5 end to end)

    private static (string Out, XsltStreamingStats Stats) RunStreamed(string sheet, bool streaming, bool analysis = false)
    {
        var dir = Path.Combine(Path.GetTempPath(), "extfx-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(dir);
        try
        {
            var path = Path.Combine(dir, "w.xml");
            File.WriteAllText(path, "<root><rec><b>1</b></rec><rec><b>2.5</b></rec><rec><b>2.5</b></rec></root>");
            var o = Opts();
            o.StreamingExecution = streaming;
            o.StreamabilityAnalysis = analysis;
            o.Security = SecurityPolicyBuilder.Permissive;
            var t = T.Compile(sheet, o).CreateTransformation();
            t.Security = SecurityPolicyBuilder.Permissive;
            t.Parameters[new QName("", "src")] = XsString.Of(new Uri(path).AbsoluteUri);
            var r = t.Transform();
            return (r.Serialize(r.Serialization with { OmitXmlDeclaration = true }), t.StreamingStats);
        }
        finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
    }

    private static string StreamSheet(string select) =>
        $"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{T.XslNs}\" xmlns:fx=\"{Fx}\" exclude-result-prefixes=\"fx\"><xsl:param name=\"src\"/>" +
        $"<xsl:template name=\"xsl:initial-template\"><xsl:source-document href=\"{{$src}}\" streamable=\"yes\"><out><xsl:value-of select=\"{select}\"/></out></xsl:source-document></xsl:template></xsl:stylesheet>";

    [Theory]
    [InlineData("fx:sum-weights(/root/rec/b)", "<out>6</out>")]                      // Motionless: analysed, but still not executed streamed
    [InlineData("fx:join(/root/rec/b, ',')", "<out>1,2.5,2.5</out>")]                // Unclassified: Unknown, accepted
    [InlineData("fx:slug(string(/root/rec[1]/b))", "<out>1</out>")]
    public void Streaming_AHostFunctionOverStreamedNodesFallsBackToMemoryWithTheSameResult(string select, string expected)
    {
        var sheet = StreamSheet(select);
        var mem = RunStreamed(sheet, false);
        var str = RunStreamed(sheet, true);
        Assert.Equal(expected, mem.Out);
        Assert.Equal(mem.Out, str.Out);
        Assert.False(str.Stats.Streamed);              // the construct is refused: no node is ever handed to a host function while streaming
        Assert.NotNull(str.Stats.RefusedReason);
    }

    [Fact]
    public void Streaming_ABuiltInOnTheSameShapeStillStreams_SoTheFallbackIsOnlyForHostCalls()
    {
        var builtin = RunStreamed(StreamSheet("sum(/root/rec/b)"), true);
        Assert.Equal("<out>6</out>", builtin.Out);
        Assert.True(builtin.Stats.Streamed);
    }

    [Theory]
    [InlineData("fx:sum-weights(/root/rec/b)")]
    [InlineData("fx:join(/root/rec/b, ',')")]
    public void Streaming_AnalysisNeverRejectsAHostCall(string select)
    {
        // "doubtful means accepted": neither a Motionless nor an Unclassified call raises XTSE3430 with the analysis on
        var r = RunStreamed(StreamSheet(select), false, analysis: true);
        Assert.StartsWith("<out>", r.Out);
    }

    // ---------------------------------------------------------------- concurrency

    public sealed class TagService(string tag) { public string Tag { get; } = tag; }

    private sealed class Provider(object service) : IServiceProvider
    {
        public object? GetService(Type t) => t == service.GetType() ? service : null;
    }

    [Fact]
    public void Concurrency_RunsOfOneExecutableKeepTheirOwnServicesAndPerRunInstances()
    {
        long shared = 0;
        var combined = new ExtensionFunctionSetBuilder()
            .Namespace("urn:fx:conc", ns => ns
                .Function("bump", () => Interlocked.Increment(ref shared))
                .Function("tag", (ExtensionContext c) => c.GetService<TagService>()!.Tag))
            .Build();
        var sheet = $"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{T.XslNs}\" xmlns:c=\"urn:fx:conc\" exclude-result-prefixes=\"c\"><xsl:template match=\"/\"><xsl:for-each select=\"1 to 5\"><xsl:value-of select=\"c:tag(), c:bump() gt 0\"/>;</xsl:for-each></xsl:template></xsl:stylesheet>";
        var exe = T.Compile(sheet, new XsltCompilerOptions { ExtensionFunctions = combined, ProcessorVersion = XsltProcessorVersion.Xslt30 });
        const int Runs = 96;
        var results = new string[Runs];
        Parallel.For(0, Runs, new ParallelOptions { MaxDegreeOfParallelism = 12 }, i =>
        {
            var t = exe.CreateTransformation();
            t.Services = new Provider(new TagService("run" + i));
            t.InitialContextItem = XdmTreeBuilder.Parse("<doc/>").Root;
            var r = t.Transform();
            results[i] = r.Serialize(r.Serialization with { OmitXmlDeclaration = true });
        });
        for (int i = 0; i < Runs; i++) Assert.Equal(string.Concat(Enumerable.Repeat($"run{i} true;", 5)), results[i]);
        Assert.Equal(Runs * 5, Interlocked.Read(ref shared));   // every call of every run happened exactly once
    }

    [Fact]
    public void Concurrency_PerTransformationFactoryGivesEachRunItsOwnInstance()
    {
        var set = new ExtensionFunctionSetBuilder().Type<RunCounter>(_ => new RunCounter(), ExtensionLifetime.PerTransformation).Build();
        var sheet = $"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{T.XslNs}\" xmlns:r=\"urn:fx:runcounter\" exclude-result-prefixes=\"r\"><xsl:template match=\"/\"><xsl:value-of select=\"for $i in 1 to 4 return r:next()\"/></xsl:template></xsl:stylesheet>";
        var exe = T.Compile(sheet, new XsltCompilerOptions { ExtensionFunctions = set, ProcessorVersion = XsltProcessorVersion.Xslt30 });
        var results = new string[64];
        Parallel.For(0, results.Length, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i =>
        {
            var t = exe.CreateTransformation();
            t.InitialContextItem = XdmTreeBuilder.Parse("<doc/>").Root;
            var r = t.Transform();
            results[i] = r.Serialize(r.Serialization with { OmitXmlDeclaration = true });
        });
        Assert.All(results, r => Assert.Equal("1 2 3 4", r));   // no run sees another run's counter
    }

    [XPathNamespace("urn:fx:runcounter")]
    public sealed class RunCounter
    {
        private long _n;
        [XPathFunction("next")] public long Next() => ++_n;
    }

    [Fact]
    public void Concurrency_SeveralCompilationsShareOneSet()
    {
        var results = new string[48];
        Parallel.For(0, results.Length, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i =>
            results[i] = Out("<xsl:value-of select=\"fx:slug('N " + i + "'), fx:round-to(" + i + ".5, 0)\"/>"));
        for (int i = 0; i < results.Length; i++) Assert.Equal($"n-{i} {i + 1}", results[i]);
    }

    // ---------------------------------------------------------------- security

    [Fact]
    public void Security_WithoutTheOptionNoFixtureFunctionExistsAndFunctionAvailableSaysSo()
    {
        var sheet = Sheet("<xsl:value-of select=\"function-available('fx:slug')\"/>");
        Assert.Equal("false", T.Out(sheet, options: new XsltCompilerOptions { ProcessorVersion = XsltProcessorVersion.Xslt30 }));
        Assert.Equal("XPST0017", T.Code(Sheet("<xsl:value-of select=\"fx:slug('x')\"/>"), options: new XsltCompilerOptions { ProcessorVersion = XsltProcessorVersion.Xslt30 }));
        Assert.Equal("XPST0017", T.Code(Sheet("<xsl:value-of select=\"fx:slug('x')\"/>"), options: Opts(ExtensionFunctionSet.Empty)));
    }

    [Theory]
    [InlineData("Q{clr-namespace:System}Environment.MachineName()")]
    [InlineData("Q{urn:xslt-runner:ext-fixtures}GetType()")]
    [InlineData("Q{urn:xslt-runner:ext-fixtures}Slug('x')")]            // the .NET method name, not the registered name
    [InlineData("fx:Functions.slug('x')")]
    public void Security_AStylesheetCannotReachAnythingThatWasNotRegisteredByName(string call)
    {
        Assert.Equal("XPST0017", T.Code(Sheet($"<xsl:value-of select=\"{call}\"/>"), options: Opts()));
    }

    [Fact]
    public void Security_DefaultErrorsDoNotLeakTheHostMessageOrAStackTrace()
    {
        var ex = Assert.ThrowsAny<XPathErrorException>(() => Out("<xsl:value-of select=\"fx:fail('super-secret-detail')\"/>"));
        Assert.Equal("XEXT0001", ex.ErrorCode);
        Assert.DoesNotContain("super-secret-detail", ex.Message);
        Assert.DoesNotContain(" at ", ex.Message);
        Assert.Contains("InvalidOperationException", ex.Message);
        Assert.Contains("fail", ex.Message);
        Assert.Equal("false", Out("<xsl:try><xsl:value-of select=\"fx:fail('super-secret-detail')\"/><xsl:catch><xsl:value-of select=\"contains($err:description, 'super-secret-detail')\"/></xsl:catch></xsl:try>"));
    }

    [Fact]
    public void Security_CallTimeoutIsPerCallNotPerRun()
    {
        var set = new ExtensionFunctionSetBuilder().Function("urn:fx:sec", "nap", (ExtensionContext c) =>
        {
            c.CancellationToken.WaitHandle.WaitOne(40);
            c.CancellationToken.ThrowIfCancellationRequested();
            return 1L;
        }, o => o.CallTimeout(TimeSpan.FromMilliseconds(300))).Build();
        var sheet = $"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{T.XslNs}\" xmlns:s=\"urn:fx:sec\"><xsl:template match=\"/\"><xsl:value-of select=\"sum(for $i in 1 to 12 return s:nap())\"/></xsl:template></xsl:stylesheet>";
        // twelve calls of 40 ms each exceed the 300 ms limit in total, but no single call does
        Assert.Equal("12", T.Out(sheet, options: new XsltCompilerOptions { ExtensionFunctions = set, ProcessorVersion = XsltProcessorVersion.Xslt30 }));
    }

    [Fact]
    public void Security_CancellingFromAnotherThreadStopsAWaitingHostFunction_AndOnlyThatRun()
    {
        var set = new ExtensionFunctionSetBuilder().Function("urn:fx:sec", "block", (ExtensionContext c) =>
        {
            c.CancellationToken.WaitHandle.WaitOne(TimeSpan.FromSeconds(20));
            c.CancellationToken.ThrowIfCancellationRequested();
            return "released";
        }).Function("urn:fx:sec", "quick", () => "quick").Build();
        string Sh(string call) => $"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{T.XslNs}\" xmlns:s=\"urn:fx:sec\"><xsl:template match=\"/\"><xsl:value-of select=\"{call}\"/></xsl:template></xsl:stylesheet>";
        var o = new XsltCompilerOptions { ExtensionFunctions = set, ProcessorVersion = XsltProcessorVersion.Xslt30 };
        var blocking = T.Compile(Sh("s:block()"), o);
        var quick = T.Compile(Sh("s:quick()"), o);

        using var cts = new CancellationTokenSource();
        string? code = null;
        var worker = new Thread(() =>
        {
            var t = blocking.CreateTransformation();
            t.CancellationToken = cts.Token;
            t.InitialContextItem = XdmTreeBuilder.Parse("<doc/>").Root;
            try { t.Transform(); }
            catch (XPathErrorException e) { code = e.ErrorCode; }
        }) { IsBackground = true };
        worker.Start();
        Thread.Sleep(150);
        // another run of the same set is unaffected by the first one's token
        var qt = quick.CreateTransformation();
        qt.InitialContextItem = XdmTreeBuilder.Parse("<doc/>").Root;
        var qr = qt.Transform();
        Assert.Equal("quick", qr.Serialize(qr.Serialization with { OmitXmlDeclaration = true }));
        Assert.True(worker.IsAlive);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        cts.Cancel();
        Assert.True(worker.Join(TimeSpan.FromSeconds(10)), "the cancelled run did not stop");
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(5));
        Assert.Equal("XSEC0004", code);
    }

    [Fact]
    public void Security_TrustedAndUntrustedReadersUnderTheTransformationPolicy()
    {
        var dir = Path.Combine(Path.GetTempPath(), "extfx-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(dir);
        try
        {
            var file = Path.Combine(dir, "data.txt");
            File.WriteAllText(file, "payload");
            var uri = new Uri(file).AbsoluteUri;
            var set = new ExtensionFunctionSetBuilder()
                .Function("urn:fx:sec", "trusted-read", (ExtensionContext c, string u) => { using var r = new StreamReader(c.OpenRead(c.ResolveReadAccess(new Uri(u)))); return r.ReadToEnd(); }, o => o.Trusted())
                .Function("urn:fx:sec", "untrusted-read", (ExtensionContext c, string u) => c.ResolveReadAccess(new Uri(u)).AbsoluteUri)
                .Build();
            string Sh(string call) => $"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{T.XslNs}\" xmlns:s=\"urn:fx:sec\"><xsl:template match=\"/\"><xsl:value-of select=\"{call}\"/></xsl:template></xsl:stylesheet>";
            var o = new XsltCompilerOptions { ExtensionFunctions = set, ProcessorVersion = XsltProcessorVersion.Xslt30 };
            string? Run(string call, FileAccessMode mode)
            {
                try { T.Run(Sh(call), setup: t => t.Security.FileAccess = mode, options: o); return null; }
                catch (XPathErrorException e) { return e.ErrorCode; }
            }
            Assert.Null(Run($"s:trusted-read('{uri}')", FileAccessMode.Unrestricted));
            Assert.Equal("XSEC0001", Run($"s:trusted-read('{uri}')", FileAccessMode.Deny));          // trusted, policy denies
            Assert.Equal("XEXT0003", Run($"s:untrusted-read('{uri}')", FileAccessMode.Unrestricted)); // never allowed to read through the engine
        }
        finally { Directory.Delete(dir, true); }
    }
}
