using Xslt.Transform.Compilation;
using Xslt.Transform.Streaming.Analysis;
using Xslt.XPath.Ast;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Parsing;
using Xslt.XPath.Xdm;
using Xunit;

namespace Xslt.Transform.Tests.Streaming;

/// <summary>
/// P6.2-A1: the expression rules of XSLT 3.0 19.8.8 (all but paths and calls) and the 19.1 static type inference. The expressions are parsed
/// and handed to the analyser directly, so the streamed operands are the context item (its posture is the chosen focus) and variables standing
/// for streaming parameters, which keeps these tests independent of the path (A2) and call (A3) rules. The H tests each rule serves are named
/// in the comments (the full tests also need the later steps).
/// </summary>
public class StreamabilityExpressionTests
{
    private static readonly PostureSweep StridingMotionless = new(Posture.Striding, Sweep.Motionless);
    private static readonly PostureSweep StridingConsuming = new(Posture.Striding, Sweep.Consuming);
    private static readonly PostureSweep CrawlingMotionless = new(Posture.Crawling, Sweep.Motionless);
    private static readonly PostureSweep CrawlingConsuming = new(Posture.Crawling, Sweep.Consuming);
    private static readonly PostureSweep ClimbingMotionless = new(Posture.Climbing, Sweep.Motionless);

    private static CompileContext NewContext() => new(new XsltCompilerOptions { ProcessorVersion = XsltProcessorVersion.Xslt30 });

    private static Expr Parse(string xpath) => XPathParser.Parse(xpath, null, false, XPathLanguageVersion.XPath31);

    /// <summary>The variables <c>$s</c>, <c>$sc</c>, <c>$cr</c>, <c>$cc</c> and <c>$cl</c> are streamed (striding, striding consuming, crawling, crawling consuming, climbing); <c>$u</c> is unknown; any other variable is grounded.</summary>
    private static Env NewEnv(ViolationList? violations = null)
    {
        var env = new Env(NewContext(), violations ?? new ViolationList());
        env.Variables[new QName("", "s")] = StridingMotionless;
        env.Variables[new QName("", "sc")] = StridingConsuming;
        env.Variables[new QName("", "cr")] = CrawlingMotionless;
        env.Variables[new QName("", "cc")] = CrawlingConsuming;
        env.Variables[new QName("", "cl")] = ClimbingMotionless;
        env.Variables[new QName("", "u")] = PostureSweep.Unknown;
        return env;
    }

    private static PostureSweep Run(string xpath, Posture posture = Posture.Striding, UType itemType = UType.Element) =>
        new PostureSweepAnalyzer().Walk(Parse(xpath), new Focus(posture, itemType), NewEnv());

    private static (PostureSweep Result, ViolationList Violations) RunV(string xpath, Posture posture = Posture.Striding, UType itemType = UType.Element)
    {
        var v = new ViolationList();
        return (new PostureSweepAnalyzer().Walk(Parse(xpath), new Focus(posture, itemType), NewEnv(v)), v);
    }

    private static void Accepts(string xpath, PostureSweep expected, Posture posture = Posture.Striding, UType itemType = UType.Element)
    {
        var (r, v) = RunV(xpath, posture, itemType);
        Assert.Equal(expected, r);
        Assert.True(v.IsEmpty, string.Join("; ", v.Items.Select(i => $"{i.Rule}: {i.Message}")));
    }

    /// <summary>The expression is a definite violation, reported exactly once, under <paramref name="rule"/>, with the code XTSE3430.</summary>
    private static void Rejects(string xpath, string rule, Posture posture = Posture.Striding, UType itemType = UType.Element)
    {
        var (r, v) = RunV(xpath, posture, itemType);
        Assert.True(r.IsViolation, $"{xpath} gave {r}");
        var single = Assert.Single(v.Items);
        Assert.Equal(rule, single.Rule);
        Assert.Equal("XTSE3430", single.Code);
    }

    // ---- literals, variables, context item

    [Fact]
    public void Literal_IsGroundedMotionless() => Accepts("42", PostureSweep.GroundedMotionless);

    [Fact]
    public void EmptySequence_IsGroundedMotionless() => Accepts("()", PostureSweep.GroundedMotionless);

