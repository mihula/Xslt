using Xslt.XPath.Xdm;
using Xslt.XPath;

namespace Xslt.Transform.Tests.Serialization;

public class SerializationTests
{
    private const string Decl = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>";

    /// <summary>Serializes the result of a stylesheet with the given xsl:output declarations and template body.</summary>
    private static string Ser(string outputs, string body, string attrs = "") =>
        T.Run(T.Sheet(outputs + $"<xsl:template match=\"/\">{body}</xsl:template>", attrs)).Serialize();

    private static string? SerCode(string outputs, string body)
    {
        try { Ser(outputs, body); return null; }
        catch (XPathErrorException e) { return e.ErrorCode; }
    }

    [Fact]
    public void PublicSerializationParameters_AreTheOneLibraryType_AndBridgeBothWays()
    {
        var r = T.Run(T.Sheet("<xsl:output indent=\"yes\" omit-xml-declaration=\"yes\"/><xsl:template match=\"/\"><a><b/></a></xsl:template>"));
        Xslt.XPath.Serialization31.SerializationParameters p = r.Serialization;   // effective values of xsl:output, a new object per call
        Assert.True(p.Indent);
        Assert.True(p.OmitXmlDeclaration);
        Assert.NotSame(p, r.Serialization);
        p.Indent = false;
        Assert.Equal("<a><b/></a>", r.Serialize(p));
        Assert.Equal("<a>\n  <b/>\n</a>", r.Serialize());   // the result itself is unchanged
        Assert.Equal(Decl + "<a><b/></a>", r.Serialize(new Xslt.XPath.Serialization31.SerializationParameters { OmitXmlDeclaration = false }));
    }

    // ---------------------------------------------------------------- output definitions

    [Fact]
    public void Output_DeclarationsOfOneDefinitionAreMergedAcrossAttributes() =>
        Assert.Equal("<a/>", Ser("<xsl:output omit-xml-declaration=\"yes\"/><xsl:output method=\"xml\"/>", "<a/>"));

    [Fact]
    public void Output_HigherImportPrecedenceWinsWithoutConflict()
    {
        var files = new Dictionary<string, string>
        {
            ["file:///test/imp.xsl"] = T.Sheet("<xsl:output omit-xml-declaration=\"no\" indent=\"yes\"/>"),
        };
        var xsl = T.Sheet("<xsl:import href=\"imp.xsl\"/><xsl:output omit-xml-declaration=\"yes\"/><xsl:template match=\"/\"><a><b/></a></xsl:template>");
        var r = T.Run(xsl, options: T.Resolver(files));
        Assert.True(r.Serialization.OmitXmlDeclaration);
        Assert.True(r.Serialization.Indent);
        Assert.Equal("<a>\n  <b/>\n</a>", r.Serialize());
    }

    [Fact]
    public void Output_ConflictInTheSameDefinitionIsXTSE1560() =>
        Assert.Equal("XTSE1560", SerCode("<xsl:output indent=\"yes\"/><xsl:output indent=\"no\"/>", "<a/>"));

    [Fact]
    public void Output_SameValueTwiceIsNoConflict() =>
        Assert.Null(SerCode("<xsl:output indent=\"yes\"/><xsl:output indent=\"yes\"/>", "<a/>"));

    [Fact]
    public void Output_CdataSectionElementsAreUnitedAcrossDeclarations() =>
        Assert.Equal(Decl + "<r><a><![CDATA[x]]></a><b><![CDATA[y]]></b></r>",
            Ser("<xsl:output cdata-section-elements=\"a\"/><xsl:output cdata-section-elements=\"b\"/>", "<r><a>x</a><b>y</b></r>"));

    [Fact]
    public void Output_UnknownUnprefixedMethodIsXTSE1570() =>
        Assert.Equal("XTSE1570", SerCode("<xsl:output method=\"yaml\"/>", "<a/>"));

