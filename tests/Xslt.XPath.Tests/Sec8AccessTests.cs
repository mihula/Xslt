using Xslt.Transform;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Security;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.XPath.Tests;

/// <summary>SEC8: fn:doc, doc-available, unparsed-text, json-doc in XPath-only use go through the policy of the context; per-run cache; no policy keeps the old behaviour.</summary>
public sealed class Sec8AccessTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "sec8-" + Guid.NewGuid().ToString("N"));
    private readonly string _inside, _outside;

    public Sec8AccessTests()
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
        catch (XPathException e) { return e.ErrorCode; }
        return "NO-ERROR";
    }

    [Fact]
    public void Doc_BelowTheBaseDirectory_IsAllowed() => Assert.Equal("in", Eval("string(doc('a.xml')/r)", BaseRelative));

    [Theory]
    [InlineData("doc")]
    [InlineData("doc-available")]
    [InlineData("unparsed-text")]
    [InlineData("unparsed-text-available")]
    [InlineData("json-doc")]
    public void OutsideTheBaseDirectory_IsDenied_Xsec0001(string fn)
    {
        string file = fn.StartsWith("unparsed") ? "secret.txt" : fn == "json-doc" ? "secret.json" : "secret.xml";
        Assert.Equal("XSEC0001", Code($"{fn}('{OutsideUri(file)}')", BaseRelative));
        Assert.Equal("XSEC0001", Code($"{fn}('../outside/{file}')", BaseRelative));   // relative traversal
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
    public void NoPolicyAndNoResolver_KeepsTodaysBehaviour()
    {
        // Defaults are flipped only by SEC10 (PolicyAccess.PolicyRequiredWithoutHost).
        Assert.False(PolicyAccess.PolicyRequiredWithoutHost);
        Assert.Equal("secret", Eval($"string(doc('{OutsideUri("secret.xml")}')/r)", null));
        Assert.Equal("2", Eval($"string(json-doc('{OutsideUri("secret.json")}')?k)", null));
        Assert.Equal("FOUT1170", Code($"unparsed-text('{OutsideUri("secret.txt")}')", null));   // no text resolver: as before
    }

    [Fact]
    public void ClearingThePolicy_RestoresTheLegacyBehaviour()
    {
        var ctx = Context(BaseRelative);
        ctx.Security = null;
        Assert.Null(ctx.Security);
        Assert.Equal("secret", Evaluation.X.Str(Run($"string(doc('{OutsideUri("secret.xml")}')/r)", ctx)));
    }

    [Fact]
    public void Network_IsOffByDefault_Xsec0001() => Assert.Equal("XSEC0001", Code("doc('http://127.0.0.1:1/x.xml')", BaseRelative));
}
