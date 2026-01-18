using Xslt.XPath.Evaluation;
using Xslt.XPath.Functions;
using Xslt.XPath.Parsing;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Tests.Evaluation;

public class ExpressionTests
{
    // ------------------------------------------------------------ arithmetic

    [Theory]
    [InlineData("1 + 2", "3")]
    [InlineData("2 * 3 + 4", "10")]
    [InlineData("2 + 3 * 4", "14")]
    [InlineData("(2 + 3) * 4", "20")]
    [InlineData("10 - 2 - 3", "5")]
    [InlineData("7 idiv 2", "3")]
    [InlineData("-7 idiv 2", "-3")]
    [InlineData("7 mod 3", "1")]
    [InlineData("-7 mod 3", "-1")]
    [InlineData("7 div 2", "3.5")]
    [InlineData("2 div 4", "0.5")]
    [InlineData("1.5 + 1", "2.5")]
    [InlineData("1e0 + 1", "2")]
    [InlineData("-(-3)", "3")]
    [InlineData("+3", "3")]
    [InlineData("1 div 0e0", "INF")]
    [InlineData("-1 div 0e0", "-INF")]
    [InlineData("xs:untypedAtomic('3') + 1", "4")]
    [InlineData("5 - -2", "7")]
    [InlineData("3.0 * 2", "6")]
    [InlineData("count(() + 1)", "0")]
    [InlineData("count(1 + ())", "0")]
    [InlineData("count(-())", "0")]
    public void Arithmetic(string xpath, string expected) => Assert.Equal(expected, X.S(xpath));

    [Theory]
    [InlineData("1 div 0", "FOAR0001")]
    [InlineData("5 idiv 0", "FOAR0001")]
    [InlineData("5 mod 0", "FOAR0001")]
    [InlineData("'a' + 1", "XPTY0004")]
    [InlineData("(1,2) + 1", "XPTY0004")]
    [InlineData("-'a'", "XPTY0004")]
    [InlineData("xs:untypedAtomic('abc') + 1", "FORG0001")]
    [InlineData("9223372036854775807 + 1", "FOAR0002")]
    public void ArithmeticErrors(string xpath, string code) => Assert.Equal(code, X.Code(xpath));

    // ------------------------------------------------------------ ranges and sequences

    [Theory]
    [InlineData("1 to 5", "1 2 3 4 5")]
    [InlineData("count(5 to 1)", "0")]
    [InlineData("3 to 3", "3")]
    [InlineData("count(1 to 100000)", "100000")]
    [InlineData("sum(1 to 100)", "5050")]
    [InlineData("(1 to 3)[2]", "2")]
    [InlineData("count(() to 3)", "0")]
    [InlineData("-2 to 1", "-2 -1 0 1")]
    [InlineData("1 to 3, 7", "1 2 3 7")]
    [InlineData("count(((1,2),(3,(4,5))))", "5")]
    [InlineData("count(())", "0")]
    [InlineData("(1 to 3)[last()]", "3")]
    [InlineData("reverse(1 to 4)", "4 3 2 1")]
    public void RangesAndSequences(string xpath, string expected) => Assert.Equal(expected, X.S(xpath));

    [Fact]
    public void RangeRejectsNonInteger() => Assert.Equal("XPTY0004", X.Code("'a' to 3"));

    [Fact]
    public void HugeDecimalLiteral_IsNotAStaticError_RaisesFOAR0002WhenEvaluated()
    {
        const string lit = "999999999999999999999999999999999999999999999999999999999999.1";
        Assert.Null(Record.Exception(() => XPathParser.Parse(lit)));
        Assert.Equal("FOAR0002", X.Code(lit));
        // never evaluated: no error
        Assert.Equal("1", X.S("if (true()) then 1 else " + lit));
        // the largest literal that fits stays an exact decimal
        Assert.Equal("1.5", X.S("1.5"));
    }

    // ------------------------------------------------------------ comparisons

