using Xslt.XPath.Xdm;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Security;
using Xslt.XPath;

namespace Xslt.Transform.Tests.Security.Hostile;

/// <summary>
/// Regression tests of brief steps 4d and 4e and red-team findings RT-09 to RT-12 (docs/security-decision-brief.md section 5, docs/security-redteam.md):
/// R2 (one output counter per run), RT-10 (character map), RT-11, RT-09, RT-12, S3, S5. Each has a Permissive (unchanged) counterpart.
/// </summary>
[Collection("Timing")]
public sealed class RedTeamStep4Tests
{
    private static SecurityPolicy WithOutputLimit(long max) => H.Limited(l => l with { MaxOutputCharacters = max });

    // ================================================================ R2: one counter per run

    private static string TwoDocuments(int each) =>
        H.Sheet($"<xsl:result-document href=\"a.xml\"><a><xsl:value-of select=\"string-join((1 to {each}) ! 'x')\"/></a></xsl:result-document>"
              + $"<xsl:result-document href=\"b.xml\"><b><xsl:value-of select=\"string-join((1 to {each}) ! 'x')\"/></b></xsl:result-document><p/>");

    [Fact]
    public void R2_TwoResultDocuments_ShareOneCounter()
    {
        var got = new List<string>();
        void Setup(XsltTransformation t) => t.ResultDocumentHandler = (uri, _) => got.Add(uri.AbsoluteUri);
        // each document alone (about 600 characters) fits into 1000; together they do not
        Assert.Equal("XSEC0002", H.Code(TwoDocuments(600), WithOutputLimit(1000), setup: Setup));
        Assert.Single(got);   // the first one was delivered, the second one ended the run
        got.Clear();
        Assert.Equal("ok", H.Code(TwoDocuments(600), WithOutputLimit(5000), setup: Setup));
        Assert.Equal(2, got.Count);
    }

    [Fact]
    public void R2_ResultDocumentAndPrincipalResult_ShareOneCounter()
    {
        string xsl = H.Sheet("<xsl:result-document href=\"a.xml\"><a><xsl:value-of select=\"string-join((1 to 600) ! 'x')\"/></a></xsl:result-document><p><xsl:value-of select=\"string-join((1 to 600) ! 'y')\"/></p>");
        void Setup(XsltTransformation t) => t.ResultDocumentHandler = (_, _) => { };
        Assert.Equal("XSEC0002", H.Code(xsl, WithOutputLimit(1000), setup: Setup));
        Assert.Equal("ok", H.Code(xsl, WithOutputLimit(5000), setup: Setup));
    }

    [Fact]
    public void R2_Permissive_NoCounter_Unchanged()
    {
        var got = new List<string>();
        Assert.Equal("ok", H.Code(TwoDocuments(20_000), SecurityPolicy.Permissive, setup: t => t.ResultDocumentHandler = (uri, _) => got.Add(uri.AbsoluteUri)));
        Assert.Equal(2, got.Count);
    }

    // ================================================================ RT-10: character map

    private const string MapDecl = "<xsl:character-map name=\"m\"><xsl:output-character character=\"x\" string=\"{0}\"/></xsl:character-map><xsl:output use-character-maps=\"m\"/>";

    private static string MapSheet(string replacement, int count = 900) =>
        H.Sheet($"<out><xsl:value-of select=\"string-join((1 to {count}) ! 'x')\"/></out>", string.Format(MapDecl, replacement));

    [Fact]
    public void RT10_CharacterMap_CannotMultiplyPastTheLimit()
    {
        string big = H.Rep("A", 1000);
        Assert.Equal("XSEC0002", H.Code(MapSheet(big), WithOutputLimit(5000)));
        // in an attribute value too
        string attr = H.Sheet("<out a=\"{string-join((1 to 900) ! 'x')}\"/>", string.Format(MapDecl, big));
        Assert.Equal("XSEC0002", H.Code(attr, WithOutputLimit(5000)));
    }

    [Fact]
    public void RT10_CharacterMap_WithinTheLimit_Works()
    {
        Assert.Contains(H.Rep("AB", 100) + "</out>", H.Out(MapSheet("AB", 100), WithOutputLimit(5000)));
    }