    [Fact]
    public void VariableReference_IsGroundedUnlessAStreamingParameter()
    {
        Accepts("$g", PostureSweep.GroundedMotionless);
        Accepts("$s", StridingMotionless);
        Accepts("$cl", ClimbingMotionless);
    }

    [Fact]
    public void VariableReference_UnknownBinding_IsUnknown()
    {
        var (r, v) = RunV("$u + 1");
        Assert.True(r.IsUnknown);
        Assert.True(v.IsEmpty);
    }

    [Theory]
    [InlineData("Grounded")]
    [InlineData("Climbing")]
    [InlineData("Striding")]
    [InlineData("Crawling")]
    public void ContextItem_HasTheContextPostureAndIsMotionless(string posture) =>
        Accepts(".", new PostureSweep(Enum.Parse<Posture>(posture), Sweep.Motionless), Enum.Parse<Posture>(posture));

    [Fact]
    public void ContextItem_RoamingContext_IsAViolation() => Rejects(".", "sx-ContextItem", Posture.Roaming);

    // ---- comma (sx-comma-201 also needs the path rule)

    [Fact]
    public void Comma_Grounded_IsGrounded() => Accepts("(1, 2, 3)", PostureSweep.GroundedMotionless);

    [Fact]
    public void Comma_OneStreamedOperand_KeepsItsPosture() => Accepts("($s, 1, 2)", StridingMotionless);

    [Fact]
    public void Comma_TwoPeerOperandsOfOnePosture_IsThatPosture() => Accepts("($s, ., $s)", StridingMotionless);

    [Fact]
    public void Comma_ConsumingOperandsAreNotCombinable()
    {
        // (@a, price): two potentially consuming operands, one of them consuming: roaming
        Rejects("($sc, $s)", "sx-CommaExpr");
        Rejects("($sc, $sc)", "sx-CommaExpr");
    }

    [Fact]
    public void Comma_DifferentPostures_AreRoaming() => Rejects("($s, $cl)", "sx-CommaExpr");

    [Fact]
    public void Comma_ConsumingGroundedOperandAndStreamedNode_AreRoaming() => Rejects("(. = 1, $s)", "sx-CommaExpr");

    [Fact]
    public void Comma_OneGroundedConsumingOperand_IsGroundedConsuming() => Accepts("(. = 1, 'x')", PostureSweep.GroundedConsuming);

    // ---- range, unary, arithmetic

    [Fact]
    public void Range_AbsorbsItsOperands()
    {
        Accepts("1 to 3", PostureSweep.GroundedMotionless);
        Accepts("1 to .", PostureSweep.GroundedConsuming);
        Rejects("$sc to $s", "sx-RangeExpr");
    }

    // price * 2 grounded consuming; price - discount roaming (docs 1.2)
    [Fact]
    public void Arithmetic_OneStreamedOperand_IsGroundedConsuming()
    {
        Accepts(". * 2", PostureSweep.GroundedConsuming);
        Accepts("1 + .", PostureSweep.GroundedConsuming);
        Accepts("-.", PostureSweep.GroundedConsuming);
    }

    [Fact]
    public void Arithmetic_TwoStreamedOperands_AreRoaming()
    {
        Rejects(". - $s", "sx-ArithmeticExpr");
        Rejects("$s idiv $s", "sx-ArithmeticExpr");
    }

    [Fact]
    public void Arithmetic_ClimbingOperand_AbsorbsFreeranging() => Rejects("$cl + 1", "sx-ArithmeticExpr");

    [Fact]
    public void Arithmetic_AttributeContext_CannotHaveChildren_SoAbsorptionIsInspection() =>
        Accepts(". + 1", PostureSweep.GroundedMotionless, Posture.Striding, UType.Attribute);

    [Fact]
    public void Arithmetic_ClimbingAttributeOperand_IsFine() => Accepts(". + 1", PostureSweep.GroundedMotionless, Posture.Climbing, UType.Attribute);

    // ---- comparisons (sx-GeneralComp-eq/ne/lt/le/gt/ge-*)

    [Theory]
    [InlineData("=")]
    [InlineData("!=")]
    [InlineData("<")]
    [InlineData("<=")]
    [InlineData(">")]
    [InlineData(">=")]
    public void GeneralComparison_OneStreamedOperand_IsGroundedConsuming(string op)
    {
        Accepts($". {op} 1", PostureSweep.GroundedConsuming);
        Accepts($"'a' {op} .", PostureSweep.GroundedConsuming);
        Accepts($"$g {op} 1", PostureSweep.GroundedMotionless);
    }

