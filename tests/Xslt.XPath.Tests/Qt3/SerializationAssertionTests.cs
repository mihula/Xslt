using System.Xml.Linq;
using Qt3Runner;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Serialization31;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Tests.Qt3;

/// <summary>Package XQ0: serialization-matches, assert-serialization and assert-serialization-error in the QT3 runner, plus the XQuery level.</summary>
public class SerializationAssertionTests
{
    private static readonly XNamespace Ns = "http://www.w3.org/2010/09/qt-fots-catalog";

    private static AssertOutcome Check(string assertionXml, string xpath, SerializationParameters? p = null, string? errorCode = null)
    {
        var a = Assertion.Parse(XElement.Parse(assertionXml), "");
        var sc = StaticContext.CreateBuilder().LanguageVersion(XPathLanguageVersion.XPath31).Build();
        var actual = errorCode != null
            ? new ActualResult { ErrorCode = errorCode }
            : new ActualResult { Sequence = XPathExpression.Compile(xpath, sc).Evaluate(new DynamicContext()), SerializationParameters = p };
        return new AssertionEvaluator(sc, new DynamicContext(), new HashSet<QName>()).Evaluate(a, actual);
    }

    private const string Attr = "map { 'a': 1 }";   // a function item cannot be serialized by the xml method (SENR0001)

    [Fact]
    public void SerializationMatchesUsesTheRegexOverTheSerializedResult()
    {
        Assert.Equal(Verdict.Pass, Check("<serialization-matches>^1 2 3$</serialization-matches>", "(1, 2, 3)").Verdict);
        Assert.Equal(Verdict.Fail, Check("<serialization-matches>^1 2 4$</serialization-matches>", "(1, 2, 3)").Verdict);
    }

    [Fact]
    public void SerializationMatchesHonoursFlags()
    {
        Assert.Equal(Verdict.Fail, Check("<serialization-matches>HELLO</serialization-matches>", "'hello'").Verdict);
        Assert.Equal(Verdict.Pass, Check("<serialization-matches flags=\"i\">HELLO</serialization-matches>", "'hello'").Verdict);
    }

    [Fact]
    public void SerializationMatchesUsesDeclaredParameters()
    {
        var json = new SerializationParameters { Method = "json" };
        Assert.Equal(Verdict.Pass, Check("<serialization-matches>^\\{\"a\":1\\}$</serialization-matches>", "map { 'a': 1 }", json).Verdict);
    }

    [Fact]
    public void AssertSerializationComparesTextWithOptionalNormalization()
    {
        Assert.Equal(Verdict.Pass, Check("<assert-serialization>1 2</assert-serialization>", "(1, 2)").Verdict);
        Assert.Equal(Verdict.Fail, Check("<assert-serialization>1  2</assert-serialization>", "(1, 2)").Verdict);
        Assert.Equal(Verdict.Pass, Check("<assert-serialization normalize-space=\"true\">1  2 </assert-serialization>", "(1, 2)").Verdict);
    }

    [Fact]
    public void AssertSerializationErrorExpectsTheSerializerToRaiseTheCode()
    {
                Assert.Equal(Verdict.Pass, Check("<assert-serialization-error code=\"SENR0001\"/>", Attr).Verdict);
        Assert.Equal(Verdict.Fail, Check("<assert-serialization-error code=\"SENR0001\"/>", "1").Verdict);
        Assert.Equal(Verdict.Fail, Check("<assert-serialization-error code=\"SEPM0016\"/>", Attr).Verdict);
    }

    [Fact]
    public void AssertSerializationErrorAcceptsAQueryErrorWithTheSameCode()
    {
        Assert.Equal(Verdict.Pass, Check("<assert-serialization-error code=\"SEPM0016\"/>", "", errorCode: "SEPM0016").Verdict);
        Assert.Equal(Verdict.Fail, Check("<assert-serialization-error code=\"SEPM0016\"/>", "", errorCode: "XPST0003").Verdict);
    }

    [Fact]
    public void SerializationMatchesOnAQueryErrorFails() =>
        Assert.Equal(Verdict.Fail, Check("<serialization-matches>x</serialization-matches>", "", errorCode: "XPST0003").Verdict);

    // ------------------------------------------------------------------ the XQuery level

    [Fact]
    public void XqueryOptionSelectsLevelResultsDirectoryAndBaseline()
    {
        var o = CliOptions.Parse(["--xquery", "31"]);
        Assert.Equal(XPathLanguageVersion.XQuery31, o.LanguageVersion);
        Assert.Equal("qt3-results-xq31", o.Out);
        Assert.Equal("xq31", Program.LevelName(o.LanguageVersion));
        Assert.Equal("31", Program.LevelName(XPathLanguageVersion.XPath31));
        Assert.Throws<ArgumentException>(() => CliOptions.Parse(["--xquery", "30"]));
        Assert.Equal("xquery", CliOptions.Parse(["--xquery", "31", "--engine", "xquery"]).Engine);
    }