    [Theory]
    [InlineData("indent", "true")]
    [InlineData("omit-xml-declaration", "1")]
    [InlineData("standalone", "true")]
    [InlineData("byte-order-mark", "Yes")]
    [InlineData("escape-uri-attributes", "true")]
    [InlineData("include-content-type", "true")]
    public void Output_NonYesNoValuesAreXTSE0020(string attribute, string value)
    {
        // XSLT 2.0 rule: only yes and no. (XSLT 3.0 mode also accepts true, false, 1 and 0, except for standalone and byte-order-mark's case.)
        var v20 = new XsltCompilerOptions { ProcessorVersion = XsltProcessorVersion.Xslt20 };
        Assert.Equal("XTSE0020", T.Code(T.Body("<a/>").Replace("<xsl:template", $"<xsl:output {attribute}=\"{value}\"/><xsl:template"), options: v20));
    }

    [Fact]
    public void Output_InvalidPublicIdentifierIsXTSE0020() =>
        Assert.Equal("XTSE0020", SerCode("<xsl:output doctype-public=\"a~b\"/>", "<a/>"));

    [Fact]
    public void Output_ParametersKeepTheirExplicitStatus()
    {
        var r = T.Run(T.Sheet("<xsl:output indent=\"no\"/><xsl:template match=\"/\"><a/></xsl:template>"));
        Assert.Equal(false, r.Output.IndentRaw);
        Assert.Null(r.Output.MethodRaw);
        Assert.Equal("xml", r.Serialization.Method);
    }

    // ---------------------------------------------------------------- method detection

    [Fact]
    public void Method_HtmlElementInNoNamespaceSelectsHtml() =>
        Assert.Equal("<HTML><BODY><BR><P></P></BODY></HTML>", Ser("<xsl:output omit-xml-declaration=\"yes\" include-content-type=\"no\"/>", "<HTML><BODY><BR/><P/></BODY></HTML>"));

    [Fact]
    public void Method_XhtmlNamespaceSelectsXhtml() =>
        Assert.Equal(Decl + "<html xmlns=\"http://www.w3.org/1999/xhtml\"><br /><p></p></html>",
            Ser("<xsl:output include-content-type=\"no\"/>", "<html xmlns=\"http://www.w3.org/1999/xhtml\"><br/><p/></html>"));

    [Fact]
    public void Method_Version10StylesheetDoesNotDetectXhtml() =>
        Assert.Equal(Decl + "<html xmlns=\"http://www.w3.org/1999/xhtml\"><br/></html>",
            T.Run("<xsl:stylesheet version=\"1.0\" xmlns:xsl=\"" + T.XslNs + "\"><xsl:template match=\"/\"><html xmlns=\"http://www.w3.org/1999/xhtml\"><br/></html></xsl:template></xsl:stylesheet>").Serialize());

    [Fact]
    public void Method_ExplicitXmlWinsOverHtmlRoot() =>
        Assert.Equal(Decl + "<html><br/></html>", Ser("<xsl:output method=\"xml\"/>", "<html><br/></html>"));

    // ---------------------------------------------------------------- xml method

    [Fact]
    public void Xml_StandaloneAndVersionInDeclaration() =>
        Assert.Equal("<?xml version=\"1.1\" encoding=\"UTF-8\" standalone=\"yes\"?><a/>", Ser("<xsl:output version=\"1.1\" standalone=\"yes\"/>", "<a/>"));

    [Fact]
    public void Xml_DoctypeSystemAndPublic()
    {
        Assert.Equal(Decl + "<!DOCTYPE a SYSTEM \"a.dtd\"><a/>", Ser("<xsl:output doctype-system=\"a.dtd\"/>", "<a/>"));
        Assert.Equal(Decl + "<!DOCTYPE a PUBLIC \"-//X//Y\" \"a.dtd\"><a/>", Ser("<xsl:output doctype-system=\"a.dtd\" doctype-public=\"-//X//Y\"/>", "<a/>"));
        Assert.Equal(Decl + "<a/>", Ser("<xsl:output doctype-public=\"-//X//Y\"/>", "<a/>"));
    }

