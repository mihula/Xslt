using Xslt.Transform.Compilation;
using Xslt.Transform.Streaming.Analysis;
using Xslt.XPath.Ast;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Parsing;
using Xslt.XPath.Xdm;
using Xunit;

namespace Xslt.Transform.Tests.Streaming;

/// <summary>
/// P6.2-A3: the function call rules of XSLT 3.0 19.8.8.11 to 19.8.8.15 and 19.8.9 (docs/streaming-analysis.md 1.3, 1.5), called on the analyzer with
/// given operand values (the operand walkers of A1/A2 are separate). Served H tests: sf-avg-90x, sf-boolean-901, sf-count-901, sf-current-901 to 905,
/// sf-empty-901, sf-exists-901, sf-filter-001, sf-innermost-901, sf-max-90x, sf-min-90x, sf-not-901, sf-reverse-901, sf-sum-90x, sx-fcall-026.
/// </summary>
public class FunctionCallRulesTests
{
    private static readonly PostureSweep SM = new(Posture.Striding, Sweep.Motionless);
    private static readonly PostureSweep SC = new(Posture.Striding, Sweep.Consuming);
    private static readonly PostureSweep CC = new(Posture.Crawling, Sweep.Consuming);
    private static readonly PostureSweep Clm = new(Posture.Climbing, Sweep.Motionless);
    private static readonly PostureSweep GM = PostureSweep.GroundedMotionless;
    private static readonly PostureSweep GC = PostureSweep.GroundedConsuming;
    private static readonly Focus Striding = Focus.Striding(UType.Element);
    private const string FnNs = "http://www.w3.org/2005/xpath-functions";

    private static StaticNamespaces Ns() => new StaticNamespaces().Add("f", "urn:f").Add("ex", "urn:ext");
    private static Expr P(string xpath) => XPathParser.Parse(xpath, Ns(), version: XPathLanguageVersion.XPath31);
    private static FunctionCall Call(string xpath) => Assert.IsType<FunctionCall>(P(xpath));
    private static Env NewEnv() => new(new CompileContext(new XsltCompilerOptions { ProcessorVersion = XsltProcessorVersion.Xslt30 }), new ViolationList());
    private static readonly PostureSweepAnalyzer A = new();

    private static PostureSweep Apply(string xpath, Focus focus, params PostureSweep[] args) => new PostureSweepAnalyzer().ApplyFunctionCall(Call(xpath), args, focus, NewEnv());
    private static PostureSweep Apply(string xpath, params PostureSweep[] args) => Apply(xpath, Striding, args);

    // ---- built-in functions through the table (19.8.9)

    [Theory]
    [InlineData("count(x)", "Striding", "Consuming", "GroundedConsuming")]       // sf-count-901 style operand: count(a/b/c) is grounded consuming
    [InlineData("count(x)", "Striding", "Motionless", "GroundedMotionless")]
    [InlineData("exists(x)", "Striding", "Consuming", "GroundedConsuming")]       // sf-exists-901
    [InlineData("empty(x)", "Striding", "Consuming", "GroundedConsuming")]        // sf-empty-901
    [InlineData("boolean(x)", "Striding", "Consuming", "GroundedConsuming")]      // sf-boolean-901, sf-not-901
    [InlineData("not(x)", "Striding", "Consuming", "GroundedConsuming")]
    [InlineData("count(x)", "Climbing", "Motionless", "GroundedMotionless")]      // inspection of a climbing node is fine
    [InlineData("name(x)", "Climbing", "Motionless", "GroundedMotionless")]
    public void Inspection_UsesTheOperandSweep(string xpath, string p, string s, string expected)
    {
        var r = Apply(xpath, new PostureSweep(Enum.Parse<Posture>(p), Enum.Parse<Sweep>(s)));
        Assert.Equal(expected == "GroundedConsuming" ? GC : GM, r);
    }

    [Theory]
    [InlineData("sum(x)")]            // sf-sum-901
    [InlineData("avg(x)")]            // sf-avg-901
    [InlineData("max(x)")]            // sf-max-901
    [InlineData("min(x)")]            // sf-min-901
    [InlineData("string(x)")]
    [InlineData("string-join(x, ',')")]
    [InlineData("data(x)")]
    [InlineData("copy-of(x)")]
    [InlineData("snapshot(x)")]
    [InlineData("distinct-values(x)")]
    [InlineData("deep-equal(x, 1)")]
    [InlineData("xs:integer(x)")]     // constructor function: absorption
    public void DefaultAbsorption_ConsumesAStridingOperand_GroundedResult(string xpath) => Assert.Equal(GC, Apply(xpath, SM, GM));

    [Fact]
    public void Absorption_OfAClimbingNode_IsFreeRanging() // sf-current-901: string(current()) absorbs a climbing node
    {
        Assert.Equal(PostureSweep.NotStreamable, Apply("string(x)", Clm));
        Assert.Equal(PostureSweep.NotStreamable, Apply("sum(x)", Clm));
    }

    [Fact]
    public void Absorption_OfAnAttributeOrText_IsInspection()
    {
        // @a and text() cannot have children: the absorption adjusts to inspection (19.8.1), so two of them do not conflict.
        Assert.Equal(GM, Apply("concat(@a, @b)", SM, SM));
        Assert.Equal(GM, Apply("string(@a)", SM));
        Assert.Equal(PostureSweep.NotStreamable, Apply("concat(a, b)", SC, SC));
    }

