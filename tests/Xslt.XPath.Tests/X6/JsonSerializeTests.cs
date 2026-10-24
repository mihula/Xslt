using Xslt.XPath.Evaluation;
using Xslt.XPath.Parsing;
using Xslt.XPath.Serialization31;
using Xslt.XPath.Tests.Evaluation;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.XPath.Tests.X6;

/// <summary>Work package X6: fn:parse-json, fn:json-doc, fn:json-to-xml, fn:xml-to-json, fn:serialize and the standalone Serialization31 serializer.</summary>
public class JsonSerializeTests
{
    private const string Fx = "xmlns='http://www.w3.org/2005/xpath-functions'";
    private const string OutNs = "http://www.w3.org/2010/xslt-xquery-serialization";

    /// <summary>Evaluates with the document parsed from <paramref name="xml"/> as context item and as <c>$d</c> (XPath has no node constructors).</summary>
    private static XdmSequence Run(string xpath, string? xml = null, XPathLanguageVersion v = XPathLanguageVersion.XPath31, IItem? p = null)
    {
        var doc = xml == null ? null : XdmTreeBuilder.Parse(xml).Root;
        var ctx = new DynamicContext(doc) { Security = Xslt.XPath.Security.SecurityPolicy.Permissive };   // SEC10b: json-doc reads temp files outside the default roots
        if (doc != null) ctx.SetVariable(new QName("", "d"), doc);
        if (p != null) ctx.SetVariable(new QName("", "p"), p);
        return XPathExpression.Compile(xpath, StaticContext.Default.WithLanguageVersion(v)).Evaluate(ctx);
    }

    private static string V(string xpath, string? xml = null) => X.Str(Run(xpath, xml));

    private static string Code(string xpath, string? xml = null, XPathLanguageVersion v = XPathLanguageVersion.XPath31, IItem? p = null)
    {
        try { Run(xpath, xml, v, p); }
        catch (XPathDynamicException e) { return e.ErrorCode; }
        catch (XPathStaticException e) { return e.ErrorCode; }
        return "NO-ERROR";
    }

    // ------------------------------------------------------------------ version mode

    [Theory]
    [InlineData("parse-json('1')")]
    [InlineData("json-doc('x.json')")]
    [InlineData("json-to-xml('1')")]
    [InlineData("xml-to-json(/a)")]
    [InlineData("serialize(1)")]
    public void NotAvailableBefore31(string x)
    {
        Assert.Equal("XPST0017", Code(x, "<a/>", XPathLanguageVersion.XPath20));
        Assert.Equal("XPST0017", Code(x, "<a/>", XPathLanguageVersion.XPath30));
    }

    // ------------------------------------------------------------------ parse-json

    [Theory]
    [InlineData("parse-json('{\"a\":[1,2.5,true,null,\"x\"]}')?a?3", "true")]
    [InlineData("parse-json('{\"a\":[1,2.5,true,null,\"x\"]}')?a?2 instance of xs:double", "true")]
    [InlineData("empty(parse-json('[null]')?1)", "true")]
    [InlineData("empty(parse-json('null'))", "true")]
    [InlineData("parse-json('\"\\uD834\\uDD1E\"') eq codepoints-to-string(119070)", "true")]
    [InlineData("string-to-codepoints(parse-json('\"\\u0000\"'))", "65533")]
    [InlineData("parse-json('\"a\\nb\"', map{'escape':true()})", "a\\nb")]
    [InlineData("parse-json('{\"a\":1,\"a\":2}')?a", "1")]
    [InlineData("parse-json('{\"a\":1,\"a\":2}', map{'duplicates':'use-last'})?a", "2")]
    [InlineData("parse-json('\"\\uFFFF\"', map{'fallback':upper-case#1})", "\\UFFFF")]
    [InlineData("empty(parse-json(()))", "true")]
    public void ParseJsonValues(string expr, string expected) => Assert.Equal(expected, V(expr));

