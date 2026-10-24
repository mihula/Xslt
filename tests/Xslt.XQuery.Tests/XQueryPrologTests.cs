using Xslt.XPath.Ast;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Parsing;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;
using Xslt.XQuery;
using Xslt.XPath;

namespace Xslt.XQuery.Tests;

/// <summary>Package XQ1: prolog declarations, compiler API, static and dynamic context handling. Assertions are on error codes, not messages.</summary>
public class XQueryPrologTests
{
    private static string Run(string query, IItem? contextItem = null, Dictionary<QName, ISequence>? externals = null, XQueryCompiler? compiler = null)
    {
        var exe = (compiler ?? new XQueryCompiler()).Compile(query);
        var result = exe.Evaluate(contextItem, externals);
        return string.Join(" ", Enumerable.Range(0, result.Count).Select(i => result[i].StringValue));
    }

    private static string Code(string query, IItem? contextItem = null, Dictionary<QName, ISequence>? externals = null)
    {
        try { Run(query, contextItem, externals); }
        catch (XPathErrorException e) { return e.ErrorCode; }
        return "no error";
    }

    // ---------------------------------------------------------------- version and module declarations

    [Theory]
    [InlineData("xquery version \"3.1\"; 1", "1")]
    [InlineData("xquery version \"3.0\"; 2", "2")]
    [InlineData("xquery version \"1.0\" encoding \"utf-8\"; 3", "3")]
    [InlineData("xquery encoding \"UTF-8\"; 4", "4")]
    public void VersionDeclarationIsAccepted(string query, string expected) => Assert.Equal(expected, Run(query));

    [Theory]
    [InlineData("xquery version \"9.0\"; 1", "XQST0031")]
    [InlineData("xquery version \"3.1\" encoding \"1bad\"; 1", "XQST0087")]
    [InlineData("xquery version \"3.1\" 1", "XPST0003")]
    [InlineData("xquery version \"3.1\";", "XPST0003")]
    public void BadVersionDeclarationIsAStaticError(string query, string code) => Assert.Equal(code, Code(query));

    [Fact]
    public void LibraryModuleParsesAndCannotBeEvaluatedAsAQuery()
    {
        var ast = XQueryParser.ParseModule("module namespace m = \"urn:m\"; declare function m:f() { 1 };");
        Assert.True(ast.IsLibrary);
        Assert.Equal("urn:m", ast.ModuleNamespace);
        Assert.Equal("m", ast.ModulePrefix);
        Assert.Null(ast.Body);
        Assert.Single(ast.Declarations);
        Assert.Equal("XPST0003", Code("module namespace m = \"urn:m\"; declare function m:f() { 1 };"));
        Assert.Equal("XQST0088", Code("module namespace m = \"\"; declare function m:f() { 1 };"));
    }

    // ---------------------------------------------------------------- namespace declarations

    [Fact]
    public void NamespaceDeclarationsBindPrefixesForTheRestOfTheModule()
    {
        Assert.Equal("urn:a", Run("declare namespace a = \"urn:a\"; namespace-uri-from-QName(xs:QName(\"a:x\"))"));
        Assert.Equal("urn:a", Run("declare namespace a = \"urn:a\"; declare variable $a:v := 1; namespace-uri-from-QName(QName(\"urn:a\", \"a:v\"))"));
    }

    [Theory]
    [InlineData("declare namespace a = \"urn:a\"; declare namespace a = \"urn:b\"; 1", "XQST0033")]
    [InlineData("declare namespace xml = \"urn:x\"; 1", "XQST0070")]
    [InlineData("declare namespace xml = \"http://www.w3.org/XML/1998/namespace\"; 1", "XQST0070")]
    [InlineData("declare namespace xmlns = \"urn:x\"; 1", "XQST0070")]
    [InlineData("declare namespace p = \"http://www.w3.org/XML/1998/namespace\"; 1", "XQST0070")]
    [InlineData("declare default element namespace \"http://www.w3.org/2000/xmlns/\"; 1", "XQST0070")]
    [InlineData("declare default element namespace \"a\"; declare default element namespace \"b\"; 1", "XQST0066")]
    [InlineData("declare default function namespace \"a\"; declare default function namespace \"b\"; 1", "XQST0066")]
    [InlineData("declare namespace a = \"urn:a\"; a:f()", "XPST0017")]
    [InlineData("nope:f()", "XPST0081")]
    public void NamespaceDeclarationErrors(string query, string code) => Assert.Equal(code, Code(query));

