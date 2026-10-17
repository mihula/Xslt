using Xslt.Schema;
using Xslt.XPath.Security;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;
using Xslt.XPath;
using static Xslt.Transform.Tests.Schema.SchemaTestKit;

namespace Xslt.Transform.Tests.Schema;

/// <summary>
/// SC9 end to end with the real loader and validator: <c>validation</c>/<c>type</c> on every constructing instruction, <c>xsl:validate</c>,
/// <c>default-validation</c>, the annotation copy rules (strip, preserve, lax, strict) and the type errors XTTE1510..1555. The assertions read
/// the annotations back with <c>instance of element(*, T)</c>, so they check what a following instruction would see.
/// </summary>
public class DynamicValidationTests
{
    private const string Xsd2 = """
        <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema" xmlns:v="urn:v" targetNamespace="urn:v" elementFormDefault="qualified">
          <xs:attribute name="lvl" type="xs:integer"/>
          <xs:simpleType name="Q"><xs:restriction base="xs:QName"/></xs:simpleType>
          <xs:element name="doc">
            <xs:complexType><xs:sequence><xs:element name="item" type="xs:string" minOccurs="0" maxOccurs="unbounded"/></xs:sequence>
              <xs:attribute name="id" type="xs:ID"/><xs:attribute ref="v:lvl"/></xs:complexType>
          </xs:element>
          <xs:element name="withdef"><xs:complexType><xs:sequence/><xs:attribute name="a" type="xs:string" default="dflt"/></xs:complexType></xs:element>
          <xs:element name="qn" type="v:Q"/>
          <xs:element name="uq">
            <xs:complexType><xs:sequence><xs:element name="k" type="xs:string" maxOccurs="unbounded"/></xs:sequence></xs:complexType>
            <xs:unique name="u"><xs:selector xpath="v:k"/><xs:field xpath="."/></xs:unique>
          </xs:element>
        </xs:schema>
        """;

    private static readonly XsdSchemaSet Schema2 = Compile(Xsd2);
    private static readonly XsdSchemaSet Both = XsdSchemaSet.Merge(TestSchema, Schema2);

    public static IEnumerable<object[]> Versions => [[XsltProcessorVersion.Xslt20], [XsltProcessorVersion.Xslt30]];

    private static string Sh(string body, XsltProcessorVersion v, string attrs = "") =>
        Sheet($"<xsl:template match=\"/\">{body}</xsl:template>", Version(v), $"xmlns:v=\"urn:v\" {attrs}");

    private static string Run(string body, XsltProcessorVersion v, string attrs = "") => Out(Sh(body, v, attrs), Aware(Both, v));

    private static string? Err(string body, XsltProcessorVersion v, string attrs = "", XdmNode? source = null)
    {
        try { Out(Sh(body, v, attrs), Aware(Both, v), source); return null; }
        catch (XPathErrorException e) { return e.ErrorCode; }
    }

    private static string Test(string xpath) => $"<xsl:value-of select=\"{xpath}\"/>";

    // ------------------------------------------------------------ elements: xsl:element and literal result elements

    [Theory, MemberData(nameof(Versions))]
    public void Xsl_element_strict_annotates_the_element_and_its_content(XsltProcessorVersion v) =>
        Assert.Equal("true true", Run("""
            <xsl:variable name="p" as="element(*, e:Person)"><xsl:element name="e:person" validation="strict"><e:name>Ann</e:name></xsl:element></xsl:variable>
            <xsl:value-of select="$p instance of element(*, e:Person), $p/e:name instance of element(*, xs:string)"/>
            """, v));

    [Theory, MemberData(nameof(Versions))]
    public void Literal_result_element_validation_and_type(XsltProcessorVersion v)
    {
        Assert.Equal("true", Run("""
            <xsl:variable name="p" as="element(*, e:Person)"><e:person xsl:validation="strict"><e:name>Ann</e:name></e:person></xsl:variable>
            <xsl:value-of select="$p instance of element(*, e:Person)"/>
            """, v));
        Assert.Equal("true 41", Run("""
            <xsl:variable name="a"><e:age xsl:type="e:Age">41</e:age></xsl:variable>
            <xsl:value-of select="$a/e:age instance of element(*, e:Age), xs:integer($a/e:age) + 0"/>
            """, v));
    }

    [Theory, MemberData(nameof(Versions))]
    public void Strict_errors_invalid_is_1510_undeclared_is_1512(XsltProcessorVersion v)
    {
        Assert.Equal("XTTE1510", Err("""<e:person xsl:validation="strict"><e:bogus/></e:person>""", v));
        Assert.Equal("XTTE1510", Err("""<xsl:element name="e:person" validation="strict"/>""", v));   // required child missing
        Assert.Equal("XTTE1512", Err("""<undeclared xsl:validation="strict"/>""", v));
        Assert.Equal("XTTE1512", Err("""<xsl:element name="undeclared" validation="strict"/>""", v));
    }

