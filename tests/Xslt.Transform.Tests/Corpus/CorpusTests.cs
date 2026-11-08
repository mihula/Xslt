using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using Xslt.XPath;
using Xslt.XPath.Security;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;
using Xunit;

namespace Xslt.Transform.Tests.Corpus;

/// <summary>
/// Regression corpus of real-world-style stylesheets (docs/testing.md, "Corpus"). Every directory under <c>Corpus/</c> that holds a <c>case.json</c> is one case:
/// a stylesheet, an input, the hand-verified expected output (and the expected secondary result documents), run under the policy the case names.
/// The case also asserts that the run raises no warning and, for streamable stylesheets, that the streamability report matches.
/// </summary>
public class CorpusTests
{
    private static readonly string Root = Path.Combine(AppContext.BaseDirectory, "Corpus");

    public static IEnumerable<object[]> Cases() =>
        Directory.GetDirectories(Root).Where(d => File.Exists(Path.Combine(d, "case.json"))).OrderBy(d => d, StringComparer.Ordinal)
            .Select(d => new object[] { Path.GetFileName(d) });

    [Fact]
    public void CorpusHasAtLeastTwentyFiveCases() => Assert.True(Cases().Count() >= 25);

    [Theory]
    [MemberData(nameof(Cases))]
    public void Case(string name)
    {
        var dir = Path.Combine(Root, name);
        var spec = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "case.json"))).RootElement;
        var policy = Str(spec, "policy") ?? "restricted";
        Assert.Contains(policy, new[] { "restricted", "legacy" });
        // A case that needs more than Restricted gives (files outside the base directory, deep recursion) names the error a Restricted run must end in.
        if (Str(spec, "restrictedError") is { } code)
            Assert.Equal(code, Assert.ThrowsAny<XPathErrorException>(() => RunCase(dir, spec, "restricted", extras: false)).ErrorCode);
        RunCase(dir, spec, policy);
        // A case that works under Restricted must give the same output under Legacy (Legacy is only more permissive).
        if (policy == "restricted") RunCase(dir, spec, "legacy");
    }

    private static string? Str(JsonElement e, string prop) => e.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static SecurityPolicyBuilder Policy(string dir, JsonElement spec, string policy, bool extras)
    {
        var b = policy == "legacy" ? SecurityPolicyBuilder.Legacy : SecurityPolicyBuilder.Restricted;
        if (extras && spec.TryGetProperty("allowedDirectories", out var dirs))
            foreach (var d in dirs.EnumerateArray()) b.AllowedDirectories.Add(Path.GetFullPath(Path.Combine(dir, d.GetString()!)));
        return b;
    }

    private static void RunCase(string dir, JsonElement spec, string policy, bool extras = true)
    {
        var options = new XsltCompilerOptions
        {
            Security = Policy(dir, spec, policy, extras),
            ProcessorVersion = Str(spec, "version") == "2.0" ? XsltProcessorVersion.Xslt20 : XsltProcessorVersion.Xslt30,
        };
        JsonElement? streaming = spec.TryGetProperty("streamability", out var sv) ? sv : null;
        // Expecting only accepted constructs: analysis on (a rejected construct would be XTSE3430). Expecting a rejection: advisory mode, the report says which.
        if (streaming != null) { options.StreamabilityAnalysis = streaming.Value.GetProperty("rejected").GetInt32() == 0; options.StreamingExecution = true; }
        if (spec.TryGetProperty("packages", out var pk))
        {
            var map = pk.EnumerateObject().ToDictionary(p => p.Name, p => Path.Combine(dir, p.Value.GetString()!));
            options.PackageResolver = n => map.TryGetValue(n, out var f)
                ? [new XsltPackageSource(n, "1.0", new Uri(f), () => File.OpenRead(f))]
                : null;
        }

        var sheet = Path.Combine(dir, Str(spec, "stylesheet") ?? "stylesheet.xsl");
        var exe = new XsltCompiler(options).Compile(new Uri(sheet));

        if (streaming is { } s)
        {
            var report = exe.Streamability.Entries;
            Assert.Equal(s.GetProperty("accepted").GetInt32(), report.Count(e => e.Verdict == StreamabilityVerdict.Accepted));
            Assert.Equal(s.GetProperty("rejected").GetInt32(), report.Count(e => e.Verdict != StreamabilityVerdict.Accepted));
        }

        var t = exe.CreateTransformation();
        t.Security = Policy(dir, spec, policy, extras);
        var inputName = Str(spec, "input") ?? "input.xml";
        var inputPath = Path.Combine(dir, inputName);
        if (inputName != "none" && File.Exists(inputPath))
        {
            using var fs = File.OpenRead(inputPath);
            t.InitialContextItem = XdmTreeBuilder.Load(fs, new Uri(inputPath)).Root;
        }
        if (Str(spec, "initialTemplate") is { } it) t.InitialTemplate = new QName("", it);
        if (Str(spec, "initialMode") is { } im) t.InitialMode = new QName("", im);
        if (spec.TryGetProperty("params", out var ps))
            foreach (var p in ps.EnumerateObject()) t.Parameters[new QName("", p.Name)] = XsString.Of(p.Value.GetString()!);

        var warnings = new List<string>();
        t.WarningHandler = warnings.Add;
        t.BaseOutputUri = new Uri(Path.Combine(dir, "result.xml"));
        var secondary = new Dictionary<string, string>();
        t.ResultDocumentHandler = (uri, r) => secondary[Path.GetRelativePath(dir, uri.LocalPath).Replace('\\', '/')] = r.Serialize();

        var result = t.Transform();

        Assert.Empty(warnings);

        var label = Path.GetFileName(dir);
        var expectedFile = Directory.GetFiles(dir, "expected.*").Single();
        AssertSame(File.ReadAllText(expectedFile, Encoding.UTF8), result.Serialize(), Path.GetExtension(expectedFile), $"{label} ({policy}) main output");

        var expectedSecondary = spec.TryGetProperty("resultDocuments", out var rd) ? rd.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString()!) : [];
        Assert.Equal(expectedSecondary.Keys.OrderBy(k => k), secondary.Keys.OrderBy(k => k));
        foreach (var (href, file) in expectedSecondary)
            AssertSame(File.ReadAllText(Path.Combine(dir, file), Encoding.UTF8), secondary[href], Path.GetExtension(file), $"{label} ({policy}) result document {href}");
    }

    private static void AssertSame(string expected, string actual, string extension, string what)
    {
        if (extension == ".xml") Assert.True(Canonical(expected) == Canonical(actual), $"{what}\nexpected: {Canonical(expected)}\nactual:   {Canonical(actual)}");
        else Assert.True(Text(expected) == Text(actual), $"{what}\nexpected: {Text(expected)}\nactual:   {Text(actual)}");
    }

    // The newline after "<!DOCTYPE html>" is not normative in the HTML output method, so it is not compared.
    private static string Text(string s) => s.Replace("\r\n", "\n").Replace("<!DOCTYPE html>\n", "<!DOCTYPE html>").TrimEnd('\n', ' ');

    /// <summary>Canonical form for comparison: attributes sorted, namespace declarations dropped (names are expanded), whitespace-only text dropped, comments and PIs kept.</summary>
    private static string Canonical(string xml)
    {
        var sb = new StringBuilder();
        foreach (var n in XDocument.Parse(xml, LoadOptions.None).Nodes()) Write(n, sb);
        return sb.ToString();
    }

    private static void Write(XNode n, StringBuilder sb)
    {
        switch (n)
        {
            case XElement e:
                sb.Append('<').Append(e.Name.ToString());
                foreach (var a in e.Attributes().Where(a => !a.IsNamespaceDeclaration).OrderBy(a => a.Name.ToString(), StringComparer.Ordinal))
                    sb.Append(' ').Append(a.Name.ToString()).Append("=\"").Append(a.Value).Append('"');
                sb.Append('>');
                foreach (var c in e.Nodes()) Write(c, sb);
                sb.Append("</>");
                break;
            case XText t:
                if (!string.IsNullOrWhiteSpace(t.Value)) sb.Append(t.Value);
                break;
            case XComment c: sb.Append("<!--").Append(c.Value).Append("-->"); break;
            case XProcessingInstruction p: sb.Append("<?").Append(p.Target).Append(' ').Append(p.Data).Append("?>"); break;
        }
    }
}
