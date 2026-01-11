using System.Xml.Linq;
using Qt3Runner;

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
