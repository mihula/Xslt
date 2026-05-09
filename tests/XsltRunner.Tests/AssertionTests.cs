using System.Xml.Linq;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;
using XsltRunner;

namespace XsltRunner.Tests;

public class AssertionTests
{
    private static readonly AssertionEvaluator Ev = new();

    private static Assertion Parse(string xml) =>
        Assertion.Parse(XElement.Parse("<result xmlns=\"" + Catalog.Ns + "\" xmlns:p=\"urn:p\">" + xml + "</result>").Elements().First(), Path.GetTempPath());

    private static OutputDocument Doc(string xml, string? serialized = null) =>
        new(XmlCompare.ParseFragment(xml), () => serialized ?? xml);

    private static ActualResult Ok(string xml, string? serialized = null) => new() { Output = Doc(xml, serialized) };
    private static ActualResult Err(string code) => new() { ErrorCode = code, ErrorMessage = "boom" };

    private static Verdict V(string assertion, ActualResult actual) => Ev.Evaluate(Parse(assertion), actual).Verdict;

    // ---- error

    [Fact] public void Error_SameCode_Passes() => Assert.Equal(Verdict.Pass, V("<error code='XTSE0010'/>", Err("XTSE0010")));
    [Fact] public void Error_OtherCode_Fails() => Assert.Equal(Verdict.Fail, V("<error code='XTSE0010'/>", Err("XTDE0040")));
    [Fact] public void Error_Wildcard_AcceptsAnyError() => Assert.Equal(Verdict.Pass, V("<error code='*'/>", Err("XTDE0040")));
    [Fact] public void Error_ButResult_Fails() => Assert.Equal(Verdict.Fail, V("<error code='XTSE0010'/>", Ok("<a/>")));
    [Fact] public void Error_ExpandedNameCodeIsNormalised() => Assert.Equal(Verdict.Pass, V("<error code='err:XTSE0010'/>", Err("XTSE0010")));
    [Fact] public void ResultAssertion_ButError_Fails() => Assert.Equal(Verdict.Fail, V("<assert-xml><![CDATA[<a/>]]></assert-xml>", Err("XTDE0040")));

    // ---- assert-xml

    [Fact] public void AssertXml_Equal_Passes() => Assert.Equal(Verdict.Pass, V("<assert-xml><![CDATA[<a x='1'><b/>t</a>]]></assert-xml>", Ok("<a x=\"1\"><b/>t</a>")));
    [Fact] public void AssertXml_AttributeOrderIgnored() => Assert.Equal(Verdict.Pass, V("<assert-xml><![CDATA[<a y='2' x='1'/>]]></assert-xml>", Ok("<a x=\"1\" y=\"2\"/>")));
    [Fact] public void AssertXml_TextDiffers_Fails() => Assert.Equal(Verdict.Fail, V("<assert-xml><![CDATA[<a>x</a>]]></assert-xml>", Ok("<a>y</a>")));
    [Fact] public void AssertXml_Fragment_Passes() => Assert.Equal(Verdict.Pass, V("<assert-xml><![CDATA[<a/>text<!--c-->]]></assert-xml>", Ok("<a/>text<!--c-->")));
    // A fragment that is a well-formed document (one top-level element) is parsed as a document: whitespace around the element is not content.
    [Fact] public void AssertXml_WhitespaceAroundSingleRootIsIgnored() => Assert.Equal(Verdict.Pass, V("<assert-xml><![CDATA[\t<a/>\n]]></assert-xml>", Ok("\n <a/>\n")));
    // A genuine fragment is parsed inside a wrapper element, where whitespace between top-level nodes is content (catalog schema, assert-xml).
    [Fact] public void AssertXml_WhitespaceBetweenFragmentNodesIsContent() => Assert.Equal(Verdict.Fail, V("<assert-xml><![CDATA[<a/>\n<b/>]]></assert-xml>", Ok("<a/><b/>")));
    [Fact] public void AssertXml_WhitespaceBetweenFragmentNodesMatchesWhenEqual() => Assert.Equal(Verdict.Pass, V("<assert-xml><![CDATA[<a/>\n<b/>]]></assert-xml>", Ok("<a/>\n<b/>")));
    [Fact] public void AssertXml_XmlDeclarationAndNewlineLeaveNoStrayTextNode() => Assert.Equal(Verdict.Pass, V("<assert-xml><![CDATA[<?xml version='1.0'?>\n<a/>x<b/>]]></assert-xml>", Ok("<a/>x<b/>")));
    // C14N attribute order: no-namespace attributes first, then by namespace URI, then local name, by code point (not by "{uri}local" text).
    [Fact] public void AssertXml_AttributeOrderFollowsC14N() => Assert.Equal(Verdict.Pass, V("<assert-xml><![CDATA[<a xmlns:p='urn:p' xmlns:q='urn:a' z='1' é='2' q:b='3' p:a='4'/>]]></assert-xml>", Ok("<a xmlns:p=\"urn:p\" xmlns:q=\"urn:a\" q:b=\"3\" p:a=\"4\" é=\"2\" z=\"1\"/>")));
    [Fact] public void AssertXml_CarriageReturnsAreContent() => Assert.Equal(Verdict.Fail, V("<assert-xml><![CDATA[<a>x y</a>]]></assert-xml>", Ok("<a>x&#13;y</a>")));

