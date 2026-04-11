using Xslt.XPath.Xdm;

namespace Xslt.Transform.Tests.Templates;

/// <summary>Conflict resolution, modes, built-in rules, xsl:apply-imports and xsl:next-match.</summary>
public class TemplateRuleTests
{
    private const string Doc = "<doc><a/><b/></doc>";

    private static string Run(string declarations, string xml = Doc, Dictionary<string, string>? files = null, MultipleMatchPolicy policy = MultipleMatchPolicy.UseLast)
    {
        var options = files == null ? new XsltCompilerOptions() : T.Resolver(files);
        options.ProcessorVersion = XsltProcessorVersion.Xslt20;   // XTRE0540 is the XSLT 2.0 code; 3.0 raises XTDE0540
        options.OnMultipleMatch = policy;
        return T.Out(T.Sheet(declarations), xml, options: options);
    }

    private static string? Err(string declarations, string xml = Doc, Dictionary<string, string>? files = null, MultipleMatchPolicy policy = MultipleMatchPolicy.UseLast)
    {
        var options = files == null ? new XsltCompilerOptions() : T.Resolver(files);
        options.ProcessorVersion = XsltProcessorVersion.Xslt20;
        options.OnMultipleMatch = policy;
        return T.Code(T.Sheet(declarations), xml, options: options);
    }

    private static string Module(string declarations) => T.Sheet(declarations);

    private static Dictionary<string, string> Files(params (string Name, string Declarations)[] modules) =>
        modules.ToDictionary(m => "file:///test/" + m.Name, m => Module(m.Declarations));

    // ---------------------------------------------------------------- conflict resolution

    [Fact]
    public void Conflict_LaterRuleWinsWhenRecovering() =>
        Assert.Equal("second", Run("<xsl:template match='/'><xsl:apply-templates select='/doc/a'/></xsl:template>" +
                                   "<xsl:template match='a'>first</xsl:template><xsl:template match='a'>second</xsl:template>"));

    [Fact]
    public void Conflict_IsXTRE0540WhenConfiguredToFail() =>
        Assert.Equal("XTRE0540", Err("<xsl:template match='/'><xsl:apply-templates select='/doc/a'/></xsl:template>" +
                                     "<xsl:template match='a'>first</xsl:template><xsl:template match='a'>second</xsl:template>", policy: MultipleMatchPolicy.Fail));

    [Fact]
    public void Conflict_DifferentPrioritiesAreNotAConflict() =>
        Assert.Equal("first", Run("<xsl:template match='/'><xsl:apply-templates select='/doc/a'/></xsl:template>" +
                                  "<xsl:template match='a' priority='2'>first</xsl:template><xsl:template match='a'>second</xsl:template>", policy: MultipleMatchPolicy.Fail));

    [Fact]
    public void Conflict_TwoAlternativesOfOneTemplateAreNotAConflict() =>
        Assert.Equal("U", Run("<xsl:template match='/'><xsl:apply-templates select='/doc/a'/></xsl:template>" +
                              "<xsl:template match='a|*[1]' priority='1'>U</xsl:template>", policy: MultipleMatchPolicy.Fail));

    [Fact]
    public void Conflict_NonOverlappingRulesAreFine() =>
        Assert.Equal("AB", Run("<xsl:template match='/'><xsl:apply-templates select='/doc/*'/></xsl:template>" +
                               "<xsl:template match='a'>A</xsl:template><xsl:template match='b'>B</xsl:template>", policy: MultipleMatchPolicy.Fail));

    [Fact]
    public void ImportPrecedence_MainModuleBeatsImportedRegardlessOfPriority()
    {
        var files = Files(("imp.xsl", "<xsl:template match='a' priority='10'>imported</xsl:template>"));
        Assert.Equal("main", Run("<xsl:import href='imp.xsl'/><xsl:template match='/'><xsl:apply-templates select='/doc/a'/></xsl:template>" +
                                 "<xsl:template match='a' priority='-5'>main</xsl:template>", files: files));
    }

    [Fact]
    public void ImportPrecedence_LaterImportBeatsEarlierImport()
    {
        var files = Files(("one.xsl", "<xsl:template match='a'>one</xsl:template>"), ("two.xsl", "<xsl:template match='a'>two</xsl:template>"));
        Assert.Equal("two", Run("<xsl:import href='one.xsl'/><xsl:import href='two.xsl'/><xsl:template match='/'><xsl:apply-templates select='/doc/a'/></xsl:template>", files: files));
    }

