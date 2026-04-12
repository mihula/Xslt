namespace Xslt.Transform.Tests.S5a;

/// <summary>Work package S5a: xsl:accumulator, xsl:accumulator-rule, accumulator-before() and accumulator-after().</summary>
public class AccumulatorTests
{
    private static readonly XsltCompilerOptions V30 = new() { ProcessorVersion = XsltProcessorVersion.Xslt30 };

    private const string Figures = "<doc><chap><fig alt=\"a\"/><fig alt=\"b\"/></chap><chap><fig alt=\"c\"/></chap></doc>";

    private static string Sheet(string decls) =>
        $"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{T.XslNs}\" xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" xmlns:f=\"urn:f\" exclude-result-prefixes=\"xs f\">{decls}</xsl:stylesheet>";

    private static string? Code(string decls, string xml = Figures, XsltCompilerOptions? o = null) => T.Code(Sheet(decls), xml, options: o ?? V30);

    private static string Out(string decls, string xml = Figures) => T.Out(Sheet(decls), xml, options: V30);

    private const string FigNr =
        "<xsl:accumulator name=\"figNr\" as=\"xs:integer\" initial-value=\"0\">" +
        "<xsl:accumulator-rule match=\"chap\" select=\"0\"/><xsl:accumulator-rule match=\"fig\" select=\"$value + 1\"/></xsl:accumulator>";

    private const string FigTemplates =
        "<xsl:mode on-no-match=\"shallow-skip\" use-accumulators=\"figNr\"/>" +
        "<xsl:template match=\"fig\"><xsl:apply-templates/><p>Figure <xsl:value-of select=\"accumulator-before('figNr')\"/>: <xsl:value-of select=\"@alt\"/></p></xsl:template>" +
        "<xsl:template match=\"/\"><figures><xsl:apply-templates/></figures></xsl:template>";

    [Fact]
    public void Before_CountsFiguresPerChapter() =>
        Assert.Equal("<figures><p>Figure 1: a</p><p>Figure 2: b</p><p>Figure 1: c</p></figures>", Out(FigNr + FigTemplates));

    [Fact]
    public void After_SeesTheValueAfterTheNodeAndItsDescendants() =>
        Assert.Equal("<r>0 1 2 1 0</r>", Out(
            "<xsl:accumulator name=\"n\" initial-value=\"0\"><xsl:accumulator-rule match=\"fig\" select=\"$value + 1\"/><xsl:accumulator-rule match=\"chap\" select=\"0\"/></xsl:accumulator>" +
            "<xsl:mode use-accumulators=\"n\"/>" +
            "<xsl:template match=\"/\"><r><xsl:value-of select=\"(accumulator-before('n'), //fig/accumulator-after('n'), //chap[2]/accumulator-before('n'), //chap[2]/accumulator-after('n'))[position() le 5]\"/></r></xsl:template>"));

    [Fact]
    public void AfterOfTheDocument_IsTheFinalValue() =>
        Assert.Equal("<r>3</r>", Out(
            "<xsl:accumulator name=\"count\" as=\"xs:integer\" initial-value=\"0\"><xsl:accumulator-rule match=\"fig\" select=\"$value + 1\"/></xsl:accumulator>" +
            "<xsl:mode use-accumulators=\"#all\"/><xsl:template match=\"/\"><r><xsl:value-of select=\"accumulator-after('count')\"/></r></xsl:template>"));

    [Fact]
    public void EndPhase_RulesApplyAfterTheDescendants() =>
        Assert.Equal("<r>1 2 1 0</r>", Out(
            "<xsl:accumulator name=\"depth\" initial-value=\"0\"><xsl:accumulator-rule match=\"*\" select=\"$value + 1\"/><xsl:accumulator-rule match=\"*\" phase=\"end\" select=\"$value - 1\"/></xsl:accumulator>" +
            "<xsl:mode use-accumulators=\"depth\"/>" +
            "<xsl:template match=\"/\"><r><xsl:value-of select=\"(/a/accumulator-before('depth'), /a/b/accumulator-before('depth'), /a/b/accumulator-after('depth'), /a/accumulator-after('depth'))\"/></r></xsl:template>",
            "<a><b/></a>"));

    [Fact]
    public void TextNodesCanBeMatched() =>
        Assert.Equal("<r>5</r>", Out(
            "<xsl:accumulator name=\"w\" as=\"xs:integer\" initial-value=\"0\"><xsl:accumulator-rule match=\"text()\" select=\"$value + count(tokenize(., '\\s+'))\"/></xsl:accumulator>" +
            "<xsl:mode use-accumulators=\"w\"/><xsl:template match=\"/\"><r><xsl:value-of select=\"accumulator-after('w')\"/></r></xsl:template>",
            "<d><p>one two</p><p>three four five</p></d>"));