    [Fact]
    public void NamespaceDeclarationWithEmptyUriRemovesTheBinding()
    {
        Assert.Equal("XPST0081", Code("declare namespace fn = \"\"; fn:true()"));
    }

    [Fact]
    public void DefaultFunctionNamespaceAppliesToUnprefixedCalls()
    {
        Assert.Equal("5", Run("declare default function namespace \"urn:f\"; declare function f($x) { $x + 1 }; f(4)"));
        Assert.Equal("true", Run("declare default function namespace \"urn:f\"; declare function f() { fn:true() }; f()"));
    }

    [Fact]
    public void DefaultElementNamespaceAppliesToNameTests()
    {
        var doc = XdmTreeBuilder.Parse("<a xmlns=\"urn:d\"><b/></a>").Root;
        Assert.Equal("1", Run("declare default element namespace \"urn:d\"; count(/a/b)", doc));
        Assert.Equal("0", Run("count(/a/b)", doc));
    }

    // ---------------------------------------------------------------- setters

    [Theory]
    [InlineData("declare boundary-space preserve; declare boundary-space strip; 1", "XQST0068")]
    [InlineData("declare ordering ordered; declare ordering unordered; 1", "XQST0065")]
    [InlineData("declare default order empty greatest; declare default order empty least; 1", "XQST0069")]
    [InlineData("declare construction strip; declare construction preserve; 1", "XQST0067")]
    [InlineData("declare copy-namespaces preserve, inherit; declare copy-namespaces no-preserve, no-inherit; 1", "XQST0055")]
    [InlineData("declare base-uri \"urn:a\"; declare base-uri \"urn:b\"; 1", "XQST0032")]
    [InlineData("declare default collation \"http://www.w3.org/2005/xpath-functions/collation/codepoint\"; declare default collation \"http://www.w3.org/2005/xpath-functions/collation/codepoint\"; 1", "XQST0038")]
    [InlineData("declare default collation \"urn:unknown-collation\"; 1", "XQST0038")]
    public void SetterErrors(string query, string code) => Assert.Equal(code, Code(query));

    [Fact]
    public void SettersAreRecordedInTheStaticContext()
    {
        var exe = new XQueryCompiler().Compile(
            "declare boundary-space preserve; declare ordering unordered; declare default order empty greatest; declare construction preserve; " +
            "declare copy-namespaces no-preserve, no-inherit; 1");
        var s = exe.StaticContext.XQuery;
        Assert.True(s.BoundarySpacePreserve);
        Assert.False(s.OrderingOrdered);
        Assert.True(s.EmptyGreatest);
        Assert.True(s.ConstructionPreserve);
        Assert.False(s.CopyNamespacesPreserve);
        Assert.False(s.CopyNamespacesInherit);
        Assert.Equal(XQueryStaticSettings.Default, new XQueryCompiler().Compile("1").StaticContext.XQuery);
    }

    [Fact]
    public void BaseUriDeclarationSetsAndResolvesTheStaticBaseUri()
    {
        Assert.Equal("http://example.org/a/", Run("declare base-uri \"http://example.org/a/\"; static-base-uri()"));
        Assert.Equal("http://example.org/a/b/", Run("declare base-uri \"b/\"; static-base-uri()", compiler: new XQueryCompiler { StaticBaseUri = "http://example.org/a/" }));
        Assert.Equal("http://example.org/x", Run("declare base-uri \"  http://example.org/x \"; static-base-uri()"));
    }

    [Fact]
    public void DefaultCollationDeclarationChangesStringComparisons()
    {
        Assert.Equal("true", Run("declare default collation \"http://www.w3.org/2005/xpath-functions/collation/codepoint\"; 'a' lt 'b'"));
    }