    [Theory]
    [InlineData("parse-json('')", "FOJS0001")]
    [InlineData("parse-json('[1,]')", "FOJS0001")]
    [InlineData("parse-json('{\"a\":1,}')", "FOJS0001")]
    [InlineData("parse-json('01')", "FOJS0001")]
    [InlineData("parse-json('\"a\\x\"')", "FOJS0001")]
    [InlineData("parse-json('[1] x')", "FOJS0001")]
    [InlineData("parse-json('{\"a\":1,\"a\":2}', map{'duplicates':'reject'})", "FOJS0003")]
    [InlineData("parse-json('{}', map{'duplicates':'bogus'})", "FOJS0005")]
    [InlineData("parse-json('{}', map{'duplicates':'retain'})", "FOJS0005")]
    [InlineData("parse-json('{}', map{'liberal':'maybe'})", "XPTY0004")]
    [InlineData("parse-json('{}', map{'fallback':substring#2})", "XPTY0004")]
    public void ParseJsonErrors(string expr, string code) => Assert.Equal(code, Code(expr));

    // ------------------------------------------------------------------ json-to-xml / xml-to-json

    [Theory]
    [InlineData("json-to-xml('{\"a\":[1,true,null,\"s\"]}')/*/*/*/local-name()", "number boolean null string")]
    [InlineData("string(json-to-xml('{\"a\":\"x\"}')/*/*/@key)", "a")]
    [InlineData("string(json-to-xml('0.23e+02'))", "0.23e+02")]
    [InlineData("count(json-to-xml('{\"a\":1,\"a\":2}', map{'duplicates':'retain'})/*/*)", "2")]
    [InlineData("count(json-to-xml('{\"a\":1,\"a\":2}')/*/*)", "2")]   // the default retains duplicates (QT3 json-to-xml-018)
    [InlineData("count(json-to-xml('{\"a\":1,\"a\":2}', map{'duplicates':'use-first'})/*/*)", "1")]
    [InlineData("string(json-to-xml('\"a\\nb\"', map{'escape':true()})/*/@escaped)", "true")]
    [InlineData("namespace-uri(json-to-xml('1')/*)", "http://www.w3.org/2005/xpath-functions")]
    [InlineData("empty(json-to-xml(()))", "true")]
    public void JsonToXml(string expr, string expected) => Assert.Equal(expected, V(expr));

    [Theory]
    [InlineData("json-to-xml('{\"a\":1,\"a\":2}', map{'duplicates':'reject'})", "FOJS0003")]
    [InlineData("json-to-xml('{', map{})", "FOJS0001")]
    [InlineData("json-to-xml('1', map{'duplicates':'use-last'})", "FOJS0005")]
    [InlineData("json-to-xml('\"a\"', map{'escape':true(),'fallback':upper-case#1})", "FOJS0005")]
    public void JsonToXmlErrors(string expr, string code) => Assert.Equal(code, Code(expr));

    [Fact]
    public void XmlToJsonRoundTrip() =>
        Assert.Equal("{\"a\":[1,true,null,\"s\\\"\\/\"]}", V("xml-to-json(json-to-xml('{\"a\":[1,true,null,\"s\\\"/\"]}'))"));

    [Theory]
    [InlineData("<number " + Fx + "> 1E6 </number>", "1.0E6")]
    [InlineData("<number " + Fx + ">-0e0</number>", "-0")]
    [InlineData("<string " + Fx + " escaped='true'>a\\nb</string>", "\"a\\nb\"")]
    [InlineData("<string " + Fx + ">a\\nb</string>", "\"a\\\\nb\"")]
    [InlineData("<string " + Fx + ">a/b\"</string>", "\"a\\/b\\\"\"")]
    [InlineData("<array " + Fx + "><null/> <null/></array>", "[null,null]")]
    [InlineData("<map " + Fx + "><string key='k'>v</string><boolean key='b'>1</boolean></map>", "{\"k\":\"v\",\"b\":true}")]
    [InlineData("<boolean " + Fx + ">false</boolean>", "false")]
    public void XmlToJson(string xml, string expected) => Assert.Equal(expected, V("xml-to-json(/*)", xml));

    [Fact]
    public void XmlToJsonIndent()
    {
        string s = V("xml-to-json(json-to-xml('{\"a\":[1,2]}'), map{'indent':true()})");
        Assert.Contains("\n", s);
        Assert.Equal("{\"a\":[1,2]}", string.Concat(s.Where(c => !char.IsWhiteSpace(c))));
    }

