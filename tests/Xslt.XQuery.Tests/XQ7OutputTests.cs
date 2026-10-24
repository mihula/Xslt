using System.Text;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Parsing;
using Xslt.XPath.Security;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;
using Xslt.XPath;

namespace Xslt.XQuery.Tests;

/// <summary>Package XQ7: query-output serialization (output declarations, parameter document, API parameters, errors). Assertions are on codes and exact output.</summary>
public sealed class XQ7OutputTests : IDisposable
{
    private const string Prolog = "declare namespace output = 'http://www.w3.org/2010/xslt-xquery-serialization';\n";
    private readonly string _root = Path.Combine(Path.GetTempPath(), "xq7-" + Guid.NewGuid().ToString("N"));

    public XQ7OutputTests() => Directory.CreateDirectory(_root);

    public void Dispose() { try { Directory.Delete(_root, true); } catch (IOException) { } }

    private string BaseUri => new Uri(Path.Combine(_root, "q.xq")).AbsoluteUri;

    private XQueryCompiler Compiler(SecurityPolicy? policy = null) => new() { StaticBaseUri = BaseUri, Security = policy };

    private static string Ser(string query, XdmMap? parameters = null) => SerWith(new XQueryCompiler(), query, parameters);

    private static string SerWith(XQueryCompiler c, string query, XdmMap? parameters = null)
    {
        var q = c.Compile(query);
        return q.Serialize(q.Evaluate((IItem?)null), parameters);
    }

    private static string Code(Func<string> f)
    {
        try { f(); }
        catch (XPathStaticException e) { return e.ErrorCode; }
        catch (XPathDynamicException e) { return e.ErrorCode; }
        return "no error";
    }

    private static XdmMap Map(string xquery) => (XdmMap)new XQueryCompiler().Compile(xquery).Evaluate((IItem?)null)[0];

    // ---------------------------------------------------------------- defaults and the basic parameters

    [Fact]
    public void Default_WritesXmlWithDeclaration() =>
        Assert.Equal("<?xml version=\"1.0\" encoding=\"UTF-8\"?><a>1</a>", Ser("<a>1</a>"));

    [Fact]
    public void OmitXmlDeclaration_Yes_OmitsIt() =>
        Assert.Equal("<a/>", Ser(Prolog + "declare option output:omit-xml-declaration 'yes'; <a/>"));

    [Fact]
    public void AtomicValues_AreSeparatedByASpace_AndItemSeparatorOverrides()
    {
        Assert.Equal("<?xml version=\"1.0\" encoding=\"UTF-8\"?>1 2 3", Ser("1 to 3"));
        Assert.Equal("1|2|3", Ser(Prolog + "declare option output:omit-xml-declaration 'yes'; declare option output:item-separator '|'; 1 to 3"));
    }

    [Fact]
    public void Indent_Yes_IndentsElementContent() =>
        Assert.Equal("<a>\n  <b/>\n</a>", Ser(Prolog + "declare option output:omit-xml-declaration 'yes'; declare option output:indent 'yes'; <a><b/></a>"));

    [Fact]
    public void Indent_AcceptsBooleanSpellingsAndWhitespace() =>
        Assert.Equal("<a>\n  <b/>\n</a>", Ser(Prolog + "declare option output:omit-xml-declaration 'yes'; declare option output:indent ' 1 '; <a><b/></a>"));

    [Fact]
    public void CdataSectionElements_ResolveLexicalNamesAgainstTheStaticContext() =>
        Assert.Equal("<r><p:b xmlns:p=\"urn:p\"><![CDATA[x]]></p:b><b>y</b></r>",
            Ser(Prolog + "declare namespace p = 'urn:p'; declare option output:omit-xml-declaration 'yes'; declare option output:cdata-section-elements 'p:b'; <r><p:b>x</p:b><b>y</b></r>"));

    [Fact]
    public void SuppressIndentation_KeepsTheContentOfTheNamedElement() =>
        Assert.Equal("<a>\n  <b><c/><d/></b>\n</a>",
            Ser(Prolog + "declare option output:omit-xml-declaration 'yes'; declare option output:indent 'yes'; declare option output:suppress-indentation 'b'; <a><b><c/><d/></b></a>"));

