using System.Xml.Linq;
using Qt3Runner;
using Xslt.XPath.Evaluation;

namespace Xslt.XPath.Tests.Qt3;

public class Qt3RunnerTests
{
    private const string SetXml = """
        <test-set xmlns="http://www.w3.org/2010/09/qt-fots-catalog" name="my-set">
          <dependency type="spec" value="XP20+ XQ10+"/>
          <environment name="ns"><namespace prefix="p" uri="urn:p"/></environment>
          <test-case name="t-pass"><description>d</description><environment ref="ns"/>
            <test>1 + 1</test><result><all-of><assert-eq>2</assert-eq><assert-type>xs:integer</assert-type></all-of></result></test-case>
          <test-case name="t-xq"><dependency type="spec" value="XQ10+"/><test>1</test><result><assert-eq>1</assert-eq></result></test-case>
          <test-case name="t-feature"><dependency type="feature" value="higherOrderFunctions"/><test>1</test><result><assert-eq>1</assert-eq></result></test-case>
          <test-case name="t-nofeature"><dependency type="feature" value="staticTyping" satisfied="false"/><test>1</test><result><assert-eq>1</assert-eq></result></test-case>
          <test-case name="t-error"><test>1 div 0</test><result><error code="FOAR0001"/></result></test-case>
          <test-case name="t-prolog"><test>declare variable $x := 1; $x</test><result><assert-eq>1</assert-eq></result></test-case>
          <test-case name="t-wrong"><test>1 + 1</test><result><assert-eq>3</assert-eq></result></test-case>
        </test-set>
        """;

    private static TestSet LoadSet() => Catalog.ParseSet(XDocument.Parse(SetXml), Path.Combine(Path.GetTempPath(), "my-set.xml"));

    [Theory]
    [InlineData("XP20+", true)]
    [InlineData("XP20 XQ10+", true)]
    [InlineData("XP20+ XQ10+", true)]
    [InlineData("XP10+", true)]
    [InlineData("XP30+", false)]
    [InlineData("XP30+ XQ30+", false)]
    [InlineData("XQ10+", false)]
    [InlineData("XP31", false)]
    public void SpecDependency(string value, bool expected) =>
        Assert.Equal(expected, new SupportTable().IsSupported(new Dependency("spec", value)));

    [Theory]
    // value, supported at 20, at 30, at 31
    [InlineData("XP20", true, false, false)]
    [InlineData("XP20+", true, true, true)]
    [InlineData("XP20+ XQ10+", true, true, true)]
    [InlineData("XP30", false, true, false)]
    [InlineData("XP30+", false, true, true)]
    [InlineData("XP30+ XQ30+", false, true, true)]
    [InlineData("XP31", false, false, true)]
    [InlineData("XP31+ XQ31+ XT30+", false, false, true)]
    [InlineData("XQ31+ XP31+", false, false, true)]
    [InlineData("XQ10+", false, false, false)]
    [InlineData("XQ30+ XT30+", false, false, false)]
    public void SpecDependencyPerXPathLevel(string value, bool at20, bool at30, bool at31)
    {
        var d = new Dependency("spec", value);
        Assert.Equal(at20, new SupportTable { LanguageVersion = XPathLanguageVersion.XPath20 }.IsSupported(d));
        Assert.Equal(at30, new SupportTable { LanguageVersion = XPathLanguageVersion.XPath30 }.IsSupported(d));
        Assert.Equal(at31, new SupportTable { LanguageVersion = XPathLanguageVersion.XPath31 }.IsSupported(d));
    }

    [Fact]
    public void LanguageVersionDefaultsToTheFrozen20Gate() =>
        Assert.Equal(XPathLanguageVersion.XPath20, new SupportTable().LanguageVersion);

    [Theory]
    [InlineData("20", XPathLanguageVersion.XPath20, "qt3-results")]
    [InlineData("30", XPathLanguageVersion.XPath30, "qt3-results-30")]
    [InlineData("31", XPathLanguageVersion.XPath31, "qt3-results-31")]
    public void XpathOptionSelectsTheLevelAndItsResultsDirectory(string arg, XPathLanguageVersion expected, string outDir)
    {
        var o = CliOptions.Parse(["--xpath", arg]);
        Assert.Equal(expected, o.LanguageVersion);
        Assert.Equal(outDir, o.Out);
        Assert.Equal("custom", CliOptions.Parse(["--xpath", arg, "--out", "custom"]).Out);
        Assert.Equal("custom", CliOptions.Parse(["--out", "custom", "--xpath", arg]).Out);
    }

    [Fact]
    public void XpathOptionRejectsOtherLevels()
    {
        Assert.Throws<ArgumentException>(() => CliOptions.Parse(["--xpath", "10"]));
        Assert.Equal(XPathLanguageVersion.XPath20, CliOptions.Parse([]).LanguageVersion);
    }

    [Fact]
    public void ExecutorCompilesUnderTheRunLevel()
    {
        const string xml = """
            <test-set xmlns="http://www.w3.org/2010/09/qt-fots-catalog" name="lv">
              <test-case name="concat"><dependency type="spec" value="XP30+"/><test>'a' || 'b'</test><result><assert-eq>"ab"</assert-eq></result></test-case>
              <test-case name="legacy"><test>1 + 1</test><result><assert-eq>2</assert-eq></result></test-case>
            </test-set>
            """;
        var set = Catalog.ParseSet(XDocument.Parse(xml), Path.Combine(Path.GetTempPath(), "lv.xml"));
        Status Run(XPathLanguageVersion v, string n) =>
            new TestExecutor(new Catalog(), new SupportTable { LanguageVersion = v }, 5000).Run(set, set.Cases.Single(c => c.Name == n)).Status;
        Assert.Equal(Status.Skip, Run(XPathLanguageVersion.XPath20, "concat"));
        Assert.Equal(Status.Pass, Run(XPathLanguageVersion.XPath30, "concat"));
        Assert.Equal(Status.Pass, Run(XPathLanguageVersion.XPath31, "concat"));
        Assert.Equal(Status.Pass, Run(XPathLanguageVersion.XPath31, "legacy"));
    }

