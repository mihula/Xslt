using Xslt.Schema;
using Xslt.Schema.Loading;

namespace Xslt.Schema.Tests;

/// <summary>One small bad schema per error id; the id must be reported and be a code of <see cref="SchemaErrors"/>.</summary>
public class SchemaLoaderErrorTests
{
    private const string T = "targetNamespace='urn:t' xmlns='urn:t'";

    public static IEnumerable<object[]> Cases()
    {
        static object[] C(string code, string body, string attrs = "") => [code, body, attrs];

        // schema for schemas
        yield return C("s4s-att-not-allowed", "<xs:element name='a' bogus='1'/>");
        yield return C("s4s-att-not-allowed", "<xs:element name='a' minOccurs='0'/>");
        yield return C("s4s-att-must-appear", "<xs:element type='xs:string'/>");
        yield return C("s4s-att-must-appear", "<xs:simpleType><xs:restriction base='xs:string'/></xs:simpleType>");
        yield return C("s4s-att-invalid-value", "<xs:element name='1bad'/>");
        yield return C("s4s-att-invalid-value", "<xs:element name='a' nillable='maybe'/>");
        yield return C("s4s-att-invalid-value", "<xs:element name='a' block='bogus'/>");
        yield return C("s4s-att-invalid-value", "<xs:simpleType name='S'><xs:restriction base='xs:int'><xs:length value='-1'/></xs:restriction></xs:simpleType>");
        yield return C("s4s-att-invalid-value", "<xs:simpleType name='S'><xs:restriction base='xs:string'><xs:whiteSpace value='squash'/></xs:restriction></xs:simpleType>");
        yield return C("s4s-att-invalid-value", "<xs:complexType name='T'><xs:sequence><xs:element name='a' minOccurs='x'/></xs:sequence></xs:complexType>");
        yield return C("s4s-att-invalid-value", "<xs:complexType name='T'><xs:sequence><xs:any namespace='##any ##local'/></xs:sequence></xs:complexType>");
        yield return C("s4s-att-invalid-value", "<xs:element name='a' type='xs:string' form='x'/>", "elementFormDefault='bogus'");
        yield return C("s4s-elt-invalid-content.1", "<xs:element name='a'><xs:bogus/></xs:element>");
        yield return C("s4s-elt-invalid-content.1", "<xs:complexType name='C'><xs:sequence><xs:attribute name='x'/></xs:sequence></xs:complexType>");
        yield return C("s4s-elt-invalid-content.2", "<xs:element name='a'><xs:complexType/><xs:annotation/></xs:element>");
        yield return C("s4s-elt-missing-content", "<xs:simpleType name='S'/>");
        yield return C("s4s-elt-missing-content", "<xs:complexType name='C'><xs:complexContent/></xs:complexType>");

        // references
        yield return C("src-resolve", "<xs:element name='a' type='missing'/>");
        yield return C("src-resolve", "<xs:element name='a' type='p:x' xmlns:p='urn:unbound'/>", "xmlns:q='urn:q'");
        yield return C("src-resolve", "<xs:complexType name='C'><xs:sequence><xs:element ref='nothere'/></xs:sequence></xs:complexType>");
        yield return C("src-resolve", "<xs:complexType name='C'><xs:sequence><xs:group ref='nothere'/></xs:sequence></xs:complexType>");
        yield return C("src-resolve", "<xs:complexType name='C'><xs:attributeGroup ref='nothere'/></xs:complexType>");
        yield return C("src-resolve", "<xs:complexType name='C'><xs:attribute ref='nothere'/></xs:complexType>");
        yield return C("src-resolve", "<xs:element name='a' substitutionGroup='nothere'/>");
        yield return C("src-resolve", "<xs:simpleType name='S'><xs:restriction base='nothere'/></xs:simpleType>");
        yield return C("src-resolve", "<xs:simpleType name='S'><xs:union memberTypes='xs:int nothere'/></xs:simpleType>");
        yield return C("src-resolve.4.1", "<xs:element name='a' type='x'/>", "targetNamespace='urn:t'");
        yield return C("src-resolve.4.2", "<xs:element name='a' type='o:x'/>", "xmlns:o='urn:other'");
        yield return C("sch-props-correct.2", "<xs:element name='a'/><xs:element name='a'/>");
        yield return C("sch-props-correct.2", "<xs:simpleType name='a'><xs:restriction base='xs:int'/></xs:simpleType><xs:complexType name='a'/>");

        // simple types
        yield return C("src-simple-type.2", "<xs:simpleType name='S'><xs:restriction/></xs:simpleType>");
        yield return C("src-simple-type.2", "<xs:simpleType name='S'><xs:restriction base='xs:int'><xs:simpleType><xs:restriction base='xs:int'/></xs:simpleType></xs:restriction></xs:simpleType>");
        yield return C("src-simple-type.3", "<xs:simpleType name='S'><xs:list/></xs:simpleType>");
        yield return C("src-simple-type.3", "<xs:simpleType name='S'><xs:list itemType='xs:int'><xs:simpleType><xs:restriction base='xs:int'/></xs:simpleType></xs:list></xs:simpleType>");
        yield return C("src-simple-type.4", "<xs:simpleType name='S'><xs:union/></xs:simpleType>");
        yield return C("st-props-correct.2", "<xs:simpleType name='A'><xs:restriction base='B'/></xs:simpleType><xs:simpleType name='B'><xs:restriction base='A'/></xs:simpleType>");
        yield return C("st-props-correct.2", "<xs:simpleType name='A'><xs:list itemType='A'/></xs:simpleType>");
        yield return C("st-props-correct.2", "<xs:simpleType name='A'><xs:union memberTypes='xs:int A'/></xs:simpleType>");
        yield return C("st-props-correct.3", "<xs:simpleType name='A' final='restriction'><xs:restriction base='xs:int'/></xs:simpleType><xs:simpleType name='B'><xs:restriction base='A'/></xs:simpleType>");
        yield return C("cos-st-restricts.1.1", "<xs:complexType name='C'/><xs:simpleType name='S'><xs:restriction base='C'/></xs:simpleType>");
        yield return C("src-single-facet-value", "<xs:simpleType name='S'><xs:restriction base='xs:string'><xs:length value='1'/><xs:length value='2'/></xs:restriction></xs:simpleType>");

        // complex types
        yield return C("src-ct.1", "<xs:simpleType name='S'><xs:restriction base='xs:int'/></xs:simpleType><xs:complexType name='C'><xs:complexContent><xs:extension base='S'/></xs:complexContent></xs:complexType>");
        yield return C("src-ct.2.1", "<xs:complexType name='B'><xs:sequence/></xs:complexType><xs:complexType name='C'><xs:simpleContent><xs:extension base='B'/></xs:simpleContent></xs:complexType>");
        yield return C("src-ct.2.1", "<xs:complexType name='C'><xs:simpleContent><xs:restriction base='xs:int'/></xs:simpleContent></xs:complexType>");
        yield return C("ct-props-correct.3", "<xs:complexType name='A'><xs:complexContent><xs:extension base='B'/></xs:complexContent></xs:complexType><xs:complexType name='B'><xs:complexContent><xs:extension base='A'/></xs:complexContent></xs:complexType>");
        yield return C("ct-props-correct.4", "<xs:complexType name='C'><xs:attribute name='x'/><xs:attribute name='x'/></xs:complexType>");
        yield return C("ct-props-correct.5", "<xs:complexType name='C'><xs:attribute name='x' type='xs:ID'/><xs:attribute name='y' type='xs:ID'/></xs:complexType>");
        yield return C("cos-ct-extends.1.1", "<xs:complexType name='B' final='extension'><xs:sequence/></xs:complexType><xs:complexType name='C'><xs:complexContent><xs:extension base='B'/></xs:complexContent></xs:complexType>");
        yield return C("derivation-ok-restriction.1", "<xs:complexType name='B' final='restriction'><xs:sequence/></xs:complexType><xs:complexType name='C'><xs:complexContent><xs:restriction base='B'/></xs:complexContent></xs:complexType>");

        // element and attribute declarations
        yield return C("src-element.1", "<xs:element name='a' type='xs:string' default='x' fixed='x'/>");
        yield return C("src-element.2.1", "<xs:complexType name='C'><xs:sequence><xs:element/></xs:sequence></xs:complexType>");
        yield return C("src-element.2.1", "<xs:element name='r'/><xs:complexType name='C'><xs:sequence><xs:element name='a' ref='r'/></xs:sequence></xs:complexType>");
        yield return C("src-element.2.2", "<xs:element name='r'/><xs:complexType name='C'><xs:sequence><xs:element ref='r' type='xs:int'/></xs:sequence></xs:complexType>");
        yield return C("src-element.3", "<xs:element name='a' type='xs:int'><xs:simpleType><xs:restriction base='xs:int'/></xs:simpleType></xs:element>");
        yield return C("e-props-correct.4", "<xs:element name='h' type='xs:int'/><xs:element name='m' type='xs:string' substitutionGroup='h'/>");
        yield return C("e-props-correct.6", "<xs:element name='a' substitutionGroup='b'/><xs:element name='b' substitutionGroup='a'/>");
        yield return C("src-attribute.1", "<xs:attribute name='a' default='x' fixed='x'/>");
        yield return C("src-attribute.2", "<xs:complexType name='C'><xs:attribute name='a' default='x' use='required'/></xs:complexType>");
        yield return C("src-attribute.3.1", "<xs:complexType name='C'><xs:attribute/></xs:complexType>");
        yield return C("src-attribute.3.2", "<xs:attribute name='g'/><xs:complexType name='C'><xs:attribute ref='g' type='xs:int'/></xs:complexType>");
        yield return C("src-attribute.4", "<xs:attribute name='a' type='xs:int'><xs:simpleType><xs:restriction base='xs:int'/></xs:simpleType></xs:attribute>");
        yield return C("no-xmlns", "<xs:attribute name='xmlns'/>");
        yield return C("no-xsi", "<xs:attribute name='a'/>", "targetNamespace='http://www.w3.org/2001/XMLSchema-instance'");
        yield return C("a-props-correct.3", "<xs:attribute name='a' type='xs:ID' default='x'/>");
        yield return C("e-props-correct.2", "<xs:element name='a' type='xs:int' default='notanumber'/>");
        yield return C("a-props-correct.2", "<xs:attribute name='a' type='xs:boolean' fixed='maybe'/>");
        yield return C("src-attribute_group.3", "<xs:attributeGroup name='a'><xs:attributeGroup ref='b'/></xs:attributeGroup><xs:attributeGroup name='b'><xs:attributeGroup ref='a'/></xs:attributeGroup>");
        yield return C("ag-props-correct.2", "<xs:attributeGroup name='a'><xs:attribute name='x'/><xs:attribute name='x'/></xs:attributeGroup>");
        yield return C("ag-props-correct.3", "<xs:attributeGroup name='a'><xs:attribute name='x' type='xs:ID'/><xs:attribute name='y' type='xs:ID'/></xs:attributeGroup>");

        // groups and particles
        yield return C("mg-props-correct.2", "<xs:group name='a'><xs:sequence><xs:group ref='b'/></xs:sequence></xs:group><xs:group name='b'><xs:choice><xs:group ref='a'/></xs:choice></xs:group>");
        yield return C("p-props-correct.2.1", "<xs:complexType name='C'><xs:sequence><xs:element name='a' minOccurs='3' maxOccurs='2'/></xs:sequence></xs:complexType>");
        yield return C("cos-all-limited.1.2", "<xs:group name='g'><xs:all><xs:element name='a'/></xs:all></xs:group><xs:complexType name='C'><xs:sequence><xs:group ref='g'/><xs:element name='b'/></xs:sequence></xs:complexType>");
        yield return C("cos-all-limited.1.2", "<xs:complexType name='C'><xs:all minOccurs='0' maxOccurs='2'><xs:element name='a'/></xs:all></xs:complexType>");
        yield return C("cos-all-limited.2", "<xs:complexType name='C'><xs:all><xs:element name='a' maxOccurs='2'/></xs:all></xs:complexType>");

        // identity constraints
        yield return C("c-selector-xpath", "<xs:element name='a'><xs:key name='k'><xs:selector xpath='a[1]'/><xs:field xpath='@x'/></xs:key></xs:element>");
        yield return C("c-fields-xpath", "<xs:element name='a'><xs:key name='k'><xs:selector xpath='a'/><xs:field xpath='a/@x/b'/></xs:key></xs:element>");
        yield return C("c-props-correct.1", "<xs:element name='a'><xs:key name='k'><xs:selector xpath='a'/><xs:field xpath='@x'/></xs:key><xs:keyref name='r' refer='k'><xs:selector xpath='a'/><xs:field xpath='@x'/><xs:field xpath='@y'/></xs:keyref></xs:element>");
        yield return C("c-props-correct.2", "<xs:element name='a'><xs:key name='k'><xs:selector xpath='a'/><xs:field xpath='@x'/></xs:key><xs:keyref name='r' refer='k'><xs:selector xpath='a'/><xs:field xpath='@x'/></xs:keyref><xs:keyref name='r2' refer='r'><xs:selector xpath='a'/><xs:field xpath='@x'/></xs:keyref></xs:element>");
        yield return C("src-resolve", "<xs:element name='a'><xs:keyref name='r' refer='nokey'><xs:selector xpath='a'/><xs:field xpath='@x'/></xs:keyref></xs:element>");
        yield return C("sch-props-correct.2", "<xs:element name='a'><xs:key name='k'><xs:selector xpath='a'/><xs:field xpath='@x'/></xs:key><xs:unique name='k'><xs:selector xpath='a'/><xs:field xpath='@x'/></xs:unique></xs:element>");
        yield return C("s4s-elt-missing-content", "<xs:element name='a'><xs:key name='k'><xs:field xpath='@x'/></xs:key></xs:element>");

        // import
        yield return C("src-import.1.1", "<xs:import namespace='urn:t'/>", T);
        yield return C("src-import.1.2", "<xs:import/>");
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void ReportsTheId(string code, string body, string attrs)
    {
        var r = SchemaLoaderTests.Compile(SchemaLoaderTests.Schema(body, attrs));
        Assert.Contains(code, SchemaLoaderTests.Codes(r));
        foreach (var d in r.Diagnostics) Assert.True(SchemaErrors.TryGet(d.Code, out _), "unknown id " + d.Code);
    }

    [Fact]
    public void RootMustBeSchema()
    {
        var c = new XsdSchemaCompiler();
        c.Add(System.Xml.Linq.XElement.Parse("<xs:element xmlns:xs='http://www.w3.org/2001/XMLSchema' name='a'/>"));
        Assert.Contains("s4s-elt-must-match.1", SchemaLoaderTests.Codes(c.Compile()));
    }
}