    [Fact]
    public void ImportPrecedence_NoConflictAcrossPrecedences()
    {
        var files = Files(("imp.xsl", "<xsl:template match='a'>imported</xsl:template>"));
        Assert.Equal("main", Run("<xsl:import href='imp.xsl'/><xsl:template match='/'><xsl:apply-templates select='/doc/a'/></xsl:template><xsl:template match='a'>main</xsl:template>",
            files: files, policy: MultipleMatchPolicy.Fail));
    }

    [Fact]
    public void ImportedModuleInIncludedModuleHasItsOwnBaseUri()
    {
        var files = new Dictionary<string, string>
        {
            ["file:///test/sub/inc.xsl"] = Module("<xsl:import href='deep.xsl'/>"),
            ["file:///test/sub/deep.xsl"] = Module("<xsl:template match='a'>deep</xsl:template>"),
        };
        Assert.Equal("deep", Run("<xsl:include href='sub/inc.xsl'/><xsl:template match='/'><xsl:apply-templates select='/doc/a'/></xsl:template>", files: files));
    }

    [Fact]
    public void Include_EmbeddedStylesheetModuleAddressedByFragmentId()
    {
        var files = new Dictionary<string, string>
        {
            ["file:///test/embedded.xml"] = $"<root xmlns:xsl='{T.XslNs}'><data/><xsl:stylesheet version='2.0' id='emb'><xsl:template match='a'>emb</xsl:template></xsl:stylesheet></root>",
        };
        Assert.Equal("emb", Run("<xsl:include href='embedded.xml#emb'/><xsl:template match='/'><xsl:apply-templates select='/doc/a'/></xsl:template>", files: files));
    }

    [Fact]
    public void Include_FragmentIdThatMatchesNothing_IsXTSE0165()
    {
        var files = new Dictionary<string, string> { ["file:///test/embedded.xml"] = "<root/>" };
        Assert.Equal("XTSE0165", Err("<xsl:include href='embedded.xml#nope'/>", files: files));
    }

    // ---------------------------------------------------------------- modes

    [Fact]
    public void Mode_OnlyRulesOfTheModeApply() =>
        Assert.Equal("[m:a][n:a]", Run("<xsl:template match='/'>[<xsl:apply-templates select='/doc/a' mode='m'/>][<xsl:apply-templates select='/doc/a' mode='n'/>]</xsl:template>" +
                                       "<xsl:template match='a' mode='m'>m:a</xsl:template><xsl:template match='a' mode='n'>n:a</xsl:template>"));

    [Fact]
    public void Mode_DefaultModeIsSeparateFromNamedModes() =>
        Assert.Equal("def", Run("<xsl:template match='/'><xsl:apply-templates select='/doc/a'/></xsl:template>" +
                                "<xsl:template match='a' mode='m'>m</xsl:template><xsl:template match='a'>def</xsl:template>"));

    [Fact]
    public void Mode_ExplicitDefaultKeyword() =>
        Assert.Equal("def", Run("<xsl:template match='/'><xsl:apply-templates select='/doc/a' mode='#default'/></xsl:template>" +
                                "<xsl:template match='a' mode='#default'>def</xsl:template>"));

    [Fact]
    public void Mode_AllRulesApplyInEveryMode() =>
        Assert.Equal("allall", Run("<xsl:template match='/'><xsl:apply-templates select='/doc/a'/><xsl:apply-templates select='/doc/a' mode='m'/></xsl:template>" +
                                   "<xsl:template match='a' mode='#all'>all</xsl:template>"));

    [Fact]
    public void Mode_ListOfModes() =>
        Assert.Equal("xx", Run("<xsl:template match='/'><xsl:apply-templates select='/doc/a' mode='m'/><xsl:apply-templates select='/doc/a' mode='n'/></xsl:template>" +
                               "<xsl:template match='a' mode='m n'>x</xsl:template>"));

    [Fact]
    public void Mode_ListMixingDefaultAndNamed() =>
        Assert.Equal("xx", Run("<xsl:template match='/'><xsl:apply-templates select='/doc/a'/><xsl:apply-templates select='/doc/a' mode='m'/></xsl:template>" +
                               "<xsl:template match='a' mode='#default m'>x</xsl:template>"));