    [Fact]
    public void RT10_CharacterMap_NonBmpKeyIsCountedOnce()
    {
        string xsl = H.Sheet("<out><xsl:value-of select=\"string-join((1 to 100) ! '&#x1F600;')\"/></out>", "<xsl:character-map name=\"m\"><xsl:output-character character=\"&#x1F600;\" string=\"" + H.Rep("A", 100) + "\"/></xsl:character-map><xsl:output use-character-maps=\"m\"/>");
        Assert.Equal("XSEC0002", H.Code(xsl, WithOutputLimit(5000)));
        Assert.Equal("ok", H.Code(xsl, WithOutputLimit(50_000)));
    }

    [Fact]
    public void RT10_Permissive_Unchanged()
    {
        string text = H.Out(MapSheet(H.Rep("A", 1000)), SecurityPolicy.Permissive);
        Assert.True(text.Length > 900_000);
    }

    // ================================================================ RT-09: schema pattern facets

    private static string PatternSheet(string pattern) =>
        "<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"" + H.Xsl + "\" xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" xmlns:m=\"urn:m\" exclude-result-prefixes=\"m xs\">"
        + "<xsl:import-schema namespace=\"urn:m\"><xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" targetNamespace=\"urn:m\"><xs:simpleType name=\"t\"><xs:restriction base=\"xs:string\"><xs:pattern value=\"" + pattern + "\"/></xs:restriction></xs:simpleType></xs:schema></xsl:import-schema>"
        + "<xsl:template match=\"/\"><r><xsl:value-of select=\"'" + new string('a', 60) + "c' castable as m:t\"/></r></xsl:template></xsl:stylesheet>";

    private static string RunSchema(string xsl, SecurityPolicy policy)
    {
        try
        {
            var options = new XsltCompilerOptions { SchemaAware = true, Security = SecurityPolicyBuilder.From(policy) };
            var t = T.Compile(xsl, options, "file:///test/main.xsl").CreateTransformation();
            t.InitialContextItem = Xslt.XPath.Xdm.Nodes.XdmTreeBuilder.Parse("<doc/>").Root;
            t.Security = SecurityPolicyBuilder.From(policy);
            return H.Serialize(t.Transform());
        }
        catch (XPathErrorException e) { return e.ErrorCode; }
    }