    [Fact]
    public void TwoConsumingOperands_AreNotStreamable() => Assert.Equal(PostureSweep.NotStreamable, Apply("concat(a, b)", SM, SM));

    [Fact]
    public void ConsumingOperandWithGroundedOnes_IsGroundedConsuming() => Assert.Equal(GC, Apply("concat(a, 'x')", SM, GM));

    [Fact]
    public void ArgumentFreeRanging_PropagatesRoaming() =>
        Assert.Equal(PostureSweep.NotStreamable, Apply("count(x)", PostureSweep.NotStreamable));

    [Fact]
    public void UnknownArgument_GivesUnknown() => Assert.Equal(PostureSweep.Unknown, Apply("count(x)", PostureSweep.Unknown));

    [Theory]
    [InlineData("head(x)", "Striding", "Striding")]
    [InlineData("head(x)", "Crawling", "Striding")]       // at most one result: crawling becomes striding (19.8.1)
    [InlineData("zero-or-one(x)", "Crawling", "Striding")]
    [InlineData("exactly-one(x)", "Crawling", "Striding")]
    [InlineData("tail(x)", "Crawling", "Crawling")]
    [InlineData("tail(x)", "Striding", "Striding")]
    [InlineData("subsequence(x, 2)", "Striding", "Striding")]
    [InlineData("remove(x, 1)", "Striding", "Striding")]
    [InlineData("unordered(x)", "Striding", "Striding")]
    [InlineData("one-or-more(x)", "Striding", "Striding")]
    [InlineData("outermost(x)", "Crawling", "Striding")]  // outermost nodes are peers
    [InlineData("outermost(x)", "Striding", "Striding")]
    [InlineData("outermost(x)", "Climbing", "Climbing")]
    public void Transmission_KeepsThePostureOfTheOperand(string xpath, string p, string expected)
    {
        var args = xpath.Contains(',') ? new[] { new PostureSweep(Enum.Parse<Posture>(p), Sweep.Consuming), GM } : [new PostureSweep(Enum.Parse<Posture>(p), Sweep.Consuming)];
        var r = Apply(xpath, args);
        Assert.Equal(Enum.Parse<Posture>(expected), r.Posture);
        Assert.Equal(Sweep.Consuming, r.Sweep);
    }

    [Fact]
    public void InsertBefore_TwoStridingMotionlessSequences_StaysStridingMotionless() =>
        Assert.Equal(SM, Apply("insert-before(a, 1, b)", SM, GM, SM));

    [Fact]
    public void InsertBefore_TwoConsumingSequences_AreNotStreamable() =>
        Assert.Equal(PostureSweep.NotStreamable, Apply("insert-before(a, 1, b)", SC, GM, SC));

    [Fact]
    public void Trace_TwoArguments_TransmitsTheFirst_OneArgumentAbsorbs()
    {
        Assert.Equal(SC, Apply("trace(x, 'l')", SC, GM));
        Assert.Equal(GC, Apply("trace(x)", SM));
    }

    [Theory]
    [InlineData("reverse(x)")]    // sf-reverse-901
    [InlineData("innermost(x)")]  // sf-innermost-901
    [InlineData("sort(x)")]
    [InlineData("filter(x, f:g#1)")]  // sf-filter-001
    [InlineData("fold-right(x, 0, f:g#2)")]
    [InlineData("path(x)")]
    public void Navigation_OfAStreamedOperand_IsNotStreamable(string xpath)
    {
        int n = Call(xpath).Args.Length;
        var args = Enumerable.Repeat(GM, n).ToArray();
        args[0] = SM;
        Assert.Equal(PostureSweep.NotStreamable, Apply(xpath, args));
        args[0] = GC; // a grounded sequence (copy-of, snapshot results) is fine
        Assert.Equal(GC, Apply(xpath, args));
        args[0] = Clm;
        Assert.Equal(PostureSweep.NotStreamable, Apply(xpath, args));
    }

    [Fact]
    public void Reverse_OfGroundedValuesFromClimbingNodes_IsFine() =>
        Assert.Equal(GM, Apply("reverse(x)", GM)); // reverse(ancestor::*/name()): the operand is a grounded string sequence

    [Fact]
    public void MapAndArrayFunctions_InspectTheContainer()
    {
        Assert.Equal(GM, Apply("map:size(x)", SM));
        Assert.Equal(GC, Apply("map:get(x, 'k')", SC, GM));
        Assert.Equal(PostureSweep.NotStreamable, Apply("map:entry('k', x)", GM, SM)); // map:entry key A, value N
        Assert.Equal(PostureSweep.NotStreamable, Apply("array:append(x, y)", GM, SM));
    }

    // ---- implicit context operands

