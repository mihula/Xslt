using Xslt.XPath.Parsing;

namespace Xslt.XPath.Tests.Evaluation;

public class QNameAndUriFunctionTests
{
    private const string Xml = "<r xmlns='urn:d' xmlns:p='urn:p'><c xmlns:q='urn:q'/><u xmlns='' /></r>";
    private static readonly StaticNamespaces Ns = new StaticNamespaces().Add("d", "urn:d");

    private static string S(string xp) => X.S(xp, Xml, Ns);

    // ------------------------------------------------------------ QName family

    [Theory]
    [InlineData("local-name-from-QName(QName('urn:x', 'a:b'))", "b")]
    [InlineData("prefix-from-QName(QName('urn:x', 'a:b'))", "a")]
    [InlineData("namespace-uri-from-QName(QName('urn:x', 'a:b'))", "urn:x")]
    [InlineData("count(prefix-from-QName(QName('urn:x', 'b')))", "0")]
    [InlineData("count(prefix-from-QName(()))", "0")]
    [InlineData("namespace-uri-from-QName(QName('', 'b')) eq ''", "true")]
    [InlineData("QName('urn:x', 'a:b') eq QName('urn:x', 'z:b')", "true")]
    [InlineData("QName('urn:x', 'b') eq QName('urn:y', 'b')", "false")]
    [InlineData("string(QName('urn:x', 'a:b'))", "a:b")]
    [InlineData("QName('urn:x', 'a:b') instance of xs:QName", "true")]
    public void QNameBasics(string expr, string expected) => Assert.Equal(expected, X.S(expr));

    [Theory]
    [InlineData("QName('urn:x', '1a')", "FOCA0002")]
    [InlineData("QName('urn:x', 'a:b:c')", "FOCA0002")]
    [InlineData("QName('', 'a:b')", "FOCA0002")]
    [InlineData("local-name-from-QName('a')", "XPTY0004")]
    [InlineData("QName('urn:x')", "XPST0017")]
    public void QNameErrors(string expr, string code) => Assert.Equal(code, X.Code(expr));

    [Theory]
    [InlineData("namespace-uri-from-QName(resolve-QName('p:x', /d:r))", "urn:p")]
    [InlineData("namespace-uri-from-QName(resolve-QName('x', /d:r))", "urn:d")]
    [InlineData("namespace-uri-from-QName(resolve-QName('q:x', /d:r/d:c))", "urn:q")]
    [InlineData("namespace-uri-from-QName(resolve-QName('x', /d:r/*[2]))", "")]
    [InlineData("count(resolve-QName((), /d:r))", "0")]
    [InlineData("prefix-from-QName(resolve-QName('p:x', /d:r))", "p")]
    public void ResolveQName(string expr, string expected) => Assert.Equal(expected, S(expr));

    [Fact]
    public void ResolveQNameErrors()
    {
        Assert.Equal("FONS0004", X.Code("resolve-QName('zz:x', /d:r)", Xml, Ns));
        Assert.Equal("FOCA0002", X.Code("resolve-QName('1x', /d:r)", Xml, Ns));
    }

    [Theory]
    [InlineData("namespace-uri-for-prefix('p', /d:r)", "urn:p")]
    [InlineData("namespace-uri-for-prefix('', /d:r)", "urn:d")]
    [InlineData("count(namespace-uri-for-prefix('', /d:r/*[2]))", "0")]
    [InlineData("count(namespace-uri-for-prefix('nope', /d:r))", "0")]
    [InlineData("namespace-uri-for-prefix('xml', /d:r)", "http://www.w3.org/XML/1998/namespace")]
    [InlineData("count(in-scope-prefixes(/d:r))", "3")]
    [InlineData("count(in-scope-prefixes(/d:r/d:c))", "4")]
    [InlineData("'q' = in-scope-prefixes(/d:r/d:c)", "true")]
    [InlineData("'p' = in-scope-prefixes(/d:r/*[2])", "true")]
    [InlineData("'' = in-scope-prefixes(/d:r/*[2])", "false")]
    [InlineData("'xml' = in-scope-prefixes(/d:r)", "true")]
    public void NamespaceIntrospection(string expr, string expected) => Assert.Equal(expected, S(expr));

