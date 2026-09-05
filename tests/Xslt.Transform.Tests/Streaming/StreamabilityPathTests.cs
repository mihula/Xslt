using Xslt.Transform.Streaming.Analysis;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Parsing;
using Xunit;
using Axis = Xslt.XPath.Ast.Axis;
using NodeTest = Xslt.XPath.Ast.NodeTest;
using NodeTestKind = Xslt.XPath.Ast.NodeTestKind;

namespace Xslt.Transform.Tests.Streaming;

/// <summary>
/// P6.2-A2: the path rules of the streamability analysis (XSLT 3.0 19.8.8.8 to 19.8.8.10): the axis table, axis steps and their predicates, paths with
/// the leading / and // rewrites and scanning expressions, filters, simple maps, and the pattern shape rule. The analyzer is called directly on parsed
/// XPath with a chosen focus. Predicates are paths here (their literals, comparisons and calls belong to the rules of A1 and A3).
/// </summary>
public class StreamabilityPathTests
{
    private static readonly PostureSweep StridingConsuming = new(Posture.Striding, Sweep.Consuming);
    private static readonly PostureSweep StridingMotionless = new(Posture.Striding, Sweep.Motionless);
    private static readonly PostureSweep CrawlingConsuming = new(Posture.Crawling, Sweep.Consuming);
    private static readonly PostureSweep CrawlingMotionless = new(Posture.Crawling, Sweep.Motionless);
    private static readonly PostureSweep ClimbingMotionless = new(Posture.Climbing, Sweep.Motionless);
    private static readonly PostureSweep ClimbingConsuming = new(Posture.Climbing, Sweep.Consuming);

    private static Env NewEnv() =>
        new(new Xslt.Transform.Compilation.CompileContext(new XsltCompilerOptions { ProcessorVersion = XsltProcessorVersion.Xslt30 }), new ViolationList());

    private static Xslt.XPath.Ast.Expr Parse(string xpath) => XPathParser.Parse(xpath, null, false, XPathLanguageVersion.XPath31);

    private static PostureSweep Walk(string xpath, Focus focus, out Env env)
    {
        env = NewEnv();
        return new PostureSweepAnalyzer().Walk(Parse(xpath), focus, env);
    }

    private static PostureSweep Walk(string xpath, Focus focus) => Walk(xpath, focus, out _);

    private static Posture P(string s) => Enum.Parse<Posture>(s);
    private static Sweep S(string s) => Enum.Parse<Sweep>(s);
    private static UType T(string s) => s == "None" ? UType.None : Enum.Parse<UType>(s);

    private static readonly Focus Elem = Focus.Striding(UType.Element);
    private static readonly Focus Doc = Focus.Striding(UType.Document);

    private static void AssertViolation(string xpath, Focus focus, string rule)
    {
        var r = Walk(xpath, focus, out var env);
        Assert.True(r.IsViolation, $"{xpath}: expected a violation, got {r}");
        Assert.Contains(env.Violations.Items, v => v.Rule == rule && v.Code == "XTSE3430");
    }

    // ---- the axis table as data

    [Theory]
    [InlineData("Climbing", Axis.Self, "Climbing", "Motionless")]
    [InlineData("Climbing", Axis.Parent, "Climbing", "Motionless")]
    [InlineData("Climbing", Axis.Ancestor, "Climbing", "Motionless")]
    [InlineData("Climbing", Axis.AncestorOrSelf, "Climbing", "Motionless")]
    [InlineData("Climbing", Axis.Attribute, "Striding", "Motionless")]
    [InlineData("Climbing", Axis.Namespace, "Striding", "Motionless")]
    [InlineData("Striding", Axis.Parent, "Climbing", "Motionless")]
    [InlineData("Striding", Axis.Ancestor, "Climbing", "Motionless")]
    [InlineData("Striding", Axis.AncestorOrSelf, "Climbing", "Motionless")]
    [InlineData("Striding", Axis.Self, "Striding", "Motionless")]
    [InlineData("Striding", Axis.Attribute, "Striding", "Motionless")]
    [InlineData("Striding", Axis.Namespace, "Striding", "Motionless")]
    [InlineData("Striding", Axis.Child, "Striding", "Consuming")]
    [InlineData("Crawling", Axis.Parent, "Climbing", "Motionless")]
    [InlineData("Crawling", Axis.Ancestor, "Climbing", "Motionless")]
    [InlineData("Crawling", Axis.AncestorOrSelf, "Climbing", "Motionless")]
    [InlineData("Crawling", Axis.Attribute, "Striding", "Motionless")]
    [InlineData("Crawling", Axis.Namespace, "Striding", "Motionless")]
    [InlineData("Grounded", Axis.Following, "Grounded", "Motionless")]
    [InlineData("Grounded", Axis.Child, "Grounded", "Motionless")]
    public void AxisTable_RowsIndependentOfElements(string context, object axisArg, string result, string sweep)
    {
        var axis = (Axis)axisArg;
        Assert.Equal(new PostureSweep(P(result), S(sweep)), AxisPostures.Lookup(P(context), axis, true));
        Assert.Equal(new PostureSweep(P(result), S(sweep)), AxisPostures.Lookup(P(context), axis, false));
    }

