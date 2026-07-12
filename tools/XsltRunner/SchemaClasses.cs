namespace XsltRunner;

/// <summary>
/// Classifies a test by the schema machinery it needs (docs/schema-design.md, section 2). Reporting only: the class is written to the
/// <c>schema</c> column of results.csv and results.json and summarised in failures-summary.md; it does not influence applicability,
/// buckets or the baselines. A dependency with <c>satisfied="false"</c> (the test expects a basic processor) does not count.
/// <list type="bullet">
/// <item><c>xsd11</c>: the <c>XSD_1.1</c> dependency</item>
/// <item><c>typed</c>: an environment source is validated (<c>validation="strict|lax"</c>)</item>
/// <item><c>import</c>: the environment carries a <c>schema</c></item>
/// <item><c>aware</c>: the <c>schema_aware</c> dependency alone (the stylesheet imports its own schema)</item>
/// </list>
/// </summary>
public static class SchemaClasses
{
    public static string Of(TestSet set, TestCase tc)
    {
        XsltEnvironment? env = tc.InlineEnv;
        if (env == null && tc.EnvRef != null) set.Environments.TryGetValue(tc.EnvRef, out env);

        var deps = set.Dependencies.Concat(tc.Dependencies).Where(d => d.Satisfied).ToList();
        if (deps.Any(d => d.Name == "XSD_1.1")) return "xsd11";
        if (env != null && (env.Sources.Any(IsValidated) || env.Collections.Any(c => c.Sources.Any(IsValidated)))) return "typed";
        if (env?.HasSchema == true) return "import";
        if (deps.Any(d => d.Name == "schema_aware")) return "aware";
        return "";
    }

    private static bool IsValidated(EnvSource s) => s.Validation is "strict" or "lax";
}