    [Theory]
    [InlineData("1 = 1.0", "true")]
    [InlineData("(1,2,3) = 3", "true")]
    [InlineData("(1,2) = (3,4)", "false")]
    [InlineData("() = 1", "false")]
    [InlineData("(1,2) != (1,2)", "true")]
    [InlineData("(1,1) != 1", "false")]
    [InlineData("1 eq 1", "true")]
    [InlineData("'a' lt 'b'", "true")]
    [InlineData("'10' < '9'", "true")]
    [InlineData("10 < 9", "false")]
    [InlineData("xs:double('NaN') = xs:double('NaN')", "false")]
    [InlineData("xs:double('NaN') != xs:double('NaN')", "true")]
    [InlineData("xs:double('NaN') eq xs:double('NaN')", "false")]
    [InlineData("1 <= 1", "true")]
    [InlineData("2 >= 3", "false")]
    [InlineData("'abc' = 'abc'", "true")]
    [InlineData("count(() eq 1)", "0")]
    [InlineData("1 ne 2", "true")]
    [InlineData("(1,2) < (0,1.5)", "true")]
    [InlineData("'a' < xs:untypedAtomic('b')", "true")]
    public void Comparisons(string xpath, string expected) => Assert.Equal(expected, X.S(xpath));

    [Theory]
    [InlineData("'a' eq 1", "XPTY0004")]
    [InlineData("(1,2) eq 1", "XPTY0004")]
    [InlineData("1 = 'a'", "XPTY0004")]
    [InlineData("xs:QName('a') lt xs:QName('b')", "XPTY0004")]
    public void ComparisonErrors(string xpath, string code) => Assert.Equal(code, X.Code(xpath));

    [Theory]
    [InlineData("/root/a/@id = 2", "true")]
    [InlineData("/root/a = 'x'", "true")]
    [InlineData("//a/@id > 2", "true")]
    [InlineData("//a/@id = '2'", "true")]
    [InlineData("/root/a[1] eq 'x'", "true")]
    [InlineData("/root/a/@id = 5", "false")]
    [InlineData("/root/a/@id < 1", "false")]
    public void NodeComparisons(string xpath, string expected) => Assert.Equal(expected, X.S(xpath, X.Doc));

    [Fact]
    public void UntypedNonNumericVersusNumberIsCastError() => Assert.Equal("FORG0001", X.Code("/root/a = 5", X.Doc));

    [Theory]
    [InlineData("/root/a[1] is /root/a[1]", "true")]
    [InlineData("/root/a[1] is /root/a[2]", "false")]
    [InlineData("/root/a[1] << /root/a[2]", "true")]
    [InlineData("/root/a[2] >> /root/a[1]", "true")]
    [InlineData("/root/a[2] << /root/a[1]", "false")]
    [InlineData("count(() is /root)", "0")]
    [InlineData("/root << /root/b", "true")]
    public void NodeIdentityAndOrder(string xpath, string expected) => Assert.Equal(expected, X.S(xpath, X.Doc));

    [Theory]
    [InlineData("/root/a is /root", "XPTY0004")]
    [InlineData("1 is 1", "XPTY0004")]
    public void NodeComparisonErrors(string xpath, string code) => Assert.Equal(code, X.Code(xpath, X.Doc));

    // ------------------------------------------------------------ logic / if

    [Theory]
    [InlineData("true() and false()", "false")]
    [InlineData("true() or false()", "true")]
    [InlineData("() or 1", "true")]
    [InlineData("'' or 'a'", "true")]
    [InlineData("'' or ''", "false")]
    [InlineData("1 and 1", "true")]
    [InlineData("0 and (1 div 0)", "false")]
    [InlineData("1 or (1 div 0)", "true")]
    [InlineData("not(1 = 2) and not(())", "true")]
    [InlineData("if (1) then 'y' else 'n'", "y")]
    [InlineData("if (()) then 'y' else 'n'", "n")]
    [InlineData("if ('false') then 'y' else 'n'", "y")]
    [InlineData("if (/root) then 'y' else 'n'", "y")]
    [InlineData("count(if (true()) then (1,2) else 3)", "2")]
    public void Logic(string xpath, string expected) => Assert.Equal(expected, X.S(xpath, X.Doc));

