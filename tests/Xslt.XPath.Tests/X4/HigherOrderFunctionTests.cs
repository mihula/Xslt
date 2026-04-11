using Xslt.XPath.Evaluation;
using Xslt.XPath.Functions;
using Xslt.XPath.Functions.Signatures;
using Xslt.XPath.Tests.Evaluation;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Tests.X4;

/// <summary>Work package X4: higher-order and sequence functions, the signature table, function-lookup over the whole library.</summary>
public class HigherOrderFunctionTests
{
    private static XdmSequence Run(string xpath, XPathLanguageVersion v = XPathLanguageVersion.XPath31) =>
        XPathExpression.Compile(xpath, StaticContext.Default.WithLanguageVersion(v)).Evaluate((IItem?)null);

    private static string V(string xpath) => X.Str(Run(xpath));

    private static string Code(string xpath, XPathLanguageVersion v = XPathLanguageVersion.XPath31)
    {
        try { Run(xpath, v); }
        catch (XPathException e) { return e.ErrorCode; }
        catch (XPathStaticException e) { return e.ErrorCode; }
        return "NO-ERROR";
    }

    [Theory]
    [InlineData("for-each(1 to 3, function($x) { $x * 2 })", "2 4 6")]
    [InlineData("for-each((), function($x) { $x })", "")]
    [InlineData("for-each(('a','b'), upper-case#1)", "A B")]
    [InlineData("for-each(1 to 3, function($x) { ($x, $x) })", "1 1 2 2 3 3")]
    [InlineData("filter(1 to 10, function($x) { $x mod 3 = 0 })", "3 6 9")]
    [InlineData("filter((), boolean#1)", "")]
    [InlineData("fold-left(1 to 5, 0, function($a, $b) { $a + $b })", "15")]
    [InlineData("fold-left(1 to 3, '', function($a, $b) { concat($a, $b) })", "123")]
    [InlineData("fold-left((), 'z', concat#2)", "z")]
    [InlineData("fold-right(1 to 3, '', function($a, $b) { concat($a, $b) })", "123")]
    [InlineData("fold-right(1 to 3, (), function($a, $b) { ($b, $a) })", "3 2 1")]
    [InlineData("fold-left(1 to 3, (), function($a, $b) { ($b, $a) })", "3 2 1")]
    [InlineData("for-each-pair(1 to 3, 4 to 5, function($a, $b) { $a + $b })", "5 7")]
    [InlineData("for-each-pair(('a','b'), ('x','y'), concat#2)", "ax by")]
    [InlineData("apply(concat#3, ['a','b','c'])", "abc")]
    [InlineData("apply(function() { 7 }, [])", "7")]
    public void HigherOrder(string expr, string expected) => Assert.Equal(expected, V(expr));

    [Theory]
    [InlineData("filter(1 to 3, function($x) { $x })", "XPTY0004")]          // the result must be an xs:boolean, no EBV
    [InlineData("filter(1 to 3, function($x, $y) { true() })", "XPTY0004")]  // wrong arity
    [InlineData("for-each(1 to 3, 5)", "XPTY0004")]                          // not a function
    [InlineData("apply(concat#3, ['a','b'])", "FOAP0001")]
    [InlineData("apply(concat#3, 'x')", "XPTY0004")]
    [InlineData("fold-left(1 to 3, 0, function($a) { $a })", "XPTY0004")]
    public void HigherOrderErrors(string expr, string code) => Assert.Equal(code, Code(expr));

    [Theory]
    [InlineData("sort((3, 1, 2))", "1 2 3")]
    [InlineData("sort(('b', 'C', 'a'))", "C a b")]            // code point order
    [InlineData("sort((1, 'a'), (), function($x) { string($x) })", "1 a")]
    [InlineData("sort(('bb', 'a', 'ccc'), (), string-length#1)", "a bb ccc")]
    [InlineData("sort((3, 1, 2), (), function($x) { -$x })", "3 2 1")]
    [InlineData("sort((xs:double('NaN'), 1, -1))", "NaN -1 1")]
    [InlineData("sort(((1,'b'), (1,'a')) ! string-join(., ''), (), function($s) { $s })", "1a 1b")]
    [InlineData("sort(1 to 3, (), function($x) { ($x mod 2, $x) })", "2 1 3")]  // composite keys
    [InlineData("sort((), ())", "")]
    [InlineData("sort(('b','a'), 'http://www.w3.org/2005/xpath-functions/collation/codepoint')", "a b")]
    public void Sort(string expr, string expected) => Assert.Equal(expected, V(expr));

    [Fact]
    public void SortIsStable() =>
        Assert.Equal("b1 a1 b2 a2", V("sort(('b1','a1','b2','a2'), (), function($s) { 1 })"));