    [Fact]
    public void Xml_DoctypeLiteralUsesTheOtherQuoteWhenNeeded() =>
        Assert.Equal(Decl + "<!DOCTYPE a PUBLIC \"ABC'DEF\" 'ABC\"DEF'><a/>", Ser("<xsl:output doctype-public=\"ABC'DEF\" doctype-system='ABC\"DEF'/>", "<a/>"));

    [Fact]
    public void Xml_DoctypeFollowsLeadingCommentsAndPis() =>
        Assert.Equal(Decl + "<!--c--><?p d?><!DOCTYPE a SYSTEM \"a.dtd\"><a/>",
            Ser("<xsl:output doctype-system=\"a.dtd\"/>", "<xsl:comment>c</xsl:comment><xsl:processing-instruction name=\"p\">d</xsl:processing-instruction><a/>"));

    [Fact]
    public void Xml_CdataSectionElementsAndEndMarkerSplit() =>
        Assert.Equal("<a><![CDATA[x]]]]><![CDATA[>y]]></a>", Ser("<xsl:output omit-xml-declaration=\"yes\" cdata-section-elements=\"a\"/>", "<a>x]]&gt;y</a>"));

    [Fact]
    public void Xml_CdataIsOnlyForTextChildren() =>
        Assert.Equal("<a><![CDATA[x]]><b>y</b></a>", Ser("<xsl:output omit-xml-declaration=\"yes\" cdata-section-elements=\"a\"/>", "<a>x<b>y</b></a>"));

    [Fact]
    public void Xml_UnrepresentableCharactersBecomeCharacterReferences()
    {
        Assert.Equal("<?xml version=\"1.0\" encoding=\"us-ascii\"?><a x=\"&#xE9;\">&#xE9;</a>",
            Ser("<xsl:output encoding=\"us-ascii\"/>", "<a x=\"&#xE9;\">&#xE9;</a>"));
        Assert.Equal("<a>é</a>", Ser("<xsl:output omit-xml-declaration=\"yes\" encoding=\"iso-8859-1\"/>", "<a>&#xE9;</a>"));
        Assert.Equal("<a>&#x20AC;</a>", Ser("<xsl:output omit-xml-declaration=\"yes\" encoding=\"iso-8859-1\"/>", "<a>&#x20AC;</a>"));
    }

    [Fact]
    public void Xml_UnrepresentableCharacterInCdataEndsTheSection() =>
        Assert.Equal("<a><![CDATA[x ]]>&#xAA;<![CDATA[ y]]></a>",
            Ser("<xsl:output omit-xml-declaration=\"yes\" encoding=\"us-ascii\" cdata-section-elements=\"a\"/>", "<a>x &#xAA; y</a>"));

    [Fact]
    public void Xml_UnrepresentableCharacterInACommentIsSERE0008() =>
        Assert.Equal("SERE0008", SerCode("<xsl:output encoding=\"us-ascii\"/>", "<a><xsl:comment>&#xE9;</xsl:comment></a>"));

    [Fact]
    public void Xml_ByteOrderMarkIsALeadingFeff()
    {
        Assert.Equal("﻿<a/>", Ser("<xsl:output omit-xml-declaration=\"yes\" byte-order-mark=\"yes\"/>", "<a/>"));
        Assert.Equal("<a/>", Ser("<xsl:output omit-xml-declaration=\"yes\" byte-order-mark=\"no\"/>", "<a/>"));
    }

    [Fact]
    public void Xml_EscapingOfSpecialCharacters() =>
        Assert.Equal("<a t=\"&lt;&amp;&gt;&quot;&#x9;&#xA;&#xD;\">&lt;&amp;&gt;&#xD;\"</a>",
            Ser("<xsl:output omit-xml-declaration=\"yes\"/>", "<a t=\"&lt;&amp;&gt;&quot;&#9;&#10;&#13;\">&lt;&amp;&gt;&#13;\"</a>"));