    [Theory]
    [InlineData("<x " + Fx + "/>", "FOJS0006")]
    [InlineData("<x/>", "FOJS0006")]
    [InlineData("<number " + Fx + ">NaN</number>", "FOJS0006")]
    [InlineData("<null " + Fx + ">x</null>", "FOJS0006")]
    [InlineData("<map " + Fx + "><null/></map>", "FOJS0006")]
    [InlineData("<map " + Fx + "><null key='a'/><null key='a'/></map>", "FOJS0006")]
    [InlineData("<string " + Fx + " escaped='true'>\\Q</string>", "FOJS0007")]
    [InlineData("<string " + Fx + " escaped='maybe'>a</string>", "FOJS0006")]
    [InlineData("<string " + Fx + " other='x'>a</string>", "FOJS0006")]
    public void XmlToJsonErrors(string xml, string code) => Assert.Equal(code, Code("xml-to-json(/*)", xml));

    [Fact]
    public void XmlToJsonNeedsASingleNode() => Assert.Equal("XPTY0004", Code("xml-to-json(/*/*)", "<r><a/><b/></r>"));

    // ------------------------------------------------------------------ serialize

    [Theory]
    [InlineData("serialize(/a)", "<a x=\"1\">t&amp;</a>", "<a x=\"1\">t&amp;</a>")]
    [InlineData("serialize(/r/*)", "<r><a/><b/></r>", "<a/><b/>")]
    [InlineData("serialize(/a, map{'omit-xml-declaration':false()})", "<a/>", "<?xml version=\"1.0\" encoding=\"UTF-8\"?><a/>")]
    [InlineData("serialize(/a, map{'omit-xml-declaration':false(),'standalone':true()})", "<a/>", "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><a/>")]
    [InlineData("serialize(/a, map{'indent':true()})", "<a><b/></a>", "<a>\n  <b/>\n</a>")]
    [InlineData("serialize(/a, map{'indent':true()})", "<a>x<b/>y</a>", "<a>x<b/>y</a>")]
    [InlineData("serialize(/a, map{'indent':true(),'suppress-indentation':QName('','a')})", "<a><b/></a>", "<a><b/></a>")]
    [InlineData("serialize(/a, map{'cdata-section-elements':QName('','a')})", "<a>x</a>", "<a><![CDATA[x]]></a>")]
    [InlineData("serialize(/a, map{'use-character-maps':map{'$':codepoints-to-string(163)}})", "<a>$</a>", "<a>\u00a3</a>")]
    [InlineData("serialize(/a, map{'method':'text'})", "<a>a&lt;b<!--c--></a>", "a<b")]
    [InlineData("serialize(/*)", "<a xmlns='u'><b/></a>", "<a xmlns=\"u\"><b/></a>")]
    [InlineData("serialize(/*)", "<p:a xmlns:p='u' p:x='1'/>", "<p:a xmlns:p=\"u\" p:x=\"1\"/>")]
    [InlineData("serialize(/a, map{'encoding':'US-ASCII'})", "<a>\u00e9</a>", "<a>&#xE9;</a>")]
    [InlineData("serialize(/a, map{'method':'html'})", "<a><br/><p/></a>", "<a><br><p></p></a>")]
    [InlineData("serialize(/a, map{'method':'xhtml'})", "<a><br/><p/></a>", "<a><br /><p></p></a>")]
    [InlineData("serialize(/html, map{'method':'html'})", "<html><head/></html>", "<!DOCTYPE html><html><head><meta http-equiv=\"Content-Type\" content=\"text/html; charset=UTF-8\"></head></html>")]
    [InlineData("serialize(/a/node())", "<a>t<!--c--><?p d?></a>", "t<!--c--><?p d?>")]
    [InlineData("serialize(/)", "<a>x</a>", "<a>x</a>")]
    public void SerializeNodes(string expr, string xml, string expected) => Assert.Equal(expected, V(expr, xml));