    [Theory]
    [InlineData(Axis.Descendant, true, "Crawling")]
    [InlineData(Axis.DescendantOrSelf, true, "Crawling")]
    [InlineData(Axis.Descendant, false, "Striding")]
    [InlineData(Axis.DescendantOrSelf, false, "Striding")]
    public void AxisTable_DescendantFromStriding_DependsOnWhetherElementsAreSelected(object axisArg, bool elements, string result)
    {
        var axis = (Axis)axisArg;
        Assert.Equal(new PostureSweep(P(result), Sweep.Consuming), AxisPostures.Lookup(Posture.Striding, axis, elements));
    }

    [Theory]
    [InlineData(true, "Crawling")]
    [InlineData(false, "Striding")]
    public void AxisTable_SelfFromCrawling(bool elements, string result) =>
        Assert.Equal(new PostureSweep(P(result), Sweep.Motionless), AxisPostures.Lookup(Posture.Crawling, Axis.Self, elements));

    [Fact]
    public void AxisTable_EveryOtherCombinationIsRoaming()
    {
        // 19.8.8.9: "any other combination": child/descendant/siblings/following/preceding from climbing or crawling, and the sideways axes from striding.
        Axis[] sideways = [Axis.Following, Axis.FollowingSibling, Axis.Preceding, Axis.PrecedingSibling];
        foreach (var ctx in new[] { Posture.Climbing, Posture.Striding, Posture.Crawling })
            foreach (var axis in sideways)
                Assert.True(AxisPostures.Lookup(ctx, axis, true).IsViolation, $"{ctx} {axis}");
        foreach (var ctx in new[] { Posture.Climbing, Posture.Crawling })
            foreach (var axis in new[] { Axis.Child, Axis.Descendant, Axis.DescendantOrSelf })
                Assert.True(AxisPostures.Lookup(ctx, axis, true).IsViolation, $"{ctx} {axis}");
        Assert.True(AxisPostures.Lookup(Posture.Roaming, Axis.Self, true).IsViolation);
    }

    [Fact]
    public void AxisTable_RowsAreData() => Assert.Equal(11, AxisPostures.Rows.Count);

    // ---- the static type of a step: K(axis, CIT) and the node test (19.1)

    [Theory]
    [InlineData(Axis.Child, NodeTestKind.Wildcard, "Element", "Element")]
    [InlineData(Axis.Child, NodeTestKind.Text, "Element", "Text")]
    [InlineData(Axis.Child, NodeTestKind.Text, "Text", "None")]
    [InlineData(Axis.Child, NodeTestKind.Attribute, "Element", "None")]
    [InlineData(Axis.Attribute, NodeTestKind.Wildcard, "Element", "Attribute")]
    [InlineData(Axis.Attribute, NodeTestKind.Wildcard, "Document", "None")]
    [InlineData(Axis.Parent, NodeTestKind.AnyNode, "Document", "None")]
    [InlineData(Axis.Parent, NodeTestKind.AnyNode, "Element", "Element, Document")]
    [InlineData(Axis.Descendant, NodeTestKind.AnyNode, "Document", "Element, Text, Comment, ProcessingInstruction")]
    [InlineData(Axis.DescendantOrSelf, NodeTestKind.AnyNode, "Document", "Document, Element, Text, Comment, ProcessingInstruction")]
    [InlineData(Axis.Self, NodeTestKind.Wildcard, "Text", "None")]
    [InlineData(Axis.Self, NodeTestKind.AnyNode, "Text", "Text")]
    [InlineData(Axis.Following, NodeTestKind.AnyNode, "Document", "None")]
    public void StepType_FollowsK(object axisArg, object testArg, string cit, string expected)
    {
        var axis = (Axis)axisArg; var test = (NodeTestKind)testArg;
        Assert.Equal(T(expected), AxisPostures.StepType(axis, new NodeTest(test), T(cit)));
    }

