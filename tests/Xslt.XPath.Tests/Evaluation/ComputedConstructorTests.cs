using Xslt.XPath.Evaluation;
using Xslt.XPath.Parsing;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.XPath.Tests.Evaluation;

/// <summary>Package XQ3: the construction runtime (ContentBuilder) and the computed constructors.</summary>
public class ComputedConstructorTests
{
    private static StaticContext Xq() => StaticContext.CreateBuilder().LanguageVersion(XPathLanguageVersion.XQuery31).Build().WithNamespace("x", "urn:x");

    private static string Eval(string q, StaticContext? sc = null, string? sourceXml = null)
    {
        var ctx = new DynamicContext(sourceXml == null ? null : XdmTreeBuilder.Parse(sourceXml).Root);
        var r = XPathExpression.Compile(q, sc ?? Xq()).Evaluate(ctx);
        return string.Join("|", r.Select(i => i.StringValue));
    }

    private static string Err(string q, StaticContext? sc = null, string? sourceXml = null)
    {
        try { Eval(q, sc, sourceXml); }
        catch (XPathErrorException e) { return e.ErrorCode; }
        return "no error";
    }

    // ---------------------------------------------------------------- parsing

    [Theory]
    [InlineData("element e { 'x' }", "x")]
    [InlineData("element { 'e' } { 1, 2, 3 }", "1 2 3")]
    [InlineData("string(element e { () })", "")]
    [InlineData("name(element e {})", "e")]
    [InlineData("string(attribute a { 1, 2 })", "1 2")]
    [InlineData("string(document { 'a', element b { 'c' }, 'd' })", "acd")]
    [InlineData("string(text { 1, 2 })", "1 2")]
    [InlineData("string(comment { 'x' })", "x")]
    [InlineData("name(processing-instruction p { 'x' })", "p")]
    [InlineData("string(processing-instruction { 'q' } { '  x' })", "x")]
    [InlineData("local-name(namespace p { 'urn:p' })", "p")]
    [InlineData("string(namespace p { 'urn:p' })", "urn:p")]
    public void ComputedConstructorsEvaluate(string q, string expected) => Assert.Equal(expected, Eval(q));

    [Fact]
    public void KeywordsStayNameTestsWithoutABrace()
    {
        Assert.Equal("1", Eval("count(/r/element)", null, "<r><element/></r>"));
        Assert.Equal("1", Eval("count(/r/text)", null, "<r><text/></r>"));
        Assert.Equal("1", Eval("count(/r/child::comment)", null, "<r><comment/></r>"));
        Assert.Equal("1", Eval("count(/element)", null, "<element/>"));
    }

    [Fact]
    public void ConstructorIsNotRecognisedAtThePlainXPathLevels()
    {
        Assert.Equal("XPST0003", Assert.Throws<XPathStaticException>(() => XPathExpression.Compile("element e {}", StaticContext.CreateBuilder().LanguageVersion(XPathLanguageVersion.XPath31).Build())).ErrorCode);
    }

    [Fact]
    public void ConstructorsAreSteps()
    {
        Assert.Equal("c", Eval("element a { element b { 'c' } }/b/string()"));
        Assert.Equal("b", Eval("(element a { element b {} })/*/name()"));
    }

    // ---------------------------------------------------------------- identity and trees

    [Fact]
    public void EveryConstructedNodeIsItsOwnTree()
    {
        Assert.Equal("false|true|true", Eval("let $e := element a {} return (element a {} is $e, $e is $e, empty($e/..))"));
        Assert.Equal("true", Eval("let $e := element a { element b {} } return root($e/b) is $e"));
        Assert.Equal("true", Eval("let $d := document { element a {} } return root($d/a) is $d"));
        Assert.Equal("XPDY0050", Err("element a {}/ancestor-or-self::*/(/)"));
    }

    [Fact]
    public void CopiedNodesGetNewIdentity()
    {
        Assert.Equal("false|1", Eval("let $s := /r/a return (element e { $s }/a is $s, count(element e { $s, $s }/a) - 1)", null, "<r><a/></r>"));
    }

