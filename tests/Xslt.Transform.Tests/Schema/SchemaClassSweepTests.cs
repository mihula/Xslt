using Xslt.Schema;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;
using static Xslt.Transform.Tests.Schema.SchemaTestKit;

namespace Xslt.Transform.Tests.Schema;

/// <summary>The long-tail sweep of the XSLT schema classes (import-schema, patterns, error codes): one test per fixed family.</summary>
public class SchemaClassSweepTests
{
    private const string Xsd = """
        <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema" xmlns:s="urn:s" targetNamespace="urn:s" elementFormDefault="qualified">
          <xs:notation name="gif" public="image/gif"/>
          <xs:simpleType name="Code"><xs:restriction base="xs:string"><xs:pattern value="[A-Z]{2}"/></xs:restriction></xs:simpleType>
          <xs:simpleType name="N"><xs:restriction base="xs:NOTATION"><xs:enumeration value="s:gif"/></xs:restriction></xs:simpleType>
          <xs:attribute name="code" type="s:Code"/>
          <xs:element name="root">
            <xs:complexType>
              <xs:sequence>
                <xs:element name="row" minOccurs="0" maxOccurs="unbounded">
                  <xs:complexType><xs:sequence><xs:element name="id" type="xs:ID"/><xs:element name="v" type="xs:string"/></xs:sequence></xs:complexType>
                </xs:element>
              </xs:sequence>
              <xs:attribute ref="s:code"/>
              <xs:attribute name="tags" type="xs:NMTOKENS"/>
              <xs:attribute name="n" type="s:N"/>
            </xs:complexType>
          </xs:element>
        </xs:schema>
        """;

    private const string Xml = """
        <s:root xmlns:s="urn:s" s:code="AB" tags="a b" n="s:gif">
          <s:row>
            <s:id>r1</s:id>
            <s:v>one</s:v>
          </s:row>
        </s:root>
        """;

    private static readonly XsdSchemaSet Schema = Compile(Xsd);
    private static XdmNode Source => Validated(Xml, Schema);

    private static string Run(string body, string version = "3.0", string sheetAttrs = "", string top = "")
    {
        var v = version == "3.0" ? XsltProcessorVersion.Xslt30 : XsltProcessorVersion.Xslt20;
        return Out(Sheet(top + $"<xsl:template match=\"/\">{body}</xsl:template>", version, "xmlns:s=\"urn:s\" " + sheetAttrs), Aware(Schema, v), Source);
    }

    [Theory]
    [InlineData("2.0")]
    [InlineData("3.0")]
    public void Schema_attribute_pattern_matches_on_the_attribute_axis(string version) =>
        Assert.Equal("<out>A-</out>", Run("""<out><xsl:apply-templates select="(/s:root/@s:code, /s:root/@tags)"/></out>""", version, top: """
            <xsl:template match="schema-attribute(s:code)">A</xsl:template>
            <xsl:template match="attribute()">-</xsl:template>
            """));

    [Fact]
    public void Whitespace_of_element_only_content_is_not_mapped_to_text_nodes() =>
        Assert.Equal("0 0", Run("""<xsl:value-of select="count(/s:root/text()), count(/s:root/s:row/text())"/>"""));

    [Fact]
    public void Builtin_list_types_are_in_scope_for_node_tests() =>
        Assert.Equal("true false", Run("""<xsl:value-of select="/s:root/@tags instance of attribute(*, xs:NMTOKENS), /s:root/@tags instance of attribute(*, xs:NMTOKEN)"/>"""));

    [Fact]
    public void Typed_list_attribute_atomizes_in_string_arguments() =>
        Assert.Equal("a,b", Run("""<xsl:value-of select="string-join(/s:root/@tags, ',')"/>"""));

    [Fact]
    public void Value_labelled_with_a_notation_type_is_an_instance_of_xs_NOTATION() =>
        Assert.Equal("true true", Run("""<xsl:value-of select="data(/s:root/@n) instance of xs:NOTATION, data(/s:root/@n) instance of s:N"/>"""));

    [Fact]
    public void Element_with_id_returns_the_parent_of_an_ID_typed_element() =>
        Assert.Equal("id row", Run("""<xsl:value-of select="id('r1')/local-name(), element-with-id('r1')/local-name()"/>"""));

    [Fact]
    public void Typed_mode_no_rejects_an_annotated_element() =>
        Assert.Equal("XTTE3110", Code(Sheet("""<xsl:mode typed="no"/><xsl:template match="/"><xsl:apply-templates select="/s:root"/></xsl:template><xsl:template match="*"><x/></xsl:template>""", "3.0", "xmlns:s=\"urn:s\""), Aware(Schema, XsltProcessorVersion.Xslt30), Source));

    [Fact]
    public void Typed_mode_no_accepts_an_untyped_tree()
    {
        string xsl = Sheet("""<xsl:mode typed="no"/><xsl:template match="/"><xsl:apply-templates select="/*"/></xsl:template><xsl:template match="*"><x/></xsl:template>""", "3.0", "xmlns:s=\"urn:s\"");
        Assert.Null(Code(xsl, Aware(Schema, XsltProcessorVersion.Xslt30), XdmDocumentFromString("<r/>")));
    }

    private static XdmNode XdmDocumentFromString(string xml) => Xslt.XPath.Xdm.Nodes.XdmTreeBuilder.Parse(xml).Root;

