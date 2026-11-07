using Xslt.XPath.Evaluation;
using Xslt.XPath.Functions;
using Xslt.XPath.Parsing;
using Xslt.XPath.Tests.Evaluation;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Tests.GrammarAndFunctionItems;

/// <summary>Let, EQNames, function items (named references, inline functions, dynamic calls, partial application), arrow, switch.</summary>
public class GrammarAndFunctionItemTests
{
    private static StaticContext Sc(XPathLanguageVersion v) =>
        StaticContext.Default.WithLanguageVersion(v).WithNamespace("ex", "urn:example");

    private static XdmSequence Run(string xpath, XPathLanguageVersion v = XPathLanguageVersion.XPath31, string? xml = null)
    {
        var e = XPathExpression.Compile(xpath, Sc(v));
        return xml == null ? e.Evaluate((IItem?)null) : e.Evaluate(X.Parse(xml));
    }

    private static string V(string xpath, string? xml = null) => X.Str(Run(xpath, XPathLanguageVersion.XPath31, xml));

    private static string Code(string xpath, XPathLanguageVersion v = XPathLanguageVersion.XPath31)
    {
        try { Run(xpath, v); }
        catch (XPathDynamicException e) { return e.ErrorCode; }
        catch (XPathStaticException e) { return e.ErrorCode; }
        return "NO-ERROR";
    }

    // ---------------------------------------------------------------- let

    [Theory]
    [InlineData("let $x := 1 return $x + 1", "2")]
    [InlineData("let $x := 1, $y := $x + 1 return ($x, $y)", "1 2")]            // sequential scope
    [InlineData("let $x := 1 return let $x := 2 return $x", "2")]
    [InlineData("let $x := (1,2,3) return count($x)", "3")]
    [InlineData("(let $x := 5 return $x), 6", "5 6")]
    [InlineData("for $i in (1,2) return let $j := $i * 10 return $j", "10 20")]
    public void Let(string expr, string expected) => Assert.Equal(expected, V(expr));

    [Fact]
    public void LetIsStaticallyScoped()
    {
        var sc = Sc(XPathLanguageVersion.XPath31).WithVariables([]);
        Assert.Equal("XPST0008", Assert.Throws<XPathStaticException>(() => XPathExpression.Compile("let $x := $y return 1", sc)).ErrorCode);
        Assert.Equal("XPST0008", Assert.Throws<XPathStaticException>(() => XPathExpression.Compile("(let $x := 1 return $x) + $x", sc)).ErrorCode);
        Assert.Equal("XPST0008", Assert.Throws<XPathStaticException>(() => XPathExpression.Compile("let $x := $x return 1", sc)).ErrorCode);
    }

    [Fact]
    public void LetRestoresTheScope() => Assert.Equal("1 2", V("let $x := 1 return ((let $x := 2 return ()), $x, 2)"));

    // ---------------------------------------------------------------- EQName

    [Fact]
    public void BracedNames()
    {
        Assert.Equal("3", V("Q{http://www.w3.org/2005/xpath-functions}abs(-3)"));
        Assert.Equal("true", V("Q{http://www.w3.org/2001/XMLSchema}integer('3') eq 3"));
        Assert.Equal("1", V("count(/*:root/Q{}a[@id = '1'])", "<root><a id='1'/><a id='2'/></root>"));
        Assert.Equal("1", V("count(/root/Q{urn:q}a)", "<root xmlns:q='urn:q'><q:a/><a/></root>"));
        Assert.Equal("2", V("count(/root/Q{urn:q}*)", "<root xmlns:q='urn:q'><q:a/><q:b/><a/></root>"));
        Assert.Equal("1", V("count(/root/Q{}*)", "<root xmlns:q='urn:q'><q:a/><q:b/><a/></root>"));
        Assert.Equal("5", V("let $Q{urn:v}x := 5 return $Q{urn:v}x"));
        Assert.Equal("x", V("/root/@Q{}k/string()", "<root k='x'/>"));
    }

    [Fact]
    public void BracedUriWhitespaceIsCollapsed() => Assert.Equal("3", V("Q{ http://www.w3.org/2005/xpath-functions  }abs(-3)"));

    [Theory]
    [InlineData("Q{urn:x")]
    [InlineData("Q{urn:x}")]
    [InlineData("Q{a{b}c")]
    public void MalformedBracedNames(string expr) => Assert.Equal("XPST0003", Code(expr));

    // ---------------------------------------------------------------- named function references

