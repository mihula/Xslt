using System.Xml.Linq;

namespace Qt3Runner;

/// <summary>
/// SC11c: schemas that the QT3 catalog names only by namespace URI ("either the test driver or the product under test is expected to recognize this URI",
/// bug 28997): the schema of the XML representation of JSON of XPath Functions 3.1 section 17.1 (<c>fn:json-to-xml</c> with <c>validate</c>,
/// <c>fn:xml-to-json</c>). Used only by the <c>--schema</c> level.
/// </summary>
public static class BuiltInSchemas
{
    public const string FunctionsNamespace = "http://www.w3.org/2005/xpath-functions";

    /// <summary>The element names of the JSON vocabulary and their types.</summary>
    private static readonly (string Name, string Type)[] Kinds =
        [("map", "mapType"), ("array", "arrayType"), ("string", "stringType"), ("number", "numberType"), ("boolean", "booleanType"), ("null", "nullType")];

    public static XElement JsonSchema()
    {
        string local(string n, string t) =>
            n == "map"
                ? $"<xs:element name=\"map\" type=\"mapWithinMapType\"><xs:unique name=\"unique-key-{n}\"><xs:selector xpath=\"*\"/><xs:field xpath=\"@key\"/></xs:unique></xs:element>"
                : $"<xs:element name=\"{n}\" type=\"{n}WithinMapType\"/>";
        var withinMap = string.Concat(Kinds.Select(k => local(k.Name, k.Type)));
        var inArray = string.Concat(Kinds.Select(k => $"<xs:element ref=\"{k.Name}\"/>"));
        const string attrs = "<xs:attribute name=\"escaped-key\" type=\"xs:boolean\" default=\"false\"/><xs:attribute name=\"key\" type=\"xs:string\" use=\"required\"/>";
        const string escaped = "<xs:attribute name=\"escaped\" type=\"xs:boolean\" default=\"false\"/>";
        var text = $"""
            <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema" xmlns="{FunctionsNamespace}" targetNamespace="{FunctionsNamespace}" elementFormDefault="qualified">
              <xs:element name="map" type="mapType"><xs:unique name="unique-key"><xs:selector xpath="*"/><xs:field xpath="@key"/></xs:unique></xs:element>
              <xs:element name="array" type="arrayType"/>
              <xs:element name="string" type="stringType"/>
              <xs:element name="number" type="numberType"/>
              <xs:element name="boolean" type="booleanType"/>
              <xs:element name="null" type="nullType"/>
              <xs:complexType name="mapType"><xs:choice minOccurs="0" maxOccurs="unbounded">{withinMap}</xs:choice></xs:complexType>
              <xs:complexType name="arrayType"><xs:choice minOccurs="0" maxOccurs="unbounded">{inArray}</xs:choice></xs:complexType>
              <xs:complexType name="stringType"><xs:simpleContent><xs:extension base="xs:string">{escaped}</xs:extension></xs:simpleContent></xs:complexType>
              <xs:complexType name="numberType"><xs:simpleContent><xs:extension base="xs:double"/></xs:simpleContent></xs:complexType>
              <xs:complexType name="booleanType"><xs:simpleContent><xs:extension base="xs:boolean"/></xs:simpleContent></xs:complexType>
              <xs:complexType name="nullType"/>
              <xs:complexType name="mapWithinMapType"><xs:complexContent><xs:extension base="mapType">{attrs}</xs:extension></xs:complexContent></xs:complexType>
              <xs:complexType name="arrayWithinMapType"><xs:complexContent><xs:extension base="arrayType">{attrs}</xs:extension></xs:complexContent></xs:complexType>
              <xs:complexType name="stringWithinMapType"><xs:simpleContent><xs:extension base="stringType">{attrs}</xs:extension></xs:simpleContent></xs:complexType>
              <xs:complexType name="numberWithinMapType"><xs:simpleContent><xs:extension base="numberType">{attrs}</xs:extension></xs:simpleContent></xs:complexType>
              <xs:complexType name="booleanWithinMapType"><xs:simpleContent><xs:extension base="booleanType">{attrs}</xs:extension></xs:simpleContent></xs:complexType>
              <xs:complexType name="nullWithinMapType"><xs:complexContent><xs:extension base="nullType">{attrs}</xs:extension></xs:complexContent></xs:complexType>
            </xs:schema>
            """;
        return XElement.Parse(text);
    }
}
