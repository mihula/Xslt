namespace Xslt.Transform.Tests.Patterns;

/// <summary>Pattern compilation (validity, default priorities) and matching (steps, predicates, anchors, errors).</summary>
public class PatternTests
{
    /// <summary>Applies templates to the children of the document element of <paramref name="xml"/> and returns the output.</summary>
    private static string Apply(string templates, string xml, string select = "/*/node()") =>
        T.Out(T.Sheet("<xsl:template match=\"/\"><xsl:apply-templates select=\"" + select + "\"/></xsl:template>" +
                      "<xsl:template match=\"text()\"/>" + templates), xml);

    private static string Code(string match) =>
        T.Code(T.Sheet("<xsl:template match=\"" + match + "\">x</xsl:template>"), options: V20) ?? "none";

    /// <summary>The XSLT 2.0 pattern grammar; the XSLT 3.0 grammar is tested in <c>Pattern30Tests</c>.</summary>
    private static readonly XsltCompilerOptions V20 = new XsltCompilerOptions { ProcessorVersion = XsltProcessorVersion.Xslt20 };

    // ---------------------------------------------------------------- kind tests kept in the AST

    private const string XsDecl = " xmlns:xs='http://www.w3.org/2001/XMLSchema'";

    [Fact]
    public void ExplicitChildDocumentNodeDiffersFromDocumentNode() =>
        Assert.Equal("D", T.Out(T.Sheet("<xsl:template match='document-node()'>D</xsl:template><xsl:template match='child::document-node()' priority='5'>WRONG</xsl:template>"), "<r/>"));

    [Fact]
    public void DocumentNodeWithElementTest_MatchesOnlyThatElement() =>
        Assert.Equal("R-", T.Out(T.Sheet(
            "<xsl:template match='/'><xsl:apply-templates select='.' mode='a'/>-<xsl:apply-templates select='.' mode='b'/></xsl:template>" +
            "<xsl:template match='document-node(element(r))' mode='a'>R</xsl:template><xsl:template match='document-node(element(other))' mode='b'>O</xsl:template>"), "<r/>"));

    [Fact]
    public void Priority_TypedElementTestIsQuarter() =>
        Assert.Equal("typed", Apply("<xsl:template match='foo'>name</xsl:template><xsl:template match='element(foo, xs:untyped)'" + XsDecl + ">typed</xsl:template>", "<r><foo/></r>"));

    [Fact]
    public void Priority_TypedWildcardElementTestIsZero() =>
        Assert.Equal("typed", Apply("<xsl:template match='*'>wild</xsl:template><xsl:template match='element(*, xs:untyped)'" + XsDecl + ">typed</xsl:template>", "<r><foo/></r>"));

    [Fact]
    public void Priority_DocumentNodeOfTypedElementTakesInnerPriority() =>
        Assert.Equal("typed", T.Out(T.Sheet(
            "<xsl:template match='document-node()'>plain</xsl:template><xsl:template match='document-node(element(r, xs:untyped))'" + XsDecl + ">typed</xsl:template>"), "<r/>"));

    [Fact]
    public void TypedElementTestWithNonUntypedTypeNeverMatches() =>
        Assert.Equal("wild", Apply("<xsl:template match='*'>wild</xsl:template><xsl:template match='element(foo, xs:integer)' priority='5'" + XsDecl + ">typed</xsl:template>", "<r><foo/></r>"));

    // ---------------------------------------------------------------- default priorities

    [Fact]
    public void Priority_NameTestBeatsWildcard() =>
        Assert.Equal("name", Apply("<xsl:template match='*'>wild</xsl:template><xsl:template match='foo'>name</xsl:template>", "<r><foo/></r>"));

    [Fact]
    public void Priority_NameTestBeatsWildcard_RegardlessOfDeclarationOrder() =>
        Assert.Equal("name", Apply("<xsl:template match='foo'>name</xsl:template><xsl:template match='*'>wild</xsl:template>", "<r><foo/></r>"));

    [Fact]
    public void Priority_NamespaceWildcardIsBetweenNameAndStar() =>
        Assert.Equal("nswname", Apply(
            "<xsl:template match='*'>star</xsl:template><xsl:template match='*:foo'>nsw</xsl:template><xsl:template match='bar'>name</xsl:template>",
            "<r><foo/>|<bar/></r>", "/r/*"));

