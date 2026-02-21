namespace Xslt.Transform.Tests.Static;

/// <summary>Static errors (XTSE*) found by the structural analysis of the stylesheet.</summary>
public class StaticErrorTests
{
    private static string? Decl(string declarations) => T.Code(T.Sheet(declarations));

    private static string? Body(string body) => T.Code(T.Body(body));

    // ------------------------------------------------------------------ attributes (XTSE0090, XTSE0020, XTSE0010, XTSE0805)

    [Fact]
    public void UnknownAttributeOnXslElement_IsXTSE0090() =>
        Assert.Equal("XTSE0090", Body("<xsl:value-of select=\"1\" extra=\"x\"/>"));

    [Fact]
    public void UnknownAttributeOnStylesheet_IsXTSE0090() =>
        Assert.Equal("XTSE0090", T.Code(T.Sheet("<xsl:template match=\"/\"/>", "extra=\"x\"")));

    [Fact]
    public void XslNamespacedAttributeOnXslElement_IsXTSE0090() =>
        Assert.Equal("XTSE0090", Body("<xsl:value-of select=\"1\" xsl:foo=\"x\"/>"));

    [Fact]
    public void AttributesInOtherNamespacesAreAllowed() =>
        Assert.Equal("1", T.Out(T.Body("<xsl:value-of select=\"1\" xmlns:x=\"urn:x\" x:extra=\"x\" xml:lang=\"en\"/>")));

    [Fact]
    public void MissingRequiredAttribute_IsXTSE0010() =>
        Assert.Equal("XTSE0010", Body("<xsl:if>x</xsl:if>"));

    [Theory]
    [InlineData("<xsl:copy-of select=\".\" copy-namespaces=\"maybe\"/>")]
    [InlineData("<xsl:variable name=\"v\" select=\"1\" as=\"xs:integer\" xmlns:xs=\"http://www.w3.org/2001/XMLSchema\"/><xsl:number level=\"deep\"/>")]
    public void NotAPermittedValue_IsXTSE0020(string body) => Assert.Equal("XTSE0020", Body(body));

    [Fact]
    public void ValueTemplateAttributesAreNotCheckedStatically() =>
        // terminate is an attribute value template: the value is checked when the instruction runs (XTDE0030).
        Assert.Equal("XTDE0030", Body("<xsl:message terminate=\"{'banana'}\"/>"));

    [Fact]
    public void TunnelOnGlobalParameter_IsXTSE0020() =>
        Assert.Equal("XTSE0020", Decl("<xsl:param name=\"p\" tunnel=\"yes\"/><xsl:template match=\"/\"/>"));

    [Fact]
    public void XslAttributeOnLiteralResultElement_IsXTSE0805() =>
        Assert.Equal("XTSE0805", Body("<r xsl:bogus=\"1\"/>"));

    [Fact]
    public void ApplyTemplatesModeThatIsNotAToken_IsXTSE0020() =>
        Assert.Equal("XTSE0020", Body("<xsl:apply-templates mode=\"{1}\"/>"));

    // ------------------------------------------------------------------ content (XTSE0010, XTSE0120, XTSE0130, XTSE0170, XTSE0190, XTSE0260)

    [Fact]
    public void TextAtTopLevel_IsXTSE0120() =>
        Assert.Equal("XTSE0120", Decl("text<xsl:template match=\"/\"/>"));

    [Fact]
    public void WhitespaceTextAtTopLevelWithXmlSpacePreserve_IsIgnored() =>
        Assert.Equal("ok", T.Out($"<xsl:stylesheet version=\"2.0\" xmlns:xsl=\"{T.XslNs}\" xml:space=\"preserve\"> <xsl:template match=\"/\">ok</xsl:template> </xsl:stylesheet>"));

    [Fact]
    public void NoNamespaceTopLevelElement_IsXTSE0130() => Assert.Equal("XTSE0130", Decl("<data/>"));

    [Fact]
    public void InstructionAtTopLevel_IsXTSE0010() => Assert.Equal("XTSE0010", Decl("<xsl:value-of select=\"1\"/>"));