    // ---- axis steps (focus: striding element)

    [Theory]
    [InlineData("a", "Striding", "Consuming")]
    [InlineData("child::node()", "Striding", "Consuming")]
    [InlineData("text()", "Striding", "Consuming")]
    [InlineData("@x", "Striding", "Motionless")]
    [InlineData("attribute::*", "Striding", "Motionless")]
    [InlineData("namespace::*", "Striding", "Motionless")]
    [InlineData("self::*", "Striding", "Motionless")]
    [InlineData("..", "Climbing", "Motionless")]
    [InlineData("parent::*", "Climbing", "Motionless")]
    [InlineData("ancestor::x", "Climbing", "Motionless")]
    [InlineData("ancestor-or-self::*", "Climbing", "Motionless")]
    [InlineData("descendant::a", "Crawling", "Consuming")]
    [InlineData("descendant-or-self::node()", "Crawling", "Consuming")]
    [InlineData("descendant::text()", "Striding", "Consuming")]
    public void Step_FromStridingElement(string xpath, string posture, string sweep) =>
        Assert.Equal(new PostureSweep(P(posture), S(sweep)), Walk(xpath, Elem));

    [Theory]
    [InlineData("following-sibling::a")]
    [InlineData("preceding-sibling::a")]
    [InlineData("following::a")]
    [InlineData("preceding::a")]
    public void Step_SidewaysAxes_AreRoaming(string xpath) => AssertViolation(xpath, Elem, "sx-AxisStep");

    [Theory]
    [InlineData("self::*", "Climbing", "Motionless")]
    [InlineData("..", "Climbing", "Motionless")]
    [InlineData("ancestor::x", "Climbing", "Motionless")]
    [InlineData("@a", "Striding", "Motionless")]
    public void Step_FromClimbing(string xpath, string posture, string sweep) =>
        Assert.Equal(new PostureSweep(P(posture), S(sweep)), Walk(xpath, new Focus(Posture.Climbing, UType.Element)));

    [Theory]
    [InlineData("a")]
    [InlineData("descendant::a")]
    [InlineData("following::a")]
    public void Step_DownwardFromClimbing_IsRoaming(string xpath) => AssertViolation(xpath, new Focus(Posture.Climbing, UType.Element), "sx-AxisStep");

    [Fact]
    public void Step_FromCrawling()
    {
        var crawling = new Focus(Posture.Crawling, UType.Element | UType.Text);
        Assert.Equal(ClimbingMotionless, Walk("..", crawling));
        Assert.Equal(StridingMotionless, Walk("@a", crawling));
        Assert.Equal(CrawlingMotionless, Walk("self::a", crawling));      // selects elements
        Assert.Equal(StridingMotionless, Walk("self::text()", crawling)); // no element
        AssertViolation("a", crawling, "sx-AxisStep");
        AssertViolation("descendant::a", crawling, "sx-AxisStep");
    }

    [Fact]
    public void Step_GroundedContext_IsGroundedMotionless()
    {
        foreach (var x in new[] { "a", "following::a", "descendant::a[b]", "preceding-sibling::*", ".." })
            Assert.Equal(PostureSweep.GroundedMotionless, Walk(x, Focus.Grounded));
    }

    [Fact]
    public void Step_RoamingContext_IsRoaming() => AssertViolation("a", Focus.Roaming, "sx-AxisStep");

    [Theory]
    [InlineData("a")]           // a text node has no children
    [InlineData("@x")]
    [InlineData("descendant::a")]
    public void Step_ThatCanNeverSelect_IsGroundedMotionless(string xpath) =>
        Assert.Equal(PostureSweep.GroundedMotionless, Walk(xpath, Focus.Striding(UType.Text)));

    [Fact]
    public void Step_ParentOfDocument_CanNeverSelect() =>
        Assert.Equal(PostureSweep.GroundedMotionless, Walk("..", Doc));

    [Theory]
    [InlineData("descendant::section[1]")]
    [InlineData("descendant-or-self::section[$i + 1]")]
    public void Step_NumericPredicateOnDescendant_IsStridingConsuming(string xpath) =>
        Assert.Equal(StridingConsuming, Walk(xpath, Elem));

    [Fact]
    public void Step_NumericPredicateRule_NeedsAStridingContext()
    {
        // from a crawling context the descendant step is roaming anyway
        AssertViolation("descendant::section[1]", new Focus(Posture.Crawling, UType.Element), "sx-AxisStep");
    }

