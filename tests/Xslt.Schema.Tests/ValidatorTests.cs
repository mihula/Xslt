using System.Xml.Linq;
using Xslt.Schema.Components;
using Xslt.Schema.Loading;
using Xslt.Schema.Validation;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Schema;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.Schema.Tests;

/// <summary>Unit tests of the validator state machine, one or more per cvc rule; codes are asserted, never messages.</summary>
public class ValidatorTests
{
    private const string Xs = "xmlns:xs='http://www.w3.org/2001/XMLSchema'";
    private const string Xsi = "xmlns:xsi='http://www.w3.org/2001/XMLSchema-instance'";

    private static XsdSchemaSet Schema(string body, string attrs = "")
    {
        var c = new XsdSchemaCompiler { Security = SchemaSecurityOptions.Permissive }.UseFullChecking();
        c.Add(XDocument.Parse($"<xs:schema {Xs} {attrs}>{body}</xs:schema>", LoadOptions.SetLineInfo));
        return c.Compile().GetSchemaOrThrow();
    }

    private static ValidationResult Run(XsdSchemaSet schema, string xml, ValidationMode mode = ValidationMode.Strict, bool tree = false, Action<SchemaValidatorOptions>? configure = null)
    {
        var options = new SchemaValidatorOptions { Mode = mode };
        configure?.Invoke(options);
        return new XsdValidator(schema, options).Validate(xml, tree);
    }

    private static string[] Codes(ValidationResult r) => r.Errors.Select(e => e.Code).ToArray();

    private static void AssertValid(ValidationResult r) => Assert.True(r.IsValid, string.Join("\n", r.Errors));

    private static void AssertCodes(ValidationResult r, params string[] codes)
    {
        Assert.False(r.IsValid, "expected errors " + string.Join(",", codes));
        foreach (var c in codes) Assert.Contains(c, Codes(r));
    }

    // ---------------------------------------------------------------- roots and modes

    [Fact]
    public void ValidDocumentIsAnnotated()
    {
        var s = Schema("<xs:element name='a'><xs:complexType><xs:sequence><xs:element name='b' type='xs:int' maxOccurs='unbounded'/></xs:sequence><xs:attribute name='n' type='xs:boolean'/></xs:complexType></xs:element>");
        var r = Run(s, "<a n='true'><b>1</b><b>2</b></a>", tree: true);
        AssertValid(r);
        Assert.Equal(Validity.Valid, r.Validity);
        var a = (XdmNode)r.Root!.Children.First();
        Assert.NotNull(a.TypeAnnotation);
        var attr = (XdmNode)a.Attributes.First();
        Assert.Equal("boolean", attr.TypeAnnotation!.Name.Local);
        var b = (XdmNode)a.Children.First();
        Assert.Equal("int", b.TypeAnnotation!.Name.Local);
    }

    [Fact]
    public void UndeclaredRootStrictIsCvcElt1AndLaxIsFine()
    {
        var s = Schema("<xs:element name='a' type='xs:string'/>");
        AssertCodes(Run(s, "<z/>"), "cvc-elt.1");
        AssertValid(Run(s, "<z><y/></z>", ValidationMode.Lax));
        var skip = Run(s, "<z/>", ValidationMode.Skip);
        AssertValid(skip);
        Assert.Equal(Validity.NotKnown, skip.Validity);
    }

    [Fact]
    public void LaxRootValidatesDeclaredChildren()
    {
        var s = Schema("<xs:element name='b' type='xs:int'/>");
        var r = Run(s, "<z><b>x</b></z>", ValidationMode.Lax);
        AssertCodes(r, "cvc-type.3.1.3");
    }

    [Fact]
    public void ErrorPathContainsSiblingIndexAndAttribute()
    {
        var s = Schema("<xs:element name='a'><xs:complexType><xs:sequence><xs:element name='b' maxOccurs='3'><xs:complexType><xs:attribute name='id' type='xs:int'/></xs:complexType></xs:element></xs:sequence></xs:complexType></xs:element>");
        var r = Run(s, "<a><b id='1'/><b id='x'/></a>");
        var e = Assert.Single(r.Errors);
        Assert.Equal("cvc-attribute.3", e.Code);
        Assert.Equal("/a/b[2]/@id", e.Path);
        Assert.NotNull(e.InnerCode);
    }

    // ---------------------------------------------------------------- content models

    private static readonly XsdSchemaSet SeqSchema = Schema("<xs:element name='a'><xs:complexType><xs:sequence><xs:element name='b'/><xs:element name='c' minOccurs='0'/></xs:sequence></xs:complexType></xs:element>");

