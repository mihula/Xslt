using System.Text.Json;
using System.Text.Json.Serialization;

namespace Benchmarks;

public sealed class ScenarioResult
{
    public string Name { get; set; } = "";
    public string Group { get; set; } = "";
    public bool Ok { get; set; } = true;
    public string? Error { get; set; }
    public int Iterations { get; set; }
    public double MedianMs { get; set; }
    public double MinMs { get; set; }
    /// <summary>Bytes allocated per iteration (all threads, median over the measured iterations).</summary>
    public long AllocBytes { get; set; }
    /// <summary>GC collections per iteration (rounded average).</summary>
    public int Gen0 { get; set; }
    public int Gen1 { get; set; }
    public int Gen2 { get; set; }
    /// <summary>Process peak working set after this scenario (cumulative, so it only grows over a run), in MB.</summary>
    public double PeakWsMb { get; set; }
    /// <summary>Steps (ExecutionBudget ticks) one iteration consumes; set only by <c>quick --steps</c>, null for scenarios that never run a transformation.</summary>
    public long? Steps { get; set; }
}

public sealed class BaselineFile
{
    public int Format { get; set; } = 1;
    public string Created { get; set; } = "";
    public string Machine { get; set; } = "";
    public double Scale { get; set; } = 1;
    /// <summary>Set for the quick profile ("quick"); null for a full run.</summary>
    public string? Profile { get; set; }
    /// <summary>Security policy the scenarios ran under ("legacy", "restricted"); null means permissive (the original baselines).</summary>
    public string? Policy { get; set; }
    /// <summary>Git commit the numbers were taken from (quick profile baseline).</summary>
    public string? Commit { get; set; }
    public List<ScenarioResult> Results { get; set; } = [];

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };
    public void Save(string path) => File.WriteAllText(path, JsonSerializer.Serialize(this, Json));
    public static BaselineFile Load(string path) => JsonSerializer.Deserialize<BaselineFile>(File.ReadAllText(path), Json) ?? throw new InvalidDataException(path);
}

public static class Compare
{
    /// <summary>Prints a comparison and returns the number of regressions (time or allocation beyond the threshold).</summary>
    public static int Run(string basePath, string newPath, double threshold, string metric = "both")
    {
        var b = BaselineFile.Load(basePath).Results.ToDictionary(r => r.Name);
        var n = BaselineFile.Load(newPath);
        int regressions = 0;
        Console.WriteLine($"{"scenario",-36} {"base ms",10} {"new ms",10} {"time",8} {"base KB",11} {"new KB",11} {"alloc",8}  verdict");
        foreach (var r in n.Results)
        {
            if (!b.TryGetValue(r.Name, out var o)) { Console.WriteLine($"{r.Name,-36} (new scenario)"); continue; }
            if (!o.Ok || !r.Ok) { Console.WriteLine($"{r.Name,-36} {(r.Ok ? "ok" : "FAILED: " + r.Error)}"); if (o.Ok && !r.Ok) regressions++; continue; }
            // Noise floors: ignore changes under 2 ms or 64 KB in absolute terms.
            double t = Ratio(o.MedianMs, r.MedianMs), a = Ratio(o.AllocBytes, r.AllocBytes);
            bool slow = metric != "alloc" && t > 1 + threshold && r.MedianMs - o.MedianMs > 2;
            bool fat = metric != "time" && a > 1 + threshold && r.AllocBytes - o.AllocBytes > 64 * 1024;
            string verdict = slow && fat ? "REGRESSION time+alloc" : slow ? "REGRESSION time" : fat ? "REGRESSION alloc" : t < 1 - threshold || a < 1 - threshold ? "improved" : "ok";
            if (slow || fat) regressions++;
            Console.WriteLine($"{r.Name,-36} {o.MedianMs,10:F2} {r.MedianMs,10:F2} {t,8:P0} {o.AllocBytes / 1024.0,11:F0} {r.AllocBytes / 1024.0,11:F0} {a,8:P0}  {verdict}");
        }
        foreach (var o in b.Values.Where(o => n.Results.All(r => r.Name != o.Name))) Console.WriteLine($"{o.Name,-36} (missing in new run)");
        Console.WriteLine($"{regressions} regression(s) beyond {threshold:P0}.");
        return regressions;
    }

    /// <summary>
    /// Quick-profile gate: a regression is an allocation increase beyond <paramref name="threshold"/> and <paramref name="floorBytes"/>. Time ratios (above 2x and 2 ms) are warnings only.
    /// Prints the scenarios that changed (before, after, delta) and returns the number of regressions.
    /// </summary>
    public static int RunQuick(string basePath, BaselineFile n, double threshold, long floorBytes)
    {
        if (!File.Exists(basePath)) { Console.Error.WriteLine($"baseline not found: {basePath}"); return 1; }
        var bf = BaselineFile.Load(basePath);
        var b = bf.Results.ToDictionary(r => r.Name);
        Console.WriteLine($"baseline: commit {bf.Commit ?? "?"}, {bf.Created}, {bf.Machine}");
        Console.WriteLine($"{"scenario",-36} {"before KB",11} {"after KB",11} {"delta %",8}  verdict");
        int regressions = 0, warnings = 0, unchanged = 0;
        long sumB = 0, sumA = 0;
        foreach (var r in n.Results)
        {
            if (!b.TryGetValue(r.Name, out var o)) { Console.WriteLine($"{r.Name,-36} (new scenario, not in baseline)"); continue; }
            if (!r.Ok) { Console.WriteLine($"{r.Name,-36} FAILED: {r.Error}"); regressions++; continue; }
            if (!o.Ok) continue;
            sumB += o.AllocBytes; sumA += r.AllocBytes;
            double a = Ratio(o.AllocBytes, r.AllocBytes);
            bool fat = a > 1 + threshold && r.AllocBytes - o.AllocBytes > floorBytes;
            bool slow = o.MedianMs > 0 && r.MedianMs / o.MedianMs > 2 && r.MedianMs - o.MedianMs > 2;
            string verdict = fat ? "REGRESSION alloc" : a < 1 - threshold && o.AllocBytes - r.AllocBytes > floorBytes ? "improved" : "ok";
            if (slow) { verdict += $" (time warning {r.MedianMs / o.MedianMs:F1}x, noise?)"; warnings++; }
            if (fat) regressions++;
            if (r.AllocBytes != o.AllocBytes || slow)
                Console.WriteLine($"{r.Name,-36} {o.AllocBytes / 1024.0,11:F1} {r.AllocBytes / 1024.0,11:F1} {(a - 1) * 100,8:F2}  {verdict}");
            else unchanged++;
        }
        foreach (var o in b.Values.Where(o => n.Results.All(r => r.Name != o.Name))) Console.WriteLine($"{o.Name,-36} (missing in new run)");
        Console.WriteLine($"{"TOTAL allocated",-36} {sumB / 1024.0,11:F1} {sumA / 1024.0,11:F1} {(sumB > 0 ? (sumA / (double)sumB - 1) * 100 : 0),8:F2}");
        Console.WriteLine($"{regressions} allocation regression(s) beyond {threshold:P0} (floor {floorBytes} B); {unchanged} scenario(s) byte-identical (not listed); {warnings} time warning(s), informational only.");
        return regressions;
    }

    private static double Ratio(double a, double b) => a <= 0 ? (b <= 0 ? 1 : double.PositiveInfinity) : b / a;
}