    // ---- predicates of a step

    [Fact]
    public void Predicate_MotionlessPredicates_KeepTheTablePosture()
    {
        Assert.Equal(StridingConsuming, Walk("a[@x]", Elem));
        Assert.Equal(StridingConsuming, Walk("a[ancestor::*]", Elem));
        Assert.Equal(StridingMotionless, Walk("self::a[@x]", Elem));
        Assert.Equal(CrawlingConsuming, Walk("descendant::a[@x]", Elem));
    }

    [Fact]
    public void Predicate_ConsumingPredicate_IsRoaming()
    {
        // 19.8.8.9 rule 5 (note: "para[title]" is not classified consuming)
        AssertViolation("a[b]", Elem, "sx-AxisStep");
        AssertViolation("descendant::a[b]", Elem, "sx-AxisStep");
    }

    [Fact]
    public void Predicate_RoamingPredicate_IsReportedOnceWhereItFails()
    {
        var r = Walk("a[following::b]", Elem, out var env);
        Assert.True(r.IsViolation);
        Assert.Single(env.Violations.Items);
        Assert.Equal("sx-AxisStep", env.Violations.Items[0].Rule);
    }

    // ---- paths (focus: striding element)

    [Theory]
    [InlineData("a/b/c", "Striding", "Consuming")]
    [InlineData("a/descendant::c", "Crawling", "Consuming")]
    [InlineData("../@status", "Striding", "Motionless")]
    [InlineData("@a/..", "Climbing", "Motionless")]
    [InlineData("a/@b", "Striding", "Consuming")]
    [InlineData("a/..", "Climbing", "Consuming")]
    public void Path_Examples(string xpath, string posture, string sweep) =>
        Assert.Equal(new PostureSweep(P(posture), S(sweep)), Walk(xpath, Elem));

    [Fact]
    public void Path_SweepIsTheWiderOfTheOperands() => Assert.Equal(ClimbingConsuming, Walk("a/..", Elem));

    [Theory]
    [InlineData("section//head", "Crawling")]               // scanning expression (19.8.8.8)
    [InlineData("self::node()//a/b", "Crawling")]
    [InlineData("descendant::a/b", "Crawling")]
    [InlineData("descendant::a/b/c", "Crawling")]
    [InlineData("section//head/@id", "Striding")]
    public void Path_ScanningExpressions_AreCrawling(string xpath, string posture) =>
        Assert.Equal(new PostureSweep(P(posture), Sweep.Consuming), Walk(xpath, Elem));

    [Theory]
    [InlineData(".//a/b")]               // relaxed (P6.2-A4): a leading "." is the context item, as in self::node()//a/b
    [InlineData("a[1]//b")]              // a//b is a/descendant::b when b has no positional predicate
    [InlineData("//a")]
    public void Path_RelaxedForTheSuite_IsCrawling(string xpath)
    {
        var focus = xpath.StartsWith("//") ? new Focus(Posture.Striding, UType.Document) : Elem;
        Assert.Equal(CrawlingConsuming, Walk(xpath, focus));
    }

    [Fact]
    public void Path_ScanningExpression_EndingInNonElementIsStriding() =>
        Assert.Equal(StridingConsuming, Walk("descendant::a/text()", Elem));

    [Theory]
    [InlineData("section//head[1]")]            // positional predicate: not a pattern
    [InlineData("section//head[b]")]            // predicate not motionless
    [InlineData("descendant::a/following-sibling::b")] // axis not allowed in a pattern
    [InlineData("a/following::b")]
    [InlineData("descendant::a/preceding::b")]
    public void Path_NotScanning_IsRoaming(string xpath) => AssertViolation(xpath, Elem, "sx-AxisStep");

    [Fact]
    public void Path_ReportsOneViolation()
    {
        var r = Walk("a[b]/c/d", Elem, out var env);
        Assert.True(r.IsViolation);
        Assert.Single(env.Violations.Items);
    }

    [Fact]
    public void Path_FromGroundedFocus_IsGrounded() =>
        Assert.Equal(PostureSweep.GroundedMotionless, Walk("a//b/following-sibling::*", Focus.Grounded));

    [Fact]
    public void Path_ExpressionStep_IsAssessedInTheFocusOfThePrefix()
    {
        // a/(b | c): the union rule (A1) in the focus of `a`; accepted
        var r = Walk("a/(b | c)", Elem);
        Assert.False(r.IsViolation);
        // a/following::b is still the axis rule
        AssertViolation("a/(following::b | c)", Elem, "sx-AxisStep");
    }