    [Fact] public void UnexpectedElement() => AssertCodes(Run(SeqSchema, "<a><c/></a>"), "cvc-complex-type.2.4.a");
    [Fact] public void ExtraElementAfterEnd() => AssertCodes(Run(SeqSchema, "<a><b/><c/><d/></a>"), "cvc-complex-type.2.4.d");
    [Fact] public void IncompleteContent() => AssertCodes(Run(SeqSchema, "<a/>"), "cvc-complex-type.2.4.b");
    [Fact] public void ValidSequence() => AssertValid(Run(SeqSchema, "<a><b/><c/></a>"));

    [Fact]
    public void EmptyContentRejectsElementsAndText()
    {
        var s = Schema("<xs:element name='a'><xs:complexType/></xs:element>");
        AssertValid(Run(s, "<a/>"));
        AssertCodes(Run(s, "<a><b/></a>"), "cvc-complex-type.2.1");
        AssertCodes(Run(s, "<a> </a>"), "cvc-complex-type.2.1");
    }

    [Fact]
    public void ElementOnlyContentRejectsTextButNotWhitespace()
    {
        AssertValid(Run(SeqSchema, "<a>\n  <b/>\n</a>"));
        AssertCodes(Run(SeqSchema, "<a>x<b/></a>"), "cvc-complex-type.2.3");
    }

    [Fact]
    public void SimpleContentRejectsChildren()
    {
        var s = Schema("<xs:element name='a'><xs:complexType><xs:simpleContent><xs:extension base='xs:int'><xs:attribute name='u' type='xs:string'/></xs:extension></xs:simpleContent></xs:complexType></xs:element>");
        AssertValid(Run(s, "<a u='x'>5</a>"));
        AssertCodes(Run(s, "<a><b/></a>"), "cvc-complex-type.2.2");
        AssertCodes(Run(s, "<a>five</a>"), "cvc-type.3.1.3");
    }

    [Fact]
    public void MixedContentAllowsText()
    {
        var s = Schema("<xs:element name='a'><xs:complexType mixed='true'><xs:sequence><xs:element name='b' minOccurs='0' maxOccurs='unbounded'/></xs:sequence></xs:complexType></xs:element>");
        AssertValid(Run(s, "<a>one <b/> two <b/> three</a>"));
        AssertCodes(Run(s, "<a><c/></a>"), "cvc-complex-type.2.4.a");
    }

    [Fact]
    public void ChoiceAllAndOccurrence()
    {
        var s = Schema("<xs:element name='a'><xs:complexType><xs:choice maxOccurs='2'><xs:element name='x'/><xs:element name='y'/></xs:choice></xs:complexType></xs:element>" +
                       "<xs:element name='all'><xs:complexType><xs:all><xs:element name='p'/><xs:element name='q' minOccurs='0'/></xs:all></xs:complexType></xs:element>");
        AssertValid(Run(s, "<a><x/><y/></a>"));
        AssertCodes(Run(s, "<a><x/><y/><x/></a>"), "cvc-complex-type.2.4.d");
        AssertValid(Run(s, "<all><q/><p/></all>"));
        AssertCodes(Run(s, "<all><q/></all>"), "cvc-complex-type.2.4.b");
    }

    [Fact]
    public void SimpleTypedElementHasNoChildrenOrAttributes()
    {
        var s = Schema("<xs:element name='a' type='xs:string'/>");
        AssertCodes(Run(s, "<a><b/></a>"), "cvc-type.3.1.2");
        AssertCodes(Run(s, "<a q='1'/>"), "cvc-type.3.1.1");
    }

    // ---------------------------------------------------------------- attributes

    private static readonly XsdSchemaSet AttrSchema = Schema(
        "<xs:element name='a'><xs:complexType>" +
        "<xs:attribute name='req' type='xs:string' use='required'/>" +
        "<xs:attribute name='opt' type='xs:int' default='7'/>" +
        "<xs:attribute name='fix' type='xs:int' fixed='3'/>" +
        "</xs:complexType></xs:element>");

    [Fact] public void RequiredAttributeMissing() => AssertCodes(Run(AttrSchema, "<a/>"), "cvc-complex-type.4");
    [Fact] public void UndeclaredAttribute() => AssertCodes(Run(AttrSchema, "<a req='x' other='1'/>"), "cvc-complex-type.3.2.2");
    [Fact] public void InvalidAttributeValue() => AssertCodes(Run(AttrSchema, "<a req='x' opt='seven'/>"), "cvc-attribute.3");
    [Fact] public void FixedAttributeMismatch() => AssertCodes(Run(AttrSchema, "<a req='x' fix='4'/>"), "cvc-attribute.4");
    [Fact] public void FixedAttributeValueSpaceComparison() => AssertValid(Run(AttrSchema, "<a req='x' fix='03'/>"));

