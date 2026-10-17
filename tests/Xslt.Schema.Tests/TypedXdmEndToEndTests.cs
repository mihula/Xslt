using System.Xml.Linq;
using Xslt.Schema.Loading;
using Xslt.Schema.Validation;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Parsing;
using Xslt.XPath.Schema;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;
using Xslt.XPath;

namespace Xslt.Schema.Tests;

/// <summary>SC6 end to end: real schema (SC2 to SC4), real validation (SC5a), typed XDM and XPath over the annotated tree.</summary>
public class TypedXdmEndToEndTests
{
    private const string Xsd = """
        <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema" xmlns:e="urn:e" targetNamespace="urn:e" elementFormDefault="qualified">
          <xs:simpleType name="Age"><xs:restriction base="xs:integer"><xs:minInclusive value="0"/><xs:maxInclusive value="150"/></xs:restriction></xs:simpleType>
          <xs:simpleType name="Adult"><xs:restriction base="e:Age"><xs:minInclusive value="18"/></xs:restriction></xs:simpleType>
          <xs:simpleType name="Code"><xs:restriction base="xs:string"><xs:pattern value="[A-Z]{2,3}"/></xs:restriction></xs:simpleType>
          <xs:simpleType name="Ages"><xs:list itemType="e:Age"/></xs:simpleType>
          <xs:simpleType name="IntOrDate"><xs:union memberTypes="xs:integer xs:date"/></xs:simpleType>
          <xs:simpleType name="Ref"><xs:restriction base="xs:QName"/></xs:simpleType>
          <xs:notation name="n1" public="urn:fmt1"/>
          <xs:notation name="n2" public="urn:fmt2"/>
          <xs:simpleType name="Fmt"><xs:restriction base="xs:NOTATION"><xs:enumeration value="e:n1"/><xs:enumeration value="e:n2"/></xs:restriction></xs:simpleType>
          <xs:complexType name="Money"><xs:simpleContent><xs:extension base="xs:decimal"><xs:attribute name="cur" type="e:Code"/></xs:extension></xs:simpleContent></xs:complexType>
          <xs:complexType name="Person"><xs:sequence><xs:element name="name" type="xs:string"/><xs:element name="age" type="e:Age" nillable="true" minOccurs="0"/></xs:sequence><xs:attribute name="id" type="xs:ID"/></xs:complexType>
          <xs:complexType name="Employee"><xs:complexContent><xs:extension base="e:Person"><xs:sequence><xs:element name="boss" type="xs:string"/></xs:sequence></xs:extension></xs:complexContent></xs:complexType>
          <xs:complexType name="Note" mixed="true"><xs:sequence><xs:element name="b" type="xs:string" minOccurs="0"/></xs:sequence></xs:complexType>
          <xs:element name="person" type="e:Person"/>
          <xs:element name="employee" type="e:Employee" substitutionGroup="e:person"/>
          <xs:element name="root">
            <xs:complexType><xs:sequence>
              <xs:element name="ages" type="e:Ages" minOccurs="0"/>
              <xs:element name="val" type="e:IntOrDate" maxOccurs="unbounded" minOccurs="0"/>
              <xs:element name="price" type="e:Money" minOccurs="0"/>
              <xs:element name="note" type="e:Note" minOccurs="0"/>
              <xs:element name="ref" type="e:Ref" minOccurs="0"/>
              <xs:element name="n" type="xs:int" minOccurs="0" maxOccurs="unbounded"/>
              <xs:element ref="e:person" minOccurs="0" maxOccurs="unbounded"/>
            </xs:sequence></xs:complexType>
          </xs:element>
        </xs:schema>
        """;

    private static readonly XsdSchemaSet Schema = Compile();

    private static XsdSchemaSet Compile()
    {
        var c = new XsdSchemaCompiler { Security = SchemaSecurityOptions.Permissive }.UseFullChecking();
        c.Add(XDocument.Parse(Xsd, LoadOptions.SetLineInfo));
        return c.Compile().GetSchemaOrThrow();
    }

    private const string Instance = """
        <e:root xmlns:e="urn:e" xmlns:p="urn:p">
          <e:ages>3 5 7</e:ages>
          <e:val>12</e:val><e:val>2020-01-02</e:val>
          <e:price cur="USD">9.50</e:price>
          <e:note>mixed <e:b>bold</e:b> text</e:note>
          <e:ref>p:thing</e:ref>
          <e:n>-5</e:n>
          <e:person id="a"><e:name>Ann</e:name><e:age>41</e:age></e:person>
          <e:employee id="b"><e:name>Bob</e:name><e:age xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance" xsi:nil="true"/><e:boss>Ann</e:boss></e:employee>
        </e:root>
        """;