    [Fact]
    public void DeclarationInsideATemplate_IsXTSE0010() => Assert.Equal("XTSE0010", Body("<xsl:template match=\"x\"/>"));

    [Fact]
    public void IncludeInsideATemplate_IsXTSE0170() => Assert.Equal("XTSE0170", Body("<xsl:include href=\"x.xsl\"/>"));

    [Fact]
    public void ImportInsideATemplate_IsXTSE0190() => Assert.Equal("XTSE0190", Body("<xsl:import href=\"x.xsl\"/>"));

    [Fact]
    public void ParamAfterOtherContent_IsXTSE0010() =>
        Assert.Equal("XTSE0010", Decl("<xsl:template match=\"/\">x<xsl:param name=\"p\"/></xsl:template>"));

    [Fact]
    public void TextInAttributeSet_IsXTSE0010() =>
        Assert.Equal("XTSE0010", Decl("<xsl:attribute-set name=\"a\"><xsl:attribute name=\"x\">1</xsl:attribute>text</xsl:attribute-set>"));

    [Fact]
    public void NonAttributeInAttributeSet_IsXTSE0010() =>
        Assert.Equal("XTSE0010", Decl("<xsl:attribute-set name=\"a\"><xsl:comment/></xsl:attribute-set>"));

    [Fact]
    public void ChooseNeedsWhen_AndOtherwiseComesLast()
    {
        Assert.Equal("XTSE0010", Body("<xsl:choose><xsl:otherwise>x</xsl:otherwise></xsl:choose>"));
        Assert.Equal("XTSE0010", Body("<xsl:choose><xsl:otherwise>x</xsl:otherwise><xsl:when test=\"true()\">y</xsl:when></xsl:choose>"));
        Assert.Equal("XTSE0010", Body("<xsl:choose><xsl:when test=\"true()\">y</xsl:when>text</xsl:choose>"));
    }

    [Fact]
    public void WhenOutsideChoose_IsXTSE0010() => Assert.Equal("XTSE0010", Body("<xsl:when test=\"true()\"/>"));

    [Fact]
    public void ElementThatMustBeEmpty_IsXTSE0260() =>
        Assert.Equal("XTSE0260", Body("<xsl:copy-of select=\".\">content</xsl:copy-of>"));

    [Fact]
    public void WhitespaceInAnEmptyElementWithXmlSpacePreserve_IsXTSE0260() =>
        Assert.Equal("XTSE0260", Body("<xsl:copy-of select=\".\" xml:space=\"preserve\"> </xsl:copy-of>"));

    [Fact]
    public void ElementInXslText_IsXTSE0010() => Assert.Equal("XTSE0010", Body("<xsl:text><b/></xsl:text>"));

    [Fact]
    public void SortAfterContentInForEach_IsXTSE0010() =>
        Assert.Equal("XTSE0010", Body("<xsl:for-each select=\"/doc\">x<xsl:sort select=\".\"/></xsl:for-each>"));

    // ------------------------------------------------------------------ select versus content