    [Fact]
    public void RuleBody_CanBeASequenceConstructor() =>
        Assert.Equal("<r>2</r>", Out(
            "<xsl:accumulator name=\"a\" initial-value=\"0\"><xsl:accumulator-rule match=\"fig\"><xsl:sequence select=\"$value + 1\"/></xsl:accumulator-rule></xsl:accumulator>" +
            "<xsl:mode use-accumulators=\"a\"/><xsl:template match=\"/\"><r><xsl:value-of select=\"//chap[1]/accumulator-after('a')\"/></r></xsl:template>"));

    [Fact]
    public void AmbiguousRules_TheLastOneWins() =>
        Assert.Equal("<r>2</r>", Out(
            "<xsl:accumulator name=\"a\" as=\"xs:integer\" initial-value=\"0\"><xsl:accumulator-rule match=\"doc\" select=\"1\"/><xsl:accumulator-rule match=\"doc\" select=\"2\"/></xsl:accumulator>" +
            "<xsl:mode use-accumulators=\"a\"/><xsl:template match=\"/\"><r><xsl:value-of select=\"accumulator-after('a')\"/></r></xsl:template>"));

    [Fact]
    public void AttributeNodes_HaveTheValueBeforeTheirElement() =>
        Assert.Equal("<r>1 1</r>", Out(
            "<xsl:accumulator name=\"a\" as=\"xs:integer\" initial-value=\"0\"><xsl:accumulator-rule match=\"fig\" select=\"$value + 1\"/><xsl:accumulator-rule match=\"@alt\" select=\"100\"/></xsl:accumulator>" +
            "<xsl:mode use-accumulators=\"a\"/><xsl:template match=\"/\"><r><xsl:value-of select=\"((//fig)[1]/@alt/accumulator-before('a'), (//fig)[1]/@alt/accumulator-after('a'))\"/></r></xsl:template>"));

    [Fact]
    public void ParallelAccumulators_AreIndependent() =>
        Assert.Equal("<r>3 6</r>", Out(
            "<xsl:accumulator name=\"count\" initial-value=\"0\"><xsl:accumulator-rule match=\"fig\" select=\"$value + 1\"/></xsl:accumulator>" +
            "<xsl:accumulator name=\"sum\" initial-value=\"0\"><xsl:accumulator-rule match=\"fig\" select=\"$value + 2\"/></xsl:accumulator>" +
            "<xsl:mode use-accumulators=\"count sum\"/><xsl:template match=\"/\"><r><xsl:value-of select=\"accumulator-after('count'), accumulator-after('sum')\"/></r></xsl:template>"));

    [Fact]
    public void NamespacedAccumulator_IsFoundByPrefixedName() =>
        Assert.Equal("<r>3</r>", Out(
            "<xsl:accumulator name=\"f:n\" initial-value=\"0\"><xsl:accumulator-rule match=\"fig\" select=\"$value + 1\"/></xsl:accumulator>" +
            "<xsl:mode use-accumulators=\"f:n\"/><xsl:template match=\"/\"><r><xsl:value-of select=\"accumulator-after('f:n')\"/></r></xsl:template>"));

    [Fact]
    public void TemporaryTrees_AlwaysHaveAllAccumulators() =>
        Assert.Equal("<r>2</r>", Out(
            FigNr + "<xsl:template match=\"/\"><xsl:variable name=\"t\"><d><chap><fig/><fig/></chap></d></xsl:variable><r><xsl:value-of select=\"$t//chap/accumulator-after('figNr')\"/></r></xsl:template>"));

    [Fact]
    public void SourceTree_WithoutUseAccumulators_HasNoAccumulator() =>
        Assert.Equal("XTDE3362", Code(FigNr + "<xsl:template match=\"/\"><xsl:value-of select=\"accumulator-after('figNr')\"/></xsl:template>"));

    [Fact]
    public void StartedAtANamedTemplate_AllAccumulatorsApplyToTheSourceTree() =>
        Assert.Equal("<r>1</r>", T.Out(Sheet(FigNr + "<xsl:template name=\"main\"><r><xsl:value-of select=\"(//fig)[last()]/accumulator-after('figNr')\"/></r></xsl:template>"), Figures,
            t => t.InitialTemplate = new Xslt.XPath.Xdm.QName("", "main"), V30));

