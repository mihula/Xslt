using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Tests.Evaluation;

public class CollationTests
{
    private const string Ci = "http://www.w3.org/2005/xpath-functions/collation/html-ascii-case-insensitive";
    private const string Cp = "http://www.w3.org/2005/xpath-functions/collation/codepoint";

    private static StaticContext Static(string? defaultCollation = null, CollationRegistry? registry = null)
    {
        var b = StaticContext.CreateBuilder();
        if (registry != null) b.Collations(registry);
        if (defaultCollation != null) b.DefaultCollation(defaultCollation);
        return b.Build();
    }

    private static string Eval(string xpath, StaticContext sc) => X.Str(XPathExpression.Compile(xpath, sc).Evaluate(new DynamicContext()));

    private static string Code(string xpath, StaticContext sc)
    {
        try { Eval(xpath, sc); }
        catch (XPathDynamicException e) { return e.ErrorCode; }
        return "NO-ERROR";
    }

    // ---- static context / registry

    [Fact] public void DefaultStaticContext_IsCodepoint() => Assert.Equal(Cp, StaticContext.Default.DefaultCollation);
    [Fact] public void Builder_SetsDefaultCollation() => Assert.Equal(Ci, Static(Ci).DefaultCollation);
    [Fact] public void Builder_AcceptsList_FirstSupportedWins() => Assert.Equal(Ci, Static("urn:unknown " + Ci).DefaultCollation);
    [Fact] public void Builder_UnknownDefault_Throws() => Assert.Throws<InvalidOperationException>(() => Static("urn:unknown"));
    [Fact] public void WithDefaultCollation_ReturnsCopy()
    {
        var sc = StaticContext.Default.WithDefaultCollation(Ci);
        Assert.Equal(Ci, sc.DefaultCollation);
        Assert.Equal(Cp, StaticContext.Default.DefaultCollation);
    }
    [Fact] public void DefaultCollationFunction_ReturnsIt() => Assert.Equal(Ci, Eval("default-collation()", Static(Ci)));

    // ---- operators under the default collation

    [Theory]
    [InlineData("'a' = 'A'", "true")]
    [InlineData("'a' eq 'A'", "true")]
    [InlineData("'a' ne 'A'", "false")]
    [InlineData("'a' != 'A'", "false")]
    [InlineData("'a' < 'B'", "true")]
    [InlineData("'a' lt 'B'", "true")]
    [InlineData("'b' ge 'A'", "true")]
    [InlineData("'b' le 'A'", "false")]
    [InlineData("('x','a') = 'A'", "true")]
    public void Operators_HonourDefaultCollation(string xpath, string expected) => Assert.Equal(expected, Eval(xpath, Static(Ci)));

    [Theory]
    [InlineData("'a' = 'A'", "false")]
    [InlineData("'a' lt 'B'", "false")]
    [InlineData("'B' lt 'a'", "true")]
    public void Operators_Codepoint_Unchanged(string xpath, string expected) => Assert.Equal(expected, Eval(xpath, StaticContext.Default));

    [Fact] public void Operators_NumbersUnaffected() => Assert.Equal("true", Eval("1 lt 2 and 2 = 2.0", Static(Ci)));

    // ---- functions: default collation and explicit collation

    [Theory]
    [InlineData("compare('a', 'A')", "0")]
    [InlineData("contains('Hello', 'ELL')", "true")]
    [InlineData("starts-with('Hello', 'HE')", "true")]
    [InlineData("ends-with('Hello', 'LO')", "true")]
    [InlineData("substring-before('Hello', 'L')", "He")]
    [InlineData("substring-after('Hello', 'L')", "lo")]
    [InlineData("index-of(('a','B','c'), 'b')", "2")]
    [InlineData("count(distinct-values(('a','A','b')))", "2")]
    [InlineData("deep-equal(('a','b'), ('A','B'))", "true")]
    [InlineData("min(('b','A','c'))", "A")]
    [InlineData("max(('b','A','C'))", "C")]
    public void Functions_UseDefaultCollation(string xpath, string expected) => Assert.Equal(expected, Eval(xpath, Static(Ci)));

    [Theory]
    [InlineData("compare('a', 'A', '" + Ci + "')", "0")]
    [InlineData("contains('Hello', 'ELL', '" + Ci + "')", "true")]
    [InlineData("starts-with('Hello', 'HE', '" + Ci + "')", "true")]
    [InlineData("ends-with('Hello', 'LO', '" + Ci + "')", "true")]
    [InlineData("substring-before('Hello', 'L', '" + Ci + "')", "He")]
    [InlineData("substring-after('Hello', 'L', '" + Ci + "')", "lo")]
    [InlineData("index-of(('a','B','c'), 'b', '" + Ci + "')", "2")]
    [InlineData("count(distinct-values(('a','A','b'), '" + Ci + "'))", "2")]
    [InlineData("deep-equal(('a','b'), ('A','B'), '" + Ci + "')", "true")]
    [InlineData("min(('b','A','c'), '" + Ci + "')", "A")]
    [InlineData("max(('b','A','C'), '" + Ci + "')", "C")]
    public void Functions_ExplicitCollation_NoFoch0002(string xpath, string expected) => Assert.Equal(expected, Eval(xpath, StaticContext.Default));

