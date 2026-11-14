using Xslt.Transform.Streaming.Analysis;
using Xslt.XPath.Ast;
using Xslt.XPath.Xdm;
using Xunit;

namespace Xslt.Transform.Tests.Streaming;

/// <summary>P6.2-A5: stylesheet function streamability categories (XSLT 3.0 19.8.5): signature, body, call rules and the end-to-end XTSE3430.</summary>
public class UserFunctionStreamabilityTests
{
    private static readonly PostureSweep SM = new(Posture.Striding, Sweep.Motionless);
    private static readonly PostureSweep SC = new(Posture.Striding, Sweep.Consuming);
    private static readonly PostureSweep CrC = new(Posture.Crawling, Sweep.Consuming);
    private static readonly PostureSweep Clm = new(Posture.Climbing, Sweep.Motionless);
    private static readonly PostureSweep GM = PostureSweep.GroundedMotionless;
    private static readonly PostureSweep GC = PostureSweep.GroundedConsuming;
    private static readonly PostureSweep NS = PostureSweep.NotStreamable;

    private static readonly SequenceType OneNode = new(null, NodeTestKind.AnyNode, ' ');
    private static readonly SequenceType OptNode = new(null, NodeTestKind.AnyNode, '?');
    private static readonly SequenceType ManyNodes = new(null, NodeTestKind.AnyNode, '*');
    private static readonly SequenceType OneElement = new(null, NodeTestKind.Element, ' ');
    private static readonly SequenceType XsString = new(new QName("http://www.w3.org/2001/XMLSchema", "string"), null, ' ');
    private static readonly SequenceType AnyItems = new(null, null, '*', IsAnyItem: true);

    // ---- categories and signature rule

    [Theory]
    [InlineData("absorbing", "absorbing")]
    [InlineData("inspection", "inspection")]
    [InlineData("filter", "filter")]
    [InlineData("shallow-descent", "shallow-descent")]
    [InlineData("deep-descent", "deep-descent")]
    [InlineData("ascent", "ascent")]
    [InlineData("unclassified", "unclassified")]
    [InlineData("Q{urn:x}other", "unclassified")]
    [InlineData(null, "unclassified")]
    public void Category_IsParsed(string? text, string expected) => Assert.Equal("su-" + expected, UserFunctionClassifier.RuleName(UserFunctionClassifier.Parse(text)));

    [Fact]
    public void SingleNodeSignature()
    {
        Assert.True(UserFunctionClassifier.IsSingleNode(OneNode));
        Assert.True(UserFunctionClassifier.IsSingleNode(OptNode));
        Assert.True(UserFunctionClassifier.IsSingleNode(OneElement));
        Assert.False(UserFunctionClassifier.IsSingleNode(ManyNodes));
        Assert.False(UserFunctionClassifier.IsSingleNode(XsString));
        Assert.False(UserFunctionClassifier.IsSingleNode(AnyItems));
        Assert.False(UserFunctionClassifier.IsSingleNode(null));
    }

    [Fact]
    public void SignatureRule_AbsorbingAcceptsAnyFirstType_OthersNeedASingleNode()
    {
        Assert.Null(UserFunctionClassifier.SignatureViolation(FunctionCategory.Absorbing, [ManyNodes]));
        Assert.Null(UserFunctionClassifier.SignatureViolation(FunctionCategory.Absorbing, [null]));
        Assert.Null(UserFunctionClassifier.SignatureViolation(FunctionCategory.Unclassified, []));
        foreach (var c in new[] { FunctionCategory.Inspection, FunctionCategory.Filter, FunctionCategory.ShallowDescent, FunctionCategory.DeepDescent, FunctionCategory.Ascent })
        {
            Assert.Null(UserFunctionClassifier.SignatureViolation(c, [OptNode, XsString]));
            Assert.NotNull(UserFunctionClassifier.SignatureViolation(c, [ManyNodes]));
            Assert.NotNull(UserFunctionClassifier.SignatureViolation(c, [null]));
            Assert.NotNull(UserFunctionClassifier.SignatureViolation(c, []));
        }
    }

