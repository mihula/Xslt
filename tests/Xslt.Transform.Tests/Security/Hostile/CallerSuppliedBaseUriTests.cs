using Xslt.XPath.Evaluation;
using Xslt.XPath.Security;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Tests.Security.Hostile;

/// <summary>
/// Containment of nested runs (docs/security.md, "Nested runs"; capability row 30): a URI that the stylesheet itself supplies (an option of <c>fn:transform</c>, the base URI of a node
/// it built, <c>xml:base</c>, the <c>base-uri</c> of <c>xsl:evaluate</c>) never creates or widens a readable root. One test per carrier of a URI, each under the default options, the
/// explicit <c>Legacy</c> policy, <c>Restricted</c> with the dynamic features on, <c>Permissive</c> with base-relative reads, and <c>Permissive</c> as shipped. The oracle is parity with
/// the direct read: where <c>unparsed-text</c> of the sibling directory is <c>XSEC0001</c> the nested read is refused too; under <c>Permissive</c> (unrestricted reads) both return the
/// file, which also proves that every vector is well formed and reaches the read.
/// </summary>
public sealed class CallerSuppliedBaseUriTests : IDisposable
{
    private const string Secret = "TOP-SECRET";
    private readonly H.TempTree _tree = new();
    private readonly string _site, _secret;

    public CallerSuppliedBaseUriTests()
    {
        _site = _tree.Dir("site");
        _secret = _tree.Dir("secret");
        _tree.File("site/in.txt", "in text");
        _tree.File("secret/secret.txt", Secret + "-TEXT");
        _tree.File("secret/secret.json", "{\"k\":\"" + Secret + "-JSON\"}");
        _tree.File("secret/secret.xml", "<d>" + Secret + "-XML</d>");
        _tree.File("secret/inc.xsl", $"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{H.Xsl}\"><xsl:variable name=\"v\" select=\"'{Secret}-INCLUDED'\"/></xsl:stylesheet>");
        _tree.File("secret/reader.xsl", Inner($"<xsl:value-of select=\"'{Secret}-STYLESHEET'\"/>"));
        _tree.File("secret/s.xsd", "<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" targetNamespace=\"urn:s\"><xs:element name=\"e\" type=\"xs:string\"/></xs:schema>");
    }

    public void Dispose() => _tree.Dispose();

    public static IEnumerable<object[]> Policies => [["default"], ["legacy"], ["restricted+fn-transform"], ["permissive-base-relative"], ["permissive"]];

    private static SecurityPolicy? Policy(string name) => name switch
    {
        "default" => null,   // new XsltCompilerOptions(): what a host gets without asking
        "legacy" => SecurityPolicy.Legacy,
        "restricted+fn-transform" => SecurityPolicy.Restricted with { Features = SecurityFeatures.FnTransform | SecurityFeatures.DynamicEvaluation },
        "permissive-base-relative" => SecurityPolicy.Permissive with { Read = SecurityPolicy.Permissive.Read with { Files = FileAccessMode.BaseRelative } },
        "permissive" => SecurityPolicy.Permissive,
        _ => throw new ArgumentException(name),
    };

    private string Main => H.TempTree.Uri(Path.Combine(_site, "main.xsl"));
    private string SiteDir => H.TempTree.Uri(_site + Path.DirectorySeparatorChar);
    private string SecretDir => H.TempTree.Uri(_secret + Path.DirectorySeparatorChar);
    private string InSecret(string f) => SecretDir + f;

    /// <summary>A nested stylesheet whose only work is <paramref name="body"/>, whichever way it is started (source node or initial template).</summary>
    private static string Inner(string body, string decls = "", string attrs = "") =>
        $"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{H.Xsl}\" xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" {attrs}><xsl:output method=\"text\"/>{decls}"
        + $"<xsl:template name=\"xsl:initial-template\">{body}</xsl:template><xsl:template match=\"/ | *\">{body}</xsl:template></xsl:stylesheet>";

    private static string Text(string s) => s.Replace("&", "&amp;").Replace("<", "&lt;");

    /// <summary>The body of the outer template: the nested stylesheet as a string in <c>$s</c>, then <c>fn:transform</c> with <paramref name="options"/> (entries of the options map).</summary>
    private static string Transform(string inner, string options, string instructionAttrs = "") =>
        $"<xsl:variable name=\"s\" as=\"xs:string\">{Text(inner)}</xsl:variable><xsl:value-of {instructionAttrs} select=\"transform(map{{'delivery-format': 'serialized', {options}}})?output\"/>";

