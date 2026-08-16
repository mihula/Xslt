using System.Xml.Linq;
using Qt3Runner;
using Xslt.XPath.Evaluation;

namespace Xslt.XPath.Tests.Qt3;

/// <summary>SC7: the <c>--schema</c> level of Qt3Runner: catalog parsing of schema roles, the support table, schema sets, source validation and the executor.</summary>
public sealed class SchemaLevelTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "qt3-schema-" + Guid.NewGuid().ToString("N"));

    public SchemaLevelTests() => Directory.CreateDirectory(_dir);

    public void Dispose() { try { Directory.Delete(_dir, true); } catch (IOException) { } }

    private const string Xsd = """
        <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema" targetNamespace="urn:t" xmlns:t="urn:t" elementFormDefault="qualified">
          <xs:simpleType name="small"><xs:restriction base="xs:integer"><xs:maxInclusive value="10"/></xs:restriction></xs:simpleType>
          <xs:element name="n" type="t:small"/>
        </xs:schema>
        """;

    private string Write(string name, string content)
    {
        var path = Path.Combine(_dir, name);
        File.WriteAllText(path, content);
        return path;
    }

    private static QtEnvironment Env(string dir, string body)
    {
        var xml = XElement.Parse($"<environment xmlns='http://www.w3.org/2010/09/qt-fots-catalog' name='e'>{body}</environment>");
        return Catalog.ParseEnvironment(xml, dir);
    }

    [Fact]
    public void CatalogParsesSchemaRolesFilesAndUris()
    {
        var env = Env(_dir, "<schema uri='urn:t' file='t.xsd'/><schema file='sec.xsd' role='secondary'/><source role='.' file='d.xml' validation='strict'/>");
        Assert.True(env.HasSchema);
        Assert.Equal(2, env.Schemas.Count);
        Assert.Equal("urn:t", env.Schemas[0].Uri);
        Assert.Equal("secondary", env.Schemas[1].Role);
        Assert.Equal("strict", env.Sources.Single().Validation);
        // a secondary schema is reached through another schema document, never loaded as a root
        Assert.Single(SchemaEnvironments.SchemaFiles(env));
    }

    [Fact]
    public void SupportTableAppliesSchemaFeaturesOnlyAtTheSchemaLevel()
    {
        var plain = new SupportTable { LanguageVersion = XPathLanguageVersion.XPath31 };
        var schema = new SupportTable { LanguageVersion = XPathLanguageVersion.XPath31, SchemaLevel = true };
        foreach (var f in SupportTable.SchemaFeatures)
        {
            Assert.False(plain.IsSupported(new Dependency("feature", f)), f);
            Assert.True(plain.IsSupported(new Dependency("feature", f, false)), f);
            Assert.True(schema.IsSupported(new Dependency("feature", f)), f);
            Assert.False(schema.IsSupported(new Dependency("feature", f, false)), f);
        }
        Assert.False(schema.IsSupported(new Dependency("feature", "staticTyping")));
        Assert.True(schema.IsSupported(new Dependency("feature", "staticTyping", false)));
        schema.SchemaLevel = false;
        Assert.False(schema.IsSupported(new Dependency("feature", "schemaImport")));
    }

    [Fact]
    public void SchemaSetCompilesThroughTheLoaderAndBrokenSchemasAreEnvErrors()
    {
        Write("t.xsd", Xsd);
        var schemas = new SchemaEnvironments();
        var set = schemas.For(Env(_dir, "<schema uri='urn:t' file='t.xsd'/>"));
        Assert.NotNull(set);
        Assert.True(set!.TryGetElement(new Xslt.XPath.Xdm.QName("urn:t", "n"), out _));
        Assert.Null(schemas.For(Env(_dir, "<source role='.' file='d.xml'/>")));

        Write("bad.xsd", "<xs:schema xmlns:xs='http://www.w3.org/2001/XMLSchema'><xs:element name='a' type='xs:nonsense'/></xs:schema>");
        Assert.Throws<EnvError>(() => schemas.For(Env(_dir, "<schema file='bad.xsd'/>")));
    }

    private static TestSet SetFor(string dir, string cases) => Catalog.ParseSet(XDocument.Parse("""
        <test-set xmlns="http://www.w3.org/2010/09/qt-fots-catalog" name="typed">
          <environment name="typed-source"><schema uri="urn:t" file="t.xsd"/><namespace prefix="t" uri="urn:t"/><source role="." file="d.xml" validation="strict"/></environment>
          @CASES@
        </test-set>
        """.Replace("@CASES@", cases)), Path.Combine(dir, "typed.xml"));

    private const string Cases = """
        <test-case name="typed-atomization"><description>d</description><environment ref="typed-source"/><test>data(/t:n) instance of xs:integer</test>
          <result><assert-true/></result></test-case>
        <test-case name="typed-label"><description>d</description><environment ref="typed-source"/><test>/t:n instance of element(t:n, t:small)</test>
          <result><assert-true/></result></test-case>
        <test-case name="needs-import"><description>d</description><dependency type="feature" value="schemaImport"/><environment ref="typed-source"/><test>1</test>
          <result><assert-eq>1</assert-eq></result></test-case>
        """;

    [Fact]
    public void ExecutorSkipsTypedSourcesWithoutTheSchemaLevelAndRunsThemWithIt()
    {
        Write("t.xsd", Xsd);
        Write("d.xml", "<n xmlns='urn:t'>7</n>");
        var set = SetFor(_dir, Cases);
        var plain = new TestExecutor(new Catalog(), new SupportTable { LanguageVersion = XPathLanguageVersion.XPath31 }, 5000);
        var plainResult = plain.Run(set, set.Cases.Single(c => c.Name == "typed-label"));
        Assert.Equal(Status.Skip, plainResult.Status);
        Assert.Equal(Status.Skip, plain.Run(set, set.Cases.Single(c => c.Name == "needs-import")).Status);

        var level = new TestExecutor(new Catalog(), new SupportTable { LanguageVersion = XPathLanguageVersion.XPath31, SchemaLevel = true }, 5000) { Schema = new SchemaEnvironments() };
        Assert.Equal(Status.Pass, level.Run(set, set.Cases.Single(c => c.Name == "typed-atomization")).Status);
        Assert.Equal(Status.Pass, level.Run(set, set.Cases.Single(c => c.Name == "typed-label")).Status);
        Assert.Equal(Status.Pass, level.Run(set, set.Cases.Single(c => c.Name == "needs-import")).Status);
    }

    [Fact]
    public void AnInvalidValidatedSourceIsAnEnvironmentSkipNotAFailure()
    {
        Write("t.xsd", Xsd);
        Write("d.xml", "<n xmlns='urn:t'>99</n>");
        var set = SetFor(_dir, Cases);
        var level = new TestExecutor(new Catalog(), new SupportTable { LanguageVersion = XPathLanguageVersion.XPath31, SchemaLevel = true }, 5000) { Schema = new SchemaEnvironments() };
        var r = level.Run(set, set.Cases.Single(c => c.Name == "typed-label"));
        Assert.Equal(Status.Skip, r.Status);
        Assert.StartsWith("env: validated source is invalid", r.Detail);
    }

    [Fact]
    public void SchemaLevelTableCountsApplicablePassAndFailPerClass()
    {
        var rs = new[]
        {
            new TestResult("s", "a", Status.Pass, SchemaClass: "typed"),
            new TestResult("s", "b", Status.Fail, SchemaClass: "typed"),
            new TestResult("s", "c", Status.Skip, "dep:feature=staticTyping", SchemaClass: "static"),
            new TestResult("s", "d", Status.Pass),
        };
        var table = Reporting.SchemaLevelTable(rs);
        Assert.Matches(@"typed\s+2\s+2\s+1\s+1\s+0", table);
        Assert.Matches(@"static\s+1\s+0\s+0\s+0\s+1", table);
        Assert.Contains("dep:feature=staticTyping", table);
        Assert.Equal("", Reporting.SchemaLevelTable([new TestResult("s", "d", Status.Pass)]));
    }

    [Theory]
    [InlineData(false, "baseline-schema-31.json")]
    [InlineData(true, "baseline-schema-xq31.json")]
    public void SchemaLevelHasItsOwnBaselineFile(bool xquery, string file) =>
        Assert.EndsWith(file, Program.DefaultBaselinePath(xquery ? XPathLanguageVersion.XQuery31 : XPathLanguageVersion.XPath31, schema: true));

    [Fact]
    public void SchemaFlagParsesAndDefaultsOff()
    {
        Assert.False(CliOptions.Parse([]).Schema);
        var o = CliOptions.Parse(["--xpath", "31", "--schema"]);
        Assert.True(o.Schema);
        Assert.Equal("qt3-results-31-schema", o.Out);
        Assert.Equal("explicit", CliOptions.Parse(["--schema", "--out", "explicit"]).Out);
    }
}
