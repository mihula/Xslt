using System.Text.RegularExpressions;
using Xslt.XPath.Evaluation;

namespace Qt3Runner;

/// <summary>
/// What this engine claims to support. EDIT THIS TABLE to change which tests are run.
/// A dependency value is a space-separated list of alternatives; the dependency is "supported" when any alternative is in the table.
/// </summary>
public sealed class SupportTable
{
    /// <summary>Spec families and the (single) version we implement: "XP" -> 20 means XPath 2.0. Token "XP20" = exactly 2.0, "XP20+" = 2.0 or later, "XP10+" matches too.</summary>
    public Dictionary<string, int> SpecVersions { get; } = new() { ["XP"] = 20 };

    private XPathLanguageVersion _languageVersion = XPathLanguageVersion.XPath20;

    /// <summary>True for <c>--xquery 31</c>: prolog and module skips are dropped, XQuery spec alternatives count.</summary>
    public bool XQueryLevel => _languageVersion == XPathLanguageVersion.XQuery31;

    /// <summary>
    /// The XPath level the run targets (<c>--xpath 20|30|31</c>, default 20). It sets the "XP" spec level, so a test is applicable at level L
    /// when one of its XP alternatives is satisfied by L ("XP20+" at 20, 30 and 31; "XP30+" at 30 and 31; "XP31" only at 31; "XP20" only at 20);
    /// alternatives for the other families (XQ, XT) are ignored, so a test with XQ dependencies only stays out. The engine binding compiles every
    /// expression with <c>StaticContext.LanguageVersion</c> set to this level. Level 20 is the frozen 2.0 gate.
    /// </summary>
    public XPathLanguageVersion LanguageVersion
    {
        get => _languageVersion;
        set
        {
            _languageVersion = value;
            // XQuery 3.1 sits on the XPath 3.1 core: XP31 and XQ31 are both ours (XQuery-only tests carry XQ-only spec alternatives).
            SpecVersions["XP"] = value == XPathLanguageVersion.XQuery31 ? 31 : (int)value;
            if (value == XPathLanguageVersion.XQuery31) SpecVersions["XQ"] = 31; else SpecVersions.Remove("XQ");
            // Function items (inline functions, named function references, dynamic calls) exist from XPath 3.0 on (work package X1).
            if (value >= XPathLanguageVersion.XPath30) Supported["feature"].Add("higherOrderFunctions");
            else Supported["feature"].Remove("higherOrderFunctions");
            // Formatting functions (X7) and collation fallback (X8/X9) exist from 3.0 on; level 20 keeps its frozen table.
            bool v3 = value >= XPathLanguageVersion.XPath30;
            Supported["language"] = v3 ? ["en", "de", "it"] : ["en"];
            Supported["default-language"] = v3 ? ["en"] : [];
            Supported["format-integer-sequence"] = v3 ? ["١", "①", "⑴", "⒈", "Α", "α", "一"] : [];
            foreach (var f in new[] { "simple-uca-fallback", "advanced-uca-fallback", "olson-timezone", "non_empty_sequence_collection" })
                if (v3) Supported["feature"].Add(f); else Supported["feature"].Remove(f);
            // fn:serialize and the serialization methods exist from 3.0 on (work package X6, plan step 4.4).
            if (value >= XPathLanguageVersion.XPath30) Supported["feature"].Add("serialization");
            else Supported["feature"].Remove("serialization");
            // fn:transform (the XSLT engine behind a hook, S8d) exists at 3.1.
            if (value >= XPathLanguageVersion.XPath31) { Supported["feature"].Add("fn-transform-XSLT"); Supported["feature"].Add("fn-transform-XSLT30"); } else { Supported["feature"].Remove("fn-transform-XSLT"); Supported["feature"].Remove("fn-transform-XSLT30"); }
            // XSD 1.1 (xs:error, xs:dateTimeStamp, +INF, year 0000) is what the 3.1 engine implements; levels 20 and 30 stay on XSD 1.0.
            Supported["xsd-version"] = value >= XPathLanguageVersion.XPath31 ? ["1.1"] : ["1.0"];
            // XQuery level: library modules and fn:load-xquery-module are in scope (they fail until packages XQ6/XQ8 land).
            foreach (var f in new[] { "moduleImport", "fn-load-xquery-module" })
                if (value == XPathLanguageVersion.XQuery31) Supported["feature"].Add(f); else Supported["feature"].Remove(f);
        }
    }

