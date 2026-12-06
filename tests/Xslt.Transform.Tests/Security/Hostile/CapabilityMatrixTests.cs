using System.Text.RegularExpressions;
using Xslt.XPath.Xdm;
using Xslt.XPath;

namespace Xslt.Transform.Tests.Security.Hostile;

/// <summary>
/// The Restricted-versus-Permissive matrix: one test per capability row of docs/security-analysis.md section 2 (row 30, caller-supplied base URIs, was added after the solution review), asserting the documented behaviour of the shipped presets
/// (and of Legacy/no policy where the document says it differs). <see cref="EveryRowOfTheDocumentIsCovered"/> reads the document and fails when a row has no test.
/// </summary>
public sealed class CapabilityMatrixTests : IDisposable
{
    private readonly H.TempTree _tree = new();
    private readonly string _site, _outside;
    private static readonly SecurityPolicy Restricted = SecurityPolicy.Restricted;
    private static readonly SecurityPolicy Permissive = SecurityPolicy.Permissive;

    public CapabilityMatrixTests()
    {
        _site = _tree.Dir("site");
        _outside = _tree.Dir("outside");
        _tree.File("site/in.xml", "<d>in</d>");
        _tree.File("site/in.txt", "in text");
        _tree.File("site/in.json", "{\"k\":\"in\"}");
        _tree.File("outside/out.xml", "<d>out</d>");
        _tree.File("outside/out.txt", "out text");
        _tree.File("outside/out.json", "{\"k\":\"out\"}");
        _tree.File("outside/inc.xsl", $"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{H.Xsl}\"><xsl:variable name=\"v\" select=\"'included'\"/></xsl:stylesheet>");
        _tree.File("outside/params.xml", "<serialization-parameters xmlns=\"http://www.w3.org/2010/xslt-xquery-serialization\"><indent value=\"yes\"/></serialization-parameters>");
    }

    public void Dispose() => _tree.Dispose();

    private string Main => H.TempTree.Uri(Path.Combine(_site, "main.xsl"));
    private string In(string f) => H.TempTree.Uri(Path.Combine(_site, f));
    private string Out(string f) => H.TempTree.Uri(Path.Combine(_outside, f));

    private string Run(string body, SecurityPolicy policy, string decls = "", Action<XsltTransformation>? setup = null, string xml = "<doc/>")
    {
        try { return H.Out(H.Sheet(body, decls), policy, xml, setup, Main); }
        catch (XPathErrorException e) { return e.ErrorCode; }
    }

    private string Val(string select, SecurityPolicy policy, string decls = "", Action<XsltTransformation>? setup = null) =>
        Run($"<xsl:value-of select=\"{select}\"/>", policy, decls, setup);

    // ---------------------------------------------------------------- 1 to 5: documents, unparsed-text, json-doc, collection

    [Fact]
    public void Row01_Document_Doc_DocAvailable()
    {
        foreach (var fn in new[] { "doc", "document" })
        {
            Assert.Equal("in", Val($"{fn}('{In("in.xml")}')", Restricted));
            Assert.Equal("XSEC0001", Val($"{fn}('{Out("out.xml")}')", Restricted));
            Assert.Equal("out", Val($"{fn}('{Out("out.xml")}')", Permissive));
        }
        Assert.Equal("XSEC0001", Val("doc('http://127.0.0.1:9/x')", Permissive));   // the network is off in every preset
    }

    [Fact]
    public void Row02_FnDoc_XPathOnly_FollowsTheContextPolicy_AndLegacyHostsStillReadAnything()
    {
        string Eval(SecurityPolicy? policy, string uri)
        {
            var sc = StaticContext.CreateBuilder().LanguageVersion(XPathLanguageVersion.XPath31).BaseUri(In("q.xq")).Build();
            var ctx = new DynamicContext((IItem?)null) { Static = sc };
            if (policy != null) ctx.Security = policy;
            try { var r = XPathExpression.Compile($"string(doc('{uri}'))", sc).Evaluate(ctx); return string.Join("", Enumerable.Range(0, r.Count).Select(i => r[i].StringValue)); }
            catch (XPathErrorException e) { return e.ErrorCode; }
        }
        Assert.Equal("XSEC0001", Eval(Restricted, Out("out.xml")));
        Assert.Equal("out", Eval(Permissive, Out("out.xml")));
        // SEC10b: with no policy and no resolver an XPath-only host gets the default access rules (below the base directory, no network).
        Assert.Equal("XSEC0001", Eval(null, Out("out.xml")));
    }