    [Theory]
    [InlineData("string()", "Element", "Striding", "Consuming")]        // string(.): absorption of an element
    [InlineData("string()", "Attribute", "Striding", "Motionless")]     // absorption of an attribute is inspection
    [InlineData("name()", "Element", "Striding", "Motionless")]
    [InlineData("local-name()", "Element", "Climbing", "Motionless")]
    [InlineData("string-length()", "Element", "Striding", "Consuming")]
    [InlineData("normalize-space()", "Element", "Striding", "Consuming")]
    [InlineData("string()", "Element", "Climbing", "Roaming")]
    [InlineData("string()", "Element", "Grounded", "Motionless")]
    [InlineData("lang('en')", "Element", "Striding", "Motionless")]    // lang(x) is lang(x, .) with . inspected
    [InlineData("id('a')", "Element", "Striding", "Roaming")]          // id(x) is id(x, .): . is navigation
    [InlineData("id('a')", "Element", "Grounded", "Motionless")]
    [InlineData("key('k', 'v')", "Element", "Striding", "Roaming")]    // key(x, y) is key(x, y, /): / is navigation
    public void ImplicitContextOperand(string xpath, string type, string posture, string expected)
    {
        var call = Call(xpath);
        var args = call.Args.Select(_ => GM).ToArray();
        var focus = new Focus(Enum.Parse<Posture>(posture), Enum.Parse<UType>(type));
        var r = new PostureSweepAnalyzer().ApplyFunctionCall(call, args, focus, NewEnv());
        switch (expected)
        {
            case "Roaming": Assert.Equal(PostureSweep.NotStreamable, r); break;
            case "Consuming": Assert.Equal(GC, r); break;
            default: Assert.Equal(GM, r); break;
        }
    }

    [Fact]
    public void UnparsedEntityUri_InspectsTheImplicitRoot_WhichIsClimbing() =>
        Assert.Equal(GM, new PostureSweepAnalyzer().ApplyFunctionCall(Call("unparsed-entity-uri('e')"), [GM], Striding, NewEnv()));

    [Fact]
    public void KeyWithRootOfAStridingDocument_IsNavigationOfAStreamedNode()
    {
        // In a striding document context the implicit / is the context itself: navigation of a streamed node is still not streamable.
        var r = new PostureSweepAnalyzer().ApplyFunctionCall(Call("key('k', 'v')"), [GM, GM], Focus.Striding(UType.Document), NewEnv());
        Assert.Equal(PostureSweep.NotStreamable, r);
    }

    // ---- last, position

    [Theory]
    [InlineData("Striding", false)]
    [InlineData("Crawling", false)]
    [InlineData("Roaming", false)]
    [InlineData("Climbing", true)]
    [InlineData("Grounded", true)]
    public void Last_IsOnlyStreamableWithAGroundedOrClimbingContext(string posture, bool ok)
    {
        var r = new PostureSweepAnalyzer().ApplyFunctionCall(Call("last()"), [], new Focus(Enum.Parse<Posture>(posture), UType.Element), NewEnv());
        Assert.Equal(ok ? GM : PostureSweep.NotStreamable, r);
    }

    [Theory]
    [InlineData("Striding")] [InlineData("Climbing")] [InlineData("Grounded")]
    public void Position_IsGroundedMotionless(string posture) =>
        Assert.Equal(GM, new PostureSweepAnalyzer().ApplyFunctionCall(Call("position()"), [], new Focus(Enum.Parse<Posture>(posture), UType.Element), NewEnv()));

    [Fact]
    public void CurrentGroupingKeyAndMergeFunctions_AreGroundedMotionless()
    {
        foreach (var x in new[] { "current-grouping-key()", "current-merge-key()", "current-merge-group()", "current-merge-group('s')" })
            Assert.Equal(GM, Apply(x, [.. Call(x).Args.Select(_ => GM)]));
    }

    // ---- current()

    [Fact]
    public void Current_InAPattern_IsClimbingMotionless()
    {
        var a = new PostureSweepAnalyzer();
        Assert.Equal(Clm, a.WalkOutermost(P("current()"), Striding, NewEnv(), isPattern: true));
    }

    [Fact]
    public void Current_InAPattern_AbsorbedIsFreeRanging_InspectedIsFine() // sf-current-901..905 (string(current()), current()='x') versus namespace-uri(current())
    {
        var a = new PostureSweepAnalyzer();
        Assert.Equal(PostureSweep.NotStreamable, a.WalkOutermost(P("string(current())"), Striding, NewEnv(), isPattern: true));
        Assert.Equal(PostureSweep.NotStreamable, a.WalkOutermost(P("data(current())"), Striding, NewEnv(), isPattern: true)); // sf-current-904
        Assert.Equal(GM, a.WalkOutermost(P("namespace-uri(current())"), Striding, NewEnv(), isPattern: true));
        Assert.Equal(GM, a.WalkOutermost(P("node-name(current())"), Striding, NewEnv(), isPattern: true));
    }

    [Fact]
    public void Current_WithAGroundedOutermostContext_IsGrounded() =>
        Assert.Equal(GM, new PostureSweepAnalyzer().WalkOutermost(P("current()"), Focus.Grounded, NewEnv()));

    [Fact]
    public void Current_Outermost_TakesTheContextPostureOfTheCall()
    {
        var a = new PostureSweepAnalyzer();
        Assert.Equal(SM, a.WalkOutermost(P("current()"), Striding, NewEnv()));
        Assert.Equal(GC, a.WalkOutermost(P("string(current())"), Striding, NewEnv())); // sf-current-901 variant without the predicate: the striding node is consumed once
    }

    [Fact]
    public void Current_WithoutAnOutermostScope_IsUnknownUnlessGrounded()
    {
        Assert.Equal(PostureSweep.Unknown, Apply("current()", Striding));
        Assert.Equal(GM, Apply("current()", Focus.Grounded));
    }

