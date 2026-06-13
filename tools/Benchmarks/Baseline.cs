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
}

public sealed class BaselineFile
{
    public int Format { get; set; } = 1;
    public string Created { get; set; } = "";
    public string Machine { get; set; } = "";
    public double Scale { get; set; } = 1;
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

    private static double Ratio(double a, double b) => a <= 0 ? (b <= 0 ? 1 : double.PositiveInfinity) : b / a;
}
