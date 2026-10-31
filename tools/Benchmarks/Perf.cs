using System.Globalization;
using System.Runtime.InteropServices;

namespace Benchmarks;

/// <summary>
/// <c>perf</c>: the time gate (performance track item 5). The quick profile is deterministic in allocation but its single timings are noisy (1 to 60 ms per scenario, 3 iterations, a spread of
/// 25 percent on average and 80 percent at worst between two idle runs). The per-scenario time is therefore never a verdict. What is stable enough is the minimum over several complete rounds,
/// summed over the scenarios, compared with a file taken on the same machine a few minutes earlier:
/// <code>
/// perf --rounds 5 --out before.json                         (on the old build)
/// perf --rounds 5 --against before.json [--tolerance 0.10]   (on the new build: exit 1 when the summed minima are more than 10 percent slower)
/// </code>
/// Scenarios under <see cref="MinScenarioMs"/> are left out of the sum (timer and scheduler noise dominate them). Scenarios more than <c>--scenario-tolerance</c> (default 0.5) slower are listed as warnings.
/// A file from another machine is refused (<c>--any-machine</c> overrides): timings do not travel. It is a gate for a quiet machine; it is not part of <c>quick</c>, whose allocation verdict stays the per-merge gate.
/// </summary>
internal static class Perf
{
    private const double MinScenarioMs = 1.0;

    public static int Run(Dictionary<string, string> o)
    {
        int rounds = o.TryGetValue("rounds", out var r) ? int.Parse(r, CultureInfo.InvariantCulture) : 5;
        double tolerance = o.TryGetValue("tolerance", out var t) ? double.Parse(t, CultureInfo.InvariantCulture) : 0.10;
        double scenarioTolerance = o.TryGetValue("scenario-tolerance", out var st) ? double.Parse(st, CultureInfo.InvariantCulture) : 0.5;
        var policyName = o.GetValueOrDefault("policy", "permissive").ToLowerInvariant();
        if (!Data.TryParsePolicy(policyName, out var policy)) { Console.Error.WriteLine("--policy must be permissive, legacy or restricted"); return 2; }
        Data.Policy = policy;

        var best = new Dictionary<string, ScenarioResult>();
        for (int round = 1; round <= rounds; round++)
        {
            var file = new BaselineFile();
            Quick.Collect(file, policyName, false);
            foreach (var s in file.Results.Where(x => x.Ok))
                if (!best.TryGetValue(s.Name, out var b) || s.MinMs < b.MinMs) best[s.Name] = s;
            Console.WriteLine($"round {round}/{rounds}: summed minima so far {Sum(best.Values):F1} ms");
        }
        var result = new BaselineFile
        {
            Created = DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'"),
            Machine = $"{Environment.ProcessorCount} cores, {RuntimeInformation.OSDescription.Trim()}, {RuntimeInformation.FrameworkDescription}",
            Scale = Quick.Scale, Profile = "perf", Policy = policyName == "permissive" ? null : policyName, Commit = Quick.CurrentCommit(),
            Results = best.Values.ToList(),
        };
        if (o.TryGetValue("out", out var outPath)) { result.Save(outPath); Console.WriteLine($"Saved {outPath}"); }
        if (!o.TryGetValue("against", out var basePath)) return 0;

        var bf = BaselineFile.Load(basePath);
        if (bf.Profile != "perf") { Console.Error.WriteLine($"{basePath} is not a perf file (profile {bf.Profile ?? "none"}); take one with: perf --out"); return 2; }
        if ((bf.Policy ?? "permissive") != policyName) { Console.Error.WriteLine($"{basePath} was taken under policy {bf.Policy ?? "permissive"}, this run is {policyName}"); return 2; }
        if (bf.Machine != result.Machine && !o.ContainsKey("any-machine")) { Console.Error.WriteLine($"{basePath} was taken on another machine ({bf.Machine}); timings do not travel (--any-machine to compare anyway)"); return 2; }

        var old = bf.Results.ToDictionary(x => x.Name);
        double sumOld = 0, sumNew = 0;
        Console.WriteLine($"\n{"scenario",-36} {"before ms",10} {"after ms",10} {"ratio",7}");
        foreach (var n in result.Results.OrderBy(x => x.Name))
        {
            if (!old.TryGetValue(n.Name, out var p)) { Console.WriteLine($"{n.Name,-36} (new scenario)"); continue; }
            double ratio = n.MinMs / Math.Max(p.MinMs, 0.001);
            bool counted = Math.Max(p.MinMs, n.MinMs) >= MinScenarioMs;
            if (counted) { sumOld += p.MinMs; sumNew += n.MinMs; }
            if (ratio > 1 + scenarioTolerance || ratio < 1 - scenarioTolerance)
                Console.WriteLine($"{n.Name,-36} {p.MinMs,10:F2} {n.MinMs,10:F2} {ratio,7:F2}  {(counted ? (ratio > 1 ? "slower (warning)" : "faster") : "under 1 ms, not counted")}");
        }
        double agg = sumNew / Math.Max(sumOld, 0.001);
        Console.WriteLine($"\nsummed minima over {result.Results.Count(x => old.ContainsKey(x.Name) && Math.Max(old[x.Name].MinMs, x.MinMs) >= MinScenarioMs)} scenarios of at least {MinScenarioMs} ms: {sumOld:F1} ms before, {sumNew:F1} ms after, ratio {agg:F3} (tolerance {1 + tolerance:F2})");
        if (agg > 1 + tolerance) { Console.WriteLine("TIME REGRESSION"); return 1; }
        Console.WriteLine("time gate ok");
        return 0;
    }

    private static double Sum(IEnumerable<ScenarioResult> rs) => rs.Where(x => x.MinMs >= MinScenarioMs).Sum(x => x.MinMs);
}
