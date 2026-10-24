using Xslt.XPath.Security;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;
using Xslt.XPath;

namespace Xslt.Transform.Tests.Security.Hostile;

/// <summary>
/// SEC10a: a host that configures nothing gets the <c>Restricted</c> preset for XSLT (<c>XsltCompilerOptions.Security</c> defaults to <c>SecurityPolicyBuilder.Restricted</c>),
/// and the documented opt-outs (<c>Legacy</c>, <c>Permissive</c>) restore the old behaviour. Every test compiles with <c>new XsltCompilerOptions()</c> (no security setting) unless it
/// says otherwise. XPath-only and XQuery hosts are not part of this step (SEC10b); the policy-less fallback of <c>fn:transform</c> for them stays <c>Legacy</c> (docs/security.md).
/// </summary>
public sealed class DefaultPolicyTests : IDisposable
{
    private readonly H.TempTree _tree = new();
    private readonly string _site, _secret;

    public DefaultPolicyTests()
    {
        _site = _tree.Dir("site");
        _secret = _tree.Dir("secret");
        _tree.File("site/in.xml", "<d>in</d>");
        _tree.File("secret/secret.xml", "<d>secret</d>");
        _tree.File("secret/secret.txt", "secret text");
    }

    public void Dispose() => _tree.Dispose();

    private string Main => H.TempTree.Uri(Path.Combine(_site, "main.xsl"));
    private string SecretXml => H.TempTree.Uri(Path.Combine(_secret, "secret.xml"));

    private string Run(string body, XsltCompilerOptions? options = null, Action<XsltTransformation>? setup = null, string xml = "<doc/>", string decls = "")
    {
        try
        {
            var t = T.Compile(H.Sheet(body, decls), options ?? new XsltCompilerOptions(), Main).CreateTransformation();
            t.InitialContextItem = XdmTreeBuilder.Parse(xml).Root;
            t.BaseOutputUri = new Uri(Path.Combine(_site, "out.xml"));
            setup?.Invoke(t);
            return H.Serialize(t.Transform());
        }
        catch (XPathErrorException e) { return e.ErrorCode; }
    }

    private static XsltCompilerOptions With(SecurityPolicyBuilder security) => new() { Security = security };

    // ---------------------------------------------------------------- what the default is

    [Fact]
    public void TheDefaultBuilderIsTheRestrictedPreset()
    {
        Assert.Same(SecurityPolicy.Restricted, new XsltCompilerOptions().Security.Build());
        Assert.Same(SecurityPolicy.Restricted, SecurityPolicyBuilder.Restricted.Build());
        Assert.Same(SecurityPolicy.Legacy, SecurityPolicyBuilder.Legacy.Build());
        Assert.Same(SecurityPolicy.Permissive, SecurityPolicyBuilder.Permissive.Build());
        Assert.NotSame(new XsltCompilerOptions().Security, new XsltCompilerOptions().Security);   // a builder per options object: no shared mutable state
    }

    [Fact]
    public void ANullSecurityMeansRestrictedToo()
    {
        var options = new XsltCompilerOptions { Security = null! };
        Assert.Equal("XSEC0001", Run($"<xsl:value-of select=\"doc('{SecretXml}')\"/>", options));
        Assert.Equal("XTDE3175", Run("<xsl:evaluate xpath=\"'1'\"/>", options));
    }

    // ---------------------------------------------------------------- hostile inputs with no host configuration

    [Fact]
    public void Default_FilesOutsideTheBaseDirectoryAreRefused()
    {
        Assert.Equal("XSEC0001", Run($"<xsl:value-of select=\"doc('{SecretXml}')\"/>"));
        Assert.Equal("XSEC0001", Run($"<xsl:value-of select=\"unparsed-text('{H.TempTree.Uri(Path.Combine(_secret, "secret.txt"))}')\"/>"));
        Assert.Equal("XSEC0001", Run("<xsl:value-of select=\"doc('../secret/secret.xml')\"/>"));
        Assert.Equal("XSEC0001", Run($"<xsl:value-of select=\"json-doc('{SecretXml}')\"/>"));
        Assert.Equal("d", Run("<xsl:value-of select=\"name(doc('in.xml')/*)\"/>"));   // below the stylesheet directory: allowed
    }