    [Fact]
    public void QNameCastRequiresLiteralOrQName()
    {
        Assert.Equal("true", X.S("'a' cast as xs:QName eq xs:QName('a')"));
        Assert.Equal("XPTY0004", X.Code("for $s in 'a' return $s cast as xs:QName"));
        Assert.Equal("false", X.S("for $s in 'a' return $s castable as xs:QName"));
        Assert.Equal("XPTY0004", X.Code("xs:untypedAtomic('a') cast as xs:QName"));
    }

    // ------------------------------------------------------------ URIs

    [Theory]
    [InlineData("iri-to-uri('http://www.example.com/00/Weather/CA/Los%20Angeles#ocean')", "http://www.example.com/00/Weather/CA/Los%20Angeles#ocean")]
    [InlineData("iri-to-uri('http://www.example.com/~bébé')", "http://www.example.com/~b%C3%A9b%C3%A9")]
    [InlineData("iri-to-uri('a b{c}')", "a%20b%7Bc%7D")]
    [InlineData("iri-to-uri(())", "")]
    [InlineData("iri-to-uri('[::1]')", "[::1]")]
    [InlineData("escape-html-uri('http://www.example.com/00/Weather/CA/Los Angeles#ocean')", "http://www.example.com/00/Weather/CA/Los Angeles#ocean")]
    [InlineData("escape-html-uri('javascript:if (navigator.browserLanguage == \"fr\") window.open(\"é\");')", "javascript:if (navigator.browserLanguage == \"fr\") window.open(\"%C3%A9\");")]
    [InlineData("encode-for-uri('http://www.example.com/00/Weather/CA/Los Angeles#ocean')", "http%3A%2F%2Fwww.example.com%2F00%2FWeather%2FCA%2FLos%20Angeles%23ocean")]
    [InlineData("encode-for-uri('~bébé')", "~b%C3%A9b%C3%A9")]
    [InlineData("encode-for-uri('100% organic')", "100%25%20organic")]
    [InlineData("encode-for-uri(())", "")]
    public void UriEscaping(string expr, string expected) => Assert.Equal(expected, X.S(expr));

    [Theory]
    [InlineData("resolve-uri('d', 'http://a/b/c/')", "http://a/b/c/d")]
    [InlineData("resolve-uri('../d', 'http://a/b/c/e')", "http://a/b/d")]
    [InlineData("resolve-uri('./g', 'http://a/b/c/d;p?q')", "http://a/b/c/g")]
    [InlineData("resolve-uri('g?y', 'http://a/b/c/d;p?q')", "http://a/b/c/g?y")]
    [InlineData("resolve-uri('?y', 'http://a/b/c/d;p?q')", "http://a/b/c/d;p?y")]
    [InlineData("resolve-uri('#s', 'http://a/b/c/d;p?q')", "http://a/b/c/d;p?q#s")]
    [InlineData("resolve-uri('', 'http://a/b/c/d;p?q')", "http://a/b/c/d;p?q")]
    [InlineData("resolve-uri('//g', 'http://a/b/c/d')", "http://g")]
    [InlineData("resolve-uri('/g', 'http://a/b/c/d')", "http://a/g")]
    [InlineData("resolve-uri('../../../g', 'http://a/b/c/d')", "http://a/g")]
    [InlineData("resolve-uri('g:h', 'http://a/b/c/d')", "g:h")]
    [InlineData("resolve-uri('x', 'http://a')", "http://a/x")]
    [InlineData("count(resolve-uri((), 'http://a'))", "0")]
    public void ResolveUri(string expr, string expected) => Assert.Equal(expected, X.S(expr));

    [Fact]
    public void ResolveUriErrors()
    {
        Assert.Equal("FORG0002", X.Code("resolve-uri(':', 'http://a/')"));
        Assert.Equal("FORG0002", X.Code("resolve-uri('x', 'a/b')"));
        Assert.Equal("FORG0002", X.Code("resolve-uri('##some.uri', 'http://localhost/base/')")); // fn/resolve-uri-018: '#' inside the fragment
        Assert.Equal("FORG0002", X.Code("resolve-uri('a#b#c', 'http://a/')"));
        Assert.Equal("FORG0002", X.Code("resolve-uri('a[b]', 'http://a/')"));
        Assert.Equal("FORG0002", X.Code("resolve-uri('x#a[1]', 'http://a/')"));
        Assert.Equal("http://[::1]/x", X.S("resolve-uri('//[::1]/x', 'http://a/')"));
        Assert.Equal("FONS0005", X.Code("resolve-uri('x')"));
    }

