using Xslt.XPath;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Security;
using Xslt.XPath.Xdm;

namespace Xslt.XQuery.Tests;

/// <summary>
/// The parser's operator-chain budget (SEC3) is per top-level expression, not per parse: a long prolog or a long flat sequence is not "deep". A genuinely chained
/// expression still fails with XSEC0002.
/// </summary>
public sealed class ChainBudgetTests
{
    public static IEnumerable<object?[]> Policies() { yield return [null]; yield return [SecurityPolicy.Restricted]; }

    private static string Run(string query, SecurityPolicy? policy) =>
        string.Join(" ", new XQueryCompiler { Security = policy }.Compile(query).Evaluate(new DynamicContext()).Select(i => i.StringValue));

    private static string Code(string query)
    {
        try { Run(query, null); }
        catch (XPathStaticException e) { return e.ErrorCode; }
        catch (XPathDynamicException e) { return e.ErrorCode; }
        return "NO-ERROR";
    }

    [Theory, MemberData(nameof(Policies))]
    public void ManyVariableDeclarations_Parse(SecurityPolicy? policy)
    {
        var q = string.Concat(Enumerable.Range(0, 5000).Select(i => $"declare variable $v{i} := {i};\n")) + "$v4999 + $v0";
        Assert.Equal("4999", Run(q, policy));
    }

    [Theory, MemberData(nameof(Policies))]
    public void ManyFunctions_Parse(SecurityPolicy? policy)
    {
        var q = string.Concat(Enumerable.Range(0, 3000).Select(i => $"declare function local:f{i}($x) {{ $x + {i} }};\n")) + "local:f2999(1)";
        Assert.Equal("3000", Run(q, policy));
    }

    [Theory, MemberData(nameof(Policies))]
    public void LongFlatSequence_Parses(SecurityPolicy? policy)
    {
        var q = "count((" + string.Join(",", Enumerable.Range(1, 10000)) + "))";
        Assert.Equal("10000", Run(q, policy));
    }

    [Fact]
    public void LongChain_StillFails() =>
        Assert.Equal("XSEC0002", Code(string.Join("+", Enumerable.Repeat("1", 4500))));

    [Fact]
    public void LongPostfixChain_StillFails() =>
        Assert.Equal("XSEC0002", Code("(1)" + string.Concat(Enumerable.Repeat("(1)", 4500))));

    [Fact]
    public void ChainsInManyDeclarations_AreIndependent()
    {
        var chain = string.Join("+", Enumerable.Repeat("1", 300));
        var q = string.Concat(Enumerable.Range(0, 20).Select(i => $"declare variable $v{i} := {chain};\n")) + "$v19";
        Assert.Equal("300", Run(q, null));
    }

    [Fact]
    public void NestingDepth_StillLimited() =>
        Assert.Equal("XSEC0002", Code(new string('(', 700) + "1" + new string(')', 700)));
}
