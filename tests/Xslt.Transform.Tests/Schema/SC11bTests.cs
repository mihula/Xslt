using Xslt.Schema;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;
using static Xslt.Transform.Tests.Schema.SchemaTestKit;

namespace Xslt.Transform.Tests.Schema;

/// <summary>
/// SC11b: the long-tail sweep of the schema-aware XSLT runs: built-in list types in node tests, ID marks of copies, promotion of labelled
/// values, xs:NOTATION as an item type, element-only and simple-content whitespace, type="xs:untyped", the typed final result tree, and
/// the smaller corrections found by the W3C tests (each test names the W3C test it comes from).
/// </summary>
public class SC11bTests
{
    private const string Xsd = """
        <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema" xmlns:v="urn:b" targetNamespace="urn:b" elementFormDefault="qualified">
          <xs:simpleType name="Dec"><xs:restriction base="xs:decimal"><xs:minInclusive value="0"/></xs:restriction></xs:simpleType>
          <xs:simpleType name="Nota"><xs:restriction base="xs:NOTATION"><xs:enumeration value="v:gif"/></xs:restriction></xs:simpleType>
          <xs:attribute name="colors" type="xs:NMTOKENS"/>
          <xs:notation name="gif" public="image/gif"/>
          <xs:element name="head" type="xs:anyType" abstract="true"/>
          <xs:element name="member" substitutionGroup="v:head" type="v:Dec"/>
          <xs:element name="doc">
            <xs:complexType><xs:sequence>
              <xs:element name="list" type="xs:NMTOKENS"/>
              <xs:element name="dec" type="v:Dec"/>
              <xs:element name="thing" minOccurs="0" maxOccurs="unbounded"><xs:complexType><xs:attribute name="id" type="xs:ID"/><xs:attribute name="refs" type="xs:IDREFS"/></xs:complexType></xs:element>
              <xs:element name="box" minOccurs="0"><xs:complexType><xs:sequence><xs:element name="s" type="xs:string"/></xs:sequence></xs:complexType></xs:element>
              <xs:element name="nota" type="v:Nota" minOccurs="0"/>
            </xs:sequence><xs:attribute ref="v:colors"/><xs:attribute name="kind" type="v:Nota"/></xs:complexType>
          </xs:element>
        </xs:schema>
        """;

    private const string Inst = """
        <v:doc xmlns:v="urn:b" v:colors="red blue" kind="v:gif">
          <v:list>a b c</v:list>
          <v:dec>2.5</v:dec>
          <v:thing id="p1" refs="p2 p1"/>
          <v:thing id="p2"/>
          <v:box>
            <v:s>  x  </v:s>
          </v:box>
          <v:nota>v:gif</v:nota>
        </v:doc>
        """;

    private static readonly XsdSchemaSet Set = Compile(Xsd);

    private static string RunSheet(string decls, string body, XsltProcessorVersion v = XsltProcessorVersion.Xslt30, string attrs = "") =>
        Out(Sheet($"{decls}<xsl:template match=\"/\">{body}</xsl:template>", v == XsltProcessorVersion.Xslt30 ? "3.0" : "2.0", $"xmlns:v=\"urn:b\" {attrs}"), Aware(Set, v), Validated(Inst, Set));

    private static string Run(string body) => RunSheet("", body);

    [Fact]
    public void Builtin_list_types_are_usable_in_element_and_attribute_tests() =>
        Assert.Equal("true true true false", Run("""
            <xsl:value-of select="/v:doc/v:list instance of element(*, xs:NMTOKENS),
                                  /v:doc/@v:colors instance of attribute(*, xs:NMTOKENS),
                                  /v:doc/@v:colors instance of attribute(*, xs:anySimpleType),
                                  /v:doc/@v:colors instance of attribute(*, xs:IDREFS)"/>
            """));

    [Fact]
    public void Builtin_list_type_in_a_match_pattern() =>
        Assert.Equal("C", RunSheet("""<xsl:template match="attribute(*, xs:NMTOKENS)">C</xsl:template>""", """<xsl:apply-templates select="/v:doc/@v:colors"/>"""));

    [Fact]
    public void Schema_attribute_as_a_step_selects_on_the_attribute_axis() =>   // W3C nodetest-023
        Assert.Equal("red blue", Run("""<xsl:value-of select="/v:doc/schema-attribute(v:colors)"/>"""));

    [Fact]
    public void Id_marks_survive_a_copy_through_events() =>   // W3C copy-5031..5033
        Assert.Equal("1 1", Run("""
            <xsl:variable name="v"><xsl:copy-of select="/v:doc" validation="preserve"/></xsl:variable>
            <xsl:value-of select="count(id('p1', $v)), count(idref('p2', $v))"/>
            """));

    [Fact]
    public void A_labelled_decimal_is_promoted_to_double() =>   // W3C as-1806
        Assert.Equal("true false", Run("""
            <xsl:variable name="d" select="/v:doc/v:dec" as="xs:double"/>
            <xsl:value-of select="$d instance of xs:double, $d instance of v:Dec"/>
            """));

    [Fact]
    public void Notation_is_an_item_type_for_labelled_values() =>   // W3C notation-0101
        Assert.Equal("true true false", Run("""
            <xsl:variable name="k" select="data(/v:doc/@kind)"/>
            <xsl:value-of select="$k instance of v:Nota, $k instance of xs:NOTATION, 'v:gif' instance of xs:NOTATION"/>
            """));

