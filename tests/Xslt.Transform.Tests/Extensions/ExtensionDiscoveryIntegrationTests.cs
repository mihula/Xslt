using Xslt.XPath.Extensions;

namespace Xslt.Transform.Tests.Extensions;

/// <summary>Package EX2: attribute-discovered and typed-builder functions called from a stylesheet (instances, lifetimes, optional arities, AddAssembly).</summary>
public class ExtensionDiscoveryIntegrationTests
{
    private const string Ns = "urn:acme:xd";

    [XPathNamespace(Ns)]
    public sealed class Greeter(string salutation)
    {
        public Greeter() : this("Hello") { }
        public string Salutation { get; } = salutation;

        [XPathFunction] public string Greet(string name, string? suffix = null) => Salutation + " " + name + suffix;
        [XPathFunction("shout-all")] public string ShoutAll(params string[] names) => string.Join(",", names.Select(n => n.ToUpperInvariant())) + "!";
        [XPathFunction(Deterministic = true)] public static long Triple(long n) => n * 3;
        [XPathFunction] public static string Opt(string a, [XPathOptional] string? b) => a + (b ?? "_");
        [XPathFunction] public static string CtxItem(ExtensionContext c) => c.ContextItem.StringValue;
    }

    [XPathNamespace(Ns)]
    public sealed class AssemblyFns
    {
        [XPathFunction] public static string FromAssembly() => "scanned";
    }

    private sealed class Provider(object service) : IServiceProvider
    {
        public object? GetService(Type t) => t.IsInstanceOfType(service) ? service : null;
    }

    private static string Sheet(string body, string decls = "") =>
        $"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{T.XslNs}\" xmlns:a=\"{Ns}\" xmlns:err=\"http://www.w3.org/2005/xqt-errors\" exclude-result-prefixes=\"a err\">{decls}<xsl:template match=\"/\">{body}</xsl:template></xsl:stylesheet>";

    private static XsltCompilerOptions Opts(ExtensionFunctionSet set) => new() { ExtensionFunctions = set, ProcessorVersion = XsltProcessorVersion.Xslt30 };

    private static string Out(ExtensionFunctionSet set, string body, string decls = "", string xml = "<doc>ctx</doc>", Action<XsltTransformation>? setup = null) =>
        T.Out(Sheet(body, decls), xml, setup, Opts(set));

    private static string? Code(ExtensionFunctionSet set, string body, Action<XsltTransformation>? setup = null) =>
        T.Code(Sheet(body), "<doc/>", setup, Opts(set));

    public static TheoryData<ExtensionInvokerMode> Modes => new() { ExtensionInvokerMode.Compiled, ExtensionInvokerMode.Reflection };

    [Theory, MemberData(nameof(Modes))]
    public void TypeWithAnExplicitInstance_IsCalledFromTheStylesheet(ExtensionInvokerMode mode)
    {
        var set = new ExtensionFunctionSetBuilder().InvokerMode(mode).Type(new Greeter("Hi")).Build();
        Assert.Equal("Hi bob|Hi bob!|BOB,AL!|9|x_|xy|ctx",
            Out(set, "<xsl:value-of select=\"a:greet('bob'), a:greet('bob', '!'), a:shout-all('bob', 'al'), a:triple(3), a:opt('x'), a:opt('x', 'y'), a:ctx-item()\" separator=\"|\"/>"));
        Assert.Equal("true false true false", Out(set, "<xsl:value-of select=\"function-available('a:greet', 1), function-available('a:greet', 3), function-available('a:opt', 2), function-available('a:opt', 3)\"/>"));
    }

    [Fact]
    public void DiscoveredFunctionsFollowTheNormalRules_UseWhenAndUnknowns()
    {
        var set = new ExtensionFunctionSetBuilder().Type(new Greeter()).Build();
        // Deterministic and context free: allowed in use-when; the instance method is not (available, but denied there).
        Assert.Equal("xon", Out(set, "<xsl:value-of select=\"'x'\" use-when=\"a:triple(2) = 6\"/>on"));
        Assert.Equal("XPST0017", Code(set, "<xsl:value-of select=\"a:not-there('x')\"/>"));
        Assert.Equal("XPST0017", Code(set, "<xsl:value-of select=\"a:triple(1, 2)\"/>"));
    }

