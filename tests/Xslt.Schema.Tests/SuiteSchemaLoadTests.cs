using Xslt.Schema.Loading;

namespace Xslt.Schema.Tests;

/// <summary>
/// Loads every .xsd of the W3C XSLT 3.0 test suite and the QT3 test suite (when present, see docs/testing.md) as a root document.
/// Every failure must be a real schema error (a genuine defect of the suite file, for example XSD 1.1 constructs or an invalid facet)
/// or an entry of <see cref="ExpectedFailures"/> with its reason; the test fails on any other schema.
/// </summary>
public class SuiteSchemaLoadTests
{
    private static string? SuiteRoot(string env, string dflt) =>
        Environment.GetEnvironmentVariable(env) is { Length: > 0 } e && Directory.Exists(e) ? e : Directory.Exists(dflt) ? dflt : null;

    /// <summary>
    /// File name (relative to the suite root, forward slashes) to the ids that are expected; none are loader gaps. XSD 1.1 documents are not loadable
    /// as XSD 1.0 (they use xs:assert, xs:openContent, xs:override, xs:alternative or the vc: namespace) and are the third category of the report.
    /// </summary>
    internal static readonly Dictionary<string, (string Codes, string Reason)> ExpectedFailures = new(StringComparer.OrdinalIgnoreCase)
    {
        // XSD 1.1 (xs:assert, a list in substitutionGroup, vc:minVersion="1.1" documents): out of scope, see docs/schema-design.md
        ["xslt30-test/tests/decl/accumulator/books.xsd"] = ("s4s-elt-invalid-content.1", "XSD 1.1: xs:assert"),
        ["xslt30-test/tests/decl/strip-space/strip-space-009.xsd"] = ("s4s-elt-invalid-content.1", "XSD 1.1: xs:assert"),
        ["xslt30-test/tests/insn/merge/books.xsd"] = ("s4s-elt-invalid-content.1", "XSD 1.1: xs:assert"),
        ["xslt30-test/tests/insn/source-document/books.xsd"] = ("s4s-elt-invalid-content.1", "XSD 1.1: xs:assert"),
        ["xslt30-test/tests/strm/docs/books.xsd"] = ("s4s-elt-invalid-content.1", "XSD 1.1: xs:assert"),
        ["xslt30-test/tests/misc/catalog/schema-for-xslt30.xsd"] = ("s4s-att-invalid-value,s4s-elt-invalid-content.1", "XSD 1.1: xs:assert and 1.1 attributes (vc:minVersion=1.1)"),
        ["qt3tests/tools/schema-for-xslt30.xsd"] = ("s4s-att-invalid-value,s4s-elt-invalid-content.1,src-resolve", "XSD 1.1: xs:assert and 1.1 attributes"),
        ["qt3tests/prod/SchemaImport/substitution11.xsd"] = ("s4s-att-invalid-value", "XSD 1.1: substitutionGroup with several heads"),
        // Real schema errors: the QT3 tests that use these files expect a static error
        ["qt3tests/misc/CombinedErrorCodes/XQST0012.xsd"] = ("src-resolve", "type name Element.type differs in case from element.type"),
        ["qt3tests/misc/CombinedErrorCodes/XQST0035.xsd"] = ("sch-props-correct.2", "the element 'element' is declared twice"),
        ["qt3tests/prod/SchemaImport/qischema041.xsd"] = ("src-resolve", "restricts hats:hatsize, which only a second schema document defines"),
        ["qt3tests/prod/SchemaImport/qischema041dup.xsd"] = ("src-resolve", "restricts hats:hatsize, which only a second schema document defines"),
        ["qt3tests/prod/SchemaImport/qischema042.xsd"] = ("src-resolve", "restricts hats:hatsize, which only a second schema document defines"),
    };

    /// <summary>Extra findings of the SC2/SC4 checks (<c>UseFullChecking</c>) on top of <see cref="ExpectedFailures"/>; they belong to those packages, not to the loader.</summary>
    internal static readonly Dictionary<string, (string Codes, string Reason)> FullExtra = new(StringComparer.OrdinalIgnoreCase)
    {
        ["xslt30-test/tests/attr/validation/gedSchema.xsd"] = ("cos-particle-restrict", "SC4: particle restriction (MapAndSum) rejects a restriction that Saxon accepts"),
        ["xslt30-test/tests/attr/validation/validation-0004.xsd"] = ("cos-particle-restrict", "SC4: particle restriction (MapAndSum) rejects a restriction that Saxon accepts"),
        ["qt3tests/fn/data/mixedcontent.xsd"] = ("derivation-ok-restriction.5.2", "restricts a mixed type to element-only content, which XSD 1.0 forbids (processors differ)"),
        ["qt3tests/prod/SchemaImport/hats.xsd"] = ("cos-nonambig", "array3 inside an unbounded choice with maxOccurs 4 violates UPA in XSD 1.0 (processors differ)"),
    };

