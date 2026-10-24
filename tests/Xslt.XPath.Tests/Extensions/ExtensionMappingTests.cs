using System.Collections.Immutable;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Extensions;
using Xslt.XPath.Functions;
using Xslt.XPath.Parsing;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.XPath.Tests.Extensions;

/// <summary>Package EX1': the .NET to XDM type mapper (design section 4), optional and params arities, [XPathType], host mappers, error mapping, allocation.</summary>
public class ExtensionMappingTests
{
    private const string Ns = "urn:acme:map";

    public static TheoryData<ExtensionInvokerMode> Modes => new() { ExtensionInvokerMode.Compiled, ExtensionInvokerMode.Reflection };

    private static ExtensionFunctionSet Set(ExtensionInvokerMode mode, Action<ExtensionFunctionSetBuilder> configure, ExtensionExceptionDetail detail = ExtensionExceptionDetail.Type)
    {
        var b = new ExtensionFunctionSetBuilder().InvokerMode(mode).ExceptionDetail(detail);
        configure(b);
        return b.Build();
    }

    private static StaticContext Ctx(ExtensionFunctionSet set) =>
        StaticContext.CreateBuilder().LanguageVersion(XPathLanguageVersion.XPath31).AddNamespace("a", Ns).AddNamespace("xs", "http://www.w3.org/2001/XMLSchema").AddExtensionFunctions(set).Build();

    private static readonly XdmNode DefaultRoot = XdmTreeBuilder.Parse("<r><x>5</x><a/><b/></r>").Root;

    private static XdmSequence Run(ExtensionFunctionSet set, string xpath, IItem? item = null) => XPathExpression.Compile(xpath, Ctx(set)).Evaluate(item ?? DefaultRoot);

    private static string Str(ExtensionFunctionSet set, string xpath, IItem? item = null) => string.Join(" ", Run(set, xpath, item).Select(i => i.StringValue));

    private static string Code(ExtensionFunctionSet set, string xpath, IItem? item = null)
    {
        try { Run(set, xpath, item); }
        catch (XPathErrorException e) { return e.ErrorCode; }
        return "NO-ERROR";
    }

    private static string Reject(Action a) => Assert.Throws<ExtensionRegistrationException>(a).ErrorCode;

    // ------------------------------------------------------------------ xs:string, xs:boolean, xs:integer family

    [Theory, MemberData(nameof(Modes))]
    public void StringAndBooleanRows(ExtensionInvokerMode mode)
    {
        var set = Set(mode, b => b
            .Function(Ns, "str", (string s) => s + "!")
            .Function(Ns, "uri-str", ([XPathType("xs:anyURI")] string u) => u)
            .Function(Ns, "uri-result", [return: XPathType("xs:anyURI")] (string s) => s)
            .Function(Ns, "untyped-result", [return: XPathType("xs:untypedAtomic")] (string s) => s)
            .Function(Ns, "opt", (string? s) => s ?? "none")
            .Function(Ns, "flip", (bool v) => !v));
        Assert.Equal("a!", Str(set, "a:str('a')"));
        Assert.Equal("u!", Str(set, "a:str(xs:untypedAtomic('u'))"));      // untypedAtomic accepted
        Assert.Equal("u!", Str(set, "a:str(xs:anyURI('u'))"));             // anyURI promoted
        Assert.Equal("XPTY0004", Code(set, "a:str(1)"));
        Assert.Equal("x", Str(set, "a:uri-str(xs:anyURI('x'))"));
        Assert.Equal("XPTY0004", Code(set, "a:uri-str('x')"));              // a plain string is not an anyURI argument
        Assert.Equal("x", Str(set, "a:uri-str(xs:untypedAtomic('x'))"));    // untypedAtomic is cast to the declared type
        Assert.Equal("true", Str(set, "a:uri-result('http://x') instance of xs:anyURI"));
        Assert.Equal("true", Str(set, "a:untyped-result('x') instance of xs:untypedAtomic"));
        Assert.Equal("none", Str(set, "a:opt(())"));
        Assert.Equal("false", Str(set, "a:flip(true())"));
        Assert.Equal("XPTY0004", Code(set, "a:flip(1)"));
    }

    [Theory, MemberData(nameof(Modes))]
    public void IntegerFamilyRow(ExtensionInvokerMode mode)
    {
        var set = Set(mode, b => b
            .Function(Ns, "l", (long v) => v)
            .Function(Ns, "i", (int v) => v)
            .Function(Ns, "s", (short v) => v)
            .Function(Ns, "by", (byte v) => v)
            .Function(Ns, "sb", (sbyte v) => v)
            .Function(Ns, "ui", (uint v) => v)
            .Function(Ns, "us", (ushort v) => v));
        Assert.Equal("9223372036854775807", Str(set, "a:l(9223372036854775807)"));
        Assert.Equal("-7", Str(set, "a:i(-7)"));
        Assert.Equal("-32768", Str(set, "a:s(-32768)"));
        Assert.Equal("255", Str(set, "a:by(255)"));
        Assert.Equal("-128", Str(set, "a:sb(-128)"));
        Assert.Equal("4294967295", Str(set, "a:ui(4294967295)"));
        Assert.Equal("65535", Str(set, "a:us(65535)"));
        Assert.Equal("5", Str(set, "a:i(xs:untypedAtomic('5'))"));
        Assert.Equal("true", Str(set, "a:i(3) instance of xs:integer"));
        foreach (var f in new[] { "i(2147483648)", "s(32768)", "by(256)", "by(-1)", "sb(128)", "ui(-1)", "ui(4294967296)", "us(65536)" })
            Assert.Equal("FORG0001", Code(set, "a:" + f));
        Assert.Equal("XPTY0004", Code(set, "a:i(1.5)"));
        Assert.Equal("XPTY0004", Code(set, "a:i('1')"));
    }