    [Fact]
    public void DecimalFormatDeclarations()
    {
        Assert.Equal("1.234,5", Run("declare decimal-format local:eu decimal-separator = \",\" grouping-separator = \".\"; format-number(1234.5, '#.###,0', 'local:eu')"));
        Assert.Equal("1x234", Run("declare default decimal-format grouping-separator = \"x\"; format-number(1234, '#x###')"));
        Assert.Equal("XQST0111", Code("declare default decimal-format; declare default decimal-format; 1"));
        Assert.Equal("XQST0111", Code("declare decimal-format local:a; declare decimal-format local:a; 1"));
        Assert.Equal("XQST0114", Code("declare default decimal-format percent = \"p\" percent = \"q\"; 1"));
        Assert.Equal("XQST0097", Code("declare default decimal-format percent = \"pp\"; 1"));
        Assert.Equal("XQST0097", Code("declare default decimal-format zero-digit = \"a\"; 1"));
        Assert.Equal("XQST0098", Code("declare default decimal-format percent = \"#\"; 1"));
        Assert.Equal("XQST0098", Code("declare default decimal-format decimal-separator = \"6\"; 1"));
    }

    [Fact]
    public void OptionDeclarationsAreRecorded()
    {
        var exe = new XQueryCompiler().Compile("declare namespace o = \"urn:o\"; declare option o:x \"v\"; declare option local:y 'w'; 1");
        Assert.Equal(2, exe.Options.Count);
        Assert.Equal(new QName("urn:o", "x"), exe.Options[0].Name);
        Assert.Equal("v", exe.Options[0].Value);
        Assert.Equal("XQST0123", Code("declare option myopt \"v\"; 1"));
        Assert.Equal("XPST0081", Code("declare option p:x \"v\"; 1"));
        Assert.Equal("XPST0003", Code("declare option local:x; 1"));
    }

    [Fact]
    public void DeclarationOrderIsEnforced()
    {
        Assert.Equal("XPST0003", Code("declare variable $x := 1; declare boundary-space strip; $x"));
        Assert.Equal("XPST0003", Code("declare function local:f() { 1 }; declare namespace a = \"urn:a\"; 1"));
        Assert.Equal("1", Run("declare namespace a = \"urn:a\"; declare boundary-space strip; declare default order empty least; declare variable $x := 1; $x"));
        Assert.Equal("XPST0003", Code("declare namespace a = \"urn:a\" 1"));
    }

    [Fact]
    public void ImportsAreParsedAndSchemaImportIsRefused()
    {
        var ast = XQueryParser.ParseModule("import module namespace m = \"urn:m\" at \"a.xq\", \"b.xq\"; 1");
        var imp = Assert.IsType<ModuleImport>(Assert.Single(ast.Declarations));
        Assert.Equal("m", imp.Prefix);
        Assert.Equal("urn:m", imp.Uri);
        Assert.Equal(["a.xq", "b.xq"], imp.LocationHints);
        Assert.Equal("XQST0047", Code("import module namespace a = \"urn:m\"; import module namespace b = \"urn:m\"; 1"));
        Assert.Equal("XQST0088", Code("import module \"\"; 1"));
        Assert.Equal("XQST0009", Code("import schema \"urn:s\"; 1"));
        Assert.Equal("XQST0033", Code("declare namespace m = \"urn:x\"; import module namespace m = \"urn:m\"; 1"));
    }

    // ---------------------------------------------------------------- variables

    [Fact]
    public void GlobalVariablesAreInitializedLazilyInAnyOrder()
    {
        Assert.Equal("25", Run("declare variable $x := $y + 3; declare variable $y := 17; $x + 5"));
        Assert.Equal("1", Run("declare variable $unused := 1 div 0; 1"));
        Assert.Equal("3", Run("declare variable $a as xs:integer := 1; declare variable $b as xs:integer+ := ($a, 2); sum($b)"));
    }

    [Theory]
    [InlineData("declare variable $x := $x; 1", "XPST0008")]
    [InlineData("declare variable $x := 1; declare variable $x := 2; 1", "XQST0049")]
    [InlineData("declare variable $x := $y; declare variable $y := $x; $x", "XQDY0054")]
    [InlineData("declare variable $v := local:f(); declare function local:f() { $v }; $v", "XQDY0054")]
    [InlineData("declare variable $x as xs:integer := 'a'; $x", "XPTY0004")]
    [InlineData("declare variable $x as xs:foo := 1; $x", "XPST0051")]
    [InlineData("declare variable $x := 1; $y", "XPST0008")]
    [InlineData("declare variable $x external := 1 := 2; 1", "XPST0003")]
    public void VariableErrors(string query, string code) => Assert.Equal(code, Code(query));

