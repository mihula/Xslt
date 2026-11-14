using Xslt.XPath;

namespace Xslt.Transform.Tests.Security.Hostile;

/// <summary>
/// SECTEST1 edge-case catalogue: pathological regexes, huge <c>xsl:number</c> values, deep and wide include/import chains, very large sorts. Every case states its limit and the
/// error code; the table is in docs/security.md ("Edge-case catalogue"). Unbounded behaviour is kept as a skipped test tagged <c>FINDING</c> with a minimal repro.
/// All cases run under the <c>Restricted</c> preset (the default) unless the test says otherwise.
/// </summary>
public sealed class EdgeCaseCatalogueTests
{
    private static readonly TimeSpan Fast = TimeSpan.FromSeconds(30);

    private static string Value(string xpath, SecurityPolicy? policy = null) =>
        H.TimeBoxed(Fast, () => H.Out(H.Sheet($"<xsl:value-of select=\"{xpath}\"/>"), policy ?? SecurityPolicy.Restricted), xpath);

    private static string CodeOf(string xpath, SecurityPolicy? policy = null) =>
        H.TimeBoxed(Fast, () => H.Code(H.Sheet($"<xsl:value-of select=\"{xpath}\"/>"), policy ?? SecurityPolicy.Restricted), xpath);

    // ---------------------------------------------------------------- pathological regular expressions

    [Theory]
    [InlineData("^(a+)+$")]
    [InlineData("^(a|aa)+$")]
    [InlineData("(a*)*b?c")]
    [InlineData("^(([a-z])+.)+[A-Z]([a-z])+$")]
    public void Regex_CatastrophicBacktracking_IsXSEC0006(string pattern)
    {
        var policy = H.Limited(l => l with { RegexMatchTimeout = TimeSpan.FromMilliseconds(300) });
        Assert.Equal("XSEC0006", CodeOf($"matches(string-join((1 to 40) ! 'a') || 'b', '{pattern}')", policy));
    }

    [Fact]
    public void Regex_InvalidQuantifier_IsFORX0002() =>
        Assert.Equal("FORX0002", CodeOf("matches('a', 'a{99999999999}')"));

    [Fact]
    public void Regex_BigButValidQuantifier_IsAccepted() =>
        Assert.Equal("true", Value("matches('a', 'a{1,99999999}')"));

    [Fact]
    public void Regex_PatternNestedTooDeeply_IsXSEC0002_NotAStackOverflow() =>
        Assert.Equal("XSEC0002", CodeOf("matches('a', string-join((1 to 200000) ! '(') || 'a' || string-join((1 to 200000) ! ')'))"));

    [Fact]
    public void Regex_RunawayInXslAnalyzeString_IsXSEC0006()
    {
        var policy = H.Limited(l => l with { RegexMatchTimeout = TimeSpan.FromMilliseconds(300) });
        string xsl = H.Sheet("<xsl:analyze-string select=\"string-join((1 to 40) ! 'a') || 'b'\" regex=\"^(a|aa)+$\"><xsl:matching-substring>m</xsl:matching-substring></xsl:analyze-string>");
        Assert.Equal("XSEC0006", H.TimeBoxed(Fast, () => H.Code(xsl, policy), "analyze-string"));
    }

    // ---------------------------------------------------------------- huge numbers in xsl:number / format-integer

    [Fact]
    public void Number_RomanBeyondTheTable_FallsBackToDecimal_NoHugeString() =>
        Assert.Equal("1000000000000", Value("format-integer(1000000000000, 'I')"));   // no 10^9 'M' characters

    [Fact]
    public void Number_ValueFarBeyondLong_IsFormatted()
    {
        string r = H.TimeBoxed(Fast, () => H.Out(H.Sheet("<xsl:number value=\"1e300\" format=\"I\"/>"), SecurityPolicy.Restricted), "xsl:number 1e300");
        Assert.Equal(301, r.Length);
    }