    [Fact]
    public void Row03_UnparsedText()
    {
        Assert.Equal("in text", Val($"unparsed-text('{In("in.txt")}')", Restricted));
        Assert.Equal("XSEC0001", Val($"unparsed-text('{Out("out.txt")}')", Restricted));
        Assert.Equal("out text", Val($"unparsed-text('{Out("out.txt")}')", Permissive));
        Assert.Equal("XSEC0001", Val("unparsed-text('http://127.0.0.1:9/x')", Permissive));
    }

    [Fact]
    public void Row04_JsonDoc()
    {
        Assert.Equal("in", Val($"json-doc('{In("in.json")}')?k", Restricted));
        Assert.Equal("XSEC0001", Val($"json-doc('{Out("out.json")}')?k", Restricted));
        Assert.Equal("out", Val($"json-doc('{Out("out.json")}')?k", Permissive));
    }

    [Fact]
    public void Row05_Collection_HasNoBuiltInLoader()
    {
        Assert.Equal("FODC0002", Val("count(collection())", Restricted));
        Assert.Equal("FODC0002", Val("count(collection())", Permissive));
        Assert.Equal("FODC0002", Val($"count(uri-collection('{In("")}'))", Restricted));
    }

    // ---------------------------------------------------------------- 6 to 9: include/import, result-document, fn:transform, xsl:evaluate

    private string IncludeCode(string href, SecurityPolicy policy) =>
        H.Code($"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{H.Xsl}\"><xsl:include href=\"{href}\"/></xsl:stylesheet>", policy, baseUri: Main);

    [Fact]
    public void Row06_Include_Import_UsePackage()
    {
        Assert.Equal("XSEC0001", IncludeCode(Out("inc.xsl"), Restricted));
        Assert.Equal("ok", IncludeCode(Out("inc.xsl"), Permissive));
        // packages are resolved by the host only: without a PackageResolver the package is not found, whatever the policy
        string pkg = $"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{H.Xsl}\"><xsl:use-package name=\"urn:p\"/></xsl:stylesheet>";
        Assert.StartsWith("XTSE", H.Code(pkg, Restricted, baseUri: Main));
        Assert.StartsWith("XTSE", H.Code(pkg, Permissive, baseUri: Main));
    }

    [Fact]
    public void Row07_ResultDocument()
    {
        string target = Path.Combine(_outside, "written.xml");
        void Base(XsltTransformation t) => t.BaseOutputUri = new Uri(Path.Combine(_site, "o.xml"));
        string body = $"<xsl:result-document href=\"{H.TempTree.Uri(target)}\"><o/></xsl:result-document>";
        Assert.Equal("XSEC0001", Run(body, Restricted, setup: Base));
        Assert.False(File.Exists(target));
        Assert.Equal("", Run(body, Permissive, setup: Base));
        Assert.True(File.Exists(target));
        // with a handler Restricted delivers instead of writing
        string rel = "<xsl:result-document href=\"h.xml\"><o/></xsl:result-document>";
        Uri? seen = null;
        Assert.Equal("", Run(rel, Restricted, setup: t => { Base(t); t.ResultDocumentHandler = (u, _) => seen = u; }));
        Assert.NotNull(seen);
        Assert.False(File.Exists(Path.Combine(_site, "h.xml")));
    }