    [Fact]
    public void StaticCircularityWithoutDynamicCircularityIsNotAnError()
    {
        Assert.Equal("22", Run(
            "declare variable $v := local:f(); declare function local:f() { if (current-date() lt xs:date('1990-01-01')) then $v + 1 else 22 }; $v"));
    }

    [Fact]
    public void ExternalVariablesAreBoundByTheHost()
    {
        var q = "declare variable $x external; declare variable $y as xs:integer external := 5; $x + $y";
        Assert.Equal("12", Run(q, externals: new() { [new QName("", "x")] = XsInteger.Of(7) }));
        Assert.Equal("10", Run(q, externals: new() { [new QName("", "x")] = XsInteger.Of(7), [new QName("", "y")] = XsInteger.Of(3) }));
        Assert.Equal("XPDY0002", Code(q));
        Assert.Equal("XPTY0004", Code("declare variable $x as xs:integer external; $x", externals: new() { [new QName("", "x")] = XsString.Of("s") }));
        var exe = new XQueryCompiler().Compile(q);
        Assert.Equal(2, exe.ExternalVariables.Count);
        Assert.Contains(exe.ExternalVariables, v => v.Name == new QName("", "y") && v.HasDefault && v.Type != null);
    }

    [Fact]
    public void ExternalVariableValuesAreVisibleInsideFunctions()
    {
        var q = "declare variable $x external; declare function local:f() { $x * 2 }; let $x := 100 return local:f()";
        Assert.Equal("14", Run(q, externals: new() { [new QName("", "x")] = XsInteger.Of(7) }));
    }

    [Fact]
    public void HostDeclaredVariablesNeedNoPrologDeclaration()
    {
        var c = new XQueryCompiler().DeclareVariable(new QName("", "h"));
        Assert.Equal("3", Run("$h + 1", externals: new() { [new QName("", "h")] = XsInteger.Of(2) }, compiler: c));
        Assert.Equal("XPST0008", Code("$h + 1"));
    }

    [Fact]
    public void HostDeclaredVariablesAreVisibleInFunctionsAndInitializers()
    {
        var c = new XQueryCompiler().DeclareVariable(new QName("", "h"));
        var vars = new Dictionary<QName, ISequence> { [new QName("", "h")] = XsInteger.Of(2) };
        Assert.Equal("4", Run("declare function local:f() { $h * 2 }; local:f()", externals: vars, compiler: c));
        Assert.Equal("3", Run("declare variable $y := $h + 1; $y", externals: vars, compiler: c));
    }

    [Fact]
    public void RunawayRecursionIsADynamicErrorNotAStackOverflow() =>
        // SEC3: the evaluator's stack probe (XSEC0002) normally fires before the function-call guard (XQDY9001); either is a clean error.
        Assert.Contains(Code("declare function local:f($n) { local:f($n + 1) + 1 }; local:f(1)"), new[] { "XQDY9001", "XSEC0002" });

    [Fact]
    public void ExternalValuesCanComeFromTheDynamicContextBindings()
    {
        var exe = new XQueryCompiler().Compile("declare variable $x external; $x");
        var dc = new DynamicContext().SetVariable(new QName("", "x"), XsString.Of("v"));
        Assert.Equal("v", exe.Evaluate(dc)[0].StringValue);
    }

    // ---------------------------------------------------------------- context item

    [Fact]
    public void ContextItemDeclaration()
    {
        Assert.Equal("5", Run("declare context item := 5; .", XsInteger.Of(9)));
        Assert.Equal("9", Run("declare context item external; .", XsInteger.Of(9)));
        Assert.Equal("4", Run("declare context item external := 4; ."));
        Assert.Equal("9", Run("declare context item as xs:integer external := 4; .", XsInteger.Of(9)));
        Assert.Equal("XPDY0002", Code("declare context item external; ."));
        Assert.Equal("XPTY0004", Code("declare context item as xs:integer external; .", XsString.Of("a")));
        Assert.Equal("XPTY0004", Code("declare context item as xs:integer := 'a'; ."));
        Assert.Equal("XQST0099", Code("declare context item := 1; declare context item := 2; 1"));
        Assert.Equal("XPST0003", Code("declare context item as xs:integer* external; ."));
    }

