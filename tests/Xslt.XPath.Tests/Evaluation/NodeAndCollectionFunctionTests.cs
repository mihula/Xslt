using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.XPath.Tests.Evaluation;

public class NodeAndCollectionFunctionTests
{
    private const string DtdDoc = """
        <!DOCTYPE r [
        <!ELEMENT r (a*, b*)>
        <!ELEMENT a EMPTY>
        <!ELEMENT b EMPTY>
        <!ATTLIST a key ID #REQUIRED>
        <!ATTLIST b ref IDREF #IMPLIED refs IDREFS #IMPLIED>
        ]>
        <r><a key="k1"/><a key="k2"/><b ref="k1"/><b refs="k1 k2"/><b ref="other"/></r>
        """;

    private static string Dtd(string xpath)
    {
        var doc = XdmTreeBuilder.Parse(DtdDoc, new XdmTreeBuilderOptions { AllowDtd = true });
        return X.Str(XPathEvaluator.Evaluate(xpath, doc.Root));
    }

    // ---- fn:nilled

    [Theory]
    [InlineData("nilled(/r)", "false")]
    [InlineData("count(nilled(/r/text()))", "0")]
    [InlineData("count(nilled(()))", "0")]
    [InlineData("empty(nilled(/))", "true")]
    public void Nilled(string expr, string expected) => Assert.Equal(expected, X.S(expr, "<r>t</r>"));

    [Fact]
    public void Nilled_NonNode_IsTypeError() => Assert.Equal("XPTY0004", X.Code("nilled(1)"));

    [Fact]
    public void Nilled_WrongArity_IsStatic() => Assert.Equal("XPST0017", X.Code("nilled()"));

    // ---- fn:id / fn:idref (DTD-declared types)

    [Fact]
    public void Id_UsesDtdDeclaredIdAttributes() => Assert.Equal("a a", Dtd("id('k1 k2')/name()"));

    [Fact]
    public void Idref_ReturnsIdrefAndIdrefsAttributesInDocumentOrder() => Assert.Equal("k1 k1 k2", Dtd("idref('k1 k2')"));

    [Fact]
    public void Idref_NoMatchOrEmptyArgument_IsEmpty()
    {
        Assert.Equal("0", Dtd("count(idref('nomatch'))"));
        Assert.Equal("0", Dtd("count(idref(''))"));
        Assert.Equal("0", Dtd("count(idref(()))"));
    }

    [Fact]
    public void Idref_WithExplicitNode() => Assert.Equal("other", Dtd("idref('other', /r/b[1])"));

    [Fact]
    public void Idref_WithoutDtd_FindsNothing() => Assert.Equal("0", X.S("count(idref('k1'))", "<r><b ref='k1'/></r>"));

    [Theory]
    [InlineData("idref((), ())", "XPTY0004")]
    [InlineData("idref('x', 'notanode')", "XPTY0004")]
    [InlineData("(1, 2)[idref('x')]", "XPTY0004")]
    [InlineData("idref('x', .)", "XPDY0002")]
    public void Idref_Errors(string expr, string code) => Assert.Equal(code, X.Code(expr));

    // ---- fn:collection

    private static DynamicContext Ctx(Func<string?, ISequence?>? resolver)
    {
        var ctx = new DynamicContext { CollectionResolver = resolver };
        return ctx;
    }

    private static string Run(string xpath, DynamicContext ctx) => X.Str(XPathExpression.Compile(xpath).Evaluate(ctx));

    [Fact]
    public void Collection_DefaultAndNamedResolve()
    {
        var seen = new List<string?>();
        var ctx = Ctx(u => { seen.Add(u); return u == null ? new ArraySequence([XsInteger.Of(1), XsInteger.Of(2)]) : XsString.Of("named"); });
        Assert.Equal("1 2", Run("collection()", ctx));
        Assert.Equal("1 2", Run("collection(())", ctx));
        Assert.Equal("named", Run("collection('http://example.com/c')", ctx));
        Assert.Equal([null, null, "http://example.com/c"], seen);
    }

    [Fact]
    public void Collection_RelativeUriResolvedAgainstStaticBaseUri()
    {
        string? got = null;
        var ctx = Ctx(u => { got = u; return Seq.Empty; });
        var sc = StaticContext.Default.WithBaseUri("http://example.com/base/");
        XPathExpression.Compile("collection('c1')", sc).Evaluate(ctx);
        Assert.Equal("http://example.com/base/c1", got);
    }

    [Fact]
    public void Collection_WithoutResolverOrUnknown_IsFODC0002()
    {
        Assert.Equal("FODC0002", X.Code("collection()"));
        Assert.Equal("FODC0002", X.Code("collection('http://example.com/none')"));
        var ctx = Ctx(_ => null);
        var ex = Assert.Throws<XPathDynamicException>(() => Run("collection('http://example.com/none')", ctx));
        Assert.Equal("FODC0002", ex.ErrorCode);
    }

    [Fact]
    public void Collection_InvalidUri_IsFODC0004() => Assert.Equal("FODC0004", X.Code("collection('invalid%gg')"));

    [Fact]
    public void Collection_WrongArity_IsStatic() => Assert.Equal("XPST0017", X.Code("collection('a', 'b')"));

    // ---- range comparisons beyond the materialisation limit, subsequence of huge ranges

    [Theory]
    [InlineData("1000000000000000020001 = 1000000000000000000000 to 1000000000000010000003", "true")]
    [InlineData("1000000000000000020001 < 1000000000000000000000 to 1000000000000500000003", "true")]
    [InlineData("5 = 1 to 3000000000", "true")]
    [InlineData("0 = 1 to 3000000000", "false")]
    [InlineData("3000000001 = 1 to 3000000000", "false")]
    [InlineData("3000000000 >= 1 to 3000000000", "true")]
    [InlineData("3000000000 > 1 to 3000000000", "true")]
    [InlineData("1 > 1 to 3000000000", "false")]
    [InlineData("1 to 3000000000 = 7", "true")]
    [InlineData("(1 to 3000000000) < 1", "false")]
    [InlineData("(1 to 3000000000) <= 1", "true")]
    [InlineData("1 != 1 to 1", "false")]
    [InlineData("1 != 1 to 2", "true")]
    [InlineData("1 = 3 to 2", "false")]
    [InlineData("() = 1 to 3000000000", "false")]
    [InlineData("2 = (1 to 3, 10)", "true")]
    public void GeneralComparisonWithRange(string expr, string expected) => Assert.Equal(expected, X.S(expr));

    [Theory]
    [InlineData("count(subsequence(1 to 3000000000, 1))")]
    [InlineData("subsequence(1 to 3000000000, 2147483647, 5)")]
    public void HugeRangeMaterialisation_IsImplementationLimitError(string expr) => Assert.Equal("XPDY0130", X.Code(expr));

    // ---- small conformance fixes

    [Fact]
    public void DistinctValues_DecimalAndFloatOfSameValueCollapse() =>
        Assert.Equal("1.2", X.S("distinct-values((xs:decimal('1.2'), xs:float('1.2')))"));

    [Fact]
    public void NodeName_WithoutArgument_IsStaticError() => Assert.Equal("XPST0017", X.Code("node-name()"));

    [Theory]
    [InlineData("index-of((1, 2, 3), 1, ())")]
    [InlineData("compare('a', 'b', ())")]
    public void EmptyCollationArgument_IsTypeError(string expr) => Assert.Equal("XPTY0004", X.Code(expr));
}