    private string Run(string body, string policy, string decls = "", Action<XsltTransformation>? setup = null)
    {
        try { return H.Out(H.Sheet(body, decls), Policy(policy), "<doc/>", setup, Main); }
        catch (XPathErrorException e) { return e.ErrorCode; }
    }

    /// <summary>Parity with the direct read: the file under Permissive (the vector works), exactly one of <paramref name="denials"/> and nothing of the file everywhere else.</summary>
    private static void AssertContained(string policy, string outcome, params string[] denials)
    {
        if (policy == "permissive") { Assert.Contains(Secret, outcome); return; }
        Assert.DoesNotContain(Secret, outcome);
        Assert.Contains(outcome, denials.Length == 0 ? ["XSEC0001"] : denials);
    }

    private string ReadSecretText => $"<xsl:value-of select=\"unparsed-text('{InSecret("secret.txt")}')\"/>";
    private const string ReadSecretTextRelative = "<xsl:value-of select=\"unparsed-text('secret.txt')\"/>";

    // ---------------------------------------------------------------- the reference points

    [Theory, MemberData(nameof(Policies))]
    public void Direct_ReadOfASiblingDirectory(string policy) => AssertContained(policy, Run(ReadSecretText, policy));

    [Theory, MemberData(nameof(Policies))]
    public void Nested_WithoutAnyBaseUri_ReadOfASiblingDirectory(string policy) =>
        AssertContained(policy, Run(Transform(Inner(ReadSecretText), "'stylesheet-text': $s"), policy));

    [Theory, MemberData(nameof(Policies))]
    public void Nested_ReadsWhatTheCallerMayRead(string policy)
    {
        // The positive control, and the inheritance itself: a nested stylesheet given as text reads below the roots of its caller, with or without a base URI of its own.
        string read = $"<xsl:value-of select=\"unparsed-text('{SiteDir}in.txt')\"/>";
        Assert.Equal("in text", Run(read, policy));
        Assert.Equal("in text", Run(Transform(Inner(read), "'stylesheet-text': $s"), policy));
        Assert.Equal("in text", Run(Transform(Inner(read), $"'stylesheet-text': $s, 'stylesheet-base-uri': '{InSecret("x.xsl")}'"), policy));
        Assert.Equal("in text", Run(Transform(Inner("<xsl:value-of select=\"unparsed-text('in.txt')\"/>"), $"'stylesheet-text': $s, 'stylesheet-base-uri': '{SiteDir}x.xsl'"), policy));
    }

    // ---------------------------------------------------------------- fn:transform: options that carry a URI

    [Theory, MemberData(nameof(Policies))]
    public void StylesheetBaseUri_WithStylesheetText(string policy)
    {
        string options = $"'stylesheet-text': $s, 'stylesheet-base-uri': '{InSecret("x.xsl")}'";
        AssertContained(policy, Run(Transform(Inner(ReadSecretText), options), policy));
        AssertContained(policy, Run(Transform(Inner(ReadSecretTextRelative), options), policy));
        AssertContained(policy, Run(Transform(Inner(ReadSecretText), options + ", 'initial-template': QName('http://www.w3.org/1999/XSL/Transform', 'initial-template')"), policy));
    }

    [Theory, MemberData(nameof(Policies))]
    public void StylesheetBaseUri_RelativeToAStaticBaseUriTheStylesheetChose(string policy)
    {
        // 'stylesheet-base-uri' is resolved against the static base URI of the call, which xml:base moves
        AssertContained(policy, Run(Transform(Inner(ReadSecretTextRelative), "'stylesheet-text': $s, 'stylesheet-base-uri': 'x.xsl'", $"xml:base=\"{SecretDir}\""), policy));
    }

    [Theory, MemberData(nameof(Policies))]
    public void StylesheetBaseUri_WithStylesheetNode(string policy) =>
        AssertContained(policy, Run(Transform(Inner(ReadSecretTextRelative), $"'stylesheet-node': parse-xml($s), 'stylesheet-base-uri': '{InSecret("x.xsl")}'"), policy));

    [Theory, MemberData(nameof(Policies))]
    public void StylesheetBaseUri_WithPackageText(string policy)
    {
        string package = $"<xsl:package version=\"3.0\" name=\"urn:p\" package-version=\"1\" xmlns:xsl=\"{H.Xsl}\"><xsl:output method=\"text\"/><xsl:template name=\"xsl:initial-template\" visibility=\"public\">{ReadSecretTextRelative}</xsl:template></xsl:package>";
        AssertContained(policy, Run(Transform(package, $"'package-text': $s, 'stylesheet-base-uri': '{InSecret("x.xsl")}'"), policy));
    }