    [Fact]
    public void Mode_CurrentModeIsKeptByApplyTemplatesWithModeCurrent() =>
        Assert.Equal("[m:doc[m:a]]", Run("<xsl:template match='/'>[<xsl:apply-templates select='/doc' mode='m'/>]</xsl:template>" +
                                         "<xsl:template match='doc' mode='m'>m:doc[<xsl:apply-templates select='a' mode='#current'/>]</xsl:template>" +
                                         "<xsl:template match='a' mode='m'>m:a</xsl:template><xsl:template match='a'>default:a</xsl:template>"));

    [Fact]
    public void Mode_CurrentModeSurvivesCallTemplate() =>
        Assert.Equal("m:a", Run("<xsl:template match='/'><xsl:apply-templates select='/doc' mode='m'/></xsl:template>" +
                                "<xsl:template match='doc' mode='m'><xsl:call-template name='n'/></xsl:template>" +
                                "<xsl:template name='n'><xsl:apply-templates select='a' mode='#current'/></xsl:template>" +
                                "<xsl:template match='a' mode='m'>m:a</xsl:template><xsl:template match='a'>default:a</xsl:template>"));

    [Fact]
    public void Mode_BuiltInRuleKeepsTheMode() =>
        // no template for doc in mode m: the built-in rule recurses in mode m and finds m:a
        Assert.Equal("m:a", Run("<xsl:template match='/'><xsl:apply-templates select='/doc' mode='m'/></xsl:template>" +
                                "<xsl:template match='a' mode='m'>m:a</xsl:template><xsl:template match='b' mode='m'/>"));

    [Fact]
    public void Mode_ModeWithoutAnyTemplateStillWorksWithBuiltInRules() =>
        Assert.Equal("text", Run("<xsl:template match='/'><xsl:apply-templates select='/doc' mode='nobody'/></xsl:template>", "<doc>text</doc>"));

    [Theory]
    [InlineData("a b a")]
    [InlineData("#all m")]
    [InlineData("#current")]
    [InlineData("  ")]
    public void Mode_InvalidModeList_IsXTSE0550(string modes) =>
        Assert.Equal("XTSE0550", Err($"<xsl:template match='a' mode='{modes}'>x</xsl:template>"));

    [Fact]
    public void Mode_ReservedNamespace_IsXTSE0080() =>
        Assert.Equal("XTSE0080", Err("<xsl:template match='a' mode='xsl:m'>x</xsl:template>"));

    // ---------------------------------------------------------------- built-in rules

    [Fact]
    public void BuiltIn_ElementsRecurseAndTextIsCopied() =>
        Assert.Equal("onetwo", Run("", "<doc><a>one</a><b>two</b></doc>"));

    [Fact]
    public void BuiltIn_CommentsAndProcessingInstructionsProduceNothing() =>
        Assert.Equal("x", Run("", "<doc>x<!--c--><?p d?></doc>"));

    [Fact]
    public void BuiltIn_AttributesAreCopiedAsTextWhenSelected() =>
        Assert.Equal("v", Run("<xsl:template match='/'><xsl:apply-templates select='/doc/@k'/></xsl:template>", "<doc k='v'/>"));

    [Fact]
    public void BuiltIn_ParametersArePassedThrough() =>
        Assert.Equal("p=7", Run("<xsl:template match='/'><xsl:apply-templates select='/doc'><xsl:with-param name='p' select='7'/></xsl:apply-templates></xsl:template>" +
                                "<xsl:template match='a'><xsl:param name='p'/>p=<xsl:value-of select='$p'/></xsl:template>", "<doc><a/></doc>"));

    // ---------------------------------------------------------------- xsl:apply-imports

    private const string ImportedA = "<xsl:template match='a'>imported[<xsl:apply-templates/>]</xsl:template>";

    [Fact]
    public void ApplyImports_RunsTheOverriddenRule()
    {
        var files = Files(("imp.xsl", "<xsl:template match='a'>imported</xsl:template>"));
        Assert.Equal("main+imported", Run("<xsl:import href='imp.xsl'/><xsl:template match='/'><xsl:apply-templates select='/doc/a'/></xsl:template>" +
                                          "<xsl:template match='a'>main+<xsl:apply-imports/></xsl:template>", files: files));
    }