    [Fact]
    public void Default_TheNetworkIsOff()
    {
        Assert.Equal("XSEC0001", Run("<xsl:value-of select=\"doc('http://127.0.0.1:9/x.xml')\"/>"));
        Assert.Equal("XSEC0001", Run("<xsl:value-of select=\"unparsed-text('https://example.invalid/x.txt')\"/>"));
    }

    [Fact]
    public void Default_ResultDocumentsDoNotWriteFiles()
    {
        Assert.Equal("XSEC0001", Run("<xsl:result-document href=\"r.xml\"><out/></xsl:result-document>"));
        Assert.False(File.Exists(Path.Combine(_site, "r.xml")));
        // a host handler is trusted and still works
        var seen = new List<string>();
        Assert.Equal("", Run("<xsl:result-document href=\"r.xml\"><out/></xsl:result-document>", setup: t => t.ResultDocumentHandler = (uri, _) => { seen.Add(uri.ToString()); }));
        Assert.Single(seen);
        Assert.False(File.Exists(Path.Combine(_site, "r.xml")));
    }

    [Fact]
    public void Default_DynamicCodeIsOff()
    {
        Assert.Equal("XTDE3175", Run("<xsl:evaluate xpath=\"'1+1'\"/>"));
        string inner = "&lt;xsl:stylesheet version=&quot;3.0&quot; xmlns:xsl=&quot;http://www.w3.org/1999/XSL/Transform&quot;>&lt;xsl:template match=&quot;/&quot;>x&lt;/xsl:template>&lt;/xsl:stylesheet>";
        Assert.Equal("XSEC0005", Run($"<xsl:sequence select=\"transform(map{{'stylesheet-text': '{inner}', 'source-node': parse-xml('&lt;a/>')}})?output\"/>"));
    }

    [Fact]
    public void Default_RunawayRecursionAndHugeSequencesAreStoppedByTheLimits()
    {
        string recursion = "<xsl:function name=\"f:r\"><xsl:param name=\"n\"/><xsl:sequence select=\"f:r($n + 1)\"/></xsl:function>";
        Assert.Equal("XSEC0002", Run("<xsl:value-of select=\"f:r(1)\"/>", decls: recursion));
        Assert.Equal("XSEC0002", Run("<xsl:value-of select=\"count(1 to 1000000000)\"/>"));
    }