    [Theory, MemberData(nameof(Versions))]
    public void Lax_errors_only_when_invalid_is_1515(XsltProcessorVersion v)
    {
        Assert.Equal("XTTE1515", Err("""<e:person xsl:validation="lax"><e:bogus/></e:person>""", v));
        Assert.Equal("<undeclared/>", Run("""<undeclared xsl:validation="lax"/>""", v));
        Assert.Equal("true", Run("""
            <xsl:variable name="p" as="element(*, e:Person)"><e:person xsl:validation="lax"><e:name>Ann</e:name></e:person></xsl:variable>
            <xsl:value-of select="$p instance of element(*, e:Person)"/>
            """, v));
    }

    [Theory, MemberData(nameof(Versions))]
    public void Type_attribute_errors_are_1540(XsltProcessorVersion v)
    {
        Assert.Equal("XTTE1540", Err("""<e:age xsl:type="e:Age">200</e:age>""", v));
        Assert.Equal("XTTE1540", Err("""<xsl:element name="e:age" type="e:Age">abc</xsl:element>""", v));
        Assert.Equal("true", Run("""
            <xsl:variable name="a" as="element(*, xs:integer)"><xsl:element name="anything" type="xs:integer">12</xsl:element></xsl:variable>
            <xsl:value-of select="$a instance of element(*, xs:integer)"/>
            """, v));
    }

    [Theory, MemberData(nameof(Versions))]
    public void Strict_inserts_attribute_defaults(XsltProcessorVersion v) =>
        Assert.Contains("a=\"dflt\"", Run("""<v:withdef xsl:validation="strict"/>""", v));

    [Theory, MemberData(nameof(Versions))]
    public void Element_validation_does_not_apply_document_level_constraints(XsltProcessorVersion v)
    {
        // duplicate IDs are only an error for a document node (XTTE1555), not for an element (XSLT 3.0 24.4.1.3)
        Assert.Null(Err("""<v:doc xsl:validation="strict"><v:item/></v:doc>""", v));
        Assert.Null(Err("""<e:root xsl:validation="strict"><e:person id="a"><e:name>x</e:name></e:person><e:person id="a"><e:name>y</e:name></e:person></e:root>""", v));
        Assert.Equal("XTTE1510", Err("""<v:uq xsl:validation="strict"><v:k>1</v:k><v:k>1</v:k></v:uq>""", v));   // identity constraints are checked at element level (erratum E12)
    }

    // ------------------------------------------------------------ attributes

    [Theory, MemberData(nameof(Versions))]
    public void Xsl_attribute_strict_lax_and_type(XsltProcessorVersion v)
    {
        Assert.Equal("true", Run("""
            <xsl:variable name="d"><v:doc xsl:validation="preserve"><xsl:attribute name="v:lvl" validation="strict">5</xsl:attribute></v:doc></xsl:variable>
            <xsl:value-of select="$d/v:doc/@v:lvl instance of attribute(*, xs:integer)"/>
            """, v));
        Assert.Equal("true", Run("""
            <xsl:variable name="d"><x xsl:validation="preserve"><xsl:attribute name="n" type="e:Code">AB</xsl:attribute></x></xsl:variable>
            <xsl:value-of select="$d/x/@n instance of attribute(*, e:Code)"/>
            """, v));
        Assert.Equal("XTTE1510", Err("""<v:doc><xsl:attribute name="v:lvl" validation="strict">five</xsl:attribute></v:doc>""", v));
        Assert.Equal("XTTE1512", Err("""<x><xsl:attribute name="nodecl" validation="strict">1</xsl:attribute></x>""", v));
        Assert.Equal("XTTE1515", Err("""<v:doc><xsl:attribute name="v:lvl" validation="lax">five</xsl:attribute></v:doc>""", v));
        Assert.Equal("<x n=\"1\"/>", Run("""<x><xsl:attribute name="n" validation="lax">1</xsl:attribute></x>""", v));
        Assert.Equal("XTTE1540", Err("""<x><xsl:attribute name="n" type="e:Code">toolong</xsl:attribute></x>""", v));
        Assert.Equal("<x n=\"7\"/>", Run("""<x><xsl:attribute name="n" validation="preserve">7</xsl:attribute></x>""", v));   // preserve on xsl:attribute is strip
    }

    [Theory, MemberData(nameof(Versions))]
    public void Attribute_against_a_qname_type_is_1545(XsltProcessorVersion v) =>
        Assert.Equal("XTTE1545", Err("""<x><xsl:attribute name="n" type="v:Q">p:q</xsl:attribute></x>""", v));

    [Theory, MemberData(nameof(Versions))]
    public void Attribute_against_a_complex_type_is_static_1530(XsltProcessorVersion v) =>
        Assert.Equal("XTSE1530", Err("""<x><xsl:attribute name="n" type="e:Person">1</xsl:attribute></x>""", v));

    [Theory, MemberData(nameof(Versions))]
    public void Type_and_validation_together_are_static_1505_and_a_bad_type_is_1520(XsltProcessorVersion v)
    {
        Assert.Equal("XTSE1505", Err("""<xsl:element name="a" type="xs:integer" validation="strict"/>""", v));
        Assert.Equal("XTSE1520", Err("""<xsl:element name="a" type="e:NoSuchType"/>""", v));
        Assert.Equal("XTSE0020", Err("""<xsl:element name="a" validation="sometimes"/>""", v));
    }

