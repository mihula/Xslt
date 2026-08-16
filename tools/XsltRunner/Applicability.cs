namespace XsltRunner;

/// <summary>
/// The buckets of the XSLT 2.0 plan. A is what a plain XSLT 2.0 engine can run; B needs an excluded optional feature; C allows only XSLT 3.0+;
/// D allows only XSLT 1.0; E has contradictory spec dependencies.
/// At level 30 (<c>--xslt 30</c>) the buckets are: F = XSLT 3.0, non-streaming, runnable (the old A plus the 3.0 tests); G = needs streaming
/// (Phase 6); B = needs schema awareness, XML 1.1, XSD 1.1 or XQuery (stays out); D = the spec dependency excludes XSLT 3.0; E = contradictory.
/// C is not used at level 30. A and F are the runnable bucket of their level.
/// </summary>
/// <remarks>S (P6.4b) = a sweep-and-posture test of tests/sandp (<c>--include-sandp</c>, level 30, not part of the catalog). H (S9a) = streaming test that expects a streamability-analysis error ("G-analysis"); G tests run in memory at level 30.</remarks>
/// <remarks>The schema level (SC7, <c>--schema</c>) adds SA = schema-dependent test that is applicable and run (<c>schema_aware</c>, a schema environment or a validated source, or a stylesheet with <c>xsl:import-schema</c>), SB = schema-dependent and needs streaming (not run), SC = needs XSD 1.1 (not run). The default levels never produce them.</remarks>
public enum Bucket { A, B, C, D, E, F, G, H, S, SA, SB, SC }

public static class Applicability
{
    private const int V10 = 1, V20 = 2, V30 = 4, All = V10 | V20 | V30;

    /// <summary>Spec dependency value to the XSLT versions (bit set) a test allows.</summary>
    private static readonly Dictionary<string, int> Spec = new(StringComparer.Ordinal)
    {
        ["XSLT10"] = V10,
        ["XSLT10+"] = All,
        ["XSLT20"] = V20,
        ["XSLT20+"] = V20 | V30,
        ["XSLT10 XSLT20"] = V10 | V20,
        ["XSLT30+"] = V30,
    };

    /// <summary>The run levels: 20 is the XSLT 2.0 run (the default and the gate), 30 the XSLT 3.0 measurement.</summary>
    public const int Level20 = 20, Level30 = 30;

    /// <summary>Features that make a test non-applicable to a plain XSLT 2.0 processor when the test requires them (satisfied=true).</summary>
    public static readonly IReadOnlySet<string> ExcludedFeatures = new HashSet<string>(StringComparer.Ordinal)
    {
        "schema_aware", "streaming", "streaming-fallback", "higher_order_functions", "dynamic_evaluation",
        "xquery_invocation", "XPath_3.1", "XSD_1.1", "XML_1.1", "HTML5",
    };

    /// <summary>
    /// Features that exclude a test at level 30: schema awareness, XML 1.1, XSD 1.1 and XQuery stay out of scope, streaming is Phase 6.
    /// <c>higher_order_functions</c>, <c>dynamic_evaluation</c>, <c>XPath_3.1</c> and <c>HTML5</c> are no longer excluded (HTML5 was listed in
    /// <see cref="SupportTable.Unsupported"/> until S7 made it work).
    /// </summary>
    public static readonly IReadOnlySet<string> ExcludedFeatures30 = new HashSet<string>(StringComparer.Ordinal)
    {
        "schema_aware", "streaming", "streaming-fallback", "xquery_invocation", "XSD_1.1", "XML_1.1",
    };

    private static readonly IReadOnlySet<string> ExcludedFeaturesSchema = ExcludedFeatures.Where(f => f != "schema_aware").ToHashSet(StringComparer.Ordinal);
    private static readonly IReadOnlySet<string> ExcludedFeatures30Schema = ExcludedFeatures30.Where(f => f != "schema_aware").ToHashSet(StringComparer.Ordinal);

    /// <summary>The features excluded at <paramref name="level"/>. At the schema level (<paramref name="schema"/>, SC7) <c>schema_aware</c> is no longer excluded: the engine has a schema loader, validator and typed XDM.</summary>
    public static IReadOnlySet<string> ExcludedFor(int level, bool schema = false) =>
        level >= Level30 ? (schema ? ExcludedFeatures30Schema : ExcludedFeatures30) : (schema ? ExcludedFeaturesSchema : ExcludedFeatures);

    /// <summary>The bucket whose tests are run at <paramref name="level"/> (A at 20, F at 30).</summary>
    public static Bucket RunnableBucket(int level) => level >= Level30 ? Bucket.F : Bucket.A;

