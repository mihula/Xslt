using Xslt.XPath;

namespace Xslt.Transform.Tests.Templates;

/// <summary>Work package S2: <c>xsl:mode</c> (on-no-match families, on-multiple-match, typed, visibility, default-mode) in XSLT 3.0 mode; 2.0 mode rejects all of it.</summary>
public class ModeDeclarationTests
{
    private static readonly XsltCompilerOptions V20 = new() { ProcessorVersion = XsltProcessorVersion.Xslt20 };
    private static readonly XsltCompilerOptions V30 = new() { ProcessorVersion = XsltProcessorVersion.Xslt30 };

    private const string Doc = "<r a='1'>t<e b='2'>u</e><!--c--><?p d?></r>";

    private static string Run(string mode, string templates = "", string xml = Doc, string attrs = "") =>
        T.Out(T.Sheet($"{mode}<xsl:template match='/'><out><xsl:apply-templates select='/r'/></out></xsl:template>{templates}", attrs), xml, options: V30);

    private static string? Code(string declarations, string xml = Doc, string attrs = "") =>
        T.Code(T.Sheet(declarations, attrs), xml, options: V30);

    // ---------------------------------------------------------------- built-in rule families

    [Fact]
    public void TextOnlyCopy_IsTheDefault() =>
        Assert.Equal("<out>tu</out>", Run("<xsl:mode/>"));

    [Fact]
    public void ShallowCopy_CopiesNodesAndRecurses() =>
        Assert.Equal("<out><r a=\"1\">t<e b=\"2\">u</e><!--c--><?p d?></r></out>", Run("<xsl:mode on-no-match='shallow-copy'/>"));

    [Fact]
    public void DeepCopy_CopiesTheSubtree() =>
        Assert.Equal("<out><r a=\"1\">t<e b=\"2\">u</e><!--c--><?p d?></r></out>", Run("<xsl:mode on-no-match='deep-copy'/>"));

    [Fact]
    public void ShallowCopy_RulesStillApplyBelowTheCopy() =>
        Assert.Equal("<out><r a=\"1\">t<E/><!--c--><?p d?></r></out>", Run("<xsl:mode on-no-match='shallow-copy'/>", "<xsl:template match='e'><E/></xsl:template>"));

    [Fact]
    public void ShallowSkip_DropsNodesButProcessesChildren() =>
        Assert.Equal("<out><E/></out>", Run("<xsl:mode on-no-match='shallow-skip'/>", "<xsl:template match='e'><E/></xsl:template>"));

    [Fact]
    public void DeepSkip_DropsTheSubtree() =>
        Assert.Equal("<out/>", T.Out(T.Sheet("<xsl:mode name='d' on-no-match='deep-skip'/><xsl:template match='/'><out><xsl:apply-templates select='/r' mode='d'/></out></xsl:template><xsl:template match='e' mode='d'><E/></xsl:template>"), Doc, options: V30));

    [Fact]
    public void DeepSkip_DoesNotSkipTheDocumentNode() =>
        Assert.Equal("<out><E/></out>", T.Out(T.Sheet("<xsl:mode name='d' on-no-match='deep-skip'/><xsl:template match='/'><out><xsl:apply-templates select='/' mode='d'/></out></xsl:template><xsl:template match='r' mode='d'><xsl:apply-templates mode='d'/></xsl:template><xsl:template match='e' mode='d'><E/></xsl:template>"), Doc, options: V30));

    [Fact]
    public void Fail_IsXTDE0555WhenNoRuleMatches() =>
        Assert.Equal("XTDE0555", Code("<xsl:mode on-no-match='fail'/><xsl:template match='/'><xsl:apply-templates/></xsl:template>"));

    [Fact]
    public void Fail_NoErrorWhenEveryNodeIsMatched() =>
        Assert.Null(Code("<xsl:mode on-no-match='fail'/><xsl:template match='/'><xsl:apply-templates/></xsl:template><xsl:template match='r'/>"));

    [Fact]
    public void NamedMode_HasItsOwnFamily() =>
        Assert.Equal("<out><r a=\"1\">t<e b=\"2\">u</e><!--c--><?p d?></r></out>",
            T.Out(T.Sheet("<xsl:mode name='m' on-no-match='shallow-copy'/><xsl:template match='/'><out><xsl:apply-templates select='/r' mode='m'/></out></xsl:template>"), Doc, options: V30));