    [Fact]
    public void Current_InsideAHigherOrderOperand_IsClimbing()
    {
        // The rule needs the path from the call to the outermost expression: a predicate is a higher-order operand.
        var root = P("a[string(current()) = 'x']");
        var call = FindCall(root, "current");
        Assert.True(CallSupport.HigherOrderOnPath(root, call));
        var a = new PostureSweepAnalyzer();
        using var scope = a.EnterScope(root, Striding);
        Assert.Equal(Clm, a.ApplyFunctionCall(call, [], Striding, NewEnv()));
    }

    [Fact]
    public void Current_OutsideAHigherOrderOperand_UsesTheCallsContext()
    {
        var root = P("string(current())");
        var call = FindCall(root, "current");
        Assert.False(CallSupport.HigherOrderOnPath(root, call));
        var a = new PostureSweepAnalyzer();
        using var scope = a.EnterScope(root, Striding);
        Assert.Equal(SM, a.ApplyFunctionCall(call, [], Striding, NewEnv()));
    }

    [Theory]
    [InlineData("a/b[current()]", true)]
    [InlineData("a ! current()", true)]
    [InlineData("(a, b)[current()]", true)]
    [InlineData("for $x in a return current()", true)]
    [InlineData("some $x in a satisfies current()", true)]
    [InlineData("function() { current() }", true)]
    [InlineData("string(current())", false)]
    [InlineData("if (current()) then 1 else 2", false)]
    [InlineData("a/current()", true)]
    [InlineData("let $x := current() return $x", false)]
    public void HigherOrderOnPath_FollowsTheOperandRoles(string xpath, bool expected)
    {
        var root = P(xpath);
        Assert.Equal(expected, CallSupport.HigherOrderOnPath(root, FindCall(root, "current")));
    }

    [Fact]
    public void HigherOrderOnPath_NotFound_IsNull() => Assert.Null(CallSupport.HigherOrderOnPath(P("a"), Call("current()")));

    // ---- current-group

    [Fact]
    public void CurrentGroup_TakesTheSelectOfTheGroupingInstruction()
    {
        var call = Call("current-group()");
        var a = new PostureSweepAnalyzer();
        using (a.EnterScope(call, Striding, site: new CallSiteContext(SC, GroupBodyDirect: true)))
            Assert.Equal(SC, a.ApplyFunctionCall(call, [], Striding, NewEnv()));
        using (a.EnterScope(call, Striding, site: new CallSiteContext(SC, GroupBodyDirect: false)))
            Assert.Equal(PostureSweep.NotStreamable, a.ApplyFunctionCall(call, [], Striding, NewEnv()));
        Assert.Equal(PostureSweep.Unknown, a.ApplyFunctionCall(call, [], Striding, NewEnv())); // no site information: A4 has not supplied it
    }

    [Fact]
    public void CurrentGroup_InAPredicate_IsNotStreamable()
    {
        var root = P("a[current-group()]");
        var call = FindCall(root, "current-group");
        var a = new PostureSweepAnalyzer();
        using var scope = a.EnterScope(root, Striding, site: new CallSiteContext(SC, GroupBodyDirect: true));
        Assert.Equal(PostureSweep.NotStreamable, a.ApplyFunctionCall(call, [], Striding, NewEnv()));
    }

    // ---- accumulator-before and accumulator-after

    [Fact]
    public void AccumulatorBefore_NeedsAMotionlessName()
    {
        Assert.Equal(GM, Apply("accumulator-before('a')", GM));
        Assert.Equal(PostureSweep.NotStreamable, Apply("accumulator-before('a')", SM));
        Assert.Equal(PostureSweep.Unknown, Apply("accumulator-before('a')", PostureSweep.Unknown));
    }

    private static PostureSweep AfterWith(AccumulatorAfterPosition? pos, Focus focus, PostureSweep name)
    {
        var call = Call("accumulator-after('a')");
        var a = new PostureSweepAnalyzer();
        using var scope = a.EnterScope(call, focus, site: pos == null ? null : new CallSiteContext(AccumulatorAfter: pos));
        return a.ApplyFunctionCall(call, [name], focus, NewEnv());
    }

    [Fact]
    public void AccumulatorAfter_SweepRule()
    {
        var seq = new AccumulatorAfterPosition(AccumulatorRulePhase.None, true, true, false);
        Assert.Equal(PostureSweep.NotStreamable, AfterWith(seq, Striding, SC));                                   // name not motionless
        Assert.Equal(GM, AfterWith(seq, Focus.Grounded, GM));                                                      // grounded context
        Assert.Equal(GM, AfterWith(seq, Focus.Striding(UType.Attribute), GM));                                     // context cannot have children
        Assert.Equal(PostureSweep.Unknown, AfterWith(null, Striding, GM));                                         // no instruction position from A4
        Assert.Equal(PostureSweep.NotStreamable, AfterWith(seq with { Rule = AccumulatorRulePhase.Start }, Striding, GM));
        Assert.Equal(GM, AfterWith(seq with { Rule = AccumulatorRulePhase.End }, Striding, GM));
        Assert.Equal(PostureSweep.NotStreamable, AfterWith(seq with { InSequenceConstructor = false }, Striding, GM));
        Assert.Equal(PostureSweep.NotStreamable, AfterWith(seq with { SameFocusContainer = false }, Striding, GM));
        Assert.Equal(GC, AfterWith(seq, Striding, GM));                                                            // nothing consumed it before: consuming (error-3420a)
        Assert.Equal(GM, AfterWith(seq with { PrecedingSiblingConsuming = true }, Striding, GM));                  // a consuming preceding sibling
    }