    private static readonly XdmNode Doc = Validated(Instance);

    private static XdmNode Validated(string xml)
    {
        var r = new XsdValidator(Schema).Validate(xml, buildTree: true);
        Assert.True(r.IsValid, string.Join("\n", r.Errors));
        return r.Root!;
    }

    private static StaticContext Static => StaticContext.Default.WithLanguageVersion(XPathLanguageVersion.XPath31)
        .WithNamespace("e", "urn:e").WithNamespace("p", "urn:p").WithSchema(Schema);

    private static ISequence Eval(string xpath, INode? ctx = null) => XPathExpression.Compile(xpath, Static).Evaluate(new DynamicContext(ctx ?? Doc));

    private static string S(string xpath, INode? ctx = null)
    {
        var s = Eval(xpath, ctx);
        return string.Join(" ", Enumerable.Range(0, s.Count).Select(i => s[i].StringValue));
    }

    private static string Code(string xpath)
    {
        try { Eval(xpath); }
        catch (XPathDynamicException e) { return e.ErrorCode; }
        catch (XPathStaticException e) { return e.ErrorCode; }
        return "NO-ERROR";
    }

    [Fact] public void User_atomic_type_values_are_labelled() => Assert.Equal("true true false", S("(data(e:root/e:person[1]/e:age) instance of e:Age, data(e:root/e:person[1]/e:age) instance of xs:integer, data(e:root/e:person[1]/e:age) instance of e:Adult)"));
    [Fact] public void Typed_arithmetic_and_comparison() => Assert.Equal("42 true", S("(e:root/e:person[1]/e:age + 1, e:root/e:person[1]/e:age = 41)"));
    [Fact] public void List_type_atomizes_to_the_items() => Assert.Equal("3 15 true", S("(count(data(e:root/e:ages)), sum(e:root/e:ages), data(e:root/e:ages)[1] instance of e:Age)"));
    [Fact] public void Union_type_atomizes_to_the_member_value() => Assert.Equal("true true true", S("(data(e:root/e:val[1]) instance of xs:integer, data(e:root/e:val[2]) instance of xs:date, data(e:root/e:val[2]) instance of e:IntOrDate)"));
    [Fact] public void Simple_content_complex_type() => Assert.Equal("19 true USD true", S("(string(e:root/e:price * 2.0), data(e:root/e:price) instance of xs:decimal, data(e:root/e:price/@cur), data(e:root/e:price/@cur) instance of e:Code)"));
    [Fact] public void Mixed_content_is_untyped_atomic() => Assert.Equal("true", S("data(e:root/e:note) instance of xs:untypedAtomic"));
    [Fact] public void Element_only_content_is_FOTY0012() => Assert.Equal("FOTY0012", Code("data(e:root/e:person[1])"));
    [Fact] public void Nilled_elements() => Assert.Equal("false true 0", S("(nilled(e:root/e:person[1]/e:age), nilled(e:root/e:employee/e:age), count(data(e:root/e:employee/e:age)))"));
    [Fact] public void Built_in_derived_type_annotation() => Assert.Equal("-5 true false true", S("(data(e:root/e:n), data(e:root/e:n) instance of xs:int, data(e:root/e:n) instance of xs:short, data(e:root/e:n) instance of xs:long)"));
    [Fact] public void QName_typed_value_resolves_the_namespace_of_the_node() => Assert.Equal("urn:p thing", S("(namespace-uri-from-QName(data(e:root/e:ref)), local-name-from-QName(data(e:root/e:ref)))"));
    [Fact] public void ID_attribute_works_with_fn_id() => Assert.Equal("Ann", S("string(id('a')/e:name)"));

    [Theory]
    [InlineData("e:root/e:person[1] instance of element(e:person, e:Person)", "true")]
    [InlineData("e:root/e:employee instance of element(*, e:Person)", "true")]
    [InlineData("e:root/e:person[1] instance of element(*, e:Employee)", "false")]
    [InlineData("e:root/e:person[1]/e:age instance of element(e:age, e:Age)", "true")]
    [InlineData("e:root/e:employee/e:age instance of element(e:age, e:Age)", "false")]
    [InlineData("e:root/e:employee/e:age instance of element(e:age, e:Age?)", "true")]
    [InlineData("e:root/e:person[1] instance of schema-element(e:person)", "true")]
    [InlineData("e:root/e:employee instance of schema-element(e:person)", "true")]
    [InlineData("e:root/e:person[1] instance of schema-element(e:employee)", "false")]
    [InlineData("e:root/e:person[1]/@id instance of attribute(id, xs:ID)", "true")]
    [InlineData("e:root/e:price/@cur instance of attribute(*, e:Code)", "true")]
    [InlineData("count(e:root/schema-element(e:person))", "2")]
    [InlineData("count(e:root/element(*, e:Person))", "2")]
    [InlineData("count(e:root/element(*, e:Employee))", "1")]
    [InlineData("e:root instance of element(e:root, xs:anyType)", "true")]
    public void Kind_tests_on_a_validated_tree(string xpath, string expected) => Assert.Equal(expected, S(xpath));

