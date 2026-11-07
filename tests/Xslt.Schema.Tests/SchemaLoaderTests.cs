using System.Xml.Linq;
using Xslt.Schema;
using Xslt.Schema.Components;
using Xslt.Schema.Loading;
using Xslt.XPath.Schema;
using Xslt.XPath.Xdm;

namespace Xslt.Schema.Tests;

public class SchemaLoaderTests
{
    internal const string Xs = "xmlns:xs='http://www.w3.org/2001/XMLSchema'";

    internal static SchemaCompilationResult Compile(string xsd, Action<XsdSchemaCompiler>? configure = null)
    {
        var c = new XsdSchemaCompiler { Security = SchemaSecurityOptions.Permissive };
        configure?.Invoke(c);
        c.Add(XDocument.Parse(xsd, LoadOptions.SetLineInfo));
        return c.Compile();
    }

    internal static string Schema(string body, string attrs = "") => $"<xs:schema {Xs} {attrs}>{body}</xs:schema>";

    internal static string[] Codes(SchemaCompilationResult r) => r.Diagnostics.Select(d => d.Code).ToArray();

    private static XsdSchemaSet Good(string xsd, Action<XsdSchemaCompiler>? configure = null)
    {
        var r = Compile(xsd, configure);
        Assert.True(!r.HasErrors, string.Join("\n", r.Diagnostics));
        return r.Schemas;
    }

    // ---------------------------------------------------------------- good schemas