    [Theory]
    [InlineData("sort((1, 'a'))", "XPTY0004")]
    [InlineData("sort((1, 2), 'http://example.org/no-such-collation')", "FOCH0002")]
    [InlineData("sort((1, 2), (), 3)", "XPTY0004")]
    public void SortErrors(string expr, string code) => Assert.Equal(code, Code(expr));

    [Theory]
    [InlineData("head((1, 2, 3))", "1")]
    [InlineData("head(())", "")]
    [InlineData("tail((1, 2, 3))", "2 3")]
    [InlineData("tail(1)", "")]
    [InlineData("tail(())", "")]
    [InlineData("count(tail(1 to 100000))", "99999")]
    public void HeadTail(string expr, string expected) => Assert.Equal(expected, V(expr));

    private const string Doc = "parse-xml('<a><b id=\"1\"><c/><c/></b><d>t</d><!--k--><?p q?></a>')";

    [Theory]
    [InlineData("has-children(" + Doc + ")", "true")]
    [InlineData("has-children(" + Doc + "/a/b/c[1])", "false")]
    [InlineData("has-children(())", "false")]
    [InlineData("has-children(" + Doc + "/a/b/@id)", "false")]
    [InlineData("path(())", "")]
    [InlineData("path(" + Doc + ")", "/")]
    [InlineData("path(" + Doc + "/a)", "/Q{}a[1]")]
    [InlineData("path(" + Doc + "/a/b/c[2])", "/Q{}a[1]/Q{}b[1]/Q{}c[2]")]
    [InlineData("path(" + Doc + "/a/b/@id)", "/Q{}a[1]/Q{}b[1]/@id")]
    [InlineData("path(" + Doc + "/a/d/text())", "/Q{}a[1]/Q{}d[1]/text()[1]")]
    [InlineData("path(" + Doc + "/a/comment())", "/Q{}a[1]/comment()[1]")]
    [InlineData("path(" + Doc + "/a/processing-instruction())", "/Q{}a[1]/processing-instruction(p)[1]")]
    [InlineData("path(<x a='1'/>/@a)", "Q{http://www.w3.org/2005/xpath-functions}root()/@a")]
    [InlineData("path(<x/>)", "Q{http://www.w3.org/2005/xpath-functions}root()")]
    public void HasChildrenAndPath(string expr, string expected) => Assert.Equal(expected, V(expr));

    [Theory]
    [InlineData("count(innermost((" + Doc + "//*)))", "3")]                         // two c and d
    [InlineData("count(outermost((" + Doc + "//*)))", "1")]                         // a
    [InlineData("innermost(" + Doc + "//*) ! name()", "c c d")]
    [InlineData("outermost(" + Doc + "//(b | c)) ! name()", "b")]
    [InlineData("count(innermost(()))", "0")]
    [InlineData("count(outermost(" + Doc + "//c | " + Doc + "//c))", "4")]          // two separate documents
    public void InnermostOutermost(string expr, string expected) => Assert.Equal(expected, V(expr));

    [Fact]
    public void InnermostRejectsNonNodes() => Assert.Equal("XPTY0004", Code("innermost((1, 2))"));

    // ---------------------------------------------------------------- function-lookup and the signature table

    [Theory]
    [InlineData("function-lookup(xs:QName('fn:for-each'), 2)(1 to 3, function($x) { $x + 1 })", "2 3 4")]
    [InlineData("function-lookup(QName('http://www.w3.org/2005/xpath-functions', 'sort'), 1)((3, 1, 2))", "1 2 3")]
    [InlineData("function-lookup(QName('http://www.w3.org/2005/xpath-functions', 'head'), 1)((5, 6))", "5")]
    [InlineData("function-lookup(QName('http://www.w3.org/2005/xpath-functions', 'sort'), 4) => empty()", "true")]
    [InlineData("function-lookup(QName('http://www.w3.org/2005/xpath-functions', 'path'), 0) => exists()", "true")]
    [InlineData("function-lookup(QName('http://www.w3.org/2005/xpath-functions', 'node-name'), 0) => exists()", "true")]
    public void FunctionLookup(string expr, string expected)
    {
        if (expr.Contains("xs:QName('fn:for-each')")) expr = expr.Replace("xs:QName('fn:for-each')", "QName('http://www.w3.org/2005/xpath-functions', 'for-each')");
        Assert.Equal(expected, V(expr));
    }