    /// <summary>The optional features of the schema level (SC7, <c>--schema</c>): the engine has a schema loader, a validator and typed XDM. <c>staticTyping</c> stays unsupported.</summary>
    public static readonly string[] SchemaFeatures = ["schemaImport", "schemaValidation", "typedData", "schema-location-hint"];

    private bool _schemaLevel;

    /// <summary>
    /// True for <c>--schema</c>: the dependencies <see cref="SchemaFeatures"/> count as supported, so tests that need schema import, validation or typed data
    /// are applicable (the runner builds the environment's schema set and validates sources); a dependency with satisfied="false" on one of them is then
    /// not satisfied and its test is skipped. Off by default: every existing number and baseline is produced with it off.
    /// </summary>
    public bool SchemaLevel
    {
        get => _schemaLevel;
        set
        {
            _schemaLevel = value;
            foreach (var f in SchemaFeatures)
                if (value) Supported["feature"].Add(f); else Supported["feature"].Remove(f);
        }
    }

    /// <summary>type -> supported values. Types not listed here are unsupported. An empty set means "nothing of that type is supported".</summary>
    public Dictionary<string, HashSet<string>> Supported { get; } = new(StringComparer.Ordinal)
    {
        // Supported optional features: infoset-dtd (DTD ID/IDREF typing, fn:id/fn:idref) and namespace-axis (namespace:: axis).
        // Everything else (schemaImport, schemaValidation, staticTyping, higherOrderFunctions, collection-stability,
        // serialization, XQUpdate, ... ) is unsupported: a dependency with satisfied="false" on one of them is therefore
        // satisfied and the test runs.
        ["feature"] = ["infoset-dtd", "namespace-axis"],
        ["xml-version"] = ["1.0", "1.0:5+"],
        ["xsd-version"] = ["1.0"],
        ["language"] = ["en"],
        ["default-language"] = [],
        ["calendar"] = ["AD"],
        ["unicode-version"] = [],
        ["unicode-normalization-form"] = ["NFC"],
        ["format-integer-sequence"] = [],
        ["limits"] = [],
    };

    /// <summary>
    /// Test sets of features that have not landed yet (the list is empty today: every XPath 3.1 area is implemented, see docs/spec-coverage.md). At levels 30 and 31 every test of a listed set is skipped
    /// with reason <c>unsupported:Xn</c>; a package deletes its own rows here when it merges (the sets then run). Level 20 ignores the list
    /// (those sets are out of scope there anyway), and <see cref="IncludeUnlanded"/> (<c>--include-unlanded</c>) ignores it to measure the raw state.
    /// Only sets that are wholly new territory are listed; mixed sets (<c>fn-round</c>, <c>prod-CastExpr</c>, ...) always run so their failures stay visible.
    /// </summary>
    public List<UnsupportedSets> Unsupported { get; } =
    [
    ];

    /// <summary>Ignore <see cref="Unsupported"/> (<c>--include-unlanded</c>): run every set the spec level admits.</summary>
    public bool IncludeUnlanded { get; set; }

    /// <summary>The package row that excludes <paramref name="setName"/> at the current level, or null.</summary>
    public UnsupportedSets? UnlandedPackage(string setName) =>
        LanguageVersion == XPathLanguageVersion.XPath20 || IncludeUnlanded ? null : Unsupported.FirstOrDefault(u => u.Matches(setName));

