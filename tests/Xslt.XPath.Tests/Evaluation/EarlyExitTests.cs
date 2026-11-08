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

    public static TheoryData<string> PredicatedPaths() => new()
    {
        "//a[@id]", "//a[@id='3']", "//a[1]", "//a[2]", "//a[last()]", "//a[position() = 2]", "//*[1]", "//*[2]", "//c[1]", "//a[c]", "//a[not(c)]", "//a[.='z']",
        "//a[@id > 1 and @id < 3]", "//a[@id = 1 or @id = 3]", "//a[contains(., 'y')]", "//a[2][@id]", "//a[@id][1]", "//*[a][1]", "//b[a[@id='3']]", "/root/a[last()]",
        "/root/*[3]", "descendant::a[@id='9']", "//a[1]/@id", "//a[@id='1']/following-sibling::a", "//*[@id][@id='2']", "//a[true()]", "//a[false()]", "//text()[1]", "//*[a][2]",
        "//a[count(c)]", "//a[string(@id)]", "//a[@id + 0]", "//a[2 - 1]",
    };

    [Theory]
    [MemberData(nameof(PredicatedPaths))]
    public void PredicatedPaths_ExistsEmptyBooleanNotAndIf_AgreeWithTheGeneralForm(string path)
    {
        foreach (var ctx in new[] { "/", "/root", "/root/a[1]", "/root/b", "/root/b/a" })
        {
            string n = Run($"count({path})", ctx);
            bool any = n != "0";
            Assert.Equal(any.ToString().ToLowerInvariant(), Run($"exists({path})", ctx));
            Assert.Equal((!any).ToString().ToLowerInvariant(), Run($"empty({path})", ctx));
            Assert.Equal(any.ToString().ToLowerInvariant(), Run($"boolean({path})", ctx));
            Assert.Equal((!any).ToString().ToLowerInvariant(), Run($"not({path})", ctx));
            Assert.Equal(any ? "y" : "n", Run($"if ({path}) then 'y' else 'n'", ctx));
            Assert.Equal(any ? "true" : "false", Run($"string(({path}) and true())", ctx));
            Assert.Equal(any ? "true" : "false", Run($"string(false() or ({path}))", ctx));
        }
    }

    [Theory]
    [MemberData(nameof(PredicatedPaths))]
    public void FoldedAndPredicatedPaths_CountAndOrderAgree(string path)
    {
        // "//rest" against "/descendant-or-self::node()/(rest)": the parenthesised step is an expression step, evaluated once per node by the general evaluator
        if (!path.StartsWith("//", StringComparison.Ordinal)) return;
        string general = "/descendant-or-self::node()/(" + path[2..] + ")";
        Assert.Equal(Run($"string-join(for $n in {general} return concat(name($n), ':', ($n/@id, string($n))[1]), ',')", "/"),
                     Run($"string-join(for $n in {path} return concat(name($n), ':', ($n/@id, string($n))[1]), ',')", "/"));
    }

    [Theory]
    [InlineData("some $x in //a satisfies $x/@id = '3'")]
    [InlineData("some $x in //a satisfies $x/@id = '9'")]
    [InlineData("every $x in //a satisfies $x/@id")]
    [InlineData("every $x in //a satisfies $x/@id = '1'")]
    [InlineData("some $x in //a[@id > 1] satisfies $x/c")]
    [InlineData("some $x in //a[1], $y in //c satisfies $x << $y")]
    [InlineData("some $x in //a, $y in $x//c satisfies true()")]
    [InlineData("some $x in //nothing satisfies true()")]
    [InlineData("every $x in //nothing satisfies false()")]
    [InlineData("some $x in /root//a/@id satisfies $x = '2'")]
    [InlineData("some $x in descendant-or-self::node() satisfies $x/self::c")]
    public void SomeAndEvery_OverPaths_AgreeWithTheForLoopForm(string quantified)
    {
        foreach (var ctx in new[] { "/", "/root", "/root/b" })
        {
            string expected = quantified.StartsWith("some", StringComparison.Ordinal)
                ? "exists(" + ToFor(quantified, "some") + "[. = true()])"
                : "empty(" + ToFor(quantified, "every") + "[. = false()])";
            Assert.Equal(Run($"string({expected})", ctx), Run($"string({quantified})", ctx));
        }
    }

    // some $x in P1, $y in P2 satisfies S  ==>  (for $x in P1, $y in P2 return boolean(S))  (the For form uses the general path evaluator, not the early-exit one)
    private static string ToFor(string q, string kw)
    {
        int s = q.IndexOf(" satisfies ", StringComparison.Ordinal);
        return "(for " + q[(kw.Length + 1)..s] + " return boolean(" + q[(s + 11)..] + "))";
    }

    [Fact]
    public void QuantifiedBinding_PredicateSeesTheOuterVariableOfTheSameName()
    {
        // the path of the second binding runs while $x of the first binding is set to the current node: a predicate must not see a later binding of its own variable
        Assert.Equal("true", Run("string(let $x := 'z' return some $x in //a[. = $x] satisfies string($x) = 'z' or $x/@id = '3')", "/"));
        Assert.Equal("false", Run("string(let $x := 'q' return some $x in //a[. = $x] satisfies true())", "/"));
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