    [Fact]
    public void Xml_ControlCharactersAreEscaped() =>
        Assert.Equal("<a>&#x85;&#x9F;</a>", Ser("<xsl:output omit-xml-declaration=\"yes\"/>", "<a>&#x85;&#x9F;</a>"));

    [Fact]
    public void Xml_IndentSeparatesElementsButKeepsMixedContent() =>
        Assert.Equal("<a>\n  <b>t</b>\n  <c>x<d/>y</c>\n  <!--k-->\n</a>",
            Ser("<xsl:output omit-xml-declaration=\"yes\" indent=\"yes\"/>", "<a><b>t</b><c>x<d/>y</c><xsl:comment>k</xsl:comment></a>"));

    [Fact]
    public void Xml_IndentPutsTheDeclarationOnItsOwnLine() =>
        Assert.Equal(Decl + "\n<a>\n  <b/>\n</a>", Ser("<xsl:output indent=\"yes\"/>", "<a><b/></a>"));

    [Fact]
    public void Xml_EmptyResultStillHasADeclaration() =>
        Assert.Equal(Decl, Ser("", ""));

    [Theory]
    [InlineData("<xsl:output standalone=\"yes\"/>", "<a/><b/>", "SEPM0004")]
    [InlineData("<xsl:output doctype-system=\"x.dtd\"/>", "<a/><b/>", "SEPM0004")]
    [InlineData("<xsl:output standalone=\"yes\"/>", "text<a/>", "SEPM0004")]
    [InlineData("<xsl:output omit-xml-declaration=\"yes\" standalone=\"no\"/>", "<a/>", "SEPM0009")]
    [InlineData("<xsl:output omit-xml-declaration=\"yes\" version=\"1.1\" doctype-system=\"x\"/>", "<a/>", "SEPM0009")]
    [InlineData("<xsl:output undeclare-prefixes=\"yes\"/>", "<a/>", "SEPM0010")]
    [InlineData("<xsl:output encoding=\"nonsense-1\"/>", "<a/>", "SESU0007")]
    [InlineData("<xsl:output method=\"text\" encoding=\"nonsense-1\"/>", "<a/>", "SESU0007")]
    [InlineData("<xsl:output normalization-form=\"ABC\"/>", "<a/>", "SESU0011")]
    [InlineData("<xsl:output method=\"html\" normalization-form=\"ABC\"/>", "<a/>", "SESU0011")]
    [InlineData("<xsl:output method=\"html\" version=\"0.0\"/>", "<a/>", "SESU0013")]
    [InlineData("<xsl:output version=\"3.0\"/>", "<a/>", "SESU0013")]
    [InlineData("<xsl:output method=\"html\"/>", "<a>&#x9F;</a>", "SERE0014")]
    [InlineData("<xsl:output method=\"html\"/>", "<a><xsl:processing-instruction name=\"p\">&gt;</xsl:processing-instruction></a>", "SERE0015")]
    [InlineData("<xsl:output normalization-form=\"fully-normalized\"/>", "<a>&#x301;x</a>", "SERE0012")]
    [InlineData("<xsl:output method=\"text\" encoding=\"us-ascii\"/>", "&#xE9;", "SERE0008")]
    public void SerializationErrors(string outputs, string body, string code) => Assert.Equal(code, SerCode(outputs, body));

    [Fact]
    public void SerializationErrorsSurfaceOnlyWhenTheResultIsSerialized()
    {
        var r = T.Run(T.Sheet("<xsl:output encoding=\"nonsense-1\"/><xsl:template match=\"/\"><a/></xsl:template>"));
        Assert.NotNull(r.Root);
        Assert.Equal("SESU0007", Assert.Throws<XsltDynamicException>(() => r.Serialize()).ErrorCode);
    }

