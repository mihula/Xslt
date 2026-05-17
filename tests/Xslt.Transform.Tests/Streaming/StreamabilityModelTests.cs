using Xslt.Transform.Streaming.Analysis;
using Xunit;

namespace Xslt.Transform.Tests.Streaming;

/// <summary>P6.2-A0: the posture/sweep model (XSLT 3.0 chapter 19), the general rules, the option and the pass skeleton.</summary>
public class StreamabilityModelTests
{
    private static readonly PostureSweep StridingConsuming = new(Posture.Striding, Sweep.Consuming);
    private static readonly PostureSweep StridingMotionless = new(Posture.Striding, Sweep.Motionless);
    private static readonly PostureSweep CrawlingConsuming = new(Posture.Crawling, Sweep.Consuming);
    private static readonly PostureSweep ClimbingMotionless = new(Posture.Climbing, Sweep.Motionless);

    private static Operand Op(PostureSweep v, Usage u, bool children = true, bool higher = false, int group = 0) => new(v, u, children, higher, group);

    // ---- posture and sweep values

    [Fact]
    public void Unknown_IsNeverAViolation()
    {
        Assert.True(PostureSweep.Unknown.IsUnknown);
        Assert.True(PostureSweep.Unknown.IsStreamable);
        Assert.False(PostureSweep.Unknown.IsViolation);
        Assert.False(PostureSweep.Unknown.IsGrounded);
        Assert.NotEqual(PostureSweep.GroundedMotionless, PostureSweep.Unknown);
        Assert.Equal(PostureSweep.Unknown, PostureSweep.Unknown.WithSweep(Sweep.Freeranging));
    }

    [Fact]
    public void RoamingOrFreeranging_IsAViolationOnlyTogether()
    {
        Assert.True(PostureSweep.NotStreamable.IsViolation);
        Assert.Equal(PostureSweep.NotStreamable, PostureSweep.Of(Posture.Roaming, Sweep.Motionless));
        Assert.Equal(PostureSweep.NotStreamable, PostureSweep.Of(Posture.Grounded, Sweep.Freeranging));
        Assert.True(PostureSweep.Of(Posture.Crawling, Sweep.Consuming).IsStreamable);
        Assert.True(new PostureSweep(Posture.Roaming, Sweep.Motionless).IsViolation);
    }

    [Fact]
    public void GroundedMotionless_IsWhatAttributeSetsAndAccumulatorsNeed()
    {
        Assert.True(PostureSweep.GroundedMotionless.IsGroundedMotionless);
        Assert.False(PostureSweep.GroundedConsuming.IsGroundedMotionless);
        Assert.True(PostureSweep.GroundedConsuming.IsGrounded);
    }

    [Fact]
    public void SweepIsOrdered() => Assert.True(Sweep.Motionless < Sweep.Consuming && Sweep.Consuming < Sweep.Freeranging);

    [Theory]
    [InlineData("Grounded,Grounded", "Grounded")]
    [InlineData("Climbing,Grounded", "Climbing")]
    [InlineData("Striding,Grounded", "Striding")]
    [InlineData("Striding,Striding", "Striding")]
    [InlineData("Crawling,Striding", "Crawling")]
    [InlineData("Crawling,Grounded", "Crawling")]
    [InlineData("Climbing,Crawling", "Roaming")]
    [InlineData("Climbing,Striding", "Roaming")]
    [InlineData("Roaming,Grounded", "Roaming")]
    public void ChoiceGroupPosture_FollowsTheSpecification(string postures, string expected) =>
        Assert.Equal(Enum.Parse<Posture>(expected), PostureOps.Combine(postures.Split(',').Select(Enum.Parse<Posture>)));

    // ---- adjusted sweep (19.8.1 table)