    [Fact]
    public void Default_ErrorsDoNotRevealHostPaths()
    {
        string text = "";
        try
        {
            var t = T.Compile(H.Sheet($"<xsl:value-of select=\"doc('{SecretXml}')\"/>"), new XsltCompilerOptions(), Main).CreateTransformation();
            t.InitialContextItem = XdmTreeBuilder.Parse("<doc/>").Root;
            t.Transform();
        }
        catch (XPathErrorException e) { text = e.Message; }
        Assert.NotEmpty(text);
        Assert.DoesNotContain(_tree.Root, text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Default_ADocumentWithAnExternalEntityDoesNotReadTheFile()
    {
        string xml = $"<!DOCTYPE d [<!ENTITY x SYSTEM \"{SecretXml}\">]><d>&x;</d>";
        _tree.File("site/evil.xml", xml);
        // the external entity is never loaded (internal subset only): an error or an empty value, not the file
        string viaDoc = Run("<xsl:value-of select=\"string(doc('evil.xml'))\"/>");
        Assert.DoesNotContain("secret", viaDoc);
        string viaParse = Run($"<xsl:value-of select=\"serialize(parse-xml('{xml.Replace("<", "&lt;")}'))\"/>");
        Assert.DoesNotContain("secret", viaParse);
    }

    // ---------------------------------------------------------------- the opt-outs

    [Fact]
    public void Legacy_RestoresTheOldDefault()
    {
        var legacy = With(SecurityPolicyBuilder.Legacy);
        Assert.Equal("2", Run("<xsl:evaluate xpath=\"'1+1'\"/>", legacy));
        string inner = "&lt;xsl:stylesheet version=&quot;3.0&quot; xmlns:xsl=&quot;http://www.w3.org/1999/XSL/Transform&quot;>&lt;xsl:template match=&quot;/&quot;>x&lt;/xsl:template>&lt;/xsl:stylesheet>";
        Assert.Equal("x", Run($"<xsl:sequence select=\"transform(map{{'stylesheet-text': '{inner}', 'source-node': parse-xml('&lt;a/>')}})?output\"/>", legacy));
        Assert.Equal("", Run("<xsl:result-document href=\"r.xml\"><out/></xsl:result-document>", legacy));
        Assert.True(File.Exists(Path.Combine(_site, "r.xml")));
        Assert.Equal("XSEC0001", Run($"<xsl:value-of select=\"doc('{SecretXml}')\"/>", legacy));   // Legacy still confines reads
        Assert.Equal("d", Run("<xsl:value-of select=\"name(doc('in.xml')/*)\"/>", legacy));
        Assert.Equal("1000000", Run("<xsl:value-of select=\"count(1 to 1000000)\"/>", legacy));   // no limits
    }

    [Fact]
    public void Permissive_ReadsAnyLocalFile()
    {
        var permissive = With(SecurityPolicyBuilder.Permissive);
        Assert.Equal("d", Run($"<xsl:value-of select=\"name(doc('{SecretXml}')/*)\"/>", permissive));
        Assert.Equal("2", Run("<xsl:evaluate xpath=\"'1+1'\"/>", permissive));
    }

    [Fact]
    public void ADefaultBuilderCanBeNarrowedOrWidenedInPlace()
    {
        var options = new XsltCompilerOptions();
        options.Security.AllowedDirectories.Add(_secret);   // a host that allows one more read root, everything else stays Restricted
        Assert.Equal("d", Run($"<xsl:value-of select=\"name(doc('{SecretXml}')/*)\"/>", options));
        Assert.Equal("XTDE3175", Run("<xsl:evaluate xpath=\"'1'\"/>", options));
        var features = new XsltCompilerOptions();
        features.Security.Features |= SecurityFeatures.DynamicEvaluation;   // one feature switched on by the host
        Assert.Equal("2", Run("<xsl:evaluate xpath=\"'1+1'\"/>", features));
    }

    [Fact]
    public void OptingOutPerRunDoesNotSwitchOnXslEvaluateCompiledUnderTheDefault()
    {
        // xsl:evaluate is decided at compile time too (the compiler policy): the opt-out for dynamic code belongs on XsltCompilerOptions.Security
        Assert.Equal("XTDE3175", Run("<xsl:evaluate xpath=\"'1+1'\"/>", setup: t => t.Security = SecurityPolicyBuilder.Legacy));
        // reads and limits are decided per run: a per-run Permissive reads the secret
        Assert.Equal("d", Run($"<xsl:value-of select=\"name(doc('{SecretXml}')/*)\"/>", setup: t => t.Security = SecurityPolicyBuilder.Permissive));
    }

    [Fact]
    public void ANullPerRunSecurityIsRestricted()
    {
        Assert.Equal("XSEC0001", Run($"<xsl:value-of select=\"doc('{SecretXml}')\"/>", With(SecurityPolicyBuilder.Permissive), t => t.Security = null!));
    }

    // ---------------------------------------------------------------- the benchmark scenarios Restricted refuses (docs/security-decision-brief.md section 9)

    [Fact]
    public void Default_RecursionBeyondTheDepthLimitIsRefused_Legacy_AllowsIt()
    {
        const string named = "<xsl:call-template name=\"c\"><xsl:with-param name=\"n\" select=\"1\"/></xsl:call-template>";
        const string decls = "<xsl:template name=\"c\"><xsl:param name=\"n\"/><xsl:choose><xsl:when test=\"$n = 5000\"><xsl:value-of select=\"$n\"/></xsl:when><xsl:otherwise><xsl:call-template name=\"c\"><xsl:with-param name=\"n\" select=\"$n + 1\"/></xsl:call-template></xsl:otherwise></xsl:choose></xsl:template>";
        Assert.Equal("XSEC0002", Run(named, decls: decls));
        Assert.Equal("5000", Run(named, With(SecurityPolicyBuilder.Legacy), decls: decls));
    }
}
