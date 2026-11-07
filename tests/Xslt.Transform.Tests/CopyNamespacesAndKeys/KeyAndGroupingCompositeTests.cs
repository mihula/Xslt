using Xslt.XPath.Xdm;
using Xslt.XPath;

namespace Xslt.Transform.Tests.CopyNamespacesAndKeys;

/// <summary>XSLT 3.0 composite keys (xsl:key and xsl:for-each-group), namespace nodes in keys, fn:copy-of / fn:snapshot keeping accumulator values.</summary>
public class KeyAndGroupingCompositeTests
{
    private static readonly XsltCompilerOptions V30 = new() { ProcessorVersion = XsltProcessorVersion.Xslt30 };

    private static string Out(string decls, string xml = "<doc/>")
    {
        var sheet = $"<xsl:stylesheet version='3.0' xmlns:xsl='{T.XslNs}' xmlns:xs='http://www.w3.org/2001/XMLSchema' exclude-result-prefixes='xs'>{decls}</xsl:stylesheet>";
        var r = T.Run(sheet, xml, options: V30);
        return r.Serialize(r.Output with { OmitXmlDeclaration = true });
    }

    private static string? Code(string decls, string xml = "<doc/>")
    {
        try { Out(decls, xml); return null; }
        catch (XPathErrorException e) { return e.ErrorCode; }
    }

    private const string Doc = "<doc><d><t>a</t><p>1</p><q>one</q></d><d><t>a</t><p>2</p><q>two</q></d><d><t>b</t><p>1</p><q>three</q></d></doc>";

    [Fact]
    public void CompositeKey_MatchesOnTheWholeSequence()
    {
        var o = Out("<xsl:key name='k' match='d' use='t, p' composite='yes'/><xsl:template match='/'><xsl:value-of select=\"key('k', ('a', '2'))/q, key('k', 'a')/q, count(key('k', ('b','1','x')))\" separator='|'/></xsl:template>", Doc);
        Assert.Equal("two|0", o);   // ('a') alone is a key of length 1: no match
    }

    [Fact]
    public void NonCompositeKey_StillMatchesEachValue()
    {
        var o = Out("<xsl:key name='k' match='d' use='t, p'/><xsl:template match='/'><xsl:value-of select=\"count(key('k', ('a', '2')))\"/></xsl:template>", Doc);
        Assert.Equal("2", o);
    }

    [Fact]
    public void KeyDeclarationsDisagreeingOnComposite_AreXTSE1222() =>
        Assert.Equal("XTSE1222", Code("<xsl:key name='k' match='a' use='b' composite='yes'/><xsl:key name='k' match='c' use='b'/><xsl:template match='/'/>"));

    [Fact]
    public void KeyOnNamespaceNodes()
    {
        var o = Out("<xsl:key name='ns' match='namespace-node()' use='name()'/><xsl:template match='/'><xsl:for-each select=\"key('ns', 'ext')\"><xsl:value-of select='name(..)'/></xsl:for-each></xsl:template>",
            "<doc xmlns:ext='urn:e'><x xmlns:other='urn:o'/></doc>");
        Assert.Equal("docx", o);
    }

    [Fact]
    public void ForEachGroup_Composite()
    {
        var o = Out("<xsl:template match='/'><xsl:for-each-group select='//d' group-by='t, p' composite='yes'><g k='{current-grouping-key()}' n='{count(current-group())}'/></xsl:for-each-group></xsl:template>", Doc);
        Assert.Equal("<g k=\"a 1\" n=\"1\"/><g k=\"a 2\" n=\"1\"/><g k=\"b 1\" n=\"1\"/>", o);
    }

    [Fact]
    public void ForEachGroup_CompositeAdjacent()
    {
        var o = Out("<xsl:template match='/'><xsl:for-each-group select='//d' group-adjacent='t, 1' composite='yes'><g n='{count(current-group())}'/></xsl:for-each-group></xsl:template>", Doc);
        Assert.Equal("<g n=\"2\"/><g n=\"1\"/>", o);
    }

    private const string Acc = "<xsl:mode use-accumulators='n'/><xsl:accumulator name='n' initial-value='0'><xsl:accumulator-rule match='*' select='$value + 1'/></xsl:accumulator>";

    [Theory]
    [InlineData("copy-of")]
    [InlineData("snapshot")]
    public void CopyOfAndSnapshot_KeepAccumulatorValues(string fn)
    {
        var o = Out(Acc + $"<xsl:template match='/'><xsl:for-each select=\"{fn}(/doc/b)\"><xsl:value-of select=\"accumulator-before('n')\"/></xsl:for-each></xsl:template>", "<doc><a/><b/><c/></doc>");
        Assert.Equal("3", o);
    }

    [Fact]
    public void Snapshot_OfANamespaceNode_Works()
    {
        var o = Out("<xsl:template match='/'><xsl:value-of select=\"count(snapshot(/doc/namespace::*[name() = 'z'])/..), name(snapshot(/doc/namespace::*[name() = 'z']))\" separator='|'/></xsl:template>", "<doc xmlns:z='urn:z'/>");
        Assert.Equal("1|z", o);
    }

    [Fact]
    public void ValidationPreserve_IsAccepted_InThirtyMode() =>
        Assert.Null(Code("<xsl:template match='/'><xsl:copy-of select='.' validation='preserve'/></xsl:template>"));
}
