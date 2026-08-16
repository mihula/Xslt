using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;
using static Xslt.Transform.Tests.Schema.SchemaTestKit;

namespace Xslt.Transform.Tests.Schema;

/// <summary>SC8 end to end with the real loader and validator: schema types in <c>as</c>, patterns with schema kind tests, typed atomization in the XSLT instructions.</summary>
public class SchemaTypesInXsltTests
{
    public static IEnumerable<object[]> Versions => [[XsltProcessorVersion.Xslt20], [XsltProcessorVersion.Xslt30]];

    private static string Run(string body, XsltProcessorVersion v, string attrs = "") =>
        Out(Sheet(body, Version(v), attrs), Aware(TestSchema, v));

    // ---- patterns ----

    private const string PatternSheet = """
        <xsl:template match="/e:root"><out><xsl:apply-templates select="e:person | e:employee"/></out></xsl:template>
        <xsl:template match="schema-element(e:person)"><se><xsl:value-of select="e:name"/></se></xsl:template>
        <xsl:template match="element(*, e:Employee)"><emp><xsl:value-of select="e:name"/></emp></xsl:template>
        """;

    [Theory, MemberData(nameof(Versions))]
    public void Schema_element_and_typed_element_patterns_match_annotated_nodes(XsltProcessorVersion v)
    {
        // employee: matches schema-element(e:person) (substitution group member, type derived) and element(*, e:Employee): priority 0.25 against 0, the schema-element rule wins.
        Assert.Equal("<out><se>Ann</se><se>Bob</se></out>", Run(PatternSheet, v));
    }

    [Theory, MemberData(nameof(Versions))]
    public void Explicit_priority_selects_the_typed_pattern(XsltProcessorVersion v)
    {
        string body = PatternSheet.Replace("""match="element(*, e:Employee)">""", """match="element(*, e:Employee)" priority="1">""");
        Assert.Equal("<out><se>Ann</se><emp>Bob</emp></out>", Run(body, v));
    }

    [Theory, MemberData(nameof(Versions))]
    public void Typed_patterns_do_not_match_untyped_nodes(XsltProcessorVersion v)
    {
        string xsl = Sheet(PatternSheet + """<xsl:template match="e:person | e:employee"><plain/></xsl:template>""", Version(v));
        var untyped = XdmTreeBuilder.Parse(Instance).Root;
        Assert.Equal("<out><plain/><plain/></out>", Out(xsl, Aware(TestSchema, v), untyped));
    }

    [Theory, MemberData(nameof(Versions))]
    public void Schema_attribute_and_typed_attribute_patterns(XsltProcessorVersion v)
    {
        string body = """
            <xsl:template match="/e:root"><out><xsl:apply-templates select="e:person/@id, e:price/@cur"/></out></xsl:template>
            <xsl:template match="attribute(*, xs:ID)">[id]</xsl:template>
            <xsl:template match="attribute(*, e:Code)">[code]</xsl:template>
            """;
        Assert.Equal("<out>[id][code]</out>", Run(body, v));
        // schema-attribute needs a global attribute declaration: none in this schema, so the pattern is XPST0008
        Assert.Equal("XPST0008", Code(Sheet("""<xsl:template match="schema-attribute(e:id)">x</xsl:template>""", Version(v)), Aware(TestSchema, v)));
    }

    [Theory, MemberData(nameof(Versions))]
    public void Schema_element_of_an_unknown_name_is_an_error(XsltProcessorVersion v) =>
        Assert.Equal("XPST0008", Code(Sheet("""<xsl:template match="schema-element(e:nope)">x</xsl:template>""", Version(v)), Aware(TestSchema, v)));

    [Fact]
    public void Schema_kind_tests_without_schema_awareness_are_still_errors() =>
        Assert.Equal("XPST0008", T.Code(Sheet("""<xsl:template match="schema-element(e:person)">x</xsl:template>""")));

    [Theory, MemberData(nameof(Versions))]
    public void Document_node_with_schema_element(XsltProcessorVersion v)
    {
        string body = """
            <xsl:template match="document-node(schema-element(e:root))">[root]</xsl:template>
            <xsl:template match="document-node()" priority="-1">[other]</xsl:template>
            """;
        Assert.Equal("[root]", Run(body, v));
        Assert.Equal("[other]", Out(Sheet(body, Version(v)), Aware(TestSchema, v), XdmTreeBuilder.Parse(Instance).Root));
    }