    [Fact]
    public void DoctypeSystem_AndStandalone_AreWritten()
    {
        var s = Ser(Prolog + "declare option output:doctype-system 'a.dtd'; declare option output:standalone 'yes'; <a/>");
        Assert.Equal("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><!DOCTYPE a SYSTEM \"a.dtd\"><a/>", s);
    }

    [Fact]
    public void MethodText_WritesStringValues() =>
        Assert.Equal("ab1", Ser(Prolog + "declare option output:method 'text'; (<a>a</a>, 'b', 1)").Replace(" ", ""));

    [Fact]
    public void MethodHtml_UsesHtmlRules() =>
        Assert.Equal("<!DOCTYPE html><html><body><br><p></p></body></html>",
            Ser(Prolog + "declare option output:method 'html'; <html><body><br/><p/></body></html>"));

    [Fact]
    public void MethodHtml_VersionFourWritesNoShortDoctypeAndNoNamespaceElementsStayHtml() =>
        Assert.Equal("<html><br></html>", Ser(Prolog + "declare option output:method 'html'; declare option output:version '4.0'; <html><br/></html>"));

    [Fact]
    public void MethodXhtml_UsesSelfClosingTagsWithASpace() =>
        Assert.Equal("<?xml version=\"1.0\" encoding=\"UTF-8\"?><html xmlns=\"http://www.w3.org/1999/xhtml\"><br /><p></p></html>",
            Ser(Prolog + "declare option output:method 'xhtml'; declare option output:html-version '4.0'; <html xmlns='http://www.w3.org/1999/xhtml'><br/><p/></html>"));

    [Fact]
    public void MethodJson_WritesMapsAndArrays() =>
        Assert.Equal("{\"a\":[1,true,null]}", Ser(Prolog + "declare option output:method 'json'; map { 'a': [1, true(), ()] }"));

    [Fact]
    public void MethodJson_NormalizationFormApplies() =>
        Assert.Equal("\"suçon\"", Ser(Prolog + "declare option output:method 'json'; declare option output:normalization-form 'NFC'; 'suc&#807;on'"));

    [Fact]
    public void MethodAdaptive_WritesXQueryLikeText() =>
        Assert.Equal("1\n\"a\"\nmap{\"k\":(1,2)}\n[1,2]", Ser(Prolog + "declare option output:method 'adaptive'; (1, 'a', map { 'k': (1, 2) }, [1, 2])"));

    [Fact]
    public void MethodAdaptive_DoublesAndQNamesAndUris() =>
        Assert.Equal("1.0e0 INF Q{urn:x}n \"u\"", Ser(Prolog + "declare option output:method 'adaptive'; declare option output:item-separator ' '; (1e0, xs:double('INF'), QName('urn:x', 'n'), xs:anyURI('u'))"));

    [Fact]
    public void Encoding_Ascii_WritesCharacterReferencesForTheRest() =>
        Assert.Equal("<a>&#xE9;</a>", Ser(Prolog + "declare option output:omit-xml-declaration 'yes'; declare option output:encoding 'US-ASCII'; <a>é</a>"));

    [Fact]
    public void ControlCharacters_AreWrittenAsReferences() =>
        Assert.Equal("<a>&#x85;&#x7F;</a>", Ser(Prolog + "declare option output:omit-xml-declaration 'yes'; <a>{codepoints-to-string((133, 127))}</a>"));

    // ---------------------------------------------------------------- parameters of the host

    [Fact]
    public void ParameterMap_OverridesTheDeclaredOptions()
    {
        var s = Ser(Prolog + "declare option output:method 'xml'; declare option output:omit-xml-declaration 'yes'; <a><b/></a>", Map("map { 'indent': true() }"));
        Assert.Equal("<a>\n  <b/>\n</a>", s);
        Assert.Equal("<a/>", Ser(Prolog + "declare option output:omit-xml-declaration 'no'; <a/>", Map("map { 'omit-xml-declaration': true() }")));
    }

    [Fact]
    public void ParameterMap_InvalidParameter_IsSepm0017() =>
        Assert.Equal("SEPM0017", Code(() => Ser("<a/>", Map("map { 'method': 'nonsense' }"))));

    [Fact]
    public void ParameterMap_UnknownName_IsIgnored() =>   // option parameter conventions (SC11c, QT3 serialize-xml-107)
        Assert.Equal("no error", Code(() => Ser("<a/>", Map("map { 'nonsense': 1 }"))));