    [Fact]
    public void Number_HundredsOfDigitInteger_InAlphabeticAndWordsFormats_IsBounded()
    {
        Assert.Equal("401", Value("string-length(format-integer(xs:integer('1' || string-join((1 to 400) ! '0')), 'a'))"));
        Assert.Equal("401", Value("string-length(format-integer(xs:integer('1' || string-join((1 to 400) ! '0')), 'w'))"));
    }

    [Fact]
    public void Number_LevelAny_WithoutCount_OnFourThousandSiblings_IsFast()
    {
        // FINDING SECTEST1-F2 (fixed): the walk to the previous node rescanned the siblings, so this took 204 s (cubic) before the fix, 2 s after.
        string xml = "<d>" + H.Rep("<e/>", 4000) + "</d>";
        string r = H.TimeBoxed(TimeSpan.FromSeconds(30), () => H.Out(H.Sheet("<xsl:for-each select=\"//e\"><xsl:number level=\"any\"/>,</xsl:for-each>"), SecurityPolicy.Restricted, xml), "level=any");
        Assert.StartsWith("1,2,3,", r);
        Assert.EndsWith("3999,4000,", r);
    }

    [Fact]
    public void Number_LevelAny_DefaultCountWalk_AgreesWithTheCachedStructuralPath()
    {
        // F2 changed the walk used when the count pattern is not structural (here `[true()]`); it must give what the running-count path (plain patterns) gives, over nesting, text, comments, attributes and from
        string xml = "<d><e><e/><x/>text<!--c--><e a=\"1\"><e/></e></e><y><e/>t2<e b=\"2\"/></y><e/>tail</d>";
        string Numbers(string select, string attrs) => H.Out(H.Sheet($"<xsl:for-each select=\"{select}\"><xsl:number level=\"any\" {attrs}/>,</xsl:for-each>"), SecurityPolicy.Restricted, xml);
        foreach (var (plain, wrapped) in new[] { ("e", "e[true()]"), ("*", "*[true()]"), ("text()", "text()[true()]"), ("e|text()", "e[true()]|text()[true()]"), ("node()", "node()[true()]") })
            foreach (var select in new[] { "//node()", "//@*", "//e/@*|//e" })
            {
                string cached = Numbers(select, $"count=\"{plain}\"");
                Assert.Equal(cached, Numbers(select, $"count=\"{wrapped}\""));
                Assert.Equal(Numbers(select, $"count=\"{plain}\" from=\"y\""), Numbers(select, $"count=\"{wrapped}\" from=\"y[true()]\""));
            }
        // the default count (no attribute) numbers nodes of the same name: compare with the explicit equivalent
        Assert.Equal(Numbers("//e", "count=\"e\""), Numbers("//e", ""));
        Assert.Equal(Numbers("//e", "count=\"e\""), Numbers("//e", "count=\"e[true()]\""));
    }

    [Fact]
    public void Number_LevelAny_ManyNodes_StaysUnderTheWallClock()
    {
        // quadratic by nature without a count pattern (each call walks back to the start); the wall clock of the policy (here 5 s) ends it with XSEC0003 at worst
        string xml = "<d>" + H.Rep("<e/>", 20000) + "</d>";
        var policy = H.Limited(l => l with { WallClockTimeout = TimeSpan.FromSeconds(5) });
        string code = H.TimeBoxed(TimeSpan.FromSeconds(40), () => H.Code(H.Sheet("<xsl:for-each select=\"//e\"><xsl:number level=\"any\"/></xsl:for-each>"), policy, xml), "level=any 20000");
        Assert.Contains(code, new[] { "ok", "XSEC0003" });
    }

    // ---------------------------------------------------------------- include / import chains

    private static string Module(string inner) => $"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{H.Xsl}\">{inner}</xsl:stylesheet>";

