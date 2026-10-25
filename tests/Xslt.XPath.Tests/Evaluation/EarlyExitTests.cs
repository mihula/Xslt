using Xslt.XPath.Evaluation;
using Xslt.XPath.Parsing;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Tests.Evaluation;

/// <summary>Performance track item 3: exists, empty, head and (P)[1] of a path stop at the first node. Differential: the early-exit form and the general form agree.</summary>
public class EarlyExitTests
{
    private const string Doc = "<root><a id='1'>x</a><a id='2'>y<c/></a><b><a id='3'>z</a><c/></b>tail<!--k--></root>";

    public static TheoryData<string> Paths() => new()
    {
        "//a", "//a/@id", "/root/b/a", "//nothing", "//b/c", "//a/following-sibling::a", "/root/a/following-sibling::*", "//a//c", "//text()", "//@id",
        "//a[@id='3']", ".//a", "descendant::a", "descendant-or-self::*", "child::*", "a", "b/a", "@id", "ancestor::*", "parent::node()", "following::*",
        "preceding::*", "self::a", "//comment()", "/root/*", "//a/text()", "//b/a/@id", "//element(c)", "/root/b/c/@x", "//c/..", "//a/ancestor::root",
    };

    private static readonly StaticContext Sc31 = StaticContext.CreateBuilder().LanguageVersion(XPathLanguageVersion.XPath31).Build();

    private static string Eval31(string xpath, INode context) => X.Str(XPathExpression.Compile(xpath, Sc31).Evaluate(context));

    private static string Run(string xpath, string contextPath)
    {
        var doc = X.Parse(Doc);
        var ctx = (INode)XPathEvaluator.Evaluate(contextPath, doc)[0];
        return Eval31(xpath, ctx);
    }

    [Theory]
    [MemberData(nameof(Paths))]
    public void ExistsAndEmpty_AgreeWithTheGeneralForm(string path)
    {
        foreach (var ctx in new[] { "/", "/root", "/root/a[1]", "/root/b", "/root/b/a" })
        {
            Assert.Equal(Run($"count({path}) > 0", ctx), Run($"exists({path})", ctx));
            Assert.Equal(Run($"count({path}) = 0", ctx), Run($"empty({path})", ctx));
        }
    }

    [Theory]
    [MemberData(nameof(Paths))]
    public void HeadAndFirstFilter_AgreeWithTheGeneralForm(string path)
    {
        foreach (var ctx in new[] { "/", "/root", "/root/a[1]", "/root/b", "/root/b/a" })
        {
            string expected = Run($"string-join(for $n in ({path})[position() = 1] return string(($n/@id, $n)[1]), '')", ctx);
            Assert.Equal(expected, Run($"string-join(for $n in head({path}) return string(($n/@id, $n)[1]), '')", ctx));
            Assert.Equal(expected, Run($"string-join(for $n in ({path})[1] return string(($n/@id, $n)[1]), '')", ctx));
        }
    }

    [Fact]
    public void FirstInDocumentOrder_NotInAxisOrder()
    {
        // Reverse axes are left to the general evaluator, which orders the result.
        Assert.Equal("root", Eval31("name(head(/root/b/a/ancestor::*))", X.Parse(Doc)));
        Assert.Equal("root", Eval31("name((/root/b/a/ancestor::*)[1])", X.Parse(Doc)));
        Assert.Equal("1", Eval31("string(head(//a)/@id)", X.Parse(Doc)));
        Assert.Equal("1", X.S("string((//a)[1]/@id)", Doc));
        Assert.Equal("2", X.S("string(//a[2]/@id)", Doc));   // a predicate on the step is a different question and is untouched
    }

    [Fact]
    public void ErrorCases_StillRaiseTheirCodes()
    {
        var atomic = new DynamicContext(XsInteger.Of(1));
        Assert.Equal("XPTY0020", Assert.Throws<XPathDynamicException>(() => XPathEvaluator.Evaluate(XPathParser.Parse("exists(a)"), atomic)).ErrorCode);
        Assert.Equal("XPTY0020", Assert.Throws<XPathDynamicException>(() => XPathEvaluator.Evaluate(XPathParser.Parse("exists(/a)"), atomic)).ErrorCode);
        Assert.Equal("XPDY0002", X.Code("exists(a)"));
        Assert.Equal("XPDY0002", X.Code("empty(//a)"));
        Assert.Equal("XPDY0002", Assert.Throws<XPathDynamicException>(() => XPathExpression.Compile("head(a)", Sc31).Evaluate((INode?)null)).ErrorCode);
    }

    [Fact]
    public void EmptyAndExistsOverNodesBuiltInMemory_Large()
    {
        var sb = new System.Text.StringBuilder("<r>");
        for (int i = 0; i < 20000; i++) sb.Append("<i n='").Append(i).Append("'/>");
        sb.Append("</r>");
        var doc = X.Parse(sb.ToString());
        Assert.Equal("true", Eval31("string(exists(//i))", doc));
        Assert.Equal("false", Eval31("string(empty(//i))", doc));
        Assert.Equal("false", Eval31("string(exists(//j))", doc));
        Assert.Equal("0", Eval31("string(head(//i)/@n)", doc));
    }
}