    [Theory]
    [InlineData("XQ10+", true)]
    [InlineData("XQ31", true)]
    [InlineData("XQ10", false)]
    [InlineData("XP20+ XQ10+", true)]
    [InlineData("XP20", false)]
    [InlineData("XQ30+ XT30+", true)]
    public void XQuerySpecAlternativesCountAtTheXQueryLevel(string value, bool expected) =>
        Assert.Equal(expected, new SupportTable { LanguageVersion = XPathLanguageVersion.XQuery31 }.IsSupported(new Dependency("spec", value)));

    [Fact]
    public void XQueryLevelSupportsModuleFeaturesAndDropsPrologSkips()
    {
        var t = new SupportTable { LanguageVersion = XPathLanguageVersion.XQuery31 };
        Assert.True(t.XQueryLevel);
        Assert.True(t.IsSupported(new Dependency("feature", "moduleImport")));
        Assert.False(new SupportTable { LanguageVersion = XPathLanguageVersion.XPath31 }.IsSupported(new Dependency("feature", "moduleImport")));
        var set = Catalog.ParseSet(XDocument.Parse("""
            <test-set xmlns="http://www.w3.org/2010/09/qt-fots-catalog" name="s">
              <test-case name="p"><dependency type="spec" value="XQ10+"/><test>declare variable $x := 1; $x</test><result><assert-eq>1</assert-eq></result></test-case>
              <test-case name="m"><dependency type="spec" value="XQ10+"/><module uri="urn:m" file="m.xq"/><test>1</test><result><assert-eq>1</assert-eq></result></test-case>
            </test-set>
            """), Path.Combine(Path.GetTempPath(), "s.xml"));
        Assert.Null(Applicability.SkipReason(set, set.Cases[0], t));
        Assert.Null(Applicability.SkipReason(set, set.Cases[1], t));
        Assert.NotNull(Applicability.SkipReason(set, set.Cases[0], new SupportTable { LanguageVersion = XPathLanguageVersion.XPath31 }));
        Assert.Single(set.Cases[1].Modules);
        Assert.Equal("urn:m", set.Cases[1].Modules[0].Uri);
    }

    [Theory]
    [InlineData("declare variable $x := 1; $x", true)]
    [InlineData("  (: c (: nested :) :) <a/>", true)]
    [InlineData("typeswitch (1) case xs:integer return 1 default return 2", true)]
    [InlineData("element a { 1 }", true)]
    [InlineData("1 + 1", false)]
    [InlineData("element", false)]
    [InlineData("text()", false)]
    [InlineData("for $x in 1 return $x", false)]
    public void FirstTokenHeuristicForAccidentalPasses(string text, bool expected) =>
        Assert.Equal(expected, XQueryLevel.FirstTokenUnknownToXPath(text));

    [Fact]
    public void ClassificationBuckets()
    {
        var t = new SupportTable { LanguageVersion = XPathLanguageVersion.XQuery31 };
        var set = Catalog.ParseSet(XDocument.Parse("""
            <test-set xmlns="http://www.w3.org/2010/09/qt-fots-catalog" name="s">
              <test-case name="shared"><dependency type="spec" value="XP20+ XQ10+"/><test>1</test><result><assert-eq>1</assert-eq></result></test-case>
              <test-case name="only"><dependency type="spec" value="XQ10+"/><test>1</test><result><assert-eq>1</assert-eq></result></test-case>
              <test-case name="acc"><dependency type="spec" value="XQ10+"/><test>declare foo;</test><result><error code="XPST0003"/></result></test-case>
              <test-case name="ser"><dependency type="spec" value="XQ10+"/><test>1</test><result><serialization-matches>1</serialization-matches></result></test-case>
            </test-set>
            """), Path.Combine(Path.GetTempPath(), "s.xml"));
        TestResult R(string n, Status st) => new("s", n, st);
        string B(int i, Status st = Status.Pass) => XQueryLevel.Classify(set, set.Cases[i], t, R(set.Cases[i].Name, st));
        Assert.Equal("R", B(0));
        Assert.Equal("Q", B(1));
        Assert.Equal("Q-accidental", B(2));
        Assert.Equal("Q", B(2, Status.Fail));
        Assert.Equal("S", B(3));
        Assert.Equal("X", B(1, Status.Skip));
    }
}