    [Fact]
    public void GetSerializationParameters_ReflectsTheDeclarations()
    {
        var q = new XQueryCompiler().Compile(Prolog + "declare option output:method 'html'; declare option output:indent 'yes'; <a/>");
        var p = q.GetSerializationParameters();
        Assert.Equal("html", p.Method);
        Assert.True(p.Indent);
        Assert.False(p.OmitXmlDeclaration);
    }

    [Fact]
    public void ExplicitParameters_IgnoreTheDeclarations()
    {
        var q = new XQueryCompiler().Compile(Prolog + "declare option output:method 'json'; <a/>");
        var p = new Xslt.XPath.Serialization31.SerializationParameters { OmitXmlDeclaration = true };
        Assert.Equal("<a/>", q.Serialize(q.Evaluate((IItem?)null), p));
    }

    [Fact]
    public void FnSerialize_AgreesWithQuerySerialization()
    {
        const string body = "<html><head/><body><p>x &amp; y</p><br/></body></html>";
        var viaOutput = Ser(Prolog + "declare option output:method 'html'; declare option output:indent 'yes'; " + body);
        var viaFunction = new XQueryCompiler().Compile("serialize(" + body + ", map { 'method': 'html', 'indent': true() })").Evaluate((IItem?)null)[0].StringValue;
        Assert.Equal(viaFunction, viaOutput);
    }

    // ---------------------------------------------------------------- writers and streams

    [Fact]
    public void EvaluateToWriter_SerializesTheResult()
    {
        var q = new XQueryCompiler().Compile(Prolog + "declare option output:omit-xml-declaration 'yes'; <a>{ 1 + 1 }</a>");
        var w = new StringWriter();
        q.EvaluateToWriter(new XQueryContext(), w);
        Assert.Equal("<a>2</a>", w.ToString());
    }