    [Fact]
    public void UnboundedIntegerTypesAreRejected()
    {
        var b = new ExtensionFunctionSetBuilder();
        Assert.Equal(ExtensionErrorCodes.UnsupportedType, Reject(() => b.Function(Ns, "u", (ulong v) => v)));
        Assert.Equal(ExtensionErrorCodes.UnsupportedType, Reject(() => b.Function(Ns, "u", () => System.Numerics.BigInteger.One)));
        Assert.Equal(ExtensionErrorCodes.UnsupportedType, Reject(() => b.Function(Ns, "u", (long v) => v, o => o.Returns("xs:int"))));
    }

    [Theory, MemberData(nameof(Modes))]
    public void NumericRowsFollowThePromotionRules(ExtensionInvokerMode mode)
    {
        var set = Set(mode, b => b
            .Function(Ns, "dec", (decimal v) => v + 1)
            .Function(Ns, "dbl", (double v) => v * 2)
            .Function(Ns, "flt", (float v) => v * 2)
            .Function(Ns, "dec-r", () => 1.25m)
            .Function(Ns, "flt-r", () => 1.5f)
            .Function(Ns, "dbl-r", () => 2.5d));
        Assert.Equal("3.5", Str(set, "a:dec(2.5)"));
        Assert.Equal("3", Str(set, "a:dec(2)"));                           // integer -> decimal
        Assert.Equal("true", Str(set, "a:dec-r() instance of xs:decimal"));
        Assert.Equal("6", Str(set, "a:dbl(3)"));                           // integer -> double
        Assert.Equal("5", Str(set, "a:dbl(2.5)"));                         // decimal -> double
        Assert.Equal("5", Str(set, "a:dbl(xs:float(2.5))"));               // float -> double
        Assert.Equal("true", Str(set, "a:dbl-r() instance of xs:double"));
        Assert.Equal("6", Str(set, "a:flt(3)"));
        Assert.Equal("6", Str(set, "a:flt(xs:float(3))"));
        Assert.Equal("XPTY0004", Code(set, "a:flt(xs:double(3))"));       // double is not promoted down to float
        Assert.Equal("true", Str(set, "a:flt-r() instance of xs:float"));
        Assert.Equal("XPTY0004", Code(set, "a:dec('1')"));
        Assert.Equal("XPTY0004", Code(set, "a:dec(xs:double(1))"));
    }

    // ------------------------------------------------------------------ URI, QName, temporals, durations, binary

    [Theory, MemberData(nameof(Modes))]
    public void UriQNameAndBinaryRows(ExtensionInvokerMode mode)
    {
        var set = Set(mode, b => b
            .Function(Ns, "uri", (Uri u) => new Uri(u.OriginalString + "/x", UriKind.RelativeOrAbsolute))
            .Function(Ns, "qn", (QName q) => new QName(q.Namespace, q.Local + "-2"))
            .Function(Ns, "b64", (byte[] v) => v.Reverse().ToArray())
            .Function(Ns, "hex", ([XPathType("xs:hexBinary")] byte[] v) => v, o => o.Returns("xs:hexBinary"))
            .Function(Ns, "mem", (ReadOnlyMemory<byte> m) => m.Length)
            .Function(Ns, "mem-r", () => new ReadOnlyMemory<byte>([1, 2, 255])));
        Assert.Equal("http://h/p/x", Str(set, "a:uri(xs:anyURI('http://h/p'))"));
        Assert.Equal("rel/x", Str(set, "a:uri(xs:anyURI('rel'))"));          // relative URIs are valid
        Assert.Equal("true", Str(set, "a:uri(xs:anyURI('rel')) instance of xs:anyURI"));
        Assert.Equal("XPTY0004", Code(set, "a:uri('rel')"));
        Assert.Equal("true", Str(set, "a:qn(QName('urn:q', 'n')) instance of xs:QName"));
        Assert.Equal("n-2", Str(set, "local-name-from-QName(a:qn(QName('urn:q', 'n')))"));
        Assert.Equal("urn:q", Str(set, "namespace-uri-from-QName(a:qn(QName('urn:q', 'n')))"));
        Assert.Equal("AwIB", Str(set, "xs:string(a:b64(xs:base64Binary('AQID')))"));
        Assert.Equal("XPTY0004", Code(set, "a:b64(xs:hexBinary('0102'))"));  // wrong binary kind
        Assert.Equal("0102", Str(set, "xs:string(a:hex(xs:hexBinary('0102')))"));
        Assert.Equal("true", Str(set, "a:hex(xs:hexBinary('0102')) instance of xs:hexBinary"));
        Assert.Equal("3", Str(set, "a:mem(xs:base64Binary('AQID'))"));
        Assert.Equal("AQL/", Str(set, "xs:string(a:mem-r())"));
        Assert.Equal("true", Str(set, "a:mem-r() instance of xs:base64Binary"));
    }

