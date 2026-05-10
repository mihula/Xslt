using XsltRunner;

namespace XsltRunner.Tests;

public class ApplicabilityTests
{
    private static Dependency Spec(string v, bool sat = true) => new("spec", v, sat);
    private static Dependency Feature(string v, bool sat = true) => new("feature", v, sat);

    [Theory]
    [InlineData("XSLT20", Bucket.A)]
    [InlineData("XSLT20+", Bucket.A)]
    [InlineData("XSLT10+", Bucket.A)]
    [InlineData("XSLT10 XSLT20", Bucket.A)]
    [InlineData("XSLT30+", Bucket.C)]
    [InlineData("XSLT10", Bucket.D)]
    public void SpecDependencyDecidesBucket(string spec, Bucket expected) =>
        Assert.Equal(expected, Applicability.Classify([Spec(spec)]).Bucket);

    [Fact]
    public void SetAndCaseSpecsAreIntersected()
    {
        // set allows 2.0+, case allows 3.0+ only -> 3.0 only
        Assert.Equal(Bucket.C, Applicability.Classify([Spec("XSLT20+"), Spec("XSLT30+")]).Bucket);
        // set allows 1.0 only, case 2.0 only -> contradictory
        Assert.Equal(Bucket.E, Applicability.Classify([Spec("XSLT10"), Spec("XSLT20")]).Bucket);
    }

    [Fact]
    public void UnsatisfiedSpecContributesComplement() =>
        Assert.Equal(Bucket.C, Applicability.Classify([Spec("XSLT20+"), Spec("XSLT20", false)]).Bucket);

    [Theory]
    [InlineData("schema_aware")]
    [InlineData("streaming")]
    [InlineData("higher_order_functions")]
    [InlineData("XPath_3.1")]
    [InlineData("XML_1.1")]
    [InlineData("HTML5")]
    public void SatisfiedExcludedFeatureMovesToBucketB(string feature)
    {
        var (b, excl) = Applicability.Classify([Spec("XSLT20+"), Feature(feature)]);
        Assert.Equal(Bucket.B, b);
        Assert.Equal([feature], excl);
    }

    [Fact]
    public void UnsatisfiedExcludedFeatureIsKept() =>
        Assert.Equal(Bucket.A, Applicability.Classify([Spec("XSLT20+"), Feature("schema_aware", false)]).Bucket);

    [Fact]
    public void OtherFeaturesDoNotChangeBucket() =>
        Assert.Equal(Bucket.A, Applicability.Classify([Spec("XSLT20+"), Feature("serialization"), new Dependency("unicode-version", "9.0")]).Bucket);

    [Fact]
    public void OtherDependencyKindsAreNamedByElement()
    {
        var d = new Dependency("unicode-version", "9.0");
        Assert.Equal("unicode-version", d.Name);
        Assert.Equal("dtd", Feature("dtd").Name);
    }

    [Fact]
    public void RuntimeSkipHonoursEngineSupport()
    {
        var support = new SupportTable();
        Assert.Null(Applicability.RuntimeSkipReason([Spec("XSLT20+"), Feature("serialization")], support));
        support.Unsupported.Add("serialization");
        Assert.NotNull(Applicability.RuntimeSkipReason([Spec("XSLT20+"), Feature("serialization")], support));
        // a test that requires the feature to be absent runs only when the engine lacks it
        Assert.Null(Applicability.RuntimeSkipReason([Feature("serialization", false)], support));
        Assert.NotNull(Applicability.RuntimeSkipReason([Feature("dtd", false)], new SupportTable()));
    }

    // ---- level 30 (--xslt 30)

    [Theory]
    [InlineData("XSLT20", Bucket.D)]
    [InlineData("XSLT20+", Bucket.F)]
    [InlineData("XSLT10+", Bucket.F)]
    [InlineData("XSLT30+", Bucket.F)]
    [InlineData("XSLT10", Bucket.D)]
    public void Level30_SpecDependencyDecidesBucket(string spec, Bucket expected) =>
        Assert.Equal(expected, Applicability.Classify([Spec(spec)], Applicability.Level30).Bucket);