    [Theory]
    [InlineData("=")]
    [InlineData("<")]
    [InlineData(">=")]
    public void GeneralComparison_TwoStreamedOperands_AreRoaming(string op)
    {
        Rejects($". {op} $s", "sx-GeneralComp");
        Rejects($"$sc {op} $cr", "sx-GeneralComp");
    }

    [Fact]
    public void GeneralComparison_ClimbingOperand_AbsorbsFreeranging() => Rejects("$cl = 'a'", "sx-GeneralComp");

    [Fact]
    public void GeneralComparison_ClimbingAttribute_IsMotionless() => Accepts(". = 'a'", PostureSweep.GroundedMotionless, Posture.Climbing, UType.Attribute);

    [Fact]
    public void ValueComparison_FollowsTheSameRule()
    {
        Accepts(". eq 'a'", PostureSweep.GroundedConsuming);
        Rejects(". lt $s", "sx-ValueComp");
    }

    [Fact]
    public void NodeComparison_HasInspectionOperands()
    {
        Accepts(". is $s", PostureSweep.GroundedMotionless);
        Accepts("$cl << $s", PostureSweep.GroundedMotionless);
        Accepts("$cr >> $g", PostureSweep.GroundedMotionless);
    }

    [Fact]
    public void NodeComparison_OneConsumingOperandIsAllowed() => Accepts("$s is (. = 1)", PostureSweep.GroundedConsuming);

    [Fact]
    public void NodeComparison_TwoConsumingOperands_AreRoaming() => Rejects("(. = 1) is (. = 2)", "sx-NodeComp");

    // ---- or / and

    [Fact]
    public void OrAnd_HaveInspectionOperands()
    {
        Accepts(". or $s", PostureSweep.GroundedMotionless);
        Accepts("$cl and $cr", PostureSweep.GroundedMotionless);
    }

    [Fact]
    public void OrAnd_GroundedConsumingOperand_IsConsuming() => Accepts("(. = 1) or 1", PostureSweep.GroundedConsuming);

    [Fact]
    public void OrAnd_TwoConsumingOperands_AreRoaming()
    {
        Rejects("(. = 1) or (. = 2)", "sx-AndOrExpr");
        Rejects("(. = 1) and (. = 2)", "sx-AndOrExpr");
    }

    // ---- union, intersect, except (sx-union-*, sx-intersect-*, sx-except-*)

    [Fact]
    public void Union_TwoStridingOperands_AreCrawling() => Accepts("$s | $s", CrawlingMotionless);

    [Fact]
    public void Union_StridingAndCrawling_AreCrawling() => Accepts("$s union $cr", CrawlingMotionless);

    [Fact]
    public void Union_UsesTheWiderSweep() => Accepts("$sc | $s", CrawlingConsuming);

    [Fact]
    public void Union_BothClimbing_IsClimbing() => Accepts("$cl | $cl", ClimbingMotionless);

    [Fact]
    public void Union_GroundedMotionlessOperand_GivesTheOther()
    {
        Accepts("$g | $s", StridingMotionless);
        Accepts("$cl | $g", ClimbingMotionless);
        Accepts("$cr | $g", CrawlingMotionless);
    }

    // .. | * is not streamable
    [Fact]
    public void Union_ClimbingWithStridingOrCrawling_IsRoaming()
    {
        Rejects("$cl | $s", "sx-UnionExpr");
        Rejects("$cr | $cl", "sx-UnionExpr");
    }

    [Fact]
    public void Union_GroundedConsumingOperands_AreAcceptedAsGrounded() => Accepts("(. = 1) | (. = 2)", PostureSweep.GroundedConsuming);

    [Fact]
    public void Union_GroundedConsumingWithStreamedOperand_IsRoaming() => Rejects("(. = 1) | $s", "sx-UnionExpr");

    [Fact]
    public void Union_OperandViolation_IsReportedOnce()
    {
        var (r, v) = RunV("($cl, $s) | $s");
        Assert.True(r.IsViolation);
        Assert.Equal("sx-CommaExpr", Assert.Single(v.Items).Rule);
    }