    // ---------------------------------------------------------------- content rules

    [Theory]
    [InlineData("string(element e { 1, 2, 'a', 3 })", "1 2 a 3")]
    [InlineData("string(element e { (1, 2), (3, 4) })", "1 2 3 4")]
    [InlineData("count(element e { 1, element x {}, 2 }/text())", "2")]
    [InlineData("string(element e { 1, text { 'a' }, 2 })", "1a2")]
    [InlineData("count(element e { '', 1, '' }/text())", "1")]
    [InlineData("string(element e { [1, 2], [3] })", "1 2 3")]
    [InlineData("string(element e { () })", "")]
    public void AdjacentAtomicsAndText(string q, string expected) => Assert.Equal(expected, Eval(q));

    [Fact]
    public void DocumentNodeContentIsFlattened()
    {
        Assert.Equal("a|b", Eval("element e { document { element a {}, element b {} } }/*/name()"));
    }

    [Theory]
    [InlineData("element e { 'x', attribute a {} }", "XQTY0024")]
    [InlineData("element e { element c {}, attribute a {} }", "XQTY0024")]
    [InlineData("element e { namespace p { 'urn:p' }, attribute a {}, 'x' }", "no error")]
    [InlineData("element e { 'x', namespace p { 'urn:p' } }", "XQTY0024")]
    [InlineData("element e { attribute a {}, attribute a {} }", "XQDY0025")]
    [InlineData("element e { attribute a {}, attribute { 'a' } { 1 } }", "XQDY0025")]
    [InlineData("element e { attribute { QName('urn:x', 'p:a') } {}, attribute { QName('urn:x', 'q:a') } {} }", "XQDY0025")]
    [InlineData("element e { attribute a {}, attribute b {} }", "no error")]
    [InlineData("element e { '', attribute a {} }", "no error")]
    [InlineData("document { attribute a {} }", "XPTY0004")]
    [InlineData("document { namespace p { 'urn:p' } }", "XPTY0004")]
    [InlineData("element e { map {} }", "XQTY0105")]
    [InlineData("element e { function() {} }", "XQTY0105")]
    public void ContentErrors(string q, string code) => Assert.Equal(code, Err(q));

    [Fact]
    public void EmptyTextNodeIsANode()
    {
        Assert.Equal("1", Eval("count(text { '' })"));
        Assert.Equal("0", Eval("count(text { () })"));
        Assert.Equal("0", Eval("count(element e { text { '' } }/text())"));
    }

    // ---------------------------------------------------------------- names

    [Theory]
    [InlineData("element { () } {}", "XPTY0004")]
    [InlineData("element { ('a', 'b') } {}", "XPTY0004")]
    [InlineData("element { 1 } {}", "XPTY0004")]
    [InlineData("element { 'a b' } {}", "XQDY0074")]
    [InlineData("element { 'p:a' } {}", "XQDY0074")]
    [InlineData("attribute { 'p:a' } {}", "XQDY0074")]
    [InlineData("element { 'xmlns:a' } {}", "XQDY0074")]
    [InlineData("element { QName('http://www.w3.org/2000/xmlns/', 'a') } {}", "XQDY0096")]
    [InlineData("element { QName('urn:x', 'xmlns:a') } {}", "XQDY0096")]
    [InlineData("element { QName('urn:x', 'xml:a') } {}", "XQDY0096")]
    [InlineData("element { QName('http://www.w3.org/XML/1998/namespace', 'p:a') } {}", "XQDY0096")]
    [InlineData("element { QName('http://www.w3.org/XML/1998/namespace', 'xml:a') } {}", "no error")]
    [InlineData("attribute { 'xmlns' } {}", "XQDY0044")]
    [InlineData("attribute xmlns {}", "XQDY0044")]
    [InlineData("attribute { QName('urn:x', 'xmlns:a') } {}", "XQDY0044")]
    [InlineData("attribute { QName('http://www.w3.org/2000/xmlns/', 'a') } {}", "XQDY0044")]
    [InlineData("attribute { QName('urn:x', 'xml:a') } {}", "XQDY0044")]
    [InlineData("attribute { QName('http://www.w3.org/XML/1998/namespace', 'p:a') } {}", "XQDY0044")]
    public void NameErrors(string q, string code) => Assert.Equal(code, Err(q));