    [Fact]
    public void GlobalVariableInitializersSeeTheContextItem()
    {
        Assert.Equal("10", Run("declare variable $d := . * 2; $d", XsInteger.Of(5)));
        Assert.Equal("XPDY0002", Code("declare variable $d := . * 2; $d"));
    }

    [Fact]
    public void FunctionBodiesHaveNoFocus()
    {
        Assert.Equal("XPDY0002", Code("declare function local:f() { . }; local:f()", XsInteger.Of(1)));
        Assert.Equal("XPDY0002", Code("declare function local:f() { position() }; local:f()", XsInteger.Of(1)));
    }

    // ---------------------------------------------------------------- functions

    [Fact]
    public void FunctionsRecursionOverloadsAndForwardReferences()
    {
        Assert.Equal("120", Run("declare function local:fact($n as xs:integer) as xs:integer { if ($n le 1) then 1 else $n * local:fact($n - 1) }; local:fact(5)"));
        Assert.Equal("1 3", Run("declare function local:f() { 1 }; declare function local:f($a) { $a + 1 }; (local:f(), local:f(2))"));
        Assert.Equal("6", Run("declare function local:a() { local:b() + 1 }; declare function local:b() { 5 }; local:a()"));
        Assert.Equal("true false", Run("declare function local:even($n) { if ($n = 0) then true() else local:odd($n - 1) }; declare function local:odd($n) { if ($n = 0) then false() else local:even($n - 1) }; (local:even(4), local:even(3))"));
    }

    [Fact]
    public void PrologAfterBodyIsRejected() => Assert.Equal("XPST0003", Code("1; declare function local:f() { 1 };"));

    [Theory]
    [InlineData("declare function local:f() { 1 }; declare function local:f() { 2 }; 1", "XQST0034")]
    [InlineData("declare function local:f($a, $a) { 1 }; 1", "XQST0039")]
    [InlineData("declare function f() { 1 }; 1", "XQST0045")]
    [InlineData("declare default function namespace \"\"; declare function f() { 1 }; 1", "XQST0060")]
    [InlineData("declare function fn:f() { 1 }; 1", "XQST0045")]
    [InlineData("declare function xs:f() { 1 }; 1", "XQST0045")]
    [InlineData("declare function math:f() { 1 }; 1", "XQST0045")]
    [InlineData("declare function local:f() { local:g() }; 1", "XPST0017")]
    [InlineData("declare function local:f($x) { $y }; 1", "XPST0008")]
    [InlineData("declare function local:f($x as xs:foo) { 1 }; 1", "XPST0051")]
    [InlineData("declare default function namespace \"urn:f\"; declare function if() { 1 }; 1", "XPST0003")]
    [InlineData("declare default function namespace \"urn:f\"; declare function attribute() { 1 }; 1", "XPST0003")]
    [InlineData("declare function local:f() { 1 } 1", "XPST0003")]
    [InlineData("declare function local:f() { 1 }; local:f(1)", "XPST0017")]
    public void FunctionErrors(string query, string code) => Assert.Equal(code, Code(query));

    [Fact]
    public void FunctionConversionAndTypeChecks()
    {
        Assert.Equal("3", Run("declare function local:f($d as xs:double) as xs:double { $d + 1 }; local:f(2)"));
        Assert.Equal("true", Run("declare function local:f($d as xs:double) { $d instance of xs:double }; local:f(2)"));
        Assert.Equal("true", Run("declare function local:f($d as xs:integer) { $d instance of xs:integer }; local:f(xs:untypedAtomic('3'))"));
        Assert.Equal("XPTY0004", Code("declare function local:f($d as xs:integer) { $d }; local:f('x')"));
        Assert.Equal("XPTY0004", Code("declare function local:f($d as xs:integer) { $d }; local:f((1, 2))"));
        Assert.Equal("XPTY0004", Code("declare function local:f() as xs:integer { 'x' }; local:f()"));
        Assert.Equal("XPTY0004", Code("declare function local:f() as empty-sequence() { 1 }; local:f()"));
        Assert.Equal("", Run("declare function local:f() as empty-sequence() { () }; local:f()"));
        Assert.Equal("", Run("declare function local:f() { }; local:f()"));
    }