    [Fact]
    public void ApplyImports_ChainsThroughSeveralLevels()
    {
        var files = Files(
            ("l1.xsl", "<xsl:template match='a'>L1</xsl:template>"),
            ("l2.xsl", "<xsl:import href='l1.xsl'/><xsl:template match='a'>L2+<xsl:apply-imports/></xsl:template>"));
        Assert.Equal("L3+L2+L1", Run("<xsl:import href='l2.xsl'/><xsl:template match='/'><xsl:apply-templates select='/doc/a'/></xsl:template>" +
                                     "<xsl:template match='a'>L3+<xsl:apply-imports/></xsl:template>", files: files));
    }

    [Fact]
    public void ApplyImports_FromTheMainModuleConsidersAllImportedModulesBestFirst()
    {
        // the rule calling apply-imports is in the main module, so both imported modules are candidates; the later import ranks first
        var files = Files(("one.xsl", "<xsl:template match='a'>one</xsl:template>"), ("two.xsl", "<xsl:template match='a'>two</xsl:template>"));
        Assert.Equal("main+two", Run("<xsl:import href='one.xsl'/><xsl:import href='two.xsl'/><xsl:template match='/'><xsl:apply-templates select='/doc/a'/></xsl:template>" +
                                     "<xsl:template match='a'>main+<xsl:apply-imports/></xsl:template>", files: files));
    }

    [Fact]
    public void ApplyImports_FromAnImportedRuleDoesNotSeeSiblingImports()
    {
        var files = Files(
            ("one.xsl", "<xsl:template match='a'>one</xsl:template>"),
            ("two.xsl", "<xsl:template match='a'>two+<xsl:apply-imports/></xsl:template>"));
        // two.xsl does not import one.xsl, so its apply-imports finds nothing and falls back to the built-in rule (no text in <a/>)
        Assert.Equal("two+", Run("<xsl:import href='one.xsl'/><xsl:import href='two.xsl'/><xsl:template match='/'><xsl:apply-templates select='/doc/a'/></xsl:template>", files: files));
    }

    [Fact]
    public void ApplyImports_FallsBackToBuiltInRule() =>
        Assert.Equal("text", Run("<xsl:template match='a'><xsl:apply-imports/></xsl:template>", "<a>text</a>"));

    [Fact]
    public void ApplyImports_PassesParameters()
    {
        var files = Files(("imp.xsl", "<xsl:template match='a'><xsl:param name='p'/>imported:<xsl:value-of select='$p'/></xsl:template>"));
        Assert.Equal("imported:9", Run("<xsl:import href='imp.xsl'/><xsl:template match='/'><xsl:apply-templates select='/doc/a'/></xsl:template>" +
                                       "<xsl:template match='a'><xsl:apply-imports><xsl:with-param name='p' select='9'/></xsl:apply-imports></xsl:template>", files: files));
    }

    [Fact]
    public void ApplyImports_KeepsTheMode()
    {
        var files = Files(("imp.xsl", "<xsl:template match='a' mode='m'>imp-m</xsl:template><xsl:template match='a'>imp-default</xsl:template>"));
        Assert.Equal("imp-m", Run("<xsl:import href='imp.xsl'/><xsl:template match='/'><xsl:apply-templates select='/doc/a' mode='m'/></xsl:template>" +
                                  "<xsl:template match='a' mode='m'><xsl:apply-imports/></xsl:template>", files: files));
    }

    [Fact]
    public void ApplyImports_InsideForEach_IsXTDE0560() =>
        Assert.Equal("XTDE0560", Err("<xsl:template match='/'><xsl:for-each select='.'><xsl:apply-imports/></xsl:for-each></xsl:template>"));

    [Fact]
    public void ApplyImports_InsideAGlobalVariable_IsXTDE0560() =>
        Assert.Equal("XTDE0560", Err("<xsl:variable name='g'><xsl:apply-imports/></xsl:variable><xsl:template match='/'><xsl:value-of select='$g'/></xsl:template>"));

    [Fact]
    public void ApplyImports_InNamedTemplateCalledWithoutRule_IsXTDE0560() =>
        Assert.Equal("XTDE0560", T.Code(T.Sheet("<xsl:template name='main'><xsl:apply-imports/></xsl:template>"), setup: t => t.InitialTemplate = new QName("", "main")));

    [Fact]
    public void ApplyImports_InNamedTemplateCalledFromARule_UsesTheCallersRule()
    {
        var files = Files(("imp.xsl", "<xsl:template match='a'>imported</xsl:template>"));
        Assert.Equal("main+imported", Run("<xsl:import href='imp.xsl'/><xsl:template match='/'><xsl:apply-templates select='/doc/a'/></xsl:template>" +
                                          "<xsl:template match='a'>main+<xsl:call-template name='n'/></xsl:template><xsl:template name='n'><xsl:apply-imports/></xsl:template>", files: files));
    }

