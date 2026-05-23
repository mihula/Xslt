using Xslt.Transform.Streaming.Analysis;
using Xunit;

namespace Xslt.Transform.Tests.Streaming;

/// <summary>
/// P6.2-A4: the instruction rules (19.8.3, 19.8.4), the pattern rule (19.8.10), the template rule conditions (a) to (d) (6.6.4, 19.10) and attribute sets
/// (19.8.6), end to end: small stylesheets compiled with <c>StreamabilityAnalysis</c> on. Each rejected stylesheet names the H test family it models.
/// </summary>
public class StreamabilityInstructionTests
{
    private const string Head = "<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"http://www.w3.org/1999/XSL/Transform\" xmlns:xs=\"http://www.w3.org/2001/XMLSchema\">";

    private static readonly XsltCompilerOptions On = new() { ProcessorVersion = XsltProcessorVersion.Xslt30, StreamabilityAnalysis = true };

    /// <summary>A stylesheet with a streamable unnamed mode and the given declarations.</summary>
    private static string Sheet(string declarations, string modeAttributes = "") =>
        Head + $"<xsl:mode streamable=\"yes\" {modeAttributes}/>" + declarations + "</xsl:stylesheet>";

    private static void Accepts(string sheet) => Assert.NotNull(T.Compile(sheet, On));

    private static void Rejects(string sheet, string rule)
    {
        var e = Assert.ThrowsAny<XsltStaticException>(() => T.Compile(sheet, On));
        Assert.Equal("XTSE3430", e.ErrorCode);
        Assert.Contains(rule + ":", e.Message);
    }

    private static string Template(string body, string match = "item", string attributes = "") =>
        $"<xsl:template match=\"{match}\" {attributes}>{body}</xsl:template>";

    // ---- the option decides

    [Fact]
    public void WithoutTheOption_NothingIsAnalysed() =>
        Assert.NotNull(T.Compile(Sheet(Template("<xsl:value-of select='a'/><xsl:value-of select='b'/>")), new XsltCompilerOptions { ProcessorVersion = XsltProcessorVersion.Xslt30 }));

    [Fact]
    public void ModeNotStreamable_NothingIsAnalysed() =>
        Accepts(Head + Template("<xsl:value-of select='a'/><xsl:value-of select='b'/>") + "</xsl:stylesheet>");

    // ---- template rule: sequence constructor (19.8.3) and conditions (b), (c)

    [Fact]
    public void ConsumingBody_IsAccepted() => Accepts(Sheet(Template("<out><xsl:value-of select='count(a)'/></out>")));

    [Fact]
    public void TwoConsumingInstructions_AreRejected() =>
        Rejects(Sheet(Template("<xsl:value-of select='a'/><xsl:value-of select='b'/>")), "si-sequence-constructor");

    [Fact]
    public void MotionlessInstructionsMayFollowEachOther() =>
        Accepts(Sheet(Template("<xsl:value-of select='@a'/><xsl:value-of select='@b'/><xsl:value-of select='name()'/>")));

    [Fact]
    public void BodyThatReturnsStreamedNodes_IsNotGrounded() =>
        Rejects(Sheet(Template("<xsl:sequence select='.'/>")), "st-template");

    [Fact]
    public void BodyThatReturnsStreamedNodes_IsGroundedWhenTheRequiredTypeAtomizes() =>
        Accepts(Sheet(Template("<xsl:sequence select='@a'/>", attributes: "as=\"xs:string\"")));

    [Fact]
    public void BodyThatNavigatesRoaming_IsRejected() =>
        Rejects(Sheet(Template("<xsl:value-of select='following::x'/>")), "sx-AxisStep");

    // ---- (a) the pattern rule

    [Theory]
    [InlineData("item[. = 'x']")]
    [InlineData("item[1]")]
    [InlineData("item[last()]")]
    [InlineData("id('x')")]
    public void NonMotionlessPattern_IsRejected(string match) =>
        Rejects(Sheet(Template("<xsl:text>x</xsl:text>", match)), "st-pattern");

    [Theory]
    [InlineData("item[@status = 'red']")]
    [InlineData("item[@a or @b]")]
    [InlineData("/")]
    [InlineData("a/b | text()[starts-with(name(), 'x')]")]
    [InlineData(".[. instance of xs:integer]")]
    public void MotionlessPattern_IsAccepted(string match) =>
        Accepts(Sheet(Template("<xsl:text>x</xsl:text>", match)));