    [Fact]
    public void AccumulatorAfter_NextToCopyOf_IsNotStreamable_ErrorTest3420a()
    {
        // accumulator-after consuming plus an xsl:copy-of (consuming) in one sequence constructor: two potentially consuming operands.
        var after = AfterWith(new AccumulatorAfterPosition(AccumulatorRulePhase.None, true, true, false), Striding, GM);
        Assert.Equal(PostureSweep.NotStreamable, GeneralRules.Apply([new Operand(after, Usage.Transmission), new Operand(GC, Usage.Transmission)]));
    }

    // ---- root()

    [Fact]
    public void Root_Rules()
    {
        Assert.Equal(SM, new PostureSweepAnalyzer().ApplyFunctionCall(Call("root()"), [], Focus.Striding(UType.Document), NewEnv()));
        Assert.Equal(Clm, new PostureSweepAnalyzer().ApplyFunctionCall(Call("root()"), [], Striding, NewEnv()));
        Assert.Equal(GM, new PostureSweepAnalyzer().ApplyFunctionCall(Call("root()"), [], Focus.Grounded, NewEnv()));
        Assert.Equal(PostureSweep.NotStreamable, new PostureSweepAnalyzer().ApplyFunctionCall(Call("root()"), [], Focus.Roaming, NewEnv()));
        Assert.Equal(Clm, Apply("root(x)", SM));
        Assert.Equal(PostureSweep.Unknown, Apply("root(x)", PostureSweep.Unknown));
        Assert.Equal(PostureSweep.NotStreamable, Apply("string(root(x))", Focus.Striding(UType.Element), Clm)); // absorbing a climbing root
    }

    // ---- fold-left, for-each, for-each-pair

    private static InlineFunction Inline(params SequenceType?[] types) =>
        new(types.Select((t, i) => new FunctionParam(new QName("", "p" + i), t)).ToArray(), null, new ContextItem());

    private static readonly SequenceType XsInteger = new(new QName(StaticNamespaces.XPathFunctionsNamespace, "integer"), null, ' ');
    private static readonly SequenceType ElementType = new(null, NodeTestKind.Element, ' ');
    private static readonly SequenceType AnyItems = new(null, null, '*', IsAnyItem: true);

    private PostureSweep ApplyCall(string name, Expr[] args, PostureSweep[] values, Focus? focus = null, Func<QName, int, UserFunctionInfo?>? find = null)
    {
        var a = new PostureSweepAnalyzer { FindStylesheetFunction = find };
        return a.ApplyFunctionCall(new FunctionCall(new QName(FnNs, name), args), values, focus ?? Striding, NewEnv());
    }

    [Fact]
    public void FoldLeft_UsageFollowsTheSecondParameterOfTheFunction()
    {
        var seq = new ContextItem();
        Assert.Equal(GC, ApplyCall("fold-left", [seq, new ContextItem(), Inline(XsInteger, XsInteger)], [SM, GM, GM]));   // atomic: absorption
        Assert.Equal(PostureSweep.NotStreamable, ApplyCall("fold-left", [seq, new ContextItem(), Inline(XsInteger, ElementType)], [SM, GM, GM])); // node type: navigation
        Assert.Equal(PostureSweep.NotStreamable, ApplyCall("fold-left", [seq, new ContextItem(), Inline(XsInteger, null)], [SM, GM, GM]));       // item()*: navigation
        Assert.Equal(GM, ApplyCall("fold-left", [seq, new ContextItem(), Inline(XsInteger, XsInteger)], [GM, GM, GM]));
    }

    [Fact]
    public void FoldLeft_UnknownFunctionSignature_IsUnknownForAStreamedSequenceOnly()
    {
        var f = new NamedFunctionRef(new QName("urn:x", "g"), 2);
        Assert.Equal(PostureSweep.Unknown, ApplyCall("fold-left", [new ContextItem(), new ContextItem(), f], [SM, GM, GM]));
        Assert.Equal(GM, ApplyCall("fold-left", [new ContextItem(), new ContextItem(), f], [GM, GM, GM]));
        Assert.Equal(GC, ApplyCall("fold-left", [new ContextItem(), new ContextItem(), new NamedFunctionRef(new QName("urn:x", "g"), 2)], [SM, GM, GM],
            find: (_, _) => new UserFunctionInfo([XsInteger, XsInteger], null)));
    }

    [Fact]
    public void ForEach_UsageFollowsTheParameterOfTheFunction()
    {
        Assert.Equal(GC, ApplyCall("for-each", [new ContextItem(), Inline(XsInteger)], [SM, GM]));
        Assert.Equal(PostureSweep.NotStreamable, ApplyCall("for-each", [new ContextItem(), Inline(AnyItems)], [SM, GM]));
        Assert.Equal(GM, ApplyCall("for-each", [new ContextItem(), Inline(new SequenceType(null, null, ' ', Function: new FunctionTypeSpec(null, null)))], [SM, GM])); // function(*): inspection
    }

