namespace Xslt.Transform.Tests.Keys;

public class KeyTests
{
    private const string Doc = "<d><p id='1' g='x'>one</p><p id='2' g='y'>two</p><p id='3' g='x'>three</p><q id='1'>q-one</q></d>";

    private static string Run(string decls, string body, string xml = Doc) =>
        T.Out(T.Sheet(decls + $"<xsl:template match=\"/\">{body}</xsl:template>"), xml);

    [Fact]
    public void LooksUpByUseValue() =>
        Assert.Equal("two", Run("<xsl:key name='k' match='p' use='@id'/>", "<xsl:value-of select=\"key('k', '2')\"/>"));

    [Fact]
    public void ReturnsAllMatchesInDocumentOrder() =>
        Assert.Equal("one three", Run("<xsl:key name='k' match='p' use='@g'/>", "<xsl:value-of select=\"key('k', 'x')\"/>"));

    [Fact]
    public void SeveralLookupValuesGiveTheUnionInDocumentOrder() =>
        Assert.Equal("one two three", Run("<xsl:key name='k' match='p' use='@id'/>", "<xsl:value-of select=\"key('k', ('3', '2', '1', '2'))\"/>"));

    [Fact]
    public void MatchPatternSelectsTheNodes() =>
        Assert.Equal("q-one", Run("<xsl:key name='k' match='q' use='@id'/>", "<xsl:value-of select=\"key('k', '1')\"/>"));

    [Fact]
    public void KeyContentIsASequenceConstructor() =>
        Assert.Equal("two", Run("<xsl:key name='k' match='p'><xsl:value-of select='@id'/></xsl:key>", "<xsl:value-of select=\"key('k', '2')\"/>"));

    [Fact]
    public void UseMayYieldSeveralValues() =>
        Assert.Equal("two", Run("<xsl:key name='k' match='p' use=\"@id, @g\"/>", "<xsl:value-of select=\"key('k', 'y')\"/>"));

    [Fact]
    public void SameNameDeclarationsAreCombined() =>
        Assert.Equal("one q-one", Run("<xsl:key name='k' match='p' use='@id'/><xsl:key name='k' match='q' use='@id'/>", "<xsl:value-of select=\"key('k', '1')\"/>"));

    [Fact]
    public void NodeMatchedTwiceIsReturnedOnce() =>
        Assert.Equal("1", Run("<xsl:key name='k' match='p' use='@id'/><xsl:key name='k' match='p[@id=1]' use='@id'/>", "<xsl:value-of select=\"count(key('k', '1')[self::p])\"/>"));

    [Fact]
    public void NumericKeyValues() =>
        Assert.Equal("two", Run("<xsl:key name='k' match='p' use='xs:integer(@id)' xmlns:xs='http://www.w3.org/2001/XMLSchema'/>", "<xsl:value-of select=\"key('k', 2.0)\"/>"));

    [Fact]
    public void UntypedKeyDoesNotMatchANumber() =>
        Assert.Equal("0", Run("<xsl:key name='k' match='p' use='@id'/>", "<xsl:value-of select=\"count(key('k', 2))\"/>"));

    [Fact]
    public void KeyCollation() =>
        Assert.Equal("one three", Run("<xsl:key name='k' match='p' use='@g' collation='http://www.w3.org/2005/xpath-functions/collation/html-ascii-case-insensitive'/>", "<xsl:value-of select=\"key('k', 'X')\"/>"));

    [Fact]
    public void ThirdArgumentRestrictsToASubtree() =>
        Assert.Equal("one", Run("<xsl:key name='k' match='*' use='@g'/><xsl:key name='t' match='*' use='@id'/>",
            "<xsl:value-of select=\"key('k', 'x', /d/p[1])\"/>"));

    [Fact]
    public void IndexIsPerDocument() =>
        Assert.Equal("one|ONE", T.Out(
            T.Sheet("<xsl:key name='k' match='p' use='@id'/><xsl:template match=\"/\"><xsl:value-of select=\"key('k', '1')\"/>|<xsl:for-each select=\"doc('urn:other')\"><xsl:value-of select=\"key('k', '1')\"/></xsl:for-each></xsl:template>"),
            "<d><p id='1'>one</p></d>",
            t => t.DocumentResolver = _ => Xslt.XPath.Xdm.Nodes.XdmTreeBuilder.Parse("<d><p id='1'>ONE</p></d>").Root));

    [Fact]
    public void KeyInTemplateMatchPattern() =>
        Assert.Equal("[one][three]", T.Out(T.Sheet(
            "<xsl:key name='k' match='p' use='@g'/><xsl:template match=\"/\"><xsl:apply-templates select=\"//p\"/></xsl:template><xsl:template match=\"p[. = key('k','x')]\">[<xsl:value-of select=\".\"/>]</xsl:template><xsl:template match=\"p\"/>"), Doc));

    [Fact]
    public void UnknownKeyNameIsXtde1260() =>
        Assert.Equal("XTDE1260", T.Code(T.Sheet("<xsl:template match=\"/\"><xsl:value-of select=\"key('nope', '1')\"/></xsl:template>"), Doc));

    [Fact]
    public void PrefixedKeyName() =>
        Assert.Equal("two", Run("<xsl:key name='my:k' match='p' use='@id' xmlns:my='urn:my'/>", "<xsl:value-of select=\"key('my:k', '2')\" xmlns:my='urn:my'/>"));

    [Fact]
    public void KeyCanUseGlobalVariables() =>
        Assert.Equal("two", Run("<xsl:variable name='attr' select=\"'id'\"/><xsl:key name='k' match='p' use='@*[name() = $attr]'/>", "<xsl:value-of select=\"key('k', '2')\"/>"));

    [Fact]
    public void KeyUseInKeyUse() =>
        Assert.Equal("true", Run("<xsl:key name='a' match='p' use='@id'/><xsl:key name='b' match='q' use=\"key('a', @id)/@g\"/>", "<xsl:value-of select=\"exists(key('b', 'x'))\"/>"));

    [Fact]
    public void KeyNeedsUseOrContent() =>
        Assert.Equal("XTSE1205", T.Code(T.Sheet("<xsl:key name='k' match='p'/>")));

    [Fact]
    public void KeyWithUseAndContent() =>
        Assert.Equal("XTSE1205", T.Code(T.Sheet("<xsl:key name='k' match='p' use='1'>x</xsl:key>")));

    [Fact]
    public void KeysWithDifferentCollationsConflict() =>
        Assert.Equal("XTSE1220", T.Code(T.Sheet("<xsl:key name='k' match='p' use='1'/><xsl:key name='k' match='q' use='1' collation='http://www.w3.org/2005/xpath-functions/collation/html-ascii-case-insensitive'/>")));

    [Fact]
    public void UnknownKeyCollation() =>
        Assert.Equal("XTSE1210", T.Code(T.Sheet("<xsl:key name='k' match='p' use='1' collation='http://unknown/'/>")));

    [Fact]
    public void LookupsOnALargeDocumentAreIndexed()
    {
        var xml = "<d>" + string.Concat(Enumerable.Range(0, 20000).Select(i => $"<p id='{i}'/>")) + "</d>";
        var sw = System.Diagnostics.Stopwatch.StartNew();
        string r = Run("<xsl:key name='k' match='p' use='@id'/>", "<xsl:value-of select=\"count(for $i in 0 to 19999 return key('k', string($i)))\"/>", xml);
        Assert.Equal("20000", r);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(20), $"took {sw.Elapsed}");
    }
}