    [Fact]
    public void Intersect_AndExcept_FollowTheUnionRule()
    {
        Accepts("$s intersect $s", StridingMotionless);   // relaxed in P6.3-C1 (si-group-055)
        Accepts("$s except $g", StridingMotionless);
        Rejects("$cl intersect $s", "sx-IntersectExpr");
        Rejects("$s except $cl", "sx-ExceptExpr");
    }

    // ---- if (sx-IfExpr)

    [Fact]
    public void If_ConditionIsInspection() => Accepts("if (.) then 1 else 2", PostureSweep.GroundedMotionless);

    [Fact]
    public void If_ConsumingCondition_IsGroundedConsuming() => Accepts("if (. = 1) then 1 else 2", PostureSweep.GroundedConsuming);

    [Fact]
    public void If_BranchesAreAChoiceGroup() => Accepts("if ($g) then . else $s", StridingMotionless);

    [Fact]
    public void If_BranchesWithBothConsumingOperandsInTheGroup_AreCombined()
    {
        Accepts("if ($g) then $sc else $s", StridingConsuming);
        Accepts("if ($g) then $sc else $sc", StridingConsuming);
    }

    [Fact]
    public void If_BranchesWithIncompatiblePostures_AreRoaming() => Rejects("if ($g) then $s else $cl", "sx-IfExpr");

    [Fact]
    public void If_ConsumingConditionAndStreamedBranch_AreRoaming() => Rejects("if (. = 1) then $s else $s", "sx-IfExpr");

    // ---- for (sx-ForExpr)

    [Fact]
    public void For_GroundedInAndReturn_IsGrounded()
    {
        Accepts("for $i in 1 to 3 return $i + 1", PostureSweep.GroundedMotionless);
        Accepts("for $a in 1 to 2, $b in 1 to 3 return $a + $b", PostureSweep.GroundedMotionless);
    }

    [Fact]
    public void For_StreamedInExpression_IsRoaming()
    {
        Rejects("for $i in $s return 1", "sx-ForExpr");
        Rejects("for $i in . return 1", "sx-ForExpr");
        Rejects("for $a in 1 to 2, $b in $cl return 1", "sx-ForExpr");
    }

    // for $i in 1 to 3 return salary fails
    [Fact]
    public void For_StreamedReturn_IsRoaming()
    {
        Rejects("for $i in 1 to 3 return .", "sx-ForExpr");
        Rejects("for $i in 1 to 3 return $s", "sx-ForExpr");
    }

    [Fact]
    public void For_ConsumingReturn_IsRoaming() => Rejects("for $i in 1 to 3 return (. = 1)", "sx-ForExpr");

    [Fact]
    public void For_ConsumingInExpression_WithGroundedMotionlessReturn_IsConsuming() => Accepts("for $i in (. = 1) return 1", PostureSweep.GroundedConsuming);

    [Fact]
    public void For_BoundVariableShadowsAStreamingParameter_AndIsRestored()
    {
        var env = NewEnv();
        var analyzer = new PostureSweepAnalyzer();
        var r = analyzer.Walk(Parse("for $s in 1 to 2 return $s"), Focus.Striding(UType.Element), env);
        Assert.Equal(PostureSweep.GroundedMotionless, r);
        Assert.Equal(StridingMotionless, env.Variables[new QName("", "s")]);
        Assert.True(env.Violations.IsEmpty);
        Assert.Null(StaticTypes.VariableType(env, new QName("", "s")));
    }

    // ---- let

    [Fact]
    public void Let_GroundedBinding_ReturnIsTransmission()
    {
        Accepts("let $x := 1 return .", StridingMotionless);
        Accepts("let $x := 1, $y := $x + 1 return $y", PostureSweep.GroundedMotionless);
    }

    // a variable cannot be bound to a streamed node
    [Fact]
    public void Let_BindingAStreamedNode_IsFreeranging()
    {
        Rejects("let $x := . return 1", "sx-LetExpr");
        Rejects("let $x := $cl return $x", "sx-LetExpr");
    }

    [Fact]
    public void Let_GroundedConsumingBinding_IsAllowed() => Accepts("let $x := . = 1 return $x", PostureSweep.GroundedConsuming);

    // ---- quantified (sx-QuantifiedExpr)