    [Fact]
    public void FunctionsAreFunctionItems()
    {
        Assert.Equal("4", Run("declare function local:inc($x as xs:integer) as xs:integer { $x + 1 }; let $f := local:inc#1 return $f(3)"));
        Assert.Equal("2 3 4", Run("declare function local:inc($x) { $x + 1 }; for-each(1 to 3, local:inc#1)"));
        Assert.Equal("XPTY0004", Code("declare function local:inc($x as xs:integer) { $x + 1 }; let $f := local:inc#1 return $f('a')"));
    }

    [Fact]
    public void FunctionsSeeGlobalVariablesButNotTheCallersLocals()
    {
        Assert.Equal("10", Run("declare variable $g := 10; declare function local:f() { $g }; let $g := 99 return local:f()"));
        Assert.Equal("XPST0008", Code("declare function local:f() { $z }; let $z := 1 return local:f()"));
    }

    [Fact]
    public void FunctionsRunUnderTheirModulesStaticContext()
    {
        Assert.Equal("urn:b", Run("declare namespace p = \"urn:b\"; declare function local:f() { namespace-uri-from-QName(xs:QName('p:x')) }; local:f()"));
    }

    [Fact]
    public void DeepRecursionWorks() =>
        Assert.Equal("5050", Run("declare function local:sum($n as xs:integer) as xs:integer { if ($n = 0) then 0 else $n + local:sum($n - 1) }; local:sum(100)"));

    // ---------------------------------------------------------------- annotations

    [Fact]
    public void Annotations()
    {
        Assert.Equal("2", Run("declare %private function local:f() { 2 }; local:f()"));
        Assert.Equal("3", Run("declare %public variable $x := 3; $x"));
        Assert.Equal("4", Run("declare namespace a = \"urn:a\"; declare %a:ann(\"x\", 1, 2.5, 1e0) function local:f() { 4 }; local:f()"));
        Assert.Equal("XQST0106", Code("declare %private %public function local:f() { 1 }; 1"));
        Assert.Equal("XQST0116", Code("declare %public %public variable $x := 1; 1"));
        Assert.Equal("XQST0045", Code("declare %fn:foo function local:f() { 1 }; 1"));
        Assert.Equal("XQST0045", Code("declare %foo function local:f() { 1 }; 1"));
        Assert.Equal("XPST0003", Code("declare %private namespace a = \"b\"; 1"));
        Assert.Equal("XPST0003", Code("declare updating function local:f() { 1 }; 1"));
        var ast = XQueryParser.ParseModule("declare namespace a = \"urn:a\"; declare %a:ann(\"x\", 1) function local:f() { 4 }; 1");
        var f = Assert.IsType<FunctionDeclaration>(ast.Declarations[1]);
        var ann = Assert.Single(f.Annotations);
        Assert.Equal(new QName("urn:a", "ann"), ann.Name);
        Assert.Equal(2, ann.Values.Length);
    }

    [Fact]
    public void AnnotationsOnFunctionTypes()
    {
        Assert.Equal("false", Run("declare namespace a = \"urn:a\"; () instance of %a:x function(*)"));
        Assert.Equal("XQST0045", Code("() instance of %xml:x function(*)"));
        Assert.Equal("XPST0003", Code("() instance of %private xs:integer"));
    }

    // ---------------------------------------------------------------- string literals

    [Theory]
    [InlineData("'&lt;&gt;&amp;&quot;&apos;'", "<>&\"'")]
    [InlineData("'&#65;&#x42;'", "AB")]
    [InlineData("\"it\"\"s\"", "it\"s")]
    public void StringLiteralsResolveReferences(string literal, string expected) => Assert.Equal(expected, Run(literal));

    [Theory]
    [InlineData("'&foo;'", "XPST0003")]
    [InlineData("'a & b'", "XPST0003")]
    [InlineData("'&#0;'", "XQST0090")]
    [InlineData("'&#xD800;'", "XQST0090")]
    [InlineData("'&#x110000;'", "XQST0090")]
    public void StringLiteralReferenceErrors(string literal, string code) => Assert.Equal(code, Code(literal));

