using Xslt.XPath.Xdm;
using Xslt.XPath;

namespace Xslt.XQuery.Tests;

/// <summary>Shared function sets and JSON (json-doc encodings and characters, format-time places, distinct-values of QNames, decimal formats and base URIs per module).</summary>
public class SharedFunctionSetAndJsonTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "xq9c-" + Guid.NewGuid().ToString("N"));

    public SharedFunctionSetAndJsonTests() => Directory.CreateDirectory(_root);

    public void Dispose() { try { Directory.Delete(_root, true); } catch (IOException) { } }

    private static string Run(string query, XQueryCompiler? compiler = null)
    {
        var r = (compiler ?? new XQueryCompiler()).Compile(query).Evaluate(new XQueryContext { Security = Xslt.XPath.Security.SecurityPolicy.Permissive });   // SEC10b: the files are in a temp directory, outside the default roots
        return string.Join(" ", Enumerable.Range(0, r.Count).Select(i => r[i].StringValue));
    }

    private static string ErrorOf(string query, XQueryCompiler? compiler = null)
    {
        try { Run(query, compiler); return "no error"; }
        catch (XPathDynamicException e) { return e.ErrorCode; }
    }

    private string JsonFile(byte[] bytes)
    {
        string path = Path.Combine(_root, Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllBytes(path, bytes);
        return new Uri(path).AbsoluteUri;
    }

    [Fact]
    public void JsonDocWithBytesThatAreNotUtf8IsFOUT1200()
    {
        string uri = JsonFile([(byte)'[', (byte)'"', 0xE9, (byte)'"', (byte)']']);
        Assert.Equal("FOUT1200", ErrorOf($"json-doc('{uri}')"));
    }

    [Theory]
    [InlineData(new byte[] { (byte)'[', 0x0C, (byte)']' })]                                  // form feed is not JSON whitespace
    [InlineData(new byte[] { (byte)'[', (byte)'"', 0x01, (byte)'"', (byte)']' })]             // unescaped control character
    [InlineData(new byte[] { (byte)'[', (byte)'1', 0x00, (byte)']' })]                        // NUL outside a string
    public void JsonDocControlCharactersAreFOJS0001NotAnEncodingError(byte[] json) => Assert.Equal("FOJS0001", ErrorOf($"json-doc('{JsonFile(json)}')"));

    [Fact]
    public void JsonDocAcceptsCharactersThatAreNotValidInXml()
    {
        string uri = JsonFile([(byte)'[', (byte)'"', 0xEF, 0xBF, 0xBF, (byte)'"', (byte)']']);   // U+FFFF inside a string
        Assert.Equal("1", Run($"array:size(json-doc('{uri}'))"));
    }

    [Fact]
    public void FormatTimeWithAPlaceUsesAWinterReferenceDate()
    {
        Assert.Equal("17:00 EST", Run("format-time(xs:time('12:00:00-10:00'), '[H00]:[m00] [ZN]', (), (), 'America/New_York')"));
        Assert.Equal("01:30 EST", Run("format-time(xs:time('12:00:00+05:30'), '[H00]:[m00] [ZN]', (), (), 'America/New_York')"));
    }

    [Fact]
    public void FormatDateTimeWithACountryNamesTheCommonZones()
    {
        Assert.Equal("GMT IST", Run("format-dateTime(xs:dateTime('2018-01-01T12:00:00Z'), '[ZN]', (), (), 'us'), format-dateTime(xs:dateTime('2018-01-01T12:00:00+05:30'), '[ZN]', (), (), 'us')"));
        Assert.Equal("+13:00", Run("format-dateTime(xs:dateTime('2018-01-01T12:00:00+13:00'), '[ZN]', (), (), 'us')"));
    }

    [Fact]
    public void DistinctValuesTreatsQNamesWithDifferentPrefixesAsEqual() =>
        Assert.Equal("1", Run("count(distinct-values((fn:QName('http://e', 'person'), fn:QName('http://e', 'ht:person'))))"));

    [Fact]
    public void DecimalFormatsApplyOnlyWithinTheirOwnModule()
    {
        var r = new InMemoryModuleResolver().Add("urn:m", "module namespace m = 'urn:m'; declare decimal-format df001 grouping-separator=\"'\"; declare function m:do() { format-number(123456.789, \"#'###'###.###\", 'df001') };");
        var c = new XQueryCompiler { ModuleResolver = r };
        Assert.Equal("123!456.789-123'456.789", Run("import module namespace m = 'urn:m'; declare decimal-format df001 grouping-separator='!'; format-number(123456.789, '#!###!###.###', 'df001') || '-' || m:do()", c));
    }

    [Fact]
    public void FunctionItemOfAContextDependentFunctionKeepsTheBaseUriOfItsModule()
    {
        var r = new InMemoryModuleResolver().Add("urn:lib", "module namespace lib = 'urn:lib'; declare base-uri 'http://lib/'; declare function lib:getfun() { fn:static-base-uri#0 }; declare function lib:getfun3() { <lib/>/fn:function-lookup#2 };");
        var c = new XQueryCompiler { ModuleResolver = r };
        Assert.Equal("http://lib/ http://main/ http://main/",
            Run("declare base-uri 'http://main/'; import module namespace lib = 'urn:lib'; lib:getfun()(), fn:static-base-uri#0(), fn:static-base-uri()", c));
        Assert.Equal("http://lib/ http://main/", Run("declare base-uri 'http://main/'; import module namespace lib = 'urn:lib'; lib:getfun3()(xs:QName('fn:static-base-uri'), 0)(), function-lookup(xs:QName('fn:static-base-uri'), 0)()", c));
    }
}