    [Fact]
    public void ForEachPair_EachSequenceUsesItsOwnParameter()
    {
        Assert.Equal(GC, ApplyCall("for-each-pair", [new ContextItem(), new ContextItem(), Inline(XsInteger, XsInteger)], [SM, GM, GM]));
        Assert.Equal(PostureSweep.NotStreamable, ApplyCall("for-each-pair", [new ContextItem(), new ContextItem(), Inline(XsInteger, ElementType)], [GM, SM, GM]));
        Assert.Equal(GC, ApplyCall("for-each-pair", [new ContextItem(), new ContextItem(), Inline(XsInteger, ElementType)], [SM, GM, GM]));
    }

    // ---- constructors, extension and stylesheet functions

    [Fact]
    public void ExtensionFunction_IsUnknown() => Assert.Equal(PostureSweep.Unknown, Apply("ex:foo(x)", SM));

    [Fact]
    public void ConstructorFunction_AbsorbsItsArgument() => Assert.Equal(GC, Apply("xs:string(x)", SM));

    [Fact]
    public void StylesheetFunction_Unclassified_UsesTheDeclaredParameterTypes() // sx-fcall-026: f:largestSide(.) with element(ITEM)
    {
        FunctionCall call = Call("f:g(x, y)");
        PostureSweep Run(SequenceType? t0, SequenceType? t1, params PostureSweep[] args) =>
            new PostureSweepAnalyzer { FindStylesheetFunction = (_, _) => new UserFunctionInfo([t0, t1], null) }.ApplyFunctionCall(call, args, Striding, NewEnv());
        Assert.Equal(PostureSweep.NotStreamable, Run(ElementType, XsInteger, SM, GM));   // a streamed element passed as element(): navigation
        Assert.Equal(PostureSweep.NotStreamable, Run(null, XsInteger, SM, GM));          // item()*: navigation
        Assert.Equal(GC, Run(XsInteger, XsInteger, SM, GM));                             // atomic parameter: absorption
        Assert.Equal(PostureSweep.NotStreamable, Run(XsInteger, XsInteger, SM, SM));     // two consuming operands
        Assert.Equal(GM, Run(ElementType, ElementType, GM, GM));                         // grounded arguments are always fine
    }

    [Fact]
    public void StylesheetFunction_WithoutKnownTypes_IsUnknownForStreamedArguments()
    {
        var env = NewEnv();
        env.Cc.UserFunctions[(new QName("urn:f", "g"), 1)] = new Xslt.Transform.Functions.User.FunctionSlot();
        var a = new PostureSweepAnalyzer();
        var call = Call("f:g(x)");
        Assert.Equal(PostureSweep.Unknown, a.ApplyFunctionCall(call, [SM], Striding, env));
        Assert.Equal(GM, a.ApplyFunctionCall(call, [GM], Striding, env));
    }

    [Fact]
    public void StylesheetFunction_ZeroArity_IsGroundedMotionless() =>
        Assert.Equal(GM, new PostureSweepAnalyzer { FindStylesheetFunction = (_, _) => new UserFunctionInfo([], null) }.ApplyFunctionCall(Call("f:g()"), [], Striding, NewEnv()));

    [Fact]
    public void StylesheetFunction_ClassifiedHook_DecidesTheCall()
    {
        var a = new PostureSweepAnalyzer
        {
            FindStylesheetFunction = (_, _) => new UserFunctionInfo([ElementType], null),
            ClassifiedCall = (_, _, _, _) => SM,
        };
        Assert.Equal(SM, a.ApplyFunctionCall(Call("f:g(x)"), [SM], Striding, NewEnv()));
    }

    // ---- dynamic calls, partial calls, named references

    [Fact]
    public void DynamicCall_ArgumentsFollowTheInlineFunctionSignature()
    {
        PostureSweep Run(SequenceType? t, PostureSweep arg) =>
            new PostureSweepAnalyzer().ApplyDynamicCall(new DynamicCall(Inline(t), [new ContextItem()]), GM, [arg], Striding);
        Assert.Equal(GC, Run(XsInteger, SM));
        Assert.Equal(PostureSweep.NotStreamable, Run(null, SM));         // item()*: navigation
        Assert.Equal(PostureSweep.NotStreamable, Run(ElementType, SM));
        Assert.Equal(GM, Run(ElementType, GM));
    }

    [Fact]
    public void DynamicCall_UnknownTarget_IsUnknownForStreamedArguments()
    {
        var a = new PostureSweepAnalyzer();
        var call = new DynamicCall(new VarRef(new QName("", "f")), [new ContextItem()]);
        Assert.Equal(PostureSweep.Unknown, a.ApplyDynamicCall(call, GM, [SM], Striding));
        Assert.Equal(GM, a.ApplyDynamicCall(call, GM, [GM], Striding));
    }

