using System.Text;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;
using Xslt.XPath.Security;
using Xslt.XPath;

namespace Xslt.Transform.Tests.Security;

/// <summary>Security-conscious defaults (docs/security.md): DTD/entities, file and network access of the built-in loaders, result-document paths.</summary>
public sealed class SecurityTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "xslt-sec-" + Guid.NewGuid().ToString("N"));
    private readonly string _site, _secret;

    public SecurityTests()
    {
        _site = Path.Combine(_root, "site");
        _secret = Path.Combine(_root, "secret");
        Directory.CreateDirectory(_site);
        Directory.CreateDirectory(_secret);
        File.WriteAllText(Path.Combine(_site, "data.xml"), "<d>site</d>");
        File.WriteAllText(Path.Combine(_site, "t.txt"), "text");
        File.WriteAllText(Path.Combine(_secret, "secret.xml"), "<d>secret</d>");
        File.WriteAllText(Path.Combine(_secret, "secret.txt"), "secret text");
        File.WriteAllText(Path.Combine(_secret, "mod.xsl"), T.Sheet("<xsl:variable name=\"v\" select=\"1\"/>"));
        File.WriteAllText(Path.Combine(_site, "mod.xsl"), T.Sheet("<xsl:variable name=\"v\" select=\"1\"/>"));
    }

    public void Dispose() { try { Directory.Delete(_root, true); } catch (IOException) { } }

    private string SiteUri(string name = "") => new Uri(Path.Combine(_site, name)).AbsoluteUri;
    private string SecretUri(string name) => new Uri(Path.Combine(_secret, name)).AbsoluteUri;
    private string Main => SiteUri("main.xsl");

    private string Out(string body, Action<XsltCompilerOptions>? options = null, Action<XsltTransformation>? setup = null, string xml = "<doc/>")
    {
        var o = new XsltCompilerOptions { Security = SecurityPolicyBuilder.Legacy };
        options?.Invoke(o);
        var t = T.Compile(T.Body(body), o, Main).CreateTransformation();
        t.InitialContextItem = XdmTreeBuilder.Parse(xml).Root;
        setup?.Invoke(t);
        var r = t.Transform();
        return r.Serialize(r.Serialization with { OmitXmlDeclaration = true });
    }

    private string? Code(string body, Action<XsltCompilerOptions>? options = null, Action<XsltTransformation>? setup = null)
    {
        try { Out(body, options, setup); return null; }
        catch (XPathErrorException e) { return e.ErrorCode; }
    }

    private string Out2(string sheet, Action<XsltCompilerOptions>? options)
    {
        var o = new XsltCompilerOptions();
        options?.Invoke(o);
        var t = T.Compile(sheet, o, Main).CreateTransformation();
        t.InitialContextItem = XdmTreeBuilder.Parse("<doc/>").Root;
        var r = t.Transform();
        return r.Serialize(r.Serialization with { OmitXmlDeclaration = true });
    }

    private string? CodeOfSheet(string sheet, Action<XsltCompilerOptions>? options = null)
    {
        var o = new XsltCompilerOptions();
        options?.Invoke(o);
        try { T.Compile(sheet, o, Main); return null; }
        catch (XPathErrorException e) { return e.ErrorCode; }
    }

    // ---------------------------------------------------------------- doc() / document()

    [Fact]
    public void DocReadsFilesBelowTheStylesheetDirectoryByDefault() =>
        Assert.Equal("site", Out("<xsl:value-of select=\"doc('data.xml')\"/>"));

    [Fact]
    public void DocOutsideTheBaseDirectoryIsDenied() =>
        Assert.Equal("XSEC0001", Code($"<xsl:value-of select=\"doc('{SecretUri("secret.xml")}')\"/>"));

    [Fact]
    public void DocWithParentTraversalIsDenied() =>
        Assert.Equal("XSEC0001", Code("<xsl:value-of select=\"doc('../secret/secret.xml')\"/>"));

    [Fact]
    public void DocumentFunctionDoesNotRecoverFromADenial() =>
        Assert.Equal("XSEC0001", Code("<xsl:value-of select=\"document('../secret/secret.xml')\"/>"));

    [Fact]
    public void DocMissingFileIsStillFodc0002() =>
        Assert.Equal("FODC0002", Code("<xsl:value-of select=\"doc('nothing.xml')\"/>"));

    [Fact]
    public void DocDeniedWhenFileAccessIsDenied() =>
        Assert.Equal("XSEC0001", Code("<xsl:value-of select=\"doc('data.xml')\"/>", setup: t => t.Security.FileAccess = FileAccessMode.Deny));

    [Fact]
    public void DocOutsideIsAllowedForAnAllowedDirectoryOrUnrestricted()
    {
        string body = $"<xsl:value-of select=\"doc('{SecretUri("secret.xml")}')\"/>";
        Assert.Equal("secret", Out(body, setup: t => t.Security.AllowedDirectories.Add(_secret)));
        Assert.Equal("secret", Out(body, setup: t => t.Security.FileAccess = FileAccessMode.Unrestricted));
    }

    [Fact]
    public void DocOfANetworkUriNeedsOptIn() =>
        Assert.Equal("XSEC0001", Code("<xsl:value-of select=\"doc('http://127.0.0.1:1/x.xml')\"/>"));

    [Fact]
    public void DocOfANetworkUriWithOptInReachesTheNetwork() =>
        Assert.Equal("FODC0002", Code("<xsl:value-of select=\"doc('http://127.0.0.1:1/x.xml')\"/>", setup: t =>
        {
            t.Security.AllowNetwork = true;
            t.Security.ReadRules = new Xslt.XPath.Security.UriPolicy { Hosts = ["127.0.0.1"], Ports = [1], DenyPrivateAddresses = false };   // SEC7: the network needs an allow-list; loopback needs the opt-out
        }));

    [Fact]
    public void ADocumentResolverIsTrustedAndFallsBackToThePolicyCheckedLoader()
    {
        string body = $"<xsl:value-of select=\"doc('http://example.invalid/a.xml'), doc('{SecretUri("secret.xml")}')\"/>";
        Assert.Equal("XSEC0001", Code(body, setup: t => t.DocumentResolver = u => u.EndsWith("a.xml") ? XdmTreeBuilder.Parse("<a>A</a>").Root : null));
        Assert.Equal("A", Out("<xsl:value-of select=\"doc('http://example.invalid/a.xml')\"/>",
            setup: t => t.DocumentResolver = u => u.EndsWith("a.xml") ? XdmTreeBuilder.Parse("<a>A</a>").Root : null));
    }

    [Fact]
    public void TheDirectoryOfTheInitialContextDocumentIsReadable()
    {
        var doc = XdmTreeBuilder.Load(new MemoryStream(Encoding.UTF8.GetBytes("<x/>")), new Uri(Path.Combine(_secret, "in.xml")).AbsoluteUri).Root;
        Assert.Equal("secret", Out($"<xsl:value-of select=\"doc('{SecretUri("secret.xml")}')\"/>", setup: t => t.InitialContextItem = doc));
    }

    // ---------------------------------------------------------------- DTDs and entities

    private const string Xxe = "<?xml version=\"1.0\"?><!DOCTYPE d [<!ENTITY e SYSTEM \"secret.txt\">]><d>&e;</d>";

    [Fact]
    public void ExternalEntitiesInDocumentsAreNotLoadedByDefault()
    {
        File.WriteAllText(Path.Combine(_site, "xxe.xml"), Xxe);
        // The external entity reference is skipped: the secret never reaches the tree.
        Assert.Equal("[]", Out("<xsl:value-of select=\"concat('[', doc('xxe.xml'), ']')\"/>"));
    }

    [Fact]
    public void ExternalEntitiesAreLoadedOnOptInButStillSubjectToThePathPolicy()
    {
        File.WriteAllText(Path.Combine(_site, "xxe.xml"), "<?xml version=\"1.0\"?><!DOCTYPE d [<!ENTITY e SYSTEM \"t.txt\">]><d>&e;</d>");
        Assert.Equal("text", Out("<xsl:value-of select=\"doc('xxe.xml')\"/>", setup: t => t.Security.Dtd = DtdMode.ExternalSubset));
        File.WriteAllText(Path.Combine(_site, "xxe2.xml"), $"<?xml version=\"1.0\"?><!DOCTYPE d [<!ENTITY e SYSTEM \"{SecretUri("secret.txt")}\">]><d>&e;</d>");
        Assert.Equal("XSEC0001", Code("<xsl:value-of select=\"doc('xxe2.xml')\"/>", setup: t => t.Security.Dtd = DtdMode.ExternalSubset));
    }

    [Fact]
    public void InternalEntitiesWorkByDefault()
    {
        File.WriteAllText(Path.Combine(_site, "int.xml"), "<?xml version=\"1.0\"?><!DOCTYPE d [<!ENTITY e \"hello\">]><d>&e;</d>");
        Assert.Equal("hello", Out("<xsl:value-of select=\"doc('int.xml')\"/>"));
    }

    [Fact]
    public void ADoctypeCanBeProhibited()
    {
        File.WriteAllText(Path.Combine(_site, "int.xml"), "<?xml version=\"1.0\"?><!DOCTYPE d [<!ENTITY e \"hello\">]><d>&e;</d>");
        Assert.Equal("FODC0002", Code("<xsl:value-of select=\"doc('int.xml')\"/>", setup: t => t.Security.Dtd = DtdMode.Prohibit));
    }

    [Fact]
    public void EntityExpansionIsLimited()
    {
        var sb = new StringBuilder("<?xml version=\"1.0\"?><!DOCTYPE d [<!ENTITY a0 \"0123456789\">");
        for (int i = 1; i <= 9; i++) sb.Append($"<!ENTITY a{i} \"&a{i - 1};&a{i - 1};&a{i - 1};&a{i - 1};&a{i - 1};&a{i - 1};&a{i - 1};&a{i - 1};&a{i - 1};&a{i - 1};\">");
        sb.Append("]><d>&a9;</d>");
        File.WriteAllText(Path.Combine(_site, "bomb.xml"), sb.ToString());
        Assert.Equal("FODC0002", Code("<xsl:value-of select=\"string-length(doc('bomb.xml'))\"/>"));
    }

    [Fact]
    public void StylesheetWithAnExternalEntityDoesNotReadItByDefault()
    {
        File.WriteAllText(Path.Combine(_site, "frag.txt"), "<xsl:value-of select=\"'x'\"/>");
        string sheet = "<?xml version=\"1.0\"?><!DOCTYPE xsl:stylesheet [<!ENTITY e SYSTEM \"frag.txt\">]>" +
            T.Body("&e;");
        Assert.Equal("", Out2(sheet, null));                                                   // skipped by default
        Assert.Equal("x", Out2(sheet, o => o.Security.Dtd = DtdMode.ExternalSubset));
    }

    [Fact]
    public void StylesheetExternalEntityOutsideTheBaseIsDenied()
    {
        string sheet = $"<?xml version=\"1.0\"?><!DOCTYPE xsl:stylesheet [<!ENTITY e SYSTEM \"{SecretUri("secret.txt")}\">]>" + T.Body("&e;");
        Assert.Equal("XSEC0001", CodeOfSheet(sheet, o => o.Security.Dtd = DtdMode.ExternalSubset));
    }

    [Fact]
    public void StylesheetDoctypeCanBeProhibited()
    {
        string sheet = "<?xml version=\"1.0\"?><!DOCTYPE xsl:stylesheet [<!ENTITY e \"x\">]>" + T.Body("&e;");
        Assert.Null(CodeOfSheet(sheet));
        Assert.Equal("XTSE0010", CodeOfSheet(sheet, o => o.Security.Dtd = DtdMode.Prohibit));
    }

    // ---------------------------------------------------------------- xsl:include / xsl:import

    [Fact]
    public void IncludeAndImportBelowTheStylesheetDirectoryWork()
    {
        Assert.Null(CodeOfSheet(T.Sheet("<xsl:include href=\"mod.xsl\"/>")));
        Assert.Null(CodeOfSheet(T.Sheet("<xsl:import href=\"mod.xsl\"/>")));
    }

    [Fact]
    public void IncludeAndImportOutsideTheBaseAreDenied()
    {
        Assert.Equal("XSEC0001", CodeOfSheet(T.Sheet("<xsl:include href=\"../secret/mod.xsl\"/>")));
        Assert.Equal("XSEC0001", CodeOfSheet(T.Sheet($"<xsl:import href=\"{SecretUri("mod.xsl")}\"/>")));
    }

    [Fact]
    public void IncludeOutsideTheBaseWorksWhenAllowed()
    {
        Assert.Null(CodeOfSheet(T.Sheet("<xsl:include href=\"../secret/mod.xsl\"/>"), o => o.Security.AllowedDirectories.Add(_secret)));
        Assert.Null(CodeOfSheet(T.Sheet("<xsl:include href=\"../secret/mod.xsl\"/>"), o => o.Security.FileAccess = FileAccessMode.Unrestricted));
    }

    [Fact]
    public void IncludeOverTheNetworkNeedsOptIn() =>
        Assert.Equal("XSEC0001", CodeOfSheet(T.Sheet("<xsl:include href=\"http://127.0.0.1:1/m.xsl\"/>")));

    [Fact]
    public void AStylesheetResolverIsTrusted() =>
        Assert.Null(CodeOfSheet(T.Sheet($"<xsl:include href=\"{SecretUri("mod.xsl")}\"/>"),
            o => o.StylesheetResolver = u => File.Exists(u.LocalPath) ? File.OpenRead(u.LocalPath) : null));

    // ---------------------------------------------------------------- unparsed-text

    [Fact]
    public void UnparsedTextFollowsTheSamePolicy()
    {
        Assert.Equal("text", Out("<xsl:value-of select=\"unparsed-text('t.txt')\"/>"));
        Assert.Equal("XSEC0001", Code("<xsl:value-of select=\"unparsed-text('../secret/secret.txt')\"/>"));
        Assert.Equal("XSEC0001", Code($"<xsl:value-of select=\"unparsed-text('{SecretUri("secret.txt")}')\"/>"));
        Assert.Equal("XSEC0001", Code("<xsl:value-of select=\"unparsed-text('http://127.0.0.1:1/x')\"/>"));
        Assert.Equal("secret text", Out("<xsl:value-of select=\"unparsed-text('../secret/secret.txt')\"/>", setup: t => t.Security.FileAccess = FileAccessMode.Unrestricted));
    }

    [Fact]
    public void UnparsedTextMissingFileIsStillFout1170() =>
        Assert.Equal("FOUT1170", Code("<xsl:value-of select=\"unparsed-text('nothing.txt')\"/>"));

    // ---------------------------------------------------------------- collection()

    [Fact]
    public void CollectionHasNoBuiltInLoader() =>
        Assert.Equal("FODC0002", Code("<xsl:value-of select=\"count(collection('data'))\"/>"));

    // ---------------------------------------------------------------- xsl:result-document

    private string? ResultDocument(string href, Action<XsltTransformation>? setup = null)
    {
        try
        {
            Out($"<xsl:result-document href=\"{href}\"><out/></xsl:result-document>", setup: t =>
            {
                t.BaseOutputUri = new Uri(Path.Combine(_site, "out.xml"));
                setup?.Invoke(t);
            });
            return null;
        }
        catch (XPathErrorException e) { return e.ErrorCode; }
    }

    [Fact]
    public void ResultDocumentWritesBelowTheBaseOutputDirectory()
    {
        Assert.Null(ResultDocument("sub/r.xml"));
        Assert.True(File.Exists(Path.Combine(_site, "sub", "r.xml")));
    }

    [Fact]
    public void ResultDocumentOutsideTheBaseOutputDirectoryIsDenied()
    {
        Assert.Equal("XSEC0001", ResultDocument("../secret/w.xml"));
        Assert.Equal("XSEC0001", ResultDocument(new Uri(Path.Combine(_secret, "w.xml")).AbsoluteUri));
        Assert.False(File.Exists(Path.Combine(_secret, "w.xml")));
    }

    [Fact]
    public void ResultDocumentCanBeDeniedOrUnrestricted()
    {
        Assert.Equal("XSEC0001", ResultDocument("r.xml", t => t.Security.ResultDocumentAccess = FileAccessMode.Deny));
        Assert.Null(ResultDocument("../secret/w.xml", t => t.Security.ResultDocumentAccess = FileAccessMode.Unrestricted));
        Assert.True(File.Exists(Path.Combine(_secret, "w.xml")));
    }

    [Fact]
    public void ResultDocumentAllowedOutputDirectoryAndHandlerAreHonoured()
    {
        Assert.Null(ResultDocument("../secret/w2.xml", t => t.Security.AllowedOutputDirectories.Add(_secret)));
        Uri? seen = null;
        Assert.Null(ResultDocument("../secret/w3.xml", t => t.ResultDocumentHandler = (u, _) => seen = u));   // a handler is trusted
        Assert.NotNull(seen);
        Assert.False(File.Exists(Path.Combine(_secret, "w3.xml")));
    }

    // ---------------------------------------------------------------- options

    [Fact]
    public void PermissiveAllowsLocalFilesAndExternalDtdsButNotTheNetwork()
    {
        var p = SecurityPolicyBuilder.Permissive;
        Assert.Equal(DtdMode.ExternalSubset, p.Dtd);
        Assert.Equal(FileAccessMode.Unrestricted, p.FileAccess);
        Assert.Equal(FileAccessMode.Unrestricted, p.ResultDocumentAccess);
        Assert.False(p.AllowNetwork);
    }

    [Fact]
    public void DefaultsAreRestrictive()
    {
        var d = new SecurityPolicyBuilder();
        Assert.Equal(DtdMode.InternalSubset, d.Dtd);
        Assert.Equal(FileAccessMode.BaseRelative, d.FileAccess);
        Assert.Equal(FileAccessMode.BaseRelative, d.ResultDocumentAccess);
        Assert.False(d.AllowNetwork);
        Assert.Equal(1_000_000, d.MaxCharactersFromEntities);
    }

    [Fact]
    public void TheExecutableCopiesTheCompilerPolicy()
    {
        var o = new XsltCompilerOptions();
        o.Security.FileAccess = FileAccessMode.Unrestricted;
        var exe = T.Compile(T.Body("<xsl:value-of select=\"doc('../secret/secret.xml')\"/>"), o, Main);
        o.Security.FileAccess = FileAccessMode.Deny;   // later changes do not affect the compiled executable
        var t = exe.CreateTransformation();
        t.InitialContextItem = XdmTreeBuilder.Parse("<doc/>").Root;
        Assert.Equal("secret", t.Transform().Serialize(new Xslt.Transform.Serialization.SerializationParameters { OmitXmlDeclaration = true }));
    }
}
