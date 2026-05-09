using System.Xml.Linq;
using Xslt.XPath.Xdm;
using XsltRunner;

namespace XsltRunner.Tests;

public class CatalogTests
{
    private const string SetXml = """
        <test-set xmlns="http://www.w3.org/2012/10/xslt-test-catalog" xmlns:ex="urn:ex" name="my-set">
          <dependencies><spec value="XSLT20+"/><feature value="serialization"/></dependencies>
          <environment name="env1">
            <source role="." file="doc.xml"/>
            <source file="other.xml" uri="other.xml"/>
            <param name="ex:p" select="42" static="yes"/>
            <resource file="r.txt" uri="r.txt"/>
          </environment>
          <test-case name="t1">
            <description>d</description>
            <environment ref="env1"/>
            <dependencies><feature value="schema_aware" satisfied="false"/></dependencies>
            <test>
              <stylesheet file="t1.xsl"/>
              <param name="x" select="'v'"/>
              <initial-template name="ex:main"><param name="tp" select="1" tunnel="yes"/></initial-template>
              <output serialize="yes"/>
            </test>
            <result><all-of><assert-xml><![CDATA[<a/>]]></assert-xml><error code="X"/></all-of></result>
          </test-case>
          <test-case name="t2">
            <description>d</description>
            <environment><source role="." file="x.xml" validation="strict"/></environment>
            <test><stylesheet file="t2.xsl" role="principal"/><initial-mode name="#default" select="/a"/></test>
            <result><assert>true()</assert></result>
          </test-case>
        </test-set>
        """;

    private static TestSet Load() => Catalog.ParseSet(XDocument.Parse(SetXml), Path.Combine(Path.GetTempPath(), "my-set.xml"));

    [Fact]
    public void ParsesSetAndCaseDependencies()
    {
        var set = Load();
        var tc = set.Cases[0];
        var merged = Applicability.Merge(set, tc).ToList();
        Assert.Equal(3, merged.Count);
        Assert.Equal(Bucket.A, Applicability.Classify(merged).Bucket);
        Assert.False(tc.Dependencies[0].Satisfied);
    }

    [Fact]
    public void ParsesEnvironmentAndTest()
    {
        var set = Load();
        var env = set.Environments["env1"];
        Assert.Equal(2, env.Sources.Count);
        Assert.Equal(".", env.Sources[0].Role);
        Assert.Equal("other.xml", env.Sources[1].Uri);
        Assert.True(env.Params[0].Static);
        Assert.Equal(new QName("urn:ex", "p"), env.Params[0].Name);
        Assert.Single(env.Resources);

        var tc = set.Cases[0];
        Assert.Equal("env1", tc.EnvRef);
        Assert.Equal("t1.xsl", tc.Stylesheets[0].File);
        Assert.Equal(new QName("urn:ex", "main"), tc.InitialTemplate!.Name);
        Assert.True(tc.InitialTemplate.Params[0].Tunnel);
        Assert.True(tc.Output!.Serialize);
        Assert.Equal("all-of", tc.Result!.Kind);
        Assert.Equal(2, tc.Result.Children.Count);

        var t2 = set.Cases[1];
        Assert.Equal("strict", t2.InlineEnv!.Sources[0].Validation);
        Assert.Equal("#default", t2.InitialMode!.Name.Local);
        Assert.Equal("/a", t2.InitialMode.Select);
    }

    [Fact]
    public void ResolveQName_Forms()
    {
        var ns = new Dictionary<string, string> { ["p"] = "urn:p" };
        Assert.Equal(new QName("urn:p", "x"), Catalog.ResolveQName("p:x", ns));
        Assert.Equal(new QName("", "x"), Catalog.ResolveQName("x", ns));
        Assert.Equal(new QName("urn:q", "x"), Catalog.ResolveQName("Q{urn:q}x", ns));
        Assert.Equal(new QName(Catalog.XsltNs, "initial-template"), Catalog.ResolveQName("xsl:initial-template", ns));
    }

    [Fact]
    public void SetRef_DirIsDerivedFromFilePath() =>
        Assert.Equal("misc/unicode-90", new SetRef("unicode-90", "tests/misc/unicode-90/_unicode-90-test-set.xml").Dir);