    [Theory]
    [InlineData("Climbing", "Absorption", "Freeranging")]
    [InlineData("Climbing", "Inspection", "Motionless")]
    [InlineData("Climbing", "Transmission", "Motionless")]
    [InlineData("Climbing", "Navigation", "Freeranging")]
    [InlineData("Striding", "Absorption", "Consuming")]
    [InlineData("Striding", "Inspection", "Motionless")]
    [InlineData("Striding", "Transmission", "Motionless")]
    [InlineData("Striding", "Navigation", "Freeranging")]
    [InlineData("Crawling", "Absorption", "Consuming")]
    [InlineData("Crawling", "Inspection", "Motionless")]
    [InlineData("Crawling", "Transmission", "Motionless")]
    [InlineData("Crawling", "Navigation", "Freeranging")]
    public void AdjustedSweep_Table(string p, string u, string expected) =>
        Assert.Equal(Enum.Parse<Sweep>(expected), GeneralRules.AdjustedSweep(Op(new PostureSweep(Enum.Parse<Posture>(p), Sweep.Motionless), Enum.Parse<Usage>(u))));

    [Fact]
    public void AdjustedSweep_GroundedKeepsItsSweep_RoamingAndFreerangingAreFreeranging()
    {
        Assert.Equal(Sweep.Consuming, GeneralRules.AdjustedSweep(Op(PostureSweep.GroundedConsuming, Usage.Navigation)));
        Assert.Equal(Sweep.Freeranging, GeneralRules.AdjustedSweep(Op(new PostureSweep(Posture.Roaming, Sweep.Motionless), Usage.Inspection)));
        Assert.Equal(Sweep.Freeranging, GeneralRules.AdjustedSweep(Op(new PostureSweep(Posture.Striding, Sweep.Freeranging), Usage.Inspection)));
    }

    [Fact]
    public void AdjustedSweep_AbsorptionOfNodesWithoutChildrenIsInspection() =>
        Assert.Equal(Sweep.Motionless, GeneralRules.AdjustedSweep(Op(StridingMotionless, Usage.Absorption, children: false)));

    // ---- the worked examples of 19.8.2 (context posture striding)

    [Fact]
    public void General_NoOperands_GroundedMotionless() => Assert.Equal(PostureSweep.GroundedMotionless, GeneralRules.Apply([]));

    [Fact]
    public void General_PriceTimes2_GroundedConsuming() =>
        Assert.Equal(PostureSweep.GroundedConsuming, GeneralRules.Apply([Op(StridingConsuming, Usage.Absorption), Op(PostureSweep.GroundedMotionless, Usage.Absorption)]));

    [Fact]
    public void General_PriceMinusDiscount_TwoConsumingOperands_NotStreamable() =>
        Assert.Equal(PostureSweep.NotStreamable, GeneralRules.Apply([Op(StridingConsuming, Usage.Absorption), Op(StridingConsuming, Usage.Absorption)]));

    [Fact]
    public void General_PriceTimesAttribute_GroundedConsuming() =>
        Assert.Equal(PostureSweep.GroundedConsuming, GeneralRules.Apply([Op(StridingConsuming, Usage.Absorption), Op(StridingMotionless, Usage.Absorption, children: false)]));

    [Fact]
    public void General_CountOfPath_GroundedConsuming() =>
        Assert.Equal(PostureSweep.GroundedConsuming, GeneralRules.Apply([Op(StridingConsuming, Usage.Inspection)]));

    [Fact]
    public void General_NameOfContext_GroundedMotionless() =>
        Assert.Equal(PostureSweep.GroundedMotionless, GeneralRules.Apply([Op(StridingMotionless, Usage.Inspection)]));

    [Fact]
    public void General_TailOfDescendant_CrawlingConsuming() =>
        Assert.Equal(CrawlingConsuming, GeneralRules.Apply([Op(CrawlingConsuming, Usage.Transmission), Op(PostureSweep.GroundedMotionless, Usage.Absorption)]));

    [Fact]
    public void General_ZeroOrOneOfDescendant_StridingConsuming() =>
        Assert.Equal(StridingConsuming, GeneralRules.Apply([Op(CrawlingConsuming, Usage.Transmission)], resultAtMostOne: true));

