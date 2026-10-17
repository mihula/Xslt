using Xslt.XPath.Evaluation;
using Xslt.XPath.Tests.Evaluation;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.XPath.Tests.Functions31;

public class Misc31FunctionTests
{
    private static string S(string x) => F31.S(x);
    private static string Code(string x) => F31.Code(x);

    // ---------------------------------------------------------------- round#2

    [Theory]
    [InlineData("round(1.125, 2)", "1.13")]
    [InlineData("round(-1.125, 2)", "-1.12")]
    [InlineData("round(2.5, 0)", "3")]
    [InlineData("round(-2.5, 0)", "-2")]
    [InlineData("round(1234, -2)", "1200")]
    [InlineData("round(1250, -2)", "1300")]
    [InlineData("round(-1250, -2)", "-1200")]
    [InlineData("round(1234.5678e0, 2)", "1234.57")]
    [InlineData("round(1.5e0, 0)", "2")]
    [InlineData("round(xs:float(1.125), 2)", "1.13")]
    [InlineData("round(xs:double('NaN'), 2)", "NaN")]
    [InlineData("round(xs:double('INF'), 2)", "INF")]
    [InlineData("round(1.1, 5)", "1.1")]
    [InlineData("count(round((), 2))", "0")]
    [InlineData("round(1 div 3, 3) instance of xs:decimal", "true")]
    [InlineData("round(5, -1) instance of xs:integer", "true")]
    public void Round2(string x, string expected) => Assert.Equal(expected, S(x));

    [Fact]
    public void Round2TypeError() => Assert.Equal("XPTY0004", Code("round('a', 1)"));

    // ---------------------------------------------------------------- strings

    [Theory]
    [InlineData("contains-token('a b c', 'b')", "true")]
    [InlineData("contains-token('a b c', 'bc')", "false")]
    [InlineData("contains-token(('x y', 'z'), 'z')", "true")]
    [InlineData("contains-token('a b', ' a ')", "true")]
    [InlineData("contains-token('a b', '')", "false")]
    [InlineData("contains-token((), 'a')", "false")]
    [InlineData("contains-token('A b', 'a', 'http://www.w3.org/2005/xpath-functions/collation/html-ascii-case-insensitive')", "true")]
    [InlineData("tokenize('  a  b c ')", "a b c")]
    [InlineData("count(tokenize(''))", "0")]
    [InlineData("string-join(('a', 'b'))", "ab")]
    [InlineData("string-join((1, 2, 3), '-')", "1-2-3")]
    [InlineData("default-language()", "en")]
    [InlineData("default-language() instance of xs:language", "true")]
    public void Strings(string x, string expected) => Assert.Equal(expected, S(x));

    [Fact]
    public void ContainsTokenUnknownCollation() => Assert.Equal("FOCH0002", Code("contains-token('a', 'a', 'http://example.com/nope')"));

    [Fact]
    public void CollationKey()
    {
        Assert.Equal("true", S("collation-key('abc') instance of xs:base64Binary"));
        Assert.Equal("true", S("collation-key('abc') eq collation-key('abc')"));
        Assert.Equal("true", S("collation-key('a', 'http://www.w3.org/2005/xpath-functions/collation/html-ascii-case-insensitive') eq collation-key('A', 'http://www.w3.org/2005/xpath-functions/collation/html-ascii-case-insensitive')"));
        Assert.Equal("FOCH0002", Code("collation-key('a', 'http://example.com/nope')"));
    }

    [Fact]
    public void StringJoin30RejectsNonStrings() =>
        Assert.Equal("XPTY0004", F31.Code("string-join((1, 2), '-')", XPathLanguageVersion.XPath30));

    // ---------------------------------------------------------------- analyze-string

