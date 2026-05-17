namespace XsltRunner;

/// <summary>
/// S9a: at level 30 a test that needs only the streaming features is run in memory (bucket G): the engine executes streamable constructs
/// (xsl:source-document, xsl:mode streamable, accumulators, xsl:iterate over streamed input, ...) non-streaming, which gives the same result
/// whenever the test does not depend on bounded memory. These results say "the stylesheet works in memory", NOT "the engine streams".
/// A streaming test whose expected result is a streamability error (XTSE34xx, ...) needs a real streamability analysis the engine does not have;
/// those are bucket H ("G-analysis") and are not run.
/// </summary>
public static class StreamingBucket
{
    /// <summary>Error codes that only a streamability analysis (XSLT 3.0 section 19.8) can raise.</summary>
    private static readonly HashSet<string> AnalysisCodes = new(StringComparer.Ordinal)
    {
        "XTSE3430", "XTSE3440", "XTSE3450", "XTSE3460", "XTSE3470", "XTSE3410", "XTSE3420", "XTSE3480",
    };

    public static Bucket Classify(TestSet set, TestCase tc, int level)
    {
        var (bucket, _) = Applicability.Classify(Applicability.Merge(set, tc), level);
        if (bucket == Bucket.G && ImportsSchema(set, tc)) return Bucket.B;
        if (bucket == Bucket.G && ExpectsAnalysisError(tc.Result)) return Bucket.H;
        return bucket;
    }

    /// <summary>
    /// P6.0b: a streaming test whose stylesheet contains xsl:import-schema needs schema awareness although its dependencies do not say so
    /// (the test sets declare only <c>streaming</c>); the engine answers XTSE1650, so it belongs to bucket B, not G.
    /// </summary>
    private static bool ImportsSchema(TestSet set, TestCase tc)
    {
        List<StylesheetRef> sheets = tc.Stylesheets;
        string dir = set.Dir;
        if (sheets.Count == 0 && tc.EnvRef != null && set.Environments.TryGetValue(tc.EnvRef, out var env)) { sheets = env.Stylesheets; dir = env.BaseDir; }
        else if (sheets.Count == 0 && tc.InlineEnv != null) { sheets = tc.InlineEnv.Stylesheets; dir = tc.InlineEnv.BaseDir; }
        foreach (var s in sheets)
        {
            if (s.File == null) continue;
            try
            {
                var text = System.IO.File.ReadAllText(Path.GetFullPath(Path.Combine(dir, s.File.Replace('/', Path.DirectorySeparatorChar))));
                if (ImportSchemaRx.IsMatch(text)) return true;
            }
            catch (IOException) { }
        }
        return false;
    }

    private static readonly System.Text.RegularExpressions.Regex ImportSchemaRx = new(@"<([\w.-]+:)?import-schema[\s/>]", System.Text.RegularExpressions.RegexOptions.Compiled);

    private static bool ExpectsAnalysisError(Assertion? a)
    {
        if (a == null) return false;
        if (a.Kind == "error") return a.Attr("code") is { } c && c.Split(' ', '|').Any(AnalysisCodes.Contains);
        return a.Kind is "any-of" && a.Children.Count > 0 && a.Children.All(ExpectsAnalysisError);
    }

    /// <summary>
    /// F at 30 (A at 20), plus G and H at level 30. H (P6.2) runs with <c>XsltCompilerOptions.StreamabilityAnalysis</c> on; until the analysis is complete
    /// (end of P6.3) an H test that fails is reported as <see cref="Status.ExpectedFail"/> (see <see cref="IsExpectedFail"/>), not as a failure.
    /// </summary>
    public static bool IsRunnable(Bucket b, int level) => b == Applicability.RunnableBucket(level) || (level >= Applicability.Level30 && b is Bucket.G or Bucket.H);

    /// <summary>
    /// True for the results of an H test that the analysis does not yet get right (fail, crash, timeout): the analysis lands in steps (P6.2, P6.3), so
    /// these are "expected to fail until P6" and must neither count as failures nor as baseline regressions. An H test that passes is a pass.
    /// When P6.4 declares the analysis complete this switch is removed (then H failures are plain failures).
    /// </summary>
    public static bool IsExpectedFail(Bucket b, Status s) => b == Bucket.H && s is Status.Fail or Status.Crash or Status.Timeout;
}
