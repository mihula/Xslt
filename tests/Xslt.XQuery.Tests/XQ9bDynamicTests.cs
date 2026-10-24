using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;
using Xslt.XPath.Serialization31;
using Xslt.XPath;

namespace Xslt.XQuery.Tests;

/// <summary>Package XQ9b: dynamic and type error sweep (switch, windows, group by, constructor namespace scope, function conversion, global initialisation).</summary>
public class XQ9bDynamicTests
{
    private static string Run(string query)
    {
        var r = new XQueryCompiler().Compile(query).Evaluate(null, null);
        return string.Join("", Enumerable.Range(0, r.Count).Select(i => r[i] is INode n ? Serializer31.Serialize(n, new SerializationParameters()) : r[i].StringValue));
    }

    private static string ErrorOf(string query)
    {
        try { Run(query); return "no error"; }
        catch (XPathErrorException e) { return e.ErrorCode; }
    }

    [Theory]
    [InlineData("switch ((1,2)) case 1 return 'a' default return 'b'", "XPTY0004")]
    [InlineData("switch (1) case (1,2) return 'a' default return 'b'", "XPTY0004")]
    public void SwitchOperandCardinality(string q, string code) => Assert.Equal(code, ErrorOf(q));

    [Fact]
    public void SwitchNaNMatchesAcrossFloatAndDouble() =>
        Assert.Equal("nan", Run("switch (xs:double('NaN')) case xs:float('NaN') return 'nan' default return 'other'"));

    [Fact]
    public void TumblingWindowWithoutEndEndsBeforeNextStart() =>
        Assert.Equal("6 8 10|12 14", string.Join("|", Run("for tumbling window $w in (2,4,6,8,10,12,14) start $f when $f mod 3 = 0 return <w>{$w}</w>").Split("<w>", StringSplitOptions.RemoveEmptyEntries).Select(s => s.Replace("</w>", ""))));

    [Fact]
    public void GroupByShadowedVariableUsesTheLastSpec() =>
        Assert.Equal("2", Run("count(for $y in 1 to 10 group by $y := $y, $y := $y mod 2 return $y)"));

    [Fact]
    public void NegativeZeroDecimalCastsToPositiveZeroFloat() =>
        Assert.Equal("0", Run("string(xs:float(-0.0))"));

    [Fact]
    public void UntypedCastFailureInFunctionResultKeepsFORG0001() =>
        Assert.Equal("FORG0001", ErrorOf("declare function local:f($a as node()*) as xs:boolean* { for $x in $a return $x }; local:f((<a/>, <b/>))"));

    [Theory]
    [InlineData("declare namespace ns='A'; <n xmlns:ns='B'>{namespace-uri-from-QName(xs:QName('ns:foo'))}</n>/string()", "B")]
    [InlineData("declare namespace ns='A'; string(<n xmlns:ns='B'>{namespace-uri-from-QName('ns:foo' cast as xs:QName)}</n>)", "B")]
    [InlineData("declare default element namespace 'D'; <e xmlns=''>{namespace-uri-from-QName(xs:QName('l'))}</e>/string()", "")]
    [InlineData("<e xmlns:prefix='http://example.com/'>{ xs:QName('prefix:localName') }</e>/string()", "prefix:localName")]
    public void EnclosedExpressionsSeeTheXmlnsOfTheirConstructor(string q, string expected) => Assert.Equal(expected, Run(q));

    [Fact]
    public void DirectChildDoesNotInheritNamespacesUsedOnlyByTheParentNames() =>
        Assert.Equal("a b|", Run("declare namespace a='A'; declare namespace b='B'; <e a:n='1' b:n='2'><a:c/></e>/(string-join(for $p in in-scope-prefixes(.)[. = ('a','b')] order by $p return $p, ' '), '|', string-join(a:c/in-scope-prefixes(.)[. = 'b'], ''))"));

    [Fact]
    public void DirectChildInheritsDeclaredNamespaces() =>
        Assert.Equal("p", Run("<a xmlns:p='u'><b/></a>/b/in-scope-prefixes(.)[. = 'p']"));