    // ---- assert-eq

    [Fact] public void AssertEq_StringValueOfResultEqualsExpression() => Assert.Equal(Verdict.Pass, V("<assert-eq>\"a b\"</assert-eq>", Ok("a b")));
    [Fact] public void AssertEq_DifferentValue_Fails() => Assert.Equal(Verdict.Fail, V("<assert-eq>\"a c\"</assert-eq>", Ok("a b")));
    [Fact] public void AssertEq_ComputedExpression() => Assert.Equal(Verdict.Pass, V("<assert-eq>concat('a', ' b')</assert-eq>", Ok("a b")));

    // ---- expected files

    [Fact]
    public void ExpectedFile_IsDecodedWithTheDeclaredEncoding()
    {
        var dir = Directory.CreateTempSubdirectory("xr-enc").FullName;
        try
        {
            File.WriteAllBytes(Path.Combine(dir, "latin.out"), [.. "<?xml version=\"1.0\" encoding=\"ISO-8859-1\"?>\r\n<out>caf"u8, 0xE9, .. "</out>"u8]);
            File.WriteAllBytes(Path.Combine(dir, "plain.out"), [.. "<out>caf"u8, 0xE9, .. "</out>"u8]);
            string ReadLatin(string name, string? enc) => AssertionEvaluator.ReadExpectedFile(Path.Combine(dir, name), enc);
            // the encoding attribute of assert-serialization describes the file
            Assert.Equal("<out>café</out>", ReadLatin("plain.out", "ISO-8859-1"));
            // an XML declaration is honoured when there is no encoding attribute; CRLF becomes LF (git autocrlf checkouts)
            Assert.Equal("<?xml version=\"1.0\" encoding=\"ISO-8859-1\"?>\n<out>café</out>", ReadLatin("latin.out", null));

            var a = Assertion.Parse(XElement.Parse("<assert-serialization xmlns=\"" + Catalog.Ns + "\" file=\"latin.out\"/>"), dir);
            var doc = new OutputDocument(null, () => "<?xml version=\"1.0\" encoding=\"ISO-8859-1\"?>\n<out>café</out>");
            Assert.Equal(Verdict.Pass, Ev.Evaluate(a, new ActualResult { Output = doc }).Verdict);
            var xml = Assertion.Parse(XElement.Parse("<assert-xml xmlns=\"" + Catalog.Ns + "\" file=\"latin.out\"/>"), dir);
            Assert.Equal(Verdict.Pass, Ev.Evaluate(xml, Ok("<out>café</out>")).Verdict);
        }
        finally { Directory.Delete(dir, true); }
    }
    [Fact] public void AssertXml_TopLevelNonWhitespaceTextStillCompared() => Assert.Equal(Verdict.Fail, V("<assert-xml><![CDATA[<a/>x<b/>]]></assert-xml>", Ok("<a/><b/>")));
    [Fact] public void AssertXml_WhitespaceInsideElementsStillCompared() => Assert.Equal(Verdict.Fail, V("<assert-xml><![CDATA[<a> <b/></a>]]></assert-xml>", Ok("<a><b/></a>")));
    [Fact] public void AssertXml_WhitespaceOnlyResult_NotDroppedWhenNothingElse() => Assert.Equal(Verdict.Fail, V("<assert-xml><![CDATA[<a/>]]></assert-xml>", Ok(" ")));
    [Fact] public void AssertXml_XmlDeclarationInExpectedIsIgnored() => Assert.Equal(Verdict.Pass, V("<assert-xml><![CDATA[<?xml version='1.0'?><a/>]]></assert-xml>", Ok("<a/>")));

