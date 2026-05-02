namespace Xslt.Transform.Tests.Grouping;

public class GroupingTests
{
    private const string Doc = "<d><i k='a'>1</i><i k='b'>2</i><i k='a'>3</i><i k='A'>4</i><i k='b'>5</i></d>";

    private static string Run(string groupAttrs, string body = "[<xsl:value-of select=\"current-grouping-key()\"/>:<xsl:value-of select=\"current-group()\" separator=\",\"/>]",
        string xml = Doc, string sort = "", string select = "/d/i") =>
        T.Do($"<xsl:for-each-group select=\"{select}\" {groupAttrs}>{sort}{body}</xsl:for-each-group>", xml);

    [Fact] public void GroupBy() => Assert.Equal("[a:1,3][b:2,5][A:4]", Run("group-by=\"@k\""));

    [Fact]
    public void GroupByCollationMergesCaseVariants() =>
        Assert.Equal("[a:1,3,4][b:2,5]",
            Run("group-by=\"@k\" collation=\"http://www.w3.org/2005/xpath-functions/collation/html-ascii-case-insensitive\""));

    [Fact] public void GroupByWithSeveralKeysPerItem() =>
        Assert.Equal("[x:1,2][y:1][z:2]", Run("group-by=\"tokenize(@t, ' ')\"", xml: "<d><i t='x y'>1</i><i t='z x'>2</i></d>"));

    [Fact] public void GroupByEmptyKeyDropsItem() =>
        Assert.Equal("[a:2]", Run("group-by=\"@k\"", xml: "<d><i>1</i><i k='a'>2</i></d>"));

    [Fact] public void GroupByItemWithRepeatedKeyIsAddedOnce() =>
        Assert.Equal("[x:1]", Run("group-by=\"('x', 'x')\"", xml: "<d><i>1</i></d>"));

    [Fact] public void GroupByNumbersAcrossTypes() =>
        Assert.Equal("[1:1,1,1][2:2]", T.Do("<xsl:for-each-group select=\"(1, 1.0, 1e0, 2)\" group-by=\".\">[<xsl:value-of select=\"current-grouping-key()\"/>:<xsl:value-of select=\"current-group()\" separator=\",\"/>]</xsl:for-each-group>"));

    [Fact] public void GroupByNaNGroupsTogether() =>
        Assert.Equal("2", T.Do("<xsl:variable name=\"n\" select=\"xs:double('NaN')\" xmlns:xs=\"http://www.w3.org/2001/XMLSchema\"/><xsl:for-each-group select=\"($n, $n)\" group-by=\".\"><xsl:value-of select=\"count(current-group())\"/></xsl:for-each-group>"));

    [Fact] public void GroupAdjacent() => Assert.Equal("[a:1][b:2][a:3][A:4][b:5]", Run("group-adjacent=\"@k\""));

    [Fact] public void GroupAdjacentMergesNeighbours() =>
        Assert.Equal("[a:1,2][b:3]", Run("group-adjacent=\"@k\"", xml: "<d><i k='a'>1</i><i k='a'>2</i><i k='b'>3</i></d>"));

    [Fact] public void GroupAdjacentRequiresOneKey() =>
        Assert.Equal("XTTE1100", T.CodeOfBody("<xsl:for-each-group select=\"/d/i\" group-adjacent=\"@none\"/>", Doc));

    private static readonly XsltCompilerOptions Xslt20 = new() { ProcessorVersion = XsltProcessorVersion.Xslt20 };

    [Fact] public void GroupStartingWith() =>
        Assert.Equal("[:1,2][:3,4,5]", T.Out(T.Body("<xsl:for-each-group select=\"/d/i\" group-starting-with=\"i[. = '3' or . = '1']\">[<xsl:value-of select=\"current-grouping-key()\"/>:<xsl:value-of select=\"current-group()\" separator=\",\"/>]</xsl:for-each-group>"), Doc, options: Xslt20));

    [Fact] public void GroupStartingWithInXslt30HasNoGroupingKey() =>
        Assert.Equal("XTDE1071", T.CodeOfBody("<xsl:for-each-group select=\"/d/i\" group-starting-with=\"i[. = '3' or . = '1']\"><xsl:value-of select=\"current-grouping-key()\"/></xsl:for-each-group>", Doc));

    [Fact] public void GroupStartingWithLeadingItemsFormAGroup() =>
        Assert.Equal("[1][2,3]", T.Do("<xsl:for-each-group select=\"/d/*\" group-starting-with=\"b\">[<xsl:value-of select=\"current-group()\" separator=\",\"/>]</xsl:for-each-group>", "<d><a>1</a><b>2</b><c>3</c></d>"));

