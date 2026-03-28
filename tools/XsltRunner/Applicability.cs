namespace XsltRunner;

/// <summary>
/// The buckets of the XSLT 2.0 plan. A is what a plain XSLT 2.0 engine can run; B needs an excluded optional feature; C allows only XSLT 3.0+;
/// D allows only XSLT 1.0; E has contradictory spec dependencies.
/// </summary>
public enum Bucket { A, B, C, D, E }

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

    /// <summary>Features that make a test non-applicable to a plain XSLT 2.0 processor when the test requires them (satisfied=true).</summary>
    public static readonly IReadOnlySet<string> ExcludedFeatures = new HashSet<string>(StringComparer.Ordinal)
    {
        "schema_aware", "streaming", "streaming-fallback", "higher_order_functions", "dynamic_evaluation",
        "xquery_invocation", "XPath_3.1", "XSD_1.1", "XML_1.1", "HTML5",
    };

    /// <summary>
    /// Classifies a test from its merged dependencies (test-set level followed by test-case level; both must hold, so the spec sets are
    /// intersected). A spec with satisfied="false" contributes the complement; unknown spec values are ignored.
    /// </summary>
    public static (Bucket Bucket, IReadOnlyList<string> ExcludedBy) Classify(IEnumerable<Dependency> merged)
    {
        int allowed = All;
        var excl = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var d in merged)
        {
            if (d.Type == "spec")
            {
                if (d.Value != null && Spec.TryGetValue(d.Value, out var s)) allowed &= d.Satisfied ? s : All & ~s;
            }
            else if (d.Satisfied && ExcludedFeatures.Contains(d.Name)) excl.Add(d.Name);
        }
        var list = excl.ToList();
        if ((allowed & V20) != 0) return (list.Count == 0 ? Bucket.A : Bucket.B, list);
        if ((allowed & V30) != 0) return (Bucket.C, list);
        if ((allowed & V10) != 0) return (Bucket.D, list);
        return (Bucket.E, list);
    }

    public static IEnumerable<Dependency> Merge(TestSet set, TestCase tc) => set.Dependencies.Concat(tc.Dependencies);

    public static string BucketReason(Bucket b, IReadOnlyList<string> excl) => b switch
    {
        Bucket.B => "bucket B: needs " + string.Join('+', excl),
        Bucket.C => "bucket C: XSLT 3.0 only",
        Bucket.D => "bucket D: XSLT 1.0 only",
        Bucket.E => "bucket E: contradictory spec dependencies",
        _ => "",
    };

    /// <summary>Why a bucket-A test must not run on this engine anyway (an optional dependency it lacks), or null.</summary>
    public static string? RuntimeSkipReason(IEnumerable<Dependency> merged, SupportTable support)
    {
        foreach (var d in merged)
        {
            if (d.Type == "spec") continue;
            if (support.IsSupported(d) != d.Satisfied) return $"dependency: {d.Name}{(d.Value != null && d.Type != "feature" ? "=" + d.Value : "")}{(d.Satisfied ? "" : " (absent required)")}";
        }
        return null;
    }
}

/// <summary>
/// The optional features and values the engine under test supports. Anything not listed in <see cref="Unsupported"/> is assumed supported,
/// except the features of <see cref="Applicability.ExcludedFeatures"/>, which a plain XSLT 2.0 engine never has. A test with
/// satisfied="true" runs only if the engine supports the dependency, a test with satisfied="false" only if it does not.
/// </summary>
public sealed class SupportTable
{
    /// <summary>Dependency names ("feature" values or element names such as "unicode-version") the engine lacks, whatever the value.</summary>
    public HashSet<string> Unsupported { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Dependency names whose support depends on the value (<c>maximum_number_of_decimal_digits</c>, <c>supported_calendars_...</c>).
    /// The rule receives the dependency's <c>value</c> (null when absent) and says whether the engine satisfies it. A name that has a rule is
    /// decided by the rule alone.
    /// </summary>
    public Dictionary<string, Func<string?, bool>> ValueRules { get; } = new(StringComparer.Ordinal);

    public bool IsSupported(Dependency d)
    {
        if (d.Type == "feature" && Applicability.ExcludedFeatures.Contains(d.Name)) return false;
        if (ValueRules.TryGetValue(d.Name, out var rule)) return rule(d.Value);
        return !Unsupported.Contains(d.Name);
    }

    /// <summary>The Unicode version of the character data the engine (that is, .NET) uses; see <see cref="ForXsltTransform"/>.</summary>
    public static readonly Version EngineUnicodeVersion = new(16, 0);

    /// <summary>
    /// The support profile of <c>src/Xslt.Transform</c>. Every line states what the engine really does (see docs/xslt-architecture.md and
    /// docs/xslt-support.md); dependencies that are not listed are assumed to be supported, which is what the passing tests confirm.
    /// </summary>
    public static SupportTable ForXsltTransform()
    {
        var t = new SupportTable();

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

        // Environment: the runner has no network, so the two W3C web pages are never available; there are no packages, no assertions
        // (xsl:assert is XSLT 3.0), no accumulators and no extension functions.
        foreach (var name in new[] { "available_documents", "package_version_resolution", "enable_assertions", "detect_accumulator_cycles", "extension-function", "sweep_and_posture" })
            t.Unsupported.Add(name);

        // Deliberately not listed (assumed supported): additional_normalization_form (all of NFD, NFKC, NFKD are .NET's), ordinal_scheme_name
        // (both "inflection" and "CLDR" names are accepted), combinations_for_numbering, namespace_axis, recognize_id_as_uri_fragment,
        // ignore_doc_failure, on-multiple-match (handled by the runner), disabling_output_escaping, backwards_compatibility, dtd,
        // unparsed_text_encoding (the passing tests give an explicit encoding or only ASCII data, so the engine's UTF-8 default is not at stake).
        return t;
    }
}
