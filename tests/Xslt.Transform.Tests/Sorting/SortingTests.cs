namespace Xslt.Transform.Tests.Sorting;

/// <summary>The performance test at the end has a wall-clock bound; "Timing" runs on its own after the parallel collections (process.md, flake list).</summary>
[CollectionDefinition("Timing", DisableParallelization = true)]
public sealed class TimingCollection { }

[Collection("Timing")]
public class SortingTests
{
    private const string Doc = "<d><i k='b'>2</i><i k='a'>10</i><i k='c'>1</i><i k='A'>3</i></d>";

    private static string Sorted(string sortAttrs, string select = "/d/i", string value = "@k") =>
        T.Do($"<xsl:for-each select=\"{select}\"><xsl:sort {sortAttrs}/><xsl:value-of select=\"{value}\"/></xsl:for-each>", Doc);

    [Fact] public void DefaultKeyIsContextItemAsString() => Assert.Equal("11023", Sorted("", value: "."));
    [Fact] public void NumberDataType() => Assert.Equal("12310", Sorted("data-type='number'", value: "."));
    [Fact] public void TextDataTypeSortsAsString() => Assert.Equal("11023", Sorted("select='.' data-type='text'", value: "."));
    [Fact] public void Descending() => Assert.Equal("cbaA", Sorted("select='@k' order='descending'"));
    [Fact] public void DescendingNumber() => Assert.Equal("10321", Sorted("select='.' data-type='number' order='descending'", value: "."));
    [Fact] public void CodepointCollationPutsUpperCaseFirst() => Assert.Equal("Aabc", Sorted("select='@k'"));

    [Fact]
    public void TypedKeysAreComparedByValue() =>
        Assert.Equal("1 2 3 10", T.Do("<xsl:for-each select=\"(10, 2, 3, 1)\"><xsl:sort select=\".\"/><xsl:value-of select=\".\"/><xsl:text> </xsl:text></xsl:for-each>").TrimEnd());

    [Fact]
    public void SortIsStable() =>
        Assert.Equal("b1 a1 c2 d2",
            T.Do("<xsl:for-each select=\"/d/e\"><xsl:sort select=\"@g\"/><xsl:value-of select=\"concat(@n, @g, ' ')\"/></xsl:for-each>",
                "<d><e n='b' g='1'/><e n='c' g='2'/><e n='a' g='1'/><e n='d' g='2'/></d>").TrimEnd());

    [Fact]
    public void MultipleKeys() =>
        Assert.Equal("a1 b1 c2 d2",
            T.Do("<xsl:for-each select=\"/d/e\"><xsl:sort select=\"@g\"/><xsl:sort select=\"@n\"/><xsl:value-of select=\"concat(@n, @g, ' ')\"/></xsl:for-each>",
                "<d><e n='b' g='1'/><e n='d' g='2'/><e n='a' g='1'/><e n='c' g='2'/></d>").TrimEnd());

    [Fact]
    public void EmptyKeySortsFirstAndLastWhenDescending()
    {
        const string xml = "<d><e n='x' k='2'/><e n='y'/><e n='z' k='1'/></d>";
        Assert.Equal("yzx", T.Do("<xsl:for-each select=\"/d/e\"><xsl:sort select=\"@k\"/><xsl:value-of select=\"@n\"/></xsl:for-each>", xml));
        Assert.Equal("xzy", T.Do("<xsl:for-each select=\"/d/e\"><xsl:sort select=\"@k\" order=\"descending\"/><xsl:value-of select=\"@n\"/></xsl:for-each>", xml));
    }

    [Fact]
    public void NaNSortsFirstWithNumberDataType() =>
        Assert.Equal("xzy", T.Do("<xsl:for-each select=\"/d/e\"><xsl:sort select=\"@k\" data-type=\"number\"/><xsl:value-of select=\"@n\"/></xsl:for-each>",
            "<d><e n='y' k='5'/><e n='x' k='abc'/><e n='z' k='1'/></d>"));

    [Fact]
    public void AttributesAreAvts() =>
        Assert.Equal("cbaA", T.Do("<xsl:variable name=\"o\" select=\"'descending'\"/><xsl:for-each select=\"/d/i\"><xsl:sort select=\"@k\" order=\"{$o}\"/><xsl:value-of select=\"@k\"/></xsl:for-each>", Doc));

    [Fact]
    public void SortKeyBodyIsASequenceConstructor() =>
        Assert.Equal("cbaA", T.Do("<xsl:for-each select=\"/d/i\"><xsl:sort order=\"descending\"><xsl:value-of select=\"@k\"/></xsl:sort><xsl:value-of select=\"@k\"/></xsl:for-each>", Doc));