    [Fact]
    public void Priority_NodeTestsHaveLowestPriority() =>
        Assert.Equal("elem", Apply("<xsl:template match='node()'>node</xsl:template><xsl:template match='*'>elem</xsl:template>", "<r><foo/></r>"));

    [Fact]
    public void Priority_PredicateRaisesPriorityToHalf() =>
        Assert.Equal("pred", Apply("<xsl:template match='foo'>name</xsl:template><xsl:template match='foo[@a]'>pred</xsl:template>", "<r><foo a='1'/></r>"));

    [Fact]
    public void Priority_MultiStepPatternIsHalf() =>
        Assert.Equal("path", Apply("<xsl:template match='foo'>name</xsl:template><xsl:template match='r/foo'>path</xsl:template>", "<r><foo/></r>"));

    [Fact]
    public void Priority_SlashPatternIsMinusHalf() =>
        Assert.Equal("explicit", T.Out(T.Sheet("<xsl:template match='/'>default</xsl:template><xsl:template match='/' priority='-0.4'>explicit</xsl:template>")));

    [Fact]
    public void Priority_ExplicitPriorityOverridesDefault() =>
        Assert.Equal("star", Apply("<xsl:template match='foo'>name</xsl:template><xsl:template match='*' priority='3'>star</xsl:template>", "<r><foo/></r>"));

    [Fact]
    public void Priority_UnionAlternativesHaveTheirOwnDefaultPriority() =>
        // 'foo|*[1]': the alternative foo has priority 0 (beaten by the explicit 0.25 rule), *[1] has 0.5 (beats it)
        Assert.Equal("unionother", Apply(
            "<xsl:template match='foo|*[1]'>union</xsl:template><xsl:template match='foo' priority='0.25'>other</xsl:template>",
            "<r><first/><foo/></r>", "/r/*"));

    [Fact]
    public void Priority_TypedElementTestWithNameIsQuarter() =>
        Assert.Equal("typed", Apply("<xsl:template match='foo'>name</xsl:template><xsl:template match='element(foo, xs:untyped)' xmlns:xs='http://www.w3.org/2001/XMLSchema'>typed</xsl:template>", "<r><foo/></r>"));

    // ---------------------------------------------------------------- steps and anchors

    [Fact]
    public void Steps_ParentMustMatch() =>
        Assert.Equal("b-in-a", Apply("<xsl:template match='a/b'>b-in-a</xsl:template><xsl:template match='b'>b</xsl:template>", "<r><a><b/></a></r>", "/r/a/b"));

    [Fact]
    public void Steps_ParentMismatch_FallsBackToOtherRule() =>
        Assert.Equal("b", Apply("<xsl:template match='a/b'>b-in-a</xsl:template><xsl:template match='b' priority='-1'>b</xsl:template>", "<r><c><b/></c></r>", "/r/c/b"));

    [Fact]
    public void DescendantStep_AnyAncestorMatches() =>
        Assert.Equal("deep", Apply("<xsl:template match='r//b'>deep</xsl:template>", "<r><x><y><b/></y></x></r>", "//b"));

    [Fact]
    public void DescendantStep_NoMatchingAncestor() =>
        Assert.Equal("", Apply("<xsl:template match='zzz//b'>deep</xsl:template><xsl:template match='*'/>", "<r><x><b/></x></r>", "//b"));

    [Fact]
    public void RootedPattern_MatchesOnlyChildrenOfTheDocument() =>
        Assert.Equal("root|", Apply("<xsl:template match='/r'>root</xsl:template><xsl:template match='/x'>nested</xsl:template><xsl:template match='*'>|</xsl:template>", "<r><x/></r>", "/r | /r/x"));

    [Fact]
    public void RootedDescendantPattern_MatchesAtAnyDepth() =>
        Assert.Equal("D", Apply("<xsl:template match='//b'>D</xsl:template>", "<r><a><b/></a></r>", "//b"));

    [Fact]
    public void RootedPattern_MatchesInATemporaryTree() =>
        // $v is a temporary tree: its root is a document node, so '/a/b' does match; but a tree rooted in an element must not
        Assert.Equal("rooted", T.Out(T.Sheet(
            "<xsl:variable name='v'><a><b/></a></xsl:variable>" +
            "<xsl:template match='/'><xsl:apply-templates select='$v/a/b' mode='m'/></xsl:template>" +
            "<xsl:template match='/a/b' mode='m'>rooted</xsl:template><xsl:template match='b' mode='m'>none</xsl:template>")));