    // ------------------------------------------------------------ xsl:copy-of

    private const string Ann = "/e:root/e:person[1]";

    [Theory, MemberData(nameof(Versions))]
    public void Copy_of_strips_by_default_and_preserve_keeps_the_annotations(XsltProcessorVersion v)
    {
        Assert.Equal("XTTE0570", Err($"""<xsl:variable name="c" as="element(*, e:Person)"><xsl:copy-of select="{Ann}"/></xsl:variable>""", v));
        Assert.Equal("true true", Run($"""
            <xsl:variable name="c" as="element(*, e:Person)"><xsl:copy-of select="{Ann}" validation="preserve"/></xsl:variable>
            <xsl:value-of select="$c/e:age instance of element(*, e:Age), $c/@id instance of attribute(*, xs:ID)"/>
            """, v));
    }

    [Theory, MemberData(nameof(Versions))]
    public void Copy_of_strict_revalidates_and_lax_does_not_fail_on_unknown(XsltProcessorVersion v)
    {
        Assert.Equal("true", Run("""
            <xsl:variable name="r" as="element(e:root)"><xsl:copy-of select="/e:root" validation="strict"/></xsl:variable>
            <xsl:value-of select="$r/e:ages instance of element(*, e:Ages)"/>
            """, v));
        Assert.Equal("<undeclared/>", Run("""<xsl:variable name="t"><undeclared/></xsl:variable><xsl:copy-of select="$t/undeclared" validation="lax"/>""", v));
        Assert.Equal("XTTE1512", Err("""<xsl:variable name="t"><undeclared/></xsl:variable><xsl:copy-of select="$t/undeclared" validation="strict"/>""", v));
        Assert.Equal("XTTE1510", Err("""<xsl:variable name="t"><e:person><e:bogus/></e:person></xsl:variable><xsl:copy-of select="$t/e:person" validation="strict"/>""", v));
        Assert.Equal("XTTE1515", Err("""<xsl:variable name="t"><e:person><e:bogus/></e:person></xsl:variable><xsl:copy-of select="$t/e:person" validation="lax"/>""", v));
        Assert.Equal("XTTE1540", Err("""<xsl:variable name="t"><e:age>999</e:age></xsl:variable><xsl:copy-of select="$t/e:age" type="e:Age"/>""", v));
    }

    [Theory, MemberData(nameof(Versions))]
    public void Copy_of_a_document_node_validates_the_document(XsltProcessorVersion v)
    {
        Assert.Equal("true", Run("""
            <xsl:variable name="d" as="document-node()"><xsl:copy-of select="/" validation="strict"/></xsl:variable>
            <xsl:value-of select="$d/e:root/e:price instance of element(*, e:Money)"/>
            """, v));
        Assert.Equal("XTTE1550", Err("""<xsl:variable name="d"><a/><b/></xsl:variable><xsl:copy-of select="$d" validation="strict"/>""", v));
        Assert.Equal("XTTE1550", Err("""<xsl:variable name="d">text<e:person><e:name>x</e:name></e:person></xsl:variable><xsl:copy-of select="$d" validation="strict"/>""", v));
        // duplicate ID: an error for the document (XTTE1555), none for the element alone
        string dup = """<xsl:variable name="d"><e:root><e:person id="a"><e:name>x</e:name></e:person><e:person id="a"><e:name>y</e:name></e:person></e:root></xsl:variable>""";
        Assert.Equal("XTTE1555", Err(dup + """<xsl:copy-of select="$d" validation="strict"/>""", v));
        Assert.Null(Err(dup + """<xsl:copy-of select="$d/e:root" validation="strict"/>""", v));
    }

    [Theory, MemberData(nameof(Versions))]
    public void Copy_of_attributes_with_validation(XsltProcessorVersion v)
    {
        Assert.Equal("true", Run($"""
            <xsl:variable name="a" as="attribute(*, xs:ID)"><xsl:copy-of select="{Ann}/@id" validation="preserve"/></xsl:variable>
            <xsl:value-of select="$a instance of attribute(*, xs:ID)"/>
            """, v));
        Assert.Equal("XTTE1535", Err($"""<xsl:copy-of select="{Ann}/@id" type="e:Person"/>""", v));
        Assert.Equal("XTTE1512", Err($"""<x><xsl:copy-of select="{Ann}/@id" validation="strict"/></x>""", v));   // no global attribute declaration named id
    }

    [Theory, MemberData(nameof(Versions))]
    public void Preserve_of_namespace_sensitive_content_without_namespaces_is_0950(XsltProcessorVersion v)
    {
        var src = Validated("""<v:qn xmlns:v="urn:v" xmlns:p="urn:p">p:x</v:qn>""", Both);
        Assert.Equal("XTTE0950", Err("""<xsl:copy-of select="/v:qn" copy-namespaces="no" validation="preserve"/>""", v, source: src));
        Assert.Null(Err("""<xsl:copy-of select="/v:qn" copy-namespaces="yes" validation="preserve"/>""", v, source: src));
    }