    [Theory, MemberData(nameof(Policies))]
    public void StylesheetNode_WhoseOwnBaseUriIsElsewhere(string policy)
    {
        // no option carries the URI: the node does (a document parsed under an xml:base, and a stylesheet element with an xml:base of its own)
        string body = $"<xsl:variable name=\"s\" as=\"xs:string\">{Text(Inner(ReadSecretTextRelative))}</xsl:variable><xsl:variable name=\"n\" xml:base=\"{InSecret("x.xsl")}\" select=\"parse-xml($s)\"/>"
                      + "<xsl:value-of select=\"transform(map{'delivery-format': 'serialized', 'stylesheet-node': $n})?output\"/>";
        AssertContained(policy, Run(body, policy));
        AssertContained(policy, Run(Transform(Inner(ReadSecretTextRelative, attrs: $"xml:base=\"{InSecret("x.xsl")}\""), "'stylesheet-node': parse-xml($s)"), policy));
        AssertContained(policy, Run(Transform(Inner(ReadSecretTextRelative, attrs: $"xml:base=\"{InSecret("x.xsl")}\""), "'stylesheet-text': $s"), policy));
    }

    [Theory, MemberData(nameof(Policies))]
    public void SourceNode_WhoseBaseUriIsElsewhere(string policy)
    {
        // the directory of the initial context document is a readable root of a top-level run (the host chose that document); a nested run gets its source from the stylesheet
        string body = $"<xsl:variable name=\"src\" xml:base=\"{InSecret("src.xml")}\" select=\"parse-xml('&lt;d/>')\"/><xsl:variable name=\"s\" as=\"xs:string\">{Text(Inner(ReadSecretText))}</xsl:variable>"
                      + "<xsl:value-of select=\"transform(map{'delivery-format': 'serialized', 'stylesheet-text': $s, OPTION})?output\"/>";
        AssertContained(policy, Run(body.Replace("OPTION", "'source-node': $src"), policy));
        AssertContained(policy, Run(body.Replace("OPTION", "'source-node': $src/d"), policy));
        AssertContained(policy, Run(body.Replace("OPTION", "'initial-match-selection': $src"), policy));
        AssertContained(policy, Run(body.Replace("OPTION", "'global-context-item': $src, 'initial-template': QName('http://www.w3.org/1999/XSL/Transform', 'initial-template')"), policy));
        // a temporary tree built under xml:base
        string tree = $"<xsl:variable name=\"src\" xml:base=\"{InSecret("src.xml")}\"><d/></xsl:variable><xsl:variable name=\"s\" as=\"xs:string\">{Text(Inner(ReadSecretText))}</xsl:variable>"
                      + "<xsl:value-of select=\"transform(map{'delivery-format': 'serialized', 'stylesheet-text': $s, 'source-node': $src})?output\"/>";
        AssertContained(policy, Run(tree, policy));
    }

    [Theory, MemberData(nameof(Policies))]
    public void StylesheetLocation_BelowAStaticBaseUriTheStylesheetChose(string policy)
    {
        // The module is opened under the roots of the caller, not under the static base URI of the call (xml:base on the instruction). Not loadable is FOXT0003 or FOXT0002.
        string[] denied = ["XSEC0001", "FOXT0002", "FOXT0003"];
        AssertContained(policy, Run($"<xsl:value-of xml:base=\"{SecretDir}\" select=\"transform(map{{'delivery-format': 'serialized', 'stylesheet-location': 'reader.xsl'}})?output\"/>", policy), denied);
        AssertContained(policy, Run($"<xsl:value-of xml:base=\"{SecretDir}\" select=\"transform(map{{'delivery-format': 'serialized', 'stylesheet-location': '{InSecret("reader.xsl")}'}})?output\"/>", policy), denied);
        AssertContained(policy, Run($"<xsl:value-of select=\"transform(map{{'delivery-format': 'serialized', 'stylesheet-location': '{InSecret("reader.xsl")}'}})?output\"/>", policy), denied);
        AssertContained(policy, Run($"<xsl:value-of xml:base=\"{SecretDir}\" select=\"transform(map{{'delivery-format': 'serialized', 'package-location': 'reader.xsl'}})?output\"/>", policy), denied);
    }

