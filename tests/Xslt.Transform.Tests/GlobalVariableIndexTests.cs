using System.Text;
using Xslt.Transform.Tests.Security.Hostile;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Tests;

/// <summary>Performance track item 2: with many global variables lookups go through a dictionary; results must not change.</summary>
public sealed class GlobalVariableIndexTests
{
    private static string Decls(int n)
    {
        var sb = new StringBuilder();
        sb.Append("<xsl:param name='p' select='\"dflt\"'/>");
        for (int i = 0; i < n; i++) sb.Append($"<xsl:variable name='g{i}' select='{i}'/>");
        sb.Append("<xsl:variable name='late' select='$g0 + $g").Append(n - 1).Append("'/>");   // a global that uses globals
        sb.Append("<xsl:function name='f:add'><xsl:param name='x'/><xsl:sequence select='$x + $g1 + $late'/></xsl:function>");
        sb.Append("<xsl:key name='k' match='i' use='@id'/>");
        return sb.ToString();
    }

    [Theory]
    [InlineData(3)]     // below the threshold: the chain is walked
    [InlineData(60)]    // above it: indexed
    public void ManyGlobals_GiveTheSameResultAsFew(int globals)
    {
        string xsl = H.Sheet(
            "<xsl:for-each select='//i'><xsl:variable name='g1' select='100'/><xsl:value-of select=\"concat($g0, '|', $g1, '|', $late, '|', f:add(1), '|', $p, '|', @id, '|', key('k', '2')/@id)\"/>;</xsl:for-each>",
            Decls(globals));
        int late = globals - 1;
        int add = 1 + 1 + late;   // f:add sees the global $g1 (1), not the caller's local $g1 (100)
        string r = H.Out(xsl, null, "<r><i id='1'/><i id='2'/></r>");
        Assert.Equal($"0|100|{late}|{add}|dflt|1|2;0|100|{late}|{add}|dflt|2|2;", r);
    }

    [Fact]
    public void SuppliedParameter_IsFoundThroughTheIndex()
    {
        string xsl = H.Sheet("<xsl:value-of select='$p'/>", Decls(60));
        Assert.Equal("given", H.Out(xsl, null, "<doc/>", t => t.Parameters[new QName("", "p")] = XsString.Of("given")));
    }

    [Fact]
    public void IndexVariables_KeepsTheNearestBindingAndLaterBindingsShadow()
    {
        var c = new DynamicContext(null);
        for (int i = 0; i < 30; i++) c.SetVariable(new QName("", "v" + i), XsInteger.Of(i));
        c.SetVariable(new QName("", "v0"), XsInteger.Of(99));   // shadows the first binding of v0
        c.IndexVariables();
        Assert.True(c.TryGetVariable(new QName("", "v0"), out var v0));
        Assert.Equal("99", ((IItem)v0[0]).StringValue);
        Assert.True(c.TryGetVariable(new QName("", "v29"), out _));
        Assert.False(c.TryGetVariable(new QName("", "nope"), out _));
        var child = c.WithVariable(new QName("", "v29"), XsInteger.Of(-1));
        Assert.True(child.TryGetVariable(new QName("", "v29"), out var v29));
        Assert.Equal("-1", ((IItem)v29[0]).StringValue);
        Assert.True(c.TryGetVariable(new QName("", "v5"), out var v5));
        Assert.Equal("5", ((IItem)v5[0]).StringValue);
    }
}