    [Fact]
    public void ModeUsingNoAccumulators_DoesNotMakeThemApplicable() =>
        Assert.Equal("XTDE3362", Code(FigNr + "<xsl:mode use-accumulators=\"\"/><xsl:template match=\"/\"><xsl:value-of select=\"accumulator-after('figNr')\"/></xsl:template>"));

    [Fact]
    public void UnknownAccumulatorName_IsXTDE3350() =>
        Assert.Equal("XTDE3350", Code(FigNr + "<xsl:mode use-accumulators=\"#all\"/><xsl:template match=\"/\"><xsl:value-of select=\"accumulator-after('nope')\"/></xsl:template>"));

    [Fact]
    public void InvalidAccumulatorName_IsXTDE3340() =>
        Assert.Equal("XTDE3340", Code(FigNr + "<xsl:mode use-accumulators=\"#all\"/><xsl:template match=\"/\"><xsl:value-of select=\"accumulator-after('1 2')\"/></xsl:template>"));

    [Fact]
    public void ContextItemNotANode_IsXTTE3360() =>
        Assert.Equal("XTTE3360", Code(FigNr + "<xsl:mode use-accumulators=\"#all\"/><xsl:template match=\"/\"><xsl:value-of select=\"1 ! accumulator-after('figNr')\"/></xsl:template>"));

    [Fact]
    public void UseAccumulatorsNamingNoAccumulator_IsXTSE3300() =>
        Assert.Equal("XTSE3300", Code(FigNr + "<xsl:mode use-accumulators=\"nope\"/>"));

    [Fact]
    public void DuplicateName_SamePrecedence_IsXTSE3350() =>
        Assert.Equal("XTSE3350", Code(FigNr + FigNr));

    [Fact]
    public void DuplicateName_HigherPrecedenceWins()
    {
        var files = new Dictionary<string, string>
        {
            ["file:///test/lib.xsl"] = Sheet("<xsl:accumulator name=\"a\" initial-value=\"0\"><xsl:accumulator-rule match=\"fig\" select=\"$value + 1\"/></xsl:accumulator>"),
        };
        var o = new XsltCompilerOptions { ProcessorVersion = XsltProcessorVersion.Xslt30, StylesheetResolver = T.Resolver(files).StylesheetResolver };
        string xsl = Sheet("<xsl:import href=\"lib.xsl\"/><xsl:accumulator name=\"a\" initial-value=\"0\"><xsl:accumulator-rule match=\"fig\" select=\"$value + 10\"/></xsl:accumulator>" +
            "<xsl:mode use-accumulators=\"a\"/><xsl:template match=\"/\"><xsl:value-of select=\"accumulator-after('a')\"/></xsl:template>");
        Assert.Equal("30", T.Out(xsl, Figures, options: o));
    }

    [Fact]
    public void CircularDependency_IsXTDE3400() =>
        Assert.Equal("XTDE3400", Code(
            "<xsl:accumulator name=\"a\" initial-value=\"0\"><xsl:accumulator-rule match=\"fig\" select=\"accumulator-before('a')\"/></xsl:accumulator>" +
            "<xsl:mode use-accumulators=\"a\"/><xsl:template match=\"/\"><xsl:value-of select=\"//fig[1]/accumulator-before('a')\"/></xsl:template>"));

    [Fact]
    public void ValueOfTheWrongType_IsAnError() =>
        Assert.Equal("XPTY0004", Code(
            "<xsl:accumulator name=\"a\" as=\"xs:integer\" initial-value=\"0\"><xsl:accumulator-rule match=\"fig\" select=\"'x'\"/></xsl:accumulator>" +
            "<xsl:mode use-accumulators=\"a\"/><xsl:template match=\"/\"><xsl:value-of select=\"accumulator-after('a')\"/></xsl:template>"));

    [Fact]
    public void AccumulatorRule_UsesGlobalVariables() =>
        Assert.Equal("<r>9</r>", Out(
            "<xsl:variable name=\"step\" select=\"3\"/><xsl:accumulator name=\"a\" initial-value=\"0\"><xsl:accumulator-rule match=\"fig\" select=\"$value + $step\"/></xsl:accumulator>" +
            "<xsl:mode use-accumulators=\"a\"/><xsl:template match=\"/\"><r><xsl:value-of select=\"accumulator-after('a')\"/></r></xsl:template>"));

    [Fact]
    public void ValueIsNotInScopeInThePattern_IsXPST0008() =>
        Assert.Equal("XPST0008", Code("<xsl:accumulator name=\"a\" initial-value=\"0\"><xsl:accumulator-rule match=\"fig[$value]\" select=\"1\"/></xsl:accumulator>"));

    // ------------------------------------------------------------------ static errors