    /// <summary>The buckets that exist at <paramref name="level"/>, in report order.</summary>
    public static IReadOnlyList<Bucket> BucketsFor(int level, bool schema = false) =>
        schema
            ? (level >= Level30 ? [Bucket.F, Bucket.SA, Bucket.G, Bucket.H, Bucket.SB, Bucket.SC, Bucket.B, Bucket.D, Bucket.E] : [Bucket.A, Bucket.SA, Bucket.SC, Bucket.B, Bucket.C, Bucket.D, Bucket.E])
            : level >= Level30 ? [Bucket.F, Bucket.G, Bucket.H, Bucket.B, Bucket.D, Bucket.E] : [Bucket.A, Bucket.B, Bucket.C, Bucket.D, Bucket.E];

    private static readonly HashSet<string> Streaming = new(StringComparer.Ordinal) { "streaming", "streaming-fallback" };

    /// <summary>
    /// Classifies a test from its merged dependencies (test-set level followed by test-case level; both must hold, so the spec sets are
    /// intersected). A spec with satisfied="false" contributes the complement; unknown spec values are ignored.
    /// </summary>
    public static (Bucket Bucket, IReadOnlyList<string> ExcludedBy) Classify(IEnumerable<Dependency> merged) => Classify(merged, Level20);

    /// <summary>
    /// Level 20 is the XSLT 2.0 classification (A to E). At level 30 a test whose spec dependency admits XSLT 3.0 is F (runnable), G if it needs
    /// streaming, B if it needs a feature that stays out; a test that does not admit 3.0 is D (or E if contradictory).
    /// </summary>
    public static (Bucket Bucket, IReadOnlyList<string> ExcludedBy) Classify(IEnumerable<Dependency> merged, int level, bool schema = false)
    {
        int allowed = All;
        var excluded = ExcludedFor(level, schema);
        var excl = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var d in merged)
        {
            if (d.Type == "spec")
            {
                if (d.Value != null && Spec.TryGetValue(d.Value, out var s)) allowed &= d.Satisfied ? s : All & ~s;
            }
            else if (d.Satisfied && excluded.Contains(d.Name)) excl.Add(d.Name);
        }
        var list = excl.ToList();
        if (level >= Level30)
        {
            if ((allowed & V30) == 0) return (allowed == 0 ? Bucket.E : Bucket.D, list);
            if (list.Count == 0) return (Bucket.F, list);
            return (list.All(Streaming.Contains) ? Bucket.G : Bucket.B, list);
        }
        if ((allowed & V20) != 0) return (list.Count == 0 ? Bucket.A : Bucket.B, list);
        if ((allowed & V30) != 0) return (Bucket.C, list);
        if ((allowed & V10) != 0) return (Bucket.D, list);
        return (Bucket.E, list);
    }

    public static IEnumerable<Dependency> Merge(TestSet set, TestCase tc) => set.Dependencies.Concat(tc.Dependencies);

    public static string BucketReason(Bucket b, IReadOnlyList<string> excl) => b switch
    {
        Bucket.SB => "bucket SB: schema-aware and needs streaming",
        Bucket.SC => "bucket SC: needs XSD 1.1",
        Bucket.G => "bucket G: needs " + string.Join('+', excl),
        Bucket.H => "bucket G-analysis: expects a streamability error, needs " + string.Join('+', excl),
        Bucket.B => "bucket B: needs " + string.Join('+', excl),
        Bucket.C => "bucket C: XSLT 3.0 only",
        Bucket.D => "bucket D: XSLT 1.0 only (at level 30: not XSLT 3.0)",
        Bucket.E => "bucket E: contradictory spec dependencies",
        _ => "",
    };

    /// <summary>Why a bucket-A test must not run on this engine anyway (an optional dependency it lacks), or null.</summary>
    public static string? RuntimeSkipReason(IEnumerable<Dependency> merged, SupportTable support)
    {
        foreach (var d in merged)
        {
            if (d.Type == "spec") continue;
            if (support.Configurable.Contains(d.Name)) continue;   // the runner switches the capability on or off for the test
            // S9a: at level 30 a test that needs streaming (bucket G) runs in memory, and one that needs its absence (system-property-013) runs too:
            // the engine really does not stream. IsSupported stays false for the feature (the report says "in-memory", never "streams").
            if (support.Level >= Applicability.Level30 && d.Type == "feature" && d.Name is "streaming" or "streaming-fallback") continue;
            if (support.IsSupported(d) != d.Satisfied) return $"dependency: {d.Name}{(d.Value != null && d.Type != "feature" ? "=" + d.Value : "")}{(d.Satisfied ? "" : " (absent required)")}";
        }
        return null;
    }
}

