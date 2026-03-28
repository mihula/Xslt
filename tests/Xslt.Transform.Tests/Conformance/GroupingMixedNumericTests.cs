namespace Xslt.Transform.Tests.Conformance;

/// <summary>Erratum E25: grouping by values that compare equal across xs:float, xs:decimal and xs:double is not transitive.</summary>
public class GroupingMixedNumericTests
{
    private static string Groups(string select) => T.Out(T.Sheet(
        "<xsl:template match=\"/\" xmlns:xs=\"http://www.w3.org/2001/XMLSchema\">" +
        "<xsl:variable name=\"g\" as=\"element()*\"><xsl:for-each-group select=\"" + select + "\" group-by=\".\"><g/></xsl:for-each-group></xsl:variable>" +
        "<xsl:value-of select=\"count($g)\"/></xsl:template>"));

    private const string D = "xs:decimal('1.0000000000100000000001')";
    private const string F = "xs:float('1.0')";
    private const string X = "xs:double('1.00000000001')";

    [Fact] public void FloatThenDecimalThenDouble() => Assert.Equal("2", Groups($"{F}, {D}, {X}"));
    [Fact] public void DoubleThenFloatThenDecimal() => Assert.Equal("2", Groups($"{X}, {F}, {D}, {X}"));
    [Fact] public void DecimalFirstJoinsTheFloatAndTheDouble() => Assert.Equal("1", Groups($"{D}, {F}, {D}, {X}"));
    [Fact] public void IntegersAndDoublesStillGroupByValue() => Assert.Equal("2", Groups("1, 1.0e0, xs:float('1'), 2, 2.0"));
}