    [Fact]
    public void Notation_as_a_declared_type_accepts_a_labelled_value_only()
    {
        Assert.Equal("true", Run("""<xsl:variable name="k" select="data(/v:doc/@kind)" as="xs:NOTATION"/><xsl:value-of select="$k instance of v:Nota"/>"""));
        Assert.Equal("XTTE0570", Code(Sheet("""<xsl:template match="/"><xsl:variable name="k" select="'v:gif'" as="xs:NOTATION"/></xsl:template>""", "3.0"), Aware(Set, XsltProcessorVersion.Xslt30), Validated(Inst, Set)));
    }

    [Fact]
    public void Element_only_content_loses_whitespace_and_simple_content_keeps_it_with_strip_space() =>   // W3C strip-space-007 / 008
        Assert.Equal("false 5", RunSheet("""<xsl:preserve-space elements="v:box"/><xsl:strip-space elements="v:s"/>""", """
            <xsl:variable name="c"><out><xsl:copy-of select="/v:doc/v:box"/></out></xsl:variable>
            <xsl:value-of select="exists($c/out/v:box/text()), string-length($c//v:s)"/>
            """));

    [Fact]
    public void Type_untyped_validates_as_strip() =>   // W3C validation-0107
        Assert.Equal("true true", Run("""
            <xsl:variable name="z" as="element()"><z xsl:type="xs:untyped"><y/></z></xsl:variable>
            <xsl:value-of select="$z instance of element(*, xs:untyped), $z/y instance of element(*, xs:untyped)"/>
            """));

    [Fact]
    public void The_final_result_tree_keeps_its_annotations()   // SC9 deviation 5
    {
        var xsl = Sheet("""<xsl:template match="/"><xsl:copy-of select="/v:doc/v:dec" validation="preserve"/></xsl:template>""", "3.0", "xmlns:v=\"urn:b\"");
        foreach (var version in new[] { XsltProcessorVersion.Xslt20, XsltProcessorVersion.Xslt30 })
        {
            var t = T.Compile(xsl.Replace("version=\"3.0\"", version == XsltProcessorVersion.Xslt30 ? "version=\"3.0\"" : "version=\"2.0\""), Aware(Set, version)).CreateTransformation();
            t.InitialContextItem = Validated(Inst, Set);
            var r = t.Transform();
            var dec = (XdmNode)r.Root.Children.First();
            Assert.Equal("Dec", dec.TypeAnnotation?.Name.Local);
        }
    }

    [Fact]
    public void The_final_result_tree_is_untyped_under_an_element_that_strips()   // W3C import-schema-033, si-copy-023
    {
        var xsl = Sheet("""<xsl:template match="/"><out><xsl:copy-of select="/v:doc/v:dec" validation="preserve"/><a><xsl:attribute name="n" select="'1'" type="xs:integer"/></a></out></xsl:template>""", "3.0", "xmlns:v=\"urn:b\"");
        var t = T.Compile(xsl, Aware(Set, XsltProcessorVersion.Xslt30)).CreateTransformation();
        t.InitialContextItem = Validated(Inst, Set);
        var r = t.Transform();
        Assert.False(r.Document.HasTypeAnnotations);
    }

    [Fact]
    public void Type_available_in_a_schema_aware_stylesheet_without_a_schema_knows_the_builtin_types()   // W3C type-available-0147
    {
        var xsl = Sheet("""<xsl:template match="/"><xsl:value-of select="type-available('xs:int'), type-available('xs:IDREFS'), type-available('xs:NOTATION'), type-available('xs:nope')"/></xsl:template>""", "2.0");
        var t = T.Compile(xsl, new XsltCompilerOptions { SchemaAware = true }).CreateTransformation();
        t.InitialContextItem = Validated(Inst, Set);
        var r = t.Transform();
        Assert.Equal("true true true false", r.Serialize(r.Serialization with { OmitXmlDeclaration = true }));
    }

    [Fact]
    public void Schema_element_of_a_substitution_group_member_compares_with_the_member_type() =>   // W3C validation-1001
        Assert.Equal("false", Run("""
            <xsl:variable name="m"><v:member>1</v:member></xsl:variable>
            <xsl:value-of select="$m/v:member instance of schema-element(v:head)"/>
            """));

    [Fact]
    public void Id_marks_are_kept_when_annotations_are_stripped() =>   // W3C strip-type-annotations-021
        Assert.Equal("2", RunSheet("", """<xsl:value-of select="count(id('p1 p2')/@id)"/>""", attrs: "input-type-annotations=\"strip\""));

    [Fact]
    public void Local_name_from_qname_is_an_ncname() =>   // W3C namespace-2619
        Assert.Equal("true", Run("""<xsl:value-of select="local-name-from-QName(node-name(/*)) instance of xs:NCName"/>"""));

    [Fact]
    public void Evaluate_schema_aware_may_be_an_attribute_value_template() =>   // W3C evaluate-010
        Assert.Equal("true", Run("""<xsl:variable name="e"><xsl:evaluate xpath="'/v:doc/v:dec instance of element(*, v:Dec)'" namespace-context="/*" context-item="." schema-aware="{'yes'}"/></xsl:variable><xsl:value-of select="$e"/>"""));
}
