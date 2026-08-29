using System.Xml.Linq;
using Xslt.Schema.Components;
using Xslt.Schema.Validation;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Schema;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.Schema.Tests;

/// <summary>fn:id, fn:idref and fn:element-with-id on trees whose ID tables were filled from <see cref="IdentityResult.Kind"/> (the wiring a validator driver does).</summary>
public class IdentityXdmTests
{
    private const string Schema = @"
        <xs:element name='r'><xs:complexType><xs:sequence>
          <xs:element name='e' minOccurs='0' maxOccurs='unbounded'><xs:complexType>
            <xs:attribute name='k' type='xs:ID'/><xs:attribute name='id' type='xs:string'/><xs:attribute name='ref' type='xs:IDREF'/><xs:attribute name='refs' type='xs:IDREFS'/>
          </xs:complexType></xs:element>
          <xs:element name='idel' type='xs:ID' minOccurs='0' maxOccurs='unbounded'/>
          <xs:element name='refel' type='xs:IDREF' minOccurs='0' maxOccurs='unbounded'/>
        </xs:sequence></xs:complexType></xs:element>";

    private static XdmDocument Build(string xml)
    {
        var r = SchemaLoaderTests.Compile(SchemaLoaderTests.Schema(Schema));
        Assert.True(!r.HasErrors, string.Join("\n", r.Diagnostics));
        r.Schemas.TryGetElement(new QName("", "r"), out var root);
        var b = new XdmTreeBuilder();
        var t = new IdentityConstraintTracker();
        Emit(b, t, XDocument.Parse(xml).Root!, (XsdElementDecl)root);
        Assert.Empty(t.EndDocument());
        return b.Complete();
    }

    private static void Emit(XdmTreeBuilder b, IdentityConstraintTracker t, XElement e, XsdElementDecl decl)
    {
        var name = new QName(e.Name.NamespaceName, e.Name.LocalName);
        b.StartElement(name);
        t.StartElement(name, decl);
        foreach (var a in e.Attributes())
        {
            var an = new QName(a.Name.NamespaceName, a.Name.LocalName);
            var type = ((XsdComplexType)decl.Type).AttributeUses.First(u => u.Declaration.Name.Equals(an)).Declaration.Type;
            b.Attribute(an, a.Value);
            b.AnnotateLastAttribute(type);
            switch (t.Attribute(an, a.Value, type).Kind)
            {
                case IdentityIdKind.Id: b.MarkLastAttributeIdKind(idRef: false); break;
                case IdentityIdKind.IdRef: b.MarkLastAttributeIdKind(idRef: true); break;
            }
        }
        foreach (var c in e.Elements())
        {
            var child = (XsdElementDecl)((XsdModelGroup)((XsdComplexType)decl.Type).Particle!.Term).Particles
                .Select(p => p.Term).OfType<XsdElementDecl>().First(d => d.Name.Local == c.Name.LocalName);
            Emit(b, t, c, child);
        }
        ISchemaType? simple = decl.Type.Kind == SchemaTypeKind.Simple ? decl.Type : null;
        if (simple != null) { b.Text(e.Value); b.AnnotateCurrentElement(simple); }
        else b.AnnotateCurrentElement(decl.Type);
        switch (t.EndElement(simple != null ? e.Value : null, simple, false).Kind)
        {
            case IdentityIdKind.Id: b.MarkCurrentElementIdKind(idRef: false); break;
            case IdentityIdKind.IdRef: b.MarkCurrentElementIdKind(idRef: true); break;
        }
        b.EndElement();
    }

    private static string Eval(XdmDocument doc, string xpath) =>
        string.Join(",", XPathExpression.Compile(xpath, StaticContext.Default.WithLanguageVersion(XPathLanguageVersion.XPath31)).Evaluate((IItem?)doc.Root).Select(i => i is INode n ? n.Kind + ":" + n.Name.Local + "=" + n.StringValue : i.ToString()));

    [Fact]
    public void IdFindsElementsWithXsIdAttributesOfAnnotatedTrees()
    {
        var doc = Build("<r><e k='a'/><e k='b'/></r>");
        Assert.Equal("Element:e=", Eval(doc, "id('b')"));
        Assert.Equal("2", Eval(doc, "count(id('a b'))"));
        Assert.Equal("0", Eval(doc, "count(id('zzz'))"));
    }

    [Fact]
    public void IdIgnoresUnprefixedIdNamedAttributesThatAreNotTypedAsId()
    {
        // on an annotated tree the is-id property comes only from the schema type, not from the attribute name
        var doc = Build("<r><e id='x' k='real'/></r>");
        Assert.Equal("0", Eval(doc, "count(id('x'))"));
        Assert.Equal("1", Eval(doc, "count(id('real'))"));
    }

    [Fact]
    public void IdFindsElementsOfTypeXsId()
    {
        var doc = Build("<r><idel>q1</idel><e k='a'/></r>");
        Assert.Equal("Element:idel=q1", Eval(doc, "id('q1')"));
    }

    [Fact]
    public void ElementWithIdReturnsTheParentOfAnIdTypedElement()
    {
        // fn:id returns the xs:ID typed element itself, fn:element-with-id the element it identifies (its parent), in document order
        var doc = Build("<r><e k='a'/><idel>q1</idel></r>");
        Assert.Equal("Element:r=q1,Element:e=", Eval(doc, "element-with-id(('q1','a'))"));
    }

    [Fact]
    public void IdrefFindsAttributesAndElementsOfIdrefTypes()
    {
        var doc = Build("<r><e k='a' ref='a'/><e k='b' refs='a b'/><refel>b</refel></r>");
        Assert.Equal("Attribute:refs=a b,Element:refel=b", Eval(doc, "idref('b')"));
        Assert.Equal("Attribute:ref=a,Attribute:refs=a b", Eval(doc, "idref('a')"));
        Assert.Equal("0", Eval(doc, "count(idref('nothing'))"));
    }

    [Fact]
    public void UntypedTreesKeepTheNameBasedFallback()
    {
        var doc = XdmTreeBuilder.Parse("<r><e id='x'/></r>");
        Assert.Equal("1", Eval(doc, "count(id('x'))"));
    }
}