    [Fact]
    public void Strict_typed_mode_rejects_a_pattern_starting_with_an_undeclared_element_name()
    {
        string Sh(string match, string typed = "strict") => Sheet($"""<xsl:mode typed="{typed}"/><xsl:template match="/"><out/></xsl:template><xsl:template match="{match}"><x/></xsl:template>""", "3.0", "xmlns:s=\"urn:s\"");
        Assert.Equal("XTSE3105", Code(Sh("//foo"), Aware(Schema, XsltProcessorVersion.Xslt30), Source));
        Assert.Null(Code(Sh("s:root/s:row"), Aware(Schema, XsltProcessorVersion.Xslt30), Source));
        Assert.Null(Code(Sh("//foo", "yes"), Aware(Schema, XsltProcessorVersion.Xslt30), Source));   // XTSE3105 names typed="strict" only
        Assert.Null(Code(Sh("*"), Aware(Schema, XsltProcessorVersion.Xslt30), Source));
    }

    [Fact]
    public void Import_without_a_namespace_attribute_needs_a_schema_without_target_namespace()
    {
        var o = Aware();
        o.SchemaResolver = (_, _) => Stream("""<xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema" targetNamespace="urn:i"/>""");
        Assert.Equal("XTSE0220", Code(Sheet("""<xsl:import-schema schema-location="i.xsd"/><xsl:template match="/"><out/></xsl:template>"""), o));
        o.SchemaResolver = (_, _) => Stream("""<xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema"><xs:element name="a" type="xs:string"/></xs:schema>""");
        Assert.Null(Code(Sheet("""<xsl:import-schema schema-location="i.xsd"/><xsl:template match="/"><out/></xsl:template>"""), o));
    }

    [Fact]
    public void Lax_typed_mode_rejects_untyped_elements()
    {
        string xsl = Sheet("""<xsl:mode typed="lax"/><xsl:template match="/"><xsl:apply-templates select="/*"/></xsl:template><xsl:template match="*"><x/></xsl:template>""", "3.0", "xmlns:s=\"urn:s\"");
        Assert.Equal("XTTE3100", Code(xsl, Aware(Schema, XsltProcessorVersion.Xslt30), XdmDocumentFromString("<r/>")));
        Assert.Null(Code(xsl, Aware(Schema, XsltProcessorVersion.Xslt30), Source));
    }

    [Fact]
    public void Xsl_evaluate_schema_aware_can_be_an_attribute_value_template()
    {
        Assert.Equal("<out>2</out>", Out(Sheet("""<xsl:template match="/"><out><xsl:evaluate xpath="'1+1'" context-item="." schema-aware="{'yes'}"/></out></xsl:template>""", "3.0"), Aware(Schema, XsltProcessorVersion.Xslt30), Source));
        Assert.Equal("XTDE0030", Code(Sheet("""<xsl:template match="/"><xsl:evaluate xpath="'1+1'" context-item="." schema-aware="{'maybe'}"/></xsl:template>""", "3.0"), Aware(Schema, XsltProcessorVersion.Xslt30), Source));
    }

    [Fact]
    public void Union_member_type_matches_the_union_in_an_attribute_test()
    {
        const string xsd = """
            <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema" xmlns:u="urn:u" targetNamespace="urn:u" elementFormDefault="qualified">
              <xs:simpleType name="U"><xs:union memberTypes="xs:integer xs:date"/></xs:simpleType>
              <xs:element name="r"><xs:complexType><xs:attribute name="n" type="xs:integer"/><xs:attribute name="d" type="xs:string"/></xs:complexType></xs:element>
            </xs:schema>
            """;
        var set = Compile(xsd);
        var src = Validated("""<u:r xmlns:u="urn:u" n="5" d="x"/>""", set);
        string xsl = Sheet("""<xsl:template match="/"><xsl:value-of select="/u:r/@n instance of attribute(*, u:U), /u:r/@d instance of attribute(*, u:U)"/></xsl:template>""", "3.0", "xmlns:u=\"urn:u\"");
        Assert.Equal("true false", Out(xsl, Aware(set, XsltProcessorVersion.Xslt30), src));
    }

    [Fact]
    public void Labelled_value_is_promoted_by_an_as_declaration()
    {
        // an attribute of the derived type e:Code (xs:string) given to as="xs:string" keeps matching; the integer-derived e:Age is promoted to xs:double
        string xsl = Sheet("""
            <xsl:template match="/"><xsl:variable name="v" as="xs:double" select="/e:root/e:person[1]/e:age"/><xsl:value-of select="$v instance of xs:double"/></xsl:template>
            """, "2.0");
        Assert.Equal("true", Out(xsl, Aware(TestSchema, XsltProcessorVersion.Xslt20)));
    }

    [Fact]
    public void Strip_drops_the_annotations_of_constructed_content_and_preserve_keeps_them()
    {
        const string body = """
            <xsl:variable name="t"><a><xsl:attribute name="x" type="xs:ID">v</xsl:attribute></a></xsl:variable>
            <xsl:value-of select="$t/a/@x instance of attribute(*, xs:ID), count($t/id('v'))"/>
            """;
        Assert.Equal("false 0", Run(body));
        Assert.Equal("true 1", Run(body, sheetAttrs: "default-validation=\"preserve\""));
    }
}