    [Fact]
    public void AssertXml_PrefixDifference_FailsUnlessIgnored()
    {
        var actual = Ok("<q:a xmlns:q=\"urn:p\"/>");
        Assert.Equal(Verdict.Fail, V("<assert-xml><![CDATA[<p:a xmlns:p='urn:p'/>]]></assert-xml>", actual));
        Assert.Equal(Verdict.Pass, V("<assert-xml ignore-prefixes='true'><![CDATA[<p:a xmlns:p='urn:p'/>]]></assert-xml>", actual));
    }

    [Fact]
    public void AssertXml_NamespaceDeclarationsMatter()
    {
        Assert.Equal(Verdict.Fail, V("<assert-xml><![CDATA[<a/>]]></assert-xml>", Ok("<a xmlns:x=\"urn:x\"/>")));
        Assert.Equal(Verdict.Pass, V("<assert-xml><![CDATA[<a xmlns:x='urn:x'/>]]></assert-xml>", Ok("<a xmlns:x=\"urn:x\"/>")));
        // inherited declarations are not repeated on children
        Assert.Equal(Verdict.Pass, V("<assert-xml><![CDATA[<a xmlns='urn:d'><b/></a>]]></assert-xml>", Ok("<a xmlns=\"urn:d\"><b xmlns=\"urn:d\"/></a>")));
        Assert.Equal(Verdict.Fail, V("<assert-xml><![CDATA[<a xmlns='urn:d'><b/></a>]]></assert-xml>", Ok("<a xmlns=\"urn:d\"><b xmlns=\"\"/></a>")));
    }

