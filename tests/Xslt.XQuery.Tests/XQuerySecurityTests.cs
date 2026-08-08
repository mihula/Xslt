using Xslt.Transform;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Security;
using Xslt.XPath.Xdm;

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
        catch (XPathException e) { return e.ErrorCode; }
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
    public void WithoutPolicy_BehaviourIsUnchanged() =>
        Assert.Equal("secret", Run(Compiler(null).Compile($"string(doc('{SecretUri}')/r)")));

    [Fact]
    public void DocumentResolver_StaysTrusted()
    {
        var node = XPath.Xdm.Nodes.XdmTreeBuilder.Load(new MemoryStream("<r>host</r>"u8.ToArray()), "urn:host").Root;
        var q = Compiler(SecurityPolicy.Legacy).Compile("string(doc('urn:x')/r)");
        var r = q.Evaluate(new XQueryContext { DocumentResolver = _ => node });
        Assert.Equal("host", r[0].StringValue);
    }
}