    /// <summary>
    /// XPath 1.0 compatibility mode switch (<c>--xp10-compat</c> / <c>--xp10-compat-all</c>). Off by default.
    /// Tagged: the feature <c>xpath-1.0-compatibility</c> counts as supported and tests carrying that dependency are compiled in compatibility mode.
    /// All: additionally every test is compiled in compatibility mode (informational; most XPath 2.0 error tests then differ by design).
    /// </summary>
    public Xp10Mode Xp10 { get; set; }

    public bool UsesCompatibilityMode(TestSet set, TestCase tc) =>
        Xp10 == Xp10Mode.All || (Xp10 == Xp10Mode.Tagged && set.Dependencies.Concat(tc.Dependencies).Any(d => d is { Type: "feature", Satisfied: true } && d.Value.Split(' ').Contains(CompatFeature)));

    public const string CompatFeature = "xpath-1.0-compatibility";

    /// <summary>Test expressions that begin with an XQuery prolog cannot be XPath; they are skipped even when no spec dependency says so.</summary>
    public Regex XQueryProlog { get; } = new(
        @"^\s*(xquery\s+version|declare\s+(namespace|variable|function|default|option|base-uri|boundary-space|ordering|construction|copy-namespaces|context|decimal-format|revalidation)|import\s+(module|schema)|module\s+namespace)\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex SpecToken = new(@"^(?<fam>[A-Z]{2})(?<ver>\d\d)(?<plus>\+?)$", RegexOptions.Compiled);

    public bool IsSupported(Dependency d)
    {
        if (Xp10 != Xp10Mode.Off && d.Type == "feature" && d.Value.Split(' ').Contains(CompatFeature)) return d.Satisfied;
        var tokens = d.Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        bool has;
        if (d.Type == "spec")
        {
            has = tokens.Any(t =>
            {
                var m = SpecToken.Match(t);
                if (!m.Success || !SpecVersions.TryGetValue(m.Groups["fam"].Value, out var mine)) return false;
                int v = int.Parse(m.Groups["ver"].Value);
                return m.Groups["plus"].Length > 0 ? mine >= v : mine == v;
            });
        }
        else
        {
            has = Supported.TryGetValue(d.Type, out var set) && tokens.Any(set.Contains);
        }
        return has == d.Satisfied;
    }
}

public enum Xp10Mode { Off, Tagged, All }

/// <summary>One work package's test sets (names or globs with <c>*</c>) that are skipped until the package lands.</summary>
public sealed class UnsupportedSets(string package, string description, params string[] sets)
{
    private readonly Regex[] _patterns = sets.Select(Program.Glob).ToArray();
    public string Package { get; } = package;
    public string Description { get; } = description;
    public IReadOnlyList<string> Sets { get; } = sets;
    public bool Matches(string setName) => _patterns.Any(p => p.IsMatch(setName));
}

public static class Applicability
{
    /// <summary>Returns null when all dependencies hold, else a short skip reason.</summary>
    public static string? FirstUnsatisfied(IEnumerable<Dependency> deps, SupportTable table)
    {
        foreach (var d in deps)
            if (!table.IsSupported(d))
                return $"dep:{d.Type}={d.Value}" + (d.Satisfied ? "" : " (satisfied=false)");
        return null;
    }

    public static string? SkipReason(TestSet set, TestCase tc, SupportTable table)
    {
        var r = FirstUnsatisfied(set.Dependencies, table) ?? FirstUnsatisfied(tc.Dependencies, table);
        if (r != null) return r;
        if (table.UnlandedPackage(set.Name) is { } pkg) return $"unsupported:{pkg.Package} ({pkg.Description})";
        if (tc.HasModule && !table.XQueryLevel) return "dep:module (XQuery library module)";
        if (tc.Result == null) return "no-result-element";
        if (!table.XQueryLevel && tc.Test != null && table.XQueryProlog.IsMatch(tc.Test)) return "xquery-prolog";
        return null;
    }
}