    [Fact]
    public void FilterPattern_WithConsumingPredicate_IsRejected() =>
        Rejects(Sheet(Template("<xsl:text>x</xsl:text>", ".[starts-with(., ':B:')]")), "st-pattern");

    [Fact]
    public void CurrentInPatternPredicate_IsClimbing_SoAbsorbingItIsRejected() =>
        Rejects(Sheet(Template("<xsl:text>x</xsl:text>", "a[current() = 'x']")), "st-pattern");

    [Fact]
    public void ModeAll_CoversStreamableModes() =>
        Rejects(Sheet(Template("<xsl:value-of select='a'/><xsl:value-of select='b'/>", attributes: "mode=\"#all\"")), "si-sequence-constructor");

    [Fact]
    public void TemplateInOtherNamedMode_IsNotAnalysed() =>
        Accepts(Sheet(Template("<xsl:value-of select='a'/><xsl:value-of select='b'/>", attributes: "mode=\"other\"")));

    [Fact]
    public void TwoModeDeclarationsMerge_SoTheSecondWithoutStreamableDoesNotResetIt() =>
        Rejects(Head + "<xsl:mode streamable=\"yes\"/><xsl:mode on-no-match=\"shallow-copy\"/>" + Template("<xsl:text>x</xsl:text>", "foo[bar='baz']") + "</xsl:stylesheet>", "st-pattern");

    // ---- (d) parameter defaults

    [Fact]
    public void ParamDefault_MustBeMotionless()
    {
        Rejects(Sheet(Template("<xsl:param name='p' select='count(a)'/><xsl:value-of select='$p'/>")), "st-template");
        Accepts(Sheet(Template("<xsl:param name='p' select='@a'/><xsl:value-of select='$p'/>")));
    }

    // ---- LRE, element, attribute, value-of, copy, copy-of, message

    [Fact]
    public void LiteralResultElement_ContentIsAbsorbed()
    {
        Accepts(Sheet(Template("<out a='{@x}'><xsl:copy-of select='b'/></out>")));
        Rejects(Sheet(Template("<out a='{b}' c='{d}'/>")), "si-LRE");
        Rejects(Sheet(Template("<out><xsl:value-of select='a'/></out><out><xsl:value-of select='b'/></out>")), "si-sequence-constructor");
    }

    [Fact]
    public void LiteralResultElement_AttributeSetThatIsNotStreamable_IsRejected() =>
        Rejects(Sheet("<xsl:attribute-set name='s'><xsl:attribute name='x' select='string(.)'/></xsl:attribute-set>" + Template("<e xsl:use-attribute-sets='s'/>")), "si-LRE");

    [Fact]
    public void LiteralResultElement_StreamableAttributeSet_IsAccepted() =>
        Accepts(Sheet("<xsl:attribute-set name='s' streamable='yes'><xsl:attribute name='x' select='name()'/></xsl:attribute-set>" + Template("<e xsl:use-attribute-sets='s'/>")));

    [Fact]
    public void AttributeSetDeclaredStreamableButConsuming_IsRejected() =>
        Rejects(Sheet("<xsl:attribute-set name='s' streamable='yes'><xsl:attribute name='x' select='string(.)'/></xsl:attribute-set>"), "st-attribute-set");

    [Fact]
    public void Element_NameAndContent()
    {
        Accepts(Sheet(Template("<xsl:element name='{name()}'><xsl:copy-of select='.'/></xsl:element>")));
        Rejects(Sheet(Template("<xsl:element name='{string(.)}'><xsl:copy-of select='.'/></xsl:element>")), "si-element");
    }

    [Fact]
    public void ValueOf_SelectIsAbsorbed()
    {
        Accepts(Sheet(Template("<xsl:value-of select='.'/>")));
        Rejects(Sheet(Template("<xsl:value-of select='.' separator='{.}'/>")), "si-value-of");
    }

    [Fact]
    public void Assert_TestIsInspected()
    {
        Accepts(Sheet(Template("<xsl:assert test='exists(.)'/>")));
        Rejects(Sheet(Template("<xsl:assert test='exists(.)' select='.'/><xsl:value-of select='.'/>")), "si-sequence-constructor");
    }

    [Fact]
    public void Copy_ShallowCopyWithApplyTemplates_IsAccepted() =>
        Accepts(Sheet(Template("<xsl:copy><xsl:copy-of select='@*'/><xsl:apply-templates/></xsl:copy>", "*")));

