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
    /// <summary>Dependency names ("feature" values or element names such as "unicode-version") the engine lacks.</summary>
    public HashSet<string> Unsupported { get; } = new(StringComparer.Ordinal);

    public bool IsSupported(Dependency d)
    {
        if (d.Type == "feature" && Applicability.ExcludedFeatures.Contains(d.Name)) return false;
        return !Unsupported.Contains(d.Name);
    }
}