    [Fact]
    public void StringNamesResolveAgainstTheParseTimeNamespaces()
    {
        var ns = new StaticNamespaces().Add("p", "urn:p");
        ns.DefaultElementNamespace = "urn:d";
        var sc = Xq().WithNamespaces(ns);
        Assert.Equal("urn:p|urn:d|", Eval("namespace-uri(element { 'p:a' } {}), namespace-uri(element { 'a' } {}), namespace-uri-from-QName(node-name(attribute { 'a' } {}))", sc));
        Assert.Equal("urn:d", Eval("namespace-uri(element a {})", sc));
        Assert.Equal("urn:x", Eval("namespace-uri(element { 'Q{ urn:x }a' } {})", sc));
    }

    [Fact]
    public void QNameValuedNamesKeepTheirNamespace() =>
        Assert.Equal("urn:x|b", Eval("let $e := element { QName('urn:x', 'p:b') } {} return (namespace-uri($e), local-name($e))"));

    // ---------------------------------------------------------------- comment, pi, namespace

    [Theory]
    [InlineData("comment { 'a--b' }", "XQDY0072")]
    [InlineData("comment { 'a-' }", "XQDY0072")]
    [InlineData("comment { 'a-b' }", "no error")]
    [InlineData("processing-instruction { 'XmL' } {}", "XQDY0064")]
    [InlineData("processing-instruction { 'a b' } {}", "XQDY0041")]
    [InlineData("processing-instruction { 'p:a' } {}", "XQDY0041")]
    [InlineData("processing-instruction { 1 } {}", "XPTY0004")]
    [InlineData("processing-instruction { QName('', 'a') } {}", "XPTY0004")]
    [InlineData("processing-instruction p { 'a?>b' }", "XQDY0026")]
    [InlineData("namespace xmlns { 'urn:x' }", "XQDY0101")]
    [InlineData("namespace xml { 'urn:x' }", "XQDY0101")]
    [InlineData("namespace p { 'http://www.w3.org/XML/1998/namespace' }", "XQDY0101")]
    [InlineData("namespace p { 'http://www.w3.org/2000/xmlns/' }", "XQDY0101")]
    [InlineData("namespace p { '' }", "XQDY0101")]
    [InlineData("namespace { 'a b' } { 'urn:x' }", "XQDY0074")]
    [InlineData("namespace { 1 } { 'urn:x' }", "XPTY0004")]
    [InlineData("namespace p { ('a', 'b') }", "XPTY0004")]
    [InlineData("element e { namespace p { 'urn:a' }, namespace p { 'urn:b' } }", "XQDY0102")]
    [InlineData("element { QName('urn:a', 'p:e') } { namespace p { 'urn:a' } }", "no error")]
    public void SimpleNodeErrors(string q, string code) => Assert.Equal(code, Err(q));

    [Fact]
    public void NamespaceNodeHasNoParent()
    {
        Assert.Equal("true", Eval("empty(namespace p { 'urn:p' }/..)"));
        Assert.Equal("p|urn:p", Eval("let $n := namespace p { 'urn:p' } return (name($n), string($n))"));
    }

    [Fact]
    public void ParentlessNamespaceNodeDoesNotLeakItsScratchElement()
    {
        Assert.Equal("1", Eval("count(namespace p { 'urn:p' }/ancestor-or-self::node())"));
        Assert.Equal("true", Eval("let $n := namespace p { 'urn:p' } return root($n) is $n"));
    }