    [Theory, MemberData(nameof(Modes))]
    public void DateTimeRows(ExtensionInvokerMode mode)
    {
        DateTimeOffset? seen = null;
        var set = Set(mode, b => b
            .Function(Ns, "dt", (DateTimeOffset d) => { seen = d; return d.AddHours(1); })
            .Function(Ns, "date", (DateOnly d) => d.AddDays(1))
            .Function(Ns, "time", (TimeOnly t) => t.AddMinutes(30))
            .Function(Ns, "dur", (TimeSpan t) => t + TimeSpan.FromSeconds(1.5))
            .Function(Ns, "raw-dur", (XsDuration d) => d)
            .Function(Ns, "ym", (XsYearMonthDuration d) => d)
            .Function(Ns, "raw-dt", (XsDateTime d) => d)
            .Function(Ns, "opt-dt", (DateTimeOffset? d) => d.HasValue));
        Assert.Equal("2024-01-01T11:30:15.25+02:00", Str(set, "a:dt(xs:dateTime('2024-01-01T10:30:15.25+02:00'))"));
        Assert.Equal(new TimeSpan(2, 0, 0), seen!.Value.Offset);
        Assert.Equal("true", Str(set, "a:dt(xs:dateTime('2024-01-01T10:30:15Z')) instance of xs:dateTime"));
        // no timezone: the implicit timezone of the dynamic context applies (the engine default here is UTC unless the host sets it)
        Str(set, "a:dt(xs:dateTime('2024-01-01T10:30:15'))");
        Assert.Equal(TimeSpan.FromMinutes(Atomics.ImplicitTimezoneMinutes), seen!.Value.Offset);
        Assert.Equal("2024-03-01", Str(set, "a:date(xs:date('2024-02-29'))"));
        Assert.Equal("2023-01-01", Str(set, "a:date(xs:date('2022-12-31Z'))"));      // the timezone of an xs:date is dropped
        Assert.Equal("10:30:00", Str(set, "a:time(xs:time('10:00:00'))"));
        Assert.Equal("PT1.5S", Str(set, "a:dur(xs:dayTimeDuration('PT0S'))"));
        Assert.Equal("P1DT2H1.5S", Str(set, "a:dur(xs:dayTimeDuration('P1DT2H'))"));
        Assert.Equal("true", Str(set, "a:dur(xs:dayTimeDuration('PT0S')) instance of xs:dayTimeDuration"));
        Assert.Equal("P1Y2M", Str(set, "a:ym(xs:yearMonthDuration('P1Y2M'))"));
        Assert.Equal("XPTY0004", Code(set, "a:ym(xs:dayTimeDuration('P1D'))"));
        Assert.Equal("P1Y2M3D", Str(set, "a:raw-dur(xs:duration('P1Y2M3D'))"));
        Assert.Equal("2020-05-06T07:08:09", Str(set, "a:raw-dt(xs:dateTime('2020-05-06T07:08:09'))"));
        Assert.Equal("XPTY0004", Code(set, "a:dt(xs:date('2024-01-01'))"));
        Assert.Equal("FORG0001", Code(set, "a:dt(xs:dateTime('10000-01-01T00:00:00Z'))"));   // year 10000 does not exist for DateTimeOffset
        Assert.Equal("true false", Str(set, "(a:opt-dt(xs:dateTime('2024-01-01T10:30:15Z')), a:opt-dt(()))"));
    }

    // ------------------------------------------------------------------ items, nodes, object

    [Theory, MemberData(nameof(Modes))]
    public void ItemAndObjectRows(ExtensionInvokerMode mode)
    {
        var set = Set(mode, b => b
            .Function(Ns, "atom", (IAtomicValue v) => v)
            .Function(Ns, "item", (IItem v) => v)
            .Function(Ns, "obj", (object v) => v.GetType().Name)
            .Function(Ns, "obj-r", (long k) => k switch { 0 => (object)"s", 1 => true, 2 => 3L, 3 => 4, 4 => 5.5m, 5 => 6.5d, 6 => new DateOnly(2024, 1, 2), 7 => new Uri("urn:x", UriKind.Absolute), _ => new byte[] { 1 } }, o => o.Returns("xs:anyAtomicType")));
        Assert.Equal("a", Str(set, "a:atom('a')"));
        Assert.Equal("5", Str(set, "a:atom(/r/x)"));                       // a node is atomized for xs:anyAtomicType
        Assert.Equal("XPTY0004", Code(set, "a:atom(())"));
        Assert.Equal("true", Str(set, "a:item(/r/x) instance of element()"));
        Assert.Equal("String Boolean Int64 Decimal Double DateTimeOffset", string.Join(" ", new[] { "'a'", "true()", "5", "1.5", "1e0", "xs:dateTime('2020-01-01T00:00:00Z')" }.Select(v => Str(set, $"a:obj({v})"))));
        Assert.Equal("DateOnly", Str(set, "a:obj(xs:date('2020-01-01'))"));
        Assert.Equal("TimeSpan", Str(set, "a:obj(xs:dayTimeDuration('PT1S'))"));
        Assert.Equal("QName", Str(set, "a:obj(QName('urn:q', 'n'))"));
        Assert.Equal("Byte[]", Str(set, "a:obj(xs:hexBinary('01'))"));
        Assert.Equal("s true 3 4 5.5 6.5 2024-01-02 urn:x AQ==", string.Join(" ", Enumerable.Range(0, 9).Select(i => Str(set, $"xs:string(a:obj-r({i}))"))));
        Assert.Equal("string boolean integer integer decimal double date anyURI base64Binary",
            string.Join(" ", Enumerable.Range(0, 9).Select(i => Str(set, $"for $v in a:obj-r({i}) return (if ($v instance of xs:string) then 'string' else if ($v instance of xs:boolean) then 'boolean' else if ($v instance of xs:integer) then 'integer' else if ($v instance of xs:decimal) then 'decimal' else if ($v instance of xs:double) then 'double' else if ($v instance of xs:date) then 'date' else if ($v instance of xs:anyURI) then 'anyURI' else 'base64Binary')"))));
    }

    [Fact]
    public void ObjectResultOfAnUnmappedTypeIsXext0002()
    {
        var set = Set(ExtensionInvokerMode.Compiled, b => b.Function(Ns, "bad", () => (object)new System.Text.StringBuilder(), o => o.Returns("xs:anyAtomicType")));
        Assert.Equal("XEXT0002", Code(set, "a:bad()"));
    }