    [Theory]
    [InlineData("<xsl:value-of select=\"1\">x</xsl:value-of>", "XTSE0870")]
    [InlineData("<xsl:value-of/>", "XTSE0870")]
    [InlineData("<xsl:attribute name=\"a\" select=\"1\">x</xsl:attribute>", "XTSE0840")]
    [InlineData("<xsl:processing-instruction name=\"p\" select=\"1\">x</xsl:processing-instruction>", "XTSE0880")]
    [InlineData("<xsl:comment select=\"1\">x</xsl:comment>", "XTSE0940")]
    [InlineData("<xsl:variable name=\"v\" select=\"1\">x</xsl:variable>", "XTSE0620")]
    [InlineData("<xsl:number value=\"1\" level=\"single\"/>", "XTSE0975")]
    [InlineData("<xsl:for-each-group select=\"/\" group-by=\"1\" group-adjacent=\"1\"/>", "XTSE1080")]
    [InlineData("<xsl:for-each-group select=\"/\"/>", "XTSE1080")]
    [InlineData("<xsl:for-each-group select=\"/\" group-starting-with=\"x\" collation=\"http://www.w3.org/2005/xpath-functions/collation/codepoint\"/>", "XTSE1090")]
    [InlineData("<xsl:analyze-string select=\"'a'\" regex=\"a\"><xsl:fallback/></xsl:analyze-string>", "XTSE1130")]
    [InlineData("<xsl:perform-sort select=\"1\">x</xsl:perform-sort>", "XTSE1040")]
    [InlineData("<xsl:for-each select=\"1\"><xsl:sort select=\".\">x</xsl:sort></xsl:for-each>", "XTSE1015")]
    [InlineData("<xsl:for-each select=\"1\"><xsl:sort select=\".\"/><xsl:sort select=\".\" stable=\"yes\"/></xsl:for-each>", "XTSE1017")]
    public void InstructionConstraint(string body, string expected) => Assert.Equal(expected, Body(body));

    [Fact]
    public void KeyNeedsExactlyOneOfUseAndContent()
    {
        Assert.Equal("XTSE1205", Decl("<xsl:key name=\"k\" match=\"a\"/>"));
        Assert.Equal("XTSE1205", Decl("<xsl:key name=\"k\" match=\"a\" use=\"1\">x</xsl:key>"));
    }

    // ------------------------------------------------------------------ names and duplicates

    [Fact]
    public void DuplicateTemplateParameter_IsXTSE0580() =>
        Assert.Equal("XTSE0580", Decl("<xsl:template name=\"t\"><xsl:param name=\"p\"/><xsl:param name=\"p\"/></xsl:template>"));

    [Fact]
    public void DuplicateWithParam_IsXTSE0670() =>
        Assert.Equal("XTSE0670", Body("<xsl:apply-templates><xsl:with-param name=\"p\" select=\"1\"/><xsl:with-param name=\"p\" select=\"2\"/></xsl:apply-templates>"));

    [Fact]
    public void ParameterNamesAreComparedByExpandedName() =>
        Assert.Equal("XTSE0580", T.Code(
            $"<xsl:stylesheet version=\"2.0\" xmlns:xsl=\"{T.XslNs}\" xmlns:a=\"urn:x\" xmlns:b=\"urn:x\">" +
            "<xsl:template name=\"t\"><xsl:param name=\"a:p\"/><xsl:param name=\"b:p\"/></xsl:template></xsl:stylesheet>"));

    [Theory]
    [InlineData("<xsl:variable name=\"xsl:v\" select=\"1\"/>")]
    [InlineData("<xsl:template name=\"fn:t\" xmlns:fn=\"http://www.w3.org/2005/xpath-functions\"/>")]
    [InlineData("<xsl:attribute-set name=\"xml:a\"/>")]
    [InlineData("<xsl:key name=\"xs:k\" match=\"a\" use=\"1\" xmlns:xs=\"http://www.w3.org/2001/XMLSchema\"/>")]
    public void ReservedNamespaceInName_IsXTSE0080(string declaration) => Assert.Equal("XTSE0080", Decl(declaration));

    [Fact]
    public void TemplateNamedInitialTemplate_IsAllowed() =>
        Assert.Null(Decl("<xsl:template name=\"xsl:initial-template\"/>"));

    [Theory]
    [InlineData("<xsl:template/>")]
    [InlineData("<xsl:template name=\"t\" mode=\"m\"/>")]
    [InlineData("<xsl:template name=\"t\" priority=\"1\"/>")]
    public void TemplateNeedsMatchOrName_XTSE0500(string declaration) => Assert.Equal("XTSE0500", Decl(declaration));

    [Fact]
    public void TemplatePriorityMustBeADecimal() =>
        Assert.Equal("XTSE0530", Decl("<xsl:template match=\"a\" priority=\"high\"/>"));