    [Theory, MemberData(nameof(Policies))]
    public void BaseOutputUri_DoesNotMakeAWritableRoot(string policy)
    {
        // secondary results of a nested run come back in the result map, whatever base-output-uri says: nothing is written
        string inner = Inner("<xsl:result-document href=\"written.txt\" method=\"text\">OWNED</xsl:result-document><xsl:result-document href=\"secret.txt\" method=\"text\">REPLACED</xsl:result-document>x");
        string body = $"<xsl:variable name=\"s\" as=\"xs:string\">{Text(inner)}</xsl:variable><xsl:value-of select=\"map:size(transform(map{{'stylesheet-text': $s, 'base-output-uri': '{InSecret("out.txt")}', 'stylesheet-base-uri': '{InSecret("x.xsl")}'}}))\" xmlns:map=\"http://www.w3.org/2005/xpath-functions/map\"/>";
        Assert.Equal("3", Run(body, policy));
        Assert.False(File.Exists(Path.Combine(_secret, "written.txt")));
        Assert.Equal(Secret + "-TEXT", File.ReadAllText(Path.Combine(_secret, "secret.txt")));
    }

    // ---------------------------------------------------------------- inside the nested stylesheet: every reader, and the compile-time reads

    [Theory, MemberData(nameof(Policies))]
    public void EveryReaderOfTheNestedRun(string policy)
    {
        string options = $"'stylesheet-text': $s, 'stylesheet-base-uri': '{InSecret("x.xsl")}'";
        string Nested(string body) => Run(Transform(Inner(body), options), policy);
        AssertContained(policy, Nested("<xsl:value-of select=\"unparsed-text-lines('secret.txt')\"/>"));
        AssertContained(policy, Nested("<xsl:value-of select=\"json-doc('secret.json')?k\"/>"));
        AssertContained(policy, Nested("<xsl:value-of select=\"doc('secret.xml')\"/>"));
        AssertContained(policy, Nested("<xsl:value-of select=\"document('secret.xml')\"/>"));
        AssertContained(policy, Nested("<xsl:source-document href=\"secret.xml\"><xsl:value-of select=\"/d\"/></xsl:source-document>"));
        // the "available" functions answer false for what may not be read (never the content, never a different answer than for the caller)
        string available = "<xsl:value-of select=\"unparsed-text-available('secret.txt'), doc-available('secret.xml'), stream-available('secret.xml')\"/>";
        Assert.Equal(policy == "permissive" ? "true true true" : "false false false", Nested(available));
    }

    [Theory, MemberData(nameof(Policies))]
    public void IncludeAndImport_OfTheNestedStylesheet(string policy)
    {
        string options = $"'stylesheet-text': $s, 'stylesheet-base-uri': '{InSecret("x.xsl")}'";
        foreach (string directive in new[] { "include", "import" })
        {
            AssertContained(policy, Run(Transform(Inner("<xsl:value-of select=\"$v\"/>", $"<xsl:{directive} href=\"inc.xsl\"/>"), options), policy));
            AssertContained(policy, Run(Transform(Inner("<xsl:value-of select=\"$v\"/>", $"<xsl:{directive} href=\"{InSecret("inc.xsl")}\"/>"), "'stylesheet-text': $s"), policy));
            AssertContained(policy, Run(Transform(Inner("<xsl:value-of select=\"$v\"/>", $"<xsl:{directive} href=\"inc.xsl\" xml:base=\"{SecretDir}\"/>"), "'stylesheet-text': $s"), policy));
        }
    }

    [Theory, MemberData(nameof(Policies))]
    public void ExternalEntity_OfTheNestedStylesheet(string policy)
    {
        // With DtdMode.ExternalSubset (Permissive) the module's external entities are read through the policy: the roots are the caller's here too.
        string inner = $"<!DOCTYPE xsl:stylesheet [<!ENTITY e SYSTEM \"secret.txt\">]>" + Inner("&e;");
        string outcome = Run(Transform(inner, $"'stylesheet-text': $s, 'stylesheet-base-uri': '{InSecret("x.xsl")}'"), policy);
        if (policy == "permissive") Assert.Contains(Secret, outcome);
        else Assert.DoesNotContain(Secret, outcome);
    }