    [Theory, MemberData(nameof(Modes))]
    public void NodeRows(ExtensionInvokerMode mode)
    {
        var doc = XdmTreeBuilder.Parse("<r><a id='1'>x</a><b/></r>");
        var set = Set(mode, b => b
            .Function(Ns, "inode", (INode n) => n.Name.Local)
            .Function(Ns, "xnode", (XdmNode n) => n)
            .Function(Ns, "elem", ([XPathType("element()")] INode n) => n.Name.Local)
            .Function(Ns, "attr", ([XPathType("attribute()")] XdmNode n) => n.StringValue)
            .Function(Ns, "doc", (XdmDocument d) => d)
            .Function(Ns, "doc-r", () => doc)
            .Function(Ns, "kids", (INode n) => n.Children.Where(c => c.Kind == NodeKind.Element).ToArray())
            .Function(Ns, "opt-node", (INode? n) => n == null ? "none" : "some"));
        var root = doc.Root;
        Assert.Equal("r", Str(set, "a:inode(/r)", root));
        Assert.Equal("true", Str(set, "a:xnode(/r/a) is /r/a", root));            // identity is preserved
        Assert.Equal("a", Str(set, "a:elem(/r/a)", root));
        Assert.Equal("XPTY0004", Code(set, "a:elem('x')"));
        Assert.Equal("1", Str(set, "a:attr(/r/a/@id)", root));
        Assert.Equal("XPTY0004", Code(set, "a:attr(1)"));
        Assert.Equal("true", Str(set, "a:doc(/) is /", root));
        Assert.Equal("XPTY0004", Code(set, "a:doc(/r/a)", root));                      // not a document node
        Assert.Equal("true", Str(set, "a:doc-r() instance of document-node()"));
        Assert.Equal("a b", Str(set, "a:kids(/r) ! name()", root));
        Assert.Equal("none some", Str(set, "(a:opt-node(()), a:opt-node(/r))", root));
    }

    // ------------------------------------------------------------------ occurrence and collections

    [Theory, MemberData(nameof(Modes))]
    public void OccurrenceAndCollectionRows(ExtensionInvokerMode mode)
    {
        var set = Set(mode, b => b
            .Function(Ns, "arr", (long[] v) => v.Sum())
            .Function(Ns, "rol", (IReadOnlyList<long> v) => v.Count)
            .Function(Ns, "ien", (IEnumerable<string> v) => string.Concat(v))
            .Function(Ns, "lst", (List<double> v) => v.Count)
            .Function(Ns, "imm", (ImmutableArray<long> v) => v.Length)
            .Function(Ns, "plus", ([XPathType("xs:integer+")] long[] v) => v.Length)
            .Function(Ns, "r-arr", () => new[] { 1L, 2 })
            .Function(Ns, "r-lst", () => new List<string> { "x", "y" })
            .Function(Ns, "r-imm", () => ImmutableArray.Create(5L, 6L))
            .Function(Ns, "r-imm-default", () => default(ImmutableArray<long>))
            .Function(Ns, "r-plus", [return: XPathType("xs:string+")] () => Array.Empty<string>())
            .Function(Ns, "r-empty", () => Array.Empty<string>())
            .Function(Ns, "r-null-item", () => new string?[] { "a", null }!)
            .Function(Ns, "r-null-seq", () => (string[])null!)
            .Function(Ns, "nul", (long? v) => v ?? -1)
            .Function(Ns, "nul-r", (long k) => k > 0 ? k : (long?)null));
        Assert.Equal("6", Str(set, "a:arr((1, 2, 3))"));
        Assert.Equal("0", Str(set, "a:arr(())"));
        Assert.Equal("6", Str(set, "a:arr((xs:untypedAtomic('1'), 2, 3))"));       // each item converted
        Assert.Equal("2", Str(set, "a:rol((7, 8))"));
        Assert.Equal("ab", Str(set, "a:ien(('a', 'b'))"));
        Assert.Equal("3", Str(set, "a:lst((1.5, 2, 3e0))"));                         // numeric promotion to double
        Assert.Equal("2", Str(set, "a:imm((1, 2))"));
        Assert.Equal("XPTY0004", Code(set, "a:arr(('a'))"));
        Assert.Equal("2", Str(set, "a:plus((1, 2))"));
        Assert.Equal("XPTY0004", Code(set, "a:plus(())"));                           // + needs at least one item
        Assert.Equal("1 2", Str(set, "a:r-arr()"));
        Assert.Equal("x y", Str(set, "a:r-lst()"));
        Assert.Equal("5 6", Str(set, "a:r-imm()"));
        Assert.Equal("XEXT0002", Code(set, "a:r-imm-default()"));
        Assert.Equal("XPTY0004", Code(set, "a:r-plus()"));                           // + result must not be empty
        Assert.Equal("0", Str(set, "count(a:r-empty())"));
        Assert.Equal("XEXT0002", Code(set, "a:r-null-item()"));
        Assert.Equal("XEXT0002", Code(set, "a:r-null-seq()"));
        Assert.Equal("-1 4", Str(set, "(a:nul(()), a:nul(4))"));
        Assert.Equal("3 0", Str(set, "(a:nul-r(3), count(a:nul-r(0)))"));
    }

    [Fact]
    public void OccurrenceMismatchesAreRejectedAtRegistration()
    {
        var b = new ExtensionFunctionSetBuilder();
        Assert.Equal(ExtensionErrorCodes.UnsupportedType, Reject(() => b.Function(Ns, "x", ([XPathType("xs:string*")] string s) => s)));
        Assert.Equal(ExtensionErrorCodes.UnsupportedType, Reject(() => b.Function(Ns, "x", ([XPathType("xs:integer?")] long s) => s)));   // use long?
        Assert.Equal(ExtensionErrorCodes.UnsupportedType, Reject(() => b.Function(Ns, "x", ([XPathType("xs:integer?")] long[] s) => s.Length)));
    }

    // ------------------------------------------------------------------ maps, arrays, functions