    [Fact]
    public void SetFilter_MatchesNameDirAndFile()
    {
        var s = new SetRef("unicode-90", "tests/misc/unicode-90/_unicode-90-test-set.xml");
        Assert.True(Program.SetMatches(Program.Glob("unicode-*"), s));
        Assert.True(Program.SetMatches(Program.Glob("misc/*"), s));
        Assert.True(Program.SetMatches(Program.Glob("tests/misc/*"), s));
        Assert.False(Program.SetMatches(Program.Glob("insn/*"), s));
        Assert.True(Program.IsHeavy(s));
        Assert.True(Program.IsHeavy(new SetRef("regex-syntax-xslt20", "tests/misc/regex-syntax-xslt20/_x.xml")));
        Assert.False(Program.IsHeavy(new SetRef("regex", "tests/misc/regex/_x.xml")));
    }

    [Fact]
    public void HeavyOptions_ParseTimeoutAndParallelism()
    {
        var o = CliOptions.Parse(["--heavy-timeout-ms", "60000", "--heavy-parallel", "3"]);
        Assert.Equal(60000, o.HeavyTimeoutMs);
        Assert.Equal(3, o.HeavyParallelism);
        Assert.True(CliOptions.Parse([]).HeavyParallelism >= 1);
    }

    [Fact]
    public void SkipList_ParsesNamesAndReasons()
    {
        var path = Path.GetTempFileName();
        File.WriteAllText(path, "# comment\n\nstack-overflow-1 stack overflow in engine\nset/t2\n");
        var d = Program.LoadSkipList(path);
        Assert.Equal("stack overflow in engine", d["stack-overflow-1"]);
        Assert.Equal("quarantined", d["set/t2"]);
        File.Delete(path);
    }
}