    [Fact] public void GroupEndingWith() =>
        Assert.Equal("[1,2][3]", T.Do("<xsl:for-each-group select=\"/d/*\" group-ending-with=\"b\">[<xsl:value-of select=\"current-group()\" separator=\",\"/>]</xsl:for-each-group>", "<d><a>1</a><b>2</b><c>3</c></d>"));

    [Fact] public void PositionalGroupingNeedsNodesInXslt20() =>
        Assert.Equal("XTTE1120", T.Code(T.Body("<xsl:for-each-group select=\"1, 2\" group-starting-with=\"x\"/>"), options: Xslt20));

    [Fact] public void GroupingKeyIsEmptyForPositionalGroupingInXslt20() =>
        Assert.Equal("0", T.Out(T.Body("<xsl:for-each-group select=\"/d/*\" group-starting-with=\"a\"><xsl:value-of select=\"count(current-grouping-key())\"/></xsl:for-each-group>"), "<d><a/></d>", options: Xslt20));

    [Fact] public void PositionAndLastAreGroupPositionAndCount() =>
        Assert.Equal("1/2 2/2 ", Run("group-by=\"@k\"", "<xsl:value-of select=\"concat(position(), '/', last(), ' ')\"/>", "<d><i k='a'/><i k='a'/><i k='b'/></d>"));

    [Fact] public void ContextItemIsFirstOfGroup() =>
        Assert.Equal("13", Run("group-by=\"@k\"", "<xsl:value-of select=\"string(.)\"/>", "<d><i k='a'>1</i><i k='a'>2</i><i k='b'>3</i></d>"));

    [Fact] public void SortGroups() =>
        Assert.Equal("[A:4][a:1,3][b:2,5]", Run("group-by=\"@k\"", sort: "<xsl:sort select=\"current-grouping-key()\"/>"));

    [Fact] public void SortGroupsBySize() =>
        Assert.Equal("[A:4][a:1,3][b:2,5]", Run("group-by=\"@k\"", sort: "<xsl:sort select=\"count(current-group())\"/><xsl:sort select=\"current-grouping-key()\"/>"));

    [Fact] public void SortGroupsDescendingByGroupSize() =>
        Assert.Equal("[a:1,3][b:2,5][A:4]", Run("group-by=\"@k\"", sort: "<xsl:sort select=\"count(current-group())\" order=\"descending\"/>"));

    [Fact] public void NestedGroupingRestoresOuterGroup() =>
        Assert.Equal("a:1,3|a:1,3|", T.Do("<xsl:for-each-group select=\"/d/i[@k='a']\" group-by=\"@k\"><xsl:for-each-group select=\"current-group()\" group-by=\"1\"/><xsl:value-of select=\"current-grouping-key()\"/>:<xsl:value-of select=\"current-group()\" separator=\",\"/>|<xsl:value-of select=\"current-grouping-key()\"/>:<xsl:value-of select=\"current-group()\" separator=\",\"/>|</xsl:for-each-group>", Doc));

    [Fact] public void CurrentGroupOutsideGroupingIsEmptyInXslt20() =>
        Assert.Equal("0", T.Out(T.Body("<xsl:value-of select=\"count(current-group())\"/>"), options: Xslt20));

    [Fact] public void NeedsExactlyOneGroupingAttribute()
    {
        Assert.Equal("XTSE1080", T.CodeOfBody("<xsl:for-each-group select=\"/d/i\"/>", Doc));
        Assert.Equal("XTSE1080", T.CodeOfBody("<xsl:for-each-group select=\"/d/i\" group-by=\"1\" group-adjacent=\"1\"/>", Doc));
    }

    [Fact] public void CollationNotAllowedWithPositionalGrouping() =>
        Assert.Equal("XTSE1090", T.CodeOfBody("<xsl:for-each-group select=\"/d/i\" group-starting-with=\"i\" collation=\"http://www.w3.org/2005/xpath-functions/collation/codepoint\"/>", Doc));

    [Fact] public void CurrentGroupInPatternIsStaticError() =>
        Assert.Equal("XTSE1060", T.CodeOfBody("<xsl:for-each-group select=\"/d/i\" group-starting-with=\"i[current-group()]\"/>", Doc));

    [Fact] public void UnknownCollation() =>
        Assert.Equal("XTDE1110", T.CodeOfBody("<xsl:for-each-group select=\"/d/i\" group-by=\"@k\" collation=\"http://unknown/\"/>", Doc));

    [Fact]
    public void GroupingAHundredThousandItemsIsLinear()
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        string r = T.Do("<xsl:for-each-group select=\"1 to 100000\" group-by=\". mod 1000\"><xsl:if test=\"position() = last()\"><xsl:value-of select=\"count(current-group())\"/></xsl:if></xsl:for-each-group>");
        Assert.Equal("100", r);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(20), $"took {sw.Elapsed}");
    }
}