    [Fact]
    public void AssertXml_ExpectedFromFile()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        File.WriteAllText(Path.Combine(dir, "exp.xml"), "<?xml version=\"1.0\"?><a/>");
        var a = Assertion.Parse(XElement.Parse("<assert-xml xmlns=\"" + Catalog.Ns + "\" file=\"exp.xml\"/>"), dir);
        Assert.Equal(Verdict.Pass, Ev.Evaluate(a, Ok("<a/>")).Verdict);
        Directory.Delete(dir, true);
    }

    [Fact]
    public void AssertXml_UnreadableExpectedFile_IsUnsupportedNotFailed()
    {
        var a = Assertion.Parse(XElement.Parse("<assert-xml xmlns=\"" + Catalog.Ns + "\" file=\"missing.xml\"/>"), Path.GetTempPath());
        Assert.Equal(Verdict.Unsupported, Ev.Evaluate(a, Ok("<a/>")).Verdict);
    }

    [Fact]
    public void AssertXml_UsesSerializationWhenNoTree()
    {
        var actual = new ActualResult { Output = new OutputDocument(null, () => "<a/>") };
        Assert.Equal(Verdict.Pass, V("<assert-xml><![CDATA[<a/>]]></assert-xml>", actual));
    }

    // ---- assert-string-value

    [Fact] public void StringValue_Equal() => Assert.Equal(Verdict.Pass, V("<assert-string-value>ab</assert-string-value>", Ok("<a>a<b>b</b></a>")));
    [Fact] public void StringValue_Differs() => Assert.Equal(Verdict.Fail, V("<assert-string-value>x</assert-string-value>", Ok("<a>y</a>")));
    [Fact] public void StringValue_NormalizeSpace() => Assert.Equal(Verdict.Pass, V("<assert-string-value normalize-space='true'> a  b </assert-string-value>", Ok("<a>a\n b</a>")));

    [Fact] public void StringValue_NormalizesSpaceByDefault() => Assert.Equal(Verdict.Pass, V("<assert-string-value> a  b </assert-string-value>", Ok("<a>a\n b</a>")));
    [Fact] public void StringValue_NormalizeSpaceFalse_ComparesExactly() => Assert.Equal(Verdict.Fail, V("<assert-string-value normalize-space='false'> a  b </assert-string-value>", Ok("<a>a b</a>")));

    // ---- assert (XPath)

    [Fact] public void Assert_XPathOverResultDocument() => Assert.Equal(Verdict.Pass, V("<assert>count(/a/b) = 2</assert>", Ok("<a><b/><b/></a>")));
    [Fact] public void Assert_ResultVariableIsBound() => Assert.Equal(Verdict.Pass, V("<assert>$result/a/@x = '1'</assert>", Ok("<a x=\"1\"/>")));
    [Fact] public void Assert_False_Fails() => Assert.Equal(Verdict.Fail, V("<assert>/a/b</assert>", Ok("<a/>")));
    [Fact] public void Assert_UsesCatalogNamespaces() => Assert.Equal(Verdict.Pass, V("<assert>exists(/q:a)</assert>".Replace("q:", "p:"), Ok("<x:a xmlns:x=\"urn:p\"/>")));
    [Fact] public void Assert_XPathError_Fails() => Assert.Equal(Verdict.Fail, V("<assert>1 div 'x'</assert>", Ok("<a/>")));
    [Fact] public void Assert_SyntaxError_Fails() => Assert.Equal(Verdict.Fail, V("<assert>(</assert>", Ok("<a/>")));

    // ---- serialization

    [Fact] public void SerializationMatches_Regex() => Assert.Equal(Verdict.Pass, V("<serialization-matches>&lt;a\\s+x=</serialization-matches>", Ok("<a/>", "<a x=\"1\"/>")));
    [Fact] public void SerializationMatches_NoMatch() => Assert.Equal(Verdict.Fail, V("<serialization-matches>^b</serialization-matches>", Ok("<a/>", "<a/>")));
    [Fact] public void SerializationMatches_FlagI() => Assert.Equal(Verdict.Pass, V("<serialization-matches flags='i'>HELLO</serialization-matches>", Ok("<a/>", "hello")));
    [Fact] public void SerializationMatches_FlagS() => Assert.Equal(Verdict.Pass, V("<serialization-matches flags='s'>a.b</serialization-matches>", Ok("<a/>", "a\nb")));
    [Fact] public void SerializationMatches_FlagWithoutS_DotStopsAtNewline() => Assert.Equal(Verdict.Fail, V("<serialization-matches>a.b</serialization-matches>", Ok("<a/>", "a\nb")));
    [Fact] public void SerializationMatches_FlagM() => Assert.Equal(Verdict.Pass, V("<serialization-matches flags='m'>^b$</serialization-matches>", Ok("<a/>", "a\nb\nc")));
    [Fact] public void SerializationMatches_FlagX() => Assert.Equal(Verdict.Pass, V("<serialization-matches flags='x'>a b</serialization-matches>", Ok("<a/>", "ab")));

    [Fact] public void AssertSerialization_IgnoresLineEndingAndSurroundingWhitespace() => Assert.Equal(Verdict.Pass, V("<assert-serialization><![CDATA[<a>\n</a>\n]]></assert-serialization>", Ok("<a/>", "<a>\r\n</a>")));
    [Fact] public void AssertSerialization_Differs() => Assert.Equal(Verdict.Fail, V("<assert-serialization><![CDATA[<a/>]]></assert-serialization>", Ok("<a/>", "<a></a>")));

    [Fact]
    public void AssertSerializationError_MatchesCode()
    {
        var actual = new ActualResult { Output = new OutputDocument(null, () => throw new EngineErrorException("SERE0003", "bad")) };
        Assert.Equal(Verdict.Pass, V("<assert-serialization-error code='SERE0003'/>", actual));
        Assert.Equal(Verdict.Fail, V("<assert-serialization-error code='SERE0001'/>", actual));
        Assert.Equal(Verdict.Fail, V("<assert-serialization-error code='SERE0003'/>", Ok("<a/>")));
        Assert.Equal(Verdict.Fail, V("<assert-serialization-error code='SERE0003'/>", Err("XTDE0040")));
    }

    [Fact]
    public void Serialization_ThrowingSerializer_FailsAssertion()
    {
        var actual = new ActualResult { Output = new OutputDocument(null, () => throw new EngineErrorException("SERE0003", "bad")) };
        Assert.Equal(Verdict.Fail, V("<serialization-matches>x</serialization-matches>", actual));
    }

    // ---- messages and secondary result documents

    [Fact]
    public void AssertMessage_AnyMessageSatisfiesChild()
    {
        var actual = new ActualResult { Output = Doc("<a/>"), Messages = ["first", "<m>x</m>"] };
        Assert.Equal(Verdict.Pass, V("<assert-message><assert-xml><![CDATA[<m>x</m>]]></assert-xml></assert-message>", actual));
        Assert.Equal(Verdict.Pass, V("<assert-message><assert-string-value>first</assert-string-value></assert-message>", actual));
        Assert.Equal(Verdict.Fail, V("<assert-message><assert-string-value>nope</assert-string-value></assert-message>", actual));
        Assert.Equal(Verdict.Fail, V("<assert-message><assert-string-value>x</assert-string-value></assert-message>", Ok("<a/>")));
    }

    [Fact]
    public void AssertResultDocument_MatchesRelativeUri()
    {
        var baseUri = new Uri("file:///tmp/set/result.xml");
        var actual = new ActualResult
        {
            Output = Doc("<a/>"), BaseOutputUri = baseUri,
            ResultDocuments = [(new Uri("file:///tmp/set/out.xml"), Doc("<r/>"))],
        };
        Assert.Equal(Verdict.Pass, V("<assert-result-document uri='out.xml'><assert-xml><![CDATA[<r/>]]></assert-xml></assert-result-document>", actual));
        Assert.Equal(Verdict.Fail, V("<assert-result-document uri='out.xml'><assert-xml><![CDATA[<z/>]]></assert-xml></assert-result-document>", actual));
        Assert.Equal(Verdict.Fail, V("<assert-result-document uri='other.xml'><assert-xml><![CDATA[<r/>]]></assert-xml></assert-result-document>", actual));
    }

    // ---- containers and unsupported kinds

    [Fact]
    public void AllOf_AnyOf_Not()
    {
        var a = Ok("<a/>");
        Assert.Equal(Verdict.Pass, V("<all-of><assert>/a</assert><assert-string-value></assert-string-value></all-of>", a));
        Assert.Equal(Verdict.Fail, V("<all-of><assert>/a</assert><assert>/b</assert></all-of>", a));
        Assert.Equal(Verdict.Pass, V("<any-of><assert>/b</assert><assert>/a</assert></any-of>", a));
        Assert.Equal(Verdict.Fail, V("<any-of><assert>/b</assert><assert>/c</assert></any-of>", a));
        Assert.Equal(Verdict.Pass, V("<not><assert>/b</assert></not>", a));
        Assert.Equal(Verdict.Fail, V("<not><assert>/a</assert></not>", a));
    }

    [Fact]
    public void AnyOf_ErrorOrResult()
    {
        const string any = "<any-of><error code='XTDE0420'/><assert-xml><![CDATA[<out/>]]></assert-xml></any-of>";
        Assert.Equal(Verdict.Pass, V(any, Err("XTDE0420")));
        Assert.Equal(Verdict.Pass, V(any, Ok("<out/>")));
        Assert.Equal(Verdict.Fail, V(any, Err("XTSE0010")));
    }

    [Fact]
    public void UnsupportedKinds_AreSkippedNeverFailed()
    {
        var a = Ok("<a/>");
        Assert.Equal(Verdict.Unsupported, V("<assert-unknown-kind/>", a));
        Assert.Equal(Verdict.Unsupported, V("<assert-deep-eq>1</assert-deep-eq>", a));
        // an unsupported leaf next to a passing one: the combination is unsupported, a failing one still fails
        Assert.Equal(Verdict.Unsupported, V("<all-of><assert>/a</assert><assert-unknown-kind/></all-of>", a));
        Assert.Equal(Verdict.Fail, V("<all-of><assert>/b</assert><assert-unknown-kind/></all-of>", a));
        Assert.Equal(Verdict.Unsupported, V("<any-of><assert>/b</assert><assert-unknown-kind/></any-of>", a));
    }

    [Theory]
    [InlineData("XTSE0010", "XTSE0010")]
    [InlineData("err:XTSE0010", "XTSE0010")]
    [InlineData("Q{http://www.w3.org/2005/xqt-errors}XTSE0010", "XTSE0010")]
    public void NormalizeCode(string input, string expected) => Assert.Equal(expected, AssertionEvaluator.NormalizeCode(input));

    [Theory]
    [InlineData("example.xml", "file:///a/b/example.xml", true)]
    [InlineData("sub/example.xml", "file:///a/b/sub/example.xml", true)]
    [InlineData("example.xml", "file:///a/b/other.xml", false)]
    public void ResultDocumentUriMatching(string relative, string produced, bool expected) =>
        Assert.Equal(expected, AssertionEvaluator.Matches(new Uri(produced), relative, new Uri("file:///a/b/result.xml")));
}