    [Fact]
    public void Quantified_Grounded_IsGrounded()
    {
        Accepts("some $i in 1 to 3 satisfies $i = 2", PostureSweep.GroundedMotionless);
        Accepts("every $i in (1, 2) satisfies $i", PostureSweep.GroundedMotionless);
    }

    [Fact]
    public void Quantified_SatisfiesIsInspection() => Accepts("some $i in 1 to 3 satisfies .", PostureSweep.GroundedMotionless);

    [Fact]
    public void Quantified_ConsumingSatisfies_IsRoaming() => Rejects("every $i in 1 to 3 satisfies . = $i", "sx-QuantifiedExpr");

    [Fact]
    public void Quantified_StreamedInExpression_IsFreeranging()
    {
        // Relaxed in P6.2-A4 (streamable-100..102 are streamable in practice): a streamed `in` of some/every is accepted, not reported.
        Assert.True(RunV("some $x in $s satisfies 1").Result.IsUnknown);
        Assert.True(RunV("every $a in 1 to 2, $b in $cr satisfies 1").Violations.IsEmpty);
    }

    // ---- cast, castable

    [Fact]
    public void Cast_AbsorbsItsOperand()
    {
        Accepts(". cast as xs:string", PostureSweep.GroundedConsuming);
        Accepts("1 castable as xs:integer", PostureSweep.GroundedMotionless);
        Accepts(". castable as xs:integer", PostureSweep.GroundedConsuming);
        Accepts(". cast as xs:integer", PostureSweep.GroundedMotionless, Posture.Climbing, UType.Attribute);
    }

    [Fact]
    public void Cast_ClimbingElement_IsFreeranging()
    {
        Rejects("$cl cast as xs:integer", "sx-CastExpr");
        Rejects("$cl castable as xs:integer", "sx-CastableExpr");
    }

    // ---- instance of (sx-instance-of-*, sx-instance-of-901)

    [Fact]
    public void InstanceOf_IsInspection()
    {
        Accepts(". instance of element(E)*", PostureSweep.GroundedMotionless);
        Accepts("$cl instance of element()", PostureSweep.GroundedMotionless);
        Accepts("$cr instance of node()+", PostureSweep.GroundedMotionless);
    }

    [Fact]
    public void InstanceOf_DocumentNodeElementTest_IsAbsorption()
    {
        Accepts(". instance of document-node(element(E))", PostureSweep.GroundedConsuming);
        Rejects("$cl instance of document-node(element(E))", "sx-InstanceofExpr");
    }

    [Fact]
    public void InstanceOf_PlainDocumentNodeTest_IsInspection() => Accepts(". instance of document-node()", PostureSweep.GroundedMotionless);

    // ---- treat as (sx-treat-901, 902, 903)

    [Fact]
    public void Treat_IsTransmission()
    {
        Accepts(". treat as element(E)", StridingMotionless);
        Accepts("$cl treat as element()?", ClimbingMotionless);
        Accepts("$g treat as xs:string", PostureSweep.GroundedMotionless);
    }

    [Fact]
    public void Treat_OfTwoStreamedOperandsOfDifferentPostures_IsRoaming() => Rejects("($s, $cl) treat as node()*", "sx-CommaExpr");

    [Fact]
    public void Treat_DocumentNodeElementTest_OnAStreamedOperand_IsRoaming()
    {
        Rejects(". treat as document-node(element(account))", "sx-TreatExpr");
        Rejects("$s treat as document-node(element(ACCOUNT))", "sx-TreatExpr");
    }

    [Fact]
    public void Treat_DocumentNodeElementTest_OnAGroundedOperand_IsAccepted() => Accepts("$g treat as document-node(element(a))", PostureSweep.GroundedMotionless);

    [Fact]
    public void Treat_PlainDocumentNodeTest_IsTransmission() => Accepts(". treat as document-node()", StridingMotionless);

    // ---- inline functions

    [Fact]
    public void InlineFunction_IsGroundedMotionless()
    {
        Accepts("function($x) { $x + 1 }", PostureSweep.GroundedMotionless);
        Accepts("function() { $g }", PostureSweep.GroundedMotionless);
    }

    [Fact]
    public void InlineFunction_ReferringToAStreamingParameter_IsRoaming()
    {
        Rejects("function() { $s }", "sx-InlineFunction");
        Rejects("function($x) { $x + count($cl) }", "sx-InlineFunction");
    }