    [Fact]
    public void Path_StartingWithAComma_ThenAChildStep_IsRoaming()
    {
        // sx-comma-201: ($extraItem, //ITEM)/PRICE: the comma is only transmission, //ITEM is crawling, the child step from a crawling
        // context is roaming and the left side is not a scanning expression
        AssertViolation("($extraItem, //ITEM)/PRICE", Doc, "sx-AxisStep");
        // a grounded start is fine
        Assert.Equal(PostureSweep.GroundedMotionless, Walk("($extraItem, $other)/PRICE", Doc));
    }

    [Fact]
    public void Predicate_ComparisonsAreAssessedWithTheRulesOfA1()
    {
        Assert.Equal(StridingConsuming, Walk("a[@x = 'y']", Elem));   // an attribute has no subtree: motionless
        AssertViolation("a[. = 'y']", Elem, "sx-AxisStep");           // the string value of the element is absorbed: consuming
        AssertViolation("a[b = 'y']", Elem, "sx-AxisStep");
    }

    // ---- leading / and //

    [Fact]
    public void LeadingSlash_InADocumentStridingContext_IsDropped()
    {
        Assert.Equal(StridingConsuming, Walk("/a", Doc));
        Assert.Equal(StridingMotionless, Walk("/", Doc));
        Assert.Equal(CrawlingConsuming, Walk("//a", Doc));
        Assert.Equal(CrawlingConsuming, Walk("//a/b", Doc));
        Assert.Equal(CrawlingConsuming, Walk("/descendant::a", Doc));
        Assert.Equal(StridingConsuming, Walk("//text()", Doc));
        Assert.Equal(StridingConsuming, Walk("//a/@id", Doc));
    }

    [Fact]
    public void LeadingSlash_InAnElementContext_IsClimbingAndSoNothingGoesDown()
    {
        Assert.Equal(ClimbingMotionless, Walk("/", Elem));
        AssertViolation("/a", Elem, "sx-AxisStep");
        AssertViolation("//a", Elem, "sx-AxisStep");
        AssertViolation("/a", new Focus(Posture.Striding, UType.Document | UType.Element), "sx-AxisStep"); // not statically a document node
    }

    [Fact]
    public void LeadingSlash_GroundedAndRoaming()
    {
        Assert.Equal(PostureSweep.GroundedMotionless, Walk("//a", Focus.Grounded));
        AssertViolation("/a", Focus.Roaming, "sx-Path");
    }

    [Theory]
    [InlineData("//a[1]")]
    [InlineData("//a/following-sibling::b")]
    [InlineData("//a[b]")]
    public void LeadingDoubleSlash_NotScanning_IsRoaming(string xpath) => AssertViolation(xpath, Doc, "sx-AxisStep");

    // ---- filter

    [Fact]
    public void Filter_CrawlingBaseWithNumericPredicate_IsStriding()
    {
        // 19.8.8.10 rule 1: (//x)[3], (//x)[$i+1], (//x)[1 to 5]
        Assert.Equal(StridingConsuming, Walk("(descendant::x)[3]", Elem));
        Assert.Equal(StridingConsuming, Walk("(descendant::x)[$i + 1]", Elem));
        Assert.Equal(StridingConsuming, Walk("(descendant::x)[1 to 5]", Elem));
        Assert.Equal(StridingConsuming, Walk("(//x)[3]", Doc));
    }

    [Fact]
    public void Filter_MotionlessPredicate_KeepsTheBase()
    {
        Assert.Equal(CrawlingConsuming, Walk("(descendant::x)[@y]", Elem));
        Assert.Equal(StridingConsuming, Walk("(a)[@x]", Elem));
    }

    [Fact]
    public void Filter_NonMotionlessPredicate_IsRoaming()
    {
        AssertViolation("(a)[b]", Elem, "sx-Filter");                // consuming predicate on a striding base
        AssertViolation("(descendant::x)[y]", Elem, "sx-AxisStep"); // child step from the crawling base fails inside the predicate
    }

    [Fact]
    public void Filter_GroundedBase_HasNoRestriction() =>
        Assert.Equal(PostureSweep.GroundedMotionless, Walk("(a)[b]", Focus.Grounded));

    // ---- simple map