    [Fact]
    public void NoInheritMarkSurvivesASecondCopy() =>
        Assert.Equal("namespace1", Run(@"declare copy-namespaces preserve, no-inherit;
            declare variable $e1 := <e1 xmlns:namespace1='N1'/>;
            declare variable $e2 := <e2 xmlns:namespace2='N2'>{$e1}</e2>;
            declare variable $e3 := <e3 xmlns:namespace3='N3'>{$e2}</e3>;
            string-join(for $p in in-scope-prefixes($e3/e2/e1) where $p != 'xml' order by $p return $p, ' ')"));

    [Fact]
    public void EmptyNamespacePrefixDeclaresTheDefaultNamespace() =>
        Assert.Equal("<z:e xmlns=\"http://w3.example/\" xmlns:z=\"http://z.example/\"/>", Run("declare namespace z='http://z.example/'; <z:e>{ namespace { () } { 'http://w3.example/' } }</z:e>"));

    [Fact]
    public void AttributeTestWithAnyTypeMatches() =>
        Assert.Equal("1", Run("<e>{<b foo='1'/>/attribute(foo, xs:anyType)}</e>/@foo/string()"));

    [Fact]
    public void GlobalVariableErrorIsNotCaughtByTryAroundFirstUse() =>
        Assert.Equal("FODC0002", ErrorOf("declare variable $d := doc('rubbish-does-not-exist.xml'); try { $d } catch * { 'caught' }"));

    [Fact]
    public void ComputedDocumentGetsTheStaticBaseUri() =>
        Assert.Equal("http://example.com/B", Run("declare base-uri 'http://example.com/B'; string(base-uri(document { () }))"));

    [Fact]
    public void XmlIdWhichIsNotAnNcNameIsNoId() =>
        Assert.Equal("", Run("let $d := document { <s><t xml:id='789x'>x</t></s> } return string($d/id('789x'))"));

    [Fact]
    public void CurlyArrayConstructorFlattensPathAndAtomics() =>
        Assert.Equal("8", Run("let $d := document { <c><product/><product/><product/><product/></c> } return $d/(let $a := array { //product,( 'a', 'b', 'c'),'d'} return array:size($a))"));

    [Fact]
    public void ProcessingInstructionTestResolvesReferencesAndChecksNcName()
    {
        Assert.Equal("1", Run("count(<r><?a-pi x?></r>/processing-instruction('a&#x2d;pi'))"));
        Assert.Equal("XPTY0004", ErrorOf("count(<r><?b x?></r>/processing-instruction('123ncname'))"));
    }

    [Fact]
    public void EmptyCdataDoesNotMakeLaterBoundaryWhitespaceSignificant() =>
        Assert.Equal("<elem name=\"content\"><alem/></elem>", Run("<elem><![CDATA[]]>{attribute name {'content'}}<alem/> </elem>"));

    [Fact]
    public void ArraySubarrayStartBeyondSizeIsFOAY0001() =>
        Assert.Equal("FOAY0001", ErrorOf("array:subarray([1,2,3,4], 6)"));

    [Theory]
    [InlineData("<a xmlns:p='u'><b>{namespace-uri-from-QName(xs:QName('p:x'))}</b></a>/string()", "u")]
    [InlineData("<a xmlns:p='u' x='1'><b>{namespace-uri-from-QName(xs:QName('p:x'))}</b></a>/string()", "u")]
    public void NestedDirectChildSeesTheXmlnsOfItsAncestors(string q, string expected) => Assert.Equal(expected, Run(q));

    [Fact]
    public void FunctionBodyDoesNotSeeTheXmlnsOfTheCallersConstructor() =>
        Assert.Equal("FONS0004", ErrorOf("declare function local:f() { xs:QName('p:x') }; <a xmlns:p='u'>{local:f()}</a>"));

    [Fact]
    public void NonFinalPathStepMixingNodesAndAtomicsIsXPTY0019() =>
        Assert.Equal("XPTY0019", ErrorOf("declare function local:f($p) { if ($p eq 1) then 1 else <a/> }; let $x := <a><b/><b/></a> return $x/b/(local:f(position()))/a"));

    [Fact]
    public void FinalPathStepMixingNodesAndAtomicsIsXPTY0018() =>
        Assert.Equal("XPTY0018", ErrorOf("declare function local:f($p) { if ($p eq 1) then 1 else <a/> }; let $x := <a><b/><b/></a> return $x/b/(local:f(position()))"));

    [Fact]
    public void ErrAdditionalExistsInACatchClause() =>
        Assert.Equal("caught 0", Run("try { 1 div 0 } catch * { 'caught ' || count($err:additional) }"));
}
