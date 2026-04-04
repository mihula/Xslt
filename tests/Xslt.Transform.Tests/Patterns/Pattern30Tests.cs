namespace Xslt.Transform.Tests.Patterns;

/// <summary>Work package S2: the XSLT 3.0 pattern grammar (only in XSLT 3.0 mode; XSLT 2.0 mode keeps the 2.0 grammar, see <c>PatternTests</c>).</summary>
public class Pattern30Tests
{
    private static readonly XsltCompilerOptions V20 = new() { ProcessorVersion = XsltProcessorVersion.Xslt20 };
    private static readonly XsltCompilerOptions V30 = new() { ProcessorVersion = XsltProcessorVersion.Xslt30 };

    private const string Doc = "<r><a id='1'/><b/><a id='2'><c/></a></r>";

    private static string Apply(string templates, string select = "/r/node()", string xml = Doc, string decls = "") =>
        T.Out(T.Sheet(decls + "<xsl:template match='/'><xsl:apply-templates select=\"" + select + "\"/></xsl:template>" + templates), xml, options: V30);

    private static string? Code(string match, string decls = "") =>
        T.Code(T.Sheet(decls + "<xsl:template match=\"" + match + "\">x</xsl:template>"), options: V30);

    // ---------------------------------------------------------------- predicate patterns, variables, functions

    [Fact]
    public void PredicatePattern_MatchesNodes() =>
        Assert.Equal("1:2:", Apply("<xsl:template match='.[@id]'><xsl:value-of select='@id'/>:</xsl:template><xsl:template match='b'/>"));

    [Fact]
    public void PredicatePattern_MatchesAtomicValues() =>
        Assert.Equal("[1]2[3]4", Apply("<xsl:template match='.[. instance of xs:integer][. mod 2 = 1]' xmlns:xs='http://www.w3.org/2001/XMLSchema'>[<xsl:value-of select='.'/>]</xsl:template>", "1 to 4"));

    [Fact]
    public void AtomicValueWithoutRule_BuiltInTextOnlyCopyIsTheValue() =>
        Assert.Equal("12", Apply("", "1, 2"));

    [Fact]
    public void PredicatePattern_PriorityIsOne() =>
        Assert.Equal("pred", Apply("<xsl:template match='a'>name</xsl:template><xsl:template match='.[@id]'>pred</xsl:template>", "/r/a[1]"));

    [Fact]
    public void VariableReference_MatchesTheNodesOfTheVariable() =>
        Assert.Equal("v-", Apply("<xsl:template match='$v'>v</xsl:template><xsl:template match='a|b'>-</xsl:template>", "/r/a",
            decls: "<xsl:variable name='v' select='/r/a[@id=\"1\"]'/>"));

    [Fact]
    public void VariableReference_AtomicValueNeverMatches() =>
        Assert.Equal("ok", Apply("<xsl:template match='$v'>wrong</xsl:template><xsl:template match='.[. instance of xs:integer]' xmlns:xs='http://www.w3.org/2001/XMLSchema'>ok</xsl:template>", "93",
            decls: "<xsl:variable name='v' select='93'/>"));

    [Fact]
    public void VariableAsRootOfAPath() =>
        Assert.Equal("c", Apply("<xsl:template match='$v/c'>c</xsl:template>", "//c", decls: "<xsl:variable name='v' select='/r/a[2]'/>"));

    [Fact]
    public void DocFunctionPattern_IsAccepted() =>
        Assert.Null(Code("doc('x.xml')//a"));

    [Fact]
    public void RootFunction_Pattern() =>
        Assert.Equal("doc", Apply("<xsl:template match='root()[self::document-node()]'>doc</xsl:template>", "/"));

    // ---------------------------------------------------------------- set operators and parentheses

    [Fact]
    public void ExceptPattern() =>
        Assert.Equal("xBx", Apply("<xsl:template match='* except b'>x</xsl:template><xsl:template match='b'>B</xsl:template>"));