    [Fact]
    public void UnlandedPackageSetsAreSkippedAtLevels30And31Only()
    {
        const string xml = """
            <test-set xmlns="http://www.w3.org/2010/09/qt-fots-catalog" name="fn-transform">
              <test-case name="m"><dependency type="spec" value="XP31+"/><test>1</test><result><assert-eq>1</assert-eq></result></test-case>
            </test-set>
            """;
        var set = Catalog.ParseSet(XDocument.Parse(xml), Path.Combine(Path.GetTempPath(), "fn-transform.xml"));
        var tc = set.Cases.Single();
        // the table is empty once every package has landed; the mechanism is exercised with a row added here
        SupportTable Table(XPathLanguageVersion v, bool include = false)
        {
            var t = new SupportTable { LanguageVersion = v, IncludeUnlanded = include };
            t.Unsupported.Add(new UnsupportedSets("X9", "test row", "fn-transform"));
            return t;
        }
        Assert.Equal("dep:spec=XP31+", Applicability.SkipReason(set, tc, Table(XPathLanguageVersion.XPath20)));
        Assert.StartsWith("unsupported:X9", Applicability.SkipReason(set, tc, Table(XPathLanguageVersion.XPath31)));
        Assert.Null(Applicability.SkipReason(set, tc, Table(XPathLanguageVersion.XPath31, true)));
        var landed = Table(XPathLanguageVersion.XPath31);
        landed.Unsupported.RemoveAll(u => u.Package == "X9");
        Assert.Null(Applicability.SkipReason(set, tc, landed));
        Assert.True(CliOptions.Parse(["--xpath", "31", "--include-unlanded"]).IncludeUnlanded);
    }

    [Fact]
    public void SatisfiedFalseInvertsSemantics()
    {
        var t = new SupportTable();
        Assert.False(t.IsSupported(new Dependency("feature", "staticTyping")));
        Assert.True(t.IsSupported(new Dependency("feature", "staticTyping", false)));
        Assert.True(t.IsSupported(new Dependency("xml-version", "1.0")));
        Assert.False(t.IsSupported(new Dependency("xml-version", "1.1")));
        Assert.True(t.IsSupported(new Dependency("xml-version", "1.0:5+ 1.1")));
        Assert.False(t.IsSupported(new Dependency("language", "de")));
        Assert.False(t.IsSupported(new Dependency("unknown-type", "x")));
    }

    [Fact]
    public void SkipReasonsAreReported()
    {
        var set = LoadSet();
        var table = new SupportTable();
        string? Reason(string name) => Applicability.SkipReason(set, set.Cases.Single(c => c.Name == name), table);
        Assert.Null(Reason("t-pass"));
        Assert.Equal("dep:spec=XQ10+", Reason("t-xq"));
        Assert.Equal("dep:feature=higherOrderFunctions", Reason("t-feature"));
        Assert.Null(Reason("t-nofeature"));
        Assert.Equal("xquery-prolog", Reason("t-prolog"));
    }

    [Fact]
    public void AssertionTreeIsParsed()
    {
        var tc = LoadSet().Cases.Single(c => c.Name == "t-pass");
        Assert.Equal("all-of", tc.Result!.Kind);
        Assert.Equal(["assert-eq", "assert-type"], tc.Result.Children.Select(c => c.Kind));
        Assert.Equal("2", tc.Result.Children[0].Text);
        Assert.Equal("ns", tc.EnvRef);
        var err = LoadSet().Cases.Single(c => c.Name == "t-error").Result!;
        Assert.Equal("FOAR0001", err.Attr("code"));
    }

    [Fact]
    public void ExecutorPassesFailsAndSkips()
    {
        var set = LoadSet();
        var ex = new TestExecutor(new Catalog(), new SupportTable(), 5000);
        Status Run(string n) => ex.Run(set, set.Cases.Single(c => c.Name == n)).Status;
        Assert.Equal(Status.Pass, Run("t-pass"));
        Assert.Equal(Status.Fail, Run("t-wrong"));
        Assert.Equal(Status.Skip, Run("t-xq"));
        Assert.Equal(Status.Pass, Run("t-error"));
    }

    [Fact]
    public void AssertXmlCanonicalizationIgnoresAttributeOrderAndPrefixes()
    {
        var doc = Xslt.XPath.Xdm.Nodes.XdmTreeBuilder.Parse("<a xmlns:p='urn:p' y='2' x='1'><p:b/></a>");
        var sb = new System.Text.StringBuilder();
        AssertionEvaluator.Canon(doc.Root, sb);
        Assert.Equal("<a x=\"1\" y=\"2\"><{urn:p}b></{urn:p}b></a>", sb.ToString());
    }

    [Fact]
    public void GlobMatchesNames()
    {
        Assert.Matches(Program.Glob("fn-*"), "fn-abs");
        Assert.DoesNotMatch(Program.Glob("fn-*"), "op-abs");
    }
}