    [Fact]
    public void NamedFunctionReferences()
    {
        Assert.Equal("3", V("abs#1(-3)"));
        Assert.Equal("3", V("fn:abs#1(-3)"));
        Assert.Equal("ab", V("concat#2('a', 'b')"));
        Assert.Equal("abc", V("concat#3('a', 'b', 'c')"));
        Assert.Equal("true", V("abs#1 instance of function(*)"));
        Assert.Equal("1 2 3", V("(abs#1)(-1), abs#1(2), (abs#1)(-3)"));
        Assert.Equal("a", V("let $f := upper-case#1 return lower-case($f('A'))"));
    }

    [Fact]
    public void NamedReferenceToUnknownFunctionIsStatic()
    {
        Assert.Equal("XPST0017", Code("nofn#1"));
        Assert.Equal("XPST0017", Code("abs#3"));
        Assert.Equal("XPST0017", Code("ex:nofn#0"));
        Assert.Equal("XPST0003", Code("exists(attribute#0)"));
        Assert.Equal("XPST0003", Code("exists(if#1)"));
        Assert.Equal("XPST0003", Code("exists(function#1)"));
        Assert.Equal("XQST0070", Code("/Q{ http://www.w3.org/2000/xmlns/}a"));
        Assert.Equal("FOAR0002", Code("abs#340282366920938463463374607431768211456"));
    }

    [Fact]
    public void ContextDependentBuiltinCapturesTheFocus()
    {
        Assert.Equal("root", V("/root/name#0()", "<root/>"));
        Assert.Equal("1", V("/root/string#0()", "<root>1</root>"));
        Assert.Equal("2", V("(10, 20, 30)[position#0() = 2] div 10"));   // the reference is made per context item
        Assert.Equal("true", V("let $f := /root/name#0 return exists($f)", "<root/>"));
        Assert.Equal("root", V("let $f := /root/name#0 return $f()", "<root/>"));
        Assert.Equal("XPDY0002", Code("let $f := name#0 return $f()"));
    }

    [Fact]
    public void ArityMismatchOnDynamicCall()
    {
        Assert.Equal("XPTY0004", Code("abs#1()"));
        Assert.Equal("XPTY0004", Code("abs#1(1, 2)"));
    }

    // ---------------------------------------------------------------- inline functions

    [Theory]
    [InlineData("function($x) { $x + 1 }(2)", "3")]
    [InlineData("(function($x, $y) { $x * $y })(3, 4)", "12")]
    [InlineData("function() { 42 }()", "42")]
    [InlineData("function() {}()", "")]
    [InlineData("let $f := function($x as xs:integer) as xs:integer { $x * 2 } return $f(5)", "10")]
    [InlineData("let $n := 10, $f := function($x) { $x + $n } return $f(1)", "11")]    // closure
    [InlineData("let $n := 10, $f := function($x) { $x + $n }, $n := 20 return $f(1)", "11")]  // captured at definition
    [InlineData("function($x) { function($y) { $x + $y } }(1)(2)", "3")]
    [InlineData("let $compose := function($f, $g) { function($x) { $g($f($x)) } } return $compose(abs#1, function($v) { $v + 1 })(-5)", "6")]
    [InlineData("for $i in 1 to 3 return function() { $i }() ", "1 2 3")]
    [InlineData("(1 to 3) ! function($x) { $x * $x }(.)", "1 4 9")]
    [InlineData("let $fs := (function() { 1 }, function() { 2 }) return $fs[2]()", "2")]
    public void InlineFunctions(string expr, string expected) => Assert.Equal(expected, V(expr));

    [Fact]
    public void InlineFunctionBodyHasNoFocus()
    {
        Assert.Equal("XPDY0002", Code("(1,2)[function() { . }() = 1]"));
        Assert.Equal("XPDY0002", Code("function() { position() }()"));
    }

    [Fact]
    public void InlineFunctionDoesNotDisturbTheCallersFocus()
    {
        Assert.Equal("3 1", V("(function($x) { $x }(3), position())", "<r/>"));
        Assert.Equal("a b", V("/r/* ! (function($x) { $x }(.)/name())", "<r><a/><b/></r>"));
    }

    [Fact]
    public void DuplicateParameterNames() => Assert.Equal("XQST0039", Code("function($a, $a) { 1 }"));