    [Theory]
    [InlineData("(1,2) and true()", "FORG0006")]
    [InlineData("if ((1,2)) then 1 else 2", "FORG0006")]
    [InlineData("xs:noSuchType('x') and 1", "XPST0017")]
    public void LogicErrors(string xpath, string code) => Assert.Equal(code, X.Code(xpath));

    // ------------------------------------------------------------ for / quantified / variables

    [Theory]
    [InlineData("for $x in (1,2,3) return $x * 2", "2 4 6")]
    [InlineData("for $x in (1,2), $y in (10,20) return $x + $y", "11 21 12 22")]
    [InlineData("for $x in 1 to 3 return ($x, $x)", "1 1 2 2 3 3")]
    [InlineData("count(for $x in () return 1)", "0")]
    [InlineData("for $x in 1 to 2, $y in 1 to $x return $y", "1 1 2")]
    [InlineData("for $x in (1,2) return (for $x in (10) return $x)", "10 10")]
    [InlineData("for $x in (1,2) return for $y in ($x, $x * 10) return $y + 1", "2 11 3 21")]
    [InlineData("some $x in (1,2,3) satisfies $x > 2", "true")]
    [InlineData("some $x in (1,2,3) satisfies $x > 3", "false")]
    [InlineData("every $x in (1,2,3) satisfies $x > 0", "true")]
    [InlineData("every $x in (1,2,3) satisfies $x > 1", "false")]
    [InlineData("every $x in () satisfies false()", "true")]
    [InlineData("some $x in () satisfies true()", "false")]
    [InlineData("some $x in (1,2), $y in (2,3) satisfies $x = $y", "true")]
    [InlineData("every $x in (1,2), $y in (1,2) satisfies $x + $y > 2", "false")]
    [InlineData("some $x in /root/a satisfies $x = 'y'", "true")]
    [InlineData("for $a in /root/a return string($a/@id)", "1 2")]
    public void ForAndQuantifiers(string xpath, string expected) => Assert.Equal(expected, X.S(xpath, X.Doc));

    [Fact]
    public void ExternalVariables()
    {
        var vars = new Dictionary<QName, ISequence>
        {
            [new QName("", "v")] = XsInteger.Of(5),
            [new QName("", "s")] = Seq.Concat(XsInteger.Of(1), XsInteger.Of(2)),
        };
        Assert.Equal("6", X.S("$v + 1", vars: vars));
        Assert.Equal("3", X.S("sum($s)", vars: vars));
        Assert.Equal("2", X.S("$s[2]", vars: vars));
    }

    [Fact]
    public void UndeclaredVariable() => Assert.Equal("XPST0008", X.Code("$nope"));

    [Fact]
    public void VariableScopeEndsAfterFor() => Assert.Equal("XPST0008", X.Code("(for $x in 1 return $x), $x"));

    [Fact]
    public void ContextWithVariableIsImmutableCopy()
    {
        var ctx = new DynamicContext();
        var ctx2 = ctx.WithVariable(new QName("", "q"), XsInteger.Of(1));
        Assert.False(ctx.TryGetVariable(new QName("", "q"), out _));
        Assert.True(ctx2.TryGetVariable(new QName("", "q"), out var v));
        Assert.Equal("1", v.Count == 1 ? v[0].StringValue : "?");
    }

    // ------------------------------------------------------------ types

