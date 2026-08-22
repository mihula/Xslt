using Xslt.Schema;
using Xslt.Schema.Loading;
using Xslt.XPath.Security;
using static Xslt.Transform.Tests.Schema.SchemaTestKit;

namespace Xslt.Transform.Tests.Schema;

/// <summary>SC8: <c>xsl:import-schema</c> in its three forms, the options, and the error codes of the declaration.</summary>
public class ImportSchemaTests
{
    private const string InlineImport = """
        <xsl:import-schema namespace="urn:i">
          <xs:schema targetNamespace="urn:i"><xs:simpleType name="Even"><xs:restriction base="xs:integer"><xs:pattern value="[0-9]*[02468]"/></xs:restriction></xs:simpleType></xs:schema>
        </xsl:import-schema>
        """;

    private static string UsesInline(string extra = "") => Sheet(InlineImport + $$"""
        <xsl:template match="/"><out>{{extra}}<xsl:value-of select="(8 cast as i:Even) instance of i:Even"/></out></xsl:template>
        """, attrs: "xmlns:i=\"urn:i\"");

    // ---- SchemaAware = false keeps today's behaviour ----

    [Fact]
    public void Basic_processor_still_rejects_import_schema() => Assert.Equal("XTSE1650", T.Code(UsesInline()));

    [Fact]
    public void Basic_processor_still_rejects_the_type_attribute() =>
        Assert.Equal("XTSE1660", T.Code(Sheet("""<xsl:template match="/"><xsl:element name="a" type="xs:integer">1</xsl:element></xsl:template>""")));

    [Fact]
    public void Basic_processor_is_not_schema_aware() =>
        Assert.Equal("no", T.Do("""<xsl:value-of select="system-property('xsl:is-schema-aware')"/>"""));

    [Fact]
    public void SchemaSet_without_SchemaAware_is_ignored() =>
        Assert.Equal("no", T.Out(Sheet("""<xsl:template match="/"><xsl:value-of select="system-property('xsl:is-schema-aware')"/></xsl:template>"""), options: new XsltCompilerOptions { SchemaSet = TestSchema }));

    // ---- the three forms ----

    [Theory]
    [InlineData(XsltProcessorVersion.Xslt20)]
    [InlineData(XsltProcessorVersion.Xslt30)]
    public void Inline_schema_defines_types_for_the_whole_stylesheet(XsltProcessorVersion v)
    {
        string xsl = UsesInline().Replace("version=\"2.0\"", $"version=\"{Version(v)}\"");
        Assert.Equal("<out>true</out>", Out(xsl, Aware(version: v)));
    }

    [Fact]
    public void Inline_schema_gives_is_schema_aware_yes()
    {
        string xsl = Sheet(InlineImport + """<xsl:template match="/"><xsl:value-of select="system-property('xsl:is-schema-aware')"/></xsl:template>""");
        Assert.Equal("yes", Out(xsl, Aware()));
    }

    [Fact]
    public void Schema_location_is_read_through_the_resolver()
    {
        const string xsd = """<xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema" targetNamespace="urn:i"><xs:simpleType name="Even"><xs:restriction base="xs:integer"/></xs:simpleType></xs:schema>""";
        var o = Aware();
        o.SchemaResolver = (uri, _) => uri.AbsoluteUri == "file:///test/schemas/i.xsd" ? Stream(xsd) : null;
        string xsl = Sheet("""<xsl:import-schema namespace="urn:i" schema-location="schemas/i.xsd"/><xsl:template match="/"><xsl:value-of select="type-available('i:Even')"/></xsl:template>""", attrs: "xmlns:i=\"urn:i\"");
        Assert.Equal("true", Out(xsl, o));
    }