    private static string RunChain(string kind, int depth, int? stackKb = null, Func<int, string>? links = null)
    {
        using var tree = new H.TempTree();
        for (int i = 1; i <= depth; i++)
            tree.File($"m{i}.xsl", Module(links != null ? links(i) : (i < depth ? $"<xsl:{kind} href=\"m{i + 1}.xsl\"/>" : "") + $"<xsl:variable name=\"v{i}\" select=\"{i}\"/>"));
        string main = Module($"<xsl:{kind} href=\"m1.xsl\"/><xsl:template match=\"/\">ok</xsl:template>");
        string baseUri = H.TempTree.Uri(Path.Combine(tree.Root, "main.xsl"));
        string result = "?";
        void Go() { result = H.Code(main, SecurityPolicy.Restricted, baseUri: baseUri); }
        if (stackKb is null) Go();
        else { var t = new Thread(Go, stackKb.Value * 1024); t.Start(); t.Join(); }
        return result;
    }

    [Theory]
    [InlineData("include")]
    [InlineData("import")]
    public void Chain_OfOneHundredModules_Works(string kind) => Assert.Equal("ok", RunChain(kind, 100));

    [Theory]
    [InlineData("include")]
    [InlineData("import")]
    public void Chain_TooDeepForTheStack_IsXSEC0002_NotAStackOverflow(string kind)
    {
        // FINDING SECTEST1-F3 (fixed): the process died with a stack overflow at a few thousand levels (about 1500 on a 1.5 MB stack). A small stack makes the guard fire at a few hundred.
        Assert.Equal("XSEC0002", RunChain(kind, 1500, stackKb: 256));
    }

    [Theory]
    [InlineData("include", "XTSE0180")]
    [InlineData("import", "XTSE0210")]
    public void Chain_Circular_IsAStaticError(string kind, string code)
    {
        using var tree = new H.TempTree();
        tree.File("a.xsl", Module($"<xsl:{kind} href=\"b.xsl\"/>"));
        tree.File("b.xsl", Module($"<xsl:{kind} href=\"a.xsl\"/>"));
        string main = Module($"<xsl:{kind} href=\"a.xsl\"/>");
        Assert.Equal(code, H.TimeBoxed(Fast, () => H.Code(main, SecurityPolicy.Restricted, baseUri: H.TempTree.Uri(Path.Combine(tree.Root, "main.xsl"))), "circular " + kind));
    }

    [Fact]
    public void Chain_ModuleOutsideTheRoot_IsXSEC0001()
    {
        using var tree = new H.TempTree();
        tree.File("out/secret.xsl", Module(""));
        string main = Module("<xsl:include href=\"../out/secret.xsl\"/>");
        Assert.Equal("XSEC0001", H.Code(main, SecurityPolicy.Restricted, baseUri: H.TempTree.Uri(Path.Combine(tree.Dir("site"), "main.xsl"))));
    }

    [Fact]
    public void Chain_Diamond_IsBounded() =>
        Assert.StartsWith("XSEC", RunChain("include", 20, links: i => i < 20 ? $"<xsl:include href=\"m{i + 1}.xsl\"/><xsl:include href=\"m{i + 1}.xsl\"/>" : ""));

    private static string Diamond(int depth, SecurityPolicy policy, string kind = "include")
    {
        using var tree = new H.TempTree();
        for (int i = 1; i <= depth; i++)
            tree.File($"m{i}.xsl", Module(i < depth ? $"<xsl:{kind} href=\"m{i + 1}.xsl\"/><xsl:{kind} href=\"m{i + 1}.xsl\"/>" : ""));
        string main = Module($"<xsl:{kind} href=\"m1.xsl\"/><xsl:template match=\"/\">ok</xsl:template>");
        return H.Code(main, policy, baseUri: H.TempTree.Uri(Path.Combine(tree.Root, "main.xsl")));
    }

