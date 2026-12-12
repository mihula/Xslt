using Xslt.Transform;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Security;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Tests;

/// <summary>Fn:doc, doc-available, unparsed-text, json-doc in XPath-only use go through the policy of the context; per-run cache; no policy keeps the old behaviour.</summary>
public sealed class XPathOnlyAccessPolicyTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "sec8-" + Guid.NewGuid().ToString("N"));
    private readonly string _inside, _outside;

    public XPathOnlyAccessPolicyTests()
    {
        _inside = Path.Combine(_root, "inside");
        _outside = Path.Combine(_root, "outside");
        Directory.CreateDirectory(_inside);
        Directory.CreateDirectory(_outside);
        File.WriteAllText(Path.Combine(_inside, "a.xml"), "<r>in</r>");
        File.WriteAllText(Path.Combine(_inside, "t.txt"), "hello");
        File.WriteAllText(Path.Combine(_inside, "j.json"), "{\"k\": 1}");
        File.WriteAllText(Path.Combine(_outside, "secret.xml"), "<r>secret</r>");
        File.WriteAllText(Path.Combine(_outside, "secret.txt"), "secret text");
        File.WriteAllText(Path.Combine(_outside, "secret.json"), "{\"k\": 2}");
    }

    public void Dispose() { try { Directory.Delete(_root, true); } catch (IOException) { } }

    private string InsideUri(string name = "") => new Uri(Path.Combine(_inside, name)).AbsoluteUri;
    private string OutsideUri(string name) => new Uri(Path.Combine(_outside, name)).AbsoluteUri;

    private static readonly SecurityPolicy BaseRelative = SecurityPolicy.Legacy;
    private static readonly SecurityPolicy NoFiles = SecurityPolicy.Legacy with { Read = new UriPolicy { Files = FileAccessMode.Deny } };

    private DynamicContext Context(SecurityPolicy? policy)
    {
        var ctx = new DynamicContext((IItem?)null) { Static = StaticContext.CreateBuilder().LanguageVersion(XPathLanguageVersion.XPath31).BaseUri(InsideUri("q.xml")).Build() };
        if (policy != null) ctx.Security = policy;
        return ctx;
    }

    private string Eval(string xpath, SecurityPolicy? policy) => Evaluation.X.Str(Run(xpath, Context(policy)));

    private static XdmSequence Run(string xpath, DynamicContext ctx) => XPathExpression.Compile(xpath, ctx.Static).Evaluate(ctx);

    private string Code(string xpath, SecurityPolicy? policy, DynamicContext? ctx = null)
    {
        try { Run(xpath, ctx ?? Context(policy)); }
        catch (XPathDynamicException e) { return e.ErrorCode; }
        return "NO-ERROR";
    }

    [Fact]
    public void Doc_BelowTheBaseDirectory_IsAllowed() => Assert.Equal("in", Eval("string(doc('a.xml')/r)", BaseRelative));

    [Theory]
    [InlineData("doc")]
    [InlineData("unparsed-text")]
    [InlineData("json-doc")]
    public void OutsideTheBaseDirectory_IsDenied_Xsec0001(string fn)
    {
        string file = fn.StartsWith("unparsed") ? "secret.txt" : fn == "json-doc" ? "secret.json" : "secret.xml";
        Assert.Equal("XSEC0001", Code($"{fn}('{OutsideUri(file)}')", BaseRelative));
        Assert.Equal("XSEC0001", Code($"{fn}('../outside/{file}')", BaseRelative));   // relative traversal
    }

    [Theory]
    [InlineData("doc-available")]
    [InlineData("unparsed-text-available")]
    public void AvailableFunctions_AnswerFalseForADenial(string fn)
    {
        string file = fn.StartsWith("unparsed") ? "secret.txt" : "secret.xml";
        foreach (var policy in new SecurityPolicy?[] { BaseRelative, null })
        {
            Assert.Equal("false", Eval($"string({fn}('{OutsideUri(file)}'))", policy));
            Assert.Equal("false", Eval($"string({fn}('../outside/{file}'))", policy));
        }
        Assert.Equal("false", Eval($"string({fn}('{(fn.StartsWith("unparsed") ? "t.txt" : "a.xml")}'))", NoFiles));   // denied by the policy, not missing
        // the guard idiom works and the denial gives no other answer than a missing resource
        Assert.Equal("none", Eval($"if ({fn}('{OutsideUri(file)}')) then 'read' else 'none'", BaseRelative));
    }

    [Theory]
    [InlineData("doc-available('{0}')")]
    [InlineData("unparsed-text-available('{0}')")]
    public void AvailableFunctions_AbortOnALimit(string call)
    {
        // a limit is not an answer about the resource: XSEC0002 aborts inside the function
        var small = BaseRelative with { Limits = BaseRelative.Limits with { MaxDocumentBytes = 3 } };
        string uri = call.StartsWith("unparsed") ? "t.txt" : "a.xml";
        Assert.Equal("XSEC0002", Code(string.Format(call, uri), small));
    }

    [Theory]
    [InlineData("doc('a.xml')")]
    [InlineData("unparsed-text('t.txt')")]
    [InlineData("json-doc('j.json')")]
    public void FileAccessDeny_DeniesEvenTheBaseDirectory(string expr) => Assert.Equal("XSEC0001", Code(expr, NoFiles));

    [Fact]
    public void Permissive_ReadsAnyLocalFile()
    {
        Assert.Equal("secret", Eval($"string(doc('{OutsideUri("secret.xml")}')/r)", SecurityPolicy.Permissive));
        Assert.Equal("secret text", Eval($"unparsed-text('{OutsideUri("secret.txt")}')", SecurityPolicy.Permissive));
        Assert.Equal("2", Eval($"string(json-doc('{OutsideUri("secret.json")}')?k)", SecurityPolicy.Permissive));
    }

    [Fact]
    public void AllowedDirectory_ExtendsTheBase()
    {
        var policy = SecurityPolicy.Legacy with { Read = new UriPolicy { BaseDirectories = [_outside] } };
        Assert.Equal("secret", Eval($"string(doc('{OutsideUri("secret.xml")}')/r)", policy));
    }

    [Fact]
    public void TextAndJson_BelowTheBase_AreRead()
    {
        Assert.Equal("hello", Eval("unparsed-text('t.txt')", BaseRelative));
        Assert.Equal("1", Eval("string(json-doc('j.json')?k)", BaseRelative));
    }

    [Fact]
    public void MissingResource_KeepsItsErrorCodes()
    {
        Assert.Equal("FODC0002", Code("doc('missing.xml')", BaseRelative));
        Assert.Equal("false", Eval("string(doc-available('missing.xml'))", BaseRelative));
        Assert.Equal("FOUT1170", Code("unparsed-text('missing.txt')", BaseRelative));
        Assert.Equal("false", Eval("string(unparsed-text-available('missing.txt'))", BaseRelative));
        Assert.Equal("FOUT1170", Code("json-doc('missing.json')", BaseRelative));
    }

    [Fact]
    public void Denial_ReachesTheCopiesOfTheContext()
    {
        // for/let and function bodies run in copies of the context; the policy must hold there too.
        Assert.Equal("XSEC0001", Code($"let $u := '{OutsideUri("secret.xml")}' return for $i in 1 to 2 return doc($u)", BaseRelative));
        Assert.Equal("XSEC0001", Code($"(1, 2) ! doc('{OutsideUri("secret.xml")}')", BaseRelative));
        Assert.Equal("XSEC0001", Code($"let $f := function($u) {{ doc($u) }} return $f('{OutsideUri("secret.xml")}')", BaseRelative));
    }

    [Fact]
    public void DocumentResolver_IsTrusted_AndAskedFirst()
    {
        var ctx = Context(SecurityPolicy.Legacy);
        var node = XdmTreeBuilder.Load(new MemoryStream("<r>host</r>"u8.ToArray()), "urn:host").Root;
        ctx.DocumentResolver = uri => uri.StartsWith("urn:") ? node : null;
        Assert.Equal("host", Evaluation.X.Str(Run("string(doc('urn:x')/r)", ctx)));
    }

    [Fact]
    public void Cache_IsStablePerRun_AndDoesNotLeakAcrossRuns()
    {
        var file = Path.Combine(_inside, "c.xml");
        File.WriteAllText(file, "<r>one</r>");
        var run1 = Context(BaseRelative);
        Assert.Equal("true", Evaluation.X.Str(Run("string(doc('c.xml') is doc('c.xml'))", run1)));
        File.WriteAllText(file, "<r>two</r>");
        Assert.Equal("one", Evaluation.X.Str(Run("string(doc('c.xml')/r)", run1)));   // same run: the cached tree
        var run2 = Context(BaseRelative);
        Assert.Equal("two", Evaluation.X.Str(Run("string(doc('c.xml')/r)", run2)));   // another run (and tenant): fresh read
        run1.Security = BaseRelative;                                                  // assigning a policy again starts a new run
        Assert.Equal("two", Evaluation.X.Str(Run("string(doc('c.xml')/r)", run1)));
    }

    [Fact]
    public void Cache_IsSharedByCopiesOfOneRun()
    {
        var ctx = Context(BaseRelative);
        Assert.Equal("true", Evaluation.X.Str(Run("string(let $a := doc('a.xml') return (for $i in 1 return doc('a.xml')) is $a)", ctx)));
    }

    [Fact]
    public void Text_IsCachedPerRun()
    {
        var file = Path.Combine(_inside, "c.txt");
        File.WriteAllText(file, "x");
        var run1 = Context(BaseRelative);
        Assert.Equal("x", Evaluation.X.Str(Run("unparsed-text('c.txt')", run1)));
        File.WriteAllText(file, "y");
        Assert.Equal("x", Evaluation.X.Str(Run("unparsed-text('c.txt')", run1)));
        Assert.Equal("y", Evaluation.X.Str(Run("unparsed-text('c.txt')", Context(BaseRelative))));
    }

    [Fact]
    public void NoPolicyAndNoResolver_UsesTheDefaultAccessRules()
    {
        // A context without a policy reads below the directory of the static base URI only (the Legacy access rules), no unpoliced path.
        Assert.Equal("XSEC0001", Code($"doc('{OutsideUri("secret.xml")}')", null));
        Assert.Equal("XSEC0001", Code($"json-doc('{OutsideUri("secret.json")}')", null));
        Assert.Equal("XSEC0001", Code($"unparsed-text('{OutsideUri("secret.txt")}')", null));
        Assert.Equal("false", Eval($"string(doc-available('{OutsideUri("secret.xml")}'))", null));   // a refused access answers false
        Assert.Equal("in", Eval("string(doc('a.xml')/r)", null));
        Assert.Equal("1", Eval("string(json-doc('j.json')?k)", null));
        Assert.Equal("hello", Eval("unparsed-text('t.txt')", null));
    }

    [Fact]
    public void NoPolicy_DocumentIdentityHoldsAcrossCopies_AndTheContextIsNotChanged()
    {
        var ctx = Context(null);
        var r = Run("count(distinct-values((for $i in 1 to 3 return doc('a.xml')) ! generate-id(.)))", ctx);
        Assert.Equal("1", Evaluation.X.Str(r));
        Assert.Null(ctx.Security);
        Assert.Null(ctx.Host);   // the default state lives in the copy of the evaluation
    }

    [Fact]
    public void CancelledToken_StopsAnXPathEvaluation_Xsec0004()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var ctx = Context(null);
        var e = XPathExpression.Compile("sum(for $i in 1 to 100000 return $i)", ctx.Static);
        var ex = Assert.Throws<SecurityPolicyException>(() => e.Evaluate(ctx, cts.Token));
        Assert.Equal("XSEC0004", ex.ErrorCode);
    }

    [Fact]
    public void PolicyWithMaxSteps_BoundsAnXPathOnlyEvaluation_Xsec0003()
    {
        var ctx = Context(SecurityPolicy.Legacy with { Limits = new SecurityLimits { MaxSteps = 1000 } });
        var e = XPathExpression.Compile("sum(for $i in 1 to 100000 return $i * 2)", ctx.Static);
        var ex = Assert.Throws<SecurityPolicyException>(() => e.Evaluate(ctx));
        Assert.Equal("XSEC0003", ex.ErrorCode);
        // each evaluation has its own budget: a cheap one still succeeds afterwards
        Assert.Equal("3", Evaluation.X.Str(Run("1 + 2", ctx)));
    }

    [Fact]
    public void ClearingThePolicy_RestoresTheDefaultAccessRules()
    {
        var ctx = Context(SecurityPolicy.Permissive);
        ctx.Security = null;
        Assert.Null(ctx.Security);
        Assert.Equal("XSEC0001", Code($"doc('{OutsideUri("secret.xml")}')", null, ctx));
    }

    [Fact]
    public void Network_IsOffByDefault_Xsec0001() => Assert.Equal("XSEC0001", Code("doc('http://127.0.0.1:1/x.xml')", BaseRelative));
}
