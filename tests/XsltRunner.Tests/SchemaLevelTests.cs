using System.Xml.Linq;
using XsltRunner;

namespace XsltRunner.Tests;

/// <summary>SC7: the <c>--schema</c> level of XsltRunner: schema roles of the catalog, the schema buckets SA/SB/SC, the support table, schema sets and source validation.</summary>
public sealed class SchemaLevelTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "xslt-schema-" + Guid.NewGuid().ToString("N"));

    public SchemaLevelTests() => Directory.CreateDirectory(_dir);

    public void Dispose() { try { Directory.Delete(_dir, true); } catch (IOException) { } }

    private const string Xsd = """
        <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema" targetNamespace="urn:t" xmlns:t="urn:t" elementFormDefault="qualified">
          <xs:simpleType name="small"><xs:restriction base="xs:integer"><xs:maxInclusive value="10"/></xs:restriction></xs:simpleType>
          <xs:element name="n" type="t:small"/>
        </xs:schema>
        """;

    private TestSet Set(string body)
    {
        File.WriteAllText(Path.Combine(_dir, "t.xsd"), Xsd);
        File.WriteAllText(Path.Combine(_dir, "ok.xml"), "<n xmlns='urn:t'>7</n>");
        File.WriteAllText(Path.Combine(_dir, "bad.xml"), "<n xmlns='urn:t'>99</n>");
        return Catalog.ParseSet(XDocument.Parse($"""
            <test-set xmlns="http://www.w3.org/2012/10/xslt-test-catalog" name="sch">
              <dependencies><spec value="XSLT30+"/></dependencies>
              {body}
            </test-set>
            """), Path.Combine(_dir, "sch.xml"));
    }

    private const string Cases = """
        <environment name="roles">
          <schema file="t.xsd" role="stylesheet-import"/>
          <schema file="t.xsd" role="source-reference"/>
          <schema file="sec.xsd" role="secondary"/>
          <source role="." file="ok.xml" validation="strict"/>
        </environment>
        <environment name="src-only"><schema file="t.xsd" role="source-reference"/><source role="." file="ok.xml" validation="lax"/></environment>
        <environment name="bad-source"><schema file="t.xsd"/><source role="." file="bad.xml" validation="strict"/></environment>
        <test-case name="plain"><description>d</description><test><stylesheet file="a.xsl"/></test><result><assert>true()</assert></result></test-case>
        <test-case name="aware"><description>d</description><dependencies><feature value="schema_aware"/></dependencies><test><stylesheet file="a.xsl"/></test><result><assert>true()</assert></result></test-case>
        <test-case name="aware-streaming"><description>d</description><dependencies><feature value="schema_aware"/><feature value="streaming"/></dependencies><test><stylesheet file="a.xsl"/></test><result><assert>true()</assert></result></test-case>
        <test-case name="aware-xsd11"><description>d</description><dependencies><feature value="schema_aware"/><feature value="XSD_1.1"/></dependencies><test><stylesheet file="a.xsl"/></test><result><assert>true()</assert></result></test-case>
        <test-case name="basic-expected"><description>d</description><dependencies><feature value="schema_aware" satisfied="false"/></dependencies><test><stylesheet file="a.xsl"/></test><result><assert>true()</assert></result></test-case>
        <test-case name="typed-env"><description>d</description><environment ref="roles"/><test><stylesheet file="a.xsl"/></test><result><assert>true()</assert></result></test-case>
        <test-case name="streaming-only"><description>d</description><dependencies><feature value="streaming"/></dependencies><test><stylesheet file="a.xsl"/></test><result><assert>true()</assert></result></test-case>
        """;

    [Fact]
    public void CatalogParsesSchemaRoles()
    {
        var env = Set(Cases).Environments["roles"];
        Assert.True(env.HasSchema);
        Assert.Equal(["stylesheet-import", "source-reference", "secondary"], env.Schemas.Select(s => s.Role));
        Assert.Equal("strict", env.Sources.Single().Validation);
    }

    [Fact]
    public void SchemaAwareIsNotExcludedAtTheSchemaLevelOnly()
    {
        Assert.Contains("schema_aware", Applicability.ExcludedFor(Applicability.Level30));
        Assert.DoesNotContain("schema_aware", Applicability.ExcludedFor(Applicability.Level30, schema: true));
        Assert.DoesNotContain("schema_aware", Applicability.ExcludedFor(Applicability.Level20, schema: true));
        Assert.Contains("XSD_1.1", Applicability.ExcludedFor(Applicability.Level30, schema: true));
        var deps = new[] { new Dependency("spec", "XSLT30+"), new Dependency("feature", "schema_aware") };
        Assert.Equal(Bucket.B, Applicability.Classify(deps, Applicability.Level30).Bucket);
        Assert.Equal(Bucket.F, Applicability.Classify(deps, Applicability.Level30, schema: true).Bucket);
    }

    [Fact]
    public void BucketsAreClassifiedAtTheSchemaLevel()
    {
        var set = Set(Cases);
        Bucket Of(string name, bool schema, int level = Applicability.Level30) => StreamingBucket.Classify(set, set.Cases.Single(c => c.Name == name), level, schema);
        Assert.Equal(Bucket.F, Of("plain", true));
        Assert.Equal(Bucket.SA, Of("aware", true));
        Assert.Equal(Bucket.SA, Of("typed-env", true));
        Assert.Equal(Bucket.SB, Of("aware-streaming", true));
        Assert.Equal(Bucket.SC, Of("aware-xsd11", true));
        Assert.Equal(Bucket.G, Of("streaming-only", true));
        // a test that expects a basic processor is not schema dependent: it keeps its bucket and is skipped at run time (see RuntimeSkip below)
        Assert.Equal(Bucket.F, Of("basic-expected", true));
        // without --schema nothing changes
        Assert.Equal(Bucket.B, Of("aware", false));
        Assert.Equal(Bucket.B, Of("aware-streaming", false));
        Assert.Equal(Bucket.F, Of("typed-env", false));
        Assert.True(StreamingBucket.IsRunnable(Bucket.SA, Applicability.Level20));
        Assert.False(StreamingBucket.IsRunnable(Bucket.SB, Applicability.Level30));
        Assert.False(StreamingBucket.IsRunnable(Bucket.SC, Applicability.Level30));
        Assert.Equal([Bucket.F, Bucket.SA, Bucket.G, Bucket.H, Bucket.SB, Bucket.SC, Bucket.B, Bucket.D, Bucket.E], Applicability.BucketsFor(Applicability.Level30, true));
        Assert.Equal([Bucket.F, Bucket.G, Bucket.H, Bucket.B, Bucket.D, Bucket.E], Applicability.BucketsFor(Applicability.Level30));
    }

    [Fact]
    public void SupportTableSchemaFlag()
    {
        var plain = SupportTable.ForXsltTransform(Applicability.Level30);
        var schema = SupportTable.ForXsltTransform(Applicability.Level30, null, schema: true);
        var aware = new Dependency("feature", "schema_aware");
        var basic = new Dependency("feature", "schema_aware", false);
        Assert.False(plain.IsSupported(aware));
        Assert.True(schema.IsSupported(aware));
        Assert.Null(Applicability.RuntimeSkipReason([aware], schema));
        Assert.NotNull(Applicability.RuntimeSkipReason([aware], plain));
        // a test that requires a basic processor runs without the schema level and is skipped with it
        Assert.Null(Applicability.RuntimeSkipReason([basic], plain));
        Assert.Contains("schema_aware", Applicability.RuntimeSkipReason([basic], schema));
        Assert.False(schema.IsSupported(new Dependency("feature", "XSD_1.1")));
    }

    [Fact]
    public void ExecutorReportsTheSchemaReasonsAsSkips()
    {
        var set = Set(Cases);
        var executor = new TestExecutor(new StubEngine(), SupportTable.ForXsltTransform(Applicability.Level30, null, true), 5000) { Schema = new SchemaEnvironments() };
        string? Skip(string name) => executor.SkipReason(set, set.Cases.Single(c => c.Name == name));
        Assert.Null(Skip("aware"));
        Assert.Null(Skip("typed-env"));
        Assert.Contains("bucket SB", Skip("aware-streaming"));
        Assert.Contains("bucket SC", Skip("aware-xsd11"));
        Assert.Contains("schema_aware", Skip("basic-expected"));
    }

    [Fact]
    public void RolesSelectTheSchemaFilesAndSetsCompileThroughTheLoader()
    {
        var set = Set(Cases);
        var roles = set.Environments["roles"];
        // a secondary schema is never a root; stylesheet-import and source-reference both name t.xsd
        Assert.Single(SchemaEnvironments.SchemaFiles(roles, forStylesheet: true));
        Assert.Equal(2, SchemaEnvironments.SchemaFiles(roles, forStylesheet: false).Count);
        var schemas = new SchemaEnvironments();
        Assert.NotNull(schemas.ForStylesheet(roles));
        Assert.True(schemas.ForSources(roles)!.TryGetElement(new Xslt.XPath.Xdm.QName("urn:t", "n"), out _));
        // a source-reference schema is not imported by the stylesheet
        Assert.Null(schemas.ForStylesheet(set.Environments["src-only"]));
        Assert.NotNull(schemas.ForSources(set.Environments["src-only"]));

        File.WriteAllText(Path.Combine(_dir, "broken.xsd"), "<xs:schema xmlns:xs='http://www.w3.org/2001/XMLSchema'><xs:element name='a' type='xs:nonsense'/></xs:schema>");
        var broken = Catalog.ParseSet(XDocument.Parse("<test-set xmlns='http://www.w3.org/2012/10/xslt-test-catalog' name='b'><environment name='e'><schema file='broken.xsd'/></environment></test-set>"), Path.Combine(_dir, "b.xml"));
        Assert.Throws<EnvError>(() => schemas.ForSources(broken.Environments["e"]));
    }

    [Fact]
    public void ValidatedSourcesAreAnnotatedAndInvalidOnesAreEnvErrors()
    {
        var set = Set(Cases);
        var schemas = new SchemaEnvironments();
        var env = set.Environments["roles"];
        var source = env.Sources.Single();
        var plainDoc = SourceLoader.Load(File.ReadAllBytes(Path.Combine(_dir, "ok.xml")), new Uri(Path.Combine(_dir, "ok.xml")).AbsoluteUri).Root;
        var typed = schemas.Validate(env, source, plainDoc);
        Assert.NotSame(plainDoc, typed);

        var badEnv = set.Environments["bad-source"];
        var badDoc = SourceLoader.Load(File.ReadAllBytes(Path.Combine(_dir, "bad.xml")), new Uri(Path.Combine(_dir, "bad.xml")).AbsoluteUri).Root;
        var ex = Assert.Throws<EnvError>(() => schemas.Validate(badEnv, badEnv.Sources.Single(), badDoc));
        Assert.StartsWith("validated source is invalid", ex.Message);
    }

    [Fact]
    public void SchemaFlagParsesDefaultsOffAndHasItsOwnOutputDirectory()
    {
        Assert.False(CliOptions.Parse([]).Schema);
        var o = CliOptions.Parse(["--xslt", "30", "--schema"]);
        Assert.True(o.Schema);
        Assert.Equal("xslt-results-schema", o.Out);
        Assert.Equal("explicit", CliOptions.Parse(["--schema", "--out", "explicit"]).Out);
    }

    [Fact]
    public void SchemaLevelTableCountsBucketsAndClasses()
    {
        var rs = new[]
        {
            new TestResult("s", "a", Status.Pass, SchemaClass: "typed", Bucket: "SA"),
            new TestResult("s", "b", Status.Fail, Actual: "error:XTSE1650", SchemaClass: "import", Bucket: "SA"),
            new TestResult("s", "c", Status.Skip, "bucket SB: schema-aware and needs streaming", SchemaClass: "aware", Bucket: "SB"),
            new TestResult("s", "d", Status.Pass, Bucket: "F"),
        };
        var table = Reporting.SchemaLevelTable(rs);
        Assert.Matches(@"SA\s+2\s+2\s+1\s+1\s+0", table);
        Assert.Matches(@"SB\s+1\s+0\s+0\s+0\s+1", table);
        Assert.Contains("error:XTSE1650", table);
        Assert.Equal("", Reporting.SchemaLevelTable([new TestResult("s", "d", Status.Pass)]));
    }
}