    [Fact]
    public void DefaultAttributeIsInserted()
    {
        var r = Run(AttrSchema, "<a req='x'/>", tree: true);
        AssertValid(r);
        var a = (XdmNode)r.Root!.Children.First();
        var attrs = a.Attributes.Cast<XdmNode>().ToDictionary(n => n.Name.Local, n => n.StringValue);
        Assert.Equal("7", attrs["opt"]);
        Assert.Equal("3", attrs["fix"]);
        Assert.Equal("int", a.Attributes.Cast<XdmNode>().First(n => n.Name.Local == "opt").TypeAnnotation!.Name.Local);
    }

    [Fact]
    public void DefaultsCanBeSwitchedOff()
    {
        var r = Run(AttrSchema, "<a req='x'/>", tree: true, configure: o => o.InsertDefaults = false);
        Assert.Single(((XdmNode)r.Root!.Children.First()).Attributes);
    }

    [Fact]
    public void ProhibitedAttributeInRestriction()
    {
        var s = Schema("<xs:complexType name='b'><xs:attribute name='p' type='xs:string'/></xs:complexType>" +
                       "<xs:complexType name='d'><xs:complexContent><xs:restriction base='b'><xs:attribute name='p' use='prohibited'/></xs:restriction></xs:complexContent></xs:complexType>" +
                       "<xs:element name='a' type='d'/>");
        AssertValid(Run(s, "<a/>"));
        AssertCodes(Run(s, "<a p='1'/>"), "cvc-complex-type.3.2.2");
    }

    [Theory]
    [InlineData("strict", "q='1'", "")]
    [InlineData("strict", "zz='1'", "cvc-assess-attr.1")]
    [InlineData("lax", "q='bad'", "cvc-attribute.3")]
    [InlineData("lax", "zz='1'", "")]
    [InlineData("skip", "q='bad'", "")]
    public void AttributeWildcards(string process, string attribute, string code)
    {
        var c = new XsdSchemaCompiler { Security = SchemaSecurityOptions.Permissive }.UseFullChecking();
        c.Add(XDocument.Parse($"<xs:schema {Xs} targetNamespace='urn:z'><xs:attribute name='q' type='xs:int'/></xs:schema>"));
        c.Add(XDocument.Parse($"<xs:schema {Xs}><xs:element name='a'><xs:complexType><xs:anyAttribute namespace='urn:z' processContents='{process}'/></xs:complexType></xs:element></xs:schema>"));
        var set = c.Compile().GetSchemaOrThrow();
        var r = Run(set, $"<a xmlns:z='urn:z' z:{attribute}/>");
        if (code.Length == 0) AssertValid(r); else AssertCodes(r, code);
    }

    [Fact]
    public void StrictAttributeWildcardWithoutDeclaration()
    {
        var s = Schema("<xs:element name='a'><xs:complexType><xs:anyAttribute processContents='strict'/></xs:complexType></xs:element>");
        AssertCodes(Run(s, "<a q='1'/>"), "cvc-assess-attr.1");
    }

    [Fact]
    public void WildcardNamespaceConstraintRejectsOtherNamespaces()
    {
        var s = Schema("<xs:element name='a'><xs:complexType><xs:anyAttribute namespace='##local' processContents='skip'/></xs:complexType></xs:element>");
        AssertValid(Run(s, "<a q='1'/>"));
        AssertCodes(Run(s, "<a z:q='1' xmlns:z='urn:z'/>"), "cvc-complex-type.3.2.2");
    }

    // ---------------------------------------------------------------- element values

    [Fact]
    public void InvalidSimpleValueCarriesFacetCode()
    {
        var s = Schema("<xs:element name='a'><xs:simpleType><xs:restriction base='xs:string'><xs:pattern value='[a-c]+'/></xs:restriction></xs:simpleType></xs:element>");
        AssertValid(Run(s, "<a>abc</a>"));
        var r = Run(s, "<a>xyz</a>");
        var e = Assert.Single(r.Errors);
        Assert.Equal("cvc-type.3.1.3", e.Code);
        Assert.Equal("cvc-pattern-valid", e.InnerCode);
    }

    [Fact]
    public void ElementDefaultIsInsertedAndFixedIsChecked()
    {
        var s = Schema("<xs:element name='d' type='xs:int' default='5'/><xs:element name='f' type='xs:int' fixed='9'/>");
        var r = Run(s, "<d/>", tree: true);
        AssertValid(r);
        Assert.Equal("5", r.Root!.Children.First().StringValue);
        AssertValid(Run(s, "<f>9</f>"));
        AssertValid(Run(s, "<f/>"));
        AssertCodes(Run(s, "<f>8</f>"), "cvc-elt.5.2.2.2.2");
    }

    [Fact]
    public void FixedValueOfMixedContent()
    {
        var s = Schema("<xs:element name='a' fixed='x y'><xs:complexType mixed='true'><xs:sequence><xs:element name='e' minOccurs='0'/></xs:sequence></xs:complexType></xs:element>");
        AssertValid(Run(s, "<a>x y</a>"));
        AssertCodes(Run(s, "<a>y x</a>"), "cvc-elt.5.2.2.2.2");
        AssertCodes(Run(s, "<a>x <e/>y</a>"), "cvc-elt.5.2.2.1");
    }

