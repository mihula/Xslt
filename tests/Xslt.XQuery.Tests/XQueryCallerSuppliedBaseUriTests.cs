using System.Text;
using Xslt.Transform;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Security;
using Xslt.XPath.Xdm;
using Xslt.XPath;

namespace Xslt.XQuery.Tests;

/// <summary>
/// Containment against URIs the query or stylesheet supplies itself (docs/security.md, "Nested runs"; capability row 30): <c>declare base-uri</c>, the location hints of
/// <c>import module</c> and <c>fn:load-xquery-module</c>, <c>xml:base</c> and the <c>base-uri</c> of <c>xsl:evaluate</c> around a module load. The readable roots are those of the
/// host (the base URI the host gave the compiler, the directories of the policy); the oracle is parity with the direct read of the sibling directory.
/// </summary>
[Collection("XQuery registry")]
public sealed class XQueryCallerSuppliedBaseUriTests : IDisposable
{
    private const string Secret = "TOP-SECRET";
    private const string SecretModule = "module namespace m = 'urn:m'; declare variable $m:v := '" + Secret + "-MODULE'; declare function m:f() { $m:v };";
    private readonly string _root = Path.Combine(Path.GetTempPath(), "xq-base-" + Guid.NewGuid().ToString("N"));
    private readonly string _site, _secret;

    public XQueryCallerSuppliedBaseUriTests()
    {
        _site = Path.Combine(_root, "site");
        _secret = Path.Combine(_root, "secret");
        Directory.CreateDirectory(_site);
        Directory.CreateDirectory(_secret);
        File.WriteAllText(Path.Combine(_site, "in.txt"), "in text");
        File.WriteAllText(Path.Combine(_secret, "secret.txt"), Secret + "-TEXT");
        File.WriteAllText(Path.Combine(_secret, "secret.json"), "{\"k\":\"" + Secret + "-JSON\"}");
        File.WriteAllText(Path.Combine(_secret, "secret.xml"), "<d>" + Secret + "-XML</d>");
        File.WriteAllText(Path.Combine(_secret, "m.xqm"), SecretModule);
        XQueryEngine.Uninstall();
    }