    // ---- reference to the streaming parameter

    [Fact]
    public void ParameterReference_PerCategory()
    {
        Assert.Equal(SC, UserFunctionClassifier.ParameterValue(FunctionCategory.Absorbing, ManyNodes));
        Assert.Equal(SC, UserFunctionClassifier.ParameterValue(FunctionCategory.Absorbing, null));
        Assert.Equal(SM, UserFunctionClassifier.ParameterValue(FunctionCategory.Absorbing, OneNode));
        Assert.Equal(SM, UserFunctionClassifier.ParameterValue(FunctionCategory.Inspection, OneNode));
        Assert.Equal(SM, UserFunctionClassifier.ParameterValue(FunctionCategory.Filter, OneNode));
        Assert.Equal(SM, UserFunctionClassifier.ParameterValue(FunctionCategory.ShallowDescent, OneNode));
        Assert.Equal(SM, UserFunctionClassifier.ParameterValue(FunctionCategory.DeepDescent, OneNode));
        Assert.Equal(Clm, UserFunctionClassifier.ParameterValue(FunctionCategory.Ascent, OneNode));
    }

    // ---- body rule

    [Theory]
    [InlineData("absorbing", "GroundedMotionless", true)]
    [InlineData("absorbing", "GroundedConsuming", true)]
    [InlineData("absorbing", "SC", false)]
    [InlineData("absorbing", "NS", false)]
    [InlineData("inspection", "GroundedMotionless", true)]
    [InlineData("inspection", "GroundedConsuming", false)]
    [InlineData("filter", "SM", true)]
    [InlineData("filter", "SC", false)]
    [InlineData("filter", "GroundedMotionless", false)]
    [InlineData("shallow-descent", "SM", true)]
    [InlineData("shallow-descent", "SC", true)]
    [InlineData("shallow-descent", "CrC", false)]
    [InlineData("deep-descent", "CrC", true)]
    [InlineData("deep-descent", "SM", false)]
    [InlineData("ascent", "Clm", true)]
    [InlineData("ascent", "GroundedMotionless", true)]
    [InlineData("ascent", "GroundedConsuming", false)]
    [InlineData("ascent", "SM", false)]
    public void BodyRule(string category, string value, bool accepted)
    {
        var cat = UserFunctionClassifier.Parse(category);
        var v = value switch
        {
            "GroundedMotionless" => GM, "GroundedConsuming" => GC, "SM" => SM, "SC" => SC, "CrC" => CrC, "Clm" => Clm, _ => NS,
        };
        Assert.Equal(accepted, UserFunctionClassifier.BodyViolation(cat, v) == null);
    }

    [Fact]
    public void BodyRule_UnknownIsAccepted() => Assert.Null(UserFunctionClassifier.BodyViolation(FunctionCategory.Filter, PostureSweep.Unknown));

    [Fact]
    public void TypeAdjust_AtomicDeclaredTypeAtomizesStreamedNodes()
    {
        Assert.Equal(GM, UserFunctionClassifier.TypeAdjust(SM, XsString));      // inspection-like (no subtree assumed)
        Assert.Equal(SM, UserFunctionClassifier.TypeAdjust(SM, OneNode));       // nodes stay nodes
        Assert.Equal(SM, UserFunctionClassifier.TypeAdjust(SM, null));
        Assert.Equal(GC, UserFunctionClassifier.TypeAdjust(GC, XsString));
        Assert.Equal(PostureSweep.Unknown, UserFunctionClassifier.TypeAdjust(PostureSweep.Unknown, XsString));
    }

    // ---- call rules

    private static UType[] Types(int n) => Enumerable.Repeat(UType.Element, n).ToArray();