    // ------------------------------------------------------------ xsl:copy

    [Theory, MemberData(nameof(Versions))]
    public void Copy_of_an_element_preserve_is_any_type_and_keeps_content_annotations(XsltProcessorVersion v) =>
        Assert.Equal("true true", Run($"""
            <xsl:variable name="c" as="element()"><xsl:for-each select="{Ann}"><xsl:copy validation="preserve"><xsl:sequence select="e:age"/></xsl:copy></xsl:for-each></xsl:variable>
            <xsl:value-of select="not($c instance of element(*, xs:untyped)) and $c instance of element(*, xs:anyType), $c/e:age instance of element(*, e:Age)"/>
            """, v));

    [Theory, MemberData(nameof(Versions))]
    public void Copy_strict_and_type_and_attributes(XsltProcessorVersion v)
    {
        Assert.Equal("true", Run($"""
            <xsl:variable name="c" as="element(*, e:Person)"><xsl:for-each select="{Ann}"><xsl:copy validation="strict"><e:name>x</e:name></xsl:copy></xsl:for-each></xsl:variable>
            <xsl:value-of select="$c instance of element(*, e:Person)"/>
            """, v));
        Assert.Equal("XTTE1510", Err($"""<xsl:for-each select="{Ann}"><xsl:copy validation="strict"/></xsl:for-each>""", v));
        Assert.Equal("XTTE1540", Err($"""<xsl:for-each select="{Ann}/e:age"><xsl:copy type="e:Code">41</xsl:copy></xsl:for-each>""", v));
        Assert.Equal("true", Run($"""
            <xsl:variable name="a" as="attribute(*, xs:ID)"><xsl:for-each select="{Ann}/@id"><xsl:copy validation="preserve"/></xsl:for-each></xsl:variable>
            <xsl:value-of select="$a instance of attribute(*, xs:ID)"/>
            """, v));
        Assert.Equal("XTTE1535", Err($"""<xsl:for-each select="{Ann}/@id"><xsl:copy type="e:Person"/></xsl:for-each>""", v));
    }

    [Theory, MemberData(nameof(Versions))]
    public void Copy_of_a_document_node_with_validation(XsltProcessorVersion v)
    {
        Assert.Equal("true", Run("""
            <xsl:variable name="d" as="document-node()"><xsl:for-each select="/"><xsl:copy validation="strict"><xsl:copy-of select="e:root"/></xsl:copy></xsl:for-each></xsl:variable>
            <xsl:value-of select="$d/e:root/e:ages instance of element(*, e:Ages)"/>
            """, v));
        Assert.Equal("XTTE1550", Err("""<xsl:for-each select="/"><xsl:copy validation="strict"><a/><b/></xsl:copy></xsl:for-each>""", v));
        Assert.Equal("true", Run("""
            <xsl:variable name="d" as="document-node()"><xsl:for-each select="/"><xsl:copy validation="preserve"><xsl:sequence select="e:root"/></xsl:copy></xsl:for-each></xsl:variable>
            <xsl:value-of select="$d/e:root/e:ages instance of element(*, e:Ages)"/>
            """, v));
    }

    // ------------------------------------------------------------ xsl:document

    [Theory, MemberData(nameof(Versions))]
    public void Xsl_document_validation(XsltProcessorVersion v)
    {
        Assert.Equal("true", Run("""
            <xsl:variable name="d" as="document-node()"><xsl:document validation="strict"><e:person><e:name>n</e:name></e:person></xsl:document></xsl:variable>
            <xsl:value-of select="$d/e:person instance of element(*, e:Person)"/>
            """, v));
        Assert.Equal("true", Run("""
            <xsl:variable name="d" as="document-node()"><xsl:document type="e:Person"><anything><e:name>n</e:name></anything></xsl:document></xsl:variable>
            <xsl:value-of select="$d/anything instance of element(*, e:Person)"/>
            """, v));
        Assert.Equal("XTTE1550", Err("""<xsl:document validation="strict"><a/><b/></xsl:document>""", v));
        Assert.Equal("XTTE1550", Err("""<xsl:document validation="lax"><xsl:text>t</xsl:text></xsl:document>""", v));
        Assert.Equal("XTTE1555", Err("""<xsl:document validation="strict"><e:root><e:person id="a"><e:name>x</e:name></e:person><e:person id="a"><e:name>y</e:name></e:person></e:root></xsl:document>""", v));
        Assert.Equal("XTTE1555", Err("""<xsl:document validation="strict"><v:uq><v:k>1</v:k><v:k>1</v:k></v:uq></xsl:document>""", v));
        Assert.Equal("XTTE1512", Err("""<xsl:document validation="strict"><nodecl/></xsl:document>""", v));
    }