    [Fact]
    public void InlineFunction_ParameterShadowsAStreamingParameter() => Accepts("function($s) { $s }", PostureSweep.GroundedMotionless);

    [Fact]
    public void InlineFunction_InnerBindingShadowsAStreamingParameter() => Accepts("function() { for $s in 1 to 2 return $s }", PostureSweep.GroundedMotionless);

    // ---- map constructor (sx-map-*)

    [Fact]
    public void Map_GroundedEntries_AreGrounded() => Accepts("map { 'a': 1, 'b': 2 }", PostureSweep.GroundedMotionless);

    [Fact]
    public void Map_KeyIsAbsorption_ValueIsNavigation()
    {
        Accepts("map { . : 1 }", PostureSweep.GroundedConsuming);
        Accepts("map { 'a': . = 1 }", PostureSweep.GroundedConsuming);
        Rejects("map { 'a': . }", "sx-MapExpr");
        Rejects("map { 'a': $cl }", "sx-MapExpr");
    }

    [Fact]
    public void Map_EachEntryIsOneConsumption_WidestSweepWins()
    {
        Accepts("map { 'a': (. = 1), 'b': (. = 2) }", PostureSweep.GroundedConsuming);
        Rejects("map { . : (. = 1) }", "sx-MapExpr");
    }

    // ---- array constructors (sx-square-array-201)

    [Fact]
    public void SquareArray_MembersAreNavigation()
    {
        Accepts("[1, 2]", PostureSweep.GroundedMotionless);
        Accepts("[. = 1]", PostureSweep.GroundedConsuming);
        Rejects("[.]", "sx-SquareArray");
        Rejects("[1, $s]", "sx-SquareArray");
    }

    [Fact]
    public void SquareArray_TwoConsumingMembers_AreRoaming() => Rejects("[. = 1, . = 2]", "sx-SquareArray");

    [Fact]
    public void CurlyArray_BodyIsNavigation()
    {
        Accepts("array { }", PostureSweep.GroundedMotionless);
        Accepts("array { 1, 2 }", PostureSweep.GroundedMotionless);
        Accepts("array { . = 1 }", PostureSweep.GroundedConsuming);
        Rejects("array { $s }", "sx-CurlyArray");
    }

    // ---- lookup

    [Fact]
    public void Lookup_InputIsInspection_KeyIsAbsorption()
    {
        Accepts("$g?a", PostureSweep.GroundedMotionless);
        Accepts("$s?a", PostureSweep.GroundedMotionless);
        Accepts("$g?*", PostureSweep.GroundedMotionless);
        Accepts("$g?($s)", PostureSweep.GroundedConsuming);
        Rejects("$g?($cl)", "sx-Lookup");
        Rejects("$sc?($sc)", "sx-Lookup");
    }

    [Fact]
    public void UnaryLookup_AppliesToTheContextItem()
    {
        Accepts("?a", PostureSweep.GroundedMotionless);
        Accepts("?*", PostureSweep.GroundedMotionless, Posture.Crawling);
        Accepts("?(. = 1)", PostureSweep.GroundedConsuming);
        Rejects("?a", "sx-Lookup", Posture.Roaming);
    }

    // ---- unsupported and unknown constructs

    [Fact]
    public void Switch_HasNoRuleInChapter19_IsUnknown()
    {
        var env = NewEnv();
        var one = new Literal(Parse("1") is Literal l ? l.Value : throw new InvalidOperationException());
        var sw = new Switch(one, [new SwitchCase([one], one)], one);
        Assert.True(new PostureSweepAnalyzer().Walk(sw, Focus.Striding(UType.Element), env).IsUnknown);
        Assert.True(env.Violations.IsEmpty);
    }

    [Fact]
    public void ArgumentPlaceholder_IsUnknown() =>
        Assert.True(new PostureSweepAnalyzer().Walk(new ArgumentPlaceholder(), Focus.Striding(UType.Element), NewEnv()).IsUnknown);

    [Fact]
    public void UnknownOperand_NeverProducesAViolation()
    {
        foreach (var xp in new[] { "$u = $s", "($u, $cl, $s)", "$u | $cl", "if ($u) then $s else $cl", "for $i in $u return .", "[$u, $s]", "map { $u : $s }" })
        {
            var (r, v) = RunV(xp);
            Assert.True(r.IsUnknown || r.IsStreamable, xp);
            Assert.True(v.IsEmpty || !r.IsUnknown, xp);
        }
        Assert.True(Run("$u = $s").IsUnknown);
        Assert.True(Run("$u | $cl").IsUnknown);
    }