    private static PostureSweep Call(FunctionCategory cat, PostureSweep[] args, SequenceType?[]? types = null, UType? a = null) =>
        UserFunctionClassifier.ApplyCall(cat, args, types ?? args.Select(_ => (SequenceType?)OneNode).ToArray(), Types(args.Length), a ?? UType.Element);

    [Fact]
    public void Call_Absorbing()
    {
        Assert.Equal(GC, Call(FunctionCategory.Absorbing, [SM]));
        Assert.Equal(NS, Call(FunctionCategory.Absorbing, [CrC]));                  // su-absorbing-903
        Assert.Equal(GM, Call(FunctionCategory.Absorbing, [GM]));
        Assert.Equal(NS, Call(FunctionCategory.Absorbing, [Clm]));                  // absorbing a climbing node is free-ranging
        // a streamed node in the second argument (declared item()*: navigation): su-absorbing-904
        Assert.Equal(NS, Call(FunctionCategory.Absorbing, [SM, new PostureSweep(Posture.Striding, Sweep.Motionless)], [OneNode, null]));
        Assert.Equal(GC, Call(FunctionCategory.Absorbing, [SM, GM], [OneNode, XsString]));
    }

    [Fact]
    public void Call_Inspection_And_Filter()
    {
        Assert.Equal(GM, Call(FunctionCategory.Inspection, [SM]));
        Assert.Equal(GM, Call(FunctionCategory.Inspection, [Clm]));
        Assert.Equal(NS, Call(FunctionCategory.Inspection, [SM, SM], [OneNode, null]));   // su-inspection-904
        Assert.Equal(SC, Call(FunctionCategory.Filter, [SC]));                            // the posture and sweep of the argument
        Assert.Equal(SM, Call(FunctionCategory.Filter, [SM]));
        Assert.Equal(CrC, Call(FunctionCategory.Filter, [CrC]));
        Assert.Equal(GM, Call(FunctionCategory.Filter, [GM]));
    }

    [Fact]
    public void Call_Ascent()
    {
        Assert.Equal(GM, Call(FunctionCategory.Ascent, [GM]));
        Assert.Equal(Clm, Call(FunctionCategory.Ascent, [Clm]));
        Assert.Equal(Clm, Call(FunctionCategory.Ascent, [SM]));
        Assert.Equal(NS, Call(FunctionCategory.Ascent, [Clm, SM], [OneNode, null]));      // su-ascent-904
        Assert.Equal(NS, Call(FunctionCategory.Ascent, [NS]));
    }

    [Fact]
    public void Call_ShallowDescent()
    {
        Assert.Equal(SC, Call(FunctionCategory.ShallowDescent, [SM]));                    // element argument: consuming
        Assert.Equal(SM, Call(FunctionCategory.ShallowDescent, [SM], a: UType.Text));     // cannot be an element: S0
        Assert.Equal(NS, Call(FunctionCategory.ShallowDescent, [Clm]));                   // su-shallow-descent-905: non-striding argument
        Assert.Equal(NS, Call(FunctionCategory.ShallowDescent, [CrC]));
        Assert.Equal(GM, Call(FunctionCategory.ShallowDescent, [GM]));
        Assert.Equal(NS, Call(FunctionCategory.ShallowDescent, [SM, SC], [OneNode, null]));        // su-shallow-descent-907: streamed second argument
        Assert.Equal(GC, Call(FunctionCategory.ShallowDescent, [GM, GC], [OneNode, null]));
    }

    [Fact]
    public void Call_DeepDescent_ResultIsCrawling()
    {
        Assert.Equal(CrC, Call(FunctionCategory.DeepDescent, [SM]));
        Assert.Equal(NS, Call(FunctionCategory.DeepDescent, [CrC]));
        Assert.Equal(GM, Call(FunctionCategory.DeepDescent, [GM]));
    }

    [Fact]
    public void Call_UnknownArgumentIsUnknown() =>
        Assert.True(Call(FunctionCategory.ShallowDescent, [PostureSweep.Unknown]).IsUnknown);