    [Fact]
    public void ListAndUnionTypedValues()
    {
        var s = Schema("<xs:simpleType name='ints'><xs:list itemType='xs:int'/></xs:simpleType>" +
                       "<xs:simpleType name='u'><xs:union memberTypes='xs:int xs:boolean'/></xs:simpleType>" +
                       "<xs:element name='l' type='ints'/><xs:element name='u' type='u'/>");
        var sink = new RecordingSink();
        new XsdValidator(s).CreateValidator(sink).Feed("<l>1 2 3</l>");
        Assert.Equal(3, sink.Ends.Single().TypedValue!.Count);
        sink = new RecordingSink();
        new XsdValidator(s).CreateValidator(sink).Feed("<u>true</u>");
        Assert.Equal(XsType.Boolean, Assert.Single(sink.Ends.Single().TypedValue!).Type);
        AssertCodes(Run(s, "<l>1 x</l>"), "cvc-type.3.1.3");
    }

    // ---------------------------------------------------------------- xsi:type

    private static readonly XsdSchemaSet TypeSchema = Schema(
        "<xs:complexType name='base'><xs:sequence><xs:element name='x' type='xs:string'/></xs:sequence></xs:complexType>" +
        "<xs:complexType name='ext'><xs:complexContent><xs:extension base='base'><xs:sequence><xs:element name='y' type='xs:int'/></xs:sequence></xs:extension></xs:complexContent></xs:complexType>" +
        "<xs:complexType name='other'><xs:sequence><xs:element name='x'/></xs:sequence></xs:complexType>" +
        "<xs:complexType name='abs' abstract='true'><xs:sequence><xs:element name='x'/></xs:sequence></xs:complexType>" +
        "<xs:complexType name='blk' block='extension'><xs:sequence><xs:element name='x'/></xs:sequence></xs:complexType>" +
        "<xs:complexType name='blkext'><xs:complexContent><xs:extension base='blk'/></xs:complexContent></xs:complexType>" +
        "<xs:element name='r' type='base'/><xs:element name='b' type='blk'/><xs:element name='ab' type='abs'/>");

    [Fact]
    public void XsiTypeWithDerivedType()
    {
        AssertValid(Run(TypeSchema, $"<r {Xsi} xsi:type='ext'><x>a</x><y>2</y></r>"));
    }

    [Fact]
    public void XsiTypeNotDerived() => AssertCodes(Run(TypeSchema, $"<r {Xsi} xsi:type='other'><x/></r>"), "cvc-elt.4.3");
    [Fact] public void XsiTypeUnknown() => AssertCodes(Run(TypeSchema, $"<r {Xsi} xsi:type='nope'><x/></r>"), "cvc-elt.4.2");
    [Fact] public void XsiTypeMalformed() => AssertCodes(Run(TypeSchema, $"<r {Xsi} xsi:type='a:b:c'><x/></r>"), "cvc-elt.4.1");
    [Fact] public void XsiTypeBlockedByType() => AssertCodes(Run(TypeSchema, $"<b {Xsi} xsi:type='blkext'><x/></b>"), "cvc-elt.4.3");

    [Fact]
    public void AbstractTypeNeedsXsiType()
    {
        AssertCodes(Run(TypeSchema, "<ab><x/></ab>"), "cvc-type.2");
        var s = Schema("<xs:complexType name='abs' abstract='true'><xs:sequence><xs:element name='x'/></xs:sequence></xs:complexType>" +
                       "<xs:complexType name='conc'><xs:complexContent><xs:extension base='abs'/></xs:complexContent></xs:complexType><xs:element name='ab' type='abs'/>");
        AssertValid(Run(s, $"<ab {Xsi} xsi:type='conc'><x/></ab>"));
    }

    [Fact]
    public void XsiTypeAnnotatesTheNamedType()
    {
        var r = Run(TypeSchema, $"<r {Xsi} xsi:type='ext'><x>a</x><y>2</y></r>", tree: true);
        AssertValid(r);
        Assert.Equal("ext", ((XdmNode)r.Root!.Children.First()).TypeAnnotation!.Name.Local);
    }

    [Fact]
    public void XsiTypeOnSimpleElementWithBuiltInDerivation()
    {
        var s = Schema("<xs:element name='a' type='xs:decimal'/>");
        AssertValid(Run(s, $"<a {Xsi} {Xs} xsi:type='xs:integer'>3</a>"));
        AssertCodes(Run(s, $"<a {Xsi} {Xs} xsi:type='xs:string'>3</a>"), "cvc-elt.4.3");
    }

    // ---------------------------------------------------------------- xsi:nil

