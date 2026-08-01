using System.Xml.Linq;
using Xslt.Schema.Components;
using Xslt.Schema.Validation;
using Xslt.XPath.Schema;
using Xslt.XPath.Xdm;

namespace Xslt.Schema.Tests;

/// <summary>Identity constraints (cvc-identity-constraint.*) and ID/IDREF/ENTITY (cvc-id.*) through <see cref="IdentityConstraintTracker"/>, driven by a small instance walker over loaded schemas.</summary>
public class IdentityConstraintTests
{
    private const string XsdNs = "http://www.w3.org/2001/XMLSchema";

    private static XsdSchemaSet LoadChecked(string body, string attrs = "")
    {
        var r = SchemaLoaderTests.Compile(SchemaLoaderTests.Schema(body, attrs));
        Assert.True(!r.HasErrors, string.Join("\n", r.Diagnostics));
        return r.Schemas;
    }

    // ---- instance walker: finds declarations by name in the content models and feeds the tracker

    private static XsdElementDecl? FindChild(ISchemaType? type, QName name)
    {
        if (type is not XsdComplexType { Particle: { } p }) return null;
        return Find(p.Term, name);
    }

    private static XsdElementDecl? Find(XsdTerm term, QName name)
    {
        switch (term)
        {
            case XsdElementDecl e when e.Name.Equals(name): return e;
            case XsdModelGroup g:
                foreach (var c in g.Particles) if (Find(c.Term, name) is { } f) return f;
                break;
        }
        return null;
    }

    private static ISchemaType? AttributeType(ISchemaType? type, QName name) =>
        type is XsdComplexType ct ? ct.AttributeUses.FirstOrDefault(u => u.Declaration.Name.Equals(name))?.Declaration.Type : null;

    private static QName Q(XName n) => new(n.NamespaceName, n.LocalName);

    private static List<string> Run(XsdSchemaSet schema, string xml, Func<string, bool>? entities = null)
    {
        var codes = new List<string>();
        var tracker = new IdentityConstraintTracker(entities);
        var doc = XDocument.Parse(xml);
        Assert.True(schema.TryGetElement(Q(doc.Root!.Name), out var root));
        Walk(tracker, doc.Root, (XsdElementDecl)root, codes);
        codes.AddRange(tracker.EndDocument().Select(e => e.Code));
        return codes;
    }

    private static void Walk(IdentityConstraintTracker t, XElement e, XsdElementDecl decl, List<string> codes)
    {
        t.StartElement(Q(e.Name), decl);
        foreach (var a in e.Attributes().Where(a => !a.IsNamespaceDeclaration))
            codes.AddRange(t.Attribute(Q(a.Name), a.Value, AttributeType(decl.Type, Q(a.Name))).Errors.Select(x => x.Code));
        foreach (var c in e.Elements())
            Walk(t, c, FindChild(decl.Type, Q(c.Name)) ?? throw new InvalidOperationException("no declaration for " + c.Name), codes);
        ISchemaType? simple = decl.Type is XsdComplexType { SimpleContentType: { } sc } ? sc : decl.Type.Kind == SchemaTypeKind.Simple ? decl.Type : null;
        string? content = simple != null ? e.Value : null;
        codes.AddRange(t.EndElement(content, simple, nilled: false).Errors.Select(x => x.Code));
    }

    // ---- schemas

    private const string Catalog = @"
        <xs:element name='catalog'>
          <xs:complexType><xs:sequence>
            <xs:element name='item' maxOccurs='unbounded'>
              <xs:complexType><xs:attribute name='id' type='xs:string'/><xs:attribute name='ver' type='xs:int'/></xs:complexType>
            </xs:element>
          </xs:sequence></xs:complexType>
          <xs:{0} name='k'><xs:selector xpath='item'/><xs:field xpath='@id'/></xs:{0}>
        </xs:element>";