    [Fact]
    public void XmlNamespaceNodesNeedNoDeclarationAndEmptyArraysGiveNoText()
    {
        // copying the namespace nodes of an element does not declare the implicit xml prefix
        Assert.Equal("x,xml", Eval("string-join(sort(in-scope-prefixes(element e { /r/namespace::* })), ',')", null, "<r xmlns:x='urn:x'/>"));
        Assert.Equal("0", Eval("count(text { [] })"));
        Assert.Equal("xml", Eval("string-join(in-scope-prefixes(element e { namespace xml { 'http://www.w3.org/XML/1998/namespace' } }), ',')"));
    }

    [Fact]
    public void NamespaceNodeInContentDeclaresTheNamespace()
    {
        Assert.Equal("urn:p", Eval("namespace-uri-for-prefix('p', element e { namespace p { 'urn:p' } })"));
        Assert.Equal("urn:d", Eval("namespace-uri-for-prefix('', element { QName('urn:d', 'e') } { namespace { '' } { 'urn:d' } })"));
    }

    [Fact]
    public void AttributeValuesAndComments()
    {
        Assert.Equal("a b", Eval("string(element e { attribute a { 'a', 'b' } }/@a)"));
        Assert.Equal("1 2", Eval("string(attribute a { (1, 2) })"));
        Assert.Equal("a b", Eval("string(attribute a { element x { 'a' }, element y { 'b' } })"));
        Assert.Equal("ab c d", Eval("string(attribute xml:id { ' ab  c d ' })"));
    }

    // ---------------------------------------------------------------- namespace fixup

    [Fact]
    public void ElementPrefixTakenByANamespaceNodeIsRenamed()
    {
        Assert.Equal("urn:a|urn:b|true", Eval("let $e := element { QName('urn:a', 'p:e') } { namespace p { 'urn:b' } } return (namespace-uri($e), namespace-uri-for-prefix('p', $e), prefix-from-QName(node-name($e)) != 'p')"));
    }

    [Fact]
    public void ElementNameGetsItsNamespaceDeclared()
    {
        Assert.Equal("p|urn:p", Eval("let $e := element { QName('urn:p', 'p:a') } {} return (substring-before(name($e), ':'), namespace-uri-for-prefix('p', $e))"));
        // the unprefixed QName becomes the default namespace
        Assert.Equal("urn:p", Eval("namespace-uri-for-prefix('', element { QName('urn:p', 'a') } {})"));
    }

    [Fact]
    public void NoNamespaceChildUndeclaresTheInheritedDefault()
    {
        // the parent declares a default namespace, the child is in no namespace: the child must not see the default
        Assert.Equal("urn:d|", Eval("let $p := element { QName('urn:d', 'p') } { element c {} } return (namespace-uri($p), string(namespace-uri-for-prefix('', $p/c)))"));
    }

    [Fact]
    public void AttributeNamespacesAreDeclaredAndPrefixesGenerated()
    {
        Assert.Equal("urn:x", Eval("let $e := element e { attribute { QName('urn:x', 'p:a') } {} } return namespace-uri-for-prefix('p', $e)"));
        // a prefixless QName in a namespace gets a generated non-empty prefix
        Assert.Equal("urn:x|true", Eval("let $e := element e { attribute { QName('urn:x', 'a') } {} } return (namespace-uri($e/@*), string-length(substring-before(name($e/@*), ':')) > 0)"));
        // a prefix already bound to another URI is replaced
        Assert.Equal("urn:y|urn:x", Eval("let $e := element { QName('urn:y', 'p:e') } { attribute { QName('urn:x', 'p:a') } {} } return (namespace-uri($e), namespace-uri($e/@*))"));
        Assert.Equal("urn:y", Eval("let $e := element { QName('urn:y', 'p:e') } { attribute { QName('urn:x', 'p:a') } {} } return namespace-uri-for-prefix('p', $e)"));
    }

    [Fact]
    public void XmlNamespaceNeedsNoDeclaration() =>
        Assert.Equal("xml:lang|http://www.w3.org/XML/1998/namespace", Eval("let $a := attribute xml:lang { 'en' } return (name($a), namespace-uri($a))"));

    // ---------------------------------------------------------------- copy-namespaces and construction mode