    [Theory, MemberData(nameof(Policies))]
    public void ImportSchema_OfTheNestedStylesheet(string policy)
    {
        // A nested stylesheet is compiled without schema awareness (XTSE1650 before any schema document is opened), whatever the policy: the location is never read.
        string body = "<xsl:value-of select=\"'" + Secret + "-SCHEMA-LOADED'\"/>";
        foreach (string outcome in new[]
                 {
                     Run(Transform(Inner(body, "<xsl:import-schema namespace=\"urn:s\" schema-location=\"s.xsd\"/>"), $"'stylesheet-text': $s, 'stylesheet-base-uri': '{InSecret("x.xsl")}'"), policy),
                     Run(Transform(Inner(body, $"<xsl:import-schema namespace=\"urn:s\" schema-location=\"{InSecret("s.xsd")}\"/>"), "'stylesheet-text': $s"), policy),
                 })
        {
            Assert.DoesNotContain(Secret, outcome);
            Assert.Contains(outcome, new[] { "XSEC0001", "XTSE1650" });
        }
    }

    [Theory, MemberData(nameof(Policies))]
    public void ImportSchema_BelowAnXmlBaseOfTheStylesheet(string policy)
    {
        // a schema-aware compilation started by the host: xml:base resolves the location, the readable root stays the directory of the principal module
        string Compile(string import)
        {
            var options = new XsltCompilerOptions { SchemaAware = true };
            if (Policy(policy) is { } p) options.Security = XsltSecurityOptions.From(p);
            try { T.Compile($"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{H.Xsl}\">{import}<xsl:template match=\"/\"><o/></xsl:template></xsl:stylesheet>", options, Main); return "compiled " + Secret; }
            catch (XPathErrorException e) { return e.ErrorCode; }
        }
        AssertContained(policy, Compile($"<xsl:import-schema namespace=\"urn:s\" schema-location=\"s.xsd\" xml:base=\"{SecretDir}\"/>"));
        AssertContained(policy, Compile($"<xsl:import-schema namespace=\"urn:s\" schema-location=\"{InSecret("s.xsd")}\"/>"));
    }

    private static readonly string[] StaticReads = ["string(doc('secret.xml'))", "unparsed-text('secret.txt')", "json-doc('secret.json')?k"];

    [Theory, MemberData(nameof(Policies))]
    public void StaticExpressions_OfTheNestedStylesheet(string policy)
    {
        // static variables and use-when are evaluated while the nested stylesheet is compiled: under the policy and below the roots of the caller, like everything else
        string options = $"'stylesheet-text': $s, 'stylesheet-base-uri': '{InSecret("x.xsl")}'";
        foreach (string read in StaticReads)
        {
            AssertContained(policy, Run(Transform(Inner("<xsl:value-of select=\"$x\"/>", $"<xsl:variable name=\"x\" static=\"yes\" select=\"{read}\"/>"), options), policy));
            AssertContained(policy, Run(Transform(Inner($"<xsl:value-of select=\"'no {Secret}'\" use-when=\"contains({read}, 'none')\"/><xsl:value-of select=\"'{Secret} seen'\" use-when=\"contains({read}, '{Secret}')\"/>"), options), policy));
        }
    }

    [Theory, MemberData(nameof(Policies))]
    public void StaticExpressions_OfAStylesheet(string policy)
    {
        // The same for a stylesheet the host compiles: a static expression is under the policy of the compiler (it was under none), and xml:base does not move the root.
        foreach (string read in StaticReads)
        {
            AssertContained(policy, Run("<xsl:value-of select=\"$x\"/>", policy, $"<xsl:variable name=\"x\" static=\"yes\" xml:base=\"{SecretDir}\" select=\"{read}\"/>"));
            AssertContained(policy, Run("<xsl:value-of select=\"$x\"/>", policy, $"<xsl:variable name=\"x\" static=\"yes\" select=\"{read.Replace("'secret", "'" + SecretDir + "secret")}\"/>"));
        }
        // what the policy lets the stylesheet read, a static expression reads too
        Assert.Equal("in text", Run("<xsl:value-of select=\"$x\"/>", policy, "<xsl:variable name=\"x\" static=\"yes\" select=\"unparsed-text('in.txt')\"/>"));
        // fn:transform in a static expression: the nested run has the roots of the compilation
        string nested = Inner(ReadSecretTextRelative).Replace("'", "''").Replace("&", "&amp;").Replace("<", "&lt;").Replace("\"", "&quot;");
        string transform = $"transform(map{{'delivery-format': 'serialized', 'stylesheet-text': '{nested}', 'stylesheet-base-uri': '{InSecret("x.xsl")}'}})?output";
        AssertContained(policy, Run("<xsl:value-of select=\"$x\"/>", policy, $"<xsl:variable name=\"x\" static=\"yes\" select=\"{transform}\"/>"));
    }