    [Fact]
    public void Copy_AttributeSetThatIsNotStreamable_IsRejected() =>
        Rejects(Sheet("<xsl:attribute-set name='s' streamable='no'><xsl:attribute name='x' select='1'/></xsl:attribute-set>" + Template("<xsl:copy use-attribute-sets='s'/>")), "si-copy");

    [Fact]
    public void Copy_WithSelect_ConsumingBody_IsAcceptedAsInTheSuite() =>
        Accepts(Sheet(Template("<xsl:copy select='.'><xsl:copy-of select='a'/></xsl:copy>")));

    // ---- if, choose

    [Fact]
    public void Choose_BranchesFormAChoiceGroup()
    {
        Accepts(Sheet(Template("<xsl:choose><xsl:when test='@a'><xsl:value-of select='.'/></xsl:when><xsl:otherwise><xsl:value-of select='string(.)'/></xsl:otherwise></xsl:choose>")));
        Rejects(Sheet(Template("<xsl:choose><xsl:when test='a = 1'><xsl:value-of select='.'/></xsl:when><xsl:otherwise><xsl:text>x</xsl:text></xsl:otherwise></xsl:choose>")), "si-choose");
    }

    [Fact]
    public void If_TestIsInspected() =>
        Accepts(Sheet(Template("<xsl:if test='exists(a)'><xsl:text>x</xsl:text></xsl:if>")));

    // ---- for-each

    [Fact]
    public void ForEach_StridingSelect_ConsumingBody_IsAccepted() =>
        Accepts(Sheet(Template("<xsl:for-each select='a'><b><xsl:value-of select='.'/></b></xsl:for-each>")));

    [Fact]
    public void ForEach_CrawlingSelect_ConsumingBody_IsRejected() =>
        Rejects(Sheet(Template("<xsl:for-each select='descendant::a'><xsl:value-of select='.'/></xsl:for-each>")), "si-for-each");

    [Fact]
    public void ForEach_Sort_OverStreamedSelect_IsRejected() =>
        Rejects(Sheet(Template("<xsl:for-each select='a'><xsl:sort select='@k'/><xsl:value-of select='@k'/></xsl:for-each>")), "si-for-each");

    [Fact]
    public void ForEach_GroundedSelect_BodyIsGrounded() =>
        Accepts(Sheet(Template("<xsl:for-each select='copy-of(a)'><xsl:sort select='.'/><xsl:value-of select='.'/></xsl:for-each>")));

    [Fact]
    public void ForEach_BodyBoundToTheFocusOfSelect() =>
        Rejects(Sheet(Template("<xsl:for-each select='a'><xsl:value-of select='following-sibling::b'/></xsl:for-each>")), "sx-AxisStep");

    // ---- apply-templates

    [Fact]
    public void ApplyTemplates_ChildrenOfStreamedNode_IsAccepted() =>
        Accepts(Sheet(Template("<xsl:apply-templates/>") + Template("<xsl:text>t</xsl:text>", "a")));

    [Fact]
    public void ApplyTemplates_CrawlingSelect_IsRejected() =>
        Rejects(Sheet(Template("<xsl:apply-templates select='.//section'/>")), "si-apply-templates");

    [Fact]
    public void ApplyTemplates_InAModeThatIsNotStreamable_IsRejected() =>
        Rejects(Sheet(Template("<xsl:apply-templates mode='plain'/>") + "<xsl:mode name='plain'/>"), "si-apply-templates");

    [Fact]
    public void ApplyTemplates_Current_IsStreamable() =>
        Accepts(Sheet(Template("<xsl:apply-templates mode='#current'/>")));

    [Fact]
    public void ApplyTemplates_WithSort_IsRejected() =>
        Rejects(Sheet(Template("<xsl:apply-templates select='a'><xsl:sort select='@k'/></xsl:apply-templates>")), "si-apply-templates");

    [Fact]
    public void ApplyTemplates_WithParamOfStreamedNode_IsNavigation()
    {
        Rejects(Sheet(Template("<xsl:apply-templates select='a'><xsl:with-param name='p' select='b'/></xsl:apply-templates>")), "si-apply-templates");
        Accepts(Sheet(Template("<xsl:apply-templates select='a'><xsl:with-param name='p' select='name()'/></xsl:apply-templates>")));
    }

    [Fact]
    public void NextMatch_AbsorbsTheContextItem() =>
        Rejects(Sheet(Template("<xsl:next-match/><xsl:value-of select='a'/>")), "si-sequence-constructor");

