using System.Linq.Expressions;
using System.Reflection;
using System.Text;
using Xslt.XPath;
using Xslt.Schema;

namespace Xslt.Transform.Tests.Security;

/// <summary>API step 10c: the options snapshot, the compile overload set and the compile-time cancellation token (RT-05).</summary>
public class CompileApiTests
{
    private static readonly string Sheet = T.Body("<out/>");

    // ---------------------------------------------------------------- snapshot

    /// <summary>A value different from the default for every settable property; fails for a type it does not know, so a new property cannot be added unnoticed.</summary>
    private static object NonDefault(PropertyInfo p, object current)
    {
        var t = p.PropertyType;
        if (t == typeof(bool)) return !(bool)current;
        if (t == typeof(int)) return (int)current + 1;
        if (t.IsEnum) return Enum.GetValues(t).Cast<object>().First(v => !v.Equals(current));
        if (t == typeof(SecurityPolicyBuilder)) return SecurityPolicyBuilder.Permissive;
        if (t == typeof(ExtensionFunctionSet)) return ExtensionFunctionSet.Empty;
        if (t == typeof(XsdSchemaSet)) return XsdSchemaSet.Empty;
        if (typeof(Delegate).IsAssignableFrom(t))
        {
            var invoke = t.GetMethod("Invoke")!;
            var ps = invoke.GetParameters().Select(x => Expression.Parameter(x.ParameterType)).ToArray();
            return Expression.Lambda(t, Expression.Default(invoke.ReturnType), ps).Compile();
        }
        throw new InvalidOperationException($"Teach CompileApiTests.NonDefault a value for {p.DeclaringType!.Name}.{p.Name} ({t.Name}) and copy the property in XsltCompilerOptions.Snapshot");
    }

    [Fact]
    public void Snapshot_CopiesEveryPublicProperty()
    {
        var o = new XsltCompilerOptions();
        var fresh = new XsltCompilerOptions();
        var settable = typeof(XsltCompilerOptions).GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(p => p.SetMethod is { IsPublic: true }).ToList();
        Assert.True(settable.Count >= 14);
        foreach (var p in settable) p.SetValue(o, NonDefault(p, p.GetValue(fresh)!));
        o.StaticParameters[new Xslt.XPath.Xdm.QName("", "p")] = Xslt.XPath.Xdm.XsString.Of("v");

        var copy = o.Snapshot();
        Assert.NotSame(o, copy);
        foreach (var p in settable)
        {
            var original = p.GetValue(o);
            var copied = p.GetValue(copy);
            if (p.PropertyType == typeof(SecurityPolicyBuilder)) { Assert.NotSame(original, copied); Assert.Equal(((SecurityPolicyBuilder)original!).Build(), ((SecurityPolicyBuilder)copied!).Build()); }
            else Assert.True(Equals(original, copied), $"{p.Name} was not copied by Snapshot");
        }
        Assert.Equal(o.StaticParameters.Keys, copy.StaticParameters.Keys);
        Assert.NotSame(o.StaticParameters, copy.StaticParameters);
    }

    [Fact]
    public void Executable_KeepsItsOwnOptions_NotTheObjectTheHostMayChange()
    {
        var options = new XsltCompilerOptions { AllowDynamicEvaluation = true };
        var exe = new XsltCompiler(options).Compile(Sheet);
        Assert.NotSame(options, exe.Options);
        options.AllowDynamicEvaluation = false;
        options.Security.FileAccess = FileAccessMode.Unrestricted;
        Assert.True(exe.Options!.AllowDynamicEvaluation);
        Assert.Equal(SecurityPolicy.Restricted.Read.Files, exe.Options.Security.Build().Read.Files);
    }

    [Fact]
    public void OptionsChangedBetweenCompiles_AreReadAtEachCompile()
    {
        var options = new XsltCompilerOptions();
        var compiler = new XsltCompiler(options);
        var first = compiler.Compile(Sheet);
        options.EnableStreaming = true;
        var second = compiler.Compile(Sheet);
        Assert.False(first.Options!.EnableStreaming);
        Assert.True(second.Options!.EnableStreaming);
    }

    // ---------------------------------------------------------------- value equality of the policy records (step 10d)