/// <summary>
/// The optional features and values the engine under test supports. Anything not listed in <see cref="Unsupported"/> is assumed supported,
/// except the features of <see cref="Applicability.ExcludedFor"/> (for the table's <see cref="Level"/>), which the engine never has. A test with
/// satisfied="true" runs only if the engine supports the dependency, a test with satisfied="false" only if it does not.
/// </summary>
public sealed class SupportTable
{
    /// <summary>The run level this table describes (<see cref="Applicability.Level20"/> or <see cref="Applicability.Level30"/>).</summary>
    public int Level { get; init; } = Applicability.Level20;

    /// <summary>SC7 (<c>--schema</c>): the engine is schema-aware, so <c>schema_aware</c> is supported (and a test that requires its absence is not applicable). Off by default.</summary>
    public bool Schema { get; init; }

    /// <summary>Dependency names ("feature" values or element names such as "unicode-version") the engine lacks, whatever the value.</summary>
    public HashSet<string> Unsupported { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Dependency names whose support depends on the value (<c>maximum_number_of_decimal_digits</c>, <c>supported_calendars_...</c>).
    /// The rule receives the dependency's <c>value</c> (null when absent) and says whether the engine satisfies it. A name that has a rule is
    /// decided by the rule alone.
    /// </summary>
    public Dictionary<string, Func<string?, bool>> ValueRules { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Dependency names that the engine can be configured to satisfy or not (S9b): the runner sets the engine option for the test, so a test
    /// that requires the capability and one that requires its absence both run (<c>enable_assertions</c>, <c>dynamic_evaluation</c> at level 30).
    /// </summary>
    public HashSet<string> Configurable { get; } = new(StringComparer.Ordinal);

    public bool IsSupported(Dependency d)
    {
        if (d.Type == "feature" && Applicability.ExcludedFor(Level, Schema).Contains(d.Name)) return false;
        if (ValueRules.TryGetValue(d.Name, out var rule)) return rule(d.Value);
        return !Unsupported.Contains(d.Name);
    }

    /// <summary>The Unicode version of the character data the engine (that is, .NET) uses; see <see cref="ForXsltTransform"/>.</summary>
    public static readonly Version EngineUnicodeVersion = new(16, 0);

    /// <summary>
    /// The support profile of <c>src/Xslt.Transform</c>. Every line states what the engine really does (see docs/xslt-architecture.md and
    /// docs/xslt-support.md); dependencies that are not listed are assumed to be supported, which is what the passing tests confirm.
    /// </summary>
    public static SupportTable ForXsltTransform() => ForXsltTransform(Applicability.Level20);

    /// <summary>
    /// What the engine lacks and who will supply it. A work package that implements one of these deletes its line (and only its line) in the
    /// commit that claims the capability; <see cref="ForXsltTransform(int)"/> adds the entries that apply at the run level to
    /// <see cref="Unsupported"/>. <paramref name="Level30Only"/> entries are listed only at level 30 (where the feature is not excluded wholesale).
    /// </summary>
    /// <param name="Name">The dependency name (feature or element name).</param>
    /// <param name="Owner">The work package that implements it, or the reason it stays out.</param>
    public readonly record struct UnsupportedEntry(string Name, string Owner, bool Level30Only = false, bool Level20Only = false);

    public static readonly IReadOnlyList<UnsupportedEntry> UnsupportedEntries =
    [
        // Environment: no network, no packages, no assertions (xsl:assert is XSLT 3.0), no accumulators.
        new("available_documents", "never: the runner has no network"),
        // S6 (packages): at level 30 the compiler picks the highest matching version (see the value rule); at level 20 there are no packages.
        new("package_version_resolution", "S6: packages exist at level 30 only", Level20Only: true),
        // xsl:assert exists from XSLT 3.0 on (S1): enabled at level 30, there is no xsl:assert to enable at level 20.
        new("enable_assertions", "S1 (xsl:assert), XSLT 3.0 only", Level20Only: true),
        // EX7: the engine has host extension functions (XsltCompilerOptions.ExtensionFunctions), but a W3C test names a vendor function
        // (Q{uri}name#arity) that the host must supply, and the runner registers none by default. The one suite test that needs one
        // (misc/catalog/catalog-010) needs Saxon's RELAX NG schema-report function, which the fixtures do not provide. With --extension-fixtures the
        // runner registers ExtensionFunctionFixtures and a value rule (ForXsltTransform(level, extensions)) satisfies the dependency per Q{uri}name#arity.
        new("extension-function", "host-supplied: the runner registers no functions by default (--extension-fixtures registers the fixtures; the vendor RELAX NG function of catalog-010 is not one of them)"),
        new("sweep_and_posture", "Phase 6 (streaming)"),
    ];

    public static SupportTable ForXsltTransform(int level) => ForXsltTransform(level, null);

    /// <summary>
    /// The profile at <paramref name="level"/>. With <paramref name="extensions"/> (the runner's fixture mode, <c>--extension-fixtures</c>) the
    /// <c>extension-function</c> dependency is decided by a value rule: satisfied exactly when the set registers <c>Q{uri}name#arity</c>.
    /// Without it (the default, and every baseline run) the dependency is unsupported whatever its value.
    /// </summary>
    public static SupportTable ForXsltTransform(int level, Xslt.XPath.Extensions.ExtensionFunctionSet? extensions, bool schema = false)
    {
        var t = new SupportTable { Level = level, Schema = schema };

        // Date and time formatting: the calendars are AD and ISO (an unknown designator falls back to AD with a [Calendar: AD] prefix),
        // the default calendar is AD. A test that requires another calendar (satisfied=true) is skipped; one that requires its absence
        // (satisfied=false, as format-date-en-033 does for CB) runs.
        t.ValueRules["supported_calendars_in_date_formatting_functions"] = v => v is "AD" or "ISO";
        t.ValueRules["default_calendar_in_date_formatting_functions"] = v => v == "AD";

        // xs:decimal is exact and unbounded (System.Decimal up to 28 digits, BigInteger beyond), so any digit count is met.
        t.ValueRules["maximum_number_of_decimal_digits"] = v => int.TryParse(v, out _);

        // Category data comes from .NET, not from the Unicode version the test was written for. The test is run when the engine's data is
        // the same or newer; where the newer data changes the expected result (misc/regex-classes, 28 tests), the failure is documented
        // as "Unicode data version" instead of the test being hidden.
        t.ValueRules["unicode-version"] = v => Version.TryParse(v, out var req) && req <= EngineUnicodeVersion;

        // Number and date words: English and German complete, Italian ordinals 1 to 10 (the one test that names Italian needs only those).
        t.ValueRules["languages_for_numbering"] = v => v is "en" or "de" or "it";
        t.ValueRules["default_language_for_numbering"] = v => v == "en";

        // Serialization: the default encoding is UTF-8; html output is HTML 4.01 (html-version is not accepted on xsl:output).
        t.ValueRules["default_output_encoding"] = v => string.Equals(v, "UTF-8", StringComparison.OrdinalIgnoreCase);
        t.ValueRules["default_html_version"] = v => v == "4";

        // Dates: negative years, years above 9999 and year zero (XML Schema 1.1 semantics: 0000 is 1 BCE) all work.
        t.ValueRules["year_component_values"] = v => v is "support negative year" or "support year above 9999" or "support year zero";

        // Packages (XSLT 3.0 level): when several versions of a package match an xsl:use-package, the highest one is used.
        if (level >= Applicability.Level30) { t.Configurable.Add("enable_assertions"); t.Configurable.Add("dynamic_evaluation"); }
        if (level >= Applicability.Level30) t.ValueRules["package_version_resolution"] = v => v is "highest_version" or "unspecified" or "lowest_version";   // the policy is chosen per test (TransformRequest.PackageVersionLowest)

        // Environment and not-yet-implemented features: see UnsupportedEntries.
        foreach (var e in UnsupportedEntries)
            if ((!e.Level30Only || level >= Applicability.Level30) && (!e.Level20Only || level < Applicability.Level30)) t.Unsupported.Add(e.Name);

        // Fixture mode (EX7): the value rule decides alone (a name with a rule is not looked up in Unsupported); an absent value is not satisfied.
        if (extensions != null)
        {
            var keys = ExtensionFunctionFixtures.DependencyKeys(extensions);
            t.ValueRules["extension-function"] = v => v != null && keys.Contains(v.Trim());
        }

        // Deliberately not listed (assumed supported): additional_normalization_form (all of NFD, NFKC, NFKD are .NET's), ordinal_scheme_name
        // (both "inflection" and "CLDR" names are accepted), combinations_for_numbering, namespace_axis, recognize_id_as_uri_fragment,
        // ignore_doc_failure, on-multiple-match (handled by the runner), disabling_output_escaping, backwards_compatibility, dtd,
        // unparsed_text_encoding (the passing tests give an explicit encoding or only ASCII data, so the engine's UTF-8 default is not at stake).
        return t;
    }
}