    [Fact]
    public void RT09_PatternFacet_HonoursTheRegexTimeout()
    {
        var policy = H.Limited(l => l with { RegexMatchTimeout = TimeSpan.FromMilliseconds(200) });
        var sw = System.Diagnostics.Stopwatch.StartNew();
        Assert.Equal("XSEC0006", RunSchema(PatternSheet("(a+)+b"), policy));
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(20), $"took {sw.Elapsed.TotalSeconds:F1}s");
    }

    [Fact]
    public void RT09_PatternFacet_FastPatternUnderTimeout_Works()
    {
        var policy = H.Limited(l => l with { RegexMatchTimeout = TimeSpan.FromMilliseconds(200) });
        Assert.Contains("false", RunSchema(PatternSheet("a+b"), policy));
        Assert.Contains("true", RunSchema(PatternSheet("a+c"), policy));
    }

    [Fact]
    public void RT09_Permissive_PatternFacetUnchanged()
    {
        // no timeout is set under Permissive: a harmless pattern gives the same answers as before
        Assert.Contains("false", RunSchema(PatternSheet("a+b"), SecurityPolicy.Permissive));
        Assert.Contains("true", RunSchema(PatternSheet("a+c"), SecurityPolicy.Permissive));
        var options = new Xslt.Schema.Loading.SchemaSecurityOptions();
        Assert.Null(options.RegexMatchTimeout);
        Assert.Null(Xslt.Schema.Loading.SchemaSecurityOptions.Permissive.RegexMatchTimeout);
    }

    [Fact]
    public void RT09_StandaloneSchemaCompiler_HonoursTheTimeout()
    {
        const string xsd = "<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" targetNamespace=\"urn:m\"><xs:simpleType name=\"t\"><xs:restriction base=\"xs:string\"><xs:pattern value=\"(a+)+b\"/></xs:restriction></xs:simpleType></xs:schema>";
        var compiler = new Xslt.Schema.Loading.XsdSchemaCompiler { Security = new Xslt.Schema.Loading.SchemaSecurityOptions { RegexMatchTimeout = TimeSpan.FromMilliseconds(200) } };
        compiler.UseFullChecking();
        compiler.Add(System.Xml.Linq.XElement.Parse(xsd), null);
        var set = compiler.Compile().GetSchemaOrThrow();
        Assert.True(set.TryGetType(new Xslt.XPath.Xdm.QName("urn:m", "t", "m"), out var type));
        var ex = Assert.ThrowsAny<XPathDynamicException>(() => ((Xslt.Schema.Components.XsdSimpleType)type).TryValidate(new string('a', 60) + "c", null, out _, out _));
        Assert.Equal("XSEC0006", ex.ErrorCode);
    }

    // ================================================================ S1: the values of Restricted

    [Fact]
    public void S1_RestrictedValues()
    {
        var l = SecurityPolicy.Restricted.Limits;
        Assert.Equal(100_000_000, l.MaxSteps);
        Assert.Equal(TimeSpan.FromMinutes(5), l.WallClockTimeout);
        Assert.Equal(100_000_000, l.MaxStringLength);
        Assert.Equal(10_000_000, l.MaxSequenceLength);
        // the other presets keep their limits unset
        foreach (var p in new[] { SecurityPolicy.Permissive, SecurityPolicy.Legacy })
        {
            Assert.Null(p.Limits.MaxSteps); Assert.Null(p.Limits.WallClockTimeout); Assert.Null(p.Limits.MaxStringLength); Assert.Null(p.Limits.MaxSequenceLength);
        }
    }

    [Fact]
    public void S1_Restricted_StopsTheRunawayShapes()
    {
        // a range above the sequence limit, a string above the string limit and a step loop are all refused by the preset alone
        Assert.Equal("XSEC0002", H.Code(H.Sheet("<xsl:value-of select=\"count(1 to 20000000)\"/>"), SecurityPolicy.Restricted));
        Assert.Equal("XSEC0002", H.Code(H.Sheet("<xsl:iterate select=\"1 to 1000000000\"><xsl:sequence select=\"1\"/></xsl:iterate>"), SecurityPolicy.Restricted));
        // quadratic doubling of a string: 2^30 characters would be reached in 30 steps
        Assert.Equal("XSEC0002", H.Code(H.Sheet("<xsl:value-of select=\"string-length(fold-left(1 to 40, 'x', function($a, $i) { $a || $a }))\"/>"), SecurityPolicy.Restricted));
        Assert.Equal("ok", H.Code(H.Sheet("<xsl:value-of select=\"count(1 to 1000000)\"/>"), SecurityPolicy.Restricted));
    }

    [Fact]
    public void S1_Restricted_IntegerProductCap()
    {
        var big = new Xslt.XPath.Xdm.XsBigInteger(System.Numerics.BigInteger.One << 2_000_000, Xslt.XPath.Xdm.XsType.Integer);   // about 602 000 digits
        var ok = new Xslt.XPath.Xdm.XsBigInteger(System.Numerics.BigInteger.One << 1_000_000, Xslt.XPath.Xdm.XsType.Integer);    // about 301 000 digits
        // 1.2 million digits of product: refused although below MaxStringLength (100 M), because printing such a number is a single uninterruptible step of a minute
        Assert.Equal("XSEC0002", Assert.Throws<SecurityPolicyException>(() => LimitChecks.IntegerProduct(big, big, 100_000_000)).ErrorCode);
        LimitChecks.IntegerProduct(ok, ok, 100_000_000);   // 600 000 digits: allowed
        // a host's smaller MaxStringLength still wins
        Assert.Throws<SecurityPolicyException>(() => LimitChecks.IntegerProduct(ok, ok, 500_000));
    }

    // ================================================================ S3: entity-cap errors stay catchable; the retry loop ends in the budget

    [Fact]
    public void S3_RetryingAHostileDocument_InsideTry_EndsInXSEC0003()
    {
        using var tree = new H.TempTree();
        var sb = new System.Text.StringBuilder("<?xml version=\"1.0\"?><!DOCTYPE lolz [<!ENTITY lol \"lollollollollollollollollollol\">");
        for (int i = 1; i <= 9; i++) sb.Append($"<!ENTITY lol{i} \"{string.Concat(Enumerable.Repeat($"&lol{(i == 1 ? "" : (i - 1).ToString())};", 10))}\">");
        tree.File("site/laughs.xml", sb.Append("]><lolz>&lol9;</lolz>").ToString());
        string main = H.TempTree.Uri(Path.Combine(tree.Root, "site", "main.xsl"));
        string retry = H.Sheet("<xsl:iterate select=\"1 to 100000\"><xsl:try><xsl:sequence select=\"doc('laughs.xml')\"/><xsl:catch>skipped</xsl:catch></xsl:try></xsl:iterate>");
        var policy = H.Limited(l => l with { MaxSteps = 40 });
        var sw = System.Diagnostics.Stopwatch.StartNew();
        // a single bad document is a catchable document error (the exception to "XSEC errors are not catchable")
        Assert.Equal("ok", H.Code(H.Sheet("<xsl:try><xsl:sequence select=\"doc('laughs.xml')\"/><xsl:catch>skipped</xsl:catch></xsl:try>"), policy, baseUri: main));
        var single = sw.Elapsed;
        Assert.True(single < TimeSpan.FromSeconds(2), $"one failed load took {single.TotalSeconds:F2}s");
        sw.Restart();
        Assert.Equal("XSEC0003", H.Code(retry, policy, baseUri: main));
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(60), $"took {sw.Elapsed.TotalSeconds:F1}s");
    }

    // ================================================================ S5: dynamic code sees public and final functions only

    [Fact]
    public void S5_EvaluateUnderRestrictedWithDynamic_SeesPublicAndFinalNotPrivate()
    {
        string fn(string visibility) => $"<xsl:function name=\"f:sq\" {visibility}><xsl:param name=\"x\"/><xsl:sequence select=\"$x * $x\"/></xsl:function>";
        string body = "<out><xsl:evaluate xpath=\"'f:sq(5)'\"/></out>";
        Assert.Contains("25", H.Out(H.Sheet(body, fn("visibility=\"public\"")), H.RestrictedWithDynamic));
        Assert.Contains("25", H.Out(H.Sheet(body, fn("visibility=\"final\"")), H.RestrictedWithDynamic));
        Assert.Equal("XTDE3160", H.Code(H.Sheet(body, fn("")), H.RestrictedWithDynamic));
        // off in Restricted: the spec-named, catchable error
        Assert.Equal("XTDE3175", H.Code(H.Sheet(body, fn("visibility=\"public\"")), SecurityPolicy.Restricted));
        // Permissive and Legacy: unchanged
        Assert.Contains("25", H.Out(H.Sheet(body, fn("visibility=\"public\"")), SecurityPolicy.Permissive));
    }

    // ================================================================ RT-12: redaction of directories with spaces

    [Theory]
    [InlineData(@"C:\data\my site dir", @"cannot retrieve 'file:///C:/data/my site dir/nested dir/none.txt'")]
    [InlineData(@"C:\data\my site dir", @"cannot retrieve 'file:///C:/data/my%20site%20dir/nested%20dir/none.txt'")]
    [InlineData(@"C:\data\my site dir", @"cannot retrieve 'C:\data\my site dir\nested dir\none.txt'")]
    [InlineData(@"C:\data\my site dir\", @"cannot retrieve 'C:/data/my site dir/nested dir/none.txt'")]
    [InlineData(@"C:\DATA\My Site Dir", @"cannot retrieve 'file:///c:/data/my site dir/nested dir/none.txt'")]
    public void RT12_RedactorHidesRootsInEverySpelling(string root, string text)
    {
        if (!OperatingSystem.IsWindows()) return;   // drive paths are Windows paths
        string redacted = PathRedactor.Redact(text, [root]);
        Assert.DoesNotContain("site", redacted, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("data", redacted, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("[redacted]/nested", redacted);
    }

    [Fact]
    public void RT12_RedactorWithoutRoots_IsAsBefore()
    {
        Assert.Equal("a [redacted]/x.xml b", PathRedactor.Redact("a file:///C:/dir/x.xml b"));
        Assert.Equal("nothing here", PathRedactor.Redact("nothing here"));
    }

    [Fact]
    public void RT12_ErrorsInADirectoryWithSpaces_NameNoHostPath()
    {
        using var tree = new H.TempTree();
        tree.File("my site dir/nested dir/keep.txt", "x");
        string main = H.TempTree.Uri(Path.Combine(tree.Root, "my site dir", "main.xsl"));
        string unparsed = Message(H.Sheet("<xsl:value-of select=\"unparsed-text('nested%20dir/none.txt')\"/>"), SecurityPolicy.Restricted, main);
        string include = Message("<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"" + H.Xsl + "\"><xsl:include href=\"nested%20dir/none.xsl\"/></xsl:stylesheet>", SecurityPolicy.Restricted, main);
        foreach (var m in new[] { unparsed, include })
        {
            Assert.DoesNotContain("my site dir", m, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("my%20site%20dir", m, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(Path.GetFileName(tree.Root), m, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("[redacted]", m);
        }
        // not redacted without the switch (Permissive keeps the path, as documented)
        Assert.Contains("my site dir", Message(H.Sheet("<xsl:value-of select=\"unparsed-text('nested%20dir/none.txt')\"/>"), SecurityPolicy.Permissive, main), StringComparison.OrdinalIgnoreCase);
    }

    private static string Message(string xsl, SecurityPolicy policy, string baseUri)
    {
        try { H.Out(xsl, policy, baseUri: baseUri); return "NO ERROR"; }
        catch (XPathErrorException e) { return e.ErrorCode + ": " + e.Message; }
    }

    // ================================================================ RT-11: parse-xml-fragment

    private const string Fragment = "count(parse-xml-fragment(string-join((1 to 5000) ! '&lt;a/&gt;'))//*)";

    [Fact]
    public void RT11_ParseXmlFragment_HonoursMaxNodes()
    {
        string xsl = H.Sheet($"<xsl:value-of select=\"{Fragment}\"/>");
        var small = H.Limited(l => l with { MaxNodes = 100 });
        Assert.Equal("XSEC0002", H.Code(xsl, small));
        Assert.Equal("XSEC0002", H.TryCode($"<xsl:value-of select=\"{Fragment}\"/>", small));   // not catchable
        Assert.Equal("XSEC0002", H.Code(H.Sheet("<xsl:value-of select=\"count(parse-xml(concat('&lt;r&gt;', string-join((1 to 5000) ! '&lt;a/&gt;'), '&lt;/r&gt;'))//*)\"/>"), small));   // as parse-xml
        Assert.EndsWith("5000", H.Out(xsl, H.Limited(l => l with { MaxNodes = 10_000 })));
    }

    [Fact]
    public void RT11_ParseXmlFragment_HonoursMaxStringLength()
    {
        string xsl = H.Sheet("<xsl:value-of select=\"count(parse-xml-fragment(string-join((1 to 5) ! '&lt;a&gt;text&lt;/a&gt;'))//*)\"/>");
        Assert.Equal("XSEC0002", H.Code(xsl, H.Limited(l => l with { MaxStringLength = 20 })));
        Assert.Equal("ok", H.Code(xsl, H.Limited(l => l with { MaxStringLength = 200 })));
    }

    [Fact]
    public void RT11_Permissive_Unchanged()
    {
        string xsl = H.Sheet($"<xsl:value-of select=\"{Fragment}\"/>");
        Assert.EndsWith("5000", H.Out(xsl, SecurityPolicy.Permissive));
        Assert.EndsWith("5000", H.Out(xsl, SecurityPolicy.Legacy));
    }
}