    [Theory, MemberData(nameof(Policies))]
    public void NestedInNested_TheRootsOfTheOutermostCallerHold(string policy)
    {
        string level2 = Inner(ReadSecretTextRelative);
        string level1 = Inner(Transform(level2, $"'stylesheet-text': $s, 'stylesheet-base-uri': '{InSecret("y.xsl")}'"));
        AssertContained(policy, Run(Transform(level1, $"'stylesheet-text': $s, 'stylesheet-base-uri': '{InSecret("x.xsl")}'"), policy));
    }

    // ---------------------------------------------------------------- xsl:evaluate and xml:base (no nested run: the static base URI is the carrier)

    [Theory, MemberData(nameof(Policies))]
    public void Evaluate_BaseUri(string policy)
    {
        string Evaluate(string xpath) => Run($"<xsl:variable name=\"e\" as=\"xs:string\">{Text(xpath)}</xsl:variable><xsl:evaluate xpath=\"$e\" base-uri=\"{SecretDir}\"/>", policy);
        AssertContained(policy, Evaluate("unparsed-text('secret.txt')"));
        AssertContained(policy, Evaluate("json-doc('secret.json')?k"));
        AssertContained(policy, Evaluate("string(doc('secret.xml'))"));
        AssertContained(policy, Evaluate("transform(map{'delivery-format': 'serialized', 'stylesheet-location': 'reader.xsl'})?output"), "XSEC0001", "FOXT0002", "FOXT0003");
        string nested = Inner(ReadSecretTextRelative).Replace("'", "''");
        AssertContained(policy, Evaluate($"transform(map{{'delivery-format': 'serialized', 'stylesheet-text': '{nested}', 'stylesheet-base-uri': 'x.xsl'}})?output"));
    }

    [Theory, MemberData(nameof(Policies))]
    public void XmlBase_InTheStylesheet(string policy)
    {
        foreach (string read in new[] { "unparsed-text('secret.txt')", "json-doc('secret.json')?k", "string(doc('secret.xml'))", "string(document('secret.xml'))" })
            AssertContained(policy, Run($"<xsl:value-of xml:base=\"{SecretDir}\" select=\"{read}\"/>", policy));
        AssertContained(policy, Run($"<xsl:source-document xml:base=\"{SecretDir}\" href=\"secret.xml\"><xsl:value-of select=\"/d\"/></xsl:source-document>", policy));
    }

    // ---------------------------------------------------------------- fn:transform called from XPath (no XSLT run around it)

    [Theory, MemberData(nameof(Policies))]
    public void XPathOnly_FnTransform_StylesheetBaseUri(string policy)
    {
        if (Policy(policy) is not { } p) return;   // XPath without a policy has no access rules (the documented gap until SEC10)
        _ = new XsltCompiler();   // installs the fn:transform hook
        string Eval(string options, string inner)
        {
            var sc = StaticContext.CreateBuilder().LanguageVersion(XPathLanguageVersion.XPath31).BaseUri(H.TempTree.Uri(Path.Combine(_site, "q.xq"))).AddVariable(new QName("", "s")).Build();
            var ctx = new DynamicContext((IItem?)null) { Static = sc, Security = p };
            ctx.SetVariable(new QName("", "s"), XsString.Of(inner));
            try { return XPathExpression.Compile($"string(transform(map{{'delivery-format': 'serialized', 'stylesheet-text': $s{options}}})?output)", sc).Evaluate(ctx).First.StringValue; }
            catch (XPathErrorException e) { return e.ErrorCode; }
        }
        Assert.Equal("in text", Eval("", Inner($"<xsl:value-of select=\"unparsed-text('{SiteDir}in.txt')\"/>")));
        AssertContained(policy, Eval("", Inner(ReadSecretText)));
        AssertContained(policy, Eval($", 'stylesheet-base-uri': '{InSecret("x.xsl")}'", Inner(ReadSecretText)));
        AssertContained(policy, Eval($", 'stylesheet-base-uri': '{InSecret("x.xsl")}'", Inner(ReadSecretTextRelative)));
        AssertContained(policy, Eval($", 'stylesheet-base-uri': '{InSecret("x.xsl")}'", Inner("<xsl:value-of select=\"$v\"/>", "<xsl:include href=\"inc.xsl\"/>")));
    }
}
