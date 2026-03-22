using System.Globalization;
using System.Xml.Linq;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;
using XsltRunner;

namespace XsltRunner.Tests;

public class EmbeddedStylesheetTests
{
    private static byte[] Bytes(string s) => System.Text.Encoding.UTF8.GetBytes(s);

    [Fact]
    public void FindsTheFragmentOfTheXmlStylesheetPi() =>
        Assert.Equal("style1", EmbeddedStylesheet.FindFragment(Bytes("<?xml version=\"1.0\"?>\n<?xml-stylesheet type=\"text/xsl\" href=\"#style1\"?>\n<doc/>")));

    [Fact]
    public void AcceptsSingleQuotesAndNoType() =>
        Assert.Equal("s", EmbeddedStylesheet.FindFragment(Bytes("<?xml-stylesheet href='#s'?><doc/>")));

    [Fact]
    public void IgnoresCssExternalAndLaterProcessingInstructions()
    {
        Assert.Null(EmbeddedStylesheet.FindFragment(Bytes("<?xml-stylesheet type=\"text/css\" href=\"#s\"?><doc/>")));
        Assert.Null(EmbeddedStylesheet.FindFragment(Bytes("<?xml-stylesheet type=\"text/xsl\" href=\"other.xsl\"?><doc/>")));
        Assert.Null(EmbeddedStylesheet.FindFragment(Bytes("<doc><?xml-stylesheet type=\"text/xsl\" href=\"#s\"?></doc>")));
        Assert.Null(EmbeddedStylesheet.FindFragment(Bytes("not xml")));
    }

    [Fact]
    public void ReadsThePiBeforeADoctypeWithInternalSubset() =>
        Assert.Equal("a", EmbeddedStylesheet.FindFragment(Bytes("<?xml-stylesheet type=\"text/xsl\" href=\"#a\"?><!DOCTYPE doc [<!ELEMENT doc ANY>]><doc/>")));
}