    [Fact]
    public void ModeWithoutTemplates_CanBeTheInitialMode()
    {
        var exe = T.Compile(T.Sheet("<xsl:mode name='m' on-no-match='shallow-copy'/>"), V30);
        var t = exe.CreateTransformation();
        t.InitialMode = new Xslt.XPath.Xdm.QName("", "m");
        t.InitialContextItem = Xslt.XPath.Xdm.Nodes.XdmTreeBuilder.Parse("<a>x</a>").Root;
        var r = t.Transform();
        Assert.Equal("<a>x</a>", r.Serialize(r.Serialization with { OmitXmlDeclaration = true }));
    }

    // ---------------------------------------------------------------- multiple matches and typed

    [Fact]
    public void OnMultipleMatchFail_IsXTDE0540() =>
        Assert.Equal("XTDE0540", Code("<xsl:mode on-multiple-match='fail'/><xsl:template match='/'><xsl:apply-templates select='/r'/></xsl:template><xsl:template match='r'>1</xsl:template><xsl:template match='r'>2</xsl:template>"));

    [Fact]
    public void OnMultipleMatchFail_AlternativesOfOneUnionAreNotAmbiguous() =>
        Assert.Null(Code("<xsl:mode on-multiple-match='fail'/><xsl:template match='/'><xsl:apply-templates select='/r'/></xsl:template><xsl:template match='r[@a] | r[text()]'>1</xsl:template>"));

    [Fact]
    public void OnMultipleMatchUseLast_TheLaterRuleWins() =>
        Assert.Equal("2", Run("<xsl:mode on-multiple-match='use-last'/>", "<xsl:template match='r'>1</xsl:template><xsl:template match='r'>2</xsl:template>").Replace("<out>", "").Replace("</out>", ""));

    [Fact]
    public void TypedStrict_IsXTTE3100BecauseNodesAreUntyped() =>
        Assert.Equal("XTTE3100", Code("<xsl:mode typed='yes'/><xsl:template match='/'><xsl:apply-templates/></xsl:template>"));

    [Theory]
    [InlineData("no")]
    [InlineData("false")]
    [InlineData("lax")]
    [InlineData("unspecified")]
    public void TypedOtherValues_AreAccepted(string typed) =>
        Assert.Null(Code($"<xsl:mode typed='{typed}'/><xsl:template match='/'><xsl:apply-templates/></xsl:template>"));

    // ---------------------------------------------------------------- declarations: values and conflicts

    [Theory]
    [InlineData("on-no-match='copy'")]
    [InlineData("on-multiple-match='last'")]
    [InlineData("warning-on-no-match='YES'")]
    [InlineData("warning-on-multiple-match='Yes'")]
    [InlineData("streamable='maybe'")]
    [InlineData("typed='No'")]
    [InlineData("visibility='abstract' name='m'")]
    [InlineData("visibility='public'")]
    [InlineData("visibility='final'")]
    public void InvalidAttributeValue_IsXTSE0020(string attrs) =>
        Assert.Equal("XTSE0020", Code($"<xsl:mode {attrs}/>"));

    [Theory]
    [InlineData("warning-on-no-match=' yes '")]
    [InlineData("warning-on-no-match='true'")]
    [InlineData("warning-on-no-match='1'")]
    [InlineData("streamable='no'")]
    [InlineData("visibility='private'")]
    [InlineData("visibility='public' name='m'")]
    [InlineData("use-accumulators=''")]
    public void ValidAttributeValue_IsAccepted(string attrs) =>
        Assert.Null(Code($"<xsl:mode {attrs}/>"));

    [Fact]
    public void ConflictingDeclarationsAtOnePrecedence_AreXTSE0545() =>
        Assert.Equal("XTSE0545", Code("<xsl:mode name='c' on-no-match='shallow-copy'/><xsl:mode name='c' on-no-match='text-only-copy'/>"));

    [Fact]
    public void DeclarationsThatAgreeOrSpecifyDifferentAttributes_Merge() =>
        Assert.Equal("<out><r a=\"1\">t<e b=\"2\">u</e><!--c--><?p d?></r></out>",
            T.Out(T.Sheet("<xsl:mode name='c' on-no-match='shallow-copy'/><xsl:mode name='c' on-multiple-match='fail'/><xsl:template match='/'><out><xsl:apply-templates select='/r' mode='c'/></out></xsl:template>"), Doc, options: V30));

    [Fact]
    public void HigherImportPrecedence_ResolvesAConflict()
    {
        var files = new Dictionary<string, string>
        {
            ["file:///test/imp.xsl"] = T.Sheet("<xsl:mode on-no-match='fail'/>"),
        };
        var options = T.Resolver(files);
        options.ProcessorVersion = XsltProcessorVersion.Xslt30;
        string xsl = T.Sheet("<xsl:import href='imp.xsl'/><xsl:mode on-no-match='shallow-copy'/><xsl:template match='/'><out><xsl:apply-templates select='/r'/></out></xsl:template>");
        Assert.Equal("<out><r a=\"1\">t<e b=\"2\">u</e><!--c--><?p d?></r></out>", T.Out(xsl, Doc, options: options));
    }