    [Theory]
    [InlineData("abs#1 instance of function(xs:numeric?) as xs:numeric?", "true")]
    [InlineData("abs#1 instance of function(item()*) as item()*", "false")]       // arguments are contravariant
    [InlineData("abs#1 instance of function(xs:integer) as xs:numeric?", "true")]
    [InlineData("concat#3 instance of function(*)", "true")]
    [InlineData("string-join#2 instance of function(xs:anyAtomicType*, xs:string) as xs:string", "true")]
    [InlineData("count#1 instance of function(item()*) as xs:integer", "true")]
    [InlineData("for-each#2 instance of function(item()*, function(item()) as item()*) as item()*", "true")]
    [InlineData("xs:integer#1 instance of function(xs:anyAtomicType?) as xs:integer?", "true")]
    [InlineData("map:get#2 instance of function(map(*), xs:anyAtomicType) as item()*", "true")]
    [InlineData("array:size#1 instance of function(array(*)) as xs:integer", "true")]
    [InlineData("function-arity(sort#3)", "3")]
    [InlineData("abs#1(xs:untypedAtomic('-3'))", "3")]                           // coercion of untypedAtomic to xs:double, then abs
    [InlineData("string-length#1(())", "0")]
    public void SignaturesAreTyped(string expr, string expected) => Assert.Equal(expected, V(expr));

    [Fact]
    public void TypedSignatureRejectsWrongArgument() => Assert.Equal("XPTY0004", Code("abs#1('x')"));

    [Fact]
    public void ListConstructors()
    {
        Assert.Equal("3", V("count(xs:IDREFS('a b c'))"));
        Assert.Equal("NMTOKEN", V("xs:NMTOKENS('a b')[1] ! (if (. instance of xs:NMTOKEN) then 'NMTOKEN' else 'other')"));
        Assert.Equal("FORG0001", Code("xs:ENTITIES('  ')"));
    }

    [Fact]
    public void TwoPointZeroModeHasNoneOfThem()
    {
        foreach (var f in new[] { "for-each(1, abs#1)", "filter(1, boolean#1)", "fold-left(1, 1, concat#2)", "head(1)", "tail(1)", "sort(1)", "path(.)", "innermost(.)", "has-children(.)" })
            Assert.Equal("XPST0017", Code(f, XPathLanguageVersion.XPath20));
    }

    [Fact]
    public void ThreePointZeroModeHasNoSortOrApply()
    {
        Assert.Equal("XPST0017", Code("sort((2,1))", XPathLanguageVersion.XPath30));
        Assert.Equal("XPST0017", Code("apply(abs#1, [1])", XPathLanguageVersion.XPath30));
        Assert.Equal("2 3", X.Str(Run("for-each(1 to 2, function($x) { $x + 1 })", XPathLanguageVersion.XPath30)));
    }

    [Fact]
    public void SignatureTableParses()
    {
        var all = FunctionSignaturesModule.All;
        Assert.True(all.Count > 400);
        Assert.All(all, e => Assert.Equal(e.Arity, e.Signature.ParamTypes.Length));
    }

    /// <summary>Every function that the 3.1 library registers and that the table lists is reachable as a function item with the table's signature.</summary>
    [Fact]
    public void EveryRegisteredFunctionInTheTableHasASignature()
    {
        var lib = FunctionLibrary.ForVersion(XPathLanguageVersion.XPath31);
        int checkedCount = 0;
        foreach (var (name, arity, sig) in FunctionSignaturesModule.All)
        {
            if (!lib.TryGet(name, arity, out _)) continue;
            Assert.True(lib.TryGetSignature(name, arity, out var got), $"{name}#{arity}");
            Assert.Equal(sig.ParamTypes.Length, got.ParamTypes.Length);
            checkedCount++;
        }
        Assert.True(checkedCount > 250, $"only {checkedCount} functions are both registered and in the signature table");
    }

    /// <summary>The table must cover every arity of the F&amp;O 3.1 functions the library provides: a registered function without a signature is untyped.</summary>
    [Fact]
    public void AllFnFunctionsOfTheLibraryAreInTheTable()
    {
        var lib = FunctionLibrary.ForVersion(XPathLanguageVersion.XPath31);
        var missing = new List<string>();
        foreach (var ns in new[] { SignatureParser.Fn, SignatureParser.Math, SignatureParser.Map, SignatureParser.Array })
        {
            foreach (var local in AllLocalNames(ns))
                for (int arity = 0; arity <= 5; arity++)
                    if (lib.TryGet(new QName(ns, local), arity, out _) && !lib.TryGetSignature(new QName(ns, local), arity, out _))
                        missing.Add($"{local}#{arity}");
        }
        Assert.Empty(missing);
    }

    private static IEnumerable<string> AllLocalNames(string ns) =>
        FunctionSignaturesModule.All.Where(e => e.Name.Namespace == ns).Select(e => e.Name.Local).Distinct();
}