    [Theory, MemberData(nameof(Versions))]
    public void Xsl_document_preserve_keeps_and_strip_removes_annotations(XsltProcessorVersion v)
    {
        Assert.Equal("true", Run($"""
            <xsl:variable name="d" as="document-node()"><xsl:document validation="preserve"><xsl:sequence select="{Ann}"/></xsl:document></xsl:variable>
            <xsl:value-of select="$d/e:person instance of element(*, e:Person)"/>
            """, v));
        Assert.Equal("false", Run($"""
            <xsl:variable name="d" as="document-node()"><xsl:document validation="strip"><xsl:sequence select="{Ann}"/></xsl:document></xsl:variable>
            <xsl:value-of select="$d/e:person instance of element(*, e:Person)"/>
            """, v));
    }

    // ------------------------------------------------------------ the copy rules of the content

    [Theory, MemberData(nameof(Versions))]
    public void Preserve_applies_to_the_direct_content_only(XsltProcessorVersion v)
    {
        Assert.Equal("true true true", Run($"""
            <xsl:variable name="o" as="element()"><xsl:element name="outer" validation="preserve"><xsl:sequence select="{Ann}"/></xsl:element></xsl:variable>
            <xsl:value-of select="not($o instance of element(*, xs:untyped)), $o/e:person instance of element(*, e:Person), $o instance of element(*, xs:anyType)"/>
            """, v));
        // a nested element without validation strips what its own content copies
        Assert.Equal("false", Run($"""
            <xsl:variable name="o" as="element()"><xsl:element name="outer" validation="preserve"><xsl:element name="inner"><xsl:sequence select="{Ann}"/></xsl:element></xsl:element></xsl:variable>
            <xsl:value-of select="$o/inner/e:person instance of element(*, e:Person)"/>
            """, v));
        // the default is strip
        Assert.Equal("false", Run($"""
            <xsl:variable name="o" as="element()"><xsl:element name="outer"><xsl:sequence select="{Ann}"/></xsl:element></xsl:variable>
            <xsl:value-of select="$o/e:person instance of element(*, e:Person)"/>
            """, v));
    }

    [Theory, MemberData(nameof(Versions))]
    public void The_implicit_document_of_a_variable_preserves_annotations(XsltProcessorVersion v) =>
        Assert.Equal("true", Run($"""
            <xsl:variable name="t"><xsl:sequence select="{Ann}"/></xsl:variable>
            <xsl:value-of select="$t/e:person instance of element(*, e:Person)"/>
            """, v));

    [Theory, MemberData(nameof(Versions))]
    public void Annotations_survive_the_buffer_of_try_and_on_empty(XsltProcessorVersion v)
    {
        if (v != XsltProcessorVersion.Xslt30) return;
        Assert.Equal("true", Run($"""
            <xsl:variable name="c" as="element(*, e:Person)"><xsl:try><xsl:copy-of select="{Ann}" validation="preserve"/><xsl:catch><caught/></xsl:catch></xsl:try></xsl:variable>
            <xsl:value-of select="$c instance of element(*, e:Person)"/>
            """, v));
        Assert.Equal("true", Run($"""
            <xsl:variable name="c" as="element(*, e:Person)"><xsl:copy-of select="{Ann}" validation="preserve"/><xsl:on-empty><none/></xsl:on-empty></xsl:variable>
            <xsl:value-of select="$c instance of element(*, e:Person)"/>
            """, v));
    }

    // ------------------------------------------------------------ default-validation

    [Theory, MemberData(nameof(Versions))]
    public void Default_validation_applies_to_instructions_without_validation(XsltProcessorVersion v)
    {
        string copy = $"""
            <xsl:variable name="c" as="element(*, e:Person)"><xsl:copy-of select="{Ann}"/></xsl:variable>
            <xsl:value-of select="$c instance of element(*, e:Person)"/>
            """;
        Assert.Equal("true", Run(copy, v, "default-validation=\"preserve\""));
        Assert.Equal("XTTE0570", Err(copy, v, "default-validation=\"strip\""));
        Assert.Equal("XTTE0570", Err(copy, v));
        // an explicit validation wins
        Assert.Equal("XTTE0570", Err(copy.Replace("<xsl:copy-of ", "<xsl:copy-of validation=\"strip\" "), v, "default-validation=\"preserve\""));
        Assert.Equal("true", Run(copy.Replace("<xsl:copy-of ", "<xsl:copy-of validation=\"preserve\" "), v, "default-validation=\"strip\""));
    }

    [Theory, MemberData(nameof(Versions))]
    public void Default_validation_allows_only_preserve_and_strip(XsltProcessorVersion v)
    {
        // the permitted values are preserve and strip (W3C attr/validation/validation-0110 expects XTSE0020 for strict)
        Assert.Equal("XTSE0020", Err("""<x/>""", v, "default-validation=\"strict\""));
        Assert.Equal("XTSE0020", Err("""<x/>""", v, "default-validation=\"lax\""));
        Assert.Equal("XTSE0020", Err("""<x/>""", v, "default-validation=\"sometimes\""));
        Assert.Equal("<x/>", Run("""<x/>""", v, "default-validation=\"strip\""));
    }