    [Theory]
    [InlineData("")]
    [InlineData("#all m")]
    [InlineData("m m")]
    [InlineData("#current")]
    [InlineData("1x")]
    public void InvalidModeList_IsXTSE0550(string mode) =>
        Assert.Equal("XTSE0550", Decl($"<xsl:template match=\"a\" mode=\"{mode}\"/>"));

    [Fact]
    public void FunctionNeedsAPrefixedName() =>
        Assert.Equal("XTSE0740", Decl("<xsl:function name=\"f\"/>"));

    // ------------------------------------------------------------------ version, collation, validation, schemas, namespaces

    [Fact]
    public void UnrecognizedDefaultCollation_IsXTSE0125() =>
        Assert.Equal("XTSE0125", T.Code(T.Sheet("<xsl:template match=\"/\"/>", "default-collation=\"urn:nowhere\"")));

    [Fact]
    public void FirstRecognizedCollationInTheListIsEnough() =>
        Assert.Null(T.Code(T.Sheet("<xsl:template match=\"/\"/>", "default-collation=\"urn:nowhere http://www.w3.org/2005/xpath-functions/collation/codepoint\"")));

    [Theory]
    [InlineData("<xsl:copy validation=\"preserve\"/>")]
    [InlineData("<xsl:element name=\"e\" type=\"xs:string\" xmlns:xs=\"http://www.w3.org/2001/XMLSchema\"/>")]
    [InlineData("<r xsl:validation=\"strict\"/>")]
    public void NonStripValidationOrType_IsXTSE1660(string body) => Assert.Equal("XTSE1660", Body(body));

    [Fact]
    public void ValidationStripIsAccepted() =>
        Assert.Equal("<r/>", T.Out(T.Body("<r xsl:validation=\"strip\"><xsl:copy-of select=\"()\" validation=\"strip\"/></r>")));

    [Fact]
    public void TypeAndValidationTogether_IsXTSE1505() =>
        Assert.Equal("XTSE1505", Body("<xsl:copy type=\"xs:string\" validation=\"strip\" xmlns:xs=\"http://www.w3.org/2001/XMLSchema\"/>"));

    [Fact]
    public void ImportSchema_IsXTSE1650() => Assert.Equal("XTSE1650", Decl("<xsl:import-schema namespace=\"urn:x\"/>"));

    [Fact]
    public void ConflictingInputTypeAnnotationsInTwoModules_IsXTSE0265()
    {
        var files = new Dictionary<string, string>
        {
            ["file:///test/part.xsl"] = T.Sheet("<xsl:template name=\"t\"/>", "input-type-annotations=\"preserve\""),
        };
        string main = T.Sheet("<xsl:include href=\"part.xsl\"/><xsl:template match=\"/\"/>", "input-type-annotations=\"strip\"");
        Assert.Equal("XTSE0265", T.Code(main, options: T.Resolver(files)));
    }

    [Fact]
    public void ExcludeResultPrefixes_UndeclaredPrefix_IsXTSE0808() =>
        Assert.Equal("XTSE0808", Body("<r xsl:exclude-result-prefixes=\"nope\"/>"));

    [Fact]
    public void ExcludeResultPrefixes_DefaultWithoutDefaultNamespace_IsXTSE0809() =>
        Assert.Equal("XTSE0809", Body("<r xsl:exclude-result-prefixes=\"#default\"/>"));

    [Fact]
    public void ExcludeResultPrefixes_RemovesTheNamespaceNode() =>
        Assert.Equal("<r/>", T.Out(T.Body("<r xmlns:u=\"urn:u\" xsl:exclude-result-prefixes=\"u\"/>")));

    [Fact]
    public void RequiredTemplateParameterNotSupplied_IsXTSE0690() =>
        Assert.Equal("XTSE0690", Decl(
            "<xsl:template match=\"/\"><xsl:call-template name=\"n\"/></xsl:template><xsl:template name=\"n\"><xsl:param name=\"p\" required=\"yes\"/>x</xsl:template>"));