    [Fact]
    public void InlineFunctionStaticChecks()
    {
        var sc = Sc(XPathLanguageVersion.XPath31).WithVariables([]);
        Assert.Equal("XPST0008", Assert.Throws<XPathStaticException>(() => XPathExpression.Compile("function($x) { $y }", sc)).ErrorCode);
        Assert.Equal("XPST0008", Assert.Throws<XPathStaticException>(() => XPathExpression.Compile("(function($x) { $x }, $x)", sc)).ErrorCode);
        Assert.Equal("XPST0051", Assert.Throws<XPathStaticException>(() => XPathExpression.Compile("function($x as xs:nope) { 1 }", sc)).ErrorCode);
        XPathExpression.Compile("function($x) { $x }", sc);
    }

    [Fact]
    public void ParameterAndResultCoercion()
    {
        Assert.Equal("5", V("function($x as xs:integer) { $x }(5)"));
        Assert.Equal("XPTY0004", Code("function($x as xs:integer) { $x }('a')"));
        Assert.Equal("XPTY0004", Code("function($x as xs:integer) { $x }(())"));
        Assert.Equal("XPTY0004", Code("function($x as xs:integer) { $x }((1,2))"));
        Assert.Equal("", V("function($x as xs:integer?) { $x }(())"));
        Assert.Equal("3", V("function($x as xs:integer*) { count($x) }((1,2,3))"));
        // untypedAtomic is cast to the declared type, nodes are atomized
        Assert.Equal("7", V("function($x as xs:integer) { $x + 2 }(/r)", "<r>5</r>"));
        // numeric promotion
        Assert.Equal("true", V("function($x as xs:double) { $x instance of xs:double }(5)"));
        Assert.Equal("true", V("function($x as xs:double) { $x instance of xs:double }(1.5)"));
        // URI promotion
        Assert.Equal("true", V("function($x as xs:string) { $x instance of xs:string }(xs:anyURI('u'))"));
        Assert.Equal("XPTY0004", Code("function($x as xs:integer) { $x }(1.5)"));
        // result
        Assert.Equal("XPTY0004", Code("function() as xs:integer { 'a' }()"));
        Assert.Equal("XPTY0004", Code("function() as xs:integer { () }()"));
        Assert.Equal("5", V("function() as xs:integer { 5 }()"));
        Assert.Equal("XPTY0004", Code("function($e as element()) { 1 }(1)"));
        Assert.Equal("1", V("function($e as element()) { 1 }(/r)", "<r/>"));
    }

    [Fact]
    public void FunctionTypedParametersAreCoerced()
    {
        Assert.Equal("6", V("function($f as function(xs:integer) as xs:integer) { $f(5) }(function($x) { $x + 1 })"));
        Assert.Equal("XPTY0004", Code("function($f as function(xs:integer) as xs:integer) { $f(5) }(1)"));
        Assert.Equal("XPTY0004", Code("function($f as function(xs:integer) as xs:integer) { $f(5) }(function() { 1 })"));   // wrong arity
        // function coercion wraps: the argument is converted to the declared parameter type of the expected signature
        Assert.Equal("XPTY0004", Code("function($f as function(xs:integer) as xs:integer) { $f(5) }(function($x) { 'a' })"));
        Assert.Equal("7", V("function($f as function(xs:integer) as xs:integer) { $f(5) }(function($x) { $x + 2 })"));
    }

    // ---------------------------------------------------------------- dynamic calls

    [Fact]
    public void DynamicCallErrors()
    {
        Assert.Equal("XPTY0004", Code("1(2)"));
        Assert.Equal("XPTY0004", Code("()(2)"));
        Assert.Equal("XPTY0004", Code("(abs#1, abs#1)(2)"));
        Assert.Equal("XPTY0004", Code("'a'()"));
    }

    [Fact]
    public void FunctionItemsAreNotAtomizable()
    {
        Assert.Equal("FOTY0013", Code("data(abs#1)"));
        Assert.Equal("FOTY0013", Code("abs#1 + 1"));
        Assert.Equal("FOTY0013", Code("abs#1 = 1"));
        Assert.Equal("FOTY0014", Code("string(abs#1)"));
        Assert.Equal("FORG0006", Code("boolean(abs#1)"));
        Assert.Equal("FORG0006", Code("if (abs#1) then 1 else 2"));
    }

    [Fact]
    public void FunctionItemsInSequencesAndPaths()
    {
        Assert.Equal("2", V("count((abs#1, function() { 1 }))"));
        Assert.Equal("3", V("/r/(function($x) { count($x) })(*)", "<r><a/><b/><c/></r>"));
    }