    [Fact]
    public void Default_validation_on_an_element_of_a_3_0_stylesheet_has_the_scope_of_that_element()
    {
        var v = XsltProcessorVersion.Xslt30;
        string body = $"""
            <xsl:variable name="in"><xsl:if test="true()" default-validation="preserve"><xsl:copy-of select="{Ann}"/></xsl:if></xsl:variable>
            <xsl:variable name="out"><xsl:copy-of select="{Ann}"/></xsl:variable>
            <xsl:value-of select="$in/e:person instance of element(*, e:Person), $out/e:person instance of element(*, e:Person)"/>
            """;
        Assert.Equal("true false", Run(body, v));
        // and on a literal result element
        Assert.Equal("true", Run($"""
            <xsl:variable name="in"><a xsl:default-validation="preserve"><xsl:copy-of select="{Ann}"/></a></xsl:variable>
            <xsl:value-of select="$in/a/e:person instance of element(*, e:Person)"/>
            """, v));
    }

    // ------------------------------------------------------------ xsl:validate

    [Fact]
    public void Xsl_validate_strict_by_default_and_with_type_and_validation()
    {
        var v = XsltProcessorVersion.Xslt30;
        Assert.Equal("true", Run("""
            <xsl:variable name="p" as="element(*, e:Person)"><xsl:validate><e:person><e:name>x</e:name></e:person></xsl:validate></xsl:variable>
            <xsl:value-of select="$p instance of element(*, e:Person)"/>
            """, v));
        Assert.Equal("true", Run("""
            <xsl:variable name="a" as="element(*, e:Age)"><xsl:validate type="e:Age"><e:age>5</e:age></xsl:validate></xsl:variable>
            <xsl:value-of select="$a instance of element(*, e:Age)"/>
            """, v));
        Assert.Equal("true", Run("""
            <xsl:variable name="d" as="document-node()"><xsl:validate validation="strict"><xsl:document><e:person><e:name>x</e:name></e:person></xsl:document></xsl:validate></xsl:variable>
            <xsl:value-of select="$d/e:person instance of element(*, e:Person)"/>
            """, v));
        Assert.Equal("XTTE1540", Err("""<xsl:validate type="e:Age"><e:age>500</e:age></xsl:validate>""", v));
        Assert.Equal("XTTE1510", Err("""<xsl:validate><e:person><e:bogus/></e:person></xsl:validate>""", v));
        Assert.Equal("XTTE1512", Err("""<xsl:validate><nodecl/></xsl:validate>""", v));
        Assert.Equal("XTTE1515", Err("""<xsl:validate validation="lax"><e:person><e:bogus/></e:person></xsl:validate>""", v));
        Assert.Equal("XTTE1550", Err("""<xsl:validate><a/><b/></xsl:validate>""", v));
        Assert.Equal("XTTE1550", Err("""<xsl:validate><xsl:text>t</xsl:text></xsl:validate>""", v));
        Assert.Equal("XTSE1505", Err("""<xsl:validate type="e:Age" validation="strict"><e:age>5</e:age></xsl:validate>""", v));
        Assert.Equal("<nodecl/>", Run("""<xsl:validate validation="lax"><nodecl/></xsl:validate>""", v));
    }

    [Fact]
    public void Xsl_validate_strip_and_preserve()
    {
        var v = XsltProcessorVersion.Xslt30;
        Assert.Equal("false", Run($"""
            <xsl:variable name="p"><xsl:validate validation="strip"><xsl:sequence select="{Ann}"/></xsl:validate></xsl:variable>
            <xsl:value-of select="$p/e:person instance of element(*, e:Person)"/>
            """, v));
        Assert.Equal("true", Run($"""
            <xsl:variable name="p" as="element(*, e:Person)"><xsl:validate validation="preserve"><xsl:sequence select="{Ann}"/></xsl:validate></xsl:variable>
            <xsl:value-of select="$p instance of element(*, e:Person)"/>
            """, v));
    }

    [Fact]
    public void Xsl_validate_does_not_exist_in_a_2_0_stylesheet() =>
        Assert.NotNull(Err("""<xsl:validate><a/></xsl:validate>""", XsltProcessorVersion.Xslt20));

    // ------------------------------------------------------------ xsl:result-document

    private static (string? Code, List<(string Uri, XdmResult Result)> Results) Results(string body, XsltProcessorVersion v)
    {
        var results = new List<(string, XdmResult)>();
        try
        {
            var t = T.Compile(Sh(body, v), Aware(Both, v)).CreateTransformation();
            t.InitialContextItem = Validated();
            t.ResultDocumentHandler = (uri, r) => results.Add((uri.AbsoluteUri, r));
            t.Transform();
            return (null, results);
        }
        catch (XPathErrorException e) { return (e.ErrorCode, results); }
    }