    [Fact]
    public void IntersectPattern() =>
        Assert.Equal("1", Apply("<xsl:template match='a intersect *[@id=1]'>1</xsl:template><xsl:template match='*'/>"));

    [Fact]
    public void UnionKeyword_IsAUnionPattern() =>
        Assert.Equal("xxx", Apply("<xsl:template match='a union b'>x</xsl:template>"));

    [Fact]
    public void ParenthesizedUnion_AlternativesKeepTheirOwnPriority() =>
        Assert.Equal("ok", Apply("<xsl:template match='(a|zz)'>wrong</xsl:template><xsl:template match='a'>ok</xsl:template>", "/r/a[1]"));

    [Fact]
    public void ParenthesizedPatternWithPredicate() =>
        Assert.Equal("2", Apply("<xsl:template match='(a|b)[2]'>2</xsl:template><xsl:template match='*'/>"));

    [Fact]
    public void SelfAndDescendantAxes() =>
        Assert.Equal("cc", Apply("<xsl:template match='self::c'>c</xsl:template><xsl:template match='r/descendant::c'>c</xsl:template>", "//c, //a/c"));

    [Fact]
    public void UnionOnTheRightOfASlash_MatchesRootOfNonDocumentTree()
    {
        // The tree root is an element without parent: x/(a|b) still matches a and b below it ("child-or-top").
        string xsl = T.Sheet("<xsl:variable name='n'><x><a>1</a><b>2</b></x></xsl:variable>" +
            "<xsl:template match='x/(a|b)'>[<xsl:value-of select='.'/>]</xsl:template>" +
            "<xsl:template match='/'><xsl:apply-templates select='$n/x/node()'/></xsl:template>");
        Assert.Equal("[1][2]", T.Out(xsl, Doc, options: V30));
    }

    [Fact]
    public void UnionAlternatives_UnionWithPredicatePattern_IsXTSE0340() =>
        Assert.Equal("XTSE0340", Code("a | .[@id]"));

    [Fact]
    public void ParenthesizedPredicatePattern_IsXTSE0340() =>
        Assert.Equal("XTSE0340", Code("(.[@id])"));

    [Theory]
    [InlineData("a/..")]
    [InlineData("a/parent::b")]
    [InlineData("2+2")]
    [InlineData("a//")]
    [InlineData("count(a)")]
    [InlineData("/key('k', 42)//a")]
    [InlineData("key('k', 40+2)//a")]
    public void InvalidPattern_IsXTSE0340(string match) =>
        Assert.Equal("XTSE0340", Code(match, "<xsl:key name='k' match='*' use='42'/>"));

    // ---------------------------------------------------------------- XSLT 2.0 mode keeps the 2.0 grammar

    [Theory]
    [InlineData(".[@id]")]
    [InlineData("$v")]
    [InlineData("a except b")]
    [InlineData("a intersect b")]
    [InlineData("(a|b)")]
    [InlineData("self::a")]
    [InlineData("a/descendant::b")]
    [InlineData("doc('x.xml')")]
    public void Xslt20_RejectsThreeOnlyPatterns(string match) =>
        Assert.Equal("XTSE0340", T.Code(T.Sheet("<xsl:variable name='v' select='/'/><xsl:template match=\"" + match + "\">x</xsl:template>"), options: V20));

    [Fact]
    public void ConflictCode_IsXTDE0540InXslt30AndXTRE0540InXslt20()
    {
        string xsl = T.Sheet("<xsl:template match='/'><xsl:apply-templates select='/r'/></xsl:template><xsl:template match='r'>1</xsl:template><xsl:template match='r'>2</xsl:template>");
        var fail = new XsltCompilerOptions { ProcessorVersion = XsltProcessorVersion.Xslt30, OnMultipleMatch = MultipleMatchPolicy.Fail };
        Assert.Equal("XTDE0540", T.Code(xsl, "<r/>", options: fail));
        fail.ProcessorVersion = XsltProcessorVersion.Xslt20;
        Assert.Equal("XTRE0540", T.Code(xsl, "<r/>", options: fail));
    }
}