    internal static IEnumerable<(string Suite, string Root, string File)> AllSchemas()
    {
        foreach (var (suite, env, dflt) in new[] { ("xslt30-test", "XSLT30_PATH", SuiteLocation.Find("XSLT30_PATH", "xslt30-test")), ("qt3tests", "QT3_PATH", SuiteLocation.Find("QT3_PATH", "qt3tests")) })
        {
            var root = SuiteRoot(env, dflt);
            if (root == null) continue;
            foreach (var f in Directory.EnumerateFiles(root, "*.xsd", SearchOption.AllDirectories).Order(StringComparer.Ordinal)) yield return (suite, root, f);
        }
    }

    internal static SchemaCompilationResult Load(string file, bool full = false)
    {
        var c = new XsdSchemaCompiler { Security = SchemaSecurityOptions.Permissive };
        if (full) c.UseFullChecking();
        c.Load(new Uri(Path.GetFullPath(file)));
        return c.Compile();
    }

    /// <summary>Files that another schema of the suite includes, redefines or imports by a relative location: they are verified through that master document (a fragment alone has unresolved references by design).</summary>
    internal static HashSet<string> Fragments(IEnumerable<string> files)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var settings = new System.Xml.XmlReaderSettings { DtdProcessing = System.Xml.DtdProcessing.Ignore, XmlResolver = null };
        foreach (var f in files)
        {
            try
            {
                using var reader = System.Xml.XmlReader.Create(f, settings);
                var doc = System.Xml.Linq.XDocument.Load(reader);
                foreach (var e in doc.Descendants().Where(e => e.Name.LocalName is "include" or "redefine" or "import" && e.Name.Namespace == "http://www.w3.org/2001/XMLSchema"))
                    if (e.Attribute("schemaLocation") is { } loc && !loc.Value.Contains("://"))
                    {
                        string target = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(f)!, loc.Value.Replace('/', Path.DirectorySeparatorChar)));
                        if (!string.Equals(target, Path.GetFullPath(f), StringComparison.OrdinalIgnoreCase)) set.Add(target);
                    }
            }
            catch (System.Xml.XmlException) { }
        }
        return set;
    }

    [Fact]
    public void SuiteSchemasLoad() => RunSuite(false);

    [Fact]
    public void SuiteSchemasLoadWithSimpleTypeAndContentModelChecks() => RunSuite(true);

    private static void RunSuite(bool full)
    {
        var failures = new List<string>();
        int total = 0, ok = 0, fragments = 0;
        var report = new List<string>();
        var all = AllSchemas().ToList();
        var fragmentSet = Fragments(all.Select(a => a.File));
        foreach (var (suite, root, file) in all)
        {
            total++;
            if (fragmentSet.Contains(Path.GetFullPath(file))) { fragments++; continue; }
            var r = Load(file, full);
            string rel = suite + "/" + Path.GetRelativePath(root, file).Replace('\\', '/');
            if (!r.HasErrors) { ok++; continue; }
            string codes = string.Join(",", r.Errors.Select(e => e.Code).Distinct().Order());
            report.Add($"{rel}\t{codes}\t{r.Errors.First().Message}");
            if (full && FullExtra.TryGetValue(rel, out var extra)) { if (extra.Codes != codes) failures.Add($"{rel}: {codes}: {r.Errors.First()}"); continue; }
            if (full && ExpectedFailures.TryGetValue(rel, out var e2) && codes.Split(',').Except(e2.Codes.Split(',')).All(c => c is "cos-applicable-facets" or "cos-st-restricts.1.1" or "cos-ct-extends" or "derivation-ok-restriction.2.2" or "derivation-ok-restriction.4.1" or "derivation-ok-restriction.5.2" or "cos-particle-restrict")) continue;
            if (!ExpectedFailures.TryGetValue(rel, out var expected) || expected.Codes != codes) failures.Add($"{rel}: {codes}: {r.Errors.First()}");
        }
        if (Environment.GetEnvironmentVariable("SUITE_SCHEMA_REPORT") is { Length: > 0 } path) File.WriteAllLines(full ? path + ".full" : path, [$"total {total} fragments {fragments} roots {total - fragments} ok {ok}", .. report]);
        Assert.True(failures.Count == 0, $"{ok} of {total - fragments} root schemas load ({fragments} fragments are verified through their masters); unexpected: \n" + string.Join("\n", failures));
    }
}