    // ---------------------------------------------------------------- compiler API

    [Fact]
    public void ExecutableIsReusableAndIndependentPerEvaluation()
    {
        var exe = new XQueryCompiler().Compile("declare variable $x external; declare variable $sq := $x * $x; $sq");
        Assert.Equal("9", exe.Evaluate(null, new Dictionary<QName, ISequence> { [new QName("", "x")] = XsInteger.Of(3) })[0].StringValue);
        Assert.Equal("16", exe.Evaluate(null, new Dictionary<QName, ISequence> { [new QName("", "x")] = XsInteger.Of(4) })[0].StringValue);
    }

    [Fact]
    public void XQueryContextBindsContextItemAndVariables()
    {
        var exe = new XQueryCompiler().Compile("declare variable $v external; . + $v");
        var ctx = new XQueryContext { ContextItem = XsInteger.Of(1), Variables = new Dictionary<QName, ISequence> { [new QName("", "v")] = XsInteger.Of(2) } };
        Assert.Equal("3", exe.Evaluate(ctx)[0].StringValue);
    }

    [Fact]
    public void StaticErrorsAreXPathStaticExceptions()
    {
        Assert.Throws<XPathStaticException>(() => new XQueryCompiler().Compile("declare variable $x := 1; declare variable $x := 1; 1"));
        Assert.Throws<XPathDynamicException>(() => Run("declare variable $x external; $x"));
    }

    [Theory]
    [InlineData("declare namespace foo = \"%gg\"; 1", "XQST0046")]
    [InlineData("declare default element namespace \"%gg\"; 1", "XQST0046")]
    [InlineData("declare base-uri \"%gg\"; 1", "XQST0046")]
    [InlineData("declare default collation \"%gg\"; 1", "XQST0046")]
    [InlineData("import module \"urn:x\" at \"%gg\"; 1", "XQST0046")]
    [InlineData("import schema \"urn:x\" at \"%gg\"; 1", "XQST0046")]
    [InlineData("import schema namespace foo = \"\" at \"urn:x\"; 1", "XQST0057")]
    [InlineData("import schema namespace xml = \"urn:x\"; 1", "XQST0070")]
    public void UriLiteralAndSchemaImportErrors(string query, string code) => Assert.Equal(code, Code(query));

    [Fact]
    public void BracedUriLiteralsResolveReferences() =>
        Assert.Equal("3.14", Run("Q{http:&#x2F;&#x2F;www.w3.org&#x2F;2005&#x2F;xpath-functions&#x2F;math}pi() ! round(., 2)"));

    [Fact]
    public void LineEndingsInTheQueryAreNormalized() =>
        Assert.Equal("97 10 10 10 98", Run("string-to-codepoints('a\r\n\r\rb')"));

    [Fact]
    public void UntypedArgumentsOfNamespaceSensitiveParametersAreXpty0117()
    {
        Assert.Equal("XPTY0117", Code("declare function local:f($q as xs:QName) { $q }; local:f(xs:untypedAtomic('xs:integer'))"));
        Assert.Equal("{http://www.w3.org/2001/XMLSchema}integer", Run(
            "declare function local:f($q as xs:QName) as xs:string { '{' || namespace-uri-from-QName($q) || '}' || local-name-from-QName($q) }; local:f(xs:QName('xs:integer'))"));
    }

    [Fact]
    public void XQueryCastErrorCodes()
    {
        Assert.Equal("XQST0052", Code("3 cast as xs:doesNotExist"));
        Assert.Equal("XPST0080", Code("'a' cast as xs:anySimpleType"));
        Assert.Equal("XQST0052", Code("'a' castable as xs:untyped"));
    }

    [Fact]
    public void EmptySequenceMatchesXsErrorOptional() =>
        Assert.Equal("", Run("declare function local:id($a as xs:error?) { $a }; local:id(())"));

    [Fact]
    public void ModuleImportWithoutAResolverIsXqst0059() => Assert.Equal("XQST0059", Code("import module namespace m = \"urn:m\"; 1"));
}