    [Fact]
    public void ModeElementMustBeEmpty() =>
        Assert.Equal("XTSE0260", Code("<xsl:mode>text</xsl:mode>"));

    [Fact]
    public void PrivateMode_CannotBeTheInitialMode()
    {
        var exe = T.Compile(T.Sheet("<xsl:mode name='m' visibility='private'/><xsl:template match='/' mode='m'>x</xsl:template>"), V30);
        var t = exe.CreateTransformation();
        t.InitialMode = new Xslt.XPath.Xdm.QName("", "m");
        t.InitialContextItem = Xslt.XPath.Xdm.Nodes.XdmTreeBuilder.Parse("<a/>").Root;
        var ex = Assert.ThrowsAny<Xslt.XPath.XPathErrorException>(() => t.Transform());
        Assert.Equal("XTDE0045", ex.ErrorCode);
    }

    // ---------------------------------------------------------------- mode names and default-mode

    [Fact]
    public void Unnamed_IsTheUnnamedMode() =>
        Assert.Equal("<out>X</out>", T.Out(T.Sheet("<xsl:template match='/'><out><xsl:apply-templates select='/r' mode='#unnamed'/></out></xsl:template><xsl:template match='r' mode='#unnamed'>X</xsl:template>"), Doc, options: V30));

    [Fact]
    public void EQName_NamesAMode() =>
        Assert.Equal("<out>X</out>", T.Out(T.Sheet("<xsl:template match='/'><out><xsl:apply-templates select='/r' mode='Q{u}m'/></out></xsl:template><xsl:template match='r' mode='Q{u}m'>X</xsl:template>"), Doc, options: V30));

    [Fact]
    public void DefaultMode_OnATemplate_AppliesToItsApplyTemplates() =>
        Assert.Equal("<out>X</out>", T.Out(T.Sheet("<xsl:template match='/' mode='#unnamed' default-mode='m'><out><xsl:apply-templates select='/r'/></out></xsl:template><xsl:template match='r' mode='m'>X</xsl:template>"), Doc, options: V30));

    [Fact]
    public void DefaultMode_OnALiteralResultElement_UsesTheXslPrefix() =>
        Assert.Equal("<out xmlns:xsl=\"http://www.w3.org/1999/XSL/Transform\">X</out>".Replace(" xmlns:xsl=\"http://www.w3.org/1999/XSL/Transform\"", ""),
            T.Out(T.Sheet("<xsl:template match='/'><out xsl:default-mode='m'><xsl:apply-templates select='/r'/></out></xsl:template><xsl:template match='r' mode='m'>X</xsl:template>"), Doc, options: V30));

    [Fact]
    public void DefaultMode_ResolvesHashDefaultAndInherits()
    {
        string xsl = T.Sheet("<xsl:template match='/'><out><xsl:apply-templates select='/r' mode='#default'/></out></xsl:template><xsl:template match='r' mode='m'>X</xsl:template>", "default-mode='m'");
        // The / template is in mode m too, so start the run in m.
        var exe = T.Compile(xsl, V30);
        var t = exe.CreateTransformation();
        t.InitialMode = new Xslt.XPath.Xdm.QName("", "m");
        t.InitialContextItem = Xslt.XPath.Xdm.Nodes.XdmTreeBuilder.Parse(Doc).Root;
        var r = t.Transform();
        Assert.Equal("<out>X</out>", r.Serialize(r.Serialization with { OmitXmlDeclaration = true }));
    }

    // ---------------------------------------------------------------- XSLT 2.0 mode refuses all of it

    [Theory]
    [InlineData("<xsl:mode on-no-match='fail'/>", "XTSE0010")]
    [InlineData("<xsl:template match='/' mode='#unnamed'/>", "XTSE0550")]
    [InlineData("<xsl:template match='/' mode='Q{u}m'/>", "XTSE0550")]
    public void Xslt20_RejectsThreeOnlyModeConstructs(string declarations, string code) =>
        Assert.Equal(code, T.Code(T.Sheet(declarations), options: V20));

    [Fact]
    public void Xslt20_DefaultModeAttribute_IsXTSE0090() =>
        Assert.Equal("XTSE0090", T.Code(T.Sheet("<xsl:template match='/'/>", "default-mode='m'"), options: V20));

    [Fact]
    public void Xslt20_ApplyTemplatesHashUnnamed_IsRejected() =>
        Assert.NotNull(T.Code(T.Body("<xsl:apply-templates mode='#unnamed'/>"), options: V20));
}