    [Fact]
    public void NamedFunctionRef_FocusDependent_NeedsAGroundedContext()
    {
        var a = new PostureSweepAnalyzer();
        var env = NewEnv();
        Assert.Equal(PostureSweep.NotStreamable, a.ApplyNamedFunctionRef(new NamedFunctionRef(new QName(FnNs, "string"), 0), Striding, env));
        Assert.Equal(PostureSweep.NotStreamable, a.ApplyNamedFunctionRef(new NamedFunctionRef(new QName(FnNs, "position"), 0), Focus.Roaming, env));
        Assert.Equal(PostureSweep.NotStreamable, a.ApplyNamedFunctionRef(new NamedFunctionRef(new QName(FnNs, "id"), 1), Striding, env));
        Assert.Equal(GM, a.ApplyNamedFunctionRef(new NamedFunctionRef(new QName(FnNs, "string"), 0), Focus.Grounded, env));
        Assert.Equal(GM, a.ApplyNamedFunctionRef(new NamedFunctionRef(new QName(FnNs, "string"), 1), Striding, env));
        Assert.Equal(GM, a.ApplyNamedFunctionRef(new NamedFunctionRef(new QName(FnNs, "count"), 1), Striding, env));
    }

    [Fact]
    public void NamedFunctionRef_ExtensionIsUnknown_StylesheetFunctionIsGrounded()
    {
        var a = new PostureSweepAnalyzer { FindStylesheetFunction = (n, _) => n.Namespace == "urn:f" ? new UserFunctionInfo([ElementType], null) : null };
        var env = NewEnv();
        Assert.Equal(GM, a.ApplyNamedFunctionRef(new NamedFunctionRef(new QName("urn:f", "test"), 1), Striding, env)); // sf-filter-001: f:test#1
        Assert.Equal(PostureSweep.Unknown, a.ApplyNamedFunctionRef(new NamedFunctionRef(new QName("urn:ext", "x"), 1), Striding, env));
    }

    [Fact]
    public void PartialCall_Rules()
    {
        var env = NewEnv();
        var a = new PostureSweepAnalyzer();
        var contains = new NamedFunctionRef(new QName(FnNs, "contains"), 2);
        var partial = new PartialCall(contains, [new ArgumentPlaceholder(), new ContextItem()]);
        Assert.Equal(GM, a.ApplyPartialCall(partial, [GM], Striding, env));                         // grounded supplied argument
        Assert.Equal(PostureSweep.Unknown, a.ApplyPartialCall(partial, [SM], Striding, env));       // type-determined usage of a built-in is not tracked
        var posPartial = new PartialCall(new NamedFunctionRef(new QName(FnNs, "id"), 2), [new ContextItem(), new ArgumentPlaceholder()]);
        Assert.Equal(GM, a.ApplyPartialCall(posPartial, [GM], Focus.Grounded, env));
        var focusDep = new PartialCall(new NamedFunctionRef(new QName(FnNs, "string"), 0), [new ArgumentPlaceholder()]);
        Assert.Equal(PostureSweep.NotStreamable, a.ApplyPartialCall(focusDep, [], Striding, env));
    }

    // ---- end to end through Walk (calls nested in calls, which need no other walker)

    [Fact]
    public void Walk_DispatchesCalls_AndUsesTheScope()
    {
        var a = new PostureSweepAnalyzer();
        Assert.Equal(PostureSweep.NotStreamable, a.Walk(P("last()"), Striding, NewEnv()));
        Assert.Equal(GM, a.Walk(P("last()"), Focus.Grounded, NewEnv()));
        Assert.Equal(GM, a.Walk(P("position()"), Striding, NewEnv()));
        Assert.Equal(PostureSweep.Unknown, a.Walk(P("ex:f()"), Striding, NewEnv()));
        Assert.Equal(PostureSweep.NotStreamable, a.Walk(P("string(last())"), Striding, NewEnv()));
        Assert.Equal(GM, a.Walk(P("string(position())"), Striding, NewEnv()));
    }

    // ---- the table as data

    [Fact]
    public void Table_ClassifiesBuiltInsConstructorsAndOthers()
    {
        Assert.Equal(FunctionClass.Explicit, FunctionStreamabilityTable.Classify(FnNs, "count", 1));
        Assert.Equal(FunctionClass.Explicit, FunctionStreamabilityTable.Classify(FnNs, "name", 0)); // implicit-context short form
        Assert.Equal(FunctionClass.DefaultAbsorption, FunctionStreamabilityTable.Classify(FnNs, "sum", 1));
        Assert.Equal(FunctionClass.DefaultAbsorption, FunctionStreamabilityTable.Classify(FnNs, "concat", 5));
        Assert.Equal(FunctionClass.DefaultAbsorption, FunctionStreamabilityTable.Classify(FunctionStreamabilityTable.Math, "sqrt", 1));
        Assert.Equal(FunctionClass.DefaultAbsorption, FunctionStreamabilityTable.Classify(FunctionStreamabilityTable.Xs, "integer", 1));
        Assert.Equal(FunctionClass.NotBuiltIn, FunctionStreamabilityTable.Classify("urn:f", "count", 1));
        Assert.Equal(FunctionClass.NotBuiltIn, FunctionStreamabilityTable.Classify(FunctionStreamabilityTable.Xs, "integer", 2));
    }