    [Fact]
    public void Streamability_analysis_accepts_schema_kind_tests()
    {
        var o = Aware(TestSchema, XsltProcessorVersion.Xslt30);
        o.StreamabilityAnalysis = true;
        string xsl = Sheet("""<xsl:template match="schema-element(e:person)">x</xsl:template><xsl:template match="/"><xsl:apply-templates select="//e:person"/></xsl:template>""", "3.0");
        Assert.NotNull(T.Compile(xsl, o));
    }

    // ---- as ----

    [Theory, MemberData(nameof(Versions))]
    public void As_with_a_user_atomic_type_converts_untyped_and_checks(XsltProcessorVersion v)
    {
        string body = """
            <xsl:variable name="a" as="e:Age" select="xs:untypedAtomic('41')"/>
            <xsl:template match="/"><xsl:value-of select="$a + 1, $a instance of e:Age"/></xsl:template>
            """;
        Assert.Equal("42 true", Run(body, v));
        Assert.Equal("XTTE0570", Code(Sheet("""<xsl:variable name="a" as="e:Age" select="xs:untypedAtomic('200')"/><xsl:template match="/"><xsl:value-of select="$a"/></xsl:template>""", Version(v)), Aware(TestSchema, v)));
    }

    [Theory, MemberData(nameof(Versions))]
    public void As_with_a_user_type_accepts_typed_nodes_including_list_values(XsltProcessorVersion v)
    {
        // e:ages is of the list type e:Ages: atomization gives three e:Age values, which match e:Age+ (the single-value AtomizeItem would fail).
        string body = """
            <xsl:variable name="ages" as="e:Age+" select="/e:root/e:ages"/>
            <xsl:template match="/"><xsl:value-of select="count($ages), sum($ages)"/></xsl:template>
            """;
        Assert.Equal("3 15", Run(body, v));
    }

    [Theory, MemberData(nameof(Versions))]
    public void As_with_element_and_schema_element(XsltProcessorVersion v)
    {
        string body = """
            <xsl:function name="e:name" as="xs:string"><xsl:param name="p" as="element(*, e:Person)"/><xsl:sequence select="string($p/e:name)"/></xsl:function>
            <xsl:function name="e:sname" as="xs:string"><xsl:param name="p" as="schema-element(e:person)"/><xsl:sequence select="string($p/e:name)"/></xsl:function>
            <xsl:template match="/"><xsl:value-of select="e:name(/e:root/e:employee), e:sname(/e:root/e:person)"/></xsl:template>
            """;
        Assert.Equal("Bob Ann", Run(body, v));
    }

    [Theory, MemberData(nameof(Versions))]
    public void A_node_of_the_wrong_type_is_a_type_error(XsltProcessorVersion v)
    {
        string body = """
            <xsl:function name="e:emp" as="xs:string"><xsl:param name="p" as="element(*, e:Employee)"/><xsl:sequence select="string($p/e:name)"/></xsl:function>
            <xsl:template match="/"><xsl:value-of select="e:emp(/e:root/e:person)"/></xsl:template>
            """;
        Assert.Equal(v == XsltProcessorVersion.Xslt30 ? "XPTY0004" : "XTTE0790", Code(Sheet(body, Version(v)), Aware(TestSchema, v)));   // 3.0 uses the function conversion rules of XPath 3.1
    }

    [Theory, MemberData(nameof(Versions))]
    public void Unknown_schema_type_in_as_is_a_static_error(XsltProcessorVersion v)
    {
        string xsl = Sheet("""<xsl:variable name="a" as="e:Nope" select="1"/><xsl:template match="/">x</xsl:template>""", Version(v));
        Assert.Equal("XPST0051", Code(xsl, Aware(TestSchema, v)));
        Assert.Equal("XPST0051", T.Code(xsl));   // a basic processor: unchanged
    }

    [Theory, MemberData(nameof(Versions))]
    public void Template_param_with_a_schema_type(XsltProcessorVersion v)
    {
        string body = """
            <xsl:template match="/"><xsl:call-template name="t"><xsl:with-param name="a" select="xs:untypedAtomic('7')"/></xsl:call-template></xsl:template>
            <xsl:template name="t"><xsl:param name="a" as="e:Age"/><xsl:value-of select="$a * 2"/></xsl:template>
            """;
        Assert.Equal("14", Run(body, v));
    }

    // ---- typed atomization in AVT, sort, key ----

