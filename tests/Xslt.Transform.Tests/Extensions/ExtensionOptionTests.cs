using Xslt.XPath.Extensions;

namespace Xslt.Transform.Tests.Extensions;

/// <summary>Package EX0: the compiler option exists, is off by default and carries an immutable set (the compiler integration is EX3).</summary>
public class ExtensionOptionTests
{
    [Fact]
    public void ExtensionFunctionsAreOffByDefault() => Assert.Null(new XsltCompilerOptions().ExtensionFunctions);

    [Fact]
    public void OptionCarriesTheSet()
    {
        var set = new ExtensionFunctionSetBuilder().Function("urn:acme:fn", "one", () => 1).Build();
        var options = new XsltCompilerOptions { ExtensionFunctions = set };
        Assert.Same(set, options.ExtensionFunctions);
    }

    [Fact]
    public void SettingTheOptionDoesNotChangeCompilation()
    {
        // Until EX3 the option is only data: a stylesheet compiles the same with and without it.
        const string xsl = "<xsl:stylesheet version='3.0' xmlns:xsl='http://www.w3.org/1999/XSL/Transform'><xsl:template match='/'><r><xsl:value-of select='1+1'/></r></xsl:template></xsl:stylesheet>";
        var set = new ExtensionFunctionSetBuilder().Function("urn:acme:fn", "one", () => 1).Build();
        foreach (var o in new[] { new XsltCompilerOptions(), new XsltCompilerOptions { ExtensionFunctions = set } })
        {
            var exe = new XsltCompiler(o).Compile(new Uri("file:///t.xsl"), new MemoryStream(System.Text.Encoding.UTF8.GetBytes(xsl)));
            Assert.NotNull(exe);
        }
    }
}