    // ---------------------------------------------------------------- partial application

    [Theory]
    [InlineData("let $f := concat(?, '-', ?) return $f('a', 'b')", "a-b")]
    [InlineData("let $f := concat('x', ?, 'z') return $f('y')", "xyz")]
    [InlineData("let $f := substring(?, 2) return $f('hello')", "ello")]
    [InlineData("let $add := function($a, $b) { $a + $b }, $inc := $add(1, ?) return $inc(41)", "42")]
    [InlineData("let $f := function($a, $b, $c) { $a || $b || $c }(?, 'b', ?) return $f('a', 'c')", "abc")]
    [InlineData("function-arity(concat(?, 'b'))", "1")]
    [InlineData("function-arity(substring(?, ?, ?))", "3")]
    [InlineData("string-join((1,2,3) ! string(let $p := (function($a, $b) { $a * $b })(?, 2) return $p(.)), ',')", "2,4,6")]
    public void PartialApplication(string expr, string expected) => Assert.Equal(expected, V(expr));

    [Fact]
    public void PartialApplicationErrors()
    {
        Assert.Equal("XPST0017", Code("concat(?)"));   // no concat#1
        Assert.Equal("XPST0017", Code("nofn(?)"));
        Assert.Equal("XPTY0004", Code("let $f := function($a) { $a } return $f(?, ?)"));
        Assert.Equal("XPTY0004", Code("1(?)"));
    }

    [Fact]
    public void PartialApplicationBindsTheFocusOfBuiltIns()
    {
        Assert.Equal("a", V("/r/(substring-before(., ?))('b')", "<r>ab</r>"));
    }

    // ---------------------------------------------------------------- arrow

    [Theory]
    [InlineData("'abc' => upper-case()", "ABC")]
    [InlineData("'abc' => upper-case() => lower-case()", "abc")]
    [InlineData("'a,b' => tokenize(',') => count()", "2")]
    [InlineData("(1,2,3) => count()", "3")]
    [InlineData("-3 => abs()", "3")]
    [InlineData("1 + 2 => abs()", "3")]                                   // binds tighter than +
    [InlineData("'x' => concat('y', 'z')", "xyz")]
    [InlineData("let $f := function($a, $b) { $a - $b } return 10 => $f(3)", "7")]
    [InlineData("10 => (function($a, $b) { $a - $b })(4)", "6")]
    public void Arrow(string expr, string expected) => Assert.Equal(expected, V(expr));

    [Fact]
    public void ArrowBindsTighterThanCast() => Assert.Equal("3", V("-3 => abs() cast as xs:integer"));

    [Fact]
    public void ArrowWithPlaceholderIsPartialApplication() => Assert.Equal("ab", V("let $f := 'a' => concat(?) return $f('b')"));

    // ---------------------------------------------------------------- switch

    [Theory]
    [InlineData("switch (1) case 1 return 'one' case 2 return 'two' default return 'many'", "one")]
    [InlineData("switch (2) case 1 return 'one' case 2 case 3 return 'two or three' default return 'many'", "two or three")]
    [InlineData("switch (9) case 1 return 'one' default return 'many'", "many")]
    [InlineData("switch ('a') case 'a' return 1 default return 2", "1")]
    [InlineData("switch (()) case () return 'empty' default return 'x'", "empty")]
    [InlineData("switch (1) case 'a' return 'str' default return 'other'", "other")]     // incomparable: no match
    [InlineData("switch (xs:double('NaN')) case xs:double('NaN') return 'nan' default return 'x'", "nan")]
    [InlineData("switch (1.0) case 1 return 'int' default return 'x'", "int")]
    public void Switch(string expr, string expected) => Assert.Equal(expected, V(expr));

    // ---------------------------------------------------------------- function-name, function-arity, function-lookup

    [Fact]
    public void FunctionNameArityLookup()
    {
        Assert.Equal("true", V("function-name(abs#1) eq xs:QName('fn:abs')"));
        Assert.Equal("", V("function-name(function() { 1 })"));
        Assert.Equal("", V("function-name(concat(?, 'a'))"));
        Assert.Equal("1", V("function-arity(abs#1)"));
        Assert.Equal("2", V("function-arity(function($a, $b) { 1 })"));
        Assert.Equal("3", V("function-lookup(xs:QName('fn:abs'), 1)(-3)"));
        Assert.Equal("", V("function-lookup(xs:QName('fn:abs'), 5)"));
        Assert.Equal("", V("function-lookup(xs:QName('ex:nope'), 1)"));
        Assert.Equal("ab", V("function-lookup(xs:QName('fn:concat'), 2)('a', 'b')"));
        Assert.Equal("r", V("/r/function-lookup(xs:QName('fn:name'), 0)()", "<r/>"));
        Assert.Equal("XPTY0004", Code("function-name(1)"));
        Assert.Equal("XPTY0004", Code("function-arity(())"));
    }