    [Fact]
    public void ApplyTemplates_OverGroundedSelect_IsGeneral() =>
        Accepts(Sheet(Template("<xsl:apply-templates select='copy-of(a)' mode='other'/>") + "<xsl:mode name='other'/>"));

    // ---- variable, number, perform-sort, analyze-string, call-template

    [Fact]
    public void Variable_WithoutAs_IsNavigation()
    {
        Rejects(Sheet(Template("<xsl:variable name='v' select='a'/><xsl:text>x</xsl:text>")), "si-variable");
        Accepts(Sheet(Template("<xsl:variable name='v' select='count(a)'/><xsl:value-of select='$v'/>")));
        Accepts(Sheet(Template("<xsl:variable name='v' as='xs:string' select='@a'/><xsl:value-of select='$v'/>")));
    }

    [Fact]
    public void Number_OfStreamedNode_IsRejected() =>
        Rejects(Sheet(Template("<xsl:number/>")), "si-number");

    [Fact]
    public void PerformSort_OverStreamedSelect_IsRejected() =>
        Rejects(Sheet(Template("<xsl:perform-sort select='a'><xsl:sort select='.'/></xsl:perform-sort>")), "si-perform-sort");

    [Fact]
    public void AnalyzeString_BodiesAreGrounded() =>
        Accepts(Sheet(Template("<xsl:analyze-string select='string(@a)' regex='x'><xsl:matching-substring><xsl:value-of select='.'/></xsl:matching-substring></xsl:analyze-string>")));

    [Fact]
    public void CallTemplate_ContextItemUsageComesFromTheTarget()
    {
        const string absent = "<xsl:template name='n'><xsl:context-item use='absent'/><xsl:text>x</xsl:text></xsl:template>";
        const string any = "<xsl:template name='n'><xsl:text>x</xsl:text></xsl:template>";
        Accepts(Sheet(Template("<xsl:call-template name='n'/>") + absent));
        Rejects(Sheet(Template("<xsl:call-template name='n'/>") + any), "si-call-template");
    }

    // ---- compatibility mode, source-document

    [Fact]
    public void InstructionInCompatibilityMode_IsRoaming() =>
        Rejects(Sheet(Template("<xsl:apply-templates version='1.0'/>")), "si-compatibility");

    [Fact]
    public void SourceDocument_BodyMustBeGrounded()
    {
        Accepts(Head + "<xsl:template name='t'><xsl:source-document streamable='yes' href='x.xml'><out><xsl:value-of select='count(//a)'/></out></xsl:source-document></xsl:template></xsl:stylesheet>");
        Rejects(Head + "<xsl:template name='t'><xsl:source-document streamable='yes' href='x.xml'><xsl:sequence select='*'/></xsl:source-document></xsl:template></xsl:stylesheet>", "si-source-document");
        // not streamable: the body is analysed with a grounded context, anything goes
        Accepts(Head + "<xsl:template name='t'><xsl:source-document streamable='no' href='x.xml'><xsl:sequence select='*'/></xsl:source-document></xsl:template></xsl:stylesheet>");
    }

    [Fact]
    public void SourceDocument_PathsFollowTheDocumentFocus()
    {
        Accepts(Head + "<xsl:template name='t'><xsl:source-document streamable='yes' href='x.xml'><xsl:value-of select='count(/a/b)'/></xsl:source-document></xsl:template></xsl:stylesheet>");
        Rejects(Head + "<xsl:template name='t'><xsl:source-document streamable='yes' href='x.xml'><xsl:value-of select='count(/a/b[. = 1]/following::c)'/></xsl:source-document></xsl:template></xsl:stylesheet>", "sx-AxisStep");
    }

    // ---- unsupported instructions and failures are accepted

    [Fact]
    public void InstructionsOfLaterPackages_AreAccepted() =>
        Accepts(Sheet(Template("<xsl:iterate select='a'><xsl:value-of select='.'/><xsl:value-of select='.'/></xsl:iterate><xsl:value-of select='b'/>")));

    [Fact]
    public void MatchType_OfPatterns()
    {
        UType Of(string p) => PatternAnalyzer.MatchType(Xslt.XPath.Parsing.XPathParser.Parse(p, null, false, Xslt.XPath.Evaluation.XPathLanguageVersion.XPath31));
        Assert.Equal(UType.Element, Of("item"));
        Assert.Equal(UType.Attribute, Of("@id"));
        Assert.Equal(UType.Text, Of("a/text()"));
        Assert.Equal(UType.Document, Of("/"));
        Assert.Equal(UType.Element | UType.Text, Of("*|text()"));
    }
}