    [Fact]
    public void Row08_FnTransform()
    {
        string inner = $"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{H.Xsl}\"><xsl:template match=\"/\">x</xsl:template></xsl:stylesheet>";
        string body = $"<xsl:value-of select=\"count(transform(map{{'stylesheet-text': '{H.AttrEscape(inner.Replace("'", "''"))}', 'source-node': .}}))\"/>";
        Assert.Equal("XSEC0005", Run(body, Restricted));
        Assert.Equal("1", Run(body, Permissive));
    }

    [Fact]
    public void Row09_XslEvaluate()
    {
        const string ev = "<xsl:evaluate xpath=\"'1 + 1'\"/>";
        Assert.Equal("XTDE3175", Run(ev, Restricted));
        Assert.Equal("2", Run(ev, Permissive));
        Assert.Equal("no", Val("system-property('xsl:supports-dynamic-evaluation')", Restricted));
        Assert.Equal("yes", Val("system-property('xsl:supports-dynamic-evaluation')", Permissive));
    }

    // ---------------------------------------------------------------- 10 to 14: XML readers

    private static string Bomb() =>
        "<!DOCTYPE l [<!ENTITY a \"" + new string('x', 1000) + "\"><!ENTITY b \"" + H.Rep("&a;", 1000) + "\"><!ENTITY c \"" + H.Rep("&b;", 1000) + "\">]><l>&c;</l>";

    [Fact]
    public void Row10_ParseXml_UsesThePolicyEntityCap_AndNeverLoadsExternalEntities()
    {
        string bomb = H.AttrEscape(Bomb());
        Assert.Equal("FODC0006", Val($"string-length(string(parse-xml('{bomb}')))", Restricted));
        Assert.Equal("FODC0006", Val($"string-length(string(parse-xml('{bomb}')))", Permissive));   // the entity cap holds in every preset
        string xxe = H.AttrEscape($"<!DOCTYPE a [<!ENTITY x SYSTEM \"{Out("out.txt")}\">]><a>[&x;]</a>");
        Assert.DoesNotContain("out text", Val($"parse-xml('{xxe}')", Restricted));
    }

    [Fact]
    public void Row11_SourceLoading_TheTreeBuilder_ProhibitsDtd_ByDefault()
    {
        string xxe = $"<!DOCTYPE a [<!ENTITY x SYSTEM \"{Out("out.txt")}\">]><a>&x;</a>";
        Assert.ThrowsAny<System.Xml.XmlException>(() => XdmTreeBuilder.Parse(xxe));
    }

    [Fact]
    public void Row12_StreamingSources()
    {
        string body = $"<xsl:source-document href=\"{{0}}\" streamable=\"yes\"><xsl:value-of select=\"/d\"/></xsl:source-document>";
        string Streamed(string uri, SecurityPolicy p)
        {
            try
            {
                var o = new XsltCompilerOptions { ProcessorVersion = XsltProcessorVersion.Xslt30, EnableStreaming = true };
                o.Security = SecurityPolicyBuilder.From(p);
                var t = T.Compile(H.Sheet(string.Format(body, uri)), o, Main).CreateTransformation();
                t.InitialContextItem = XdmTreeBuilder.Parse("<doc/>").Root;
                t.Security = SecurityPolicyBuilder.From(p);
                return H.Serialize(t.Transform());
            }
            catch (XPathErrorException e) { return e.ErrorCode; }
        }
        Assert.Equal("in", Streamed(In("in.xml"), Restricted));
        Assert.Equal("XSEC0001", Streamed(Out("out.xml"), Restricted));
        Assert.Equal("out", Streamed(Out("out.xml"), Permissive));
    }

    [Fact]
    public void Row13_StreamAvailable()
    {
        Assert.Equal("true", Val($"stream-available('{In("in.xml")}')", Restricted));
        Assert.Equal("false", Val($"stream-available('{Out("out.xml")}')", Restricted));   // denied reads are "not available", never a leak
        Assert.Equal("true", Val($"stream-available('{Out("out.xml")}')", Permissive));
    }

    [Fact]
    public void Row14_UnparsedEntityUri_DoesNotReadOutsideTheRoots()
    {
        // The document with the unparsed entity is read through the policy: outside the roots it is denied, inside it works.
        string doc = "<!DOCTYPE d [<!NOTATION gif SYSTEM 'image/gif'><!ENTITY pic SYSTEM 'pic.gif' NDATA gif>]><d/>";
        _tree.File("site/ent.xml", doc);
        _tree.File("outside/ent.xml", doc);
        Assert.EndsWith("pic.gif", Val($"unparsed-entity-uri('pic', doc('{In("ent.xml")}'))", Restricted));
        Assert.Equal("XSEC0001", Val($"unparsed-entity-uri('pic', doc('{Out("ent.xml")}'))", Restricted));
    }

    // ---------------------------------------------------------------- 15 to 18: network, environment, system-property, clock

    [Fact]
    public void Row15_HttpClient_IsOff_InEveryPreset_AndNeedsTheAllowList()
    {
        using var server = new HostileServer(c => HostileServer.Send(c, "<d>net</d>"));
        string url = $"doc('{server.Url("/doc")}')";
        Assert.Equal("XSEC0001", Val(url, Restricted));
        Assert.Equal("XSEC0001", Val(url, Permissive));
        Assert.Equal(0, server.Hits);
        var open = Permissive with { Read = Permissive.Read with { Schemes = ["file", "http"], Hosts = ["127.0.0.1"], Ports = [server.Port], DenyPrivateAddresses = false } };
        Assert.Equal("net", Val(url, open));
        var noList = Permissive with { Read = Permissive.Read with { Schemes = ["file", "http"] } };
        Assert.Equal("XSEC0001", Val(url, noList));   // network on, no host allowed
    }

    [Fact]
    public void Row16_EnvironmentVariables_AreEmpty()
    {
        foreach (var p in new[] { Restricted, Permissive, SecurityPolicy.Legacy })
        {
            Assert.Equal("0", Val("count(available-environment-variables())", p));
            Assert.Equal("0", Val("count(environment-variable('PATH'))", p));
        }
    }

    [Fact]
    public void Row17_SystemProperty_LeaksNothingOfTheHost()
    {
        Assert.Equal("3.0", Val("system-property('xsl:version')", Restricted));
        string all = Val("string-join(for $p in ('xsl:vendor', 'xsl:vendor-url', 'xsl:product-name', 'xsl:product-version') return system-property($p), '|')", Restricted);
        Assert.DoesNotContain(Environment.UserName, all, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(_tree.Root, all);
        Assert.DoesNotContain("C:\\", all);
    }

    [Fact]
    public void Row18_Clock_IsStableWithinARun()
    {
        const string body = "<xsl:variable name=\"a\" select=\"current-dateTime()\"/><xsl:variable name=\"b\" select=\"(for $i in 1 to 200000 return $i)[last()]\"/><xsl:value-of select=\"$a = current-dateTime() and $b gt 0\"/>";
        Assert.Equal("true", Run(body, Restricted));
        Assert.Equal("true", Run(body, Permissive));
    }

    // ---------------------------------------------------------------- 19 to 25: limits

    [Fact]
    public void Row19_Regex_HasATimeoutInRestricted_OnlyInRestricted()
    {
        Assert.Equal(TimeSpan.FromSeconds(2), Restricted.Limits.RegexMatchTimeout);
        Assert.Null(Permissive.Limits.RegexMatchTimeout);
        Assert.Null(SecurityPolicy.Legacy.Limits.RegexMatchTimeout);
        var quick = H.Limited(l => l with { RegexMatchTimeout = TimeSpan.FromMilliseconds(200) });
        Assert.Equal("XSEC0006", Val("matches(string-join((1 to 40) ! 'a', '') || 'b', '^(a+)+$')", quick));
        Assert.Equal("true", Val("matches('aaa', '^(a+)+$')", Restricted));
        Assert.Equal("true", Val("matches('aaa', '^(a+)+$')", Permissive));
    }

    [Fact]
    public void Row20_SequenceAndRange_RestrictedSetsTheS1Limits_RangeBoundIsAlways()
    {
        Assert.Equal("XSEC0002", Val("count(1 to 1000000000000)", Restricted));   // S1: the sequence limit comes first (the range bound XPDY0130 still holds below it)
        Assert.Equal("XPDY0130", Val("count(1 to 1000000000000)", Permissive));
        Assert.Equal(10_000_000, Restricted.Limits.MaxSequenceLength);   // S1
        Assert.Equal(100_000_000, Restricted.Limits.MaxStringLength);
        Assert.Equal("XSEC0002", Val("count(1 to 1000000)", H.Limited(l => l with { MaxSequenceLength = 1000 })));
        Assert.Equal("1000000", Val("count(1 to 1000000)", Permissive));
        Assert.Equal("XSEC0002", Val("string-length(string-join((1 to 100000) ! 'xxxx', ''))", H.Limited(l => l with { MaxStringLength = 1000 })));
    }

    [Fact]
    public void Row21_RecursionAndNesting()
    {
        string deep = H.Rep("(", 600) + "1" + H.Rep(")", 600);
        Assert.Equal("XSEC0002", Val(deep, Restricted));
        Assert.Equal("XSEC0002", Val(deep, Permissive));   // the parse-time depth limit (500) is the library default
        Assert.Equal(500, Restricted.Limits.MaxExpressionDepth);
        const string decls = "<xsl:function name=\"f:loop\"><xsl:param name=\"n\"/><xsl:sequence select=\"f:loop($n + 1)\"/></xsl:function>";
        var budget = H.Limited(l => l with { MaxSteps = 2000 });
        Assert.Equal("XSEC0003", Val("f:loop(1)", budget, decls));
    }

    [Fact]
    public void Row22_DeepTrees_LoadWithoutANodeLimit_Documented()
    {
        // MaxNodes is carried by the policy but not enforced yet (docs/security.md "Not covered"); a 20 000-deep document loads in every preset.
        string deepXml = H.Rep("<x>", 20_000) + H.Rep("</x>", 20_000);
        _tree.File("site/deep.xml", deepXml);
        Assert.Equal("20000", Val($"count(doc('{In("deep.xml")}')//x)", Restricted));
        Assert.Equal("20000", Val($"count(doc('{In("deep.xml")}')//x)", Permissive));
        Assert.Equal(10_000_000, Restricted.Limits.MaxNodes);
    }

    [Fact]
    public void F4_MaxNodes_IsEnforced()
    {
        _tree.File("site/many.xml", "<r>" + H.Rep("<e/>", 5000) + "</r>");
        var policy = H.Limited(l => l with { MaxNodes = 1000 });
        Assert.Equal("XSEC0002", Val($"count(doc('{In("many.xml")}')//e)", policy));
        Assert.Equal("XSEC0002", Val($"count(parse-xml('{H.AttrEscape("<r>" + H.Rep("<e/>", 5000) + "</r>")}')//e)", policy));
    }

    [Fact]
    public void Row23_Loops_RestrictedHasAStepBudget_PermissiveIsOptIn()
    {
        const string loop = "<xsl:for-each select=\"1 to 100000\"><xsl:for-each select=\"1 to 100000\"><xsl:if test=\"false()\"><x/></xsl:if></xsl:for-each></xsl:for-each>";
        Assert.Equal(100_000_000, Restricted.Limits.MaxSteps);   // S1
        Assert.Equal(TimeSpan.FromMinutes(5), Restricted.Limits.WallClockTimeout);
        Assert.Null(Permissive.Limits.MaxSteps);
        Assert.Equal("XSEC0003", Run(loop, H.Limited(l => l with { MaxSteps = 10_000 })));
        Assert.Equal("XSEC0003", Run(loop, Permissive with { Limits = new SecurityLimits { MaxSteps = 10_000 } }));
    }

    [Fact]
    public void Row24_OutputSize()
    {
        Assert.Equal(100_000_000, Restricted.Limits.MaxOutputCharacters);
        Assert.Null(Permissive.Limits.MaxOutputCharacters);
        const string flood = "<xsl:for-each select=\"1 to 20000\"><xsl:value-of select=\"string-join((1 to 100) ! 'x', '')\"/></xsl:for-each>";
        Assert.Equal("XSEC0002", Run(flood, H.Limited(l => l with { MaxOutputCharacters = 100_000 })));
        Assert.Equal(2_000_000, Run(flood, Permissive).Length);
    }

    [Fact]
    public void Row25_MessagesAndTrace()
    {
        const string flood = "<xsl:for-each select=\"1 to 20000\"><xsl:message>m</xsl:message></xsl:for-each>";
        Assert.Equal("XSEC0002", Run(flood, Restricted));
        Assert.Equal("", Run(flood, Permissive));   // 20 000 messages are fine without caps
        Assert.Equal("XTMM9000", Run("<xsl:message terminate=\"yes\">stop</xsl:message>", Restricted));
    }

    // ---------------------------------------------------------------- 26 to 29

    [Fact]
    public void Row26_ErrorMessages_AreRedactedInRestricted()
    {
        string missing = In("missing.xml");
        string Message(SecurityPolicy p)
        {
            try { H.Out(H.Sheet($"<xsl:value-of select=\"doc('{missing}')\"/>"), p, baseUri: Main); return ""; }
            catch (XPathErrorException e) { return e.Message; }
        }
        Assert.DoesNotContain(Path.GetFileName(_tree.Root), Message(Restricted));
        Assert.Contains(Path.GetFileName(_tree.Root), Message(Permissive));
    }

    [Fact]
    public void Row27_ExtensionFunctions_NoneUntilTheHostRegistersThem()
    {
        foreach (var p in new[] { Restricted, Permissive })
            Assert.Contains(Run("<xsl:value-of select=\"f:run('calc')\"/>", p), new[] { "XPST0017", "XTDE1425", "XTSE0010" });
    }

    [Fact]
    public void Row28_SchemaLoading_GoesThroughThePolicy()
    {
        _tree.File("outside/s.xsd", "<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" targetNamespace=\"urn:s\"/>");
        string sheet = $"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{H.Xsl}\"><xsl:import-schema namespace=\"urn:s\" schema-location=\"{Out("s.xsd")}\"/><xsl:template match=\"/\">x</xsl:template></xsl:stylesheet>";
        string restricted = H.Code(sheet, Restricted, baseUri: Main);
        // never "ok" by reading a file outside the roots: denied by the policy, or the processor is not schema-aware
        Assert.NotEqual("ok", restricted);
        Assert.Contains(restricted, new[] { "XSEC0001", "XTSE1650", "XTSE1660" });
    }

    [Fact]
    public void Row29_SourceDocument_MergeSource_ParameterDocuments_UseThePolicy()
    {
        Assert.Equal("in", Run($"<xsl:source-document href=\"{In("in.xml")}\"><xsl:value-of select=\"/d\"/></xsl:source-document>", Restricted));
        Assert.Equal("XSEC0001", Run($"<xsl:source-document href=\"{Out("out.xml")}\"><xsl:value-of select=\"/d\"/></xsl:source-document>", Restricted));
        Assert.Equal("out", Run($"<xsl:source-document href=\"{Out("out.xml")}\"><xsl:value-of select=\"/d\"/></xsl:source-document>", Permissive));
        string merge = $"<xsl:merge><xsl:merge-source select=\"/d\" for-each-source=\"'{Out("out.xml")}'\"><xsl:merge-key select=\".\"/></xsl:merge-source><xsl:merge-action><xsl:value-of select=\"current-merge-group()\"/></xsl:merge-action></xsl:merge>";
        Assert.Equal("XSEC0001", Run(merge, Restricted));
        // serialization parameter document
        _tree.File("site/params.xml", File.ReadAllText(Path.Combine(_outside, "params.xml")));
        string ParamsCode(string uri, SecurityPolicy p) =>
            H.Code($"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{H.Xsl}\"><xsl:output parameter-document=\"{uri}\"/><xsl:template match=\"/\"><o/></xsl:template></xsl:stylesheet>", p, baseUri: Main);
        Assert.Equal("ok", ParamsCode(In("params.xml"), Restricted));
        // outside the roots the document is not read: the engine reports SEPM0017 (the parameter document cannot be used), and Permissive reads it
        Assert.Contains(ParamsCode(Out("params.xml"), Restricted), new[] { "XSEC0001", "SEPM0017" });
        Assert.Equal("ok", ParamsCode(Out("params.xml"), Permissive));
    }

    [Fact]
    public void Row30_CallerSuppliedBaseUri_NeverCreatesARoot()
    {
        // The read that is refused directly (row 3) is refused inside fn:transform whatever base URI the stylesheet gives the nested run, in every policy that confines reads:
        // Restricted with fn:transform on and the Legacy policy (the library default is Restricted since SEC10a: fn:transform is off there, see DefaultPolicyTests). Permissive reads any file either way. One test per carrier of a URI: CallerSuppliedBaseUriTests.
        string read = $"<xsl:value-of select=\"unparsed-text('{Out("out.txt")}')\"/>";
        string inner = $"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{H.Xsl}\"><xsl:output method=\"text\"/><xsl:template match=\"/\">{read}</xsl:template></xsl:stylesheet>";
        string Nested(string options) =>
            $"<xsl:variable name=\"s\" as=\"xs:string\">{inner.Replace("<", "&lt;")}</xsl:variable><xsl:value-of select=\"transform(map{{'stylesheet-text': $s, 'source-node': ., 'delivery-format': 'serialized'{options}}})?output\"/>";
        string baseUri = $", 'stylesheet-base-uri': '{Out("x.xsl")}'";
        foreach (var confined in new SecurityPolicy[] { H.RestrictedWithDynamic, SecurityPolicy.Legacy })
        {
            string Outcome(string body) { try { return H.Out(H.Sheet(body), confined, baseUri: Main); } catch (XPathErrorException e) { return e.ErrorCode; } }
            Assert.Equal("XSEC0001", Outcome(read));
            Assert.Equal("XSEC0001", Outcome(Nested("")));
            Assert.Equal("XSEC0001", Outcome(Nested(baseUri)));
            Assert.Equal("XSEC0001", Outcome(Nested(baseUri + $", 'base-output-uri': '{Out("o.xml")}'")));
        }
        Assert.Equal("out text", Run(Nested(baseUri), Permissive));
    }

    // ---------------------------------------------------------------- the document is the source of truth

    [Fact]
    public void EveryRowOfTheDocumentIsCovered()
    {
        string? docPath = null;
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null && docPath == null; d = d.Parent)
        {
            var candidate = Path.Combine(d.FullName, "docs", "security.md");
            if (File.Exists(candidate)) docPath = candidate;
        }
        Assert.True(docPath != null, "docs/security.md was not found above " + AppContext.BaseDirectory);
        string text = File.ReadAllText(docPath);
        int start = text.IndexOf("## Capability matrix", StringComparison.Ordinal);
        int end = start < 0 ? -1 : text.IndexOf("## Tests and tools", start, StringComparison.Ordinal);
        Assert.True(start >= 0 && end > start, "the section 'Capability matrix' (up to 'Tests and tools') was not found in docs/security.md");
        var rows = Regex.Matches(text[start..end], @"^\| (\d+) \|", RegexOptions.Multiline).Select(m => int.Parse(m.Groups[1].Value)).ToList();
        var covered = typeof(CapabilityMatrixTests).GetMethods().Where(m => m.Name.StartsWith("Row", StringComparison.Ordinal))
            .Select(m => int.Parse(m.Name.Substring(3, 2))).ToHashSet();
        var missing = rows.Where(r => !covered.Contains(r)).ToList();
        Assert.True(missing.Count == 0, "capability rows without a matrix test: " + string.Join(", ", missing));
        Assert.True(rows.Count >= 30, "the document lists fewer rows than expected: " + rows.Count);
    }
}
