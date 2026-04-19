using Xslt.XPath.Xdm.Nodes;

namespace Xslt.Transform.Tests.S5b;

/// <summary>Work package S5b: xsl:merge, current-merge-group() and current-merge-key().</summary>
public class MergeTests
{
    private static readonly XsltCompilerOptions V30 = new() { ProcessorVersion = XsltProcessorVersion.Xslt30 };
    private static readonly XsltCompilerOptions V20 = new() { ProcessorVersion = XsltProcessorVersion.Xslt20 };

    private static string Sheet(string body, string decls = "") =>
        $"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{T.XslNs}\" xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" xmlns:f=\"urn:f\" exclude-result-prefixes=\"xs f\">{decls}" +
        $"<xsl:template match=\"/\"><r>{body}</r></xsl:template></xsl:stylesheet>";

    private static readonly Dictionary<string, string> Files = new()
    {
        ["file:///test/a.xml"] = "<l><i k='1'>a1</i><i k='3'>a3</i><i k='5'>a5</i></l>",
        ["file:///test/b.xml"] = "<l><i k='2'>b2</i><i k='3'>b3</i><i k='6'>b6</i></l>",
        ["file:///test/c.xml"] = "<l><i k='9'>c9</i><i k='4'>c4</i></l>",
    };

    private static Action<XsltTransformation> Docs => t =>
        t.DocumentResolver = uri => Files.TryGetValue(uri, out var xml) ? XdmTreeBuilder.Parse(xml).Root : null;

    private static string Out(string body, string decls = "", XsltCompilerOptions? o = null) => T.Out(Sheet(body, decls), setup: Docs, options: o ?? V30);

    private static string? Code(string body, string decls = "", XsltCompilerOptions? o = null) => T.Code(Sheet(body, decls), setup: Docs, options: o ?? V30);

    private const string TwoSources =
        "<xsl:merge-source name='a' for-each-source=\"'a.xml'\" select='l/i'><xsl:merge-key select='xs:integer(@k)' data-type='number'/></xsl:merge-source>" +
        "<xsl:merge-source name='b' for-each-source=\"'b.xml'\" select='l/i'><xsl:merge-key select='xs:integer(@k)' data-type='number'/></xsl:merge-source>";

    [Fact]
    public void TwoInputs_AreMergedIntoGroupsOfEqualKeys() =>
        Assert.Equal("<r><g k=\"1\">a1</g><g k=\"2\">b2</g><g k=\"3\">a3b3</g><g k=\"5\">a5</g><g k=\"6\">b6</g></r>",
            Out("<xsl:merge>" + TwoSources + "<xsl:merge-action><g k='{current-merge-key()}'><xsl:value-of select='current-merge-group()' separator=''/></g></xsl:merge-action></xsl:merge>"));

    [Fact]
    public void CurrentMergeGroup_ByName()
    {
        Assert.Equal("<r>[a3|b3]</r>",
            Out("<xsl:merge>" + TwoSources + "<xsl:merge-action><xsl:if test='current-merge-key() = 3'>[<xsl:value-of select=\"current-merge-group('a'), '|', current-merge-group('b')\" separator=''/>]</xsl:if></xsl:merge-action></xsl:merge>"));
    }

    [Fact]
    public void ForEachItem_MakesOneInputPerItemAndEachMustBeSorted() =>
        Assert.Equal("<r>a1 b2 a3,b3 a5 b6 </r>",
            Out("<xsl:merge><xsl:merge-source for-each-item=\"'a.xml', 'b.xml'\" select='doc(resolve-uri(., static-base-uri()))/l/i'><xsl:merge-key select='xs:integer(@k)' data-type='number'/></xsl:merge-source>" +
                "<xsl:merge-action><xsl:value-of select='current-merge-group()' separator=','/><xsl:text> </xsl:text></xsl:merge-action></xsl:merge>"));

    [Fact]
    public void UnsortedInput_IsXTDE2220() =>
        Assert.Equal("XTDE2220", Code("<xsl:merge><xsl:merge-source for-each-source=\"'c.xml'\" select='l/i'><xsl:merge-key select='xs:integer(@k)' data-type='number'/></xsl:merge-source><xsl:merge-action/></xsl:merge>"));

    [Fact]
    public void SortBeforeMerge_SortsTheInputFirst() =>
        Assert.Equal("<r>c4 c9 </r>",
            Out("<xsl:merge><xsl:merge-source for-each-source=\"'c.xml'\" select='l/i' sort-before-merge='yes'><xsl:merge-key select='xs:integer(@k)' data-type='number'/></xsl:merge-source><xsl:merge-action><xsl:value-of select='current-merge-group()'/><xsl:text> </xsl:text></xsl:merge-action></xsl:merge>"));

    [Fact]
    public void IncomparableKeysWhileSortingBeforeTheMerge_AreXTTE2230() =>
        Assert.Equal("XTTE2230", Code("<xsl:merge><xsl:merge-source for-each-item=\"1, 'a', 2\" select='.' sort-before-merge='yes'><xsl:merge-key select='.'/></xsl:merge-source><xsl:merge-action/></xsl:merge>"));