    [Fact]
    public void General_CommaOfTwoStreamedOperands_NotStreamable_ButAttributesAreMotionlessStriding()
    {
        Assert.Equal(PostureSweep.NotStreamable, GeneralRules.Apply([Op(StridingConsuming, Usage.Transmission), Op(StridingConsuming, Usage.Transmission)]));
        Assert.Equal(StridingMotionless, GeneralRules.Apply([Op(StridingMotionless, Usage.Transmission), Op(StridingMotionless, Usage.Transmission)]));
        Assert.Equal(PostureSweep.NotStreamable, GeneralRules.Apply([Op(StridingMotionless, Usage.Transmission), Op(ClimbingMotionless, Usage.Transmission)]));
    }

    [Fact]
    public void General_IfWithOneConsumingBranch_StridingConsuming() =>
        Assert.Equal(StridingConsuming, GeneralRules.Apply([
            Op(PostureSweep.GroundedMotionless, Usage.Inspection),
            Op(PostureSweep.GroundedMotionless, Usage.Transmission, group: 1),
            Op(StridingConsuming, Usage.Transmission, group: 1)]));

    [Fact]
    public void General_IfWithTwoConsumingBranchesInOneChoiceGroup_CombinesThem() =>
        Assert.Equal(StridingConsuming, GeneralRules.Apply([
            Op(PostureSweep.GroundedMotionless, Usage.Inspection),
            Op(StridingMotionless, Usage.Transmission, group: 1),
            Op(StridingConsuming, Usage.Transmission, group: 1)]));

    [Fact]
    public void General_ChoiceGroupWithClimbingAndCrawling_IsRoaming() =>
        Assert.Equal(PostureSweep.NotStreamable, GeneralRules.Apply([
            Op(ClimbingMotionless, Usage.Transmission, group: 1),
            Op(CrawlingConsuming, Usage.Transmission, group: 1)]));

    [Fact]
    public void General_HigherOrderConsumingOperand_NotStreamable() =>
        Assert.Equal(PostureSweep.NotStreamable, GeneralRules.Apply([Op(PostureSweep.GroundedMotionless, Usage.Navigation), Op(StridingConsuming, Usage.Transmission, higher: true)]));

    [Fact]
    public void General_NavigationOfStreamedNodes_NotStreamable() =>
        Assert.Equal(PostureSweep.NotStreamable, GeneralRules.Apply([Op(StridingMotionless, Usage.Navigation)]));

    [Fact]
    public void General_AbsorbingAClimbingOperand_NotStreamable() =>
        Assert.Equal(PostureSweep.NotStreamable, GeneralRules.Apply([Op(ClimbingMotionless, Usage.Absorption)]));

    [Fact]
    public void General_UnknownOperand_GivesUnknown_NeverAViolation()
    {
        var r = GeneralRules.Apply([Op(StridingConsuming, Usage.Absorption), Op(PostureSweep.Unknown, Usage.Absorption)]);
        Assert.True(r.IsUnknown);
        Assert.True(r.IsStreamable);
    }

    // ---- U-types

    [Fact]
    public void UType_Sets()
    {
        Assert.True(UType.Node.Intersects(UType.Element));
        Assert.True(UType.Attribute.CannotHaveChildren());
        Assert.False((UType.Element | UType.Text).CannotHaveChildren());
        Assert.True(UType.None.CannotHaveChildren());
        Assert.True(UType.Numeric.IsNumericOnly());
        Assert.False((UType.Numeric | UType.String).IsNumericOnly());
        Assert.False(UType.None.IsNumericOnly());
        Assert.Equal(28, Enum.GetValues<UType>().Count(v => v != UType.None && System.Numerics.BitOperations.PopCount((uint)v) == 1));
    }

    // ---- diagnostics