    [Theory]
    [InlineData("unique", "cvc-identity-constraint.4.1")]
    [InlineData("key", "cvc-identity-constraint.4.2.2")]
    public void DuplicateRejectedAcceptedDistinct(string category, string code)
    {
        var s = LoadChecked(string.Format(Catalog, category));
        Assert.Empty(Run(s, "<catalog><item id='a'/><item id='b'/></catalog>"));
        Assert.Equal([code], Run(s, "<catalog><item id='a'/><item id='a'/></catalog>"));
    }

    [Fact]
    public void UniqueIgnoresMissingFieldButKeyRejectsIt()
    {
        Assert.Empty(Run(LoadChecked(string.Format(Catalog, "unique")), "<catalog><item/><item/><item id='a'/></catalog>"));
        Assert.Equal(["cvc-identity-constraint.4.2.1", "cvc-identity-constraint.4.2.1"], Run(LoadChecked(string.Format(Catalog, "key")), "<catalog><item/><item id='a'/><item/></catalog>"));
    }

    [Fact]
    public void ValuesCompareInTheValueSpaceOfTheFieldType()
    {
        var s = LoadChecked(string.Format(Catalog, "unique").Replace("@id", "@ver"));
        // 1 and 01 are the same xs:int
        Assert.Equal(["cvc-identity-constraint.4.1"], Run(s, "<catalog><item ver='1'/><item ver='01'/></catalog>"));
        Assert.Empty(Run(s, "<catalog><item ver='1'/><item ver='2'/></catalog>"));
    }

