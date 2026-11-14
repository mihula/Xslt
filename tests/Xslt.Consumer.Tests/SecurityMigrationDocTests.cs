using Xslt.Schema;
using System.Text;
using Xslt.Transform;
using Xslt.XPath.Xdm;
using Xslt.XPath;
using Xslt.XPath.Serialization31;

namespace Xslt.Consumer.Tests;

/// <summary>SEC10a: the migration snippets of docs/security.md and CHANGELOG.md, compiled and run through the public API only.</summary>
public class SecurityMigrationDocTests
{
    private const string Evaluate = "<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"http://www.w3.org/1999/XSL/Transform\"><xsl:template match=\"/\"><xsl:evaluate xpath=\"'1+1'\"/></xsl:template></xsl:stylesheet>";

    private static string Run(XsltCompilerOptions options)
    {
        var executable = new XsltCompiler(options).Compile(new Uri("file:///demo/main.xsl"), new MemoryStream(Encoding.UTF8.GetBytes(Evaluate)));
        var transformation = executable.CreateTransformation();
        transformation.InitialContextItem = XdmTreeBuilder.Parse("<doc/>").Root;
        var result = transformation.Transform();
        return result.Serialize(new SerializationParameters { OmitXmlDeclaration = true });
    }

    [Fact]
    [DocSample("docs/security.md", 1)]
    public void Migration_OptOutPresets_AndEditingTheDefault()
    {
        // --- guide: "Opting out"
        var legacy = new XsltCompilerOptions { Security = SecurityPolicyBuilder.Legacy };
        var permissive = new XsltCompilerOptions { Security = SecurityPolicyBuilder.Permissive };
        var edited = new XsltCompilerOptions();
        edited.Security.AllowedDirectories.Add("/data/shared");
        edited.Security.Features |= SecurityFeatures.DynamicEvaluation;
        // --- end
        Assert.Equal("2", Run(legacy));
        Assert.Equal("2", Run(permissive));
        Assert.Equal("2", Run(edited));
        Assert.Equal("XTDE3175", Assert.ThrowsAny<XPathErrorException>(() => Run(new XsltCompilerOptions())).ErrorCode);   // the default: dynamic code is off
    }

    [Fact]
    [DocSample("docs/security.md", 3)]
    public void SchemaLoader_OptionsFromTheSamePolicy_3_3()
    {
        // --- guide: "One policy for the transformation and its schemas"
        var policy = SecurityPolicy.Restricted with { Read = new UriPolicy { BaseDirectories = ["/data/schemas"] } };
        var compiler = new XsdSchemaCompiler { Security = SchemaSecurityOptions.From(policy) };
        // --- end
        Assert.Equal(["/data/schemas"], compiler.Security.AllowedDirectories);
        Assert.Equal(DtdMode.InternalSubset, compiler.Security.Dtd);
        Assert.False(compiler.Security.AllowNetwork);
    }

    [Fact]
    [DocSample("CHANGELOG.md", 1)]
    public void Changelog_OptOutSnippet()
    {
        var options = new XsltCompilerOptions { Security = SecurityPolicyBuilder.Legacy };
        Assert.Equal("2", Run(options));
        options = new XsltCompilerOptions { Security = SecurityPolicyBuilder.Permissive };
        Assert.Equal("2", Run(options));
    }

    [Fact]
    [DocSample("docs/security.md", 2)]
    public void XPathAndXQuery_DefaultAccessRules_AndTheMigrationSnippet_SEC10b()
    {
        var item = XdmTreeBuilder.Parse("<doc/>").Root;
        var expression = XPathExpression.Compile("count(1 to 10)");
        var cancellationToken = CancellationToken.None;
        // --- guide: "Migration" (SEC10b)
        // trusted XPath: read any local file as before
        var ctx = new DynamicContext(item) { Security = SecurityPolicy.Permissive };
        // fn:transform for hosts that evaluate XPath/XQuery without a policy (conformance runners, applications that use only the XPath package)
        XsltFnTransform.Register(SecurityPolicy.Permissive);
        // bound an untrusted evaluation
        var restricted = new DynamicContext(item) { Security = SecurityPolicy.Restricted };
        var result = expression.Evaluate(restricted, cancellationToken);   // XSEC0003 after 100 000 000 steps or 5 minutes, XSEC0004 on cancellation
        // --- end
        Assert.Equal("10", result[0].StringValue);
        Assert.NotNull(ctx.Security);
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.Equal("XSEC0004", Assert.ThrowsAny<XPathDynamicException>(() => expression.Evaluate(restricted, cts.Token)).ErrorCode);
        // the default: no policy, a file outside the base directory is denied
        var outside = Path.Combine(Path.GetTempPath(), "sec10b-doc-" + Guid.NewGuid().ToString("N") + ".xml");
        File.WriteAllText(outside, "<r/>");
        try
        {
            var denied = XPathExpression.Compile($"doc('{new Uri(outside).AbsoluteUri}')");
            Assert.Equal("XSEC0001", Assert.ThrowsAny<XPathDynamicException>(() => denied.Evaluate(new DynamicContext(item))).ErrorCode);
            Assert.NotEmpty(denied.Evaluate(ctx));   // Permissive reads it
        }
        finally { File.Delete(outside); }
        XsltFnTransform.Register();   // the snippet registered a process-wide hook with a Permissive fallback; put back the default fallback (policy-less fn:transform gives XSEC0005)
    }
}