    [Theory, MemberData(nameof(Modes))]
    public void MapRows(ExtensionInvokerMode mode)
    {
        var set = Set(mode, b => b
            .Function(Ns, "xm", (XdmMap m) => m.Size)
            .Function(Ns, "dict", (Dictionary<string, long> d) => d.Values.Sum())
            .Function(Ns, "rodict", (IReadOnlyDictionary<string, string> d) => string.Join(",", d.OrderBy(kv => kv.Key).Select(kv => kv.Key + "=" + kv.Value)))
            .Function(Ns, "objdict", (IReadOnlyDictionary<string, object> d) => d.Count)
            .Function(Ns, "r-dict", () => new Dictionary<string, long> { ["a"] = 1, ["b"] = 2 })
            .Function(Ns, "r-xm", () => XdmMap.Empty.Put(XsString.Of("k"), XsInteger.Of(3)))
            .Function(Ns, "r-null-value", () => new Dictionary<string, string?> { ["a"] = null }!));
        Assert.Equal("2", Str(set, "a:xm(map { 'a': 1, 'b': (2, 3) })"));
        Assert.Equal("XPTY0004", Code(set, "a:xm((1, 2))"));
        Assert.Equal("3", Str(set, "a:dict(map { 'a': 1, 'b': 2 })"));
        Assert.Equal("XPTY0004", Code(set, "a:dict(map { 'a': 'x' })"));                  // value type map(xs:string, xs:integer)
        Assert.Equal("XPTY0004", Code(set, "a:dict(map { 1: 1 })"));                      // key type
        Assert.Equal("XPTY0004", Code(set, "a:dict(map { 'a': (1, 2) })"));
        Assert.Equal("a=x,b=y", Str(set, "a:rodict(map { 'b': 'y', 'a': 'x' })"));
        Assert.Equal("2", Str(set, "a:objdict(map { 'k': 1, 'j': 'v' })"));
        Assert.Equal("1 2", Str(set, "let $m := a:r-dict() return ($m?a, $m?b)"));
        Assert.Equal("true", Str(set, "a:r-dict() instance of map(xs:string, xs:integer)"));
        Assert.Equal("3", Str(set, "a:r-xm()?k"));
        Assert.Equal("XEXT0002", Code(set, "a:r-null-value()"));
        Assert.Equal("map(xs:string, xs:integer)", set.Functions.Single(f => f.LocalName == "dict").ParameterTypes![0]);
    }

    [Theory, MemberData(nameof(Modes))]
    public void ArrayRows(ExtensionInvokerMode mode)
    {
        var set = Set(mode, b => b
            .Function(Ns, "xa", (XdmArray a) => a.Size)
            .Function(Ns, "al", ([XPathType("array(*)")] IReadOnlyList<long> v) => v.Sum())
            .Function(Ns, "al-list", ([XPathType("array(*)")] List<string> v) => v.Count)
            .Function(Ns, "r-al", [return: XPathType("array(*)")] () => new[] { 1L, 2, 3 })
            .Function(Ns, "seq", (IReadOnlyList<long> v) => v.Count));
        Assert.Equal("3", Str(set, "a:xa([1, 2, (3, 4)])"));
        Assert.Equal("XPTY0004", Code(set, "a:xa((1, 2))"));
        Assert.Equal("6", Str(set, "a:al([1, 2, 3])"));
        Assert.Equal("XPTY0004", Code(set, "a:al([1, (2, 3)])"));                           // a member must be one item
        Assert.Equal("XPTY0004", Code(set, "a:al((1, 2, 3))"));
        Assert.Equal("2", Str(set, "a:al-list(['a', 'b'])"));
        Assert.Equal("true", Str(set, "a:r-al() instance of array(*)"));
        Assert.Equal("3 1 3", Str(set, "let $a := a:r-al() return (array:size($a), $a(1), $a(3))"));
        Assert.Equal("3", Str(set, "a:seq((1, 2, 3))"));                                    // without [XPathType] a list means a sequence
    }

    [Theory, MemberData(nameof(Modes))]
    public void FunctionRows(ExtensionInvokerMode mode)
    {
        var set = Set(mode, b => b
            .Function(Ns, "fi", (XdmFunctionItem f) => f.Arity)
            .Function(Ns, "apply1", (Func<long, long> f, long v) => f(v) + f(v + 1))
            .Function(Ns, "apply2", (Func<string, string, string> f) => f("a", "b"))
            .Function(Ns, "apply0", (Func<long> f) => f())
            .Function(Ns, "r-func", () => (Func<long>)(() => 1)));
        Assert.Equal("2", Str(set, "a:fi(function($x, $y) { $x })"));
        Assert.Equal("XPTY0004", Code(set, "a:fi(1)"));
        Assert.Equal("5", Str(set, "a:apply1(function($x) { $x + 1 }, 1)"));               // 2 + 3
        Assert.Equal("5", Str(set, "a:apply1(function($x) { $x + 1 }, 1)"));
        Assert.Equal("ab", Str(set, "a:apply2(concat#2)"));
        Assert.Equal("XPTY0004", Code(set, "a:apply1(function($x, $y) { $x }, 1)"));      // wrong arity
        Assert.Equal("7", Str(set, "a:apply0(function() { 7 })"));
        Assert.Equal("function(xs:integer) as xs:integer", set.Functions.Single(f => f.LocalName == "apply1").ParameterTypes![0]);
        Assert.Equal("XEXT0002", Code(set, "a:r-func()"));                                 // a delegate result cannot become a function item
    }

    // ------------------------------------------------------------------ optional and params arities

    private static string Vat(decimal net, string? country = null) => (country == "DE" ? net * 2 : net) + (country ?? "CZ");
    private static string Join(string sep, params string[] parts) => string.Join(sep, parts);
    private static string JoinObj(params object[] parts) => string.Join("|", parts.Select(p => p.GetType().Name));