    // ---- free variable scan

    [Fact]
    public void ReferencesAny_IsShadowAware()
    {
        var names = new HashSet<QName> { new("", "s") };
        Assert.True(PostureSweepAnalyzer.ReferencesAny(Parse("1 + $s"), names, []));
        Assert.False(PostureSweepAnalyzer.ReferencesAny(Parse("1 + $s"), names, [new QName("", "s")]));
        Assert.False(PostureSweepAnalyzer.ReferencesAny(Parse("let $s := 1 return $s"), names, []));
        Assert.True(PostureSweepAnalyzer.ReferencesAny(Parse("let $s := $s return 1"), names, []));
        Assert.True(PostureSweepAnalyzer.ReferencesAny(Parse("(1, (2, [$s]))"), names, []));
        Assert.False(PostureSweepAnalyzer.ReferencesAny(Parse("some $s in 1 satisfies $s"), names, []));
    }

    // ---- static types (19.1)

    private static UType U(string names) => names == "None" ? UType.None : names.Split(',').Select(Enum.Parse<UType>).Aggregate(UType.None, (a, b) => a | b);

    private static UType T(string xpath, UType cit = UType.Element, bool predicate = false) =>
        StaticTypes.Infer(Parse(xpath), cit, NewEnv(), predicate);

    [Fact]
    public void StaticType_Literals()
    {
        Assert.Equal(UType.Decimal, T("1"));
        Assert.Equal(UType.String, T("'a'"));
        Assert.Equal(UType.Double, T("1e0"));
        Assert.Equal(UType.None, T("()"));
    }

    [Fact]
    public void StaticType_CommaAndIf_AreUnions()
    {
        Assert.Equal(UType.Decimal | UType.String, T("(1, 'a')"));
        Assert.Equal(UType.Decimal | UType.String, T("if (.) then 1 else 'a'"));
    }

    [Fact]
    public void StaticType_BooleanExpressions()
    {
        foreach (var xp in new[] { "1 = 2", "1 eq 2", "1 or 2", ". is .", ". instance of xs:string", "1 castable as xs:integer", "some $x in 1 satisfies $x" })
            Assert.Equal(UType.Boolean, T(xp));
    }

    [Fact]
    public void StaticType_Arithmetic_IsAtomic_OrNumericInAPredicate()
    {
        Assert.Equal(UType.Atomic, T("1 + 2"));
        Assert.Equal(UType.Numeric, T("1 + 2", predicate: true));
        Assert.Equal(UType.Atomic, T("-1"));
        Assert.Equal(UType.Numeric, T("-1", predicate: true));
    }

    [Fact]
    public void StaticType_CastTreatAndContext()
    {
        Assert.Equal(UType.Decimal, T(". cast as xs:integer"));
        Assert.Equal(UType.Element, T(". treat as element(E)"));
        Assert.Equal(UType.Node, T(". treat as node()*"));
        Assert.Equal(UType.String, T(". treat as xs:string+"));
        Assert.Equal(UType.Document, T(". treat as document-node(element(a))"));
    }

    [Fact]
    public void StaticType_ContextItemIsTheFocusType()
    {
        Assert.Equal(UType.Attribute, T(".", UType.Attribute));
        Assert.Equal(UType.Document | UType.Element, T(".", UType.Document | UType.Element));
    }

    [Fact]
    public void StaticType_ForAndLet_AreTheTypeOfTheReturn_VariablesTheTypeOfTheBinding()
    {
        Assert.Equal(UType.Decimal | UType.String, T("for $x in (1, 'a') return $x"));
        Assert.Equal(UType.String, T("let $x := 'a' return $x"));
        Assert.Equal(UType.Decimal, T("let $x := 1, $y := $x return $y"));
        Assert.Equal(UType.Any, T("$unbound"));
    }

    [Fact]
    public void StaticType_FunctionItems()
    {
        foreach (var xp in new[] { "[1]", "map { }", "function() { 1 }", "array { 1 }" }) Assert.Equal(UType.Function, T(xp));
    }