    [Fact]
    public void Normalization_AppliesToTextAndAttributes()
    {
        Assert.Equal("<a x=\"é\">é</a>", Ser("<xsl:output omit-xml-declaration=\"yes\" normalization-form=\"NFC\"/>", "<a x=\"e&#x301;\">e&#x301;</a>"));
        Assert.Equal("<a>é</a>", Ser("<xsl:output omit-xml-declaration=\"yes\" normalization-form=\"NFD\"/>", "<a>&#xE9;</a>"));
        Assert.Equal("<a>e&#x301;</a>", Ser("<xsl:output omit-xml-declaration=\"yes\" normalization-form=\"NFD\" encoding=\"us-ascii\"/>", "<a>&#xE9;</a>"));
    }

    // ---------------------------------------------------------------- text method

    [Fact]
    public void Text_IgnoresMarkupAndEscaping() =>
        Assert.Equal("a<b&c", Ser("<xsl:output method=\"text\"/>", "<x>a&lt;<y>b</y>&amp;c<!--c--></x>"));

    // ---------------------------------------------------------------- html method

    private const string Html = "<xsl:output method=\"html\" include-content-type=\"no\"/>";

    [Fact]
    public void Html_VoidElementsHaveNoEndTagOthersAreExpanded() =>
        Assert.Equal("<div><br><hr><img src=\"x\"><p></p><span></span></div>", Ser(Html, "<div><br/><hr/><img src=\"x\"/><p/><span/></div>"));

    [Fact]
    public void Html_BooleanAttributesAreMinimized() =>
        Assert.Equal("<div><input type=\"checkbox\" checked><option SELECTED></option><input checked=\"no\"></div>",
            Ser(Html, "<div><input type=\"checkbox\" checked=\"checked\"/><option SELECTED=\"selected\"/><input checked=\"no\"/></div>"));

    [Fact]
    public void Html_ScriptAndStyleContentIsNotEscaped() =>
        Assert.Equal("<script>if (a < b && c > d) {}</script><style>a > b {}</style><p>&lt;&amp;&gt;</p>",
            Ser(Html, "<script>if (a &lt; b &amp;&amp; c &gt; d) {}</script><style>a &gt; b {}</style><p>&lt;&amp;&gt;</p>"));

    [Fact]
    public void Html_AttributeValuesEscapeAmpersandBeforeBraceNever()
    {
        Assert.Equal("<a title=\"x &amp; y &quot;q&quot; &{z} < >\"></a>", Ser(Html, "<a title=\"x &amp; y &quot;q&quot; &amp;{{z}} &lt; &gt;\"/>"));
    }

    [Fact]
    public void Html_MetaContentTypeIsInsertedAfterHeadStart()
    {
        Assert.Equal("<html><head><meta http-equiv=\"Content-Type\" content=\"text/html; charset=UTF-8\"><title>t</title></head></html>",
            Ser("<xsl:output method=\"html\"/>", "<html><head><title>t</title></head></html>"));
        Assert.Equal("<html><head><meta http-equiv=\"Content-Type\" content=\"text/plain; charset=iso-8859-1\"><title>t</title></head></html>",
            Ser("<xsl:output method=\"html\" media-type=\"text/plain\" encoding=\"iso-8859-1\"/>", "<html><head><title>t</title></head></html>"));
    }

    [Fact]
    public void Html_AnExistingContentTypeMetaIsReplaced() =>
        Assert.Equal("<head><meta http-equiv=\"Content-Type\" content=\"text/html; charset=UTF-8\"><title>t</title></head>",
            Ser("<xsl:output method=\"html\"/>", "<head><meta http-equiv=\"content-type\" content=\"x\"/><title>t</title></head>"));

    [Fact]
    public void Html_IncludeContentTypeNoSuppressesTheMeta() =>
        Assert.Equal("<head><title>t</title></head>", Ser(Html, "<head><title>t</title></head>"));