    [Theory]
    [InlineData("5 instance of xs:integer", "true")]
    [InlineData("5 instance of xs:decimal", "true")]
    [InlineData("5.0 instance of xs:integer", "false")]
    [InlineData("5 instance of xs:double", "false")]
    [InlineData("'a' instance of xs:string", "true")]
    [InlineData("(1,2) instance of xs:integer+", "true")]
    [InlineData("(1,2) instance of xs:integer", "false")]
    [InlineData("(1,2) instance of xs:integer*", "true")]
    [InlineData("() instance of xs:integer?", "true")]
    [InlineData("() instance of xs:integer", "false")]
    [InlineData("() instance of empty-sequence()", "true")]
    [InlineData("1 instance of empty-sequence()", "false")]
    [InlineData("1 instance of item()", "true")]
    [InlineData("1 instance of xs:anyAtomicType", "true")]
    [InlineData("1 instance of node()", "false")]
    [InlineData("xs:anyURI('x') instance of xs:string", "false")]
    [InlineData("xs:untypedAtomic('1') instance of xs:untypedAtomic", "true")]
    [InlineData("1e0 instance of xs:double", "true")]
    [InlineData("xs:float('1') instance of xs:double", "false")]
    [InlineData("true() instance of xs:boolean", "true")]
    [InlineData("/root instance of element()", "true")]
    [InlineData("(/) instance of document-node()", "true")]
    [InlineData("/root/a[1]/@id instance of attribute()", "true")]
    [InlineData("/root/a[1]/@id instance of attribute(id)", "true")]
    [InlineData("/root/a[1]/@id instance of attribute(foo)", "false")]
    [InlineData("/root/text() instance of text()", "true")]
    [InlineData("/root/a instance of element(a)+", "true")]
    [InlineData("/root/a instance of element(b)+", "false")]
    [InlineData("/root instance of node()", "true")]
    [InlineData("/root instance of xs:string", "false")]
    public void InstanceOf(string xpath, string expected) => Assert.Equal(expected, X.S(xpath, X.Doc));

    [Theory]
    [InlineData("'5' cast as xs:integer", "5")]
    [InlineData("5 cast as xs:string", "5")]
    [InlineData("count(() cast as xs:integer?)", "0")]
    [InlineData("'1.5' cast as xs:decimal", "1.5")]
    [InlineData("1.5 cast as xs:integer", "1")]
    [InlineData("-1.5 cast as xs:integer", "-1")]
    [InlineData("'true' cast as xs:boolean", "true")]
    [InlineData("3 cast as xs:boolean", "true")]
    [InlineData("'INF' cast as xs:double", "INF")]
    [InlineData("'5' castable as xs:integer", "true")]
    [InlineData("'x' castable as xs:integer", "false")]
    [InlineData("() castable as xs:integer?", "true")]
    [InlineData("() castable as xs:integer", "false")]
    [InlineData("(1,2) castable as xs:integer", "false")]
    [InlineData("5 treat as xs:integer", "5")]
    [InlineData("xs:boolean('0')", "false")]
    [InlineData("xs:integer('  42  ')", "42")]
    [InlineData("xs:double('1e2')", "100")]
    [InlineData("xs:decimal('1.50')", "1.5")]
    [InlineData("xs:string(12)", "12")]
    [InlineData("xs:string(1.0e0)", "1")]
    [InlineData("count(xs:string(()))", "0")]
    [InlineData("xs:float('1.5')", "1.5")]
    [InlineData("xs:anyURI('http://a/b')", "http://a/b")]
    [InlineData("xs:QName('foo') eq xs:QName('foo')", "true")]
    [InlineData("xs:QName('xs:integer') instance of xs:QName", "true")]
    [InlineData("(/root/a[1]/@id cast as xs:integer) + 1", "2")]
    [InlineData("xs:integer(/root/a[1]/@id) + 1", "2")]
    public void CastsAndConstructors(string xpath, string expected) => Assert.Equal(expected, X.S(xpath, X.Doc));