    [Theory]
    [InlineData("a ! @b", "Striding", "Consuming")]
    [InlineData("a ! b", "Striding", "Consuming")]
    [InlineData("a ! ..", "Climbing", "Consuming")]
    [InlineData("@a ! ..", "Climbing", "Motionless")]
    [InlineData("self::* ! ancestor::*", "Climbing", "Motionless")]
    public void SimpleMap_PostureOfTheRightWithTheFocusOfTheLeft(string xpath, string posture, string sweep) =>
        Assert.Equal(new PostureSweep(P(posture), S(sweep)), Walk(xpath, Elem));

    [Fact]
    public void SimpleMap_RightOperandIsAssessedInTheLeftFocus()
    {
        AssertViolation("descendant::a ! b", Elem, "sx-AxisStep"); // child from a crawling focus
        AssertViolation("a ! following::b", Elem, "sx-AxisStep");
        Assert.Equal(CrawlingConsuming, Walk("a ! descendant::b", Elem));
    }

    // ---- patterns (19.8.10) and the scanning test they share

    private static Tri Motionless(string pattern, Env? env = null)
    {
        env ??= NewEnv();
        return PatternShape.IsMotionlessPattern(Parse(pattern), new PostureSweepAnalyzer(), env);
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/*")]
    [InlineData("//p/text()")]
    [InlineData("a/b")]
    [InlineData("@price")]
    [InlineData("p[@status]")]
    [InlineData("p[ancestor::*]")]
    [InlineData("p[ancestor::*[@xml:lang]]")]
    [InlineData("a//b")]
    [InlineData("a | b/c")]
    public void Pattern_Motionless(string pattern) => Assert.Equal(Tri.Yes, Motionless(pattern));

    [Theory]
    [InlineData("p[b]")]                       // child step in the predicate consumes
    [InlineData("p[1]")]                       // positional
    [InlineData("p[last()]")]
    [InlineData("p[position() = 2]")]
    [InlineData("p[count(b)]")]                // numeric type
    [InlineData("p[preceding-sibling::p]")]    // roaming
    [InlineData("id('x')/p")]                  // rooted path
    [InlineData("$doc//p")]
    [InlineData("a/following-sibling::b")]     // axis that a pattern cannot have
    public void Pattern_NotMotionless(string pattern) => Assert.Equal(Tri.No, Motionless(pattern));

    [Fact]
    public void Pattern_ReferenceToAStreamingVariable_IsNotMotionless()
    {
        var env = NewEnv();
        env.Variables[new Xslt.XPath.Xdm.QName("", "s")] = StridingConsuming;
        Assert.Equal(Tri.No, Motionless("p[@a = $s]", env));
        Assert.Equal(Tri.Yes, Motionless("p[@a]", env));
    }

    [Fact]
    public void Pattern_UnknownPredicate_IsUnknown_NotAViolation() =>
        Assert.Equal(Tri.Unknown, Motionless("p[foo(@a)]"));

    [Theory]
    [InlineData("p[@status = 'red']", "Yes")]
    [InlineData("p[@class or @style]", "Yes")]
    [InlineData("p[. = 'Introduction']", "No")]  // the string value is absorbed
    [InlineData("p[preceding-sibling::p[1] = '']", "No")]
    public void Pattern_PredicatesWithComparisons(string pattern, string expected) => Assert.Equal(Enum.Parse<Tri>(expected), Motionless(pattern));

    [Fact]
    public void Pattern_AssessmentDoesNotReportViolations()
    {
        var env = NewEnv();
        Assert.Equal(Tri.No, Motionless("p[following::b]", env));
        Assert.True(env.Violations.IsEmpty);
    }
    // P6.4b: the expanded name of a namespace node has no namespace, so a name test in a namespace never selects on the namespace axis.
    [Theory]
    [InlineData("namespace::Q{http://example.com}foo")]
    [InlineData("namespace::Q{http://example.com}*")]
    [InlineData("a/namespace::Q{http://example.com}foo/following::b")]
    public void NamespaceAxis_NameTestInNamespaceSelectsNothing(string xpath)
    {
        var r = Walk(xpath, Elem, out var env);
        Assert.False(r.IsViolation, xpath);
        Assert.True(env.Violations.IsEmpty);
        Assert.True(r.IsGrounded, $"{xpath}: {r}");
    }

    [Theory]
    [InlineData("namespace::foo")]
    [InlineData("namespace::*")]
    [InlineData("namespace::*:foo")]
    public void NamespaceAxis_UnqualifiedNameTestStillSelectsNamespaceNodes(string xpath) => Assert.Equal(StridingMotionless, Walk(xpath, Elem));
}