    [Theory]
    [InlineData("<xsl:accumulator name=\"a\"><xsl:accumulator-rule match=\"fig\" select=\"1\"/></xsl:accumulator>")]                              // initial-value is required
    [InlineData("<xsl:accumulator name=\"a\" initial-value=\"0\"/>")]                                                                               // at least one rule
    [InlineData("<xsl:accumulator name=\"a\" initial-value=\"0\"><xsl:accumulator-rule select=\"1\"/></xsl:accumulator>")]                         // match is required
    [InlineData("<xsl:accumulator name=\"a\" initial-value=\"0\"><xsl:accumulator-rule match=\"fig\" select=\"1\">2</xsl:accumulator-rule></xsl:accumulator>")]
    [InlineData("<xsl:accumulator name=\"a\" initial-value=\"0\"><xsl:variable name=\"v\"/><xsl:accumulator-rule match=\"fig\" select=\"1\"/></xsl:accumulator>")]
    public void MalformedAccumulator_IsXTSE0010(string decl) => Assert.Equal("XTSE0010", Code(decl));

    [Fact]
    public void StreamableMustBeABoolean_IsXTSE0020() =>
        Assert.Equal("XTSE0020", Code("<xsl:accumulator name=\"a\" initial-value=\"0\" streamable=\"No\"><xsl:accumulator-rule match=\"fig\" select=\"1\"/></xsl:accumulator>"));

    [Fact]
    public void InvalidPhase_IsXTSE0020() =>
        Assert.Equal("XTSE0020", Code("<xsl:accumulator name=\"a\" initial-value=\"0\"><xsl:accumulator-rule match=\"fig\" phase=\"middle\" select=\"1\"/></xsl:accumulator>"));

    [Fact]
    public void XsltTwoPointZeroMode_DoesNotKnowAccumulators() =>
        Assert.Equal("XTSE0010", T.Code(T.Sheet(FigNr.Replace("as=\"xs:integer\" ", "")), Figures, options: new XsltCompilerOptions { ProcessorVersion = XsltProcessorVersion.Xslt20 }));

    private const string ElementNr =
        "<xsl:accumulator name=\"n\" as=\"xs:integer\" initial-value=\"0\"><xsl:accumulator-rule match=\"*\" select=\"$value + 1\"/></xsl:accumulator><xsl:mode use-accumulators=\"n\"/>";

    [Theory]
    [InlineData("yes", "3 3")]   // the copy of fig b keeps the values of the original: before 3 (doc, a, b), after 3
    [InlineData("no", "1 1")]    // a fresh temporary tree counts from its own root
    public void CopyOf_CopyAccumulators(string copy, string expected) =>
        Assert.Equal($"<r>{expected}</r>", Out(ElementNr +
            $"<xsl:template match=\"/\"><xsl:variable name=\"c\" as=\"element()\"><xsl:copy-of select=\"//b\" copy-accumulators=\"{copy}\"/></xsl:variable>" +
            "<r><xsl:value-of select=\"$c/accumulator-before('n'), $c/accumulator-after('n')\"/></r></xsl:template>", "<doc><a/><b/><c/></doc>"));

    [Fact]
    public void CopyOf_CopyAccumulators_CopiesDescendantValuesAndApplicability() =>
        Assert.Equal("<r>3 4</r>", Out(ElementNr +
            "<xsl:template match=\"/\"><xsl:variable name=\"c\" as=\"element()\"><xsl:copy-of select=\"//b\" copy-accumulators=\"yes\"/></xsl:variable>" +
            "<r><xsl:value-of select=\"$c/accumulator-before('n'), $c/x/accumulator-before('n')\"/></r></xsl:template>", "<doc><a/><b><x/></b></doc>"));

    [Fact]
    public void CopyOf_CopyAccumulators_FromATreeWithoutTheAccumulator_IsXTDE3362() =>
        Assert.Equal("XTDE3362", Code(
            "<xsl:accumulator name=\"n\" initial-value=\"0\"><xsl:accumulator-rule match=\"*\" select=\"$value + 1\"/></xsl:accumulator>" +
            "<xsl:template match=\"/\"><xsl:variable name=\"c\" as=\"element()\"><xsl:copy-of select=\"//b\" copy-accumulators=\"yes\"/></xsl:variable>" +
            "<xsl:value-of select=\"$c/accumulator-before('n')\"/></xsl:template>", "<doc><a/><b/></doc>"));

    [Fact]
    public void CopyAccumulators_MustBeABoolean() =>
        Assert.Equal("XTSE0020", Code("<xsl:template match=\"/\"><xsl:copy-of select=\".\" copy-accumulators=\"maybe\"/></xsl:template>"));
}
