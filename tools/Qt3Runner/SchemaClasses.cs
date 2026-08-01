namespace Qt3Runner;

/// <summary>
/// Classifies a test by the schema machinery it needs (the QT3 classes of docs/schema-design.md, section 2, in priority order).
/// Reporting only: the class is written to the <c>schema</c> column of results.csv and results.json and summarised in failures-summary.md;
/// it does not influence applicability or the baselines.
/// <list type="bullet">
/// <item><c>typed</c>: an environment source is validated (<c>validation="strict|lax"</c>)</item>
/// <item><c>import</c>: the <c>schemaImport</c> feature or an environment schema</item>
/// <item><c>validate</c>: the <c>schemaValidation</c> feature</item>
/// <item><c>static</c>: the <c>staticTyping</c> feature</item>
/// <item><c>xsd</c>: an <c>xsd-version</c> dependency</item>
/// </list>
/// </summary>
public static class SchemaClasses
{
    public static string Of(Catalog catalog, TestSet set, TestCase tc)
    {
        QtEnvironment? env = tc.InlineEnv;
        if (env == null && tc.EnvRef != null && !set.Environments.TryGetValue(tc.EnvRef, out env)) catalog.Environments.TryGetValue(tc.EnvRef, out env);

        if (env != null && (env.Sources.Any(IsValidated) || env.Collections.Any(c => c.Sources.Any(IsValidated)))) return "typed";
        var deps = set.Dependencies.Concat(tc.Dependencies).Where(d => d.Satisfied).ToList();
        bool Feature(string name) => deps.Any(d => d.Type == "feature" && d.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains(name));
        if (Feature("schemaImport") || env?.HasSchema == true) return "import";
        if (Feature("schemaValidation")) return "validate";
        if (Feature("staticTyping")) return "static";
        if (deps.Any(d => d.Type == "xsd-version")) return "xsd";
        return "";
    }

    private static bool IsValidated(EnvSource s) => s.Validation is "strict" or "lax";
}