    [Fact]
    public void Schema_location_is_read_from_a_file()
    {
        string dir = Path.Combine(Path.GetTempPath(), "sc8-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Combine(dir, "i.xsd"), """<xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema" targetNamespace="urn:i"><xs:simpleType name="Even"><xs:restriction base="xs:integer"/></xs:simpleType></xs:schema>""");
            string xsl = Sheet("""<xsl:import-schema schema-location="i.xsd"/><xsl:template match="/"><xsl:value-of select="type-available('i:Even')"/></xsl:template>""", attrs: "xmlns:i=\"urn:i\"");
            var t = T.Compile(xsl, Aware(), new Uri(Path.Combine(dir, "main.xsl")).AbsoluteUri).CreateTransformation();
            t.InitialContextItem = Validated();
            var r = t.Transform();
            Assert.Equal("true", r.Serialize(r.Serialization with { OmitXmlDeclaration = true }));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void Namespace_only_import_uses_the_resolver()
    {
        const string xsd = """<xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema" targetNamespace="urn:i"><xs:simpleType name="Even"><xs:restriction base="xs:integer"/></xs:simpleType></xs:schema>""";
        var o = Aware();
        o.SchemaResolver = (uri, ns) => ns == "urn:i" ? Stream(xsd) : null;
        string xsl = Sheet("""<xsl:import-schema namespace="urn:i"/><xsl:template match="/"><xsl:value-of select="type-available('i:Even')"/></xsl:template>""", attrs: "xmlns:i=\"urn:i\"");
        Assert.Equal("true", Out(xsl, o));
    }

    [Fact]
    public void Namespace_only_import_of_an_unknown_namespace_is_not_an_error_by_itself()
    {
        // XSLT 3.0 section 3.16: only a reference to a name that was not imported is an error.
        Assert.Null(Code(Sheet("""<xsl:import-schema namespace="urn:nowhere"/><xsl:template match="/"><out/></xsl:template>"""), Aware()));
        Assert.Equal("XPST0051", Code(Sheet("""<xsl:import-schema namespace="urn:nowhere"/><xsl:variable name="a" as="n:T" select="1"/><xsl:template match="/"><out/></xsl:template>""", attrs: "xmlns:n=\"urn:nowhere\""), Aware()));
    }

    [Fact]
    public void Namespace_already_in_the_host_set_is_not_imported_again()
    {
        string xsl = Sheet("""<xsl:import-schema namespace="urn:e"/><xsl:template match="/"><xsl:value-of select="type-available('e:Age')"/></xsl:template>""");
        Assert.Equal("true", Out(xsl, Aware(TestSchema)));
    }

    [Fact]
    public void Imported_schema_adds_to_the_host_set()
    {
        string xsl = Sheet(InlineImport + """<xsl:template match="/"><xsl:value-of select="type-available('i:Even'), type-available('e:Age'), type-available('xs:positiveInteger')"/></xsl:template>""", attrs: "xmlns:i=\"urn:i\"");
        Assert.Equal("true true true", Out(xsl, Aware(TestSchema)));
    }

    // ---- errors ----

    [Fact]
    public void Inline_schema_with_schema_location_is_XTSE0215() =>
        Assert.Equal("XTSE0215", Code(Sheet("""<xsl:import-schema schema-location="x.xsd"><xs:schema targetNamespace="urn:i"/></xsl:import-schema><xsl:template match="/"><out/></xsl:template>"""), Aware()));

    [Fact]
    public void Namespace_conflicting_with_the_inline_target_namespace_is_XTSE0215() =>
        Assert.Equal("XTSE0215", Code(Sheet("""<xsl:import-schema namespace="urn:other"><xs:schema targetNamespace="urn:i"/></xsl:import-schema><xsl:template match="/"><out/></xsl:template>"""), Aware()));

    [Fact]
    public void Invalid_inline_schema_is_XTSE0220() =>
        Assert.Equal("XTSE0220", Code(Sheet("""
            <xsl:import-schema><xs:schema targetNamespace="urn:i"><xs:element name="a"/><xs:element name="a"/></xs:schema></xsl:import-schema>
            <xsl:template match="/"><out/></xsl:template>
            """), Aware()));

    [Fact]
    public void Content_other_than_a_schema_is_XTSE0010() =>
        Assert.Equal("XTSE0010", Code(Sheet("""<xsl:import-schema namespace="urn:i"><a/></xsl:import-schema><xsl:template match="/"><out/></xsl:template>"""), Aware()));

    [Fact]
    public void Import_without_namespace_or_location_imports_the_no_namespace_schema_if_there_is_one() =>
        Assert.Null(Code(Sheet("""<xsl:import-schema/><xsl:template match="/"><out/></xsl:template>"""), Aware()));

    [Fact]
    public void A_zero_length_namespace_is_invalid() =>
        Assert.Equal("XTSE0020", Code(Sheet("""<xsl:import-schema namespace=""/><xsl:template match="/"><out/></xsl:template>"""), Aware()));

    [Fact]
    public void Missing_schema_document_is_not_an_error_by_itself() =>
        Assert.Null(Code(Sheet("""<xsl:import-schema schema-location="missing.xsd"/><xsl:template match="/"><out/></xsl:template>"""), Aware()));

    [Fact]
    public void Schema_document_with_another_target_namespace_than_the_namespace_attribute_is_XTSE0220()
    {
        var o = Aware();
        o.SchemaResolver = (_, _) => Stream("""<xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema" targetNamespace="urn:i"/>""");
        Assert.Equal("XTSE0220", Code(Sheet("""<xsl:import-schema schema-location="i.xsd" namespace="urn:other"/><xsl:template match="/"><out/></xsl:template>"""), o));
        Assert.Null(Code(Sheet("""<xsl:import-schema schema-location="i.xsd" namespace="urn:i"/><xsl:template match="/"><out/></xsl:template>"""), o));
    }

    [Fact]
    public void Denied_schema_location_is_XSEC0001()
    {
        var o = Aware();
        o.Security.FileAccess = FileAccessMode.Deny;
        Assert.Equal("XSEC0001", Code(Sheet("""<xsl:import-schema schema-location="file:///etc/i.xsd"/><xsl:template match="/"><out/></xsl:template>"""), o));
    }

    [Fact]
    public void Only_the_import_with_the_highest_precedence_is_used_for_a_namespace()
    {
        var files = new Dictionary<string, string>
        {
            ["file:///test/lib.xsl"] = Sheet("""<xsl:import-schema><xs:schema targetNamespace="urn:i"><xs:simpleType name="A"><xs:restriction base="xs:string"/></xs:simpleType></xs:schema></xsl:import-schema>"""),
        };
        var o = T.Resolver(files);
        o.SchemaAware = true;
        string xsl = Sheet("""
            <xsl:import href="lib.xsl"/>
            <xsl:import-schema><xs:schema targetNamespace="urn:i"><xs:simpleType name="B"><xs:restriction base="xs:string"/></xs:simpleType></xs:schema></xsl:import-schema>
            <xsl:template match="/"><xsl:value-of select="type-available('i:A'), type-available('i:B')"/></xsl:template>
            """, attrs: "xmlns:i=\"urn:i\"");
        Assert.Equal("false true", Out(xsl, o));
    }

    // ---- type attribute ----

    [Fact]
    public void Unknown_type_attribute_is_XTSE1520() =>
        Assert.Equal("XTSE1520", Code(Sheet("""<xsl:template match="/"><xsl:element name="a" type="e:Nope">1</xsl:element></xsl:template>"""), Aware(TestSchema)));

    [Fact]
    public void Undeclared_prefix_in_the_type_attribute_is_XTSE1520() =>
        Assert.Equal("XTSE1520", Code(Sheet("""<xsl:template match="/"><xsl:element name="a" type="zz:Age">1</xsl:element></xsl:template>"""), Aware(TestSchema)));

    [Fact]
    public void Complex_type_on_xsl_attribute_is_XTSE1530() =>
        Assert.Equal("XTSE1530", Code(Sheet("""<xsl:template match="/"><out><xsl:attribute name="a" type="e:Person">1</xsl:attribute></out></xsl:template>"""), Aware(TestSchema)));

    [Fact]
    public void Type_and_validation_together_are_XTSE1505() =>
        Assert.Equal("XTSE1505", Code(Sheet("""<xsl:template match="/"><xsl:element name="a" type="e:Age" validation="strict">1</xsl:element></xsl:template>"""), Aware(TestSchema)));

    [Fact]
    public void A_valid_type_attribute_is_honoured_since_SC9() =>
        Assert.Null(Code(Sheet("""<xsl:template match="/"><xsl:element name="a" type="e:Age">1</xsl:element></xsl:template>"""), Aware(TestSchema)));

    // ---- system-property and type-available ----

    [Fact]
    public void SchemaAware_without_a_schema_set_reports_no() =>
        Assert.Equal("no", Out(Sheet("""<xsl:template match="/"><xsl:value-of select="system-property('xsl:is-schema-aware')"/></xsl:template>"""), Aware()));

    [Fact]
    public void SchemaAware_with_a_schema_set_reports_yes() =>
        Assert.Equal("yes", Out(Sheet("""<xsl:template match="/"><xsl:value-of select="system-property('xsl:is-schema-aware')"/></xsl:template>"""), Aware(TestSchema)));

    [Fact]
    public void System_property_in_use_when_sees_the_host_set()
    {
        string xsl = Sheet("""<xsl:variable name="v" select="system-property('xsl:is-schema-aware')" use-when="system-property('xsl:is-schema-aware') = 'yes'"/><xsl:template match="/"><xsl:value-of select="$v"/></xsl:template>""");
        Assert.Equal("yes", Out(xsl, Aware(TestSchema)));
    }

    [Fact]
    public void Type_available_knows_schema_types_and_only_with_the_schema()
    {
        string xsl = Sheet("""<xsl:template match="/"><xsl:value-of select="type-available('e:Age'), type-available('e:Person'), type-available('e:Nope'), type-available('xs:NMTOKEN')"/></xsl:template>""");
        Assert.Equal("true true false true", Out(xsl, Aware(TestSchema)));
        Assert.Equal("false false false false", T.Out(xsl));
    }

    [Fact]
    public void Type_available_in_use_when_sees_the_host_set()
    {
        string xsl = Sheet("""<xsl:variable name="v" select="1" use-when="type-available('e:Age')"/><xsl:template match="/"><xsl:value-of select="$v"/></xsl:template>""", "3.0");
        Assert.Equal("1", Out(xsl, Aware(TestSchema, XsltProcessorVersion.Xslt30)));
    }

    [Fact]
    public void Explicit_package_imports_its_own_schema()
    {
        string xsl = $"""
            <xsl:package xmlns:xsl="{T.XslNs}" xmlns:xs="http://www.w3.org/2001/XMLSchema" xmlns:i="urn:i" name="urn:pkg" package-version="1.0" version="3.0" exclude-result-prefixes="#all">
              <xsl:import-schema><xs:schema targetNamespace="urn:i"><xs:simpleType name="Even"><xs:restriction base="xs:integer"/></xs:simpleType></xs:schema></xsl:import-schema>
              <xsl:mode/>
              <xsl:template match="/"><xsl:value-of select="type-available('i:Even'), system-property('xsl:is-schema-aware')"/></xsl:template>
            </xsl:package>
            """;
        Assert.Equal("true yes", Out(xsl, Aware(version: XsltProcessorVersion.Xslt30)));
    }

    [Fact]
    public void The_security_policy_applies_to_the_schema_location()
    {
        var o = Aware();
        o.Security.FileAccess = FileAccessMode.BaseRelative;   // below the directory of the stylesheet only
        string xsl = Sheet("""<xsl:import-schema schema-location="file:///etc/other/i.xsd"/><xsl:template match="/"><out/></xsl:template>""");
        Assert.Equal("XSEC0001", Code(xsl, o));
        // a trusted host resolver is not subject to the policy
        o.SchemaResolver = (_, _) => Stream("""<xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema" targetNamespace="urn:i"/>""");
        Assert.Null(Code(xsl, o));
    }

    // ---- the read roots of the policy are not widened by xml:base ----

    [Fact]
    public void Xml_base_on_the_declaration_does_not_widen_the_read_roots() =>
        Assert.Equal("XSEC0001", Code(Sheet("""<xsl:import-schema xml:base="file:///etc/" schema-location="x.xsd"/><xsl:template match="/"><out/></xsl:template>"""), Aware()));

    [Fact]
    public void Xml_base_on_the_stylesheet_does_not_widen_the_read_roots() =>
        Assert.Equal("XSEC0001", Code(Sheet("""<xsl:import-schema schema-location="x.xsd"/><xsl:template match="/"><out/></xsl:template>""", attrs: "xml:base=\"file:///etc/\""), Aware()));

    [Fact]
    public void A_denied_import_hint_inside_a_schema_aborts_with_XSEC0001() =>
        Assert.Equal("XSEC0001", Code(Sheet("""
            <xsl:import-schema><xs:schema targetNamespace="urn:i"><xs:import namespace="urn:o" schemaLocation="file:///etc/other/o.xsd"/></xs:schema></xsl:import-schema>
            <xsl:template match="/"><out/></xsl:template>
            """), Aware()));

    // ---- default-validation under SchemaAware (SC9: only preserve and strip) ----

    [Theory]
    [InlineData("strip", null)]
    [InlineData("preserve", null)]
    [InlineData("strict", "XTSE0020")]   // since SC9 the specification's rule: only preserve and strip are permitted
    [InlineData("lax", "XTSE0020")]
    public void Default_validation_values_since_SC9(string value, string? code) =>
        Assert.Equal(code, Code(Sheet("""<xsl:template match="/"><out/></xsl:template>""", attrs: $"default-validation=\"{value}\""), Aware(TestSchema)));
}
