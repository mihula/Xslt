using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;
using Xslt.XPath.Security;
using Xslt.XPath;

namespace Xslt.Transform.Tests.Security;

/// <summary>SEC2 regression tests (docs/security-analysis.md F1, F6, F9, F12): bypasses of the access policy found by the security analysis.</summary>
public sealed class Sec2Tests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "xslt-sec2-" + Guid.NewGuid().ToString("N"));
    private readonly string _site, _secret;

    public Sec2Tests()
    {
        _site = Path.Combine(_root, "site");
        _secret = Path.Combine(_root, "secret");
        Directory.CreateDirectory(_site);
        Directory.CreateDirectory(_secret);
        File.WriteAllText(Path.Combine(_site, "d.json"), "{\"a\":1}");
        File.WriteAllText(Path.Combine(_secret, "secret.json"), "{\"a\":\"secret\"}");
    }

    public void Dispose() { try { Directory.Delete(_root, true); } catch (IOException) { } }

    private string SecretUri(string name) => new Uri(Path.Combine(_secret, name)).AbsoluteUri;
    private string Main => new Uri(Path.Combine(_site, "main.xsl")).AbsoluteUri;

    private string Out(string body, Action<XsltCompilerOptions>? options = null, Action<XsltTransformation>? setup = null, string xml = "<doc/>")
    {
        var o = new XsltCompilerOptions { Security = SecurityPolicyBuilder.Legacy, ProcessorVersion = XsltProcessorVersion.Xslt30 };
        options?.Invoke(o);
        var t = T.Compile(T.Body(body), o, Main).CreateTransformation();
        t.InitialContextItem = XdmTreeBuilder.Parse(xml).Root;
        setup?.Invoke(t);
        var r = t.Transform();
        return r.Serialize(r.Serialization with { OmitXmlDeclaration = true });
    }

    private string? Code(string body, Action<XsltCompilerOptions>? options = null, Action<XsltTransformation>? setup = null, string xml = "<doc/>")
    {
        try { Out(body, options, setup, xml); return null; }
        catch (XPathErrorException e) { return e.ErrorCode; }
    }

    // ---------------------------------------------------------------- F1: json-doc

    [Fact]
    public void JsonDocBelowTheStylesheetDirectoryWorks() =>
        Assert.Equal("1", Out("<xsl:value-of select=\"json-doc('d.json')?a\"/>"));

    [Fact]
    public void JsonDocOutsideTheBaseDirectoryIsDenied()
    {
        Assert.Equal("XSEC0001", Code($"<xsl:value-of select=\"json-doc('{SecretUri("secret.json")}')?a\"/>"));
        Assert.Equal("XSEC0001", Code("<xsl:value-of select=\"json-doc('../secret/secret.json')?a\"/>"));
    }

    [Fact]
    public void JsonDocOutsideIsAllowedWhenThePolicyPermits()
    {
        Assert.Equal("secret", Out($"<xsl:value-of select=\"json-doc('{SecretUri("secret.json")}')?a\"/>", setup: t => t.Security.FileAccess = FileAccessMode.Unrestricted));
        Assert.Equal("secret", Out($"<xsl:value-of select=\"json-doc('{SecretUri("secret.json")}')?a\"/>", setup: t => t.Security.AllowedDirectories.Add(_secret)));
    }

    [Fact]
    public void JsonDocDeniedWhenFileAccessIsDenied() =>
        Assert.Equal("XSEC0001", Code("<xsl:value-of select=\"json-doc('d.json')?a\"/>", setup: t => t.Security.FileAccess = FileAccessMode.Deny));

    [Fact]
    public void JsonDocMissingFileIsStillFout1170() =>
        Assert.Equal("FOUT1170", Code("<xsl:value-of select=\"json-doc('nothing.json')\"/>"));

    // ---------------------------------------------------------------- F9: parse-xml

    private const string Dtd = "&lt;!DOCTYPE d [&lt;!ENTITY e &quot;abcdefghij&quot;>]>&lt;d>&amp;e;&amp;e;&amp;e;&lt;/d>";

    [Fact]
    public void ParseXmlHonoursTheDtdPolicy()
    {
        Assert.Equal("abcdefghijabcdefghijabcdefghij", Out($"<xsl:value-of select=\"parse-xml('{Dtd}')\"/>"));
        Assert.Equal("FODC0006", Code($"<xsl:value-of select=\"parse-xml('{Dtd}')\"/>", setup: t => t.Security.Dtd = DtdMode.Prohibit));
    }

    [Fact]
    public void ParseXmlHonoursTheEntityExpansionLimit() =>
        Assert.Equal("FODC0006", Code($"<xsl:value-of select=\"parse-xml('{Dtd}')\"/>", setup: t => t.Security.MaxCharactersFromEntities = 15));

    // ---------------------------------------------------------------- F12: unparsed entities

    [Fact]
    public void UnparsedEntitiesAreNotReadWhenFileAccessIsDenied()
    {
        string xml = Path.Combine(_site, "e.xml");
        File.WriteAllText(xml, "<!DOCTYPE doc [<!NOTATION gif SYSTEM 'gif'><!ENTITY pic SYSTEM 'pic.gif' NDATA gif>]><doc/>");
        void Setup(XsltTransformation t, FileAccessMode mode)
        {
            t.Security.FileAccess = mode;
            t.InitialContextItem = XdmTreeBuilder.Load(new MemoryStream(File.ReadAllBytes(xml)), new Uri(xml).AbsoluteUri, new XdmTreeBuilderOptions { AllowDtd = true }).Root;
        }
        string expected = new Uri(Path.Combine(_site, "pic.gif")).AbsoluteUri;
        Assert.Equal(expected, Out("<xsl:value-of select=\"unparsed-entity-uri('pic')\"/>", setup: t => Setup(t, FileAccessMode.BaseRelative)));
        Assert.Equal("", Out("<xsl:value-of select=\"unparsed-entity-uri('pic')\"/>", setup: t => Setup(t, FileAccessMode.Deny)));
    }

    // ---------------------------------------------------------------- F6: fn:transform inherits the options

    private const string InnerEvaluate =
        "'&lt;xsl:stylesheet version=&quot;3.0&quot; xmlns:xsl=&quot;http://www.w3.org/1999/XSL/Transform&quot;>&lt;xsl:template match=&quot;/&quot;>&lt;r>&lt;xsl:evaluate xpath=&quot;&apos;&apos;1+1&apos;&apos;&quot;/>&lt;/r>&lt;/xsl:template>&lt;/xsl:stylesheet>'";

    private static string TransformEvaluate() => "<xsl:sequence select=\"serialize(transform(map{'stylesheet-text': " + InnerEvaluate + ", 'source-node': parse-xml('&lt;a/>')})?output)\"/>";

    [Fact]
    public void NestedTransformRunsEvaluateWhenItIsAllowed() =>
        Assert.Contains("2", Out(TransformEvaluate()));

    [Fact]
    public void NestedTransformCannotRunEvaluateWhenTheCallerDisabledIt() =>
        Assert.Equal("XTDE3175", Code(TransformEvaluate(), o => o.AllowDynamicEvaluation = false));

    [Fact]
    public void NestedTransformReadsFilesUnderTheCallersPolicy()
    {
        string inner = "'&lt;xsl:stylesheet version=&quot;3.0&quot; xmlns:xsl=&quot;http://www.w3.org/1999/XSL/Transform&quot;>&lt;xsl:template match=&quot;/&quot;>&lt;xsl:value-of select=&quot;unparsed-text(&apos;&apos;" + SecretUri("secret.json") + "&apos;&apos;)&quot;/>&lt;/xsl:template>&lt;/xsl:stylesheet>'";
        string call = "<xsl:sequence select=\"serialize(transform(map{'stylesheet-text': " + inner + ", 'source-node': parse-xml('&lt;a/>')})?output)\"/>";
        Assert.Equal("XSEC0001", Code(call));
        Assert.Contains("secret", Out(call, setup: t => t.Security.FileAccess = FileAccessMode.Unrestricted));
    }
}
