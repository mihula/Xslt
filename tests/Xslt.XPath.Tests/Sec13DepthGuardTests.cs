using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Tests;

/// <summary>SEC13: the value and regex depth guards leave normal depths alone (the bombs themselves run in a child process, see NestingBombTests).</summary>
public sealed class Sec13DepthGuardTests
{
    private static string Eval(string xpath) => Xslt.XPath.Tests.Evaluation.X.Str(XPathExpression.Compile(xpath, Xslt.XPath.Tests.Functions31.F31.Sc(XPathLanguageVersion.XPath31)).Evaluate(new DynamicContext((IItem?)null)));

    [Fact]
    public void RegexGroups_UpToTheLimit_Work()
    {
        Assert.Equal("true", Eval("matches('a', '" + new string('(', 400) + "a" + new string(')', 400) + "')"));
    }

    [Fact]
    public void RegexGroups_BeyondTheLimit_AreXSEC0002()
    {
        var ex = Assert.Throws<XPathDynamicException>(() => Eval("matches('a', '" + new string('(', 600) + "a" + new string(')', 600) + "')"));
        Assert.Equal("XSEC0002", ex.ErrorCode);
    }

    [Fact]
    public void NestedArrays_AtModerateDepth_Work()
    {
        const string arr = "fold-left(1 to 500, [], function($a, $i) { [$a] })";
        Assert.Equal("true", Eval($"let $a := {arr} return deep-equal($a, $a)"));
        Assert.Equal("0", Eval($"count(array:flatten({arr}))"));
        Assert.Equal("0", Eval($"count(data({arr}))"));
    }
}