    [Fact]
    public void AnalyzeStringStructure()
    {
        var r = XPathExpression.Compile("analyze-string('abc12de', '[0-9]+')", F31.Sc()).Evaluate((IItem?)null);
        Assert.Equal(1, r.Count);
        var el = Assert.IsAssignableFrom<INode>(r[0]);
        Assert.Equal("analyze-string-result", el.Name.Local);
        Assert.Equal(["non-match", "match", "non-match"], el.Children.Select(c => c.Name.Local));
        Assert.Equal("abc12de", el.StringValue);
    }

    [Fact]
    public void AnalyzeStringGroups()
    {
        var r = XPathExpression.Compile("analyze-string('2020-01', '((\\d+)-(\\d+))')", F31.Sc()).Evaluate((IItem?)null);
        var match = ((INode)r[0]).Children.Single();
        var outer = match.Children.Single();
        Assert.Equal("group", outer.Name.Local);
        Assert.Equal(["2", "3"], outer.Children.Where(c => c.Kind == NodeKind.Element).Select(c => c.Attributes.Single().StringValue));
        Assert.Equal("-", string.Concat(outer.Children.Where(c => c.Kind == NodeKind.Text).Select(c => c.StringValue)));
    }

    [Fact]
    public void AnalyzeStringErrors()
    {
        Assert.Equal("FORX0003", Code("analyze-string('a', 'x*')"));
        Assert.Equal("FORX0001", Code("analyze-string('a', 'a', 'z')"));
        Assert.Equal("0", S("count(analyze-string('', 'a')/*)"));
    }

    // ---------------------------------------------------------------- environment, resources

    private sealed class Env : IEnvironmentProvider
    {
        public string? GetVariable(string name) => name == "HOME_X" ? "/home/x" : null;
        public IReadOnlyList<string> VariableNames => ["HOME_X", "OTHER"];
    }

    private sealed class Text(string text) : IUnparsedTextResolver
    {
        public string? Uri, Encoding;
        public string Retrieve(string uri, string? encoding, DynamicContext context)
        {
            Uri = uri; Encoding = encoding;
            if (uri.Contains("missing")) throw new XPathDynamicException("FOUT1170", "no such resource");
            return text;
        }
    }

    private sealed class Xml : IXmlParserHook
    {
        public INode ParseXml(string text, string? baseUri, DynamicContext context) =>
            XdmTreeBuilder.Parse(text).Root;
        public INode ParseXmlFragment(string text, string? baseUri, DynamicContext context) =>
            XdmTreeBuilder.Parse("<w>" + text + "</w>").Root;
    }

    private static string Run(string xpath, Action<DynamicContext>? setup = null, string? baseUri = "file:///base/dir/")
    {
        var sc = F31.Sc().WithBaseUri(baseUri);
        var dc = new DynamicContext();
        setup?.Invoke(dc);
        return X.Str(XPathExpression.Compile(xpath, sc).Evaluate(dc));
    }

    private static string RunCode(string xpath, Action<DynamicContext>? setup = null, string? baseUri = "file:///base/dir/")
    {
        try { Run(xpath, setup, baseUri); }
        catch (XPathDynamicException e) { return e.ErrorCode; }
        return "NO-ERROR";
    }

    [Fact]
    public void Environment()
    {
        Assert.Equal("/home/x", Run("environment-variable('HOME_X')", d => d.EnvironmentProvider = new Env()));
        Assert.Equal("0", Run("count(environment-variable('NOPE'))", d => d.EnvironmentProvider = new Env()));
        Assert.Equal("HOME_X OTHER", Run("available-environment-variables()", d => d.EnvironmentProvider = new Env()));
        Assert.Equal("0", Run("count(available-environment-variables())"));
    }

    [Fact]
    public void ParseXmlUsesHook()
    {
        Assert.Equal("true", Run("parse-xml('<a>x</a>') instance of document-node()", d => d.XmlParser = new Xml()));
        Assert.Equal("x", Run("string(parse-xml('<a>x</a>'))", d => d.XmlParser = new Xml()));
        Assert.Equal("0", Run("count(parse-xml(()))", d => d.XmlParser = new Xml()));
        Assert.Equal("FODC0006", RunCode("parse-xml('<a/>')"));
    }

