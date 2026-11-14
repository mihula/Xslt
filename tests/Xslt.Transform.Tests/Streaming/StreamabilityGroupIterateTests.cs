using Xslt.Transform.Streaming.Analysis;
using Xunit;

namespace Xslt.Transform.Tests.Streaming;

/// <summary>
/// P6.3-C1: the instruction rules of xsl:for-each-group, xsl:fork, xsl:iterate (break, next-iteration, on-completion), xsl:map/map-entry and xsl:try
/// (19.8.4), end to end. Each rejected stylesheet models the bucket H test named in its comment; the accepted ones guard against false rejections.
/// </summary>
public class StreamabilityGroupIterateTests
{
    private const string Head = "<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"http://www.w3.org/1999/XSL/Transform\" xmlns:xs=\"http://www.w3.org/2001/XMLSchema\">";

    private static readonly XsltCompilerOptions On = new() { ProcessorVersion = XsltProcessorVersion.Xslt30, EnableStreamabilityAnalysis = true };

    private static string Sheet(string body) => Head + "<xsl:mode streamable=\"yes\"/>" + "<xsl:template match=\"root\">" + body + "</xsl:template></xsl:stylesheet>";

    private static void Accepts(string sheet) => Assert.NotNull(T.Compile(sheet, On));

    private static void Rejects(string sheet, string rule)
    {
        var e = Assert.ThrowsAny<XsltStaticException>(() => T.Compile(sheet, On));
        Assert.Equal("XTSE3430", e.ErrorCode);
        Assert.Contains(rule + ":", e.Message);
    }

    // ---- for-each-group

    [Fact]
    public void Group_AdjacentWithAttributeKey_IsAccepted() =>
        Accepts(Sheet("<xsl:for-each-group select='item' group-adjacent='@k'><g><xsl:value-of select='count(current-group())'/></g></xsl:for-each-group>"));

    [Fact]
    public void Group_TwoUsesOfCurrentGroup_AreRejected() =>   // si-group-017
        Rejects(Sheet("<xsl:for-each-group select='item' group-adjacent='@k'><xsl:sequence select='count(current-group()), current-group()'/></xsl:for-each-group>"), "");

    [Fact]
    public void Group_ByOutsideFork_IsRejected() =>
        Rejects(Sheet("<xsl:for-each-group select='item' group-by='@k'><g/></xsl:for-each-group>"), "si-for-each-group");

    [Fact]
    public void Group_KeyNotMotionless_IsRejected() =>   // si-fork-957, si-group-901
        Rejects(Sheet("<xsl:for-each-group select='item' group-adjacent='price'><g/></xsl:for-each-group>"), "si-for-each-group");

    [Fact]
    public void Group_NonMotionlessStartingPattern_IsRejected() =>   // si-group-030
        Rejects(Sheet("<xsl:for-each-group select='item' group-starting-with=\"item[foo = 'a']\"><g/></xsl:for-each-group>"), "st-pattern");

    [Fact]
    public void Group_SortOutsideFork_IsRejected() =>
        Rejects(Sheet("<xsl:for-each-group select='item' group-adjacent='@k'><xsl:sort select='@k'/><g/></xsl:for-each-group>"), "si-for-each-group");

    [Fact]
    public void ForkGroup_SortKeyUsingPosition_IsRejected() =>   // si-fork-953
        Rejects(Sheet("<xsl:fork><xsl:for-each-group select='item' group-by='@k'><xsl:sort select='position()'/><g/></xsl:for-each-group></xsl:fork>"), "si-for-each-group");

    [Fact]
    public void ForkGroup_SortKeyUsingLast_IsRejected() =>
        Rejects(Sheet("<xsl:fork><xsl:for-each-group select='item' group-by='@k'><xsl:sort select='last() - 1'/><g/></xsl:for-each-group></xsl:fork>"), "si-for-each-group");

    [Fact]
    public void ForkGroup_SortKeyWithoutPosition_IsAccepted() =>
        Accepts(Sheet("<xsl:fork><xsl:for-each-group select='item' group-by='@k'><xsl:sort select='current-grouping-key()'/><g/></xsl:for-each-group></xsl:fork>"));

    [Fact]
    public void ForkGroup_SortKeyPositionInNestedPredicate_IsAccepted() =>   // the predicate has a focus of its own
        Accepts(Sheet("<xsl:fork><xsl:for-each-group select='item' group-by='@k'><xsl:sort select='(1 to 3)[position() = 2]'/><g/></xsl:for-each-group></xsl:fork>"));

    [Fact]
    public void Group_OverGroundedSelect_IsAccepted() =>
        Accepts(Sheet("<xsl:for-each-group select='(1,2,3)' group-by='. mod 2'><xsl:sort select='current-grouping-key()'/><g><xsl:for-each select='current-group()'><xsl:value-of select='.'/></xsl:for-each></g></xsl:for-each-group>"));

    [Fact]
    public void CurrentGroup_InsideNestedFocus_IsRejected() =>   // si-group-031 (xsl:copy select), si-fork-956 (xsl:for-each)
        Rejects(Sheet("<xsl:for-each-group select='item' group-adjacent='@k'><xsl:for-each select='1 to 2'><xsl:copy-of select='current-group()'/></xsl:for-each></xsl:for-each-group>"), "sf-current-group");

    [Fact]
    public void CurrentGroup_AsSelectOfNestedForEach_IsAccepted() =>
        Accepts(Sheet("<xsl:for-each-group select='item' group-adjacent='@k'><xsl:for-each select='current-group()'><xsl:value-of select='@a'/></xsl:for-each></xsl:for-each-group>"));

