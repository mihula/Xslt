using Xslt.Transform;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Security;
using Xslt.XPath.Xdm;
using Xslt.XPath;

namespace Xslt.XQuery.Tests;

/// <summary>SEC8: the XQuery compiler and run contexts accept the security policy; XSEC errors are not catchable by try/catch.</summary>
public sealed class XQuerySecurityTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "sec8q-" + Guid.NewGuid().ToString("N"));
    private readonly string _inside, _outside;

    public XQuerySecurityTests()
    {
        _inside = Path.Combine(_root, "inside");
        _outside = Path.Combine(_root, "outside");
        Directory.CreateDirectory(_inside);
        Directory.CreateDirectory(_outside);
        File.WriteAllText(Path.Combine(_inside, "a.xml"), "<r>in</r>");
        File.WriteAllText(Path.Combine(_outside, "secret.xml"), "<r>secret</r>");
    }

    public void Dispose() { try { Directory.Delete(_root, true); } catch (IOException) { } }

    private string SecretUri => new Uri(Path.Combine(_outside, "secret.xml")).AbsoluteUri;

    private XQueryCompiler Compiler(SecurityPolicy? policy) =>
        new() { StaticBaseUri = new Uri(Path.Combine(_inside, "q.xq")).AbsoluteUri, Security = policy };

    private static string Run(XQueryExecutable q) => string.Join(" ", q.Evaluate(new DynamicContext()).Select(i => i.StringValue));

    private static string Code(Func<string> f)
    {
        try { f(); }
        catch (XPathDynamicException e) { return e.ErrorCode; }
        return "NO-ERROR";
    }

    [Fact]
    public void CompilerPolicy_AllowsBelowTheBase() =>
        Assert.Equal("in", Run(Compiler(SecurityPolicy.Legacy).Compile("string(doc('a.xml')/r)")));

    [Fact]
    public void CompilerPolicy_DeniesOutsideTheBase() =>
        Assert.Equal("XSEC0001", Code(() => Run(Compiler(SecurityPolicy.Legacy).Compile($"string(doc('{SecretUri}')/r)"))));

    [Fact]
    public void RunPolicy_OverridesTheCompilerPolicy()
    {
        var q = Compiler(SecurityPolicy.Permissive).Compile($"string(doc('{SecretUri}')/r)");
        Assert.Equal("secret", Run(q));
        Assert.Equal("XSEC0001", Code(() => string.Join("", q.Evaluate(new XQueryContext { Security = SecurityPolicy.Legacy }).Select(i => i.StringValue))));
    }

    [Fact]
    public void XQueryContext_CarriesThePolicyIntoTheDynamicContext()
    {
        var ctx = new XQueryContext { Security = SecurityPolicy.Legacy }.CreateDynamicContext();
        Assert.Same(SecurityPolicy.Legacy, ctx.Security);
    }

    [Fact]
    public void PolicyDenial_IsNotCaughtByTryCatch() =>
        Assert.Equal("XSEC0001", Code(() => Run(Compiler(SecurityPolicy.Legacy).Compile($"try {{ doc('{SecretUri}') }} catch * {{ 'caught' }}"))));

    [Fact]
    public void MissingDocument_IsStillCatchable_Fodc0002() =>
        Assert.Equal("caught", Run(Compiler(SecurityPolicy.Legacy).Compile("try { doc('missing.xml') } catch err:FODC0002 { 'caught' }")));

    [Fact]
    public void DocumentCache_IsPerRun()
    {
        var file = Path.Combine(_inside, "c.xml");
        File.WriteAllText(file, "<r>one</r>");
        var q = Compiler(SecurityPolicy.Legacy).Compile("string(doc('c.xml')/r)");
        Assert.Equal("one", Run(q));
        File.WriteAllText(file, "<r>two</r>");
        Assert.Equal("two", Run(q));   // a new run does not see the tree cached by the previous one
    }

    [Fact]
    public void Denial_HoldsInGlobalVariableFunctionAndContextItemInitializers()
    {
        var c = Compiler(SecurityPolicy.Legacy);
        Assert.Equal("XSEC0001", Code(() => Run(c.Compile($"declare variable $d := doc('{SecretUri}'); string($d/r)"))));
        Assert.Equal("XSEC0001", Code(() => Run(c.Compile($"declare function local:f() {{ doc('{SecretUri}') }}; string(local:f()/r)"))));
        Assert.Equal("XSEC0001", Code(() => Run(c.Compile($"declare context item := doc('{SecretUri}'); string(./r)"))));
        // the same prolog is fine below the base directory
        Assert.Equal("in", Run(c.Compile("declare variable $d := doc('a.xml'); declare function local:f() { doc('a.xml') }; string($d/r)")));
        Assert.Equal("in", Run(c.Compile("declare function local:f() { doc('a.xml') }; string(local:f()/r)")));
        Assert.Equal("in", Run(c.Compile("declare context item := doc('a.xml'); string(./r)")));
    }

    [Fact]
    public void Limits_OfTheCompilerPolicy_ApplyToTheBodyAndToFunctions()
    {
        var c = Compiler(SecurityPolicy.Permissive with { Limits = new SecurityLimits { MaxStringLength = 10 } });
        Assert.Equal("XSEC0002", Code(() => Run(c.Compile("string-join(for $i in 1 to 20 return 'a', '')"))));
        Assert.Equal("XSEC0002", Code(() => Run(c.Compile("declare function local:f() { string-join(for $i in 1 to 20 return 'a', '') }; local:f()"))));
        Assert.Equal("aaa", Run(c.Compile("string-join(for $i in 1 to 3 return 'a', '')")));
        Assert.Equal("XSEC0002", Code(() => Run(Compiler(SecurityPolicy.Permissive with { Limits = new SecurityLimits { MaxSequenceLength = 5 } }).Compile("count(1 to 10) + count(tokenize('a b c d e f g', ' '))"))));
    }

    [Fact]
    public void WithoutPolicy_TheDefaultAccessRulesApply_SEC10b()
    {
        // no policy: files below the directory of the base URI only (Legacy access rules), never an unpoliced read
        Assert.Equal("XSEC0001", Code(() => Run(Compiler(null).Compile($"string(doc('{SecretUri}')/r)"))));
        Assert.Equal("in", Run(Compiler(null).Compile("string(doc('a.xml')/r)")));
    }

    [Fact]
    public void DocumentResolver_StaysTrusted()
    {
        var node = XPath.Xdm.Nodes.XdmTreeBuilder.Load(new MemoryStream("<r>host</r>"u8.ToArray()), "urn:host").Root;
        var q = Compiler(SecurityPolicy.Legacy).Compile("string(doc('urn:x')/r)");
        var r = q.Evaluate(new XQueryContext { DocumentResolver = _ => node });
        Assert.Equal("host", r[0].StringValue);
    }

    private const string Loop = "sum(for $i in 1 to 50000000 return $i * 2)";

    [Fact]
    public void PolicyWithMaxSteps_EndsAnInfiniteQuery_Xsec0003_SEC10b()
    {
        var policy = SecurityPolicy.Legacy with { Limits = new SecurityLimits { MaxSteps = 10_000 } };
        Assert.Equal("XSEC0003", Code(() => Run(Compiler(policy).Compile(Loop))));
    }

    [Fact]
    public void CancelledToken_EndsAQuery_Xsec0004_SEC10b()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var q = Compiler(null).Compile("sum(for $i in 1 to 100000 return $i)");
        Assert.Equal("XSEC0004", Code(() => string.Join(" ", q.Evaluate(new DynamicContext(), cts.Token).Select(i => i.StringValue))));
        Assert.Equal("XSEC0004", Code(() => string.Join(" ", q.Evaluate(new XQueryContext(), cts.Token).Select(i => i.StringValue))));
        Assert.Equal("5000050000", string.Join(" ", q.Evaluate(new DynamicContext(), CancellationToken.None).Select(i => i.StringValue)));   // a token that cannot be cancelled costs nothing and changes nothing
    }

    [Fact]
    public void WithoutPolicy_DocumentIdentityHoldsInsideOneRun_SEC10b() =>
        Assert.Equal("true", Run(Compiler(null).Compile("string(doc('a.xml') is doc('a.xml'))")));
}