    [Theory, MemberData(nameof(Versions))]
    public void Avt_atomizes_list_and_nilled_nodes(XsltProcessorVersion v)
    {
        string body = """<xsl:template match="/"><out a="{/e:root/e:ages}" b="[{/e:root/e:employee/e:age}]" c="{/e:root/e:person/e:age}"/></xsl:template>""";
        Assert.Equal("""<out a="3 5 7" b="[]" c="41"/>""", Run(body, v));
    }

    [Theory, MemberData(nameof(Versions))]
    public void Value_of_and_sort_use_typed_values(XsltProcessorVersion v)
    {
        string body = """
            <xsl:template match="/"><xsl:for-each select="/e:root/(e:employee, e:person)"><xsl:sort select="e:age" order="descending"/><xsl:value-of select="e:name"/>,</xsl:for-each></xsl:template>
            """;
        // the nilled age sorts as the empty key: descending puts it last
        Assert.Equal("Ann,Bob,", Run(body, v));
    }

    [Theory, MemberData(nameof(Versions))]
    public void Sort_key_that_is_a_list_node_is_one_key_per_value_error_or_first(XsltProcessorVersion v)
    {
        string body = """<xsl:template match="/"><xsl:for-each select="/e:root/e:ages"><xsl:sort select="."/>x</xsl:for-each></xsl:template>""";
        // a sort key of several values is XTTE1020
        Assert.Equal("XTTE1020", Code(Sheet(body, Version(v)), Aware(TestSchema, v)));
    }

    [Theory, MemberData(nameof(Versions))]
    public void Key_use_with_list_and_nilled_nodes(XsltProcessorVersion v)
    {
        string body = """
            <xsl:key name="k" match="e:person | e:employee" use="e:age"/>
            <xsl:key name="ages" match="e:ages" use="."/>
            <xsl:template match="/"><xsl:value-of select="key('k', 41)/e:name, count(key('k', 41)), count(key('ages', 5))"/></xsl:template>
            """;
        Assert.Equal("Ann 1 1", Run(body, v));
    }

    [Theory, MemberData(nameof(Versions))]
    public void Typed_values_compare_in_the_value_space(XsltProcessorVersion v)
    {
        string body = """<xsl:template match="/"><xsl:value-of select="/e:root/e:person/e:age = 41, /e:root/e:price > 9, /e:root/e:ages = 5, nilled(/e:root/e:employee/e:age)"/></xsl:template>""";
        Assert.Equal("true true true true", Run(body, v));
    }

    // ---- modes, source annotations ----

    [Fact]
    public void Typed_mode_accepts_annotated_elements_only()
    {
        string xsl = Sheet("""
            <xsl:mode typed="strict"/>
            <xsl:template match="/"><xsl:apply-templates select="*"/></xsl:template>
            <xsl:template match="*">[<xsl:value-of select="name()"/>]</xsl:template>
            """, "3.0");
        var o = Aware(TestSchema, XsltProcessorVersion.Xslt30);
        Assert.Equal("[e:root]", Out(xsl, o));
        Assert.Equal("XTTE3100", Code(xsl, o, XdmTreeBuilder.Parse(Instance).Root));
        Assert.Equal("XTTE3100", T.Code(xsl, options: new XsltCompilerOptions { ProcessorVersion = XsltProcessorVersion.Xslt30 }));
    }

    [Theory, MemberData(nameof(Versions))]
    public void Annotations_of_the_source_are_kept_by_default_and_stripped_on_request(XsltProcessorVersion v)
    {
        const string body = """<xsl:template match="/"><xsl:value-of select="/e:root/e:person/e:age instance of element(*, e:Age) , /e:root/e:person instance of element(*, e:Person)"/></xsl:template>""";
        Assert.Equal("true true", Run(body, v));
        Assert.Equal("false false", Out(Sheet(body, Version(v), "input-type-annotations=\"strip\""), Aware(TestSchema, v)));
    }

    // ---- xsl:evaluate ----

    [Fact]
    public void Evaluate_sees_the_schema_only_when_schema_aware()
    {
        string With(string attr) => Sheet($$"""<xsl:template match="/"><xsl:evaluate xpath="'41 cast as e:Age'" {{attr}}/></xsl:template>""", "3.0");
        var o = Aware(TestSchema, XsltProcessorVersion.Xslt30);
        Assert.Equal("41", Out(With("schema-aware=\"yes\""), o));
        Assert.Equal("XTDE3160", Code(With(""), o));
        Assert.Equal("XTDE3160", Code(With("schema-aware=\"no\""), o));
    }
}