    private const string Src = "<r xmlns:x='urn:x' xmlns:y='urn:y'><x:a/></r>";

    private static string Prefixes(string q, StaticContext? sc = null) =>
        Eval($"string-join(sort(in-scope-prefixes({q})), ',')", sc, Src);

    [Fact]
    public void PreserveInheritIsTheDefault()
    {
        Assert.Equal("x,xml,y", Prefixes("element e { /r/x:a }/x:a"));
        Assert.Equal("x,xml,y", Prefixes("element e { /r }/r"));
        // inherit: a parent declaration is visible in the copy
        Assert.Equal("p,x,xml,y", Prefixes("element { QName('urn:p', 'p:e') } { /r/x:a }/x:a"));
    }

    [Fact]
    public void NoPreserveKeepsOnlyUsedNamespaces()
    {
        var sc = Xq().WithConstruction(new ConstructionOptions(PreserveNamespaces: false));
        Assert.Equal("x,xml", Prefixes("element e { /r/x:a }/x:a", sc));
        Assert.Equal("xml", Prefixes("element e { /r }/r", sc));
        // inherited ones stay under inherit
        Assert.Equal("p,x,xml", Prefixes("element { QName('urn:p', 'p:e') } { /r/x:a }/x:a", sc));
    }

    [Fact]
    public void NoInheritHidesTheParentNamespaces()
    {
        var sc = Xq().WithConstruction(new ConstructionOptions(InheritNamespaces: false));
        Assert.Equal("x,xml,y", Prefixes("element { QName('urn:p', 'p:e') } { /r/x:a }/x:a", sc));
        Assert.Equal("xml", Prefixes("element { QName('urn:p', 'p:e') } { element c {} }/c", sc));
        Assert.Equal("p,xml", Prefixes("element { QName('urn:p', 'p:e') } { element c {} }", sc));
        var both = Xq().WithConstruction(new ConstructionOptions(PreserveNamespaces: false, InheritNamespaces: false));
        Assert.Equal("x,xml", Prefixes("element { QName('urn:p', 'p:e') } { /r/x:a }/x:a", both));
    }

    [Fact]
    public void ConstructionModeStripAndPreserveGiveUntypedNodes()
    {
        foreach (bool strip in new[] { true, false })
        {
            var sc = Xq().WithConstruction(new ConstructionOptions(StripTypes: strip));
            Assert.Equal("xs:untypedAtomic", Eval("let $a := data(element e { 1 }) return if ($a instance of xs:untypedAtomic) then 'xs:untypedAtomic' else 'other'", sc));
        }
    }

    // ---------------------------------------------------------------- ContentBuilder API (used by direct constructors)

    [Fact]
    public void BuilderStartTagsContentAndAtomicSeparators()
    {
        var b = ContentBuilder.ForElement();
        b.StartElement(new QName("", "a"));
        b.AddNamespaceDeclaration("p", "urn:p");
        b.AddAttribute(new QName("", "k"), "v");
        b.AddText("t");
        b.AddContent(new ArraySequence([Literals.Integer(1), Literals.Integer(2)]));
        b.AddContent(Literals.Integer(3));   // no space between enclosed expressions
        b.StartElement(new QName("urn:p", "c", "p"));
        b.EndElement();
        b.EndElement();
        var a = b.Complete();
        Assert.Equal("t1 23", a.StringValue);
        Assert.Equal("c", a.Children.OfType<XdmNode>().Single(n => n.Kind == NodeKind.Element).Name.Local);
        Assert.Equal("XQTY0024", Assert.Throws<XPathDynamicException>(() => { var b2 = ContentBuilder.ForElement(); b2.StartElement(new QName("", "a")); b2.AddText("x"); b2.AddAttribute(new QName("", "k"), "v"); }).ErrorCode);
        Assert.Throws<InvalidOperationException>(() => { var b3 = ContentBuilder.ForElement(); b3.StartElement(new QName("", "a")); b3.EndElement(); b3.StartElement(new QName("", "b")); });
    }
}