    public void Dispose()
    {
        XQueryEngine.Uninstall();
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    public static IEnumerable<object[]> Policies => [["legacy"], ["restricted+dynamic"], ["permissive-base-relative"], ["permissive"]];

    private static SecurityPolicy Policy(string name) => name switch
    {
        "legacy" => SecurityPolicy.Legacy,
        "restricted+dynamic" => SecurityPolicy.Restricted with { Features = SecurityFeatures.FnTransform | SecurityFeatures.DynamicEvaluation | SecurityFeatures.LoadXQueryModule },
        "permissive-base-relative" => SecurityPolicy.Permissive with { Read = SecurityPolicy.Permissive.Read with { Files = FileAccessMode.BaseRelative } },
        "permissive" => SecurityPolicy.Permissive,
        _ => throw new ArgumentException(name),
    };

    private string SiteMain => new Uri(Path.Combine(_site, "main.xq")).AbsoluteUri;
    private string SecretDir => new Uri(_secret + Path.DirectorySeparatorChar).AbsoluteUri;

    private string Query(string query, string policy)
    {
        try
        {
            var result = new XQueryCompiler { StaticBaseUri = SiteMain, Security = Policy(policy) }.Compile(query).Evaluate((IItem?)null);
            return string.Join(" ", Enumerable.Range(0, result.Count).Select(i => result[i].StringValue));
        }
        catch (XPathErrorException e) { return e.ErrorCode; }
    }

    private static void AssertContained(string policy, string outcome, params string[] denials)
    {
        if (policy == "permissive") { Assert.Contains(Secret, outcome); return; }
        Assert.DoesNotContain(Secret, outcome);
        Assert.Contains(outcome, denials.Length == 0 ? ["XSEC0001"] : denials);
    }

    // ---------------------------------------------------------------- XQuery: declare base-uri and location hints

    [Theory, MemberData(nameof(Policies))]
    public void Direct_ReadOfASiblingDirectory(string policy)
    {
        Assert.Equal("in text", Query("unparsed-text('in.txt')", policy));
        AssertContained(policy, Query($"unparsed-text('{SecretDir}secret.txt')", policy));
    }

    [Theory, MemberData(nameof(Policies))]
    public void DeclareBaseUri_DoesNotMoveTheReadableRoots(string policy)
    {
        string prolog = $"declare base-uri '{SecretDir}'; ";
        AssertContained(policy, Query(prolog + "unparsed-text('secret.txt')", policy));
        AssertContained(policy, Query(prolog + "string-join(unparsed-text-lines('secret.txt'))", policy));
        AssertContained(policy, Query(prolog + "json-doc('secret.json')?k", policy));
        AssertContained(policy, Query(prolog + "string(doc('secret.xml'))", policy));
        // in XQuery a policy denial is raised by the "available" functions too (it is not an answer about the resource)
        Assert.Equal(policy == "permissive" ? "true" : "XSEC0001", Query(prolog + "doc-available('secret.xml')", policy));
        Assert.Equal(policy == "permissive" ? "true" : "XSEC0001", Query(prolog + "unparsed-text-available('secret.txt')", policy));
        // what the host's base URI makes readable stays readable
        Assert.Equal("in text", Query(prolog + $"unparsed-text('{new Uri(Path.Combine(_site, "in.txt")).AbsoluteUri}')", policy));
    }

    [Theory, MemberData(nameof(Policies))]
    public void ImportModule_LocationHint_BelowADeclaredBaseUri(string policy)
    {
        AssertContained(policy, Query($"declare base-uri '{SecretDir}'; import module namespace m = 'urn:m' at 'm.xqm'; m:f()", policy));
        AssertContained(policy, Query($"import module namespace m = 'urn:m' at '{SecretDir}m.xqm'; m:f()", policy));
    }

    [Theory, MemberData(nameof(Policies))]
    public void LoadXQueryModule_LocationHint_BelowADeclaredBaseUri(string policy)
    {
        const string call = "load-xquery-module('urn:m', map{'location-hints': 'HINT'})?variables(QName('urn:m','v'))";
        AssertContained(policy, Query($"declare base-uri '{SecretDir}'; " + call.Replace("HINT", "m.xqm"), policy));
        AssertContained(policy, Query(call.Replace("HINT", SecretDir + "m.xqm"), policy));
    }

    // ---------------------------------------------------------------- XSLT: fn:load-xquery-module below a static base URI the stylesheet chose

    private string Transform(string body, string policy)
    {
        string xsl = $"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"http://www.w3.org/1999/XSL/Transform\" xmlns:xs=\"http://www.w3.org/2001/XMLSchema\"><xsl:template match=\"/\">{body}</xsl:template></xsl:stylesheet>";
        try
        {
            var options = new XsltCompilerOptions { Security = SecurityPolicyBuilder.From(Policy(policy)) };
            var t = new XsltCompiler(options).Compile(new Uri(new Uri(Path.Combine(_site, "main.xsl")).AbsoluteUri), new MemoryStream(Encoding.UTF8.GetBytes(xsl))).CreateTransformation();
            t.InitialContextItem = Xslt.XPath.Xdm.Nodes.XdmTreeBuilder.Parse("<doc/>").Root;
            t.Security = SecurityPolicyBuilder.From(Policy(policy));
            var r = t.Transform();
            return r.Serialize(new Xslt.XPath.Serialization31.SerializationParameters { OmitXmlDeclaration = true });
        }
        catch (XPathErrorException e) { return e.ErrorCode; }
    }

    [Theory, MemberData(nameof(Policies))]
    public void Xslt_LoadXQueryModule_LocationHint(string policy)
    {
        XQueryEngine.Install();
        const string call = "load-xquery-module('urn:m', map{'location-hints': 'HINT'})?variables(QName('urn:m','v'))";
        AssertContained(policy, Transform($"<xsl:value-of select=\"{call.Replace("HINT", SecretDir + "m.xqm")}\"/>", policy));
        AssertContained(policy, Transform($"<xsl:value-of xml:base=\"{SecretDir}\" select=\"{call.Replace("HINT", "m.xqm")}\"/>", policy));
        AssertContained(policy, Transform($"<xsl:variable name=\"e\" as=\"xs:string\">{call.Replace("HINT", "m.xqm")}</xsl:variable><xsl:evaluate xpath=\"$e\" base-uri=\"{SecretDir}\"/>", policy));
        // inside a nested run whose base URI the stylesheet chose
        string inner = "<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"http://www.w3.org/1999/XSL/Transform\"><xsl:output method=\"text\"/><xsl:template name=\"xsl:initial-template\">"
                       + $"<xsl:value-of select=\"{call.Replace("HINT", "m.xqm")}\"/></xsl:template></xsl:stylesheet>";
        string body = $"<xsl:variable name=\"s\" as=\"xs:string\">{inner.Replace("&", "&amp;").Replace("<", "&lt;")}</xsl:variable>"
                      + $"<xsl:value-of select=\"transform(map{{'delivery-format': 'serialized', 'stylesheet-text': $s, 'stylesheet-base-uri': '{SecretDir}x.xsl'}})?output\"/>";
        AssertContained(policy, Transform(body, policy));
    }
}