public class ExecutorTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("xr").FullName;

    public void Dispose() => Directory.Delete(_dir, true);

    private sealed class FakeEngine(Func<TransformRequest, OutputDocument> run) : IXsltEngine
    {
        public string Name => "fake";
        public OutputDocument Run(TransformRequest r) => run(r);
    }

    private (TestSet, TestCase) Case(string testXml, string resultXml, string deps = "<spec value=\"XSLT20+\"/>")
    {
        File.WriteAllText(Path.Combine(_dir, "s.xsl"), "<xsl:stylesheet version='2.0' xmlns:xsl='http://www.w3.org/1999/XSL/Transform'/>");
        File.WriteAllText(Path.Combine(_dir, "doc.xml"), "<doc/>");
        var xml = $"""
            <test-set xmlns="http://www.w3.org/2012/10/xslt-test-catalog" name="s">
              <environment name="e"><source role="." file="doc.xml"/><source file="doc.xml" uri="d.xml"/></environment>
              <test-case name="t"><description/><environment ref="e"/><dependencies>{deps}</dependencies>
                <test><stylesheet file="s.xsl"/>{testXml}</test><result>{resultXml}</result></test-case>
            </test-set>
            """;
        var set = Catalog.ParseSet(XDocument.Parse(xml), Path.Combine(_dir, "_s.xml"));
        return (set, set.Cases[0]);
    }

    private static OutputDocument Out(string xml) => new(XmlCompare.ParseFragment(xml), () => xml);

    [Fact]
    public void Pass_WhenAssertionHolds()
    {
        var (set, tc) = Case("<initial-template name='main'/>", "<assert-xml><![CDATA[<out/>]]></assert-xml>");
        TransformRequest? seen = null;
        var r = new TestExecutor(new FakeEngine(req => { seen = req; return Out("<out/>"); }), new SupportTable(), 5000).Run(set, tc);
        Assert.Equal(Status.Pass, r.Status);
        Assert.Equal("main", seen!.InitialTemplate!.Value.Local);
        Assert.NotNull(seen.InitialContextItem);
        Assert.True(seen.DocumentResolver!("file:///nowhere/d.xml") == null);
        Assert.NotNull(seen.DocumentResolver!(new Uri(Path.Combine(_dir, "d.xml")).AbsoluteUri));
    }

    [Fact]
    public void ExpectedError_PassesOnEngineError()
    {
        var (set, tc) = Case("", "<error code='XTSE0010'/>");
        var r = new TestExecutor(new FakeEngine(_ => throw new EngineErrorException("XTSE0010", "bad", true)), new SupportTable(), 5000).Run(set, tc);
        Assert.Equal(Status.Pass, r.Status);
    }

    [Fact]
    public void WrongResult_Fails()
    {
        var (set, tc) = Case("", "<assert-xml><![CDATA[<out/>]]></assert-xml>");
        var r = new TestExecutor(new FakeEngine(_ => Out("<other/>")), new SupportTable(), 5000).Run(set, tc);
        Assert.Equal(Status.Fail, r.Status);
        Assert.Equal("assert-xml", r.Expected);
    }

    [Fact]
    public void StubEngine_NeverPasses_EvenForWildcardError()
    {
        var (set, tc) = Case("", "<error code='*'/>");
        var r = new TestExecutor(new StubEngine(), new SupportTable(), 5000).Run(set, tc);
        Assert.Equal(Status.Fail, r.Status);
        Assert.Equal("not-implemented", r.Actual);
    }

    [Fact]
    public void EngineException_IsCrashNotFailure()
    {
        var (set, tc) = Case("", "<assert>true()</assert>");
        var r = new TestExecutor(new FakeEngine(_ => throw new InvalidOperationException("kaput")), new SupportTable(), 5000).Run(set, tc);
        Assert.Equal(Status.Crash, r.Status);
        Assert.Contains("kaput", r.Detail);
    }

    [Fact]
    public void SlowEngine_TimesOut()
    {
        var (set, tc) = Case("", "<assert>true()</assert>");
        var ex = new TestExecutor(new FakeEngine(_ => { Thread.Sleep(3000); return Out("<a/>"); }), new SupportTable(), 200);
        var r = ex.Run(set, tc);
        Assert.Equal(Status.Timeout, r.Status);
        Assert.Equal(1, ex.AbandonedThreads);
    }

    [Fact]
    public void OutOfBucketTest_IsSkippedWithReason()
    {
        var (set, tc) = Case("", "<assert>true()</assert>", "<spec value=\"XSLT30+\"/>");
        var called = false;
        var r = new TestExecutor(new FakeEngine(_ => { called = true; return Out("<a/>"); }), new SupportTable(), 5000).Run(set, tc);
        Assert.Equal(Status.Skip, r.Status);
        Assert.StartsWith("bucket C", r.Detail);
        Assert.False(called);
    }

    [Fact]
    public void UnsupportedAssertion_IsSkipped()
    {
        var (set, tc) = Case("", "<assert-unknown-kind/>");
        var r = new TestExecutor(new FakeEngine(_ => Out("<a/>")), new SupportTable(), 5000).Run(set, tc);
        Assert.Equal(Status.Skip, r.Status);
        Assert.Contains("assert-unknown-kind", r.Detail);
    }

    [Fact]
    public void ParamsAndMessagesAreWired()
    {
        var (set, tc) = Case("<param name='p' select='1+1'/><param name='s' select=\"'x'\" static='yes'/>", "<assert-message><assert-string-value>hi</assert-string-value></assert-message>");
        TransformRequest? seen = null;
        var r = new TestExecutor(new FakeEngine(req => { seen = req; req.MessageHandler!("hi"); return Out("<a/>"); }), new SupportTable(), 5000).Run(set, tc);
        Assert.Equal(Status.Pass, r.Status);
        Assert.Equal("2", seen!.Parameters[new QName("", "p")].First().StringValue);
        Assert.Equal("x", seen.StaticParameters[new QName("", "s")].First().StringValue);
    }

    [Fact]
    public void MissingStylesheetFile_IsSkipped()
    {
        var (set, tc) = Case("", "<assert>true()</assert>");
        File.Delete(Path.Combine(_dir, "s.xsl"));
        var r = new TestExecutor(new FakeEngine(_ => Out("<a/>")), new SupportTable(), 5000).Run(set, tc);
        Assert.Equal(Status.Skip, r.Status);
        Assert.StartsWith("env:", r.Detail);
    }
}

public class ReportingTests
{
    [Fact]
    public void Regressions_OnlyPassedBecomeFailed()
    {
        var b = new Reporting.BaselineFile { Passing = ["s/a", "s/b", "s/c"] };
        var rs = new[]
        {
            new TestResult("s", "a", Status.Pass), new TestResult("s", "b", Status.Fail), new TestResult("s", "c", Status.Skip),
            new TestResult("s", "d", Status.Fail),
        };
        Assert.Equal(["s/b"], Reporting.Regressions(b, rs));
    }