    [Fact] public void ExplicitCodepoint_OverridesNonCodepointDefault() => Assert.Equal("-1", Eval("compare('A', 'a', '" + Cp + "')", Static(Ci)));
    [Fact] public void ExplicitCollation_OverridesDefault() => Assert.Equal("0", Eval("compare('a', 'A', '" + Ci + "')", StaticContext.Default));
    [Fact] public void UnknownCollation_IsFoch0002() => Assert.Equal("FOCH0002", Code("compare('a', 'b', 'urn:nope')", StaticContext.Default));
    [Fact] public void UnknownCollation_IsFoch0002_ForEveryFunction()
    {
        foreach (var f in new[] { "contains('a','b','urn:x')", "starts-with('a','b','urn:x')", "ends-with('a','b','urn:x')", "substring-before('a','b','urn:x')",
                     "substring-after('a','b','urn:x')", "index-of(('a'),'a','urn:x')", "distinct-values(('a'),'urn:x')", "deep-equal('a','a','urn:x')",
                     "min(('a'),'urn:x')", "max(('a'),'urn:x')" })
            Assert.Equal("FOCH0002", Code(f, StaticContext.Default));
    }
    [Fact] public void MinMax_OnNumbers_IgnoreCollation() => Assert.Equal("3", Eval("max((1, 3, 2))", Static(Ci)));

    // ---- UCA

    [Fact] public void UcaStrengthPrimary_IgnoresCaseAndAccents() =>
        Assert.Equal("0", Eval("compare('e', 'É', 'http://www.w3.org/2013/collation/UCA?strength=primary')", StaticContext.Default));

    // QT3 tests with the feature advanced-uca-fallback (the QT3 runner skips them). Implemented: numeric, alternate, caseLevel.
    // Not implemented (no .NET equivalent): backwards=yes (compare-039), alternate=shifted at quaternary strength.
    private const string Uca = "http://www.w3.org/2013/collation/UCA?lang=en;";

    [Theory]
    [InlineData("starts-with('Chapter-001', 'Chapter-1', 'numeric=yes')", "true")]
    [InlineData("starts-with('Chapter-100', 'Chapter-20', 'numeric=yes')", "false")]
    [InlineData("ends-with('Chapter-001', 'Chapter-1', 'numeric=yes')", "true")]
    [InlineData("ends-with('Chapter-001', 'Chapter-2', 'numeric=yes')", "false")]
    [InlineData("compare('Chap2', 'Chap10', 'numeric=yes')", "-1")]
    [InlineData("contains('Chapter-001', 'Chapter-1', 'numeric=yes')", "true")]
    [InlineData("compare('database', 'data base', 'alternate=blanked;strength=tertiary')", "0")]
    [InlineData("compare('database', 'data base', 'alternate=blanked;strength=quaternary')", "0")]
    [InlineData("compare('database', 'data base', 'alternate=shifted;strength=tertiary')", "0")]
    [InlineData("contains('abc-def', 'abcdef', 'alternate=blanked')", "true")]
    [InlineData("contains('abcdef', 'c-d', 'alternate=blanked')", "true")]
    [InlineData("contains('-', '----', 'alternate=blanked')", "true")]
    [InlineData("compare('DATABASE', 'DÃTAbase', 'strength=primary;caseLevel=yes;caseFirst=lower')", "1")]
    [InlineData("compare('DATABASE', 'DÃTABASE', 'strength=primary;caseLevel=yes')", "0")]
    [InlineData("compare('database', 'data base', 'strength=tertiary')", "1")]
    public void UcaParameters(string call, string expected)
    {
        // the collation string is the last argument of every call: turn 'params' into the full URI
        int q = call.LastIndexOf(", '", StringComparison.Ordinal);
        string expr = call[..(q + 3)] + Uca + call[(q + 3)..];
        Assert.Equal(expected, Eval(expr, StaticContext.Default));
    }

    // ---- injected registry

    private sealed class LengthCollation : XPathCollation
    {
        public override string Uri => "urn:test:length";
        public override int Compare(string a, string b) => a.Length.CompareTo(b.Length);
        public override string Key(string s) => s.Length.ToString();
    }

    [Fact]
    public void CustomRegisteredCollation_UsedAsExplicitArgument()
    {
        var reg = new CollationRegistry().Register(new LengthCollation());
        var sc = Static(registry: reg);
        Assert.Equal("0", Eval("compare('ab', 'cd', 'urn:test:length')", sc));
        Assert.Equal("FOCH0002", Code("compare('ab', 'cd', 'urn:test:length')", StaticContext.Default));
    }

    [Fact]
    public void CustomRegisteredCollation_UsedAsDefaultForOperators()
    {
        var reg = new CollationRegistry().Register(new LengthCollation());
        var sc = Static("urn:test:length", reg);
        Assert.Equal("true", Eval("'ab' eq 'cd'", sc));
        Assert.Equal("true", Eval("'a' lt 'bb'", sc));
        Assert.Equal("true", Eval("'ab' = 'cd'", sc));
    }

    [Fact]
    public void ResolverFunction_IsConsulted()
    {
        var reg = new CollationRegistry().Register(u => u == "urn:test:dyn" ? new LengthCollation() : null);
        Assert.Equal("0", Eval("compare('ab', 'cd', 'urn:test:dyn')", Static(registry: reg)));
    }

    [Fact]
    public void RelativeCollationUri_ResolvesAgainstBaseUri()
    {
        var sc = StaticContext.CreateBuilder().BaseUri("http://www.w3.org/2005/xpath-functions/collation/").Build();
        Assert.Equal("0", Eval("compare('a', 'A', 'html-ascii-case-insensitive')", sc));
    }
}