    [Theory, MemberData(nameof(Versions))]
    public void Xsl_result_document_validation(XsltProcessorVersion v)
    {
        var (code, results) = Results("""<xsl:result-document href="file:///out/a.xml" validation="strict"><v:withdef/></xsl:result-document>""", v);
        Assert.Null(code);
        var text = Assert.Single(results).Result.Serialize();
        Assert.Contains("a=\"dflt\"", text);   // the validated tree is what is written: defaults inserted
        Assert.Equal("XTTE1512", Results("""<xsl:result-document href="file:///out/b.xml" validation="strict"><nodecl/></xsl:result-document>""", v).Code);
        Assert.Equal("XTTE1510", Results("""<xsl:result-document href="file:///out/c.xml" validation="strict"><e:person><e:bogus/></e:person></xsl:result-document>""", v).Code);
        Assert.Equal("XTTE1515", Results("""<xsl:result-document href="file:///out/d.xml" validation="lax"><e:person><e:bogus/></e:person></xsl:result-document>""", v).Code);
        Assert.Equal("XTTE1540", Results("""<xsl:result-document href="file:///out/e.xml" type="e:Age"><e:age>999</e:age></xsl:result-document>""", v).Code);
        Assert.Equal("XTTE1550", Results("""<xsl:result-document href="file:///out/f.xml" validation="strict"><a/><b/></xsl:result-document>""", v).Code);
        Assert.Equal("XTTE1510", Results("""<xsl:result-document href="file:///out/g.xml" validation="strict"><v:uq><v:k>1</v:k><v:k>1</v:k></v:uq></xsl:result-document>""", v).Code);   // the W3C tests expect XTTE1510 for the result tree
        Assert.Null(Results("""<xsl:result-document href="file:///out/h.xml" validation="preserve"><x/></xsl:result-document>""", v).Code);
    }

    // ------------------------------------------------------------ xsl:source-document

