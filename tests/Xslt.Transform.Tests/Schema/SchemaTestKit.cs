using System.Text;
using System.Xml.Linq;
using Xslt.Schema;
using Xslt.Schema.Loading;
using Xslt.Schema.Validation;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;
using Xslt.XPath.Security;
using Xslt.XPath;

namespace Xslt.Transform.Tests.Schema;

/// <summary>SC8 test kit: a real schema (loader of SC3, types of SC2/SC4), real validation (SC5a) and stylesheets compiled with <see cref="XsltCompilerOptions.SchemaAware"/>.</summary>
internal static class SchemaTestKit
{
    public const string Xsd = """
        <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema" xmlns:e="urn:e" targetNamespace="urn:e" elementFormDefault="qualified">
          <xs:simpleType name="Age"><xs:restriction base="xs:integer"><xs:minInclusive value="0"/><xs:maxInclusive value="150"/></xs:restriction></xs:simpleType>
          <xs:simpleType name="Code"><xs:restriction base="xs:string"><xs:pattern value="[A-Z]{2,3}"/></xs:restriction></xs:simpleType>
          <xs:simpleType name="Ages"><xs:list itemType="e:Age"/></xs:simpleType>
          <xs:complexType name="Money"><xs:simpleContent><xs:extension base="xs:decimal"><xs:attribute name="cur" type="e:Code"/></xs:extension></xs:simpleContent></xs:complexType>
          <xs:complexType name="Person"><xs:sequence><xs:element name="name" type="xs:string"/><xs:element name="age" type="e:Age" nillable="true" minOccurs="0"/></xs:sequence><xs:attribute name="id" type="xs:ID"/></xs:complexType>
          <xs:complexType name="Employee"><xs:complexContent><xs:extension base="e:Person"><xs:sequence><xs:element name="boss" type="xs:string"/></xs:sequence></xs:extension></xs:complexContent></xs:complexType>
          <xs:element name="person" type="e:Person"/>
          <xs:element name="employee" type="e:Employee" substitutionGroup="e:person"/>
          <xs:element name="root">
            <xs:complexType><xs:sequence>
              <xs:element name="ages" type="e:Ages" minOccurs="0"/>
              <xs:element name="price" type="e:Money" minOccurs="0"/>
              <xs:element ref="e:person" minOccurs="0" maxOccurs="unbounded"/>
            </xs:sequence></xs:complexType>
          </xs:element>
        </xs:schema>
        """;

    public const string Instance = """
        <e:root xmlns:e="urn:e">
          <e:ages>3 5 7</e:ages>
          <e:price cur="USD">9.50</e:price>
          <e:person id="a"><e:name>Ann</e:name><e:age>41</e:age></e:person>
          <e:employee id="b"><e:name>Bob</e:name><e:age xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance" xsi:nil="true"/><e:boss>Ann</e:boss></e:employee>
        </e:root>
        """;

    public static readonly XsdSchemaSet TestSchema = Compile(Xsd);

    public static XsdSchemaSet Compile(string xsd)
    {
        var c = new XsdSchemaCompiler { Security = SchemaSecurityOptions.Permissive }.UseFullChecking();
        c.Add(XDocument.Parse(xsd, LoadOptions.SetLineInfo));
        return c.Compile().GetSchemaOrThrow();
    }

    /// <summary>The instance validated against <see cref="Schema"/>: an annotated tree.</summary>
    public static XdmNode Validated(string xml = Instance, XsdSchemaSet? schema = null)
    {
        var r = new XsdValidator(schema ?? TestSchema, new SchemaValidatorOptions { StripElementOnlyWhitespace = true }).Validate(xml, buildTree: true);
        Assert.True(r.IsValid, string.Join("\n", r.Errors));
        return r.Document!.Root;
    }

    public static XsltCompilerOptions Aware(XsdSchemaSet? set = null, XsltProcessorVersion version = XsltProcessorVersion.Xslt20) =>
        new() { Security = SecurityPolicyBuilder.Legacy, SchemaAware = true, SchemaSet = set, ProcessorVersion = version };

    public static string Sheet(string body, string version = "2.0", string attrs = "") =>
        $"<xsl:stylesheet version=\"{version}\" xmlns:xsl=\"{T.XslNs}\" xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" xmlns:e=\"urn:e\" exclude-result-prefixes=\"#all\" {attrs}>{body}</xsl:stylesheet>";

    /// <summary>Compiles and runs <paramref name="xsl"/> on the annotated instance (or <paramref name="source"/>); the result without the XML declaration.</summary>
    public static string Out(string xsl, XsltCompilerOptions options, XdmNode? source = null)
    {
        var t = T.Compile(xsl, options).CreateTransformation();
        t.InitialContextItem = source ?? Validated();
        var r = t.Transform();
        return r.Serialize(r.Serialization with { OmitXmlDeclaration = true });
    }

    public static string? Code(string xsl, XsltCompilerOptions options, XdmNode? source = null)
    {
        try { Out(xsl, options, source); return null; }
        catch (XPathErrorException e) { return e.ErrorCode; }
    }

    public static string Version(XsltProcessorVersion v) => v == XsltProcessorVersion.Xslt30 ? "3.0" : "2.0";

    public static MemoryStream Stream(string text) => new(Encoding.UTF8.GetBytes(text));
}