    [Theory]
    [InlineData("serialize((1,2,'x'))", "1 2 x")]
    [InlineData("serialize((1,2,3), map{'item-separator':'|'})", "1|2|3")]
    [InlineData("serialize(1 to 3, map{'item-separator':xs:untypedAtomic('-')})", "1-2-3")]
    [InlineData("serialize([1,[2,3]])", "1 2 3")]
    [InlineData("serialize((), map{'method':'xml'})", "")]
    public void SerializeAtomics(string expr, string expected) => Assert.Equal(expected, V(expr));

    [Theory]
    [InlineData("serialize((1,2.5,'a'), map{'method':'adaptive','item-separator':';'})", "1;2.5;\"a\"")]
    [InlineData("serialize(map{1:true()}, map{'method':'adaptive'})", "map{1:true()}")]
    [InlineData("serialize([1,(2,3)], map{'method':'adaptive'})", "[1,(2,3)]")]
    public void SerializeAdaptive(string expr, string expected) => Assert.Equal(expected, V(expr));

    [Theory]
    [InlineData("serialize(map{'a':[1,2,(),'x']}, map{'method':'json'})", "{\"a\":[1,2,null,\"x\"]}")]
    [InlineData("serialize((), map{'method':'json'})", "null")]
    [InlineData("serialize('a/\"\\b', map{'method':'json'})", "\"a\\/\\\"\\\\b\"")]
    [InlineData("serialize(1.5e0, map{'method':'json'})", "1.5")]
    [InlineData("serialize(xs:date('2011-04-06'), map{'method':'json'})", "\"2011-04-06\"")]
    [InlineData("serialize(codepoints-to-string(119070), map{'method':'json','encoding':'ISO-8859-1'})", "\"\\uD834\\uDD1E\"")]
    [InlineData("serialize([1,[2]], map{'method':'json','indent':false()})", "[1,[2]]")]
    [InlineData("serialize(map{'a':1,xs:QName('a'):2}, map{'method':'json','allow-duplicate-names':true()})", "{\"a\":1,\"a\":2}")]
    public void SerializeJson(string expr, string expected) => Assert.Equal(expected, V(expr));

    [Fact]
    public void SerializeAttributeIsAnError() => Assert.Equal("SENR0001", Code("serialize(/a/@x)", "<a x=\"1\"/>"));

    [Fact]
    public void SerializeJsonNode() => Assert.Equal("\"<a>x<\\/a>\"", V("serialize(/a, map{'method':'json'})", "<a>x</a>"));