    [Fact]
    public void PositionInKeyIsInputPosition() =>
        Assert.Equal("Acab", T.Do("<xsl:for-each select=\"/d/i\"><xsl:sort select=\"last() - position()\"/><xsl:value-of select=\"@k\"/></xsl:for-each>", Doc));

    [Fact]
    public void ApplyTemplatesSorts() =>
        Assert.Equal("31021", T.Do("<xsl:apply-templates select=\"/d/i\"><xsl:sort select=\"@k\"/></xsl:apply-templates>", Doc));

    [Fact]
    public void PerformSortReturnsSortedItems() =>
        Assert.Equal("1 2 3", T.Do("<xsl:value-of separator=\" \"><xsl:perform-sort select=\"(3, 1, 2)\"><xsl:sort select=\".\"/></xsl:perform-sort></xsl:value-of>"));

    [Fact]
    public void PerformSortWithSequenceConstructor() =>
        Assert.Equal("1 2 3", T.Do("<xsl:value-of separator=\" \"><xsl:perform-sort><xsl:sort select=\".\"/><xsl:sequence select=\"3\"/><xsl:sequence select=\"1\"/><xsl:sequence select=\"2\"/></xsl:perform-sort></xsl:value-of>"));

    // ---------------------------------------------------------------- collations

    [Fact]
    public void HtmlAsciiCaseInsensitiveCollationIgnoresAsciiCase() =>
        Assert.Equal("aAbc", Sorted("select='@k' collation='http://www.w3.org/2005/xpath-functions/collation/html-ascii-case-insensitive'"));

    private const string Ci = "http://www.w3.org/2005/xpath-functions/collation/html-ascii-case-insensitive";

    [Theory]
    [InlineData("compare('Abc', 'aBC', '" + Ci + "')", "0")]
    [InlineData("contains('Hello World', 'WORLD', '" + Ci + "')", "true")]
    [InlineData("starts-with('Hello', 'HE', '" + Ci + "')", "true")]
    [InlineData("ends-with('Hello', 'LLO', '" + Ci + "')", "true")]
    [InlineData("substring-before('Hello World', 'WOR', '" + Ci + "')", "Hello ")]
    [InlineData("substring-after('Hello World', 'O W', '" + Ci + "')", "orld")]
    [InlineData("index-of(('a', 'B', 'b'), 'B', '" + Ci + "')", "2 3")]
    [InlineData("count(distinct-values(('a', 'A', 'b'), '" + Ci + "'))", "2")]
    [InlineData("deep-equal(('a', 'B'), ('A', 'b'), '" + Ci + "')", "true")]
    [InlineData("max(('a', 'B', 'c'), '" + Ci + "')", "c")]
    [InlineData("min(('b', 'A', 'c'), '" + Ci + "')", "A")]
    public void CollationArgumentOfFunctions(string expr, string expected) =>
        Assert.Equal(expected, T.Do($"<xsl:value-of select=\"{expr}\"/>"));

    [Fact]
    public void FunctionsWithoutCollationArgumentUseTheDefaultCollation() =>
        Assert.Equal("0", T.Do("<xsl:value-of select=\"compare('Abc', 'aBC')\"/>", attrs: $"default-collation=\"{Ci}\""));

    [Fact]
    public void UnknownCollationInAFunctionIsFoch0002() =>
        Assert.Equal("FOCH0002", T.CodeOfBody("<xsl:value-of select=\"compare('a', 'b', 'http://unknown/')\"/>"));

    [Fact]
    public void UnknownCollationIsXtde1035() =>
        Assert.Equal("XTDE1035", T.CodeOfBody("<xsl:for-each select=\"/d/i\"><xsl:sort select=\"@k\" collation=\"http://unknown/\"/></xsl:for-each>", Doc));

    [Fact]
    public void UnknownCollationIsAnErrorEvenForOneItem() =>
        Assert.Equal("XTDE1035", T.CodeOfBody("<xsl:for-each select=\"/d/i[1]\"><xsl:sort select=\"@k\" collation=\"http://unknown/\"/></xsl:for-each>", Doc));

    [Fact]
    public void UnknownCollationIsAnErrorEvenForNoItems() =>
        Assert.Equal("XTDE1035", T.CodeOfBody("<xsl:for-each select=\"/d/none\"><xsl:sort select=\"@k\" collation=\"http://unknown/\"/></xsl:for-each>", Doc));

    [Fact]
    public void DefaultCollationAttributeIsUsedBySort() =>
        Assert.Equal("aAbc", T.Do("<xsl:for-each select=\"/d/i\"><xsl:sort select=\"@k\"/><xsl:value-of select=\"@k\"/></xsl:for-each>", Doc,
            "default-collation=\"http://www.w3.org/2005/xpath-functions/collation/html-ascii-case-insensitive\""));