    [Theory]
    [InlineData("count", 1, "I")] [InlineData("not", 1, "I")] [InlineData("exists", 1, "I")] [InlineData("empty", 1, "I")] [InlineData("boolean", 1, "I")]
    [InlineData("head", 1, "T")] [InlineData("tail", 1, "T")] [InlineData("outermost", 1, "T")] [InlineData("zero-or-one", 1, "T")]
    [InlineData("subsequence", 3, "TAA")] [InlineData("remove", 2, "TA")] [InlineData("insert-before", 3, "TAT")] [InlineData("trace", 2, "TA")] [InlineData("trace", 1, "A")]
    [InlineData("reverse", 1, "N")] [InlineData("innermost", 1, "N")] [InlineData("fold-right", 3, "NAI")] [InlineData("fold-left", 3, "NAI")]
    [InlineData("sort", 3, "NAI")] [InlineData("filter", 2, "NI")] [InlineData("for-each-pair", 3, "NNI")] [InlineData("path", 1, "N")]
    [InlineData("id", 2, "AN")] [InlineData("key", 3, "AAN")] [InlineData("lang", 2, "AI")] [InlineData("unparsed-entity-uri", 2, "AI")]
    [InlineData("sum", 1, "A")] [InlineData("avg", 1, "A")] [InlineData("string", 1, "A")] [InlineData("copy-of", 1, "A")] [InlineData("snapshot", 1, "A")]
    [InlineData("deep-equal", 2, "AA")] [InlineData("xml-to-json", 2, "AI")] [InlineData("has-children", 1, "I")] [InlineData("generate-id", 1, "I")]
    public void Table_Usages(string local, int arity, string expected)
    {
        var u = FunctionStreamabilityTable.ArgumentUsages(FnNs, local, arity)!;
        Assert.Equal(expected, string.Concat(u.Select(x => x switch { Usage.Absorption => 'A', Usage.Inspection => 'I', Usage.Transmission => 'T', _ => 'N' })));
    }

    [Fact]
    public void Table_ArrayAndMapFunctionsInspectTheirContainer()
    {
        Assert.Equal([Usage.Inspection, Usage.Navigation], FunctionStreamabilityTable.ArgumentUsages(FunctionStreamabilityTable.Array, "append", 2));
        Assert.Equal([Usage.Absorption, Usage.Navigation], FunctionStreamabilityTable.ArgumentUsages(FunctionStreamabilityTable.Map, "entry", 2));
        Assert.Equal([Usage.Inspection, Usage.Absorption], FunctionStreamabilityTable.ArgumentUsages(FunctionStreamabilityTable.Map, "get", 2));
        Assert.Null(FunctionStreamabilityTable.ArgumentUsages("urn:f", "x", 1));
    }

    /// <summary>The test sets of the suite named after a function (tests/strm/sf-*). The names are the function names (map-new is an instruction).</summary>
    public static IEnumerable<object[]> SfSets() => SfSetNames.Select(n => new object[] { n });

    private static readonly string[] SfSetNames =
    [
        "avg", "boolean", "codepoints-to-string", "copy-of", "count", "current", "deep-equal", "distinct-values", "empty", "exactly-one", "exists", "filter",
        "fold-left", "fold-right", "has-children", "head", "index-of", "innermost", "insert-before", "max", "min", "not", "one-or-more", "outermost", "remove",
        "reverse", "snapshot", "string-join", "subsequence", "sum", "tail", "trace", "unordered", "unparsed-entity-uri", "xml-to-json", "zero-or-one",
    ];

    [Theory]
    [MemberData(nameof(SfSets))]
    public void Table_CoversEverySfSetOfTheSuite(string name)
    {
        var arities = Enumerable.Range(0, 4).Where(a => FunctionStreamabilityTable.Classify(FnNs, name, a) != FunctionClass.NotBuiltIn).ToList();
        Assert.NotEmpty(arities);
        // Functions with a usage other than absorption (or a rule of their own) must be listed explicitly or have a special rule.
        var nonDefault = new HashSet<string>
        {
            "boolean", "count", "current", "empty", "exists", "filter", "fold-left", "fold-right", "has-children", "head", "innermost", "insert-before",
            "not", "one-or-more", "outermost", "remove", "reverse", "subsequence", "tail", "trace", "unordered", "unparsed-entity-uri", "xml-to-json", "zero-or-one",
        };
        if (nonDefault.Contains(name))
            Assert.True(FunctionStreamabilityTable.ExplicitEntries.Any(e => e.Ns == FnNs && e.Local == name) || FunctionStreamabilityTable.HasSpecialRule(FnNs, name), name);
    }

    [Fact]
    public void Table_CoversTheSfSetsPresentInTheSuiteDirectory()
    {
        var root = Environment.GetEnvironmentVariable("XSLT30_PATH") ?? @"C:\Projects\_github\xslt30-test";
        var strm = System.IO.Path.Combine(root, "tests", "strm");
        if (!Directory.Exists(strm)) return; // the suite is optional
        foreach (var dir in Directory.GetDirectories(strm, "sf-*"))
        {
            var name = System.IO.Path.GetFileName(dir)[3..];
            if (name == "map-new") continue; // xsl:map-entry, not a function
            Assert.Contains(name, SfSetNames); // a new sf-* set needs a look at the table
        }
    }

    // ---- helpers

    private static FunctionCall FindCall(Expr root, string local)
    {
        FunctionCall? found = null;
        void Visit(Expr e)
        {
            if (found != null) return;
            if (e is FunctionCall f && f.Name.Local == local) { found = f; return; }
            foreach (var (c, _) in CallSupport.Children(e)) Visit(c);
        }
        Visit(root);
        return found ?? throw new InvalidOperationException(local);
    }
}