    private static readonly XsdSchemaSet NilSchema = Schema(
        "<xs:element name='n' nillable='true'><xs:complexType><xs:sequence><xs:element name='c'/></xs:sequence><xs:attribute name='k' type='xs:int'/></xs:complexType></xs:element>" +
        "<xs:element name='nf' nillable='true' fixed='5' type='xs:int'/><xs:element name='nn' type='xs:string'/>");

    [Fact]
    public void NilledElementSkipsContentRules()
    {
        var r = Run(NilSchema, $"<n {Xsi} xsi:nil='true' k='1'/>", tree: true);
        AssertValid(r);
        Assert.True(((XdmNode)r.Root!.Children.First()).IsNilled);
    }

    [Fact] public void NilFalseNeedsContent() => AssertCodes(Run(NilSchema, $"<n {Xsi} xsi:nil='false'/>"), "cvc-complex-type.2.4.b");
    [Fact] public void NilledWithContent() => AssertCodes(Run(NilSchema, $"<n {Xsi} xsi:nil='true'><c/></n>"), "cvc-elt.3.2.1");
    [Fact] public void NilledWithText() => AssertCodes(Run(NilSchema, $"<nf {Xsi} xsi:nil='true'>5</nf>"), "cvc-elt.3.2.1");
    [Fact] public void NilledWithFixed() => AssertCodes(Run(NilSchema, $"<nf {Xsi} xsi:nil='true'/>"), "cvc-elt.3.2.2");
    [Fact] public void NilOnNonNillable() => AssertCodes(Run(NilSchema, $"<nn {Xsi} xsi:nil='true'/>"), "cvc-elt.3.1");
    [Fact] public void NilInvalidBoolean() => AssertCodes(Run(NilSchema, $"<n {Xsi} xsi:nil='maybe'><c/></n>"), "cvc-datatype-valid.1.2.1");

    // ---------------------------------------------------------------- abstract elements, substitution groups, wildcards

    [Fact]
    public void AbstractElementAndSubstitutionGroup()
    {
        var s = Schema("<xs:element name='head' type='xs:decimal' abstract='true'/>" +
                       "<xs:element name='m1' type='xs:int' substitutionGroup='head'/>" +
                       "<xs:element name='holder'><xs:complexType><xs:sequence><xs:element ref='head' maxOccurs='unbounded'/></xs:sequence></xs:complexType></xs:element>");
        AssertCodes(Run(s, "<head>x</head>"), "cvc-elt.2");
        var r = Run(s, "<holder><m1>5</m1></holder>", tree: true);
        AssertValid(r);
        var m1 = (XdmNode)r.Root!.Children.First().Children.First();
        Assert.Equal("int", m1.TypeAnnotation!.Name.Local);
        AssertCodes(Run(s, "<holder><head>1</head></holder>"), "cvc-complex-type.2.4.a");
        AssertCodes(Run(s, "<holder><m1>five</m1></holder>"), "cvc-type.3.1.3");
    }

    [Theory]
    [InlineData("strict", "<w><x>1</x></w>", "cvc-complex-type.2.4.c")]
    [InlineData("lax", "<w><x>1</x></w>", "")]
    [InlineData("skip", "<w><x>1</x></w>", "")]
    [InlineData("strict", "<w><k>1</k></w>", "")]
    [InlineData("lax", "<w><k>one</k></w>", "cvc-type.3.1.3")]
    [InlineData("skip", "<w><k>one</k></w>", "")]
    public void ElementWildcardProcessContents(string process, string xml, string code)
    {
        var s = Schema($"<xs:element name='w'><xs:complexType><xs:sequence><xs:any processContents='{process}'/></xs:sequence></xs:complexType></xs:element><xs:element name='k' type='xs:int'/>");
        var r = Run(s, xml);
        if (code.Length == 0) AssertValid(r); else AssertCodes(r, code);
    }

    [Fact]
    public void UrTypeAcceptsAnything()
    {
        var s = Schema("<xs:element name='a'/>");
        AssertValid(Run(s, "<a x='1'>text<b><c/></b></a>"));
    }

    // ---------------------------------------------------------------- schema location hints

    private static (XsdSchemaSet Empty, SchemaResolver Resolver) HintSetup()
    {
        var empty = Schema("<xs:element name='other' type='xs:string'/>");
        SchemaResolver resolver = (uri, ns) => uri.AbsoluteUri.EndsWith("hint.xsd")
            ? new MemoryStream(System.Text.Encoding.UTF8.GetBytes($"<xs:schema {Xs} targetNamespace='urn:h' xmlns='urn:h' elementFormDefault='qualified'><xs:element name='h' type='xs:int'/></xs:schema>"))
            : null;
        return (empty, resolver);
    }

    [Fact]
    public void HintsAreIgnoredByDefault()
    {
        var (s, resolver) = HintSetup();
        var r = Run(s, $"<h xmlns='urn:h' {Xsi} xsi:schemaLocation='urn:h hint.xsd'>5</h>", configure: o => { o.SchemaResolver = resolver; o.BaseUri = "file:///x/doc.xml"; });
        AssertCodes(r, "cvc-elt.1");
    }