    [Fact]
    public void Policies_BuiltSeparately_WithTheSameSettings_AreEqual()
    {
        SecurityPolicy Make(params string[] hosts) => SecurityPolicy.Restricted with
        {
            Read = SecurityPolicy.Restricted.Read with { Schemes = ["file", "https"], Hosts = [.. hosts], Ports = [8443], BaseDirectories = ["/a", "/b"] },
        };
        var a = Make("x.example.com", "*.example.org");
        var b = Make("x.example.com", "*.example.org");
        Assert.NotSame(a.Read.Hosts, b.Read.Hosts);
        Assert.Equal(a, b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
        Assert.NotEqual(a, Make("x.example.com"));
        Assert.NotEqual(a, Make("*.example.org", "x.example.com"));   // order counts: the lists are compared as written
        Assert.NotEqual(a, a with { Read = a.Read with { Ports = [8444] } });
        Func<Uri, bool> rule = _ => true;
        Assert.Equal(a with { Read = a.Read with { Custom = rule } }, a with { Read = a.Read with { Custom = rule } });
        Assert.NotEqual(a with { Read = a.Read with { Custom = rule } }, a with { Read = a.Read with { Custom = _ => true } });
    }

    [Fact]
    public void Presets_EqualTheirBuiltBuilders()
    {
        Assert.Equal(SecurityPolicy.Restricted, SecurityPolicyBuilder.Restricted.Build());
        Assert.Equal(SecurityPolicy.Permissive, SecurityPolicyBuilder.Permissive.Build());
        Assert.Equal(SecurityPolicy.Legacy, new SecurityPolicyBuilder().Build());   // an empty builder is Legacy, not Restricted (SECREV2-7)
        Assert.NotEqual(SecurityPolicy.Restricted, SecurityPolicy.Legacy);
    }

    /// <summary>SECREV2-7, kept and documented (owner decision 2026-11-20): assigning an empty builder with one tweak replaces the Restricted default by Legacy plus that tweak. Pinned so that a change is a conscious one.</summary>
    [Fact]
    public void AnEmptyBuilderWithOneTweak_ReplacesTheRestrictedDefault_ByLegacyPlusTheTweak()
    {
        Assert.Equal(SecurityPolicy.Restricted, new XsltCompilerOptions().Security.Build());   // the default is Restricted
        var options = new XsltCompilerOptions { Security = new SecurityPolicyBuilder { AllowNetwork = true } };
        var policy = options.Security.Build();
        Assert.NotEqual(SecurityPolicy.Restricted, policy);
        Assert.Equal(new SecurityPolicyBuilder { AllowNetwork = true }.Build(), policy);
        Assert.Equal(SecurityPolicy.Legacy, new SecurityPolicyBuilder().Build());
        Assert.Equal(SecurityPolicy.Legacy.Limits, policy.Limits);   // no limits, as in Legacy
    }

    // ---------------------------------------------------------------- overloads

    private static string Run(XsltExecutable exe) { var t = exe.CreateTransformation(); t.InitialContextItem = Xslt.XPath.Xdm.XdmTreeBuilder.Parse("<doc/>").Root; var r = t.Transform(); return r.Serialize(new Xslt.XPath.Serialization31.SerializationParameters()); }

    [Fact]
    public void StringAndTextReaderOverloads_CompileText()
    {
        var c = new XsltCompiler();
        Assert.Equal("<out/>", Run(c.Compile(Sheet)));
        Assert.Equal("<out/>", Run(c.Compile(new StringReader(Sheet), new Uri("file:///test/main.xsl"))));
    }

    [Fact]
    public void TextOverloads_IgnoreADeclaredEncoding()
    {
        var sheet = "<?xml version=\"1.0\" encoding=\"ISO-8859-1\"?>" + T.Body("<out>é€</out>");
        Assert.Equal("<out>é€</out>", Run(new XsltCompiler().Compile(sheet)));
    }

    [Fact]
    public void UriOverload_ReadsTheFile_AndRequiresAnAbsoluteUri()
    {
        var path = Path.Combine(Path.GetTempPath(), "xslt-compile-" + Guid.NewGuid().ToString("N") + ".xsl");
        File.WriteAllText(path, Sheet, new UTF8Encoding(false));
        try { Assert.Equal("<out/>", Run(new XsltCompiler().Compile(new Uri(path)))); }
        finally { File.Delete(path); }
        Assert.Throws<ArgumentException>(() => new XsltCompiler().Compile(new Uri("main.xsl", UriKind.Relative)));
        Assert.Throws<ArgumentException>(() => new XsltCompiler().Compile(new Uri("http://example.com/main.xsl")));
    }

    [Fact]
    public void UriOverload_UsesTheStylesheetResolverWhenSet()
    {
        var files = new Dictionary<string, string> { ["file:///test/r.xsl"] = Sheet };
        Assert.Equal("<out/>", Run(new XsltCompiler(T.Resolver(files)).Compile(new Uri("file:///test/r.xsl"))));
    }

    // ---------------------------------------------------------------- cancellation (RT-05)

    private static string? Code(Action a)
    {
        try { a(); return null; }
        catch (XPathErrorException e) { return e.ErrorCode; }
    }

    [Fact]
    public void Xslt_CancelledToken_StopsTheCompilation()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var c = new XsltCompiler();
        Assert.Equal("XSEC0004", Code(() => c.Compile(Sheet, null, cts.Token)));
        Assert.Equal("XSEC0004", Code(() => c.Compile(new Uri("file:///test/main.xsl"), new MemoryStream(Encoding.UTF8.GetBytes(Sheet)), cts.Token)));
        Assert.Null(Code(() => c.Compile(Sheet, null, CancellationToken.None)));
    }

    [Fact]
    public void Xslt_TokenCancelledWhileAStaticExpressionRuns_StopsIt()
    {
        // A static variable that would run for a very long time (the policy of the default options has no step limit of its own that would end it first).
        var sheet = T.Sheet("<xsl:param name=\"p\" static=\"yes\" select=\"sum(for $i in 1 to 2000000000 return $i)\"/><xsl:template match=\"/\"><out/></xsl:template>", "xmlns:xs=\"http://www.w3.org/2001/XMLSchema\"")
            .Replace("version=\"2.0\"", "version=\"3.0\"");
        var options = new XsltCompilerOptions { Security = SecurityPolicyBuilder.Permissive };
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
        var sw = System.Diagnostics.Stopwatch.StartNew();
        Assert.Equal("XSEC0004", Code(() => new XsltCompiler(options).Compile(sheet, null, cts.Token)));
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(30), sw.Elapsed.ToString());
    }

    [Fact]
    public void XPath_CancelledToken_StopsTheCompilation()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.Equal("XSEC0004", Code(() => XPathExpression.Compile("1 + 1", null, cts.Token)));
        Assert.Equal("2", XPathExpression.Compile("1 + 1", null, CancellationToken.None).Evaluate(new DynamicContext())[0].StringValue);
    }
}