    [Theory, MemberData(nameof(Modes))]
    public void OptionalParametersGiveOneRegistrationPerArity(ExtensionInvokerMode mode)
    {
        var set = Set(mode, b => b
            .Function(Ns, "vat", Vat)
            .Function(Ns, "lam", (long a, long b = 10, long c = 100) => a + b + c)
            .Function(Ns, "opt-struct", (long a, DateOnly d = default) => d == default ? a : -a));
        Assert.Equal("100CZ", Str(set, "a:vat(100)"));
        Assert.Equal("200DE", Str(set, "a:vat(100, 'DE')"));
        Assert.Equal("111", Str(set, "a:lam(1)"));
        Assert.Equal("102", Str(set, "a:lam(1, 1)"));
        Assert.Equal("6", Str(set, "a:lam(1, 2, 3)"));
        Assert.Equal("5", Str(set, "a:opt-struct(5)"));
        Assert.Equal("-5", Str(set, "a:opt-struct(5, xs:date('2020-01-01'))"));
        var d = set.Functions.Single(f => f.LocalName == "vat");
        Assert.Equal((1, 2), (d.MinArity, d.MaxArity));
        Assert.Equal(["xs:decimal", "xs:string?"], d.ParameterTypes);
        var lib = Ctx(set).Functions;
        Assert.True(lib.TryGet(new QName(Ns, "vat"), 1, out _));
        Assert.True(lib.TryGet(new QName(Ns, "vat"), 2, out _));
        Assert.False(lib.TryGet(new QName(Ns, "vat"), 0, out _));
        Assert.False(lib.TryGet(new QName(Ns, "vat"), 3, out _));
        Assert.True(lib.TryGetSignature(new QName(Ns, "vat"), 1, out var s1));
        Assert.True(lib.TryGetSignature(new QName(Ns, "vat"), 2, out var s2));
        Assert.Single(s1.ParamTypes);
        Assert.Equal(2, s2.ParamTypes.Length);
        Assert.Equal("true", Str(set, "a:vat#1 instance of function(xs:decimal) as xs:string"));
        Assert.Equal("true", Str(set, "a:vat#2 instance of function(xs:decimal, xs:string?) as xs:string"));
        Assert.Equal("XPTY0004", Code(set, "a:vat#1('x')"));
        Assert.Contains("[arity 1..2]", set.Describe());
    }

    [Theory, MemberData(nameof(Modes))]
    public void ParamsParametersAreVariadic(ExtensionInvokerMode mode)
    {
        var set = Set(mode, b => b
            .MaxVariadicArity(4)
            .Function(Ns, "join", Join)
            .Function(Ns, "kinds", JoinObj)
            .Function(Ns, "sum-all", (params long[] v) => v.Sum()));
        Assert.Equal("", Str(set, "a:join('-')"));
        Assert.Equal("a", Str(set, "a:join('-', 'a')"));
        Assert.Equal("a-b-c", Str(set, "a:join('-', 'a', 'b', 'c')"));
        Assert.Equal("a-b-c-d-e-f-g-h", Str(set, "a:join('-', 'a', 'b', 'c', 'd', 'e', 'f', 'g', 'h')"));     // beyond the typed bound
        Assert.Equal("XPTY0004", Code(set, "a:join('-', 'a', 1)"));
        Assert.Equal("XPTY0004", Code(set, "a:join('-', ('a', 'b'))"));                                 // each argument is exactly one item
        Assert.Equal("String|Int64", Str(set, "a:kinds('s', 1)"));
        Assert.Equal("6", Str(set, "a:sum-all(1, 2, 3)"));
        Assert.Equal("0", Str(set, "a:sum-all()"));
        var d = set.Functions.Single(f => f.LocalName == "join");
        Assert.Equal((1, -1), (d.MinArity, d.MaxArity));
        Assert.Equal(["xs:string", "xs:string..."], d.ParameterTypes);
        var lib = Ctx(set).Functions;
        Assert.False(lib.TryGet(new QName(Ns, "join"), 0, out _));
        Assert.True(lib.TryGet(new QName(Ns, "join"), 12, out _));
        for (int arity = 1; arity <= 5; arity++) Assert.True(lib.TryGetSignature(new QName(Ns, "join"), arity, out var sg) && sg.ParamTypes.Length == arity, "arity " + arity);
        Assert.False(lib.TryGetSignature(new QName(Ns, "join"), 6, out _));                              // untyped past the bound
        Assert.Equal("true", Str(set, "a:join#3 instance of function(xs:string, xs:string, xs:string) as xs:string"));
        Assert.Equal("a-b", Str(set, "a:join#3('-', 'a', 'b')"));
    }

    [Fact]
    public void OptionalAndParamsRulesAreChecked()
    {
        var b = new ExtensionFunctionSetBuilder();
        Assert.Equal(ExtensionErrorCodes.Duplicate, Reject(() => b.Function(Ns, "j", Join).Function(Ns, "j", (string s, string t) => s)));   // overlaps the variadic range
        var b2 = new ExtensionFunctionSetBuilder().Function(Ns, "v", Vat);
        Assert.Equal(ExtensionErrorCodes.Duplicate, Reject(() => b2.Function(Ns, "v", (decimal n, string s) => s)));
        b2.Function(Ns, "v", (decimal n, string s, string t) => s);                                       // another arity is fine
        Assert.Equal(ExtensionErrorCodes.InvalidRegistration, Reject(() => b.Function(Ns, "mix", (string a = "x", params string[] rest) => a)));
    }

    // ------------------------------------------------------------------ [XPathType]

    [Fact]
    public void XPathTypeOverridesAreValidated()
    {
        var b = new ExtensionFunctionSetBuilder();
        Assert.Equal(ExtensionErrorCodes.UnsupportedType, Reject(() => b.Function(Ns, "t", ([XPathType("xs:integer")] string s) => s)));       // a string cannot hold xs:integer
        Assert.Equal(ExtensionErrorCodes.UnsupportedType, Reject(() => b.Function(Ns, "t", ([XPathType("xs:nosuchtype")] string s) => s)));
        Assert.Equal(ExtensionErrorCodes.UnsupportedType, Reject(() => b.Function(Ns, "t", ([XPathType("acme:money")] IItem s) => s)));
        Assert.Equal(ExtensionErrorCodes.UnsupportedType, Reject(() => b.Function(Ns, "t", ([XPathType("xs:string")] INode s) => s)));
        Assert.Equal(ExtensionErrorCodes.UnsupportedType, Reject(() => b.Function(Ns, "t", ([XPathType("map(*)")] XdmArray s) => s)));
        Assert.Equal(ExtensionErrorCodes.UnsupportedType, Reject(() => b.Function(Ns, "t", ([XPathType("not a type (")] string s) => s)));
        Assert.Equal(ExtensionErrorCodes.UnsupportedType, Reject(() => b.Function(Ns, "t", (XdmSequence s) => s, o => o.Returns("map(xs:string, xs:nosuch)*"))));
        Assert.Equal(ExtensionErrorCodes.InvalidRegistration, Reject(() => b.Function(Ns, "t", [return: XPathType("xs:string")] () => { })));
        Assert.Equal(ExtensionErrorCodes.UnsupportedType, Reject(() => b.Function(Ns, "t", ([XPathType("xs:long")] long s) => s)));          // numerics accept their natural type only
    }