    [Fact]
    public void SerializeJsonIndentIsParseable()
    {
        string s = V("serialize(map{'a':[1,map{'b':2}]}, map{'method':'json','indent':true()})");
        Assert.Contains("\n", s);
        Assert.Equal("2", V($"parse-json('{s.Replace("'", "''")}')?a?2?b"));
    }

    [Theory]
    [InlineData("serialize(name#1)", "SENR0001")]
    [InlineData("serialize(map{})", "SENR0001")]
    [InlineData("serialize(1, map{'indent':'true'})", "XPTY0004")]
    [InlineData("serialize(1, map{'indent':(true(),false())})", "XPTY0004")]
    [InlineData("serialize(1, map{'method':'bogus'})", "SEPM0017")]
    [InlineData("serialize(1, map{'use-character-maps':map{'xx':'y'}})", "SEPM0016")]
    [InlineData("serialize(1, map{'standalone':' omit '})", "XPTY0004")]
    [InlineData("serialize(1, [1])", "XPTY0004")]
    [InlineData("serialize((1,2), map{'method':'json'})", "SERE0023")]
    [InlineData("serialize(map{'a':(1,2)}, map{'method':'json'})", "SERE0023")]
    [InlineData("serialize(xs:double('NaN'), map{'method':'json'})", "SERE0020")]
    [InlineData("serialize(name#1, map{'method':'json'})", "SERE0021")]
    [InlineData("serialize(map{'a':1,xs:QName('a'):2}, map{'method':'json'})", "SERE0022")]
    public void SerializeErrors(string expr, string code) => Assert.Equal(code, Code(expr));

    [Theory]
    [InlineData("serialize(1, map{'no-such-parameter':1})")]
    [InlineData("serialize(1, map{'method':'xml','cdata-section-elements':[QName('urn:x','a'), QName('','c')]})")]
    public void SerializeMapIgnoresUnknownNamesAndFlattensQNameArrays(string expr) => Assert.Equal("NO-ERROR", Code(expr));

    private static IItem ParamsElement(string content) =>
        XdmTreeBuilder.Parse($"<output:serialization-parameters xmlns:output='{OutNs}'>{content}</output:serialization-parameters>").Root.Children.First();

    [Theory]
    [InlineData("<output:indent value='yes'/>", "NO-ERROR")]
    [InlineData("<output:indent value='maybe'/>", "SEPM0017")]
    [InlineData("<output:indent value='yes'/><output:indent value='no'/>", "SEPM0019")]
    [InlineData("<output:no-such value='yes'/>", "SEPM0017")]
    [InlineData("<indent value='yes'/>", "SEPM0017")]
    [InlineData("<output:indent value='yes' other='x'/>", "SEPM0017")]
    [InlineData("<output:use-character-maps><output:character-map character='$' map-string='a'/><output:character-map character='$' map-string='b'/></output:use-character-maps>", "SEPM0018")]
    [InlineData("<output:use-character-maps value='yes'/>", "SEPM0017")]
    [InlineData("<vendor:x xmlns:vendor='urn:v' value='1'/>", "NO-ERROR")]
    [InlineData("<vendor:x xmlns:vendor='urn:v' value='1'/><vendor:x xmlns:vendor='urn:v' value='2'/>", "SEPM0019")]
    public void ParameterElement(string content, string code) => Assert.Equal(code, Code("serialize(/a, $p)", "<a/>", p: ParamsElement(content)));

    [Fact]
    public void ParameterElementDrivesOutput()
    {
        var p = ParamsElement("<output:omit-xml-declaration value='no'/><output:cdata-section-elements value='a'/>");
        Assert.Equal("<?xml version=\"1.0\" encoding=\"UTF-8\"?><a><![CDATA[x]]></a>", X.Str(Run("serialize(/a, $p)", "<a>x</a>", p: p)));
    }

    [Fact]
    public void WrongParameterElementName() =>
        Assert.Equal("XPTY0004", Code("serialize(1, /*)", $"<output:wrong xmlns:output='{OutNs}'/>"));

    // ------------------------------------------------------------------ the hook

    private sealed class FixedHook : ISerializerHook
    {
        public string Serialize(ISequence items, IItem? parameters, DynamicContext context) => "hooked:" + items.Count;
    }

    [Fact]
    public void InstalledSerializerHookWins()
    {
        var expr = XPathExpression.Compile("serialize((1,2,3))", StaticContext.Default.WithLanguageVersion(XPathLanguageVersion.XPath31));
        var ctx = new DynamicContext { Serializer = new FixedHook() };
        Assert.Equal("hooked:3", X.Str(expr.Evaluate(ctx)));
    }

    [Fact]
    public void StandaloneHookWorksDirectly()
    {
        var hook = StandaloneSerializerHook.Instance;
        Assert.Equal("1 2", hook.Serialize(Seq.Of(new IItem[] { XsInteger.Of(1), XsInteger.Of(2) }), null, new DynamicContext()));
    }

    // ------------------------------------------------------------------ json-doc

    [Fact]
    public void JsonDocReadsLocalFile()
    {
        string path = Path.Combine(Path.GetTempPath(), "x6-" + Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllText(path, "{\"k\":[1,2]}");
        try
        {
            string uri = new Uri(path).AbsoluteUri;
            Assert.Equal("2", V($"json-doc('{uri}')?k?2"));
            Assert.Equal("true", V("empty(json-doc(()))"));
            Assert.Equal("FOUT1170", Code($"json-doc('{uri}.missing')"));
        }
        finally { File.Delete(path); }
    }

    private sealed class TextHook : IUnparsedTextResolver
    {
        public string Retrieve(string uri, string? encoding, DynamicContext context) => "{\"x\":7}";
    }

    [Fact]
    public void JsonDocUsesTheTextResolverHook()
    {
        var expr = XPathExpression.Compile("json-doc('http://example.com/a.json')?x", StaticContext.Default.WithLanguageVersion(XPathLanguageVersion.XPath31));
        var ctx = new DynamicContext { UnparsedTextResolver = new TextHook() };
        Assert.Equal("7", X.Str(expr.Evaluate(ctx)));
    }
}