    // ---------------------------------------------------------------- xsl:next-match

    [Fact]
    public void NextMatch_RunsTheNextBestRule() =>
        Assert.Equal("high+mid+low", Run("<xsl:template match='/'><xsl:apply-templates select='/doc/a'/></xsl:template>" +
                                         "<xsl:template match='a' priority='3'>high+<xsl:next-match/></xsl:template>" +
                                         "<xsl:template match='a' priority='2'>mid+<xsl:next-match/></xsl:template>" +
                                         "<xsl:template match='a' priority='1'>low</xsl:template>"));

    [Fact]
    public void NextMatch_ConsidersImportedRulesToo()
    {
        var files = Files(("imp.xsl", "<xsl:template match='a' priority='100'>imported</xsl:template>"));
        Assert.Equal("main+imported", Run("<xsl:import href='imp.xsl'/><xsl:template match='/'><xsl:apply-templates select='/doc/a'/></xsl:template>" +
                                          "<xsl:template match='a'>main+<xsl:next-match/></xsl:template>", files: files));
    }

    [Fact]
    public void NextMatch_FallsBackToBuiltInRule() =>
        Assert.Equal("[text]", Run("<xsl:template match='a'>[<xsl:next-match/>]</xsl:template>", "<a>text</a>"));

    [Fact]
    public void NextMatch_OnLowerPrecedenceOfSamePriorityGoesLaterToEarlier() =>
        Assert.Equal("second+first", Run("<xsl:template match='/'><xsl:apply-templates select='/doc/a'/></xsl:template>" +
                                         "<xsl:template match='a'>first</xsl:template><xsl:template match='a'>second+<xsl:next-match/></xsl:template>"));

    [Fact]
    public void NextMatch_KeepsFocusPositionAndSize() =>
        Assert.Equal("1/2,2/2", Run("<xsl:template match='/'><xsl:apply-templates select='/doc/*'/></xsl:template>" +
                                    "<xsl:template match='*' priority='2'><xsl:next-match/></xsl:template>" +
                                    "<xsl:template match='*'><xsl:value-of select='position()'/>/<xsl:value-of select='last()'/><xsl:if test='position() ne last()'>,</xsl:if></xsl:template>"));

    [Fact]
    public void NextMatch_PassesWithParam() =>
        Assert.Equal("hello", Run("<xsl:template match='/'><xsl:apply-templates select='/doc/a'/></xsl:template>" +
                                  "<xsl:template match='a' priority='2'><xsl:next-match><xsl:with-param name='w' select=\"'hello'\"/></xsl:next-match></xsl:template>" +
                                  "<xsl:template match='a'><xsl:param name='w'/><xsl:value-of select='$w'/></xsl:template>"));

    [Fact]
    public void NextMatch_RespectsTheModeOfTheCurrentRule() =>
        Assert.Equal("m-low", Run("<xsl:template match='/'><xsl:apply-templates select='/doc/a' mode='m'/></xsl:template>" +
                                  "<xsl:template match='a' mode='m' priority='2'><xsl:next-match/></xsl:template>" +
                                  "<xsl:template match='a' mode='m'>m-low</xsl:template><xsl:template match='a'>default-low</xsl:template>"));

    [Fact]
    public void NextMatch_UnionAlternativesWithTheirOwnPrioritiesAreSeparateRules() =>
        // 'a' (priority 0) and '*' (priority -0.5) of one template are two rules: next-match from the first reaches the second
        Assert.Equal("[T][T]", Run("<xsl:template match='/'><xsl:apply-templates select='/doc/a'/></xsl:template>" +
                                   "<xsl:template match='a|*'><xsl:param name='done' select='false()'/>[T]<xsl:if test='not($done)'><xsl:next-match><xsl:with-param name='done' select='true()'/></xsl:next-match></xsl:if></xsl:template>"));

    [Fact]
    public void NextMatch_UnionAlternativesWithAnExplicitPriorityAreOneRule() =>
        Assert.Equal("[T]", Run("<xsl:template match='/'><xsl:apply-templates select='/doc/a'/></xsl:template>" +
                                "<xsl:template match='a|*' priority='1'>[T]<xsl:next-match/></xsl:template>"));