    [Fact]
    public void MultipleFieldsFormTheKeySequence()
    {
        var s = LoadChecked(@"
            <xs:element name='r'><xs:complexType><xs:sequence>
              <xs:element name='p' maxOccurs='unbounded'><xs:complexType><xs:attribute name='a' type='xs:string'/><xs:attribute name='b' type='xs:string'/></xs:complexType></xs:element>
            </xs:sequence></xs:complexType>
              <xs:unique name='u'><xs:selector xpath='p'/><xs:field xpath='@a'/><xs:field xpath='@b'/></xs:unique>
            </xs:element>");
        Assert.Empty(Run(s, "<r><p a='1' b='1'/><p a='1' b='2'/><p a='2' b='1'/></r>"));
        Assert.Equal(["cvc-identity-constraint.4.1"], Run(s, "<r><p a='1' b='2'/><p a='1' b='2'/></r>"));
        // a missing second field excludes the selected element from the unique table
        Assert.Empty(Run(s, "<r><p a='1'/><p a='1'/></r>"));
    }

    [Fact]
    public void ElementFieldsAndNestedSelectorPaths()
    {
        var s = LoadChecked(@"
            <xs:element name='r'><xs:complexType><xs:sequence>
              <xs:element name='g' maxOccurs='unbounded'><xs:complexType><xs:sequence>
                <xs:element name='e' maxOccurs='unbounded'><xs:complexType><xs:sequence><xs:element name='n' type='xs:string'/></xs:sequence></xs:complexType></xs:element>
              </xs:sequence></xs:complexType></xs:element>
            </xs:sequence></xs:complexType>
              <xs:key name='k'><xs:selector xpath='g/e'/><xs:field xpath='n'/></xs:key>
            </xs:element>");
        Assert.Empty(Run(s, "<r><g><e><n>x</n></e></g><g><e><n>y</n></e></g></r>"));
        Assert.Equal(["cvc-identity-constraint.4.2.2"], Run(s, "<r><g><e><n>x</n></e></g><g><e><n>x</n></e></g></r>"));
    }

    [Fact]
    public void DescendantSelectorUnionAndSelfField()
    {
        var s = LoadChecked(@"
            <xs:element name='r'><xs:complexType><xs:sequence>
              <xs:element name='a' type='xs:string' maxOccurs='unbounded'/>
              <xs:element name='w'><xs:complexType><xs:sequence><xs:element name='b' type='xs:string' maxOccurs='unbounded'/></xs:sequence></xs:complexType></xs:element>
            </xs:sequence></xs:complexType>
              <xs:unique name='u'><xs:selector xpath='.//a | w/b'/><xs:field xpath='.'/></xs:unique>
            </xs:element>");
        Assert.Empty(Run(s, "<r><a>1</a><a>2</a><w><b>3</b></w></r>"));
        Assert.Equal(["cvc-identity-constraint.4.1"], Run(s, "<r><a>1</a><w><b>1</b></w></r>"));
    }

    [Fact]
    public void WildcardsAndNamespacePrefixes()
    {
        var path = IdentityPath.TryParse("p:*", new Dictionary<string, string> { ["p"] = "urn:t" }, false, out var err);
        Assert.NotNull(path);
        Assert.True(path!.MatchesElement([new QName("urn:t", "any")], 0, 1));
        Assert.False(path.MatchesElement([new QName("urn:other", "any")], 0, 1));
        Assert.False(path.MatchesElement([new QName("", "any")], 0, 1));
    }

    [Theory]
    [InlineData(".", 0, "", true)]
    [InlineData(".", 1, "a", false)]
    [InlineData("a", 1, "a", true)]
    [InlineData("a", 1, "b", false)]
    [InlineData("*", 1, "b", true)]
    [InlineData("a/b", 2, "a b", true)]
    [InlineData("a/b", 2, "a c", false)]
    [InlineData("./a", 1, "a", true)]
    [InlineData("child::a/child::b", 2, "a b", true)]
    [InlineData(".//b", 1, "b", true)]
    [InlineData(".//b", 3, "x y b", true)]
    [InlineData(".//b", 3, "x y c", false)]
    [InlineData("a//b", 3, "a x b", true)]
    [InlineData("a//b", 2, "a b", true)]
    [InlineData("a//b", 2, "x b", false)]
    [InlineData("//b", 2, "x b", true)]
    [InlineData("a|b", 1, "b", true)]
    [InlineData("a|b", 1, "c", false)]
    public void SelectorMatching(string xpath, int count, string names, bool expected)
    {
        var path = IdentityPath.TryParse(xpath, new Dictionary<string, string>(), false, out var err);
        Assert.True(path != null, err);
        var stack = names.Length == 0 ? [] : names.Split(' ').Select(n => new QName("", n)).ToList();
        Assert.Equal(count, stack.Count);
        Assert.Equal(expected, path!.MatchesElement(stack, 0, stack.Count));
    }

    [Theory]
    [InlineData("@a", "", "a", true)]
    [InlineData("@a", "", "b", false)]
    [InlineData("@*", "", "b", true)]
    [InlineData("x/@a", "x", "a", true)]
    [InlineData("x/@a", "", "a", false)]
    [InlineData("attribute::a", "", "a", true)]
    [InlineData(".//@a", "", "a", true)]
    [InlineData(".//@a", "p q", "a", true)]
    public void FieldAttributeMatching(string xpath, string names, string attr, bool expected)
    {
        var path = IdentityPath.TryParse(xpath, new Dictionary<string, string>(), true, out var err);
        Assert.True(path != null, err);
        var stack = names.Length == 0 ? [] : names.Split(' ').Select(n => new QName("", n)).ToList();
        Assert.Equal(expected, path!.MatchesAttribute(stack, 0, stack.Count, new QName("", attr)));
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("a/", false)]
    [InlineData("a/@b/c", false)]
    [InlineData("q:a", false)]
    [InlineData("a[1]", false)]
    [InlineData("1a", false)]
    public void InvalidPathsAreRejected(string xpath, bool ok)
    {
        Assert.Equal(ok, IdentityPath.TryParse(xpath, new Dictionary<string, string>(), true, out _) != null);
    }

    [Fact]
    public void SelectorCannotSelectAttributes() =>
        Assert.Null(IdentityPath.TryParse("@a", new Dictionary<string, string>(), false, out _));

    private const string Orders = @"
        <xs:element name='shop'>
          <xs:complexType><xs:sequence>
            <xs:element name='product' maxOccurs='unbounded'><xs:complexType><xs:attribute name='sku' type='xs:string'/></xs:complexType></xs:element>
            <xs:element name='order' minOccurs='0' maxOccurs='unbounded'><xs:complexType><xs:attribute name='sku' type='xs:string'/></xs:complexType></xs:element>
          </xs:sequence></xs:complexType>
          <xs:{0} name='productKey'><xs:selector xpath='product'/><xs:field xpath='@sku'/></xs:{0}>
          <xs:keyref name='orderRef' refer='productKey'><xs:selector xpath='order'/><xs:field xpath='@sku'/></xs:keyref>
        </xs:element>";

    [Theory]
    [InlineData("key")]
    [InlineData("unique")]
    public void KeyrefResolvesToKeyOrUnique(string category)
    {
        var s = LoadChecked(string.Format(Orders, category));
        Assert.Empty(Run(s, "<shop><product sku='a'/><product sku='b'/><order sku='b'/><order sku='a'/></shop>"));
        Assert.Equal(["cvc-identity-constraint.4.3"], Run(s, "<shop><product sku='a'/><order sku='zzz'/></shop>"));
    }

    [Fact]
    public void KeyrefWithMissingFieldIsNotChecked() =>
        Assert.Empty(Run(LoadChecked(string.Format(Orders, "key")), "<shop><product sku='a'/><order/></shop>"));

    // ---- scopes

    private const string Scoped = @"
        <xs:element name='doc'><xs:complexType><xs:sequence>
          <xs:element name='sec' maxOccurs='unbounded'>
            <xs:complexType><xs:sequence><xs:element name='p' maxOccurs='unbounded'><xs:complexType><xs:attribute name='n' type='xs:string'/></xs:complexType></xs:element></xs:sequence></xs:complexType>
            <xs:unique name='perSection'><xs:selector xpath='p'/><xs:field xpath='@n'/></xs:unique>
          </xs:element>
        </xs:sequence></xs:complexType></xs:element>";

    [Fact]
    public void ScopeIsTheDeclaringElementInstance()
    {
        var s = LoadChecked(Scoped);
        // the same value in two sections is fine, in one section it is not
        Assert.Empty(Run(s, "<doc><sec><p n='1'/></sec><sec><p n='1'/></sec></doc>"));
        Assert.Equal(["cvc-identity-constraint.4.1"], Run(s, "<doc><sec><p n='1'/><p n='1'/></sec></doc>"));
    }

    [Fact]
    public void KeyrefInChildReferencesKeyOfEnclosingScope()
    {
        var s = LoadChecked(@"
            <xs:element name='root'><xs:complexType><xs:sequence>
              <xs:element name='def' maxOccurs='unbounded'><xs:complexType><xs:attribute name='id' type='xs:string'/></xs:complexType></xs:element>
              <xs:element name='use' maxOccurs='unbounded'>
                <xs:complexType><xs:sequence><xs:element name='ref' maxOccurs='unbounded'><xs:complexType><xs:attribute name='to' type='xs:string'/></xs:complexType></xs:element></xs:sequence></xs:complexType>
                <xs:keyref name='kr' refer='k'><xs:selector xpath='ref'/><xs:field xpath='@to'/></xs:keyref>
              </xs:element>
            </xs:sequence></xs:complexType>
              <xs:key name='k'><xs:selector xpath='def'/><xs:field xpath='@id'/></xs:key>
            </xs:element>");
        Assert.Empty(Run(s, "<root><def id='a'/><use><ref to='a'/></use></root>"));
        Assert.Equal(["cvc-identity-constraint.4.3"], Run(s, "<root><def id='a'/><use><ref to='b'/></use></root>"));
    }

    [Fact]
    public void NestedScopesOfTheSameConstraintAreIndependent()
    {
        var s = LoadChecked(@"
            <xs:element name='node'><xs:complexType><xs:sequence>
              <xs:element ref='node' minOccurs='0' maxOccurs='unbounded'/>
            </xs:sequence><xs:attribute name='v' type='xs:string'/></xs:complexType>
              <xs:unique name='u'><xs:selector xpath='node'/><xs:field xpath='@v'/></xs:unique>
            </xs:element>");
        // siblings clash, cousins under different parents do not
        Assert.Empty(Run(s, "<node><node v='1'><node v='1'/></node><node v='2'><node v='1'/></node></node>"));
        Assert.Equal(["cvc-identity-constraint.4.1"], Run(s, "<node><node v='1'/><node v='1'/></node>"));
    }

    [Fact]
    public void SelectorDotSelectsTheScopeElementItself()
    {
        var s = LoadChecked(@"
            <xs:element name='r'><xs:complexType><xs:attribute name='a' type='xs:string' use='required'/></xs:complexType>
              <xs:key name='k'><xs:selector xpath='.'/><xs:field xpath='@a'/></xs:key>
            </xs:element>");
        Assert.Empty(Run(s, "<r a='x'/>"));
        Assert.Equal(["cvc-identity-constraint.4.2.1"], Run(s, "<r/>"));
    }

    [Fact]
    public void FieldMatchingTwoNodesIsAnError()
    {
        var s = LoadChecked(@"
            <xs:element name='r'><xs:complexType><xs:sequence>
              <xs:element name='i' maxOccurs='unbounded'><xs:complexType><xs:sequence><xs:element name='v' type='xs:string' maxOccurs='unbounded'/></xs:sequence></xs:complexType></xs:element>
            </xs:sequence></xs:complexType>
              <xs:unique name='u'><xs:selector xpath='i'/><xs:field xpath='v'/></xs:unique>
            </xs:element>");
        Assert.Contains("cvc-identity-constraint.3", Run(s, "<r><i><v>a</v><v>b</v></i></r>"));
        Assert.Empty(Run(s, "<r><i><v>a</v></i></r>"));
    }

    [Fact]
    public void InvalidXPathInAConstraintIsReported()
    {
        // the loader already rejects such paths; a programmatically built constraint reaches the tracker and is reported once
        var s = LoadChecked(string.Format(Catalog, "unique"));
        s.TryGetElement(new QName("", "catalog"), out var root);
        var decl = (XsdElementDecl)root;
        decl.IdentityConstraints[0].Selector = "item[1]";
        Assert.Contains("src-identity-constraint.xpath", Run(s, "<catalog><item id='a'/></catalog>"));
    }

    // ---- ID / IDREF / ENTITY

    private const string Ids = @"
        <xs:element name='r'><xs:complexType><xs:sequence>
          <xs:element name='e' maxOccurs='unbounded'><xs:complexType>
            <xs:attribute name='id' type='xs:ID'/><xs:attribute name='ref' type='xs:IDREF'/><xs:attribute name='refs' type='xs:IDREFS'/><xs:attribute name='ent' type='xs:ENTITY'/><xs:attribute name='ents' type='xs:ENTITIES'/>
          </xs:complexType></xs:element>
          <xs:element name='idel' type='xs:ID' minOccurs='0' maxOccurs='unbounded'/>
          <xs:element name='refel' type='xs:IDREF' minOccurs='0' maxOccurs='unbounded'/>
        </xs:sequence></xs:complexType></xs:element>";

    [Fact]
    public void DuplicateIdIsCvcId2()
    {
        var s = LoadChecked(Ids);
        Assert.Empty(Run(s, "<r><e id='a'/><e id='b'/></r>"));
        Assert.Equal(["cvc-id.2"], Run(s, "<r><e id='a'/><e id='a'/></r>"));
        Assert.Equal(["cvc-id.2"], Run(s, "<r><e id='a'/><idel>a</idel></r>"));
    }

    [Fact]
    public void DanglingIdrefIsCvcId1AtTheEndOfTheDocument()
    {
        var s = LoadChecked(Ids);
        Assert.Empty(Run(s, "<r><e ref='b'/><e id='b'/></r>"));   // forward reference is fine
        Assert.Equal(["cvc-id.1"], Run(s, "<r><e id='a' ref='zz'/></r>"));
        Assert.Equal(["cvc-id.1", "cvc-id.1"], Run(s, "<r><e id='a' refs='a x y'/></r>"));
        Assert.Empty(Run(s, "<r><e id='a' refs='a  a'/></r>"));
        Assert.Equal(["cvc-id.1"], Run(s, "<r><e id='a'/><refel>nope</refel></r>"));
    }

    [Fact]
    public void IdValueIsWhitespaceCollapsed()
    {
        var s = LoadChecked(Ids);
        Assert.Empty(Run(s, "<r><e id='a'/><e ref=' a '/></r>"));
    }

    [Fact]
    public void EntitiesAreCheckedAgainstUnparsedEntityDeclarations()
    {
        var s = LoadChecked(Ids);
        Func<string, bool> declared = n => n is "pic" or "logo";
        Assert.Empty(Run(s, "<r><e ent='pic' ents='pic logo'/></r>", declared));
        Assert.Equal(["cvc-entity.declared"], Run(s, "<r><e ent='nope'/></r>", declared));
        Assert.Equal(["cvc-entity.declared"], Run(s, "<r><e ents='pic nope'/></r>", declared));
        // without a callback the check is off
        Assert.Empty(Run(s, "<r><e ent='nope'/></r>"));
    }

    [Fact]
    public void ResultKindTellsTheDriverWhichXdmTableToFill()
    {
        var s = LoadChecked(Ids);
        var t = new IdentityConstraintTracker();
        Assert.True(s.TryGetElement(new QName("", "r"), out var r));
        t.StartElement(new QName("", "r"), (XsdElementDecl)r);
        var e = FindChild(((XsdElementDecl)r).Type, new QName("", "e"))!;
        t.StartElement(new QName("", "e"), e);
        Assert.Equal(IdentityIdKind.Id, t.Attribute(new QName("", "id"), "a", AttributeType(e.Type, new QName("", "id"))).Kind);
        Assert.Equal(IdentityIdKind.IdRef, t.Attribute(new QName("", "ref"), "a", AttributeType(e.Type, new QName("", "ref"))).Kind);
        Assert.Equal(IdentityIdKind.IdRef, t.Attribute(new QName("", "refs"), "a", AttributeType(e.Type, new QName("", "refs"))).Kind);
        Assert.Equal(IdentityIdKind.Entity, t.Attribute(new QName("", "ent"), "a", AttributeType(e.Type, new QName("", "ent"))).Kind);
        Assert.Equal(IdentityIdKind.None, t.Attribute(new QName("", "x"), "a", null).Kind);
        Assert.Equal(IdentityIdKind.None, t.EndElement(null, null, false).Kind);
        var idel = FindChild(((XsdElementDecl)r).Type, new QName("", "idel"))!;
        t.StartElement(new QName("", "idel"), idel);
        Assert.Equal(IdentityIdKind.Id, t.EndElement("q", idel.Type, false).Kind);
        t.EndElement(null, null, false);
        Assert.Empty(t.EndDocument());
    }

    [Fact]
    public void UserTypesDerivedFromIdAreIds()
    {
        var s = LoadChecked(@"
            <xs:simpleType name='MyId'><xs:restriction base='xs:ID'><xs:pattern value='x.*'/></xs:restriction></xs:simpleType>
            <xs:simpleType name='MyRefs'><xs:list itemType='xs:IDREF'/></xs:simpleType>
            <xs:element name='r'><xs:complexType><xs:attribute name='a' type='MyId'/><xs:attribute name='b' type='MyRefs'/></xs:complexType></xs:element>");
        Assert.Equal(["cvc-id.1"], Run(s, "<r a='x1' b='x1 x2'/>"));
        Assert.Equal(IdentityIdKind.Id, IdentityConstraintTracker.Classify(((XsdComplexType)((XsdElementDecl)GetElement(s, "r")).Type).AttributeUses[0].Declaration.Type));
    }

    private static ISchemaElementDecl GetElement(XsdSchemaSet s, string name) { s.TryGetElement(new QName("", name), out var d); return d; }

    [Fact]
    public void TrackerIsReusableAfterEndDocument()
    {
        var s = LoadChecked(string.Format(Catalog, "unique"));
        var t = new IdentityConstraintTracker();
        for (int i = 0; i < 2; i++)
        {
            var codes = new List<string>();
            var doc = XDocument.Parse("<catalog><item id='a'/></catalog>");
            s.TryGetElement(new QName("", "catalog"), out var root);
            Walk(t, doc.Root!, (XsdElementDecl)root, codes);
            Assert.Empty(codes);
            Assert.Empty(t.EndDocument());
        }
    }
}