    // ---- end to end: the declaration is rejected with XTSE3430

    private const string Head = "<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"http://www.w3.org/1999/XSL/Transform\" xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" xmlns:f=\"urn:f\">";
    private static readonly XsltCompilerOptions On = new() { ProcessorVersion = XsltProcessorVersion.Xslt30, EnableStreamabilityAnalysis = true };

    private static string Fn(string category, string asParam, string select, string? asResult = null) =>
        Head + $"<xsl:function name=\"f:g\" streamability=\"{category}\"{(asResult == null ? "" : $" as=\"{asResult}\"")}><xsl:param name=\"n\"{(asParam == "" ? "" : $" as=\"{asParam}\"")}/>" +
        $"<xsl:sequence select=\"{select}\"/></xsl:function><xsl:template name=\"main\"><xsl:sequence select=\"1\"/></xsl:template></xsl:stylesheet>";

    private static void Rejected(string xsl, string rule)
    {
        var ex = Assert.ThrowsAny<XsltStaticException>(() => T.Compile(xsl, On));
        Assert.Equal("XTSE3430", ex.ErrorCode);
        Assert.True(ex.Message.Contains(rule) || ex.Message.Contains("sx-") || ex.Message.Contains("sf-"), ex.Message);   // the function rule itself or an expression rule inside the body
    }

    [Theory]
    [InlineData("absorbing", "node()", "$n", "su-absorbing")]                                     // returns the streamed node: not grounded
    [InlineData("absorbing", "node()*", "deep-equal($n[1], $n[2])", "su-absorbing")]              // two downward selections
    [InlineData("absorbing", "node()*", "for $i in 1 to 3 return name($n[$i])", "su-absorbing")]   // consuming reference in a loop
    [InlineData("absorbing", "node()*", "$n ! path()", "su-absorbing")]
    [InlineData("filter", "node()?", "$n[. = '']", "su-filter")]                                  // consumes the parameter
    [InlineData("filter", "node()*", "$n[1]", "su-filter")]                                       // sequence-typed first parameter
    [InlineData("filter", "node()", "$n/..", "su-filter")]                                        // climbing result
    [InlineData("inspection", "node()?", "string($n)", "su-inspection")]
    [InlineData("inspection", "node()*", "name($n)", "su-inspection")]
    [InlineData("inspection", "node()", "$n", "su-inspection")]                                   // returns streamed nodes
    [InlineData("ascent", "node()*", "name($n)", "su-ascent")]
    [InlineData("ascent", "node()?", "string($n)", "su-ascent")]
    [InlineData("shallow-descent", "node()", "sum($n)", "su-shallow-descent")]                    // non-striding result
    [InlineData("shallow-descent", "node()", "$n//*", "su-shallow-descent")]
    [InlineData("shallow-descent", "", "$n/*", "su-shallow-descent")]                             // untyped first parameter
    [InlineData("deep-descent", "node()", "$n/*", "su-deep-descent")]                             // striding, not crawling
    public void Declaration_IsRejected(string category, string paramType, string select, string rule) =>
        Rejected(Fn(category, paramType, select), rule);

    [Theory]
    [InlineData("absorbing", "node()*", "count($n!descendant::*)", "xs:integer")]
    [InlineData("absorbing", "node()", "namespace-uri($n) || '#' || local-name($n) || '?' || exists($n/*)", "xs:string")]
    [InlineData("absorbing", "node()", "1 + sum($n/* ! f:g(.))", "xs:integer")]                     // recursive call of the declared category
    [InlineData("absorbing", "xs:string", "upper-case($n)", "xs:string")]                          // absorbing needs no node type
    [InlineData("inspection", "node()?", "if (empty($n)) then 'e' else name($n)", "xs:string")]
    [InlineData("filter", "node()", "$n[@id]", "node()?")]
    [InlineData("filter", "node()", "$n", null)]
    [InlineData("ascent", "node()", "$n/ancestor::*[1]", null)]
    [InlineData("shallow-descent", "node()", "$n/*", null)]
    [InlineData("deep-descent", "node()", "$n//*", null)]
    [InlineData("unclassified", "element()", "$n/*", null)]
    public void Declaration_IsAccepted(string category, string paramType, string select, string? result) =>
        Assert.NotNull(T.Compile(Fn(category, paramType, select, result), On));

    [Fact]
    public void Declaration_IsNotAnalysedWithoutTheOption() =>
        Assert.NotNull(T.Compile(Fn("filter", "node()", "$n/.."), new XsltCompilerOptions { ProcessorVersion = XsltProcessorVersion.Xslt30 }));

    private static string FnBody(string category, string asParam, string body, string? asResult = null) =>
        Head + $"<xsl:function name=\"f:g\" streamability=\"{category}\"{(asResult == null ? "" : $" as=\"{asResult}\"")}><xsl:param name=\"n\" as=\"{asParam}\"/>{body}</xsl:function>" +
        "<xsl:template name=\"main\"><xsl:sequence select=\"1\"/></xsl:template></xsl:stylesheet>";

    [Fact]
    public void Body_WithGeneralInstructions_IsAnalysed()
    {
        // an xsl:if with a motionless test and body in an inspection function is fine ...
        Assert.NotNull(T.Compile(FnBody("inspection", "node()", "<xsl:if test=\"exists($n/@id)\"><xsl:sequence select=\"name($n)\"/></xsl:if>", "xs:string?"), On));
        // ... but a consuming xsl:value-of is not motionless
        Rejected(FnBody("inspection", "node()", "<xsl:value-of select=\"$n\"/>", "xs:string"), "su-inspection");
    }

    [Fact]
    public void Body_WithInstructionsThatAreNotUnderstood_IsAccepted() =>
        Assert.NotNull(T.Compile(FnBody("inspection", "node()", "<xsl:fork><xsl:sequence select=\"name($n)\"/></xsl:fork>"), On));

    // su-shallow-descent-903: the right operand of '!' is evaluated once per item of a grounded left operand, so a streamed node on the right is returned several times
    [Fact]
    public void SimpleMap_GroundedLeftWithStreamedRight_IsRejected()
    {
        Rejected(FnBody("shallow-descent", "node()", "<xsl:sequence select=\"(1 to 5) ! $n\"/>"), "sx-MapExpr");
        Assert.NotNull(T.Compile(FnBody("shallow-descent", "node()", "<xsl:sequence select=\"$n/* ! .\"/>"), On));                 // streamed left: the right is relative to it
        Assert.NotNull(T.Compile(FnBody("inspection", "node()", "<xsl:sequence select=\"(1 to 5) ! name($n)\"/>"), On));          // grounded right (inspection of the parameter)
    }

    // su-absorbing-205: the content of xsl:copy select= reads streamed nodes that do not come from the selected node
    [Fact]
    public void Copy_WithSelectAndContentReadingTheStreamingParameter_IsRejected()
    {
        Rejected(FnBody("absorbing", "element()*", "<xsl:copy select=\"head($n)\"><xsl:sequence select=\"count(tail($n))\"/></xsl:copy>", "element()?"), "si-copy");
        // content that navigates from the selected node keeps the relaxed reading (G tests si-copy-A)
        Assert.NotNull(T.Compile(FnBody("absorbing", "element()*", "<xsl:copy select=\"head($n)\"><xsl:sequence select=\"count(*)\"/></xsl:copy>", "element()?"), On));
    }

    [Fact]
    public void Violation_NamesRuleAndLocation()
    {
        var ex = Assert.ThrowsAny<XsltStaticException>(() => T.Compile(Fn("filter", "node()", "$n/.."), On));
        Assert.Contains("su-filter", ex.Message);
        Assert.Contains("main.xsl", ex.Message);
    }
}