    [Fact]
    public void GlobalElementAndNamedTypes()
    {
        var s = Good(Schema(@"
            <xs:element name='a' type='xs:string'/>
            <xs:element name='b' type='T'/>
            <xs:complexType name='T'><xs:sequence><xs:element name='x' type='xs:int' minOccurs='0' maxOccurs='unbounded'/></xs:sequence><xs:attribute name='id' type='xs:ID' use='required'/></xs:complexType>
            <xs:simpleType name='S'><xs:restriction base='xs:string'><xs:maxLength value='5'/><xs:pattern value='[a-z]+'/></xs:restriction></xs:simpleType>"));
        Assert.True(s.TryGetElement(new QName("", "a"), out var a));
        Assert.Equal("string", a.Type.Name.Local);
        Assert.True(s.TryGetElement(new QName("", "b"), out var b));
        var t = Assert.IsType<XsdComplexType>(b.Type);
        Assert.Equal(ComplexContentKind.ElementOnly, t.Content);
        var seq = Assert.IsType<XsdModelGroup>(t.Particle!.Term);
        var x = Assert.IsType<XsdElementDecl>(seq.Particles[0].Term);
        Assert.Equal(XsdParticle.Unbounded, seq.Particles[0].MaxOccurs);
        Assert.Equal(0, seq.Particles[0].MinOccurs);
        Assert.Equal("int", x.Type.Name.Local);
        var use = Assert.Single(t.AttributeUses);
        Assert.True(use.Required);
        Assert.True(s.TryGetType(new QName("", "S"), out var st));
        var simple = Assert.IsType<XsdSimpleType>(st);
        Assert.Equal(5, simple.Facets.MaxLength);
        Assert.Equal("[a-z]+", Assert.Single(Assert.Single(simple.Facets.Patterns)));
        Assert.Equal(XsType.String, simple.PrimitiveType);
    }

    [Fact]
    public void TargetNamespaceAndFormDefaults()
    {
        var s = Good(Schema(@"
            <xs:element name='root'><xs:complexType><xs:sequence>
              <xs:element name='q'/><xs:element name='u' form='unqualified'/></xs:sequence>
              <xs:attribute name='qa' form='qualified'/><xs:attribute name='ua'/></xs:complexType></xs:element>",
            "targetNamespace='urn:t' elementFormDefault='qualified' xmlns='urn:t'"));
        Assert.True(s.TryGetElement(new QName("urn:t", "root"), out var root));
        var ct = (XsdComplexType)root.Type;
        var seq = (XsdModelGroup)ct.Particle!.Term;
        Assert.Equal("urn:t", ((XsdElementDecl)seq.Particles[0].Term).Name.Namespace);
        Assert.Equal("", ((XsdElementDecl)seq.Particles[1].Term).Name.Namespace);
        Assert.Equal("urn:t", ct.AttributeUses[0].Declaration.Name.Namespace);
        Assert.Equal("", ct.AttributeUses[1].Declaration.Name.Namespace);
        Assert.Equal(DeclarationScope.Local, ((XsdElementDecl)seq.Particles[0].Term).Scope);
    }

    [Fact]
    public void BlockAndFinalDefaults()
    {
        var s = Good(Schema(@"
            <xs:element name='e' type='xs:string'/>
            <xs:complexType name='C'><xs:sequence/></xs:complexType>
            <xs:complexType name='D' block='extension' final='#all'><xs:sequence/></xs:complexType>
            <xs:simpleType name='S'><xs:restriction base='xs:string'/></xs:simpleType>",
            "blockDefault='#all' finalDefault='restriction'"));
        s.TryGetElement(new QName("", "e"), out var e);
        Assert.Equal(DerivationSet.Extension | DerivationSet.Restriction | DerivationSet.Substitution, ((XsdElementDecl)e).Block);
        s.TryGetType(new QName("", "C"), out var c);
        Assert.Equal(DerivationSet.Extension | DerivationSet.Restriction, ((XsdComplexType)c).Block);
        Assert.Equal(DerivationSet.Restriction, ((XsdComplexType)c).Final);
        s.TryGetType(new QName("", "D"), out var d);
        Assert.Equal(DerivationSet.Extension, ((XsdComplexType)d).Block);
        Assert.Equal(DerivationSet.Extension | DerivationSet.Restriction, ((XsdComplexType)d).Final);
        s.TryGetType(new QName("", "S"), out var st);
        Assert.Equal(DerivationSet.Restriction, ((XsdSimpleType)st).Final);
    }

    [Fact]
    public void ListUnionAndAnonymousTypes()
    {
        var s = Good(Schema(@"
            <xs:simpleType name='L'><xs:list itemType='xs:int'/></xs:simpleType>
            <xs:simpleType name='U'><xs:union memberTypes='xs:int L'><xs:simpleType><xs:restriction base='xs:string'><xs:enumeration value='a'/><xs:enumeration value='b'/></xs:restriction></xs:simpleType></xs:union></xs:simpleType>
            <xs:simpleType name='LR'><xs:restriction base='L'><xs:maxLength value='3'/></xs:restriction></xs:simpleType>
            <xs:element name='e'><xs:simpleType><xs:list><xs:simpleType><xs:restriction base='xs:token'/></xs:simpleType></xs:list></xs:simpleType></xs:element>"));
        s.TryGetType(new QName("", "L"), out var l);
        Assert.Equal(SimpleTypeVariety.List, l.Variety);
        Assert.Equal("int", l.ItemType!.Name.Local);
        s.TryGetType(new QName("", "U"), out var u);
        Assert.Equal(3, u.MemberTypes.Count);
        Assert.Equal(2, ((XsdSimpleType)u.MemberTypes[2]).Facets.Enumeration.Count);
        s.TryGetType(new QName("", "LR"), out var lr);
        Assert.Equal(SimpleTypeVariety.List, lr.Variety);
        Assert.Equal("int", lr.ItemType!.Name.Local);
        s.TryGetElement(new QName("", "e"), out var e);
        Assert.True(e.Type.IsAnonymous);
        Assert.Equal(SimpleTypeVariety.List, e.Type.Variety);
    }

    [Fact]
    public void ExtensionRestrictionAndSimpleContent()
    {
        var s = Good(Schema(@"
            <xs:complexType name='Base'><xs:sequence><xs:element name='a' type='xs:string'/></xs:sequence><xs:attribute name='x'/></xs:complexType>
            <xs:complexType name='Ext'><xs:complexContent><xs:extension base='Base'><xs:sequence><xs:element name='b' type='xs:string'/></xs:sequence><xs:attribute name='y'/></xs:extension></xs:complexContent></xs:complexType>
            <xs:complexType name='Res'><xs:complexContent><xs:restriction base='Base'><xs:sequence><xs:element name='a' type='xs:string'/></xs:sequence></xs:restriction></xs:complexContent></xs:complexType>
            <xs:complexType name='SC'><xs:simpleContent><xs:extension base='xs:decimal'><xs:attribute name='cur'/></xs:extension></xs:simpleContent></xs:complexType>
            <xs:complexType name='SCR'><xs:simpleContent><xs:restriction base='SC'><xs:maxInclusive value='9'/></xs:restriction></xs:simpleContent></xs:complexType>
            <xs:complexType name='EmptyExt'><xs:complexContent><xs:extension base='Base'/></xs:complexContent></xs:complexType>
            <xs:complexType name='M' mixed='true'><xs:choice><xs:element name='z'/></xs:choice></xs:complexType>"));
        s.TryGetType(new QName("", "Ext"), out var ext);
        var e = (XsdComplexType)ext;
        Assert.Equal(DerivationMethod.Extension, e.Derivation);
        Assert.Equal("Base", e.BaseType!.Name.Local);
        Assert.Equal(["x", "y"], e.AttributeUses.Select(u => u.Declaration.Name.Local).Order()); // effective: inherited use first
        var extSeq = Assert.IsType<XsdModelGroup>(e.Particle!.Term);
        Assert.Equal(2, extSeq.Particles.Count); // base particle followed by the declared one
        s.TryGetType(new QName("", "Res"), out var res);
        Assert.Equal(["x"], ((XsdComplexType)res).AttributeUses.Select(u => u.Declaration.Name.Local)); // restriction keeps the base use it does not redeclare
        s.TryGetType(new QName("", "SC"), out var sc);
        Assert.Equal(ComplexContentKind.Simple, ((XsdComplexType)sc).Content);
        Assert.Equal("decimal", ((XsdComplexType)sc).SimpleContentType!.Name.Local);
        s.TryGetType(new QName("", "SCR"), out var scr);
        var anon = Assert.IsType<XsdSimpleType>(((XsdComplexType)scr).SimpleContentType);
        Assert.Equal("9", anon.Facets.MaxInclusive);
        Assert.Equal(XsType.Decimal, anon.PrimitiveType);
        s.TryGetType(new QName("", "EmptyExt"), out var ee);
        Assert.Equal(ComplexContentKind.ElementOnly, ((XsdComplexType)ee).Content);
        s.TryGetType(new QName("", "M"), out var m);
        Assert.Equal(ComplexContentKind.Mixed, ((XsdComplexType)m).Content);
    }

    [Fact]
    public void GroupsAttributeGroupsAndWildcards()
    {
        var s = Good(Schema(@"
            <xs:group name='g'><xs:sequence><xs:element name='a'/><xs:element name='b'/></xs:sequence></xs:group>
            <xs:attributeGroup name='ag'><xs:attribute name='p'/><xs:anyAttribute namespace='##other' processContents='lax'/></xs:attributeGroup>
            <xs:attributeGroup name='ag2'><xs:attributeGroup ref='ag'/><xs:attribute name='q'/></xs:attributeGroup>
            <xs:complexType name='T'><xs:sequence><xs:group ref='g' maxOccurs='2'/><xs:any namespace='##targetNamespace ##local' minOccurs='0'/></xs:sequence><xs:attributeGroup ref='ag2'/></xs:complexType>",
            "targetNamespace='urn:t' xmlns='urn:t'"));
        s.TryGetType(new QName("urn:t", "T"), out var t);
        var ct = (XsdComplexType)t;
        var seq = (XsdModelGroup)ct.Particle!.Term;
        Assert.Equal(2, seq.Particles[0].MaxOccurs);
        Assert.Equal(2, ((XsdModelGroup)seq.Particles[0].Term).Particles.Count);
        var any = Assert.IsType<XsdWildcard>(seq.Particles[1].Term);
        Assert.Equal(NamespaceConstraintVariety.Enumeration, any.Variety);
        Assert.Equal(["urn:t", ""], any.Namespaces);
        Assert.Equal(2, ct.AttributeUses.Count);
        Assert.Equal(NamespaceConstraintVariety.Not, ct.AttributeWildcard!.Variety);
        Assert.False(ct.AttributeWildcard.Allows("urn:t"));
        Assert.False(ct.AttributeWildcard.Allows(""));
        Assert.True(ct.AttributeWildcard.Allows("urn:other"));
        Assert.Equal(ProcessContents.Lax, ct.AttributeWildcard.ProcessContents);
    }

    [Fact]
    public void SubstitutionGroupInheritsTypeAndIdentityConstraintsAreParsed()
    {
        var s = Good(Schema(@"
            <xs:element name='head' type='xs:int' abstract='true' nillable='true'/>
            <xs:element name='member' substitutionGroup='head'/>
            <xs:element name='r'><xs:complexType><xs:sequence><xs:element name='i' maxOccurs='unbounded'><xs:complexType><xs:attribute name='k'/></xs:complexType></xs:element></xs:sequence></xs:complexType>
              <xs:key name='K'><xs:selector xpath='.//i'/><xs:field xpath='@k'/></xs:key>
              <xs:keyref name='R' refer='K'><xs:selector xpath='i'/><xs:field xpath='@k'/></xs:keyref>
              <xs:unique name='U'><xs:selector xpath='./i | i'/><xs:field xpath='@k'/><xs:field xpath='child::x'/></xs:unique>
            </xs:element>"));
        s.TryGetElement(new QName("", "member"), out var m);
        Assert.Equal("int", m.Type.Name.Local);
        Assert.Equal("head", m.SubstitutionGroupHead!.Name.Local);
        Assert.True(s.TryGetIdentityConstraint(new QName("", "R"), out var r));
        Assert.Equal("K", r.Refer!.Name.Local);
        Assert.Equal(IdentityConstraintCategory.KeyRef, r.Category);
        Assert.Equal(3, s.IdentityConstraints.Count);
    }

    [Fact]
    public void LegalRecursionIsNotCircular()
    {
        Good(Schema(@"
            <xs:complexType name='Node'><xs:sequence><xs:element name='child' type='Node' minOccurs='0'/></xs:sequence></xs:complexType>
            <xs:group name='g'><xs:sequence><xs:element name='e'><xs:complexType><xs:sequence><xs:group ref='g' minOccurs='0'/></xs:sequence></xs:complexType></xs:element></xs:sequence></xs:group>
            <xs:element name='root'><xs:complexType><xs:sequence><xs:element ref='root' minOccurs='0'/></xs:sequence></xs:complexType></xs:element>
            <xs:attributeGroup name='a'><xs:attribute name='x'/></xs:attributeGroup>"));
    }

    [Fact]
    public void ForwardReferencesAndNotations()
    {
        var s = Good(Schema(@"
            <xs:element name='a' type='Later'/>
            <xs:complexType name='Later'><xs:attribute ref='at'/></xs:complexType>
            <xs:attribute name='at' type='Sim'/>
            <xs:simpleType name='Sim'><xs:restriction base='Sim2'/></xs:simpleType>
            <xs:simpleType name='Sim2'><xs:restriction base='xs:string'/></xs:simpleType>
            <xs:notation name='n' public='-//X//EN' system='x.dtd'/>"));
        Assert.True(s.TryGetNotation(new QName("", "n"), out var n));
        Assert.Equal("x.dtd", n.SystemId);
        s.TryGetType(new QName("", "Sim"), out var sim);
        Assert.Equal(XsType.String, sim.PrimitiveType);
    }

    [Fact]
    public void XmlNamespaceAttributesWithoutImport()
    {
        var s = Good(Schema(@"<xs:complexType name='T'><xs:attribute ref='xml:lang'/><xs:attribute ref='xml:space'/></xs:complexType>", "xmlns:xml='http://www.w3.org/XML/1998/namespace'"));
        s.TryGetType(new QName("", "T"), out var t);
        Assert.Equal("lang", ((XsdComplexType)t).AttributeUses[0].Declaration.Name.Local);
    }

    // ---------------------------------------------------------------- components know where they came from

    [Fact]
    public void ComponentsCarryLocation()
    {
        var r = Compile(Schema("\n\n<xs:element name='a' type='xs:string'/>"));
        r.Schemas.TryGetElement(new QName("", "a"), out var a);
        Assert.Equal(3, ((XsdElementDecl)a).Line);
    }

    [Fact]
    public void DiagnosticsCarryLineAndAreFromTheTable()
    {
        var r = Compile(Schema("\n<xs:element name='a' type='nope'/>"));
        var d = Assert.Single(r.Diagnostics);
        Assert.Equal("src-resolve", d.Code);
        Assert.Equal(2, d.Line);
        Assert.True(d.IsError);
        Assert.True(SchemaErrors.TryGet(d.Code, out _));
    }

    // ---------------------------------------------------------------- seams

    private sealed class RecordingSimple : ISimpleTypeCompleter
    {
        public List<string> Seen { get; } = [];
        public void Complete(XsdSimpleType type, SchemaCompilationContext context) => Seen.Add(type.Name.Local.Length == 0 ? "(anon)" : type.Name.Local);
    }

    private sealed class RecordingComplex : IComplexTypeCompleter
    {
        public List<string> Seen { get; } = [];
        public void Complete(XsdComplexType type, SchemaCompilationContext context) => Seen.Add(type.Name.Local.Length == 0 ? "(anon)" : type.Name.Local);
    }

    [Fact]
    public void CompletersSeeEveryTypeBaseBeforeDerived()
    {
        var simple = new RecordingSimple();
        var complex = new RecordingComplex();
        Good(Schema(@"
            <xs:simpleType name='Z'><xs:restriction base='Y'/></xs:simpleType>
            <xs:simpleType name='Y'><xs:restriction base='xs:string'/></xs:simpleType>
            <xs:element name='e'><xs:simpleType><xs:restriction base='Z'/></xs:simpleType></xs:element>
            <xs:complexType name='D'><xs:complexContent><xs:extension base='B'/></xs:complexContent></xs:complexType>
            <xs:complexType name='B'><xs:sequence><xs:element name='x'><xs:complexType/></xs:element></xs:sequence></xs:complexType>"),
            c => { c.SimpleTypeCompleter = simple; c.ComplexTypeCompleter = complex; });
        Assert.True(simple.Seen.IndexOf("Y") < simple.Seen.IndexOf("Z"));
        Assert.Equal(3, simple.Seen.Count);
        Assert.Contains("(anon)", simple.Seen);
        Assert.Equal(3, complex.Seen.Count);
        Assert.True(complex.Seen.IndexOf("B") < complex.Seen.IndexOf("D"));
    }

    private sealed class ExtraBuiltIns : IBuiltInTypeProvider
    {
        public bool TryGetType(QName name, out ISchemaType type)
        {
            if (name.Namespace == BuiltInSchemaContext.XsNamespace && name.Local == "NMTOKENS") { type = new XsdSimpleType { Name = name, Variety = SimpleTypeVariety.List }; return true; }
            type = null!;
            return false;
        }
    }

    [Fact]
    public void BuiltInProviderSeamSuppliesMissingBuiltIns()
    {
        var without = Compile(Schema("<xs:element name='a' type='xs:NMTOKENS'/>"), c => c.BuiltInTypes = null);
        Assert.Contains("src-resolve", Codes(without));
        Good(Schema("<xs:element name='a' type='xs:NMTOKENS'/>"), c => c.BuiltInTypes = new ExtraBuiltIns());
    }

    private sealed class StepProbe : ISchemaCompletionStep
    {
        public int Elements, Attributes;
        public void Run(SchemaCompilationContext c) { Elements = c.ElementDeclarations.Count; Attributes = c.AttributeDeclarations.Count; c.Error("src-resolve", null, "probe"); }
    }

    [Fact]
    public void CompletionStepSeesLocalDeclarationsAndCanReport()
    {
        var step = new StepProbe();
        var r = Compile(Schema("<xs:element name='a'><xs:complexType><xs:sequence><xs:element name='b'/></xs:sequence><xs:attribute name='c'/></xs:complexType></xs:element>"), c => c.CompletionSteps.Add(step));
        Assert.Equal(2, step.Elements);
        Assert.Equal(1, step.Attributes);
        Assert.Contains("src-resolve", Codes(r));
    }

    // ---------------------------------------------------------------- API

    [Fact]
    public void LoadStreamAndReaderAndThrow()
    {
        var c = new XsdSchemaCompiler { Security = SchemaSecurityOptions.Permissive };
        c.Load(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(Schema("<xs:element name='a'/>"))));
        using (var reader = System.Xml.XmlReader.Create(new StringReader(Schema("<xs:element name='b'/>")))) c.Load(reader);
        var r = c.Compile();
        Assert.False(r.HasErrors);
        Assert.True(r.Schemas.TryGetElement(new QName("", "a"), out _));
        Assert.True(r.Schemas.TryGetElement(new QName("", "b"), out _));
        Assert.Same(r.Schemas, r.GetSchemaOrThrow());
        var bad = Compile(Schema("<xs:element name='a' type='nope'/>"));
        var ex = Assert.Throws<SchemaCompilationException>(() => bad.GetSchemaOrThrow());
        Assert.Contains(ex.Diagnostics, d => d.Code == "src-resolve");
        Assert.Equal(ex.Diagnostics.First(d => d.IsError).Code, ex.ErrorCode);
        Assert.Equal("schema-compilation-failed", new SchemaCompilationException([]).ErrorCode);
    }

    [Fact]
    public void ParseErrorIsADiagnostic()
    {
        var c = new XsdSchemaCompiler();
        c.Load(new MemoryStream("<xs:schema xmlns:xs='http://www.w3.org/2001/XMLSchema'><xs:element".Select(ch => (byte)ch).ToArray()));
        var r = c.Compile();
        Assert.Contains("src-parse", Codes(r));
    }

    [Fact]
    public void CompileCanBeRepeated()
    {
        var c = new XsdSchemaCompiler();
        c.Add(XDocument.Parse(Schema("<xs:element name='a'/>")));
        Assert.False(c.Compile().HasErrors);
        Assert.False(c.Compile().HasErrors);
    }

    [Fact]
    public void ErrorTableHasEveryLoaderCodeUniquely()
    {
        var all = SchemaErrors.All;
        Assert.Equal(all.Count, all.Select(e => e.Code).Distinct().Count());
        foreach (var code in new[] { "src-include.2.1", "src-import.3.1", "src-simple-type.2", "ct-props-correct.4", "cos-all-limited.2", "s4s-att-not-allowed" })
            Assert.True(SchemaErrors.TryGet(code, out _), code);
    }
}