    [Fact]
    public void RequiredTemplateParameterSupplied_IsFine() =>
        Assert.Equal("x", T.Out(T.Sheet(
            "<xsl:template match=\"/\"><xsl:call-template name=\"n\"><xsl:with-param name=\"p\" select=\"1\"/></xsl:call-template></xsl:template>" +
            "<xsl:template name=\"n\"><xsl:param name=\"p\" required=\"yes\"/>x</xsl:template>")));

    [Fact]
    public void UnmatchedRightCurlyInAttributeValueTemplate_IsXTSE0370() =>
        Assert.Equal("XTSE0370", Body("<r a=\"x}\"/>"));

    [Fact]
    public void AttributeValueTemplateExpressionMayContainCommentsWithCurlyBrackets() =>
        Assert.Equal("<r a=\"x1 2y\"/>", T.Out(T.Body("<r a=\"x{(1, (: a } comment { :) 2)}y\"/>")));

    [Fact]
    public void WhitespaceBeforeParamIsStrippedEvenWithXmlSpacePreserve() =>
        Assert.Equal("[p]", T.Out(T.Sheet(
            "<xsl:template match=\"/\" xml:space=\"preserve\">\n  <xsl:param name=\"p\" select=\"'p'\"/>\n  <xsl:param name=\"q\" select=\"'q'\"/>[<xsl:value-of select=\"$p\"/>]</xsl:template>")));

    [Fact]
    public void RequiredParameterWithSelect_IsXTSE0010() =>
        Assert.Equal("XTSE0010", Decl("<xsl:template name=\"t\"><xsl:param name=\"p\" select=\"1\" required=\"yes\"/></xsl:template>"));

    [Fact]
    public void DefaultValidationStrict_IsXTSE1660() =>
        Assert.Equal("XTSE1660", T.Code(T.Sheet("<xsl:template match=\"/\"/>", "default-validation=\"strict\"")));

    [Fact]
    public void KeyWithTemplateInside_IsXTSE0010() =>
        Assert.Equal("XTSE0010", Decl("<xsl:key name=\"k\" match=\"a\" use=\".\"><xsl:template match=\"/\"/></xsl:key>"));

    [Theory]
    [InlineData("<xsl:message terminate=\"NO\"/>")]
    [InlineData("<xsl:for-each select=\"1\"><xsl:sort select=\".\" order=\"up\"/></xsl:for-each>")]
    public void ConstantValueTemplateWithAnInvalidValue_IsXTSE0020(string body) => Assert.Equal("XTSE0020", Body(body));

    [Theory]
    [InlineData("<xsl:decimal-format decimal-separator=\"ab\"/>", "XTSE0020")]
    [InlineData("<xsl:decimal-format name=\"a::b\"/>", "XTSE0020")]
    [InlineData("<xsl:decimal-format zero-digit=\"2\"/>", "XTSE1295")]
    [InlineData("<xsl:decimal-format zero-digit=\"0\" digit=\"0\"/>", "XTSE1300")]
    [InlineData("<xsl:key name=\"k\" match=\"a\" use=\"1\" collation=\"urn:unknown\"/>", "XTSE1210")]
    public void DeclarationAttributeValues(string declaration, string expected) => Assert.Equal(expected, Decl(declaration));

    [Theory]
    [InlineData("<xsl:template match=\"*[current-group()]\"/>", "XTSE1060")]
    [InlineData("<xsl:template match=\"*[current-grouping-key() = 1]\"/>", "XTSE1070")]
    public void GroupFunctionsInPatterns(string declaration, string expected) => Assert.Equal(expected, Decl(declaration));

    [Fact]
    public void GroupFunctionNameInAStringLiteralOfAPatternIsFine() =>
        Assert.Null(Decl("<xsl:template match=\"*[@a = 'current-group()']\"/>"));

    // ------------------------------------------------------------------ errors inside excluded or ignored places are not reported

    [Fact]
    public void ErrorsInsideUseWhenFalseElementsAreNotReported() =>
        Assert.Null(Decl("<xsl:template match=\"/\" use-when=\"false()\" bogus=\"1\"><xsl:value-of/></xsl:template>"));
}