    [Fact]
    public void HintsLoadWhenAllowed()
    {
        var (s, resolver) = HintSetup();
        void Cfg(SchemaValidatorOptions o) { o.AllowSchemaLocationHints = true; o.SchemaResolver = resolver; o.BaseUri = "file:///x/doc.xml"; }
        AssertValid(Run(s, $"<h xmlns='urn:h' {Xsi} xsi:schemaLocation='urn:h hint.xsd'>5</h>", configure: Cfg));
        AssertCodes(Run(s, $"<h xmlns='urn:h' {Xsi} xsi:schemaLocation='urn:h hint.xsd'>five</h>", configure: Cfg), "cvc-type.3.1.3");
    }

    [Fact]
    public void HintsOutsideTheSecurityPolicyAreDeniedWithAWarning()
    {
        var s = Schema("<xs:element name='other' type='xs:string'/>");
        var dir = Path.Combine(Path.GetTempPath(), "xsd-hint-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var outside = Path.Combine(dir, "secret.xsd");
        File.WriteAllText(outside, $"<xs:schema {Xs} targetNamespace='urn:h'><xs:element name='h' type='xs:int'/></xs:schema>");
        try
        {
            var r = Run(s, $"<h xmlns='urn:h' {Xsi} xsi:schemaLocation='urn:h {new Uri(outside).AbsoluteUri}'>5</h>",
                configure: o => { o.AllowSchemaLocationHints = true; o.BaseUri = "file:///nonexistent-dir/doc.xml"; });
            AssertCodes(r, "cvc-elt.1");
            Assert.Contains(r.Warnings, w => w.Contains("XSEC0001"));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void HintsFromAnAllowedDirectoryLoad()
    {
        var s = Schema("<xs:element name='other' type='xs:string'/>");
        var dir = Path.Combine(Path.GetTempPath(), "xsd-hint-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "ok.xsd"), $"<xs:schema {Xs} targetNamespace='urn:h' xmlns='urn:h'><xs:element name='h' type='xs:int'/></xs:schema>");
        try
        {
            var r = Run(s, $"<h xmlns='urn:h' {Xsi} xsi:schemaLocation='urn:h ok.xsd'>5</h>",
                configure: o => { o.AllowSchemaLocationHints = true; o.BaseUri = new Uri(Path.Combine(dir, "doc.xml")).AbsoluteUri; });
            AssertValid(r);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void NoNamespaceHint()
    {
        var s = Schema("<xs:element name='other' type='xs:string'/>", "targetNamespace='urn:o'");
        SchemaResolver resolver = (uri, ns) => new MemoryStream(System.Text.Encoding.UTF8.GetBytes($"<xs:schema {Xs}><xs:element name='q' type='xs:int'/></xs:schema>"));
        AssertValid(Run(s, $"<q {Xsi} xsi:noNamespaceSchemaLocation='q.xsd'>1</q>", configure: o => { o.AllowSchemaLocationHints = true; o.SchemaResolver = resolver; o.BaseUri = "file:///d/x.xml"; }));
    }

    // ---------------------------------------------------------------- drivers and the push API

    [Fact]
    public void XdmTreeIsRevalidatedIntoANewAnnotatedTree()
    {
        var s = Schema("<xs:element name='a'><xs:complexType><xs:sequence><xs:element name='b' type='xs:int'/></xs:sequence><xs:attribute name='d' type='xs:date' default='2020-01-02'/></xs:complexType></xs:element>");
        var source = XdmTreeBuilder.Parse("<a><b>12</b></a>");
        Assert.False(source.HasTypeAnnotations);
        var r = new XsdValidator(s).Validate(source.Root);
        AssertValid(r);
        Assert.False(source.HasTypeAnnotations);   // the source is untouched
        Assert.True(r.Document!.HasTypeAnnotations);
        var a = (XdmNode)r.Root!.Children.First();
        Assert.Equal("d", ((XdmNode)a.Attributes.First()).Name.Local);
        Assert.Equal("int", ((XdmNode)a.Children.First()).TypeAnnotation!.Name.Local);
    }

    [Fact]
    public void XdmElementSubtreeWithGoverningType()
    {
        var s = Schema("<xs:simpleType name='small'><xs:restriction base='xs:int'><xs:maxInclusive value='9'/></xs:restriction></xs:simpleType>");
        s.TryGetType(new QName("", "small"), out var small);
        var ok = XdmTreeBuilder.Parse("<x>5</x>");
        var bad = XdmTreeBuilder.Parse("<x>50</x>");
        var v = new XsdValidator(s);
        AssertValid(v.Validate((XdmNode)ok.Root.Children.First(), ValidationMode.Strict, small));
        AssertCodes(v.Validate((XdmNode)bad.Root.Children.First(), ValidationMode.Strict, small), "cvc-type.3.1.3");
        var typed = v.Validate((XdmNode)ok.Root.Children.First(), ValidationMode.Strict, small);
        Assert.Equal("small", typed.Root!.TypeAnnotation!.Name.Local);
    }

    [Fact]
    public void XDocumentAndReaderDrivers()
    {
        var s = Schema("<xs:element name='a' type='xs:int'/>");
        var v = new XsdValidator(s);
        AssertValid(v.Validate(XDocument.Parse("<a>1</a>")));
        AssertCodes(v.Validate(XDocument.Parse("<a>x</a>")), "cvc-type.3.1.3");
        Assert.Equal(1, v.Validate("<a>x</a>").Errors[0].Line);
    }

    [Fact]
    public void ValidateTreeNotWellFormedIsAnXmlException()
    {
        var s = Schema("<xs:element name='a' type='xs:int'/>");
        Assert.ThrowsAny<System.Xml.XmlException>(() => new XsdValidator(s).Validate("<a>"));
    }

    [Fact]
    public void PushApiWithSinkAndSubtreeMode()
    {
        var s = Schema("<xs:element name='b' type='xs:int'/>");
        var sink = new RecordingSink();
        var v = new SchemaValidator(s, new SchemaValidatorOptions { Mode = ValidationMode.Skip }, sink);
        v.StartDocument();
        v.BeginSubtree(ValidationMode.Strict);
        v.StartElement(new QName("", "b"));
        v.Characters("12");
        v.EndElement();
        v.EndDocument();
        Assert.Empty(v.Errors);
        Assert.Equal("int", sink.Starts.Single().Type!.Name.Local);
        Assert.Equal(Validity.Valid, sink.Ends.Single().Validity);
    }

    [Fact]
    public void StartTagClosesImplicitlySoXsiTypeMayComeLast()
    {
        var s = Schema("<xs:complexType name='t'><xs:sequence/><xs:attribute name='p' type='xs:int'/></xs:complexType><xs:element name='e' type='xs:anyType'/>");
        var v = new SchemaValidator(s);
        v.StartDocument();
        v.StartElement(new QName("", "e"));
        v.Attribute(new QName("", "p"), "1");
        v.Attribute(new QName(SchemaValidator.XsiNamespace, "type", "xsi"), "t");
        v.EndElement();
        Assert.Empty(v.EndDocument().Errors);
    }

    [Fact]
    public void ValidateStandaloneAttribute()
    {
        var s = Schema("<xs:attribute name='n' type='xs:int'/>");
        var v = new SchemaValidator(s);
        var ok = v.ValidateAttribute(new QName("", "n"), "5");
        Assert.Equal(Validity.Valid, ok.Validity);
        var errors = new List<ValidationError>();
        var bad = v.ValidateAttribute(new QName("", "n"), "x", errors: errors);
        Assert.Equal(Validity.Invalid, bad.Validity);
        Assert.Equal("cvc-attribute.3", Assert.Single(errors).Code);
        var missing = v.ValidateAttribute(new QName("", "zz"), "1", ValidationMode.Strict, errors: errors);
        Assert.Equal("cvc-assess-attr.1", errors[^1].Code);
        Assert.Equal(Validity.NotKnown, v.ValidateAttribute(new QName("", "zz"), "1", ValidationMode.Lax).Validity);
        _ = missing;
    }

    [Fact]
    public void NamespaceDeclarationsFlowToTheTreeAndResolveQNames()
    {
        var s = Schema("<xs:element name='q' type='xs:QName'/>");
        var r = Run(s, "<q xmlns:p='urn:p'>p:x</q>", tree: true);
        AssertValid(r);
        Assert.Contains(((XdmNode)r.Root!.Children.First()).InScopeNamespaces(), n => n.prefix == "p");
        AssertCodes(Run(s, "<q>nope:x</q>"), "cvc-type.3.1.3");
    }

    // ---------------------------------------------------------------- the identity hook

    private sealed class CountingTracker : IIdentityConstraintTracker
    {
        public int Starts, Attributes, Ends, Finished;
        public readonly List<string> Names = [];
        public void StartElement(QName name, XsdElementDecl? declaration) { Starts++; Names.Add(name.Local + (declaration == null ? "?" : "")); }
        public IdentityResult Attribute(QName name, string value, ISchemaType? type) { Attributes++; return IdentityResult.None; }
        public IdentityResult EndElement(string? simpleContent, ISchemaType? simpleType, bool nilled)
        {
            Ends++;
            return simpleContent == "bad" ? new IdentityResult(IdentityIdKind.None, [new IdentityError("cvc-id.2", "reported by tracker")]) : IdentityResult.None;
        }
        public IReadOnlyList<IdentityError> EndDocument() { Finished++; return []; }
    }

    [Fact]
    public void TrackerSeesEveryElementAndAttributeAndCanReportErrors()
    {
        var s = Schema("<xs:element name='a'><xs:complexType><xs:sequence><xs:element name='b' type='xs:string' maxOccurs='2'/></xs:sequence><xs:attribute name='k' type='xs:string'/></xs:complexType></xs:element>");
        var t = new CountingTracker();
        var r = Run(s, "<a k='1'><b>ok</b><b>bad</b></a>", configure: o => o.IdentityTrackerFactory = _ => t);
        Assert.Equal((3, 1, 3, 1), (t.Starts, t.Attributes, t.Ends, t.Finished));
        Assert.Equal(["a", "b", "b"], t.Names);
        var e = Assert.Single(r.Errors);
        Assert.Equal("/a/b[2]", e.Path);
    }

    [Fact]
    public void TrackerFactoryMayReturnNullAndCheckingCanBeSwitchedOff()
    {
        var s = Schema("<xs:element name='a'><xs:complexType><xs:sequence><xs:element name='i' type='xs:ID' maxOccurs='2'/></xs:sequence></xs:complexType></xs:element>");
        const string dup = "<a><i>x</i><i>x</i></a>";
        AssertCodes(Run(s, dup), "cvc-id.2");
        AssertValid(Run(s, dup, configure: o => o.IdentityTrackerFactory = _ => null));
        AssertValid(Run(s, dup, configure: o => o.CheckIdentityConstraints = false));
    }

    [Fact]
    public void DefaultTrackerChecksIdIdrefAndKeys()
    {
        var s = Schema("<xs:element name='r'><xs:complexType><xs:sequence>" +
                       "<xs:element name='item' maxOccurs='unbounded'><xs:complexType><xs:attribute name='id' type='xs:ID'/><xs:attribute name='ref' type='xs:IDREF'/><xs:attribute name='k' type='xs:string'/></xs:complexType></xs:element>" +
                       "</xs:sequence></xs:complexType>" +
                       "<xs:unique name='u'><xs:selector xpath='item'/><xs:field xpath='@k'/></xs:unique></xs:element>");
        AssertValid(Run(s, "<r><item id='a' k='1'/><item id='b' ref='a' k='2'/></r>"));
        AssertCodes(Run(s, "<r><item id='a'/><item id='a'/></r>"), "cvc-id.2");
        AssertCodes(Run(s, "<r><item id='a' ref='zzz'/></r>"), "cvc-id.1");
        AssertCodes(Run(s, "<r><item k='1'/><item k='1'/></r>"), "cvc-identity-constraint.4.1");
    }

    [Fact]
    public void IdTablesOfTheBuiltTreeAreFilled()
    {
        var s = Schema("<xs:element name='r'><xs:complexType><xs:sequence><xs:element name='i' maxOccurs='unbounded'><xs:complexType><xs:attribute name='id' type='xs:ID'/></xs:complexType></xs:element></xs:sequence></xs:complexType></xs:element>");
        var r = Run(s, "<r><i id='one'/><i id='two'/></r>", tree: true);
        AssertValid(r);
        var found = XPathExpression.Compile("fn:id('two')", StaticContext.Default.WithLanguageVersion(XPathLanguageVersion.XPath31)).Evaluate((IItem?)r.Document!.Root).ToArray();
        Assert.Equal("i", ((INode)Assert.Single(found)).Name.Local);
    }

    // ---------------------------------------------------------------- helpers

    private sealed class RecordingSink : IValidatedContentSink
    {
        public readonly List<ValidatedElementStart> Starts = [];
        public readonly List<ValidatedElementEnd> Ends = [];
        public void StartDocument(string? baseUri) { }
        public void StartElement(ValidatedElementStart element) => Starts.Add(element);
        public void Text(string value) { }
        public void Comment(string value) { }
        public void ProcessingInstruction(string target, string data) { }
        public void EndElement(ValidatedElementEnd element) => Ends.Add(element);
        public void EndDocument() { }
    }
}

internal static class ValidatorTestExtensions
{
    /// <summary>Feeds a small well-formed document (elements, attributes, text) through the push API.</summary>
    public static void Feed(this SchemaValidator v, string xml)
    {
        var doc = XDocument.Parse(xml);
        v.StartDocument();
        void Walk(XElement e)
        {
            v.StartElement(new QName(e.Name.NamespaceName, e.Name.LocalName));
            foreach (var a in e.Attributes().Where(a => !a.IsNamespaceDeclaration)) v.Attribute(new QName(a.Name.NamespaceName, a.Name.LocalName), a.Value);
            foreach (var n in e.Nodes())
            {
                if (n is XElement c) Walk(c);
                else if (n is XText t) v.Characters(t.Value);
            }
            v.EndElement();
        }
        Walk(doc.Root!);
        v.EndDocument();
    }
}
