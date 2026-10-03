using System.Text;
using Xslt.Transform;
using Xslt.XPath.Security;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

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
        return result.Serialize(result.Serialization with { OmitXmlDeclaration = true });
    }

    [Fact]
    [DocSample("docs/security.md", 1)]
    public void Migration_OptOutPresets_AndEditingTheDefault()
    {
        // --- guide: "Opting out"
        var legacy = new XsltCompilerOptions { Security = XsltSecurityOptions.Legacy };
        var permissive = new XsltCompilerOptions { Security = XsltSecurityOptions.Permissive };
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
    [DocSample("CHANGELOG.md", 1)]
    public void Changelog_OptOutSnippet()
    {
        var options = new XsltCompilerOptions { Security = XsltSecurityOptions.Legacy };
        Assert.Equal("2", Run(options));
        options = new XsltCompilerOptions { Security = XsltSecurityOptions.Permissive };
        Assert.Equal("2", Run(options));
    }
}