    // ---------------------------------------------------------------- type tests

    [Theory]
    [InlineData("abs#1 instance of function(*)", "true")]
    [InlineData("abs#1 instance of function(*)?", "true")]
    [InlineData("1 instance of function(*)", "false")]
    [InlineData("() instance of function(*)?", "true")]
    [InlineData("() instance of function(*)", "false")]
    [InlineData("(abs#1, abs#1) instance of function(*)+", "true")]
    [InlineData("function($x) { $x } instance of function(item()*) as item()*", "true")]
    [InlineData("function($x) { $x } instance of function(*)", "true")]
    [InlineData("function($x) { $x } instance of function(item()*, item()*) as item()*", "false")]  // arity
    [InlineData("function($x as xs:integer) as xs:integer { $x } instance of function(xs:integer) as xs:integer", "true")]
    [InlineData("function($x as xs:integer) as xs:integer { $x } instance of function(xs:integer) as xs:decimal", "true")]
    [InlineData("function($x as xs:integer) as xs:integer { $x } instance of function(xs:integer) as xs:string", "false")]
    [InlineData("function($x as xs:decimal) as xs:integer { 1 } instance of function(xs:integer) as xs:integer", "true")]  // contravariant
    [InlineData("function($x as xs:integer) as xs:integer { 1 } instance of function(xs:decimal) as xs:integer", "false")]
    [InlineData("function($x) { $x } instance of function(xs:integer) as xs:integer", "false")]   // result item()* is not xs:integer
    [InlineData("function($x as xs:integer?) as xs:integer { 1 } instance of function(xs:integer) as xs:integer", "true")]
    [InlineData("function() as empty-sequence() { () } instance of function() as xs:integer?", "true")]
    [InlineData("(function() { 1 }) instance of (function(*))", "true")]
    [InlineData("(1, 2) instance of (xs:integer)+", "true")]
    [InlineData("(1, 'a') instance of (xs:integer | xs:string)+", "ERR")]
    [InlineData("function() { 1 } instance of item()", "true")]
    [InlineData("function() { 1 } instance of node()", "false")]
    [InlineData("function() { 1 } instance of xs:anyAtomicType", "false")]
    [InlineData("(function() { 1 }) treat as function(*)", "")]
    public void FunctionTypes(string expr, string expected)
    {
        if (expected == "ERR") { Assert.Equal("XPST0003", Code(expr)); return; }
        if (expr.Contains("treat as")) { Assert.Equal("NO-ERROR", Code(expr)); return; }
        Assert.Equal(expected, V(expr));
    }

    [Fact]
    public void TreatAsFunctionFails() => Assert.Equal("XPDY0050", Code("1 treat as function(*)"));

    [Fact]
    public void FunctionTypeSyntaxErrors()
    {
        Assert.Equal("XPST0003", Code("1 instance of function(xs:integer)"));      // missing 'as'
        Assert.Equal("XPST0003", Code("1 instance of function(*"));
        Assert.Equal("XPST0003", Code("1 instance of (xs:integer+)"));
        Assert.Equal("XPST0051", Code("1 instance of function(xs:nope) as item()"));
    }

    // ---------------------------------------------------------------- keywords stay usable as names

    [Fact]
    public void KeywordsAsElementNames()
    {
        var xml = "<r><let>1</let><function>2</function><switch>3</switch><case>4</case><default>5</default></r>";
        Assert.Equal("1", V("/r/let", xml));
        Assert.Equal("2", V("/r/function", xml));
        Assert.Equal("3", V("/r/switch", xml));
        Assert.Equal("45", V("/r/case/string() || /r/default", xml));
        Assert.Equal("1", V("/r/(let)", xml));
    }

    [Fact]
    public void ReservedFunctionNamesAreNotCallable()
    {
        Assert.Equal("XPST0003", Code("switch(1)"));
        Assert.Equal("XPST0003", Code("map(1)"));
        Assert.Equal("XPST0003", Code("array(1)"));
    }