    [Fact]
    public void UnparsedText()
    {
        var t = new Text("l1\nl2\r\nl3\n");
        Assert.Equal("l1\nl2\r\nl3\n", Run("unparsed-text('x.txt')", d => d.UnparsedTextResolver = t));
        Assert.Equal("file:///base/dir/x.txt", t.Uri);
        Run("unparsed-text('x.txt', 'utf-8')", d => d.UnparsedTextResolver = t);
        Assert.Equal("utf-8", t.Encoding);
        Assert.Equal("l1 l2 l3", Run("unparsed-text-lines('x.txt')", d => d.UnparsedTextResolver = t));
        Assert.Equal("3", Run("count(unparsed-text-lines('x.txt'))", d => d.UnparsedTextResolver = t));
        Assert.Equal("true", Run("unparsed-text-available('x.txt')", d => d.UnparsedTextResolver = t));
        Assert.Equal("false", Run("unparsed-text-available('missing.txt')", d => d.UnparsedTextResolver = t));
        Assert.Equal("FOUT1170", RunCode("unparsed-text('missing.txt')", d => d.UnparsedTextResolver = t));
        Assert.Equal("FOUT1170", RunCode("unparsed-text('x.txt#frag')", d => d.UnparsedTextResolver = t));
        Assert.Equal("FOUT1170", RunCode("unparsed-text('x.txt')", d => d.UnparsedTextResolver = t, baseUri: null));
        Assert.Equal("0", Run("count(unparsed-text(()))", d => d.UnparsedTextResolver = t));
    }

    [Fact]
    public void UriCollection()
    {
        Assert.Equal("FODC0002", RunCode("uri-collection('nope')"));
        Assert.Equal("FODC0002", RunCode("uri-collection()"));
        Assert.Contains(RunCode("uri-collection('a%gg')"), new[] { "FODC0004", "FODC0002" });
    }

    // ---------------------------------------------------------------- node functions

    [Fact]
    public void GenerateId()
    {
        var doc = X.Parse("<r><a/><b/></r>");
        var sc = F31.Sc();
        string Id(string path) => X.Str(XPathExpression.Compile(path, sc).Evaluate(doc));
        Assert.Equal("true", Id("generate-id(/r/a) ne generate-id(/r/b)"));
        Assert.Equal("true", Id("generate-id(/r/a) eq generate-id(/r/a)"));
        Assert.Equal("", Id("generate-id(())"));
        Assert.Equal("true", Id("/r/a/generate-id() eq generate-id(/r/a)"));
    }

    [Fact]
    public void ZeroArityForms()
    {
        var doc = X.Parse("<r>t</r>");
        var sc = F31.Sc();
        string V(string path) => X.Str(XPathExpression.Compile(path, sc).Evaluate(doc));
        Assert.Equal("t", V("/r/data()"));
        Assert.Equal("false", V("/r/nilled()"));
        Assert.Equal("0", V("count(/r/text()/nilled())"));
        Assert.Equal("1 2", V("trace((1, 2))"));
    }

    // ---------------------------------------------------------------- not in 2.0 mode

    [Theory]
    [InlineData("round(1.5, 0)")]
    [InlineData("contains-token('a', 'a')")]
    [InlineData("collation-key('a')")]
    [InlineData("default-language()")]
    [InlineData("generate-id(/)")]
    [InlineData("analyze-string('a', 'a')")]
    [InlineData("parse-xml('<a/>')")]
    [InlineData("unparsed-text('a')")]
    [InlineData("unparsed-text-lines('a')")]
    [InlineData("unparsed-text-available('a')")]
    [InlineData("environment-variable('a')")]
    [InlineData("available-environment-variables()")]
    [InlineData("uri-collection()")]
    [InlineData("tokenize('a')")]
    [InlineData("string-join('a')")]
    public void NotAvailableInXPath20(string x) => Assert.Equal("XPST0017", F31.Code(x, XPathLanguageVersion.XPath20));
}
