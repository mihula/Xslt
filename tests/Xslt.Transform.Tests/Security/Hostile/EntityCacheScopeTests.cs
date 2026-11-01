using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;
using Xslt.XPath.Security;
using Xslt.XPath;

namespace Xslt.Transform.Tests.Security.Hostile;

/// <summary>
/// <c>UnparsedEntities.EntityCache</c> (security-review-2, open item): the declarations read for a document were cached by document only, so the access rules
/// of the first run decided for every later run that uses the same document tree. The cache is now per run (per access scope).
/// </summary>
public sealed class EntityCacheScopeTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "xslt-entcache-" + Guid.NewGuid().ToString("N"));
    private string Xml => Path.Combine(_root, "e.xml");
    private string Main => new Uri(Path.Combine(_root, "main.xsl")).AbsoluteUri;

    public EntityCacheScopeTests()
    {
        Directory.CreateDirectory(_root);
        File.WriteAllText(Xml, "<!DOCTYPE doc [<!NOTATION gif SYSTEM 'gif'><!ENTITY pic SYSTEM 'pic.gif' NDATA gif>]><doc/>");
    }

    public void Dispose() { try { Directory.Delete(_root, true); } catch (IOException) { } }

    private XdmNode Load() => XdmTreeBuilder.Load(new MemoryStream(File.ReadAllBytes(Xml)), new Uri(Xml).AbsoluteUri, new XdmTreeBuilderOptions { AllowDtd = true }).Root;

    private string Run(XdmNode doc, FileAccessMode mode)
    {
        var o = new XsltCompilerOptions { Security = SecurityPolicyBuilder.Legacy, ProcessorVersion = XsltProcessorVersion.Xslt30 };
        var t = T.Compile(T.Body("<xsl:value-of select=\"unparsed-entity-uri('pic')\"/>"), o, Main).CreateTransformation();
        t.Security.FileAccess = mode;
        t.InitialContextItem = doc;
        var r = t.Transform();
        return r.Serialize(r.Output with { OmitXmlDeclaration = true });
    }

    private string Pic => new Uri(Path.Combine(_root, "pic.gif")).AbsoluteUri;

    [Fact]
    public void ARunThatMayRead_DoesNotLeakItsEntitiesToALaterDeniedRun()
    {
        var doc = Load();
        Assert.Equal(Pic, Run(doc, FileAccessMode.BaseRelative));
        Assert.Equal("", Run(doc, FileAccessMode.Deny));
    }

    [Fact]
    public void ADeniedRun_DoesNotDecideForALaterRunThatMayRead()
    {
        var doc = Load();
        Assert.Equal("", Run(doc, FileAccessMode.Deny));
        Assert.Equal(Pic, Run(doc, FileAccessMode.BaseRelative));
    }

    [Fact]
    public void InterleavedRunsOfDifferentPolicies_EachSeeTheirOwnResult()
    {
        var doc = Load();
        foreach (var _ in Enumerable.Range(0, 3))
        {
            Assert.Equal("", Run(doc, FileAccessMode.Deny));
            Assert.Equal(Pic, Run(doc, FileAccessMode.BaseRelative));
            Assert.Equal(Pic, Run(doc, FileAccessMode.Unrestricted));
        }
    }
}