    [Fact]
    public void DescendingOrder_IsHonoured() =>
        Assert.Equal("<r>9 4 </r>",
            Out("<xsl:merge><xsl:merge-source for-each-item=\"9, 4\" select='.'><xsl:merge-key select='.' order='descending' data-type='number'/></xsl:merge-source><xsl:merge-action><xsl:value-of select='current-merge-key()'/><xsl:text> </xsl:text></xsl:merge-action></xsl:merge>"));

    [Fact]
    public void MergeAction_HasTheFirstItemAsContextAndTheGroupNumberAsPosition() =>
        Assert.Equal("<r>1:a1 2:b2 3:a3 4:a5 5:b6 </r>",
            Out("<xsl:merge>" + TwoSources + "<xsl:merge-action><xsl:value-of select='position(), string(.)' separator=':'/><xsl:text> </xsl:text></xsl:merge-action></xsl:merge>"));

    [Fact]
    public void KeyCountMismatch_IsXTSE2200() =>
        Assert.Equal("XTSE2200", Code(
            "<xsl:merge><xsl:merge-source select='1'><xsl:merge-key select='.'/></xsl:merge-source><xsl:merge-source select='2'><xsl:merge-key select='.'/><xsl:merge-key select='.'/></xsl:merge-source><xsl:merge-action/></xsl:merge>"));

    [Fact]
    public void DifferentKeyAttributes_AreXTDE2210() =>
        Assert.Equal("XTDE2210", Code(
            "<xsl:merge><xsl:merge-source select='1'><xsl:merge-key select='.' order='ascending'/></xsl:merge-source><xsl:merge-source select='2'><xsl:merge-key select='.' order='descending'/></xsl:merge-source><xsl:merge-action/></xsl:merge>"));

    [Fact]
    public void BothForEachItemAndForEachSource_AreXTSE3195() =>
        Assert.Equal("XTSE3195", Code(
            "<xsl:merge><xsl:merge-source for-each-item='1' for-each-source=\"'a.xml'\" select='.'><xsl:merge-key select='.'/></xsl:merge-source><xsl:merge-action/></xsl:merge>"));

    [Fact]
    public void KeySelectWithContent_IsXTSE3200() =>
        Assert.Equal("XTSE3200", Code(
            "<xsl:merge><xsl:merge-source select='1'><xsl:merge-key select='.'>x</xsl:merge-key></xsl:merge-source><xsl:merge-action/></xsl:merge>"));

    [Fact]
    public void UnknownSourceName_IsXTDE3490() =>
        Assert.Equal("XTDE3490", Code("<xsl:merge>" + TwoSources + "<xsl:merge-action><xsl:sequence select=\"current-merge-group('zz')\"/></xsl:merge-action></xsl:merge>"));

    [Fact]
    public void MergeGroup_IsAbsentOutsideTheActionAndInCalledTemplates()
    {
        Assert.Equal("XTDE3480", Code("<xsl:sequence select='current-merge-group()'/>"));
        Assert.Equal("XTDE3510", Code("<xsl:sequence select='current-merge-key()'/>"));
        Assert.Equal("XTDE3480", Code("<xsl:merge>" + TwoSources + "<xsl:merge-action><xsl:call-template name='t'/></xsl:merge-action></xsl:merge>",
            "<xsl:template name='t'><xsl:sequence select='current-merge-group()'/></xsl:template>"));
        Assert.Equal("XTDE3480", Code("<xsl:merge>" + TwoSources + "<xsl:merge-action><xsl:sequence select='f:g()'/></xsl:merge-action></xsl:merge>",
            "<xsl:function name='f:g'><xsl:sequence select='current-merge-group()'/></xsl:function>"));
    }

    [Fact]
    public void MergeFunctionsInAPattern_AreStaticErrors()
    {
        Assert.Equal("XTSE3470", T.Code(Sheet("", "<xsl:template match='x[current-merge-group()]'/>"), options: V30));
        Assert.Equal("XTSE3500", T.Code(Sheet("", "<xsl:template match='x[current-merge-key()]'/>"), options: V30));
    }

    [Fact]
    public void UseAccumulators_AppliesToTheLoadedDocumentOnly()
    {
        string accs = "<xsl:accumulator name='n' initial-value='0'><xsl:accumulator-rule match='i' select='$value + 1'/></xsl:accumulator>";
        string source(string ua) =>
            $"<xsl:merge><xsl:merge-source for-each-source=\"'a.xml'\" select='l/i' {ua}><xsl:merge-key select='xs:integer(@k)'/></xsl:merge-source><xsl:merge-action><xsl:value-of select=\"accumulator-after('n')\"/></xsl:merge-action></xsl:merge>";
        Assert.Equal("<r>123</r>", Out(source("use-accumulators='n'"), accs));
        Assert.Equal("XTDE3362", Code(source(""), accs));
    }

    [Fact]
    public void Merge_IsUnknownInXslt20Mode() =>
        Assert.Equal("XTSE0010", T.Code(Sheet("<xsl:merge><xsl:merge-source select='1'><xsl:merge-key select='.'/></xsl:merge-source><xsl:merge-action/></xsl:merge>").Replace("version=\"3.0\"", "version=\"2.0\""), options: V20));
}