/// <summary>The environment handling of the executor: embedded stylesheets, collections, source selects, resources.</summary>
public class EnvironmentTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("xr-env").FullName;

    public void Dispose() => Directory.Delete(_dir, true);

    private sealed class FakeEngine(Func<TransformRequest, OutputDocument> run) : IXsltEngine
    {
        public string Name => "fake";
        public OutputDocument Run(TransformRequest r) => run(r);
    }

    private static OutputDocument Out(string xml) => new(XmlCompare.ParseFragment(xml), () => xml);

    private (TestSet, TestCase) Case(string envXml, string testXml = "")
    {
        var xml = $"""
            <test-set xmlns="http://www.w3.org/2012/10/xslt-test-catalog" name="s">
              <test-case name="t"><description/><environment>{envXml}</environment>
                <dependencies><spec value="XSLT20+"/></dependencies>
                <test>{testXml}</test><result><assert>true()</assert></result></test-case>
            </test-set>
            """;
        var set = Catalog.ParseSet(XDocument.Parse(xml), Path.Combine(_dir, "_s.xml"));
        return (set, set.Cases[0]);
    }

    private TestResult Run(TestSet set, TestCase tc, Func<TransformRequest, OutputDocument> engine) =>
        new TestExecutor(new FakeEngine(engine), SupportTable.ForXsltTransform(), 5000).Run(set, tc);

    [Fact]
    public void InlineContentSourceHasTheTestSetFileAsBaseUri()
    {
        File.WriteAllText(Path.Combine(_dir, "s.xsl"), "<xsl:stylesheet version='2.0' xmlns:xsl='http://www.w3.org/1999/XSL/Transform'/>");
        var (set, tc) = Case("<source role=\".\"><content><![CDATA[<d><i/></d>]]></content></source>", "<stylesheet file=\"s.xsl\"/>");
        TransformRequest? seen = null;
        var r = Run(set, tc, req => { seen = req; return Out("<a/>"); });
        Assert.Equal(Status.Pass, r.Status);
        Assert.EndsWith("/_s.xml", ((Xslt.XPath.Xdm.Nodes.XdmNode)seen!.InitialContextItem!).BaseUri);
    }

    [Fact]
    public void SourceThatDefinesTheStylesheetIsThePrincipalModuleWithItsFragment()
    {
        File.WriteAllText(Path.Combine(_dir, "embed.xml"),
            "<?xml version=\"1.0\"?>\n<?xml-stylesheet type=\"text/xsl\" href=\"#st\"?>\n<doc><xsl:stylesheet id=\"st\" version=\"2.0\" xmlns:xsl=\"http://www.w3.org/1999/XSL/Transform\"/></doc>");
        File.WriteAllText(Path.Combine(_dir, "other.xsl"), "<xsl:stylesheet version='2.0' xmlns:xsl='http://www.w3.org/1999/XSL/Transform'/>");
        var (set, tc) = Case("<source role=\".\" file=\"embed.xml\" defines-stylesheet=\"true\"/><stylesheet file=\"other.xsl\" role=\"secondary\"/>");
        TransformRequest? seen = null;
        var r = Run(set, tc, req => { seen = req; return Out("<a/>"); });
        Assert.Equal(Status.Pass, r.Status);
        Assert.EndsWith("/embed.xml", seen!.StylesheetUri.AbsolutePath);
        Assert.Equal("#st", seen.StylesheetUri.Fragment);
        Assert.Contains("xsl:stylesheet", System.Text.Encoding.UTF8.GetString(seen.Stylesheet));
        Assert.NotNull(seen.InitialContextItem); // the same document is the source tree
    }

    [Fact]
    public void EmbeddedStylesheetWithoutPiIsPassedWhole()
    {
        File.WriteAllText(Path.Combine(_dir, "embed.xml"), "<doc/>");
        var (set, tc) = Case("<source role=\".\" file=\"embed.xml\" defines-stylesheet=\"true\"/>");
        TransformRequest? seen = null;
        Run(set, tc, req => { seen = req; return Out("<a/>"); });
        Assert.Equal("", seen!.StylesheetUri.Fragment);
    }

    [Fact]
    public void EmbeddedStylesheetInInlineContentIsSkippedWithReason()
    {
        var (set, tc) = Case("<source role=\".\" defines-stylesheet=\"true\"><content><![CDATA[<doc/>]]></content></source>");
        var r = Run(set, tc, _ => Out("<a/>"));
        Assert.Equal(Status.Skip, r.Status);
        Assert.Contains("embedded", r.Detail);
    }

    [Fact]
    public void CollectionIsFoundByItsAbsoluteUri_AndMembersMayBeFragments()
    {
        File.WriteAllText(Path.Combine(_dir, "s.xsl"), "<xsl:stylesheet version='2.0' xmlns:xsl='http://www.w3.org/1999/XSL/Transform'/>");
        File.WriteAllText(Path.Combine(_dir, "d1.xml"), "<d1/>");
        File.WriteAllText(Path.Combine(_dir, "d2.xml"), "<d2><a xml:id=\"frag\"/><b/></d2>");
        var (set, tc) = Case("""
            <source role="."><content><![CDATA[<doc/>]]></content></source>
            <collection uri="col.xml"><source file="d1.xml" uri="d1.xml"/><source file="d2.xml#frag" uri="d2.xml#frag"/></collection>
            """, "<stylesheet file=\"s.xsl\"/>");
        ISequence? members = null;
        var colUri = new Uri(Path.Combine(_dir, "col.xml")).AbsoluteUri;
        var r = Run(set, tc, req => { members = req.CollectionResolver!(colUri); return Out("<a/>"); });
        Assert.Equal(Status.Pass, r.Status);
        Assert.Equal(2, members!.Count);
        Assert.Equal("d1", ((INode)((INode)members[0]).Children.First()).Name.Local);
        Assert.Equal("a", ((INode)members[1]).Name.Local);
    }

    [Fact]
    public void SchemaOfTheEnvironmentDoesNotPreventTheRun()
    {
        File.WriteAllText(Path.Combine(_dir, "s.xsl"), "<xsl:stylesheet version='2.0' xmlns:xsl='http://www.w3.org/1999/XSL/Transform'/>");
        var (set, tc) = Case("<source role=\".\"><content><![CDATA[<doc/>]]></content></source><schema role=\"stylesheet-import\" file=\"x.xsd\" xsd-version=\"1.0\"/>", "<stylesheet file=\"s.xsl\"/>");
        var ran = false;
        var r = Run(set, tc, _ => { ran = true; return Out("<a/>"); });
        Assert.True(ran);
        Assert.Equal(Status.Pass, r.Status);
    }

    [Fact]
    public void SourceSelectWithoutFileIsEvaluatedToTheDocument()
    {
        File.WriteAllText(Path.Combine(_dir, "s.xsl"), "<xsl:stylesheet version='2.0' xmlns:xsl='http://www.w3.org/1999/XSL/Transform'/>");
        var (set, tc) = Case("<source role=\".\" select=\"/\"/>", "<stylesheet file=\"s.xsl\"/>");
        // no context item for the select: the engine's XPath reports it, and the test is skipped with that reason, not failed
        var r = Run(set, tc, _ => Out("<a/>"));
        Assert.Equal(Status.Skip, r.Status);
        Assert.StartsWith("env:", r.Detail);
    }

    [Fact]
    public void UnparsedTextResourcesAreReadWithLfLineEndings()
    {
        File.WriteAllText(Path.Combine(_dir, "s.xsl"), "<xsl:stylesheet version='2.0' xmlns:xsl='http://www.w3.org/1999/XSL/Transform'/>");
        File.WriteAllBytes(Path.Combine(_dir, "r.txt"), "line1\r\nline2\r\nline3"u8.ToArray());
        var (set, tc) = Case("""
            <source role="."><content><![CDATA[<doc/>]]></content></source>
            <resource file="r.txt" uri="r.txt"/>
            """, "<stylesheet file=\"s.xsl\"/>");
        string? text = null;
        var uri = new Uri(Path.Combine(_dir, "r.txt"));
        var r = Run(set, tc, req => { using var rd = req.UnparsedTextResolver!(uri); text = rd.ReadToEnd(); return Out("<a/>"); });
        Assert.Equal(Status.Pass, r.Status);
        Assert.Equal("line1\nline2\nline3", text);
    }
}