    // ---------------------------------------------------------------- level 3.0 vs 3.1

    [Fact]
    public void ArrowIsXPath31Only()
    {
        Assert.Equal("XPST0003", Code("'a' => upper-case()", XPathLanguageVersion.XPath30));
        Assert.Equal("A", X.Str(Run("'a' => upper-case()")));
    }

    [Fact]
    public void FunctionItemsAreAvailableAt30()
    {
        Assert.Equal("3", X.Str(Run("function($x) { $x + 1 }(2)", XPathLanguageVersion.XPath30)));
        Assert.Equal("3", X.Str(Run("(let $f := abs#1 return $f(-3))", XPathLanguageVersion.XPath30)));
        Assert.Equal("ab", X.Str(Run("concat(?, 'b')('a')", XPathLanguageVersion.XPath30)));
    }

    // ---------------------------------------------------------------- the host hook

    [Fact]
    public void HostFunctionItemsThroughTheResolver()
    {
        var name = new QName("urn:host", "twice");
        var sig = new FunctionSignature([new Xslt.XPath.Ast.SequenceType(new QName("http://www.w3.org/2001/XMLSchema", "integer"), null, ' ')],
            new Xslt.XPath.Ast.SequenceType(new QName("http://www.w3.org/2001/XMLSchema", "integer"), null, ' '));
        var item = new UserFunctionItem(name, sig, (args, _) => XsInteger.Of(((XsInteger)args[0][0]).Value * 2));
        var resolver = new FixedResolver(name, item);
        var sc = Sc(XPathLanguageVersion.XPath31).WithNamespace("h", "urn:host").WithFunction(name, 1, 1, (c, a) => XsInteger.Of(0));
        var ctx = new DynamicContext { FunctionItemResolver = resolver };
        // the library knows h:twice (static check passes), but the lookup in the library wins; use function-lookup for a name only the resolver knows
        var e = XPathExpression.Compile("function-lookup(xs:QName('h:other'), 1)", sc);
        Assert.Empty(e.Evaluate(ctx));
        var other = new QName("urn:host", "other");
        ctx.FunctionItemResolver = new FixedResolver(other, new UserFunctionItem(other, sig, (args, _) => XsInteger.Of(((XsInteger)args[0][0]).Value * 3)));
        var call = XPathExpression.Compile("function-lookup(xs:QName('h:other'), 1)(7)", sc);
        Assert.Equal("21", X.Str(call.Evaluate(ctx)));
        // coercion against the declared signature
        var bad = XPathExpression.Compile("function-lookup(xs:QName('h:other'), 1)('x')", sc);
        Assert.Equal("XPTY0004", Assert.Throws<XPathDynamicException>(() => bad.Evaluate(ctx)).ErrorCode);
    }

    private sealed class FixedResolver(QName name, IItem item) : IFunctionItemResolver
    {
        public IItem? Resolve(QName n, int arity, DynamicContext context) => n == name ? item : null;
    }

    // ---------------------------------------------------------------- the library signature registry

    [Fact]
    public void RegisteredSignaturesTypeBuiltInFunctionItems()
    {
        var lib = FunctionLibrary.Default31.Clone();
        var abs = new QName(Xslt.XPath.Functions.FunctionLibrary.FnNamespace, "abs");
        var num = new Xslt.XPath.Ast.SequenceType(new QName("http://www.w3.org/2001/XMLSchema", "double"), null, '?');
        lib.RegisterSignature(abs, 1, new FunctionSignature([num], num));
        var sc = Sc(XPathLanguageVersion.XPath31).WithFunctions(lib);
        Assert.Equal("true", X.Str(XPathExpression.Compile("abs#1 instance of function(xs:double?) as xs:double?", sc).Evaluate((IItem?)null)));
        Assert.Equal("false", X.Str(XPathExpression.Compile("abs#1 instance of function(xs:string) as xs:double?", sc).Evaluate((IItem?)null)));
        // since X4 every built-in has its F&O signature (concat is function(xs:anyAtomicType?, xs:anyAtomicType?) as xs:string)
        Assert.Equal("true", X.Str(XPathExpression.Compile("concat#2 instance of function(xs:string, xs:string) as xs:string", sc).Evaluate((IItem?)null)));
        Assert.Equal("false", X.Str(XPathExpression.Compile("concat#2 instance of function(xs:string, xs:string) as xs:integer", sc).Evaluate((IItem?)null)));
    }
}