    [Theory]
    [InlineData("include")]
    [InlineData("import")]
    public void Chain_Diamond_ModuleCountLimit_IsXSEC0002_AndTheLimitIsTheOnlyBound(string kind)
    {
        // depth 7 loads 2^7 - 1 modules below the principal one: 128 module occurrences in all
        Assert.Equal("XSEC0002", Diamond(7, H.Limited(l => l with { MaxModuleCount = 100 }), kind));
        Assert.Equal("ok", Diamond(7, H.Limited(l => l with { MaxModuleCount = 200 }), kind));
        Assert.Equal("ok", Diamond(7, H.Limited(l => l with { MaxModuleCount = null }), kind));
    }

    [Fact]
    public void Chain_Diamond_PresetValues_AndLegacyIsNotBounded()
    {
        Assert.Equal("ok", Diamond(9, SecurityPolicy.Legacy));   // 1023 occurrences, above the Restricted limit
        Assert.Equal("XSEC0002", Diamond(10, SecurityPolicy.Restricted));
        Assert.Null(SecurityPolicy.Legacy.Limits.MaxModuleCount);
        Assert.Null(SecurityPolicy.Permissive.Limits.MaxModuleCount);
        Assert.Equal(1000, SecurityPolicy.Restricted.Limits.MaxModuleCount);
    }

    [Fact]
    public void ModuleCountLimit_NarrowingTakesTheSmaller()
    {
        var a = SecurityPolicy.Legacy with { Limits = new SecurityLimits { MaxModuleCount = 50 } };
        Assert.Equal(50, a.NarrowedBy(SecurityPolicy.Permissive).Limits.MaxModuleCount);
        Assert.Equal(50, SecurityPolicy.Restricted.NarrowedBy(a).Limits.MaxModuleCount);
        Assert.Equal(1000, SecurityPolicy.Restricted.NarrowedBy(SecurityPolicy.Legacy).Limits.MaxModuleCount);
    }

    [Fact]
    public void Chain_SmallDiamond_Works() =>
        Assert.Equal("ok", RunChain("include", 6, links: i => i < 6 ? $"<xsl:include href=\"m{i + 1}.xsl\"/><xsl:include href=\"m{i + 1}.xsl\"/>" : ""));

    // ---------------------------------------------------------------- very large sorts

    [Fact]
    public void Sort_OneMillionIntegers_Completes() =>
        Assert.Equal("1000000", Value("count(sort((1 to 1000000) ! (. mod 1000)))"));

    [Fact]
    public void Sort_OneMillionStrings_Completes() =>
        Assert.Equal("1000000", Value("count(sort((1 to 1000000) ! string(. mod 777)))"));

    [Fact]
    public void Sort_BeyondMaxSequenceLength_IsXSEC0002() =>
        Assert.Equal("XSEC0002", CodeOf("count(sort(1 to 2000000))", H.Limited(l => l with { MaxSequenceLength = 1_000_000 })));

    [Fact]
    public void Sort_WithExpensiveKey_HitsTheStepBudget() =>
        Assert.Equal("XSEC0003", CodeOf("count(sort(1 to 1000000, (), function($x) { -$x }))", H.Limited(l => l with { MaxSteps = 100_000 })));

    [Fact]
    public void Sort_WithExpensiveKey_HitsTheWallClock() =>
        Assert.Equal("XSEC0003", CodeOf("count(sort(1 to 3000000, (), function($x) { -$x }))", H.Limited(l => l with { WallClockTimeout = TimeSpan.FromMilliseconds(500) })));

    [Fact]
    public void XslSort_TwoHundredThousandNodes_Completes()
    {
        string xml = "<d>" + string.Concat(Enumerable.Range(0, 200_000).Select(i => $"<e k=\"{i * 7919 % 10007}\"/>")) + "</d>";
        string r = H.TimeBoxed(Fast, () => H.Out(H.Sheet("<xsl:for-each select=\"//e\"><xsl:sort select=\"@k\" data-type=\"number\"/><xsl:if test=\"position() = 1 or position() = last()\">[<xsl:value-of select=\"@k\"/>]</xsl:if></xsl:for-each>"), SecurityPolicy.Restricted, xml), "xsl:sort");
        Assert.Equal("[0][10006]", r);
    }
}