public class SourceLoaderTests
{
    private static string Canon(string xml) => XmlCompare.CanonOf(SourceLoader.LoadText(xml, "file:///x.xml").Root, false);

    [Fact]
    public void WhitespaceInElementOnlyContentIsIgnorableWithADtd() =>
        Assert.Equal("<t><a></a><a></a></t>", Canon("<!DOCTYPE t [<!ELEMENT t (a*)><!ELEMENT a EMPTY>]>\n<t>\n  <a/>\n  <a/>\n</t>"));

    [Fact]
    public void WhitespaceInMixedContentIsKeptWithADtd() =>
        Assert.Equal("<t> <a></a> </t>", Canon("<!DOCTYPE t [<!ELEMENT t (#PCDATA|a)*><!ELEMENT a EMPTY>]>\n<t> <a/> </t>"));

    [Fact]
    public void WhitespaceUnderUndeclaredElementsIsKept() =>
        Assert.Equal("<t>\n <a></a>\n</t>", Canon("<!DOCTYPE t [<!ATTLIST a id ID #IMPLIED>]><t>\n <a/>\n</t>"));

    [Fact]
    public void WhitespaceUnderAnyContentIsKept() =>
        Assert.Equal("<t> <a></a> </t>", Canon("<!DOCTYPE t [<!ELEMENT t ANY><!ELEMENT a EMPTY>]><t> <a/> </t>"));

    [Fact]
    public void WhitespaceIsKeptWithoutADoctype() =>
        Assert.Equal("<t>\n  <a></a>\n</t>", Canon("<t>\n  <a/>\n</t>"));

    [Fact]
    public void InvalidDocumentsStillLoad() =>
        Assert.Equal("<t><b></b></t>", Canon("<!DOCTYPE t [<!ELEMENT t (a*)>]><t><b/></t>"));

    [Fact]
    public void EntitiesAreExpanded() =>
        Assert.Equal("<t>x</t>", Canon("<!DOCTYPE t [<!ENTITY e \"x\">]><t>&e;</t>"));

    [Fact]
    public void ExternalNonFileEntitiesAreRefused() =>
        Assert.ThrowsAny<System.Xml.XmlException>(() => Canon("<!DOCTYPE t [<!ENTITY e SYSTEM \"http://example.invalid/e.xml\">]><t>&e;</t>"));
}

public class SupportProfileTests
{
    private static Dependency D(string type, string? value, bool satisfied = true) => new(type, value, satisfied);
    private static bool Supported(string type, string? value) => SupportTable.ForXsltTransform().IsSupported(D(type, value));

    [Fact]
    public void Calendars()
    {
        Assert.True(Supported("supported_calendars_in_date_formatting_functions", "AD"));
        Assert.True(Supported("supported_calendars_in_date_formatting_functions", "ISO"));
        Assert.False(Supported("supported_calendars_in_date_formatting_functions", "CB"));
        Assert.True(Supported("default_calendar_in_date_formatting_functions", "AD"));
        Assert.False(Supported("default_calendar_in_date_formatting_functions", "ISO"));
        // a test that needs CB to be absent runs, one that needs it present does not
        var table = SupportTable.ForXsltTransform();
        Assert.Null(Applicability.RuntimeSkipReason([D("supported_calendars_in_date_formatting_functions", "CB", false)], table));
        Assert.NotNull(Applicability.RuntimeSkipReason([D("supported_calendars_in_date_formatting_functions", "CB")], table));
    }