    [Fact]
    public void Level30_ContradictorySpecIsE() =>
        Assert.Equal(Bucket.E, Applicability.Classify([Spec("XSLT10"), Spec("XSLT20")], Applicability.Level30).Bucket);

    [Theory]
    [InlineData("streaming", Bucket.G)]
    [InlineData("streaming-fallback", Bucket.G)]
    [InlineData("schema_aware", Bucket.B)]
    [InlineData("XSD_1.1", Bucket.B)]
    [InlineData("XML_1.1", Bucket.B)]
    [InlineData("xquery_invocation", Bucket.B)]
    [InlineData("higher_order_functions", Bucket.F)]
    [InlineData("dynamic_evaluation", Bucket.F)]
    [InlineData("XPath_3.1", Bucket.F)]
    [InlineData("HTML5", Bucket.F)]
    public void Level30_FeatureDecidesBucket(string feature, Bucket expected) =>
        Assert.Equal(expected, Applicability.Classify([Spec("XSLT30+"), Feature(feature)], Applicability.Level30).Bucket);

    [Fact]
    public void Level30_StreamingTogetherWithSchemaIsB() =>
        Assert.Equal(Bucket.B, Applicability.Classify([Spec("XSLT30+"), Feature("streaming"), Feature("schema_aware")], Applicability.Level30).Bucket);

    [Fact]
    public void Level20_IsTheDefaultAndNeverProducesFOrG()
    {
        Assert.Equal(Bucket.B, Applicability.Classify([Spec("XSLT20+"), Feature("HTML5")]).Bucket);
        Assert.Equal(Bucket.C, Applicability.Classify([Spec("XSLT30+")], Applicability.Level20).Bucket);
        Assert.Equal([Bucket.A, Bucket.B, Bucket.C, Bucket.D, Bucket.E], Applicability.BucketsFor(Applicability.Level20));
    }

    [Fact]
    public void SupportTable_Level20_KeepsTheFiveEnvironmentEntries()
    {
        var t = SupportTable.ForXsltTransform();
        Assert.Equal(Applicability.Level20, t.Level);
        Assert.Equal(["available_documents", "enable_assertions", "extension-function", "package_version_resolution", "sweep_and_posture"],
            t.Unsupported.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void SupportTable_Level30_SupportsHtml5AndNoLongerExcludesHigherOrderFunctions()
    {
        var t = SupportTable.ForXsltTransform(Applicability.Level30);
        Assert.DoesNotContain("HTML5", t.Unsupported);
        Assert.True(t.IsSupported(Feature("HTML5")));
        Assert.True(t.IsSupported(Feature("higher_order_functions")));
        Assert.False(t.IsSupported(Feature("streaming")));   // S9a: still not claimed; bucket G tests run in memory via RuntimeSkipReason
        Assert.Null(Applicability.RuntimeSkipReason([Feature("streaming")], t));
        Assert.NotNull(Applicability.RuntimeSkipReason([Feature("streaming")], SupportTable.ForXsltTransform()));
        Assert.False(SupportTable.ForXsltTransform().IsSupported(Feature("higher_order_functions")));
    }

    [Fact]
    public void PackageVersionResolution_Level30UsesTheHighestMatchingVersion()
    {
        // S6: at level 30 the compiler picks the highest version that matches xsl:use-package; at level 20 there are no packages. S9b: the lowest version is selectable per test.
        var t30 = SupportTable.ForXsltTransform(Applicability.Level30);
        Assert.True(t30.IsSupported(new Dependency("package_version_resolution", "highest_version")));
        Assert.True(t30.IsSupported(new Dependency("package_version_resolution", "unspecified")));
        Assert.True(t30.IsSupported(new Dependency("package_version_resolution", "lowest_version")));
        Assert.False(SupportTable.ForXsltTransform().IsSupported(new Dependency("package_version_resolution", "highest_version")));
    }

    [Fact]
    public void BucketReasonsAreRecorded()
    {
        Assert.Equal("bucket B: needs schema_aware+streaming", Applicability.BucketReason(Bucket.B, ["schema_aware", "streaming"]));
        Assert.StartsWith("bucket C", Applicability.BucketReason(Bucket.C, []));
    }
}