    [Fact]
    public void AttributePatterns() =>
        Assert.Equal("id=1;x/@k=2;", T.Out(T.Sheet(
            "<xsl:template match='/'><xsl:apply-templates select='//@*'/></xsl:template>" +
            "<xsl:template match='@id'>id=<xsl:value-of select='.'/>;</xsl:template>" +
            "<xsl:template match='x/@k'>x/@k=<xsl:value-of select='.'/>;</xsl:template>" +
            "<xsl:template match='@*'/>"), "<r id='1'><x k='2'/><y k='3'/></r>"));

    [Fact]
    public void AttributeAxisSpelledOut() =>
        Assert.Equal("1", T.Out(T.Sheet(
            "<xsl:template match='/'><xsl:apply-templates select='/r/@id'/></xsl:template><xsl:template match='attribute::id'><xsl:value-of select='.'/></xsl:template>"), "<r id='1'/>"));

    [Fact]
    public void ChildAxisSpelledOut() =>
        Assert.Equal("c", Apply("<xsl:template match='child::foo'>c</xsl:template>", "<r><foo/></r>"));

    [Fact]
    public void KindTests() =>
        Assert.Equal("[T][C][P][E]", T.Out(T.Sheet(
            "<xsl:template match='/r'><xsl:apply-templates select='node()'/></xsl:template>" +
            "<xsl:template match='text()'>[T]</xsl:template><xsl:template match='comment()'>[C]</xsl:template>" +
            "<xsl:template match='processing-instruction()'>[P]</xsl:template><xsl:template match='element()'>[E]</xsl:template>"),
            "<r>t<!--c--><?p x?><e/></r>"));

    [Fact]
    public void ProcessingInstructionWithTarget_BeatsGenericPi() =>
        Assert.Equal("[named][other]", T.Out(T.Sheet(
            "<xsl:template match='/r'><xsl:apply-templates select='node()'/></xsl:template>" +
            "<xsl:template match='processing-instruction()'>[other]</xsl:template><xsl:template match=\"processing-instruction('p')\">[named]</xsl:template>"),
            "<r><?p x?><?q y?></r>"));

    [Fact]
    public void DocumentNodeTest_MatchesDocumentNodeOnly() =>
        Assert.Equal("D", T.Out(T.Sheet("<xsl:template match='document-node()'>D</xsl:template><xsl:template match='*'>E</xsl:template>")));

    [Fact]
    public void ExplicitChildAxisDocumentNodeTest_MatchesNothing() =>
        Assert.Equal("E", T.Out(T.Sheet("<xsl:template match='child::document-node()'>WRONG</xsl:template><xsl:template match='*'>E</xsl:template>"), "<r/>"));

    [Fact]
    public void DocumentNodeTest_AsFirstStepOfAPath() =>
        Assert.Equal("<top>r</top>", T.Out(T.Sheet(
            "<xsl:template match='document-node()'><xsl:apply-templates/></xsl:template><xsl:template match='document-node()/*'><top><xsl:value-of select='name()'/></top></xsl:template>"), "<r/>"));

    [Fact]
    public void NodeTest_DoesNotMatchAttributesOrDocument() =>
        Assert.Equal("doc", T.Out(T.Sheet("<xsl:template match='node()'>WRONG</xsl:template><xsl:template match='/'>doc</xsl:template>")));

    [Fact]
    public void ParentlessElementMatchesRelativePattern()
    {
        // an element without a parent still matches a relative one-step pattern
        string xsl = T.Sheet(
            "<xsl:template match='/'><xsl:variable name='e'><a/></xsl:variable><xsl:apply-templates select='$e/a' mode='m'/></xsl:template>" +
            "<xsl:template match='a' mode='m'>A</xsl:template>");
        Assert.Equal("A", T.Out(xsl));
    }

    // ---------------------------------------------------------------- predicates

    [Fact]
    public void Predicate_PositionAmongSiblingsWithTheSameName() =>
        Assert.Equal("2", Apply("<xsl:template match='b[2]'>2</xsl:template><xsl:template match='b'/>", "<r><a/><b/><b/></r>", "/r/b"));

    [Fact]
    public void Predicate_Last() =>
        Assert.Equal("1x", Apply("<xsl:template match='b[last()]'>x</xsl:template><xsl:template match='b'>1</xsl:template>", "<r><b/><b/></r>", "/r/b"));

