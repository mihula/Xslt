using Xslt.XPath.Xdm;

namespace Xslt.Transform.Tests.CopyNamespacesAndKeys;

/// <summary>inherit-namespaces="no" on xsl:copy / xsl:element / literal result elements (XSLT 3.0).</summary>
public class CopyNamespacesTests
{
    private static readonly XsltCompilerOptions V30 = new() { ProcessorVersion = XsltProcessorVersion.Xslt30 };

    private const string Fn = @"
<xsl:function name='f:ns' as='xs:string'><xsl:param name='e' as='element(*)'/>
 <xsl:value-of><xsl:for-each select=""in-scope-prefixes($e)[. != 'xml']""><xsl:sort select='.'/><xsl:value-of select=""concat('|', ., '=', namespace-uri-for-prefix(., $e))""/></xsl:for-each></xsl:value-of></xsl:function>";

    private static string Run(string decls)
    {
        var sheet = $"<xsl:stylesheet version='3.0' xmlns:xsl='{T.XslNs}' xmlns:f='urn:f' xmlns:xs='http://www.w3.org/2001/XMLSchema' exclude-result-prefixes='f xs'>{decls}{Fn}</xsl:stylesheet>";
        var r = T.Run(sheet, "<doc/>", options: V30);
        return r.Serialize(r.Output with { OmitXmlDeclaration = true });
    }

    private const string Report = "<out><xsl:for-each select='$cap//*'><e n='{local-name()}' ns='{f:ns(.)}'/></xsl:for-each></out>";

    [Theory]
    [InlineData("yes", "<out><e n=\"c\" ns=\"|=uri:c|d=uri:d\"/><e n=\"p\" ns=\"|=uri:p|d=uri:d\"/></out>")]
    [InlineData("no", "<out><e n=\"c\" ns=\"|=uri:c|d=uri:d\"/><e n=\"p\" ns=\"|=uri:p\"/></out>")]
    public void CopyInheritNamespaces(string inherit, string expected)
    {
        var o = Run($@"<xsl:variable name='src'><c xmlns='uri:c' xmlns:d='uri:d'><p xmlns='uri:p'/></c></xsl:variable>
<xsl:template match='/'><xsl:variable name='cap'><xsl:for-each select='$src/*'><xsl:copy inherit-namespaces='{inherit}'><xsl:copy-of select='*' copy-namespaces='no'/></xsl:copy></xsl:for-each></xsl:variable>{Report}</xsl:template>");
        Assert.Equal(expected, o);
    }

    [Theory]
    [InlineData("yes", "|=urn:y|z=urn:z")]
    [InlineData("no", "|=urn:y")]
    public void ElementInheritNamespaces(string inherit, string expected)
    {
        var o = Run($@"<xsl:template match='/'><xsl:variable name='cap'><xsl:element name='x' namespace='urn:x' inherit-namespaces='{inherit}'><xsl:namespace name='z'>urn:z</xsl:namespace><xsl:element name='y' namespace='urn:y'/></xsl:element></xsl:variable>{Report}</xsl:template>");
        Assert.Contains($"n=\"y\" ns=\"{expected}\"", o);
    }

    [Fact]
    public void LiteralResultElementInheritNamespaces()
    {
        var o = Run($@"<xsl:template match='/'><xsl:variable name='cap'><a xmlns:z='urn:z' xsl:inherit-namespaces='no'><b/></a></xsl:variable>{Report}</xsl:template>");
        Assert.Contains("n=\"a\" ns=\"|z=urn:z\"", o);
        Assert.Contains("n=\"b\" ns=\"|z=urn:z\"", o);   // a literal result element copies the namespaces of the stylesheet itself
    }
}