    [Fact]
    public void Html_DoctypeFromPublicAndSystem()
    {
        Assert.Equal("<!DOCTYPE HTML PUBLIC \"-//W3C//DTD HTML 4.01//EN\" \"http://www.w3.org/TR/html4/strict.dtd\"><html></html>",
            Ser("<xsl:output method=\"html\" doctype-public=\"-//W3C//DTD HTML 4.01//EN\" doctype-system=\"http://www.w3.org/TR/html4/strict.dtd\"/>", "<html/>"));
        Assert.Equal("<!DOCTYPE HTML SYSTEM \"a.dtd\"><html></html>", Ser("<xsl:output method=\"html\" doctype-system=\"a.dtd\"/>", "<html/>"));
    }

    [Fact]
    public void Html_UriAttributesAreEscaped()
    {
        Assert.Equal("<a href=\"http://x/%C3%A5 b?q=1\"></a>", Ser(Html, "<a href=\"http://x/&#xE5; b?q=1\"/>"));
        Assert.Equal("<a href=\"http://x/å\"></a>", Ser("<xsl:output method=\"html\" include-content-type=\"no\" escape-uri-attributes=\"no\"/>", "<a href=\"http://x/&#xE5;\"/>"));
        Assert.Equal("<a title=\"å\"></a>", Ser(Html, "<a title=\"&#xE5;\"/>"));
    }

    [Fact]
    public void Html_UriEscapingNormalizesToNfcFirst() =>
        Assert.Equal("<a href=\"%C3%A5\"></a>", Ser(Html, "<a href=\"a&#x30A;\"/>"));

    [Fact]
    public void Html_UnrepresentableCharactersUseNumericReferences() =>
        Assert.Equal("<p>&#8364;</p>", Ser("<xsl:output method=\"html\" encoding=\"us-ascii\" include-content-type=\"no\"/>", "<p>&#x20AC;</p>"));

    [Fact]
    public void Html_ProcessingInstructionEndsWithGreaterThan() =>
        Assert.Equal("<?php echo 1 ><p></p>", Ser(Html, "<xsl:processing-instruction name=\"php\">echo 1 </xsl:processing-instruction><p/>"));

    // ---------------------------------------------------------------- xhtml method

    private const string Xhtml = "<xsl:output method=\"xhtml\" omit-xml-declaration=\"yes\" include-content-type=\"no\"/>";

    [Fact]
    public void Xhtml_EmptyElementsFollowTheHtmlCompatibilityRules() =>
        Assert.Equal("<html xmlns=\"http://www.w3.org/1999/xhtml\"><br /><p></p><frame /><x:y xmlns:x=\"urn:x\"/></html>",
            Ser(Xhtml, "<html xmlns=\"http://www.w3.org/1999/xhtml\"><br/><p/><frame/><x:y xmlns:x=\"urn:x\"/></html>"));

    [Fact]
    public void Xhtml_MetaContentTypeIsInserted() =>
        Assert.Equal("<html xmlns=\"http://www.w3.org/1999/xhtml\"><head><meta http-equiv=\"Content-Type\" content=\"text/html; charset=UTF-8\" /></head></html>",
            Ser("<xsl:output method=\"xhtml\" omit-xml-declaration=\"yes\"/>", "<html xmlns=\"http://www.w3.org/1999/xhtml\"><head/></html>"));

    [Fact]
    public void Xhtml_QuoteInAttributeIsANumericReference() =>
        Assert.Equal("<p xmlns=\"http://www.w3.org/1999/xhtml\" title=\"a&#34;b\"></p>", Ser(Xhtml, "<p xmlns=\"http://www.w3.org/1999/xhtml\" title=\"a&quot;b\"/>"));

    // ---------------------------------------------------------------- character maps

