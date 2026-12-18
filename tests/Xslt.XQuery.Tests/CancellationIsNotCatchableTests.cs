using Xslt.XPath;

namespace Xslt.XQuery.Tests;

/// <summary>A cancelled parse or regex match is an XSEC error that <c>try/catch *</c> cannot catch (as for the XSLT <c>xsl:try</c>), and an XQuery run honours the token in a regex slice.</summary>
[Collection("Timing")]
public sealed class CancellationIsNotCatchableTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "xq-rt05-" + Guid.NewGuid().ToString("N"));

    public CancellationIsNotCatchableTests() => Directory.CreateDirectory(_root);

    public void Dispose() { try { Directory.Delete(_root, true); } catch (IOException) { } }

    [Fact]
    public void ACancelledDocParse_InsideTryCatch_IsNotCatchable()
    {
        string path = Path.Combine(_root, "big.xml");
        File.WriteAllText(path, "<r>" + string.Concat(Enumerable.Repeat("<a/>", 6_000_000)) + "</r>");
        var query = new XQueryCompiler { Security = SecurityPolicyBuilder.Permissive.Build() }.Compile($"try {{ count(doc('{new Uri(path).AbsoluteUri}')//a) }} catch * {{ 'caught' }}");
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
        var e = Assert.Throws<SecurityPolicyException>(() => query.Evaluate(null, SecurityPolicy.Permissive, cts.Token));
        Assert.Equal("XSEC0004", e.ErrorCode);
    }

    [Fact]
    public void ACancelledRegexMatch_InsideTryCatch_IsNotCatchable()
    {
        var query = new XQueryCompiler { Security = SecurityPolicyBuilder.Permissive.Build() }.Compile("try { matches('aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaab', '^(a+)+$') } catch * { 'caught' }");
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
        var e = Assert.Throws<SecurityPolicyException>(() => query.Evaluate(null, SecurityPolicy.Permissive, cts.Token));
        Assert.Equal("XSEC0004", e.ErrorCode);
    }

    [Fact]
    public void AnExpandingRegex_InsideTryCatch_IsNotCatchable()
    {
        var query = new XQueryCompiler().Compile("try { matches('x', string-join(for $i in 1 to 5000 return '\\P{L}', '')) } catch * { 'caught' }");
        var e = Assert.Throws<XPathDynamicException>(() => query.Evaluate((Xslt.Xdm.IItem?)null));
        Assert.Equal("XSEC0002", e.ErrorCode);
    }
}