    [Fact]
    public void DefaultCollationListUsesFirstSupportedUri() =>
        Assert.Equal("aAbc", T.Do("<xsl:for-each select=\"/d/i\"><xsl:sort select=\"@k\"/><xsl:value-of select=\"@k\"/></xsl:for-each>", Doc,
            "default-collation=\"http://none.example/ http://www.w3.org/2005/xpath-functions/collation/html-ascii-case-insensitive\""));

    [Fact]
    public void UnsupportedDefaultCollationIsXtse0125() =>
        Assert.Equal("XTSE0125", T.Code(T.Body("<xsl:for-each select=\"1\"><xsl:sort select=\".\"/></xsl:for-each>", "default-collation=\"http://none.example/\"")));

    [Theory]
    [InlineData("upper-first", "MacIntosh Macintosh macIntosh macintosh")]
    [InlineData("lower-first", "macintosh macIntosh Macintosh MacIntosh")]
    public void CaseOrder(string caseOrder, string expected) =>
        Assert.Equal(expected, T.Do(
            $"<xsl:value-of separator=\" \"><xsl:perform-sort select=\"tokenize('macintosh Macintosh MacIntosh macIntosh', ' ')\"><xsl:sort select=\".\" case-order=\"{caseOrder}\"/></xsl:perform-sort></xsl:value-of>"));

    [Fact]
    public void LangIsAcceptedAndIgnoredForNumbers() =>
        Assert.Equal("12310", Sorted("select='.' lang='fr-CA' data-type='number'", value: "."));

    // ---------------------------------------------------------------- errors

    [Fact] public void StableOnlyOnFirstSort() =>
        Assert.Equal("XTSE1017", T.CodeOfBody("<xsl:for-each select=\"/d/i\"><xsl:sort select=\"@k\"/><xsl:sort select=\"@k\" stable=\"yes\"/></xsl:for-each>", Doc));

    [Fact] public void InvalidConstantOrderIsStatic() =>
        Assert.Equal("XTSE0020", T.CodeOfBody("<xsl:for-each select=\"/d/i\"><xsl:sort select=\"@k\" order=\"sideways\"/></xsl:for-each>", Doc));

    [Fact] public void InvalidComputedOrderIsDynamic() =>
        Assert.Equal("XTDE0030", T.CodeOfBody("<xsl:for-each select=\"/d/i\"><xsl:sort select=\"@k\" order=\"{'sideways'}\"/></xsl:for-each>", Doc));

    [Fact] public void InvalidLang() =>
        Assert.Equal("XTSE0020", T.CodeOfBody("<xsl:for-each select=\"/d/i\"><xsl:sort select=\"@k\" lang=\"'de'\"/></xsl:for-each>", Doc));

    [Fact] public void SelectAndContent() =>
        Assert.Equal("XTSE1015", T.CodeOfBody("<xsl:for-each select=\"/d/i\"><xsl:sort select=\"@k\">x</xsl:sort></xsl:for-each>", Doc));

    [Fact] public void SortAfterOtherContent() =>
        Assert.Equal("XTSE0010", T.CodeOfBody("<xsl:for-each select=\"/d/i\"><a/><xsl:sort select=\"@k\"/></xsl:for-each>", Doc));

    [Fact] public void SortInsideIf() =>
        Assert.Equal("XTSE0010", T.CodeOfBody("<xsl:if test=\"true()\"><xsl:sort select=\"@k\"/></xsl:if>", Doc));

    [Fact] public void MultiItemKeyIsXtte1020() =>
        Assert.Equal("XTTE1020", T.CodeOfBody("<xsl:for-each select=\"/d/i\"><xsl:sort select=\"1, 2\"/></xsl:for-each>", Doc));

    [Fact] public void IncomparableKeysAreXtde1030() =>
        Assert.Equal("XTDE1030", T.CodeOfBody("<xsl:for-each select=\"1, 2\"><xsl:sort select=\"if (. = 1) then 'a' else 5\"/></xsl:for-each>", Doc));

    [Fact] public void PerformSortWithSelectAndContent() =>
        Assert.Equal("XTSE1040", T.CodeOfBody("<xsl:perform-sort select=\"1\"><xsl:sort select=\".\"/><xsl:sequence select=\"2\"/></xsl:perform-sort>"));

    // ---------------------------------------------------------------- performance

    [Fact]
    public void SortsAHundredThousandItemsQuickly()
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        string r = T.Do("<xsl:for-each select=\"1 to 100000\"><xsl:sort select=\"-.\" data-type=\"number\"/><xsl:if test=\"position() = 1\"><xsl:value-of select=\".\"/></xsl:if></xsl:for-each>");
        Assert.Equal("100000", r);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(20), $"took {sw.Elapsed}");
    }
}