    [Fact]
    public void Predicate_TwoPositionalPredicatesFilterInTurn() =>
        // [(position() mod 2)=1] keeps 1st,3rd,5th,...; the second predicate then counts within that subset
        Assert.Equal("ce", Apply(
            "<xsl:template match='x[(position() mod 2)=1][position() &gt; 1]'><xsl:value-of select='@n'/></xsl:template><xsl:template match='x'/>",
            "<r><x n='a'/><x n='b'/><x n='c'/><x n='d'/><x n='e'/></r>", "/r/x"));

    [Fact]
    public void Predicate_NumericVariableIsAPosition() =>
        Assert.Equal("b", Apply(
            "<xsl:variable name='p' select='2'/><xsl:template match='x[$p]'><xsl:value-of select='@n'/></xsl:template><xsl:template match='x'/>",
            "<r><x n='a'/><x n='b'/></r>", "/r/x"));

    [Fact]
    public void Predicate_BooleanOnAttribute() =>
        Assert.Equal("y", Apply("<xsl:template match='x[@k=\"v\"]'>y</xsl:template><xsl:template match='x'/>", "<r><x k='v'/><x k='w'/></r>", "/r/x[1]"));

    [Fact]
    public void Predicate_OnAttributeStep() =>
        Assert.Equal("first", T.Out(T.Sheet(
            "<xsl:template match='/'><xsl:apply-templates select='/r/@*[1]'/></xsl:template><xsl:template match='@*[1]'>first</xsl:template>"), "<r a='1' b='2'/>"));

    [Fact]
    public void Predicate_ReferencesGlobalVariable() =>
        Assert.Equal("hit", Apply("<xsl:variable name='v' select='\"x\"'/><xsl:template match='n[. = $v]'>hit</xsl:template>", "<r><n>x</n></r>", "/r/n"));

    [Fact]
    public void Predicate_SeesGlobalVariableEvenWhenALocalOneShadowsIt() =>
        Assert.Equal("hit", T.Out(T.Sheet(
            "<xsl:variable name='v' select='\"x\"'/>" +
            "<xsl:template match='/'><xsl:variable name='v' select='\"other\"'/><xsl:apply-templates select='/r/n'/></xsl:template>" +
            "<xsl:template match='n[. = $v]'>hit</xsl:template>"), "<r><n>x</n></r>"));

    [Fact]
    public void Predicate_DynamicErrorMeansNoMatch() =>
        // xs:integer("abc") raises FORG0001; the pattern simply does not match (XSLT 2.0 section 5.5.4)
        Assert.Equal("fallback", Apply("<xsl:template match='n[xs:integer(.) = 1]' xmlns:xs='http://www.w3.org/2001/XMLSchema'>int</xsl:template><xsl:template match='n'>fallback</xsl:template>", "<r><n>abc</n></r>", "/r/n"));

    [Fact]
    public void Predicate_ComparesToNonNumericContentWithoutFailing() =>
        Assert.Equal("no", Apply("<xsl:template match='*[.=117]'>yes</xsl:template><xsl:template match='n'>no</xsl:template>", "<r><n>abc</n></r>", "/r/n"));

    [Fact]
    public void Predicate_OnIntermediateStep() =>
        Assert.Equal("in-second", Apply("<xsl:template match='a[2]/b'>in-second</xsl:template><xsl:template match='b'>other</xsl:template>", "<r><a><b/></a><a><b/></a></r>", "/r/a[2]/b"));

    // ---------------------------------------------------------------- unions

    [Fact]
    public void Union_MatchesAnyAlternative() =>
        Assert.Equal("U|U|", Apply("<xsl:template match='a|b'>U|</xsl:template>", "<r><a/><b/><c/></r>"));

    [Fact]
    public void Union_PipeInsidePredicateIsNotASeparator() =>
        Assert.Equal("U", Apply("<xsl:template match=\"a[b|c]\">U</xsl:template>", "<r><a><c/></a></r>", "/r/a"));

    // ---------------------------------------------------------------- id() patterns

    [Fact]
    public void IdPattern_MatchesTheElementWithThatId() =>
        Assert.Equal("[x][b]", T.Out(T.Sheet(
            "<xsl:template match='/'><xsl:apply-templates select='/r/*'/></xsl:template>" +
            "<xsl:template match=\"id('b')\">[b]</xsl:template><xsl:template match='*'>[x]</xsl:template>"),
            "<r><a xml:id='a'/><a xml:id='b'/></r>"));