    [Theory]
    [InlineData("'abc' cast as xs:integer", "FORG0001")]
    [InlineData("() cast as xs:integer", "XPTY0004")]
    [InlineData("(1,2) cast as xs:integer", "XPTY0004")]
    [InlineData("5 treat as xs:string", "XPDY0050")]
    [InlineData("(1,2) treat as xs:integer", "XPDY0050")]
    [InlineData("1 cast as xs:anyAtomicType", "XPST0080")]
    [InlineData("1 cast as xs:foo", "XPST0051")]
    [InlineData("xs:QName('zz:foo')", "FONS0004")]
    [InlineData("xs:integer('1.5')", "FORG0001")]
    [InlineData("xs:boolean('yes')", "FORG0001")]
    [InlineData("xs:integer(xs:double('NaN'))", "FOCA0002")]
    [InlineData("xs:integer((1,2))", "XPTY0004")]
    public void CastErrors(string xpath, string code) => Assert.Equal(code, X.Code(xpath));

    // ------------------------------------------------------------ focus errors, restore

    [Theory]
    [InlineData(".")]
    [InlineData("a")]
    [InlineData("/")]
    [InlineData("position()")]
    [InlineData("last()")]
    [InlineData("string()")]
    [InlineData("name()")]
    public void MissingContextItem(string xpath) => Assert.Equal("XPDY0002", X.Code(xpath));

    [Fact]
    public void AtomicContextItemRejectsAxisSteps()
    {
        var ctx = new DynamicContext(XsInteger.Of(1));
        var e1 = Assert.Throws<XPathException>(() => XPathEvaluator.Evaluate(XPathParser.Parse("a"), ctx));
        Assert.Equal("XPTY0020", e1.ErrorCode);
        var e2 = Assert.Throws<XPathException>(() => XPathEvaluator.Evaluate(XPathParser.Parse("/a"), ctx));
        Assert.Equal("XPTY0020", e2.ErrorCode);
        Assert.Equal("2", X.Str(XPathEvaluator.Evaluate(XPathParser.Parse(". + 1"), ctx)));
    }

    [Fact]
    public void EvaluateRestoresFocusAndScope()
    {
        var doc = X.Parse(X.Doc);
        var ctx = new DynamicContext(doc, 7, 9);
        var r = XPathEvaluator.Evaluate(XPathParser.Parse("(/root/a[2], for $x in 1 to 3 return $x)"), ctx);
        Assert.Equal(4, r.Count);
        Assert.Same(doc, ctx.ContextItem);
        Assert.Equal(7, ctx.Position);
        Assert.Equal(9, ctx.Size);
        Assert.False(ctx.TryGetVariable(new QName("", "x"), out _));
    }

    [Fact]
    public void FocusIsRestoredAfterPredicates()
    {
        // position() after a filter refers to the outer focus again
        Assert.Equal("2 1", X.At(X.Doc, "/root/a[1]", "(10,20,30)[2] div 10, position()"));
    }

    // ------------------------------------------------------------ custom library / trace

    [Fact]
    public void CustomFunctionRegistration()
    {
        var lib = FunctionLibrary.CreateDefault();
        lib.Register(new QName("urn:t", "twice"), 1, (c, a) => Atomics.Arithmetic(Ast.BinaryOp.Mul, Atomics.AtomizeItem(a[0][0]), XsInteger.Of(2)));
        var ns = new StaticNamespaces().Add("t", "urn:t");
        var ctx = new DynamicContext { Functions = lib, Namespaces = ns };
        var r = XPathEvaluator.Evaluate(XPathParser.Parse("t:twice(21)", ns), ctx);
        Assert.Equal("42", X.Str(r));
        Assert.Equal("XPST0017", X.Code("t:twice(21)", ns: ns));
    }

    [Fact]
    public void TraceInvokesHandlerAndReturnsValue()
    {
        string? label = null;
        var ctx = new DynamicContext { TraceHandler = (l, v) => label = l + "=" + X.Str(v) };
        var r = XPathEvaluator.Evaluate(XPathParser.Parse("trace((1,2), 'here')"), ctx);
        Assert.Equal("1 2", X.Str(r));
        Assert.Equal("here=1 2", label);
    }
}
