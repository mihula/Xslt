using Xslt.XPath.Security;
using System.Text;
using Xslt.Schema.Components;
using Xslt.Schema.Loading;
using Xslt.XPath.Xdm;

namespace Xslt.Schema.Tests;

/// <summary>include, import, redefine, chameleon documents, the resolver, the catalog and the security policy, with schema documents on disk.</summary>
public sealed class SchemaLoaderFilesTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "xsd-loader-" + Guid.NewGuid().ToString("N"));

    public SchemaLoaderFilesTests() => Directory.CreateDirectory(_dir);

    public void Dispose() { try { Directory.Delete(_dir, true); } catch (IOException) { } }

    private string Write(string relative, string body, string attrs = "")
    {
        string path = Path.Combine(_dir, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, SchemaLoaderTests.Schema(body, attrs), new UTF8Encoding(false));
        return path;
    }

    private static SchemaCompilationResult Compile(string path, Action<XsdSchemaCompiler>? configure = null, bool permissive = false)
    {
        var c = new XsdSchemaCompiler { Security = permissive ? SchemaSecurityOptions.Permissive : new SchemaSecurityOptions() };
        configure?.Invoke(c);
        c.Load(new Uri(path));
        return c.Compile();
    }

    private static string[] Codes(SchemaCompilationResult r) => SchemaLoaderTests.Codes(r);

    [Fact]
    public void IncludeAddsComponentsOfTheSameNamespace()
    {
        string main = Write("main.xsd", "<xs:include schemaLocation='inc.xsd'/><xs:element name='a' type='T'/>", "targetNamespace='urn:t' xmlns='urn:t'");
        Write("inc.xsd", "<xs:complexType name='T'/>", "targetNamespace='urn:t' xmlns='urn:t'");
        var r = Compile(main);
        Assert.False(r.HasErrors, string.Join("\n", r.Diagnostics));
        Assert.True(r.Schemas.TryGetType(new QName("urn:t", "T"), out _));
    }

    [Fact]
    public void ChameleonIncludeTakesTheNamespaceOfTheIncludingDocument()
    {
        string main = Write("main.xsd", "<xs:include schemaLocation='cham.xsd'/><xs:element name='a' type='T'/>", "targetNamespace='urn:t' xmlns='urn:t'");
        Write("cham.xsd", "<xs:complexType name='T'><xs:sequence><xs:element name='x' type='S'/></xs:sequence></xs:complexType><xs:simpleType name='S'><xs:restriction base='xs:string'/></xs:simpleType>");
        var r = Compile(main);
        Assert.False(r.HasErrors, string.Join("\n", r.Diagnostics));
        Assert.True(r.Schemas.TryGetType(new QName("urn:t", "T"), out var t));
        var x = (XsdElementDecl)((XsdModelGroup)((XsdComplexType)t).Particle!.Term).Particles[0].Term;
        Assert.Equal("urn:t", x.Type.Name.Namespace);
        Assert.False(r.Schemas.TryGetType(new QName("", "T"), out _));
    }

    [Fact]
    public void ChameleonIncludedByTwoNamespacesGivesTwoCopies()
    {
        string a = Write("a.xsd", "<xs:include schemaLocation='cham.xsd'/>", "targetNamespace='urn:a'");
        string b = Write("b.xsd", "<xs:include schemaLocation='cham.xsd'/>", "targetNamespace='urn:b'");
        Write("cham.xsd", "<xs:complexType name='T'/>");
        var c = new XsdSchemaCompiler { Security = new SchemaSecurityOptions() };
        c.Load(new Uri(a));
        c.Load(new Uri(b));
        var r = c.Compile();
        Assert.False(r.HasErrors, string.Join("\n", r.Diagnostics));
        Assert.True(r.Schemas.TryGetType(new QName("urn:a", "T"), out _));
        Assert.True(r.Schemas.TryGetType(new QName("urn:b", "T"), out _));
    }

    [Fact]
    public void IncludeOfAnotherNamespaceIsAnError()
    {
        string main = Write("main.xsd", "<xs:include schemaLocation='inc.xsd'/>", "targetNamespace='urn:t'");
        Write("inc.xsd", "<xs:complexType name='T'/>", "targetNamespace='urn:other'");
        Assert.Contains("src-include.2.1", Codes(Compile(main)));
    }

    [Fact]
    public void MissingIncludeIsAnErrorAndMissingImportALoadWarning()
    {
        string main = Write("main.xsd", "<xs:include schemaLocation='nothere.xsd'/>");
        var r = Compile(main);
        Assert.Contains(r.Errors, e => e.Code == "schema_reference.4");
        string imp = Write("imp.xsd", "<xs:import namespace='urn:x' schemaLocation='nothere.xsd'/>");
        var r2 = Compile(imp);
        Assert.False(r2.HasErrors);
        Assert.Contains(r2.Warnings, w => w.Code == "schema_reference.4");
    }

    [Fact]
    public void CircularIncludesTerminate()
    {
        string a = Write("a.xsd", "<xs:include schemaLocation='b.xsd'/><xs:element name='ea'/>", "targetNamespace='urn:t'");
        Write("b.xsd", "<xs:include schemaLocation='a.xsd'/><xs:element name='eb'/>", "targetNamespace='urn:t'");
        var r = Compile(a);
        Assert.False(r.HasErrors, string.Join("\n", r.Diagnostics));
        Assert.Equal(2, r.Schemas.Elements.Count);
    }

    [Fact]
    public void ImportLoadsTheOtherNamespaceAndTheImportIsRequiredForReferences()
    {
        Write("other.xsd", "<xs:simpleType name='S'><xs:restriction base='xs:string'/></xs:simpleType>", "targetNamespace='urn:o'");
        string good = Write("good.xsd", "<xs:import namespace='urn:o' schemaLocation='other.xsd'/><xs:element name='a' type='o:S'/>", "targetNamespace='urn:t' xmlns:o='urn:o'");
        var r = Compile(good);
        Assert.False(r.HasErrors, string.Join("\n", r.Diagnostics));
        r.Schemas.TryGetElement(new QName("urn:t", "a"), out var a);
        Assert.Equal("urn:o", a.Type.Name.Namespace);

        string noImport = Write("bad.xsd", "<xs:element name='a' type='o:S'/>", "targetNamespace='urn:t' xmlns:o='urn:o'");
        var c = new XsdSchemaCompiler { Security = new SchemaSecurityOptions() };
        c.Load(new Uri(noImport));
        c.Load(new Uri(Path.Combine(_dir, "other.xsd")));
        Assert.Contains("src-resolve.4.2", Codes(c.Compile()));
    }

    [Fact]
    public void ImportNamespaceMismatchAndNoOpForLoadedNamespace()
    {
        Write("other.xsd", "<xs:element name='e'/>", "targetNamespace='urn:o'");
        string mismatch = Write("m.xsd", "<xs:import namespace='urn:wrong' schemaLocation='other.xsd'/>", "targetNamespace='urn:t'");
        Assert.Contains("src-import.3.1", Codes(Compile(mismatch)));
        string noNs = Write("n.xsd", "<xs:import schemaLocation='other.xsd'/>", "targetNamespace='urn:t'");
        Assert.Contains("src-import.3.2", Codes(Compile(noNs)));
        // Importing a namespace twice (two locations) loads it once: no duplicate definition.
        Write("other2.xsd", "<xs:element name='e'/>", "targetNamespace='urn:o'");
        string twice = Write("t.xsd", "<xs:import namespace='urn:o' schemaLocation='other.xsd'/><xs:import namespace='urn:o' schemaLocation='other2.xsd'/>", "targetNamespace='urn:t'");
        var r = Compile(twice);
        Assert.False(r.HasErrors, string.Join("\n", r.Diagnostics));
    }

    [Fact]
    public void ImportOfNoNamespaceSchema()
    {
        Write("none.xsd", "<xs:element name='plain' type='xs:int'/>");
        string main = Write("main.xsd", "<xs:import schemaLocation='none.xsd'/><xs:element name='a'><xs:complexType><xs:sequence><xs:element ref='plain'/></xs:sequence></xs:complexType></xs:element>", "targetNamespace='urn:t'");
        var r = Compile(main);
        Assert.False(r.HasErrors, string.Join("\n", r.Diagnostics));
        Assert.True(r.Schemas.TryGetElement(new QName("", "plain"), out _));
    }

    [Fact]
    public void RedefineReplacesTheComponentAndSelfReferencesGoToTheOriginal()
    {
        Write("base.xsd", @"<xs:simpleType name='S'><xs:restriction base='xs:string'/></xs:simpleType>
            <xs:complexType name='C'><xs:sequence><xs:element name='a'/></xs:sequence></xs:complexType>
            <xs:group name='G'><xs:sequence><xs:element name='g1'/></xs:sequence></xs:group>
            <xs:attributeGroup name='AG'><xs:attribute name='p'/></xs:attributeGroup>
            <xs:element name='use' type='C'/>", "targetNamespace='urn:t' xmlns='urn:t'");
        string main = Write("main.xsd", @"<xs:redefine schemaLocation='base.xsd'>
              <xs:simpleType name='S'><xs:restriction base='S'><xs:maxLength value='4'/></xs:restriction></xs:simpleType>
              <xs:complexType name='C'><xs:complexContent><xs:extension base='C'><xs:sequence><xs:element name='b'/></xs:sequence></xs:extension></xs:complexContent></xs:complexType>
              <xs:group name='G'><xs:sequence><xs:group ref='G'/><xs:element name='g2'/></xs:sequence></xs:group>
              <xs:attributeGroup name='AG'><xs:attributeGroup ref='AG'/><xs:attribute name='q'/></xs:attributeGroup>
            </xs:redefine>", "targetNamespace='urn:t' xmlns='urn:t'");
        var r = Compile(main);
        Assert.False(r.HasErrors, string.Join("\n", r.Diagnostics));
        r.Schemas.TryGetType(new QName("urn:t", "S"), out var s);
        var st = (XsdSimpleType)s;
        Assert.Equal(4, st.Facets.MaxLength);
        Assert.Equal("S", st.BaseType!.Name.Local);
        Assert.NotSame(st, st.BaseType); // the original definition
        r.Schemas.TryGetType(new QName("urn:t", "C"), out var c);
        Assert.NotSame(c, ((XsdComplexType)c).BaseType);
        r.Schemas.TryGetElement(new QName("urn:t", "use"), out var use);
        Assert.Same(c, use.Type); // other components see the redefinition
        r.Schemas.TryGetGroup(new QName("urn:t", "G"), out var g);
        Assert.Equal(2, g.Group.Particles.Count);
        Assert.Single(((XsdModelGroup)g.Group.Particles[0].Term).Particles);
        r.Schemas.TryGetAttributeGroup(new QName("urn:t", "AG"), out var ag);
        Assert.Equal(2, ag.AttributeUses.Count);
    }

    [Fact]
    public void RedefineChecks()
    {
        Write("base.xsd", @"<xs:simpleType name='S'><xs:restriction base='xs:string'/></xs:simpleType>
            <xs:group name='G'><xs:sequence><xs:element name='g1'/></xs:sequence></xs:group>
            <xs:attributeGroup name='AG'><xs:attribute name='p'/></xs:attributeGroup>");
        string bad = Write("bad.xsd", "<xs:redefine schemaLocation='base.xsd'><xs:simpleType name='S'><xs:restriction base='xs:int'/></xs:simpleType></xs:redefine>");
        Assert.Contains("src-redefine.5", Codes(Compile(bad)));
        string twice = Write("twice.xsd", "<xs:redefine schemaLocation='base.xsd'><xs:group name='G'><xs:sequence><xs:group ref='G'/><xs:group ref='G'/></xs:sequence></xs:group></xs:redefine>");
        Assert.Contains("src-redefine.6.1.1", Codes(Compile(twice)));
        string occurs = Write("occurs.xsd", "<xs:redefine schemaLocation='base.xsd'><xs:group name='G'><xs:sequence><xs:group ref='G' maxOccurs='2'/></xs:sequence></xs:group></xs:redefine>");
        Assert.Contains("src-redefine.6.1.2", Codes(Compile(occurs)));
        string ag = Write("ag.xsd", "<xs:redefine schemaLocation='base.xsd'><xs:attributeGroup name='AG'><xs:attributeGroup ref='AG'/><xs:attributeGroup ref='AG'/></xs:attributeGroup></xs:redefine>");
        Assert.Contains("src-redefine.7.1", Codes(Compile(ag)));
        string missing = Write("missing.xsd", "<xs:redefine schemaLocation='base.xsd'><xs:simpleType name='Nope'><xs:restriction base='Nope'/></xs:simpleType></xs:redefine>");
        Assert.Contains("src-resolve", Codes(Compile(missing)));
    }

    // ---------------------------------------------------------------- security

    [Fact]
    public void BaseRelativePolicyDeniesLocationsOutsideTheDirectory()
    {
        Write("sub/main.xsd", "<xs:include schemaLocation='../outside.xsd'/>");
        Write("outside.xsd", "<xs:element name='x'/>");
        var r = Compile(Path.Combine(_dir, "sub", "main.xsd"));
        Assert.Contains(r.Errors, e => e.Code == "XSEC0001");
        // below the directory: allowed
        Write("sub2/main.xsd", "<xs:include schemaLocation='deeper/inner.xsd'/>");
        Write("sub2/deeper/inner.xsd", "<xs:element name='x'/>");
        Assert.False(Compile(Path.Combine(_dir, "sub2", "main.xsd")).HasErrors);
        // an allowed directory lifts the restriction
        var allowed = Compile(Path.Combine(_dir, "sub", "main.xsd"), c => c.Security.AllowedDirectories.Add(_dir));
        Assert.False(allowed.HasErrors, string.Join("\n", allowed.Diagnostics));
        // and so does Unrestricted
        Assert.False(Compile(Path.Combine(_dir, "sub", "main.xsd"), null, permissive: true).HasErrors);
    }

    [Fact]
    public void DenyFileAccessBlocksEvenSiblingFiles()
    {
        Write("main.xsd", "<xs:include schemaLocation='inc.xsd'/>");
        Write("inc.xsd", "<xs:element name='x'/>");
        var r = Compile(Path.Combine(_dir, "main.xsd"), c => c.Security.FileAccess = FileAccessMode.Deny);
        Assert.Contains(r.Errors, e => e.Code == "XSEC0001");
    }

    [Fact]
    public void NetworkIsDeniedByDefaultAndNeverContacted()
    {
        string main = Write("main.xsd", "<xs:import namespace='urn:net' schemaLocation='http://127.0.0.1:1/never.xsd'/>", "targetNamespace='urn:t'");
        var r = Compile(main);
        Assert.False(r.HasErrors);
        var w = Assert.Single(r.Warnings);
        Assert.Equal("XSEC0001", w.Code);
        string inc = Write("inc.xsd", "<xs:include schemaLocation='https://127.0.0.1:1/never.xsd'/>");
        Assert.Contains(Compile(inc).Errors, e => e.Code == "XSEC0001");
    }

    [Fact]
    public void ImportHintsCanBeSwitchedOff()
    {
        Write("other.xsd", "<xs:element name='e'/>", "targetNamespace='urn:o'");
        string main = Write("main.xsd", "<xs:import namespace='urn:o' schemaLocation='other.xsd'/>", "targetNamespace='urn:t'");
        var r = Compile(main, c => c.FollowImportHints = false);
        Assert.False(r.Schemas.TryGetElement(new QName("urn:o", "e"), out _));
    }

    [Fact]
    public void DoctypeIsProhibitedByDefaultAndAllowedByPolicy()
    {
        string path = Path.Combine(_dir, "dtd.xsd");
        File.WriteAllText(path, "<!DOCTYPE xs:schema [<!ENTITY n 'a'>]><xs:schema xmlns:xs='http://www.w3.org/2001/XMLSchema'><xs:element name='&n;'/></xs:schema>");
        Assert.Contains("src-parse", Codes(Compile(path)));
        var r = Compile(path, c => c.Security.Dtd = DtdMode.InternalSubset);
        Assert.False(r.HasErrors, string.Join("\n", r.Diagnostics));
        Assert.True(r.Schemas.TryGetElement(new QName("", "a"), out _));
    }

    [Fact]
    public void ExternalEntitiesAreNeverLoaded()
    {
        string secret = Path.Combine(_dir, "secret.txt");
        File.WriteAllText(secret, "stolen");
        string path = Path.Combine(_dir, "xxe.xsd");
        File.WriteAllText(path, $"<!DOCTYPE xs:schema [<!ENTITY x SYSTEM '{new Uri(secret).AbsoluteUri}'>]><xs:schema xmlns:xs='http://www.w3.org/2001/XMLSchema'><xs:element name='e' default='&x;'/></xs:schema>");
        var r = Compile(path, c => c.Security.Dtd = DtdMode.InternalSubset);
        Assert.True(r.HasErrors);
        Assert.False(r.Schemas.TryGetElement(new QName("", "e"), out var e) && e is XsdElementDecl { Default: "stolen" });
    }

    [Fact]
    public void ExternalSubsetMode_IsAcceptedAndNeverLoadsExternalEntities()
    {
        string secret = Path.Combine(_dir, "secret2.txt");
        File.WriteAllText(secret, "stolen");
        string path = Path.Combine(_dir, "xxe2.xsd");
        File.WriteAllText(path, $"<!DOCTYPE xs:schema [<!ENTITY x SYSTEM '{new Uri(secret).AbsoluteUri}'>]><xs:schema xmlns:xs='http://www.w3.org/2001/XMLSchema'><xs:element name='e' default='&x;'/></xs:schema>");
        var r = Compile(path, c => c.Security.Dtd = DtdMode.ExternalSubset);
        Assert.False(r.Schemas.TryGetElement(new QName("", "e"), out var e) && e is XsdElementDecl { Default: "stolen" });
    }

    // ---------------------------------------------------------------- resolver and catalog

    [Fact]
    public void ResolverIsTrustedAndSeesTheAbsoluteLocation()
    {
        var seen = new List<string>();
        string other = SchemaLoaderTests.Schema("<xs:element name='e'/>", "targetNamespace='urn:o'");
        var c = new XsdSchemaCompiler
        {
            Security = new SchemaSecurityOptions { FileAccess = FileAccessMode.Deny },
            Resolver = (uri, ns) => { seen.Add(uri.AbsoluteUri + "|" + ns); return new MemoryStream(Encoding.UTF8.GetBytes(other)); },
        };
        c.Add(System.Xml.Linq.XDocument.Parse(SchemaLoaderTests.Schema("<xs:import namespace='urn:o' schemaLocation='http://example.org/o.xsd'/>", "targetNamespace='urn:t'")));
        var r = c.Compile();
        Assert.False(r.HasErrors, string.Join("\n", r.Diagnostics));
        Assert.True(r.Schemas.TryGetElement(new QName("urn:o", "e"), out _));
        Assert.Equal(["http://example.org/o.xsd|urn:o"], seen);
    }

    [Fact]
    public void CatalogRedirectsLocationsAndSuppliesNamespaces()
    {
        string real = Write("real.xsd", "<xs:element name='e'/>", "targetNamespace='urn:o'");
        string main = Write("main.xsd", "<xs:import namespace='urn:o' schemaLocation='http://example.org/o.xsd'/>", "targetNamespace='urn:t'");
        var r = Compile(main, c => c.Catalog.AddLocation(new Uri("http://example.org/o.xsd"), new Uri(real)));
        Assert.False(r.HasErrors, string.Join("\n", r.Diagnostics));
        Assert.True(r.Schemas.TryGetElement(new QName("urn:o", "e"), out _));

        // import without a location: the namespace entry of the catalog
        string nolocation = Write("nl.xsd", "<xs:import namespace='urn:o'/>", "targetNamespace='urn:t'");
        var r2 = Compile(nolocation, c => c.Catalog.AddNamespace("urn:o", new Uri(real)));
        Assert.True(r2.Schemas.TryGetElement(new QName("urn:o", "e"), out _));

        // LoadNamespace (xsl:import-schema namespace="...")
        var c3 = new XsdSchemaCompiler { Security = SchemaSecurityOptions.Permissive };
        c3.Catalog.AddNamespace("urn:o", new Uri(real));
        c3.LoadNamespace("urn:o");
        Assert.True(c3.Compile().Schemas.TryGetElement(new QName("urn:o", "e"), out _));
        var c4 = new XsdSchemaCompiler();
        c4.LoadNamespace("urn:unknown");
        Assert.Contains("schema_reference.4", Codes(c4.Compile()));
    }

    [Fact]
    public void OasisCatalogFileIsRead()
    {
        string real = Write("real.xsd", "<xs:element name='e'/>", "targetNamespace='urn:o'");
        string cat = Path.Combine(_dir, "catalog.xml");
        File.WriteAllText(cat, "<catalog xmlns='urn:oasis:names:tc:entity:xmlns:xml:catalog'><uri name='urn:o' uri='real.xsd'/><system systemId='http://example.org/o.xsd' uri='real.xsd'/></catalog>");
        var catalog = new SchemaCatalog();
        catalog.Load(new Uri(cat));
        Assert.Single(catalog.ForNamespace("urn:o"));
        Assert.True(catalog.TryMapLocation(new Uri("http://example.org/o.xsd"), out var mapped));
        Assert.Equal(new Uri(real).AbsoluteUri, mapped.AbsoluteUri);
    }
}
