using Xslt.XPath.Xdm;
using Xslt.XPath;

namespace Xslt.Transform.Tests.Security.Hostile;

/// <summary>
/// <c>UnparsedEntities.EntityCache</c> (RS-05, fixed in 386021f: keyed by access scope, then document). More key dimensions than <see cref="EntityCacheScopeTests"/>
/// (policy only): one document tree used by stylesheets in different directories, a reused transformation whose policy changes between runs, a copied document,
/// a nested <c>fn:transform</c> run, and the DTD mode. A cached answer must never cross any of them.
/// </summary>
public sealed class EntityCacheKeyingTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "xslt-entkey-" + Guid.NewGuid().ToString("N"));
    private string Docs => Path.Combine(_root, "docs");
    private string SheetsA => Path.Combine(_root, "a");
    private string SheetsB => Path.Combine(_root, "b");
    private static string Uri_(string path) => new Uri(path).AbsoluteUri;
    private string Pic => Uri_(Path.Combine(Docs, "pic.gif"));

    public EntityCacheKeyingTests()
    {
        foreach (var d in new[] { Docs, SheetsA, SheetsB }) Directory.CreateDirectory(d);
        File.WriteAllText(Path.Combine(Docs, "e.xml"), "<!DOCTYPE doc [<!NOTATION gif SYSTEM 'gif'><!ENTITY pic SYSTEM 'pic.gif' NDATA gif>]><doc/>");
        File.WriteAllText(Path.Combine(Docs, "x.xml"), "<!DOCTYPE doc SYSTEM 'ext.dtd'><doc/>");
        File.WriteAllText(Path.Combine(Docs, "ext.dtd"), "<!NOTATION gif SYSTEM 'gif'><!ENTITY pic SYSTEM 'pic.gif' NDATA gif>");
    }

    public void Dispose() { try { Directory.Delete(_root, true); } catch (IOException) { } }

    private XdmNode Load(string name)
    {
        string path = Path.Combine(Docs, name);
        return XdmTreeBuilder.Load(new MemoryStream(File.ReadAllBytes(path)), Uri_(path), new XdmTreeBuilderOptions { AllowDtd = true }).Root;
    }

    private const string Lookup = "<xsl:param name=\"d\"/><xsl:template match=\"/\"><xsl:value-of select=\"unparsed-entity-uri('pic', $d)\"/></xsl:template>";

    private static string Sheet(string body) =>
        $"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{T.XslNs}\">{body}</xsl:stylesheet>";

    private XsltExecutable Compile(string sheetDir, string body = Lookup) =>
        new XsltCompiler(new XsltCompilerOptions { Security = SecurityPolicyBuilder.Legacy, ProcessorVersion = XsltProcessorVersion.Xslt30 })
            .Compile(new Uri(Path.Combine(sheetDir, "main.xsl")), new MemoryStream(System.Text.Encoding.UTF8.GetBytes(Sheet(body))));

    private static string Run(XsltTransformation t, XdmNode d, FileAccessMode mode, DtdMode dtd = DtdMode.InternalSubset, XdmNode? context = null)
    {
        t.Security.FileAccess = mode;
        t.Security.Dtd = dtd;
        t.InitialContextItem = context ?? XdmTreeBuilder.Parse("<c/>").Root;   // no base URI: grants no read root
        t.Parameters[new QName("", "d")] = d;
        var r = t.Transform();
        return r.Serialize(r.Output with { OmitXmlDeclaration = true });
    }

    [Fact]
    public void OneDocument_TwoStylesheetDirectories_EachRunDecidesForItself()
    {
        // BaseRelative reads below the directory of the stylesheet: A is in a, the document in docs, so neither stylesheet may read it; the context document (docs) grants the root.
        var doc = Load("e.xml");
        var fromDocs = Compile(Docs);   // stylesheet beside the document: the read is inside the root
        var fromB = Compile(SheetsB);   // stylesheet elsewhere: the read is outside every root
        for (int i = 0; i < 3; i++)
        {
            Assert.Equal(Pic, Run(fromDocs.CreateTransformation(), doc, FileAccessMode.BaseRelative));
            Assert.Equal("", Run(fromB.CreateTransformation(), doc, FileAccessMode.BaseRelative));
            Assert.Equal(Pic, Run(fromDocs.CreateTransformation(), doc, FileAccessMode.BaseRelative));
        }
    }

    [Fact]
    public void ADeniedRunOfAnotherDirectory_DoesNotHideTheEntitiesFromAPermittedRun()
    {
        var doc = Load("e.xml");
        Assert.Equal("", Run(Compile(SheetsB).CreateTransformation(), doc, FileAccessMode.BaseRelative));
        Assert.Equal(Pic, Run(Compile(Docs).CreateTransformation(), doc, FileAccessMode.BaseRelative));
        Assert.Equal(Pic, Run(Compile(SheetsB).CreateTransformation(), doc, FileAccessMode.Unrestricted));
    }

    [Fact]
    public void OneTransformation_ReusedWithAChangedPolicy_ReadsAgainUnderTheNewPolicy()
    {
        var doc = Load("e.xml");
        var t = Compile(SheetsB).CreateTransformation();
        Assert.Equal("", Run(t, doc, FileAccessMode.Deny));
        Assert.Equal(Pic, Run(t, doc, FileAccessMode.Unrestricted));
        Assert.Equal("", Run(t, doc, FileAccessMode.Deny));
        Assert.Equal("", Run(t, doc, FileAccessMode.BaseRelative));
    }

    [Fact]
    public void ADocumentCopy_DoesNotCarryTheAnswerOfAnotherRun()
    {
        const string copying = "<xsl:param name=\"d\"/><xsl:template match=\"/\"><xsl:variable name=\"c\" as=\"item()*\"><xsl:copy-of select=\"$d\"/></xsl:variable><xsl:value-of select=\"unparsed-entity-uri('pic', $c)\"/></xsl:template>";
        var doc = Load("e.xml");
        var exe = Compile(Docs, copying);
        Assert.Equal("", Run(exe.CreateTransformation(), doc, FileAccessMode.Deny));
        Assert.Equal(Pic, Run(exe.CreateTransformation(), doc, FileAccessMode.BaseRelative));
        Assert.Equal("", Run(exe.CreateTransformation(), doc, FileAccessMode.Deny));
        Assert.Equal("", Run(exe.CreateTransformation(), doc, FileAccessMode.Deny));
    }

    [Fact]
    public void TheDtdMode_IsPartOfTheKey()
    {
        var doc = Load("x.xml");
        var exe = Compile(Docs);
        for (int i = 0; i < 2; i++)
        {
            Assert.Equal("", Run(exe.CreateTransformation(), doc, FileAccessMode.BaseRelative, DtdMode.InternalSubset));
            Assert.Equal(Pic, Run(exe.CreateTransformation(), doc, FileAccessMode.BaseRelative, DtdMode.ExternalSubset));
        }
    }

    [Fact]
    public void ANestedRun_HasItsOwnScope_AndSeesWhatItsPolicyLetsItRead()
    {
        // The nested stylesheet looks the entity up in the document the outer run hands over. The outer run already asked: a nested run has its own scope and cache.
        string inner = H.AttrEscape(Sheet("<xsl:template match=\"/\"><xsl:value-of select=\"unparsed-entity-uri('pic', .)\"/></xsl:template>")).Replace("'", "''");
        string outer = $"<xsl:param name=\"d\"/><xsl:template match=\"/\"><xsl:value-of select=\"unparsed-entity-uri('pic', $d)\"/>|<xsl:value-of select=\"serialize(transform(map{{'stylesheet-text': '{inner}', 'source-node': $d}})?output)\"/></xsl:template>";
        var doc = Load("e.xml");
        var exe = Compile(Docs, outer);
        Assert.Equal(Pic + "|" + Pic, Run(exe.CreateTransformation(), doc, FileAccessMode.BaseRelative));
        Assert.Equal("|", Run(exe.CreateTransformation(), doc, FileAccessMode.Deny));
        Assert.Equal(Pic + "|" + Pic, Run(exe.CreateTransformation(), doc, FileAccessMode.BaseRelative));
    }
}
