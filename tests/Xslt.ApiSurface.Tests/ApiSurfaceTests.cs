using System.Text;

namespace Xslt.ApiSurface.Tests;

/// <summary>
/// Compares the public surface of each shipped assembly with the committed baseline <c>api-baseline/&lt;assembly&gt;.txt</c>.
/// To accept an intended change, regenerate the baselines and review the diff in git:
/// <c>XSLT_API_UPDATE=1 dotnet test tests/Xslt.ApiSurface.Tests</c> (PowerShell: <c>$env:XSLT_API_UPDATE=1; dotnet test tests/Xslt.ApiSurface.Tests</c>).
/// </summary>
public class ApiSurfaceTests
{
    public static TheoryData<string> Assemblies => new() { "Xslt.XPath", "Xslt.Schema", "Xslt.XQuery", "Xslt.Transform" };

    private static System.Reflection.Assembly Load(string name) => name switch
    {
        "Xslt.XPath" => typeof(Xslt.XPath.Evaluation.XPathExpression).Assembly,
        "Xslt.Schema" => typeof(Xslt.Schema.XsdSchemaSet).Assembly,
        "Xslt.XQuery" => typeof(Xslt.XQuery.XQueryCompiler).Assembly,
        "Xslt.Transform" => typeof(Xslt.Transform.XsltCompiler).Assembly,
        _ => throw new ArgumentException(name),
    };

    private static string BaselineDirectory()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "Xslt.slnx")))
                return Path.Combine(dir.FullName, "tests", "Xslt.ApiSurface.Tests", "api-baseline");
        throw new InvalidOperationException("Xslt.slnx not found above " + AppContext.BaseDirectory);
    }

    [Theory]
    [MemberData(nameof(Assemblies))]
    public void PublicSurfaceMatchesBaseline(string assemblyName)
    {
        var actual = ApiDump.Dump(Load(assemblyName));
        var path = Path.Combine(BaselineDirectory(), assemblyName + ".txt");

        if (Environment.GetEnvironmentVariable("XSLT_API_UPDATE") == "1")
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, actual, new UTF8Encoding(false));
            return;
        }

        Assert.True(File.Exists(path), $"Baseline {path} is missing. Create it with XSLT_API_UPDATE=1 dotnet test tests/Xslt.ApiSurface.Tests");
        var expected = File.ReadAllText(path).Replace("\r\n", "\n");
        if (expected == actual) return;

        var exp = expected.Split('\n', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
        var act = actual.Split('\n', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
        var removed = exp.Except(act).OrderBy(s => s, StringComparer.Ordinal).ToList();
        var added = act.Except(exp).OrderBy(s => s, StringComparer.Ordinal).ToList();

        var sb = new StringBuilder();
        sb.Append($"The public API of {assemblyName} differs from {path}: {removed.Count} line(s) removed or changed, {added.Count} added.\n");
        sb.Append("If the change is intended, regenerate the baseline and commit it with the change:\n");
        sb.Append("  XSLT_API_UPDATE=1 dotnet test tests/Xslt.ApiSurface.Tests      (PowerShell: $env:XSLT_API_UPDATE=1; dotnet test tests/Xslt.ApiSurface.Tests)\n");
        const int Max = 60;
        foreach (var l in removed.Take(Max)) sb.Append("- ").Append(l).Append('\n');
        if (removed.Count > Max) sb.Append($"- ... {removed.Count - Max} more\n");
        foreach (var l in added.Take(Max)) sb.Append("+ ").Append(l).Append('\n');
        if (added.Count > Max) sb.Append($"+ ... {added.Count - Max} more\n");
        Assert.Fail(sb.ToString());
    }

    [Fact]
    public void DumpIsDeterministic()
    {
        var asm = Load("Xslt.XPath");
        Assert.Equal(ApiDump.Dump(asm), ApiDump.Dump(asm));
    }
}