    [Fact]
    public void Xsl_source_document_validation()
    {
        string dir = Path.Combine(Path.GetTempPath(), "sc9-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Combine(dir, "good.xml"), """<e:root xmlns:e="urn:e"><e:ages>1 2</e:ages></e:root>""");
            File.WriteAllText(Path.Combine(dir, "bad.xml"), """<e:root xmlns:e="urn:e"><e:ages>x</e:ages></e:root>""");
            string baseUri = new Uri(Path.Combine(dir, "main.xsl")).AbsoluteUri;
            string Go(string attrs, string file)
            {
                string xsl = Sheet($"""<xsl:template match="/"><xsl:source-document href="{file}" {attrs}><xsl:value-of select="e:root/e:ages instance of element(*, e:Ages)"/></xsl:source-document></xsl:template>""", "3.0");
                var t = T.Compile(xsl, Aware(TestSchema, XsltProcessorVersion.Xslt30), baseUri).CreateTransformation();
                t.InitialContextItem = Validated();
                var r = t.Transform();
                return r.Serialize(r.Serialization with { OmitXmlDeclaration = true });
            }
            Assert.Equal("false", Go("", "good.xml"));
            Assert.Equal("true", Go("validation=\"strict\"", "good.xml"));
            Assert.Equal("true", Go("validation=\"lax\"", "good.xml"));
            Assert.Equal("false", Go("validation=\"strip\"", "good.xml"));
            var ex = Assert.Throws<XsltDynamicException>(() => Go("validation=\"strict\"", "bad.xml"));
            Assert.Equal("XTTE1510", ex.ErrorCode);
            // default-validation has no effect on xsl:source-document
            string xsl2 = Sheet("""<xsl:template match="/"><xsl:source-document href="good.xml"><xsl:value-of select="e:root/e:ages instance of element(*, e:Ages)"/></xsl:source-document></xsl:template>""", "3.0", "default-validation=\"preserve\"");
            var t2 = T.Compile(xsl2, Aware(TestSchema, XsltProcessorVersion.Xslt30), baseUri).CreateTransformation();
            t2.InitialContextItem = Validated();
            var r2 = t2.Transform();
            Assert.Equal("false", r2.Serialize(r2.Serialization with { OmitXmlDeclaration = true }));
        }
        finally { Directory.Delete(dir, true); }
    }

    // ------------------------------------------------------------ errors are catchable, XSEC is not

    [Fact]
    public void A_type_error_of_validation_is_caught_by_xsl_try()
    {
        string body = """<xsl:try><xsl:copy-of select="()" validation="strict"/><e:person xsl:validation="strict"><e:bogus/></e:person><xsl:catch errors="*"><xsl:value-of select="local-name-from-QName($err:code)"/></xsl:catch></xsl:try>""";
        Assert.Equal("XTTE1510", Run(body, XsltProcessorVersion.Xslt30, "xmlns:err=\"http://www.w3.org/2005/xqt-errors\""));
    }

    // ------------------------------------------------------------ built-in rules, strip-space, output state, limits

    [Fact]
    public void The_built_in_deep_copy_rule_is_copy_of_with_preserve()
    {
        string xsl = Sheet("""
            <xsl:mode on-no-match="deep-copy"/>
            <xsl:template match="/"><xsl:variable name="c" as="element(*, e:Person)"><xsl:apply-templates select="/e:root/e:person[1]"/></xsl:variable>
              <xsl:value-of select="$c instance of element(*, e:Person), $c/e:age instance of element(*, e:Age)"/></xsl:template>
            """, "3.0");
        Assert.Equal("true true", Out(xsl, Aware(TestSchema, XsltProcessorVersion.Xslt30)));
    }

    [Fact]
    public void The_built_in_shallow_copy_rule_is_copy_with_preserve()
    {
        string xsl = Sheet("""
            <xsl:mode on-no-match="shallow-copy"/>
            <xsl:template match="/"><xsl:variable name="c" as="element()"><xsl:apply-templates select="/e:root/e:person[1]"/></xsl:variable>
              <xsl:value-of select="not($c instance of element(*, xs:untyped)), $c/@id instance of attribute(*, xs:ID)"/></xsl:template>
            """, "3.0");
        Assert.Equal("true true", Out(xsl, Aware(TestSchema, XsltProcessorVersion.Xslt30)));
    }

    [Theory, MemberData(nameof(Versions))]
    public void Strip_space_keeps_the_annotations_of_a_validated_source(XsltProcessorVersion v)
    {
        string xsl = Sheet("""<xsl:strip-space elements="*"/><xsl:template match="/"><xsl:value-of select="/e:root/e:person[1] instance of element(*, e:Person)"/></xsl:template>""", Version(v));
        Assert.Equal("true", Out(xsl, Aware(TestSchema, v)));
    }

    [Fact]
    public void A_result_document_inside_an_element_under_preserve_is_still_in_final_output_state()
    {
        var v = XsltProcessorVersion.Xslt30;
        var (code, results) = Results("""<out xsl:default-validation="preserve"><xsl:result-document href="file:///out/p.xml"><r/></xsl:result-document></out>""", v);
        Assert.Null(code);
        Assert.Single(results);
        // inside a validating element it is temporary output state, as inside any variable
        Assert.Equal("XTDE1480", Results("""<e:person xsl:validation="strict"><xsl:result-document href="file:///out/q.xml"><r/></xsl:result-document></e:person>""", v).Code);
    }

    [Fact]
    public void The_step_budget_applies_to_validation_and_its_error_is_not_catchable()
    {
        var v = XsltProcessorVersion.Xslt30;
        string body = """<xsl:try><xsl:for-each select="1 to 100000"><e:age xsl:type="e:Age">5</e:age></xsl:for-each><xsl:catch errors="*">caught</xsl:catch></xsl:try>""";
        var t = T.Compile(Sh(body, v), Aware(Both, v)).CreateTransformation();
        t.InitialContextItem = Validated();
        t.Security = new SecurityPolicyBuilder { Limits = new SecurityLimits { MaxSteps = 5000 } };
        var ex = Assert.ThrowsAny<XPathErrorException>(() => t.Transform());
        Assert.Equal("XSEC0003", ex.ErrorCode);
    }

    // ------------------------------------------------------------ the basic processor is unchanged

    [Theory, MemberData(nameof(Versions))]
    public void Without_schema_awareness_validation_and_type_stay_1660(XsltProcessorVersion v)
    {
        var options = new XsltCompilerOptions { ProcessorVersion = v };
        string Code(string body, string attrs = "")
        {
            try { T.Compile(Sh(body, v, attrs), options); return "ok"; }
            catch (XPathErrorException e) { return e.ErrorCode; }
        }
        Assert.Equal("XTSE1660", Code("""<xsl:element name="a" validation="strict"/>"""));
        Assert.Equal("XTSE1660", Code("""<xsl:element name="a" type="xs:integer"/>"""));
        Assert.Equal("XTSE1660", Code("""<xsl:copy-of select="." validation="strict"/>"""));
        Assert.Equal("XTSE1660", Code("""<xsl:document validation="strict"/>"""));
        Assert.Equal("XTSE1660", Code("""<xsl:result-document validation="strict"/>"""));
        Assert.Equal("XTSE1660", Code("""<xsl:attribute name="a" type="xs:integer">1</xsl:attribute>"""));
        Assert.Equal("XTSE1660", Code("""<a xsl:type="xs:integer"/>"""));
        Assert.Equal("XTSE1660", Code("<x/>", "default-validation=\"strict\""));
        Assert.Equal("ok", Code("""<xsl:element name="a" validation="strip"/>"""));
    }

    [Fact]
    public void Without_schema_awareness_xsl_validate_needs_strip_preserve_or_lax()
    {
        var options = new XsltCompilerOptions { ProcessorVersion = XsltProcessorVersion.Xslt30 };
        string Code(string body)
        {
            try { T.Compile(Sh(body, XsltProcessorVersion.Xslt30), options); return "ok"; }
            catch (XPathErrorException e) { return e.ErrorCode; }
        }
        Assert.Equal("XTSE1660", Code("""<xsl:validate><a/></xsl:validate>"""));
        Assert.Equal("XTSE1660", Code("""<xsl:validate type="xs:integer"><a/></xsl:validate>"""));
        Assert.Equal("ok", Code("""<xsl:validate validation="strip"><a/></xsl:validate>"""));
    }
}