    [Fact]
    public void Document_node_with_schema_element()
    {
        var doc = Validated("<e:person xmlns:e='urn:e'><e:name>Ann</e:name></e:person>");
        Assert.Equal("true", S(". instance of document-node(schema-element(e:person))", doc));
        Assert.Equal("false", S(". instance of document-node(schema-element(e:employee))", doc));
        Assert.Equal("true", S(". instance of document-node(element(*, e:Person))", doc));
    }

    [Theory]
    [InlineData("'42' cast as e:Age", "42")]
    [InlineData("('42' cast as e:Age) instance of e:Age", "true")]
    [InlineData("'200' castable as e:Age", "false")]
    [InlineData("'17' castable as e:Adult", "false")]
    [InlineData("'18' castable as e:Adult", "true")]
    [InlineData("e:Age('7') + 1", "8")]
    [InlineData("count(e:Ages('1 2 3'))", "3")]
    [InlineData("'1 2 300' castable as e:Ages", "false")]
    [InlineData("(e:IntOrDate('7') instance of xs:integer, e:IntOrDate('2020-01-01') instance of xs:date)", "true true")]
    [InlineData("'abc' castable as e:Code", "false")]
    [InlineData("'AB' cast as e:Code", "AB")]
    [InlineData("e:Adult('20') instance of e:Age", "true")]
    [InlineData("local-name-from-QName(e:Ref('p:x'))", "x")]
    [InlineData("'e:n1' castable as e:Fmt", "true")]
    [InlineData("'e:zz' castable as e:Fmt", "false")]
    [InlineData("(e:Fmt('e:n2') instance of e:Fmt, e:Fmt('e:n2') instance of xs:QName)", "true true")]
    [InlineData("5.0 cast as e:Age", "5")]
    [InlineData("(5.0 cast as e:Age) instance of e:Age", "true")]
    [InlineData("5 castable as e:Code", "false")]
    [InlineData("5.5 castable as e:Age", "true")]
    [InlineData("xs:double('7') cast as e:Age", "7")]
    [InlineData("(77 cast as e:IntOrDate) instance of xs:integer", "true")]
    public void Casts_and_constructors_for_schema_types(string xpath, string expected) => Assert.Equal(expected, S(xpath));

    [Fact]
    public void Cast_failures_have_the_expected_codes()
    {
        Assert.Equal("FORG0001", Code("'200' cast as e:Age"));
        Assert.Equal("FORG0001", Code("e:Code('abc')"));
        Assert.Equal("XPST0051", Code("1 cast as e:Person"));
        Assert.Equal("XPTY0004", Code("xs:date('2020-01-01') cast as e:Age"));
    }

    [Fact]
    public void Function_conversion_with_schema_types()
    {
        Assert.Equal("41", S("(function($a as e:Age) { $a })(e:root/e:person[1]/e:age)"));
        Assert.Equal("XPTY0004", Code("(function($a as e:Adult) { $a })(e:root/e:person[1]/e:age)"));
        Assert.Equal("Ann", S("(function($p as element(*, e:Person)) { string($p/e:name) })(e:root/e:person[1])"));
    }

    [Fact]
    public void Untyped_validation_free_documents_stay_untyped_under_a_schema_context()
    {
        var doc = XdmTreeBuilder.Parse("<e:root xmlns:e='urn:e'><e:n>5</e:n></e:root>").Root;
        Assert.False(((XdmNode)doc).Document.HasTypeAnnotations);
        Assert.Equal("true", S("data(e:root/e:n) instance of xs:untypedAtomic", doc));
        Assert.Equal("true", S("e:root/e:n instance of element(e:n, xs:untyped)", doc));
        Assert.Equal("false", S("e:root/e:n instance of element(e:n, xs:int)", doc));
        Assert.Equal("5", S("string(e:root/e:n)", doc));
    }
}