    [Fact]
    public void CharacterMap_ReplacesCharactersInTextAndAttributesVerbatim() =>
        Assert.Equal("<a t=\"1<2\">1<2 &</a>",
            Ser("<xsl:output omit-xml-declaration=\"yes\" use-character-maps=\"m\"/><xsl:character-map name=\"m\"><xsl:output-character character=\"#\" string=\"&lt;\"/><xsl:output-character character=\"+\" string=\"&amp;\"/></xsl:character-map>",
                "<a t=\"1#2\">1#2 +</a>"));

    [Fact]
    public void CharacterMap_MappedAttributeValueIsNotEscaped() =>
        Assert.Equal("<a t=\"1<2\"/>",
            Ser("<xsl:output omit-xml-declaration=\"yes\" use-character-maps=\"m\"/><xsl:character-map name=\"m\"><xsl:output-character character=\"#\" string=\"&lt;\"/></xsl:character-map>", "<a t=\"1#2\"/>"));

    [Fact]
    public void CharacterMap_ReferencedMapsCombineAndLaterWins() =>
        Assert.Equal("<a>XbZ</a>",
            Ser("<xsl:output omit-xml-declaration=\"yes\" use-character-maps=\"top\"/>" +
                "<xsl:character-map name=\"base\"><xsl:output-character character=\"a\" string=\"X\"/><xsl:output-character character=\"c\" string=\"Y\"/></xsl:character-map>" +
                "<xsl:character-map name=\"top\" use-character-maps=\"base\"><xsl:output-character character=\"c\" string=\"Z\"/></xsl:character-map>", "<a>abc</a>"));

    [Fact]
    public void CharacterMap_DoesNotApplyToCdataOrDisabledEscapingText() =>
        Assert.Equal("<a><![CDATA[#]]></a><b>#</b><c>A</c>",
            Ser("<xsl:output omit-xml-declaration=\"yes\" cdata-section-elements=\"a\" use-character-maps=\"m\"/><xsl:character-map name=\"m\"><xsl:output-character character=\"#\" string=\"A\"/></xsl:character-map>",
                "<a>#</a><b><xsl:text disable-output-escaping=\"yes\">#</xsl:text></b><c>#</c>"));

    [Fact]
    public void CharacterMap_AppliesBeforeNormalization() =>
        Assert.Equal("<a>#ç#ç</a>",
            Ser("<xsl:output omit-xml-declaration=\"yes\" normalization-form=\"NFD\" use-character-maps=\"m\"/><xsl:character-map name=\"m\"><xsl:output-character character=\"c\" string=\"#ç#\"/></xsl:character-map>",
                "<a>cç</a>"));

    [Fact]
    public void CharacterMap_InHtmlTheMapDoesNotApplyToEscapedUriAttributes() =>
        Assert.Equal("<a href=\"z.html\">[Z]</a>",
            Ser("<xsl:output method=\"html\" include-content-type=\"no\" use-character-maps=\"m\"/><xsl:character-map name=\"m\"><xsl:output-character character=\"z\" string=\"[Z]\"/></xsl:character-map>",
                "<a href=\"z.html\">z</a>"));

    [Fact]
    public void CharacterMap_HigherPrecedenceDeclarationWins()
    {
        var files = new Dictionary<string, string>
        {
            ["file:///test/imp.xsl"] = T.Sheet("<xsl:character-map name=\"m\"><xsl:output-character character=\"a\" string=\"imported\"/></xsl:character-map>"),
        };
        var xsl = T.Sheet("<xsl:import href=\"imp.xsl\"/><xsl:output omit-xml-declaration=\"yes\" use-character-maps=\"m\"/>" +
                          "<xsl:character-map name=\"m\"><xsl:output-character character=\"a\" string=\"main\"/></xsl:character-map><xsl:template match=\"/\"><x>a</x></xsl:template>");
        Assert.Equal("<x>main</x>", T.Run(xsl, options: T.Resolver(files)).Serialize());
    }