    [Theory, MemberData(nameof(Modes))]
    public void XPathTypeOnRawParametersAndResultsIsEnforced(ExtensionInvokerMode mode)
    {
        var set = Set(mode, b => b
            .Function(Ns, "ints", ([XPathType("xs:integer*")] ISequence s) => s.Count)
            .Function(Ns, "doubles", ([XPathType("xs:double*")] XdmSequence s) => s.Count == 0 ? 0d : ((XsDouble)s[0]).Value)
            .Function(Ns, "elems", ([XPathType("element()+")] ISequence s) => s.Count)
            .Function(Ns, "res", (XdmSequence s) => s, o => o.Returns("xs:integer*"))
            .Function(Ns, "res-attr", [return: XPathType("xs:integer*")] (XdmSequence s) => s));
        Assert.Equal("2", Str(set, "a:ints((1, 2))"));
        Assert.Equal("XPTY0004", Code(set, "a:ints(('a'))"));
        Assert.Equal("3", Str(set, "a:doubles((3, 4))"));                       // promoted by the declared type
        Assert.Equal("3", Str(set, "a:elems(/r/*)"));
        Assert.Equal("XPTY0004", Code(set, "a:elems(())"));
        Assert.Equal("XPTY0004", Code(set, "a:res('x')"));
        Assert.Equal("XPTY0004", Code(set, "a:res-attr('x')"));
        Assert.Equal("1 2", Str(set, "a:res((1, 2))"));
    }

    // ------------------------------------------------------------------ host mappers

    private sealed record Customer(string Name, int Age);
    private enum Level { Low, High }

    private sealed class CustomerMapper : ExtensionTypeMapper<Customer>
    {
        public override string XdmItemType => "map(xs:string, item()*)";
        public override IItem ToItem(Customer c) => XdmMap.Empty.Put(XsString.Of("name"), XsString.Of(c.Name)).Put(XsString.Of("age"), XsInteger.Of(c.Age));
        public override Customer FromItem(IItem item)
        {
            var m = (XdmMap)item;
            return new Customer(m.Get(XsString.Of("name"))[0].StringValue, (int)((XsInteger)m.Get(XsString.Of("age"))[0]).Value);
        }
    }

    private sealed class LevelMapper : ExtensionTypeMapper<Level>
    {
        public override string XdmItemType => "xs:string";
        public override IItem ToItem(Level value) => XsString.Of(value.ToString().ToLowerInvariant());
        public override Level FromItem(IItem item) => item.StringValue == "high" ? Level.High : item.StringValue == "low" ? Level.Low : throw new ArgumentException("no such level");
    }

    private static ExtensionFunctionSet MapperSet(ExtensionInvokerMode mode) => Set(mode, b => b
        .AddTypeMapper(new CustomerMapper())
        .AddTypeMapper(new LevelMapper())
        .Function(Ns, "name", (Customer c) => c.Name)
        .Function(Ns, "older", (Customer c) => c with { Age = c.Age + 1 })
        .Function(Ns, "opt", (Customer? c) => c?.Name ?? "none")
        .Function(Ns, "all", (Customer[] c) => c.Length)
        .Function(Ns, "make", (string n, int a) => new[] { new Customer(n, a), new Customer(n + "2", a + 1) })
        .Function(Ns, "lvl", (Level l) => l == Level.High ? 1 : 0)
        .Function(Ns, "lvl-r", (Level l) => l)
        .Function(Ns, "lvl-n", (Level? l) => l.HasValue));

    [Theory, MemberData(nameof(Modes))]
    public void HostMappersMapPocosRecordsAndEnums(ExtensionInvokerMode mode)
    {
        var set = MapperSet(mode);
        Assert.Equal("Ann", Str(set, "a:name(map { 'name': 'Ann', 'age': 30 })"));
        Assert.Equal("31", Str(set, "a:older(map { 'name': 'Ann', 'age': 30 })?age"));
        Assert.Equal("none Ann", Str(set, "(a:opt(()), a:opt(map { 'name': 'Ann', 'age': 1 }))"));
        Assert.Equal("2", Str(set, "a:all((map { 'name': 'A', 'age': 1 }, map { 'name': 'B', 'age': 2 }))"));
        Assert.Equal("x 5 x2 6", Str(set, "a:make('x', 5) ! (?name, ?age)"));
        Assert.Equal("1 0", Str(set, "(a:lvl('high'), a:lvl('low'))"));
        Assert.Equal("high", Str(set, "a:lvl-r('high')"));
        Assert.Equal("XPTY0004", Code(set, "a:lvl(1)"));                         // the declared item type is enforced before the mapper runs
        Assert.Equal("XPTY0004", Code(set, "a:name('x')"));
        Assert.Equal("map(xs:string, item()*)", set.Functions.Single(f => f.LocalName == "name").ParameterTypes![0]);
        Assert.Equal("true", Str(set, "a:name#1 instance of function(map(xs:string, item()*)) as xs:string"));
    }

    [Fact]
    public void HostMapperMustBeRegisteredBeforeTheFunctionsThatUseIt()
    {
        var b = new ExtensionFunctionSetBuilder();
        Assert.Equal(ExtensionErrorCodes.UnsupportedType, Reject(() => b.Function(Ns, "n", (Customer c) => c.Name)));
        b.AddTypeMapper(new CustomerMapper());
        b.Function(Ns, "n", (Customer c) => c.Name);
        Assert.Equal(ExtensionErrorCodes.Duplicate, Reject(() => b.AddTypeMapper(new CustomerMapper())));
        Assert.Throws<ArgumentNullException>(() => b.AddTypeMapper<Level>(null!));
        // a mapper with an unknown item type is refused when it is registered
        Assert.Equal(ExtensionErrorCodes.UnsupportedType, Reject(() => new ExtensionFunctionSetBuilder().AddTypeMapper(new BadMapper())));
    }

