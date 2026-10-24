using System.Xml.Linq;
using Xslt.Schema;
using Xslt.Schema.Loading;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;
using Xslt.XPath;

namespace Xslt.XQuery.Tests;

/// <summary>SC11c: XQuery <c>import schema</c> and <c>validate</c> over a host-supplied schema (the default path without a schema stays XQST0009 / XQST0075).</summary>
public class SC11cSchemaTests
{
    private const string Xsd = """
        <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema" xmlns="urn:s" targetNamespace="urn:s" elementFormDefault="qualified">
          <xs:element name="n" type="xs:integer"/>
          <xs:simpleType name="small"><xs:restriction base="xs:integer"><xs:maxInclusive value="9"/></xs:restriction></xs:simpleType>
          <xs:element name="s" type="small"/>
          <xs:element name="two"><xs:complexType><xs:sequence><xs:element name="a" type="xs:string"/><xs:element name="b" type="xs:string"/></xs:sequence></xs:complexType></xs:element>
        </xs:schema>
        """;

    private static XsdSchemaSet Schema()
    {
        var c = new XsdSchemaCompiler { Security = SchemaSecurityOptions.Permissive }.UseFullChecking();
        c.Add(XDocument.Parse(Xsd));
        return c.Compile().GetSchemaOrThrow();
    }

    private static XQueryCompiler Typed() => new() { StaticContext = StaticContext.CreateBuilder().LanguageVersion(XPathLanguageVersion.XQuery31).Build().WithSchema(Schema()) };

    private static string Run(string query, XQueryCompiler? compiler = null)
    {
        var r = (compiler ?? Typed()).Compile(query).Evaluate((IItem?)null);
        return string.Join(" ", Enumerable.Range(0, r.Count).Select(i => r[i].StringValue));
    }

    private static string ErrorOf(string query, XQueryCompiler? compiler = null)
    {
        try { Run(query, compiler); return "no error"; }
        catch (XPathDynamicException e) { return e.ErrorCode; }
        catch (Xslt.XPath.XPathStaticException e) { return e.ErrorCode; }
    }

    [Fact]
    public void Without_a_schema_import_schema_is_XQST0009_and_validate_is_XQST0075()
    {
        var plain = new XQueryCompiler();
        Assert.Equal("XQST0009", ErrorOf("import schema namespace s = \"urn:s\"; 1", plain));
        Assert.Equal("XQST0075", ErrorOf("validate lax { <a/> }", plain));
    }

    [Fact]
    public void Import_schema_binds_the_prefix_and_default_element_namespace()
    {
        Assert.Equal("true", Run("import schema namespace s = \"urn:s\"; xs:integer(3) instance of xs:integer and <x/> instance of element()", Typed()));
        Assert.Equal("true", Run("import schema default element namespace \"urn:s\"; validate { <n>5</n> } instance of element(n, xs:integer)", Typed()));
        Assert.Equal("urn:s", Run("import schema namespace s = \"urn:s\"; namespace-uri-from-QName(xs:QName('s:x'))", Typed()));
    }

    [Fact]
    public void Import_schema_errors()
    {
        Assert.Equal("XQST0059", ErrorOf("import schema namespace t = \"urn:none\"; 1"));
        Assert.Equal("XQST0058", ErrorOf("import schema \"urn:s\"; import schema namespace s = \"urn:s\"; 1"));
        Assert.Equal("XQST0057", ErrorOf("import schema namespace t = \"\"; 1"));
    }

    [Fact]
    public void Validate_returns_an_annotated_copy()
    {
        Assert.Equal("true", Run("import schema namespace s = \"urn:s\"; validate strict { <s:n>5</s:n> } instance of element(s:n, xs:integer)"));
        Assert.Equal("5", Run("import schema namespace s = \"urn:s\"; data(validate strict { <s:n>5</s:n> }) + 0"));
        Assert.Equal("true", Run("import schema namespace s = \"urn:s\"; validate type s:small { <x>3</x> } instance of element(x, s:small)"));
        Assert.Equal("true", Run("import schema namespace s = \"urn:s\"; validate lax { <unknown/> } instance of element(unknown)"));
        Assert.Equal("true", Run("import schema namespace s = \"urn:s\"; validate strict { document { <s:n>5</s:n> } } instance of document-node(element(s:n, xs:integer))"));
    }

    [Fact]
    public void Validate_errors()
    {
        const string imp = "import schema namespace s = \"urn:s\"; ";
        Assert.Equal("XQDY0027", ErrorOf(imp + "validate strict { <s:n>x</s:n> }"));
        Assert.Equal("XQDY0027", ErrorOf(imp + "validate type s:small { <x>30</x> }"));
        Assert.Equal("XQDY0084", ErrorOf(imp + "validate strict { <unknown/> }"));
        Assert.Equal("XQDY0061", ErrorOf(imp + "validate lax { document { <a/>, <b/> } }"));
        Assert.Equal("XQTY0030", ErrorOf(imp + "validate lax { (<a/>, <b/>) }"));
        Assert.Equal("XQTY0030", ErrorOf(imp + "validate lax { 1 }"));
        Assert.Equal("XQST0104", ErrorOf(imp + "validate type s:nope { <x/> }"));
    }

    [Fact]
    public void Built_in_types_validate_without_a_user_schema()
    {
        var empty = new XQueryCompiler { StaticContext = StaticContext.CreateBuilder().LanguageVersion(XPathLanguageVersion.XQuery31).Build().WithSchema(XsdSchemaSet.Empty) };
        Assert.Equal("true", Run("validate lax { <e xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\" xsi:type=\"xs:int\">5</e> } instance of element(e, xs:int)", empty));
    }

    [Fact]
    public void Json_to_xml_validate_needs_the_functions_schema()
    {
        Assert.Equal("FOJS0004", ErrorOf("fn:json-to-xml('[1]', map{'validate':true()})", Typed()));
    }

    [Fact]
    public void Local_name_and_prefix_from_QName_return_xs_NCName()
    {
        var plain = new XQueryCompiler();
        Assert.Equal("true", Run("local-name-from-QName(xs:QName('a')) instance of xs:NCName and local-name-from-QName(xs:QName('a')) instance of xs:string", plain));
        Assert.Equal("true", Run("declare namespace p = 'urn:p'; prefix-from-QName(xs:QName('p:a')) instance of xs:NCName", plain));
    }
}