    [Fact]
    public void NextMatch_InsideForEach_IsXTDE0560() =>
        Assert.Equal("XTDE0560", Err("<xsl:template match='/'><xsl:for-each select='.'><xsl:next-match/></xsl:for-each></xsl:template>"));

    [Fact]
    public void NextMatch_InNamedTemplateAsInitialTemplate_IsXTDE0560() =>
        Assert.Equal("XTDE0560", T.Code(T.Sheet("<xsl:template name='main'><xsl:next-match/></xsl:template>"), setup: t => t.InitialTemplate = new QName("", "main")));

    [Fact]
    public void NextMatch_DuplicateWithParam_IsXTSE0670() =>
        Assert.Equal("XTSE0670", Err("<xsl:template match='a'><xsl:next-match><xsl:with-param name='p'/><xsl:with-param name='p'/></xsl:next-match></xsl:template>"));

    [Fact]
    public void ApplyImports_RejectsFallback_ButNextMatchAllowsIt()
    {
        Assert.Equal("XTSE0010", Err("<xsl:template match='a'><xsl:apply-imports><xsl:fallback/></xsl:apply-imports></xsl:template>"));
        Assert.Null(Err("<xsl:template match='a'><xsl:next-match><xsl:fallback/></xsl:next-match></xsl:template>"));
    }

    [Fact]
    public void NextMatch_RejectsOtherChildren() =>
        Assert.Equal("XTSE0010", Err("<xsl:template match='a'><xsl:next-match><b/></xsl:next-match></xsl:template>"));

    // ---------------------------------------------------------------- xsl:call-template

    [Fact]
    public void CallTemplate_MissingRequiredParameter_IsStaticXTSE0690() =>
        Assert.Equal("XTSE0690", Err("<xsl:template match='/'><xsl:call-template name='n'/></xsl:template><xsl:template name='n'><xsl:param name='a' required='yes'/></xsl:template>"));

    [Fact]
    public void CallTemplate_SuppliedRequiredParameterIsFine() =>
        Assert.Equal("1", Run("<xsl:template match='/'><xsl:call-template name='n'><xsl:with-param name='a' select='1'/></xsl:call-template></xsl:template>" +
                              "<xsl:template name='n'><xsl:param name='a' required='yes'/><xsl:value-of select='$a'/></xsl:template>"));

    [Fact]
    public void CallTemplate_ReservedNamespaceInTemplateName_IsXTSE0080() =>
        Assert.Equal("XTSE0080", Err("<xsl:template name='xsl:t'>x</xsl:template>"));

    [Fact]
    public void CallTemplate_DuplicateParameterOfATemplate_IsXTSE0580() =>
        Assert.Equal("XTSE0580", Err("<xsl:template name='n'><xsl:param name='p'/><xsl:param name='p'/></xsl:template>"));

    [Fact]
    public void CallTemplate_ImportedNamedTemplateIsOverriddenByTheImportingModule()
    {
        var files = Files(("imp.xsl", "<xsl:template name='n'>imported</xsl:template>"));
        Assert.Equal("main", Run("<xsl:import href='imp.xsl'/><xsl:template match='/'><xsl:call-template name='n'/></xsl:template><xsl:template name='n'>main</xsl:template>", files: files));
    }

    [Fact]
    public void CallTemplate_NamedTemplateWithMatchKeepsBothRoles() =>
        Assert.Equal("[a]|[]", Run("<xsl:template match='/'><xsl:apply-templates select='/doc/a'/>|<xsl:call-template name='n'/></xsl:template>" +
                                   "<xsl:template match='a' name='n'>[<xsl:value-of select='name()'/>]</xsl:template>"));

    [Fact]
    public void InitialTemplate_WithRequiredParameterAndNoValue_IsXTDE0060In20AndXTDE0700In30()
    {
        string sheet = T.Sheet("<xsl:template name='main'><xsl:param name='p' required='yes'/>x</xsl:template>");
        Assert.Equal("XTDE0060", T.Code(sheet, setup: t => t.InitialTemplate = new QName("", "main"), options: new XsltCompilerOptions { ProcessorVersion = XsltProcessorVersion.Xslt20 }));
        Assert.Equal("XTDE0700", T.Code(sheet, setup: t => t.InitialTemplate = new QName("", "main"), options: new XsltCompilerOptions { ProcessorVersion = XsltProcessorVersion.Xslt30 }));
    }
}