    [Fact]
    public void DecimalDigitsAreLimitedToSystemDecimal()
    {
        Assert.True(Supported("maximum_number_of_decimal_digits", "18"));
        Assert.True(Supported("maximum_number_of_decimal_digits", "28"));
        Assert.False(Supported("maximum_number_of_decimal_digits", "30"));
        Assert.False(Supported("maximum_number_of_decimal_digits", "60"));
        Assert.False(Supported("maximum_number_of_decimal_digits", null));
        Assert.Equal("dependency: maximum_number_of_decimal_digits=60",
            Applicability.RuntimeSkipReason([D("maximum_number_of_decimal_digits", "60")], SupportTable.ForXsltTransform()));
    }

    [Fact]
    public void UnicodeVersionNeedsEngineDataAtLeastAsNew()
    {
        Assert.True(Supported("unicode-version", "6.0"));
        Assert.True(Supported("unicode-version", "9.0"));
        Assert.True(Supported("unicode-version", "16.0"));
        Assert.False(Supported("unicode-version", "99.0"));
        Assert.False(Supported("unicode-version", "garbage"));
    }

    [Fact]
    public void EngineUnicodeVersionMatchesTheRuntime()
    {
        // U+1C89 CYRILLIC CAPITAL LETTER TJE was added in Unicode 16.0; if .NET stops knowing it, the declared version is wrong.
        Assert.Equal(UnicodeCategory.UppercaseLetter, CharUnicodeInfo.GetUnicodeCategory(0x1C89));
        Assert.True(SupportTable.EngineUnicodeVersion >= new Version(16, 0));
    }

    [Fact]
    public void LanguagesEncodingsAndHtml()
    {
        Assert.True(Supported("languages_for_numbering", "de"));
        Assert.True(Supported("languages_for_numbering", "it"));
        Assert.False(Supported("languages_for_numbering", "fr"));
        Assert.True(Supported("default_language_for_numbering", "en"));
        Assert.False(Supported("default_language_for_numbering", "de"));
        Assert.True(Supported("default_output_encoding", "UTF-8"));
        Assert.True(Supported("default_output_encoding", "utf-8"));
        Assert.False(Supported("default_output_encoding", "UTF-16"));
        Assert.True(Supported("default_html_version", "4"));
        Assert.False(Supported("default_html_version", "5"));
    }

    [Fact]
    public void YearComponentValues()
    {
        Assert.True(Supported("year_component_values", "support negative year"));
        Assert.True(Supported("year_component_values", "support year above 9999"));
        Assert.True(Supported("year_component_values", "support year zero"));
        Assert.False(Supported("year_component_values", "something else"));
    }

    [Fact]
    public void YearComponentsReallyWorkAsTheProfileSays()
    {
        // year zero is accepted (XML Schema 1.1 semantics), as are negative years and years above 9999
        Assert.Equal("0000-01-01", XPathExpression.Compile("string(xs:date('0000-01-01'))").Evaluate(new DynamicContext(null)).First.StringValue);
        Assert.Equal("-0044-03-15", XPathExpression.Compile("string(xs:date('-0044-03-15'))").Evaluate(new DynamicContext(null)).First.StringValue);
        Assert.Equal("12345-01-01", XPathExpression.Compile("string(xs:date('12345-01-01'))").Evaluate(new DynamicContext(null)).First.StringValue);
    }

    [Fact]
    public void EnvironmentDependenciesTheRunnerCannotProvide()
    {
        foreach (var name in new[] { "available_documents", "package_version_resolution", "enable_assertions", "detect_accumulator_cycles", "extension-function", "sweep_and_posture" })
            Assert.False(Supported(name, "x"), name);
        // ... and the ones that are assumed supported
        foreach (var name in new[] { "additional_normalization_form", "ordinal_scheme_name", "combinations_for_numbering", "namespace_axis", "recognize_id_as_uri_fragment", "ignore_doc_failure" })
            Assert.True(Supported(name, "x"), name);
        Assert.False(SupportTable.ForXsltTransform().IsSupported(D("feature", "schema_aware")));
    }
}