    private sealed class BadMapper : ExtensionTypeMapper<Level>
    {
        public override string XdmItemType => "acme:money";
        public override IItem ToItem(Level value) => XsString.Empty;
        public override Level FromItem(IItem item) => Level.Low;
    }

    [Theory, MemberData(nameof(Modes))]
    public void MapperExceptionsAreHostFailures(ExtensionInvokerMode mode)
    {
        var set = MapperSet(mode);
        var e = Assert.Throws<XPathDynamicException>(() => Run(set, "a:lvl('unknown')"));
        Assert.Equal("XEXT0001", e.ErrorCode);
        Assert.IsType<ArgumentException>(e.InnerException);
    }

    // ------------------------------------------------------------------ exception wrapping

    [Theory, MemberData(nameof(Modes))]
    public void ExceptionsInsideConversionAndEnumerationAreWrapped(ExtensionInvokerMode mode)
    {
        var set = Set(mode, b => b
            .Function(Ns, "lazy", (long n) => Lazy(n))
            .Function(Ns, "throws", () => (long)Convert.ToInt32("x")));
        Assert.Equal("1 2", Str(set, "a:lazy(2)"));
        var e = Assert.Throws<XPathDynamicException>(() => Run(set, "a:lazy(5)"));            // throws after two items, partial output is discarded
        Assert.Equal("XEXT0001", e.ErrorCode);
        Assert.IsType<InvalidOperationException>(e.InnerException);
        Assert.Equal("XEXT0001", Code(set, "a:throws()"));
        Assert.IsAssignableFrom<XPathErrorException>(e);                        // so xsl:try and XQuery try/catch can catch it
    }

    private static IEnumerable<long> Lazy(long n)
    {
        for (long i = 1; i <= n; i++)
        {
            if (i == 3) throw new InvalidOperationException("midway");
            yield return i;
        }
    }

    [Fact]
    public void TaskReturningMethodsAreRejected()
    {
        var b = new ExtensionFunctionSetBuilder();
        Assert.Equal(ExtensionErrorCodes.AsyncNotSupported, Reject(() => b.Function(Ns, "t", async () => { await Task.Yield(); return "x"; })));
        Assert.Equal(ExtensionErrorCodes.AsyncNotSupported, Reject(() => b.Function(Ns, "t", () => new ValueTask<string>("x"))));
    }

    // ------------------------------------------------------------------ allocation and the default path

    private static XPathFunction Fn(ExtensionFunctionSet set, string name, int arity)
    {
        Assert.True(Ctx(set).Functions.TryGet(new QName(Ns, name), arity, out var f));
        return f;
    }

    private static long Alloc(XPathFunction f, DynamicContext c, ISequence[] args)
    {
        for (int i = 0; i < 100; i++) f(c, args);               // warm up: compile the invoker, tier up
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++) f(c, args);
        return (GC.GetAllocatedBytesForCurrentThread() - before) / 1000;
    }

    [Fact]
    public void ScalarFastPathsAllocateNothingBeyondTheResultItem()
    {
        var set = Set(ExtensionInvokerMode.Compiled, b => b
            .Function(Ns, "len", (string s) => s.Length)                         // small integers are cached items
            .Function(Ns, "is-empty", (string s) => s.Length == 0)               // XsBoolean singletons
            .Function(Ns, "twice", (double d) => d * 2)                          // one XsDouble
            .Function(Ns, "up", (string s) => s.ToUpperInvariant())              // one string and one XsString
            .Function(Ns, "add", (long a, long b2) => a + b2)
            .Function(Ns, "opt", string? (string? s) => s)
            .Function(Ns, "vat", (decimal n, long k = 2) => n * k));
        set.Warmup();
        var c = new DynamicContext();
        var str = new ISequence[] { XsString.Of("abc") };
        Assert.Equal(0, Alloc(Fn(set, "len", 1), c, str));
        Assert.Equal(0, Alloc(Fn(set, "is-empty", 1), c, str));
        Assert.Equal(0, Alloc(Fn(set, "add", 2), c, [XsInteger.Of(1), XsInteger.Of(2)]));
        Assert.Equal(0, Alloc(Fn(set, "opt", 1), c, [Seq.Empty]));
        Assert.InRange(Alloc(Fn(set, "opt", 1), c, str), 1, 32);                 // only the XsString wrapper of the returned string
        Assert.InRange(Alloc(Fn(set, "twice", 1), c, [XsDouble.Of(1.5)]), 1, 32);   // exactly the XsDouble result
        Assert.InRange(Alloc(Fn(set, "up", 1), c, str), 1, 128);
        Assert.InRange(Alloc(Fn(set, "vat", 2), c, [XsDecimal.Of(2m), XsInteger.Of(3)]), 1, 64);
    }

    [Fact]
    public void NothingOfTheMapperRunsWithoutExtensionFunctions()
    {
        // The default path never creates a set, a mapper registry or a plan: the standard libraries are returned unchanged.
        var ctx = StaticContext.CreateBuilder().LanguageVersion(XPathLanguageVersion.XPath31).Build();
        Assert.Same(FunctionLibrary.Default31, ctx.Functions);
        Assert.Empty(ctx.ExtensionFunctions);
        Assert.Equal("3", string.Join("", XPathExpression.Compile("1 + 2", ctx).Evaluate((IItem?)null).Select(i => i.StringValue)));
    }

    [Fact]
    public void CompiledInvokersAreLazyAndWarmupBuildsThemAll()
    {
        int created = 0;
        var set = Set(ExtensionInvokerMode.Compiled, b => b.Function(Ns, "f", (string s) => { created++; return s; }));
        Assert.Equal(0, created);                                              // building the set runs no host code and compiles nothing observable
        set.Warmup();
        Assert.Equal(0, created);                                              // warm-up compiles, it does not call
        Assert.Equal("x", Str(set, "a:f('x')"));
        Assert.Equal(1, created);
    }
}