    [Fact]
    public void StaticType_Union_IsNodes_Intersect_IsTheCommonKinds()
    {
        Assert.Equal(UType.Node, T("$a | $b"));
        Assert.Equal(UType.Element, T("(. treat as element()) except $b"));
        Assert.Equal(UType.Element, T("(. treat as element()) intersect (. treat as node())"));
    }

    [Theory]
    [InlineData("child::x", "Element", "Element")]
    [InlineData("child::x", "Document", "Element")]
    [InlineData("child::x", "Attribute", "None")]
    [InlineData("child::text()", "Element", "Text")]
    [InlineData("child::attribute()", "Element", "None")]
    [InlineData("child::node()", "Element", "Element,Text,Comment,ProcessingInstruction")]
    [InlineData("@a", "Element", "Attribute")]
    [InlineData("@a", "Document", "None")]
    [InlineData("@a", "Document,Element", "Attribute")]
    [InlineData("namespace::*", "Element", "Namespace")]
    [InlineData("self::text()", "Element", "None")]
    [InlineData("self::text()", "Text,Element", "Text")]
    [InlineData("self::node()", "Attribute", "Attribute")]
    [InlineData("descendant::node()", "Document", "Element,Text,Comment,ProcessingInstruction")]
    [InlineData("descendant::node()", "Text", "None")]
    [InlineData("descendant-or-self::node()", "Document", "Document,Element,Text,Comment,ProcessingInstruction")]
    [InlineData("descendant-or-self::*", "Text", "None")]
    [InlineData("parent::node()", "Element", "Element,Document")]
    [InlineData("parent::node()", "Document", "None")]
    [InlineData("ancestor::*", "Text", "Element")]
    [InlineData("ancestor-or-self::node()", "Element", "Element,Document")]
    [InlineData("ancestor-or-self::node()", "Document", "Document")]
    [InlineData("following::*", "Document", "None")]
    [InlineData("following::*", "Element", "Element")]
    [InlineData("preceding-sibling::node()", "Element", "Element,Text,Comment,ProcessingInstruction")]
    [InlineData("following-sibling::*", "Document", "None")]
    public void StaticType_AxisStep_IsKOfTheAxisIntersectedWithTheTest(string step, string cit, string expected) =>
        Assert.Equal(U(expected), T(step, U(cit)));

    [Fact]
    public void StaticType_Path_IsTheTypeOfTheLastStep()
    {
        Assert.Equal(UType.Attribute, T("a/@b"));
        Assert.Equal(UType.Element, T("/a", UType.Attribute));
        Assert.Equal(UType.None, T("@a/b"));
        Assert.Equal(UType.Text, T("a//text()"));
    }

    [Fact]
    public void StaticType_FilterAndSimpleMap()
    {
        Assert.Equal(UType.Element, T("(. treat as element())[1]"));
        Assert.Equal(UType.Attribute, T("(. treat as element()) ! @a"));
    }

    [Fact]
    public void StaticType_FunctionCalls_DeclaredResultIntersectedWithTransmissionArguments()
    {
        Assert.Equal(UType.String, T("string(.)"));
        Assert.Equal(UType.Boolean, T("not(.)"));
        Assert.Equal(UType.Decimal, T("count(.)"));
        Assert.Equal(UType.Double, T("number(.)"));
        Assert.Equal(UType.Decimal, T("xs:integer('1')"));
        Assert.Equal(UType.Atomic, T("data(.)"));
        Assert.Equal(UType.Text, T("head(descendant::text())"));
        Assert.Equal(UType.Element | UType.Text, T("tail((descendant::text(), child::*))"));
        Assert.Equal(UType.Attribute, T("current()", UType.Attribute));
        Assert.Equal(UType.Any, T("unknown-function(1)"));
    }

    [Theory]
    [InlineData("xs:string", "String")]
    [InlineData("xs:integer", "Decimal")]
    [InlineData("xs:unsignedByte", "Decimal")]
    [InlineData("xs:NCName", "String")]
    [InlineData("xs:dayTimeDuration", "Duration")]
    [InlineData("xs:anyAtomicType", "Atomic")]
    [InlineData("xs:untypedAtomic", "UntypedAtomic")]
    [InlineData("xs:float", "Float")]
    public void StaticType_AtomicTypeNames(string name, string expected) => Assert.Equal(U(expected), T($". treat as {name}"));
}