    [Fact]
    public void Violation_BecomesXtse3430WithRuleAndLocation()
    {
        using var reader = System.Xml.XmlReader.Create(new StringReader("<a/>"), null, "file:///x/s.xsl");
        var root = System.Xml.Linq.XDocument.Load(reader, System.Xml.Linq.LoadOptions.SetBaseUri | System.Xml.Linq.LoadOptions.SetLineInfo).Root!;
        var v = new Violation(Violation.NotGuaranteedStreamable, "sx-GeneralComp", "both operands are consuming", root);
        var ex = StreamabilityDiagnostics.ToException(v);
        Assert.Equal("XTSE3430", ex.ErrorCode);
        Assert.Contains("sx-GeneralComp: both operands are consuming", ex.Message);
        Assert.Contains("file:///x/s.xsl", ex.Message);
    }

    // ---- option and pass skeleton

    private const string StreamableSheet =
        "<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"http://www.w3.org/1999/XSL/Transform\">" +
        "<xsl:mode streamable=\"yes\"/><xsl:template match=\"/*\"><xsl:value-of select=\"string(.)\"/></xsl:template></xsl:stylesheet>";

    [Fact]
    public void Option_IsOffByDefault() => Assert.False(new XsltCompilerOptions().StreamabilityAnalysis);

    [Fact]
    public void Pass_IsEnabledOnlyForXslt30WithTheOption()
    {
        Assert.False(StreamabilityPass.IsEnabled(new XsltCompilerOptions { ProcessorVersion = XsltProcessorVersion.Xslt30 }));
        Assert.True(StreamabilityPass.IsEnabled(new XsltCompilerOptions { ProcessorVersion = XsltProcessorVersion.Xslt30, StreamabilityAnalysis = true }));
        Assert.False(StreamabilityPass.IsEnabled(new XsltCompilerOptions { ProcessorVersion = XsltProcessorVersion.Xslt20, StreamabilityAnalysis = true }));
    }

    [Fact]
    public void Skeleton_AcceptsEverything_AtXslt30()
    {
        var options = new XsltCompilerOptions { ProcessorVersion = XsltProcessorVersion.Xslt30, StreamabilityAnalysis = true };
        Assert.NotNull(T.Compile(StreamableSheet, options));
        // a package goes through the same hook
        var package = "<xsl:package xmlns:xsl=\"http://www.w3.org/1999/XSL/Transform\" version=\"3.0\"><xsl:mode streamable=\"yes\"/>" +
                      "<xsl:template match=\"/*\"><xsl:value-of select=\"string(.)\"/></xsl:template></xsl:package>";
        Assert.NotNull(T.Compile(package, options));
    }

    [Fact]
    public void Option_IsIgnoredAtXslt20()
    {
        var options = new XsltCompilerOptions { ProcessorVersion = XsltProcessorVersion.Xslt20, StreamabilityAnalysis = true };
        Assert.NotNull(T.Compile("<xsl:stylesheet version=\"2.0\" xmlns:xsl=\"http://www.w3.org/1999/XSL/Transform\"><xsl:template match=\"/\"/></xsl:stylesheet>", options));
    }

    [Fact]
    public void Walker_WithoutRules_IsUnknown()
    {
        var cc = new Xslt.Transform.Compilation.CompileContext(new XsltCompilerOptions { ProcessorVersion = XsltProcessorVersion.Xslt30 });
        var env = new Env(cc, new ViolationList());
        var w = new PostureSweepAnalyzer();
        Assert.True(w.Walk(new Xslt.XPath.Ast.ArgumentPlaceholder(), Focus.Striding(UType.Element), env).IsUnknown); // A1: the context item has its rule now
        Assert.True(w.Walk(new Xslt.XPath.Ast.Path(null, false, []), Focus.Striding(UType.Element), env).IsUnknown);
        Assert.True(w.Walk(new Xslt.XPath.Ast.FunctionCall(new Xslt.XPath.Xdm.QName("", "count"), []), Focus.Striding(UType.Element), env).IsUnknown);
        Assert.True(env.Violations.IsEmpty);
    }
}