    [Fact]
    public void EvaluateToStream_UsesTheEncodingAndByteOrderMark()
    {
        var q = new XQueryCompiler().Compile(Prolog + "declare option output:omit-xml-declaration 'yes'; declare option output:byte-order-mark 'yes'; <a>é</a>");
        var ms = new MemoryStream();
        q.EvaluateToStream(new XQueryContext(), ms);
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }.Concat(Encoding.UTF8.GetBytes("<a>é</a>")), ms.ToArray());

        var q2 = new XQueryCompiler().Compile(Prolog + "declare option output:omit-xml-declaration 'yes'; declare option output:encoding 'ISO-8859-1'; <a>é</a>");
        var ms2 = new MemoryStream();
        q2.EvaluateToStream(new XQueryContext(), ms2);
        Assert.Equal(new byte[] { (byte)'<', (byte)'a', (byte)'>', 0xE9, (byte)'<', (byte)'/', (byte)'a', (byte)'>' }, ms2.ToArray());
    }

    // ---------------------------------------------------------------- parameter document

    [Fact]
    public void ParameterDocument_IsReadRelativeToTheBaseUri_AndDeclarationsOverrideIt()
    {
        File.WriteAllText(Path.Combine(_root, "params.xml"),
            "<output:serialization-parameters xmlns:output='http://www.w3.org/2010/xslt-xquery-serialization'><output:omit-xml-declaration value='yes'/><output:indent value='yes'/></output:serialization-parameters>");
        Assert.Equal("<a>\n  <b/>\n</a>", SerWith(Compiler(), Prolog + "declare option output:parameter-document 'params.xml'; <a><b/></a>"));
        Assert.Equal("<a><b/></a>", SerWith(Compiler(), Prolog + "declare option output:parameter-document 'params.xml'; declare option output:indent 'no'; <a><b/></a>"));
    }

    [Fact]
    public void ParameterDocument_UnprefixedNamesUseTheDefaultNamespaceInScope()
    {
        File.WriteAllText(Path.Combine(_root, "eq.xml"),
            "<output:serialization-parameters xmlns:output='http://www.w3.org/2010/xslt-xquery-serialization'><output:omit-xml-declaration value='yes'/>" +
            "<output:cdata-section-elements xmlns='urn:d' xmlns:b='urn:b' value='Q{urn:a}e b:e e'/></output:serialization-parameters>");
        var s = SerWith(Compiler(), Prolog + "declare option output:parameter-document 'eq.xml'; <r><e xmlns='urn:a'>a</e><e xmlns='urn:b'>b</e><e xmlns='urn:d'>d</e><e xmlns='urn:z'>z</e></r>");
        Assert.Contains("<![CDATA[a]]>", s);
        Assert.Contains("<![CDATA[b]]>", s);
        Assert.Contains("<![CDATA[d]]>", s);
        Assert.DoesNotContain("<![CDATA[z]]>", s);
    }

    [Fact]
    public void ParameterDocument_Missing_IsXqst0119() =>
        Assert.Equal("XQST0119", Code(() => SerWith(Compiler(), Prolog + "declare option output:parameter-document 'absent.xml'; <a/>")));

    [Fact]
    public void ParameterDocument_NotAParametersElement_IsXqst0119()
    {
        File.WriteAllText(Path.Combine(_root, "wrong.xml"), "<other/>");
        Assert.Equal("XQST0119", Code(() => SerWith(Compiler(), Prolog + "declare option output:parameter-document 'wrong.xml'; <a/>")));
    }

    [Fact]
    public void ParameterDocument_OutsideThePolicy_IsDenied()
    {
        var outside = Path.Combine(Path.GetTempPath(), "xq7-out-" + Guid.NewGuid().ToString("N") + ".xml");
        File.WriteAllText(outside, "<output:serialization-parameters xmlns:output='http://www.w3.org/2010/xslt-xquery-serialization'/>");
        try
        {
            var uri = new Uri(outside).AbsoluteUri;
            Assert.Equal("XSEC0001", Code(() => SerWith(Compiler(SecurityPolicy.Legacy), Prolog + $"declare option output:parameter-document '{uri}'; <a/>")));
        }
        finally { File.Delete(outside); }
    }

    [Fact]
    public void ParameterDocument_ResolvedByTheHostResolver()
    {
        var q = Compiler().Compile(Prolog + "declare option output:parameter-document 'virtual.xml'; <a/>");
        var doc = XdmTreeBuilder.Parse("<output:serialization-parameters xmlns:output='http://www.w3.org/2010/xslt-xquery-serialization'><output:omit-xml-declaration value='yes'/></output:serialization-parameters>").Root;
        var ctx = new XQueryContext { DocumentResolver = u => u.EndsWith("virtual.xml", StringComparison.Ordinal) ? doc : null };
        Assert.Equal("<a/>", q.Serialize(q.Evaluate(ctx), (XdmMap?)null, ctx));
    }

    // ---------------------------------------------------------------- static errors

    [Fact]
    public void OutputDeclaration_InALibraryModule_IsXqst0108()
    {
        var r = new InMemoryModuleResolver().Add("urn:l", "module namespace l = 'urn:l'; declare namespace output = 'http://www.w3.org/2010/xslt-xquery-serialization'; declare option output:indent 'yes'; declare function l:f() { 1 };");
        Assert.Equal("XQST0108", Code(() => new XQueryCompiler { ModuleResolver = r }.Compile("import module namespace l = 'urn:l'; l:f()").ToString()!));
    }

    [Fact]
    public void UnknownOutputParameter_IsXqst0109() =>
        Assert.Equal("XQST0109", Code(() => new XQueryCompiler().Compile(Prolog + "declare option output:doesnotexist 'yes'; 1").ToString()!));

    [Fact]
    public void UseCharacterMaps_IsNotAllowedInADeclaration_Xqst0109() =>
        Assert.Equal("XQST0109", Code(() => new XQueryCompiler().Compile(Prolog + "declare option output:use-character-maps '...'; 1").ToString()!));

    [Fact]
    public void RepeatedParameter_IsXqst0110()
    {
        Assert.Equal("XQST0110", Code(() => new XQueryCompiler().Compile(Prolog + "declare option output:indent 'yes'; declare option output:indent 'no'; 1").ToString()!));
        Assert.Equal("XQST0110", Code(() => new XQueryCompiler().Compile(Prolog + "declare option output:parameter-document 'a'; declare option output:parameter-document 'b'; 1").ToString()!));
    }

    [Fact]
    public void OptionsOfOtherNamespaces_AreIgnored() =>
        Assert.Equal("<?xml version=\"1.0\" encoding=\"UTF-8\"?><a/>", Ser("declare namespace x = 'urn:x'; declare option x:anything 'whatever'; <a/>"));

    // ---------------------------------------------------------------- serialization errors (raised when serializing, not when evaluating)

    [Theory]
    [InlineData("byte-order-mark", "INVALID")]
    [InlineData("indent", "INVALID")]
    [InlineData("omit-xml-declaration", "INVALID")]
    [InlineData("escape-uri-attributes", "INVALID")]
    [InlineData("include-content-type", "INVALID")]
    [InlineData("undeclare-prefixes", "INVALID")]
    [InlineData("standalone", "INVALID")]
    [InlineData("method", "INVALID")]
    [InlineData("cdata-section-elements", "::INVALID")]
    [InlineData("suppress-indentation", "::INVALID")]
    public void InvalidParameterValue_IsSepm0016_AtSerializationTime(string name, string value)
    {
        var q = new XQueryCompiler().Compile(Prolog + $"declare option output:{name} '{value}'; <a/>");
        var result = q.Evaluate((IItem?)null);   // evaluation succeeds
        Assert.Equal("SEPM0016", Code(() => q.Serialize(result)));
    }

    [Fact]
    public void UnsupportedEncoding_IsSesu0007() =>
        Assert.Equal("SESU0007", Code(() => Ser(Prolog + "declare option output:encoding 'no-such-encoding'; <a/>")));

    [Fact]
    public void UnsupportedNormalizationForm_IsSesu0011() =>
        Assert.Equal("SESU0011", Code(() => Ser(Prolog + "declare option output:normalization-form 'NOPE'; <a/>")));

    [Fact]
    public void UnsupportedXmlVersion_IsSesu0013() =>
        Assert.Equal("SESU0013", Code(() => Ser(Prolog + "declare option output:version '1.14159'; <a/>")));

    [Fact]
    public void StandaloneWithOmittedDeclaration_IsSepm0009() =>
        Assert.Equal("SEPM0009", Code(() => Ser(Prolog + "declare option output:standalone 'yes'; declare option output:omit-xml-declaration 'yes'; <a/>")));

    [Fact]
    public void StandaloneOrDoctypeSystem_NeedAWellFormedDocument_Sepm0004()
    {
        Assert.Equal("SEPM0004", Code(() => Ser(Prolog + "declare option output:standalone 'yes'; (<a/>, <b/>)")));
        Assert.Equal("SEPM0004", Code(() => Ser(Prolog + "declare option output:doctype-system 'x.dtd'; 'text'")));
        Assert.StartsWith("<?xml", Ser(Prolog + "declare option output:standalone 'omit'; (<a/>, <b/>)"));
    }

    [Fact]
    public void AttributeAtTopLevel_IsSenr0001() =>
        Assert.Equal("SENR0001", Code(() => Ser("attribute a { 1 }")));

    [Fact]
    public void JsonWithSeveralItems_IsSere0023() =>
        Assert.Equal("SERE0023", Code(() => Ser(Prolog + "declare option output:method 'json'; (1, 2)")));

    // ---------------------------------------------------------------- limits

    [Fact]
    public void MaxOutputCharacters_LimitsTheSerializedResult()
    {
        var policy = SecurityPolicy.Permissive with { Limits = new SecurityLimits { MaxOutputCharacters = 10 } };
        var q = Compiler(policy).Compile(Prolog + "declare option output:omit-xml-declaration 'yes'; <a>0123456789</a>");
        var r = q.Evaluate(new DynamicContext());
        Assert.Equal("XSEC0002", Code(() => q.Serialize(r)));
        var small = Compiler(policy).Compile(Prolog + "declare option output:omit-xml-declaration 'yes'; <a/>");
        Assert.Equal("<a/>", small.Serialize(small.Evaluate(new DynamicContext())));
    }

    [Fact]
    public void Evaluate_DoesNotDependOnOutputDeclarations()
    {
        // Invalid output values do not affect evaluation, only serialization.
        var q = new XQueryCompiler().Compile(Prolog + "declare option output:indent 'INVALID'; 1 + 1");
        Assert.Equal("2", q.Evaluate((IItem?)null)[0].StringValue);
    }
}
