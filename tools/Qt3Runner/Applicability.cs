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

    /// <summary>
    /// The XPath level the run targets (<c>--xpath 20|30|31</c>, default 20). It sets the "XP" spec level, so a test is applicable at level L
    /// when one of its XP alternatives is satisfied by L ("XP20+" at 20, 30 and 31; "XP30+" at 30 and 31; "XP31" only at 31; "XP20" only at 20);
    /// alternatives for the other families (XQ, XT) are ignored, so a test with XQ dependencies only stays out. The engine binding compiles every
    /// expression with <c>StaticContext.LanguageVersion</c> set to this level. Level 20 is the frozen 2.0 gate.
    /// </summary>
    public XPathLanguageVersion LanguageVersion
    {
        get => _languageVersion;
        set { _languageVersion = value; SpecVersions["XP"] = (int)value; }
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
        if (tc.HasModule) return "dep:module (XQuery library module)";
        if (tc.Result == null) return "no-result-element";
        if (tc.Test != null && table.XQueryProlog.IsMatch(tc.Test)) return "xquery-prolog";
        return null;
    }
}