    [Fact]
    public void InstanceFromTheTransformationServiceProvider()
    {
        var set = new ExtensionFunctionSetBuilder().Type<Greeter>().Build();
        Assert.Equal("Moin bob", Out(set, "<xsl:value-of select=\"a:greet('bob')\"/>", setup: t => t.Services = new Provider(new Greeter("Moin"))));
        Assert.Equal("9", Out(set, "<xsl:value-of select=\"a:triple(3)\"/>"));                    // static: no provider needed
    }

    [Fact]
    public void MissingInstanceIsXEXT0016_AndCatchable()
    {
        var set = new ExtensionFunctionSetBuilder().Type<Greeter>().Build();
        Assert.Equal("XEXT0016", Code(set, "<xsl:value-of select=\"a:greet('bob')\"/>"));
        Assert.Equal("caught XEXT0016", Out(set, "<xsl:try><xsl:value-of select=\"a:greet('bob')\"/><xsl:catch>caught <xsl:value-of select=\"local-name-from-QName($err:code)\"/></xsl:catch></xsl:try>"));
    }

    [Fact]
    public void FactoryLifetimes_PerTransformationSingletonAndPerCall()
    {
        int perRun = 0, single = 0, perCall = 0;
        var body = "<xsl:value-of select=\"a:greet('1'), a:greet('2')\"/>";
        var perRunSet = new ExtensionFunctionSetBuilder().Type<Greeter>(_ => new Greeter("r" + ++perRun), ExtensionLifetime.PerTransformation).Build();
        Assert.Equal("r1 1 r1 2", Out(perRunSet, body));          // one instance for the whole run
        Assert.Equal("r2 1 r2 2", Out(perRunSet, body));          // a new one for the next run
        Assert.Equal(2, perRun);

        var singleSet = new ExtensionFunctionSetBuilder().Type<Greeter>(_ => new Greeter("s" + ++single), ExtensionLifetime.Singleton).Build();
        Assert.Equal("s1 1 s1 2", Out(singleSet, body));
        Assert.Equal("s1 1 s1 2", Out(singleSet, body));
        Assert.Equal(1, single);

        var callSet = new ExtensionFunctionSetBuilder().Type<Greeter>(_ => new Greeter("c" + ++perCall), ExtensionLifetime.PerCall).Build();
        Assert.Equal("c1 1 c2 2", Out(callSet, body));
    }

    [Fact]
    public void PerTransformationFactoryReceivesTheTransformationProvider()
    {
        IServiceProvider? seen = null;
        var provider = new Provider(new object());
        var set = new ExtensionFunctionSetBuilder().Type<Greeter>(sp => { seen = sp; return new Greeter(); }, ExtensionLifetime.PerTransformation).Build();
        Out(set, "<xsl:value-of select=\"a:greet('x')\"/>", setup: t => t.Services = provider);
        Assert.Same(provider, seen);
    }

    [Fact]
    public void AddAssembly_FunctionsAreCallable()
    {
        var set = new ExtensionFunctionSetBuilder()
            .AddAssembly(typeof(ExtensionDiscoveryIntegrationTests).Assembly, t => t.DeclaringType == typeof(ExtensionDiscoveryIntegrationTests))
            .Build();
        Assert.Equal("scanned 9", Out(set, "<xsl:value-of select=\"a:from-assembly(), a:triple(3)\"/>"));
    }

    [Fact]
    public void TypedOverloadsAndMethodInfo_FromAStylesheet()
    {
        var set = new ExtensionFunctionSetBuilder()
            .Function<string, long, string>(Ns, "rep", (s, n) => string.Concat(Enumerable.Repeat(s, (int)n)))
            .Function(Ns, "mi", typeof(Greeter).GetMethod(nameof(Greeter.Triple))!)
            .Build();
        Assert.Equal("ababab 12", Out(set, "<xsl:value-of select=\"a:rep('ab', 3), a:mi(4)\"/>"));
    }

    [Fact]
    public void WithoutAnyRegistrationTheStylesheetSeesNothing()
    {
        Assert.Equal("XPST0017", T.Code(Sheet("<xsl:value-of select=\"a:triple(3)\"/>"), options: new XsltCompilerOptions { ProcessorVersion = XsltProcessorVersion.Xslt30 }));
    }
}