    [Fact]
    public void IdPattern_WithVariableArgument() =>
        Assert.Equal("hit", T.Out(T.Sheet(
            "<xsl:variable name='which' select=\"'b'\"/>" +
            "<xsl:template match='/'><xsl:apply-templates select='/r/*[2]'/></xsl:template>" +
            "<xsl:template match='id($which)'>hit</xsl:template>"),
            "<r><a xml:id='a'/><a xml:id='b'/></r>"));

    [Fact]
    public void IdPattern_FollowedByAStep() =>
        Assert.Equal("child-of-b", T.Out(T.Sheet(
            "<xsl:template match='/'><xsl:apply-templates select='/r/*[2]/c'/></xsl:template>" +
            "<xsl:template match=\"id('b')/c\">child-of-b</xsl:template><xsl:template match='c'>c</xsl:template>"),
            "<r><a xml:id='a'><c/></a><a xml:id='b'><c/></a></r>"));

    [Fact]
    public void IdPattern_DescendantStep() =>
        Assert.Equal("deep", T.Out(T.Sheet(
            "<xsl:template match='/'><xsl:apply-templates select='//c'/></xsl:template>" +
            "<xsl:template match=\"id('b')//c\">deep</xsl:template><xsl:template match='c'>c</xsl:template>"),
            "<r><a xml:id='b'><x><c/></x></a></r>"));

    // ---------------------------------------------------------------- static errors

    [Theory]
    [InlineData("a/..")]
    [InlineData("a/parent::b")]
    [InlineData("a/descendant::b")]
    [InlineData("2+2")]
    [InlineData("a//")]
    [InlineData("/[doc]")]
    [InlineData(".")]
    [InlineData("(a|b)")]
    [InlineData("a[")]
    [InlineData("a|")]
    [InlineData("count(a)")]
    [InlineData("id('a', 'b')")]
    [InlineData("processing-instruction(p:q)")]
    public void InvalidPattern_IsXTSE0340(string match) =>
        Assert.Equal("XTSE0340", Code(match));

    [Fact]
    public void VariableReferenceAsFirstStep_IsXTSE0340InXslt20() =>
        Assert.Equal("XTSE0340", T.Code(T.Sheet("<xsl:variable name='x' select='/'/><xsl:template match='$x//a'>x</xsl:template>"), options: V20));

    [Fact]
    public void UndeclaredVariableInPredicate_KeepsItsXPathCode() =>
        Assert.Equal("XPST0008", Code("a[$nope]"));

    [Fact]
    public void ValidPatterns_Compile()
    {
        foreach (var m in new[] { "/", "//a", "/a/b", "a/b/c", "a//b", "@a", "a/@b", "@*", "node()", "text()", "*:a", "p:a", "a[1]", "a[@x][2]", "id('x')", "id('x')//a", "document-node()", "document-node()/*" })
            Assert.Null(T.Code(T.Sheet("<xsl:template match=\"" + m.Replace("p:a", "a") + "\">x</xsl:template>")));
    }

    // ---------------------------------------------------------------- index by node name

    [Fact]
    public void Index_NamedAndWildcardRulesKeepTheirRankAcrossTheIndex()
    {
        // 'foo' (priority 0) must lose against an explicit-priority wildcard even though the index puts them in different buckets
        string t = "<xsl:template match='foo'>name</xsl:template><xsl:template match='*' priority='2'>wild</xsl:template>" +
                   "<xsl:template match='bar' priority='5'>bar</xsl:template>";
        Assert.Equal("wildbar", Apply(t, "<r><foo/><bar/></r>", "/r/*"));
    }

    [Fact]
    public void Index_ManyRulesPickTheRightOne()
    {
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < 200; i++) sb.Append($"<xsl:template match='e{i}'>[{i}]</xsl:template>");
        sb.Append("<xsl:template match='*'>[other]</xsl:template>");
        Assert.Equal("[37][other][199]", Apply(sb.ToString(), "<r><e37/><zzz/><e199/></r>"));
    }

    [Fact]
    public void Index_NamespacesAreDistinguished() =>
        Assert.Equal("[A][none]", Apply(
            "<xsl:template match='a:x' xmlns:a='urn:a'>[A]</xsl:template><xsl:template match='x'>[none]</xsl:template>",
            "<r><x xmlns='urn:a'/><x/></r>"));
}