    [Theory]
    [InlineData("<xsl:character-map name=\"m\"/><xsl:character-map name=\"m\"/>", "XTSE1580")]
    [InlineData("<xsl:output use-character-maps=\"nope\"/>", "XTSE1590")]
    [InlineData("<xsl:character-map name=\"m\" use-character-maps=\"nope\"/>", "XTSE1590")]
    [InlineData("<xsl:character-map name=\"m\" use-character-maps=\"m\"/>", "XTSE1600")]
    [InlineData("<xsl:character-map name=\"m\" use-character-maps=\"n\"/><xsl:character-map name=\"n\" use-character-maps=\"m\"/>", "XTSE1600")]
    [InlineData("<xsl:character-map name=\"m\"><xsl:output-character character=\"ab\" string=\"x\"/></xsl:character-map>", "XTSE0020")]
    public void CharacterMap_StaticErrors(string declarations, string code) => Assert.Equal(code, SerCode(declarations, "<a/>"));

    [Fact]
    public void CharacterMap_SameMapReferencedTwiceIsFine() =>
        Assert.Null(SerCode("<xsl:output use-character-maps=\"m m\"/><xsl:character-map name=\"m\"/>", "<a/>"));

    // ---------------------------------------------------------------- disable-output-escaping

    [Fact]
    public void DisableOutputEscaping_TextAndValueOfAreWrittenRaw() =>
        Assert.Equal("<a><b/>&amp; <c></c></a>",
            Ser("<xsl:output omit-xml-declaration=\"yes\"/>", "<a><xsl:text disable-output-escaping=\"yes\">&lt;b/></xsl:text><xsl:value-of select=\"'&amp;amp; '\" disable-output-escaping=\"yes\"/><xsl:text disable-output-escaping=\"yes\">&lt;c>&lt;/c></xsl:text></a>"));

    [Fact]
    public void DisableOutputEscaping_IsIgnoredInTemporaryTrees() =>
        Assert.Equal("<a>&lt;b/&gt;</a>",
            Ser("<xsl:output omit-xml-declaration=\"yes\"/>", "<xsl:variable name=\"v\"><xsl:text disable-output-escaping=\"yes\">&lt;b/></xsl:text></xsl:variable><a><xsl:value-of select=\"$v\"/></a>"));

    [Fact]
    public void DisableOutputEscaping_BreaksOutOfCdataAndIsIgnoredByTextMethod()
    {
        Assert.Equal("<t><![CDATA[a ]]><hr/><![CDATA[ b]]></t>",
            Ser("<xsl:output omit-xml-declaration=\"yes\" cdata-section-elements=\"t\"/>", "<t>a <xsl:text disable-output-escaping=\"yes\">&lt;hr/></xsl:text> b</t>"));
        Assert.Equal("a<b", Ser("<xsl:output method=\"text\"/>", "<xsl:text disable-output-escaping=\"yes\">a&lt;b</xsl:text>"));
    }

    [Fact]
    public void DisableOutputEscaping_InHtmlAndWithUnrepresentableCharacters()
    {
        Assert.Equal("<p>&nbsp;</p>", Ser(Html, "<p><xsl:text disable-output-escaping=\"yes\">&amp;nbsp;</xsl:text></p>"));
        Assert.Equal("<p>&#8364;</p>", Ser("<xsl:output method=\"html\" encoding=\"us-ascii\" include-content-type=\"no\"/>", "<p><xsl:text disable-output-escaping=\"yes\">&#x20AC;</xsl:text></p>"));
    }

    // ---------------------------------------------------------------- literal result element prefixes

    [Fact]
    public void LiteralResultElement_KeepsTheWrittenPrefixWhenSeveralPrefixesShareAUri()
    {
        string text = T.Run(T.Sheet("<xsl:output omit-xml-declaration=\"yes\"/><xsl:template match=\"/\"><r><one:h/><my:h/></r></xsl:template>", "xmlns:my=\"urn:x\" xmlns:one=\"urn:x\"")).Serialize();
        Assert.Contains("<one:h/>", text);
        Assert.Contains("<my:h/>", text);
    }
}