    [Fact]
    public void StaticBaseUriFeedsResolveUri()
    {
        var sc = Xslt.XPath.Evaluation.StaticContext.CreateBuilder().BaseUri("http://base/dir/doc.xml").Build();
        var r = Xslt.XPath.Evaluation.XPathExpression.Compile("(resolve-uri('x'), static-base-uri())", sc).Evaluate(new Xslt.XPath.Evaluation.DynamicContext());
        Assert.Equal("http://base/dir/x http://base/dir/doc.xml", X.Str(r));
    }

    // ------------------------------------------------------------ strings

    [Theory]
    [InlineData("codepoint-equal('a', 'a')", "true")]
    [InlineData("codepoint-equal('a', 'b')", "false")]
    [InlineData("count(codepoint-equal((), 'a'))", "0")]
    [InlineData("codepoint-equal(normalize-unicode('garçon', 'NFC'), normalize-unicode('garçon', 'NFD'))", "false")]
    [InlineData("string-length(normalize-unicode('é', 'NFC'))", "1")]
    [InlineData("string-length(normalize-unicode('é', ' nfd '))", "2")]
    [InlineData("normalize-unicode('ﬁ', 'NFKC')", "fi")]
    [InlineData("normalize-unicode('é', '') eq 'é'", "true")]
    [InlineData("string-length(normalize-unicode('é'))", "1")]
    public void StringFunctions(string expr, string expected) => Assert.Equal(expected, X.S(expr));

    [Theory]
    [InlineData("normalize-unicode('a', 'FULLY-NORMALIZED')", "FOCH0003")]
    [InlineData("normalize-unicode('a', 'XYZ')", "FOCH0003")]
    [InlineData("compare('a', 'b', 'http://nosuch/collation')", "FOCH0002")]
    [InlineData("contains('a', 'b', 'http://nosuch/collation')", "FOCH0002")]
    [InlineData("distinct-values(('a'), 'http://nosuch/collation')", "FOCH0002")]
    public void StringErrors(string expr, string code) => Assert.Equal(code, X.Code(expr));

    [Fact]
    public void CodepointCollationIsAccepted() =>
        Assert.Equal("-1", X.S("compare('a', 'b', 'http://www.w3.org/2005/xpath-functions/collation/codepoint')"));

    [Fact]
    public void DefaultCollationIsCodepoint() =>
        Assert.Equal("http://www.w3.org/2005/xpath-functions/collation/codepoint", X.S("default-collation()"));

    // ------------------------------------------------------------ documents

    [Fact]
    public void DocUsesResolverAndReportsFailures()
    {
        var doc = X.Parse("<z/>");
        var sc = Xslt.XPath.Evaluation.StaticContext.Default;
        var dyn = new Xslt.XPath.Evaluation.DynamicContext { DocumentResolver = u => u == "http://x/y.xml" ? doc : null };
        Assert.Equal("z", X.Str(Xslt.XPath.Evaluation.XPathExpression.Compile("name(doc('http://x/y.xml')/*)", sc).Evaluate(dyn)));
        Assert.Equal("true", X.Str(Xslt.XPath.Evaluation.XPathExpression.Compile("doc-available('http://x/y.xml')", sc).Evaluate(dyn)));
        Assert.Equal("false", X.Str(Xslt.XPath.Evaluation.XPathExpression.Compile("doc-available('http://x/none.xml')", sc).Evaluate(dyn)));
        Assert.Equal("XSEC0001", X.Code("doc('http://nonexistent.invalid/none.xml')"));   // SEC10b: the default access rules keep the network off
        Assert.Equal("FODC0005", X.Code("doc(':/')"));
        Assert.Equal("0", X.S("count(doc(()))"));
    }

    [Fact]
    public void DocLoadsLocalFileRelativeToBaseUri()
    {
        var dir = Path.Combine(Path.GetTempPath(), "xp-doc-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Combine(dir, "a.xml"), "<top><k/></top>");
            var sc = Xslt.XPath.Evaluation.StaticContext.CreateBuilder().BaseUri(new Uri(Path.Combine(dir, "base.xml")).AbsoluteUri).Build();
            var r = Xslt.XPath.Evaluation.XPathExpression.Compile("(name(doc('a.xml')/*), doc('a.xml') is doc('a.xml'), exists(document-uri(doc('a.xml'))))", sc)
                .Evaluate(new Xslt.XPath.Evaluation.DynamicContext());
            Assert.Equal("top true true", X.Str(r));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void CollectionIsFODC0002() => Assert.Equal("FODC0002", X.Code("collection('x')"));
}