    [Fact]
    public void BaselineRoundTrip_MergesPerSet()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
        Reporting.UpdateBaseline(path, [new TestResult("s1", "a", Status.Pass), new TestResult("s2", "x", Status.Pass)]);
        Reporting.UpdateBaseline(path, [new TestResult("s1", "a", Status.Fail), new TestResult("s1", "b", Status.Pass)]);
        Assert.Equal(["s1/b", "s2/x"], Reporting.LoadBaseline(path)!.Passing);
        File.Delete(path);
    }

    [Fact]
    public void Survey_FlagsDifferences()
    {
        var csv = Path.GetTempFileName();
        File.WriteAllText(csv, "group,sub,test_set,file,total,A,B,C,D,E\nattr,as,as,tests/attr/as/x.xml,10,6,2,2,0,0\n");
        var ok = new Dictionary<string, int[]> { ["tests/attr/as/x.xml"] = [6, 2, 2, 0, 0] };
        var bad = new Dictionary<string, int[]> { ["tests/attr/as/x.xml"] = [5, 3, 2, 0, 0] };
        Assert.Empty(Survey.Compare(csv, ok));
        Assert.Single(Survey.Compare(csv, bad));
        File.Delete(csv);
    }
}

public class RealEngineBindingTests
{
    private static OutputDocument Run(string xsl, Action<TransformRequest>? setup = null)
    {
        var req = new TransformRequest
        {
            StylesheetUri = new Uri("file:///test/main.xsl"),
            Stylesheet = System.Text.Encoding.UTF8.GetBytes(xsl),
            BaseOutputUri = new Uri("file:///test/result.xml"),
        };
        req.InitialContextItem = Xslt.XPath.Xdm.Nodes.XdmTreeBuilder.Parse("<doc/>").Root;
        setup?.Invoke(req);
        return new RealEngine().Run(req);
    }

    private const string Xsl = "xmlns:xsl='http://www.w3.org/1999/XSL/Transform' version='2.0'";

    [Fact]
    public void Success_DeliversTreeAndSerializer()
    {
        var o = Run($"<xsl:stylesheet {Xsl}><xsl:template match='/'><out>x</out></xsl:template></xsl:stylesheet>");
        Assert.Equal("x", o.Tree!.StringValue);
        Assert.Contains("<out>x</out>", o.Serializer!());
    }

    [Fact]
    public void StaticError_KeepsCodeAndIsStatic()
    {
        var ex = Assert.Throws<EngineErrorException>(() => Run($"<xsl:stylesheet {Xsl}><xsl:template match='/'><xsl:value-of select='$nope'/></xsl:template></xsl:stylesheet>"));
        Assert.Equal("XPST0008", ex.Code);
        Assert.True(ex.IsStatic);
    }

    [Fact]
    public void DynamicError_KeepsCodeAndIsNotStatic()
    {
        var ex = Assert.Throws<EngineErrorException>(() => Run($"<xsl:stylesheet {Xsl}><xsl:template match='/'><xsl:value-of select='1 div 0 cast as xs:integer' xmlns:xs='http://www.w3.org/2001/XMLSchema'/></xsl:template></xsl:stylesheet>"));
        Assert.False(ex.IsStatic);
    }

    [Fact]
    public void UnimplementedConstruct_IsNotImplementedNotAnErrorCode()
    {
        // No XSLT 2.0 element is unimplemented any more, so the mapping is exercised through the stub engine, which raises the same exception the binding produces for an 'XTSE0010 ... not implemented' message.
        Assert.Throws<EngineNotImplementedException>(() => new StubEngine().Run(new TransformRequest { StylesheetUri = new Uri("file:///test/main.xsl"), Stylesheet = [], BaseOutputUri = new Uri("file:///test/result.xml") }));
    }

    [Fact]
    public void RealStaticXTSE0010_IsStillAnError()
    {
        var ex = Assert.Throws<EngineErrorException>(() => Run($"<xsl:stylesheet {Xsl}><xsl:template match='/'><xsl:if/></xsl:template></xsl:stylesheet>"));
        Assert.Equal("XTSE0010", ex.Code);
    }

    [Fact]
    public void StubFlag_SelectsTheStub() => Assert.IsType<StubEngine>(EngineBinding.Create(stub: true));

    [Fact]
    public void SkipList_Wildcards()
    {
        var d = new Dictionary<string, string> { ["unicode90-C-*"] = "big", ["exact"] = "e" };
        Assert.Equal("big", Program.SkipReason(d, "unicode-90", "unicode90-C-012"));
        Assert.Null(Program.SkipReason(d, "unicode-90", "unicode90-Cc-012"));
        Assert.Equal("e", Program.SkipReason(d, "s", "exact"));
    }
}