    [Fact]
    public void CurrentGroup_OutsideAnyGroup_IsRejected() =>   // si-fork-116
        Rejects(Sheet("<h size='{count(current-group())}'/>"), "sf-current-group");

    // ---- fork

    [Fact]
    public void Fork_OfGroundedBranches_IsAccepted() =>
        Accepts(Sheet("<xsl:fork><xsl:sequence select='count(item)'/><xsl:sequence select='copy-of(item)'/></xsl:fork>"));

    [Fact]
    public void Fork_BranchReturningStreamedNodes_IsRejected() =>   // si-fork-901
        Rejects(Sheet("<xsl:fork><xsl:sequence select='item'/><xsl:sequence select='count(x)'/></xsl:fork>"), "si-fork");

    [Fact]
    public void Fork_BranchWithTwoConsumingOperands_IsRejected() =>   // si-fork-902
        Rejects(Sheet("<xsl:fork><xsl:sequence select='string(a)'/><xsl:sequence select='a || b'/></xsl:fork>"), "");

    [Fact]
    public void Fork_OfGroup_AllowsGroupBy() =>
        Accepts(Sheet("<xsl:fork><xsl:for-each-group select='item' group-by='@k'><g key='{current-grouping-key()}' n='{count(current-group())}'/></xsl:for-each-group></xsl:fork>"));

    [Fact]
    public void Fork_OfGroup_KeyNotMotionless_IsRejected() =>
        Rejects(Sheet("<xsl:fork><xsl:for-each-group select='item' group-by='price'><g/></xsl:for-each-group></xsl:fork>"), "si-for-each-group");

    // ---- iterate

    [Fact]
    public void Iterate_WithGroundedParams_IsAccepted() =>
        Accepts(Sheet("<xsl:iterate select='item'><xsl:param name='n' select='0'/><xsl:on-completion><xsl:value-of select='$n'/></xsl:on-completion><xsl:next-iteration><xsl:with-param name='n' select='$n + 1'/></xsl:next-iteration></xsl:iterate>"));

    [Fact]
    public void Iterate_MultipleDownwardSelections_AreRejected() =>   // si-iterate-905
        Rejects(Sheet("<xsl:iterate select='*'><in><xsl:value-of select='count(*) + count(*/*)'/></in></xsl:iterate>"), "");

    [Fact]
    public void Iterate_NextIterationWithStreamedNode_IsRejected() =>   // si-iterate-035
        Rejects(Sheet("<xsl:iterate select='item'><xsl:param name='p' as='element(item)*'/><xsl:next-iteration><xsl:with-param name='p' select='.'/></xsl:next-iteration></xsl:iterate>"), "si-next-iteration");

    [Fact]
    public void Iterate_ParamInitializerNotMotionless_IsRejected() =>
        Rejects(Sheet("<xsl:iterate select='item'><xsl:param name='p' select='count(x)'/><xsl:next-iteration><xsl:with-param name='p' select='1'/></xsl:next-iteration></xsl:iterate>"), "si-iterate");

    [Fact]
    public void Iterate_ResultReturningStreamedNodes_IsNotGrounded() =>   // si-iterate-907
        Rejects(Sheet("<xsl:iterate select='item'><xsl:sequence select='.'/></xsl:iterate>"), "st-template");

    // ---- map, try, where-populated

    [Fact]
    public void MapEntries_EachMayConsume_AreAccepted() =>
        Accepts(Sheet("<xsl:variable name='m' as='map(*)'><xsl:map><xsl:map-entry key=\"'a'\" select='string(a)'/><xsl:map-entry key=\"'b'\" select='string(b)'/></xsl:map></xsl:variable><xsl:sequence select='1'/>"));

    [Fact]
    public void MapEntry_WithStreamedValue_IsRejected() =>   // si-map-901
        Rejects(Sheet("<xsl:variable name='m' as='map(*)'><xsl:map><xsl:map-entry key=\"'a'\" select='a'/></xsl:map></xsl:variable><xsl:sequence select='1'/>"), "si-map-entry");

    [Fact]
    public void MapEntry_KeyAndValueConsuming_IsRejected() =>   // si-map-902
        Rejects(Sheet("<xsl:variable name='m' as='map(*)'><xsl:map><xsl:map-entry key='string(a)' select='string(b)'/></xsl:map></xsl:variable><xsl:sequence select='1'/>"), "si-map-entry");

    [Fact]
    public void Map_WithEntriesUnderXslIf_ConsumingEntries_AreRejected() =>   // si-map-903
        Rejects(Sheet("<xsl:variable name='m' as='map(*)'><xsl:map><xsl:map-entry key=\"'a'\" select='string(a)'/><xsl:if test='true()'><xsl:map-entry key=\"'b'\" select='string(b)'/></xsl:if></xsl:map></xsl:variable><xsl:sequence select='1'/>"), "");

    [Fact]
    public void Try_WithCatchOfMotionlessContent_IsAccepted() =>
        Accepts(Sheet("<xsl:try><xsl:value-of select='count(item)'/><xsl:catch><xsl:value-of select='$err:code' xmlns:err='http://www.w3.org/2005/xqt-errors'/></xsl:catch></xsl:try>"));

    [Fact]
    public void WherePopulated_FollowsItsContent() =>
        Accepts(Sheet("<xsl:where-populated><out><xsl:value-of select='count(item)'/></out></xsl:where-populated>"));
}
