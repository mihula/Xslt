using System.Globalization;
using System.Runtime.InteropServices;

namespace Benchmarks;

public static class Program
{
    private const string Usage = """
        Benchmarks: measure-only benchmark and stress harness for Xslt.XPath / Xslt.Transform (see docs/benchmarking.md)

        dotnet run -c Release --project tools/Benchmarks -- <command> [options]

          run       [--filter a,b] [--group g] [--scale 1] [--budget 1.5] [--max-iter 25] [--big-mb 0] [--out results.json]
          quick     [--compare] [--update-baseline] [--baseline f.json] [--threshold 0.05] [--floor 4096] [--out r.json] [--policy permissive|legacy|restricted] [--steps] [--gate [--margin 0.005]]
                    quick per-merge profile (allocation gate, exit 1 on regression or failure); --gate runs Permissive and Restricted in one process and fails when Restricted allocates more than --margin above Permissive (no baseline file involved)
          compare-quick <baseline-quick.json> <new.json> [--threshold 0.05] [--floor 4096]   compare two saved quick runs
          list      [--scale 1]
          compare   <baseline.json> <new.json> [--threshold 0.25] [--metric both|alloc|time]   exit code 1 on regressions
          budget    [--rounds 21] [--scale 1] [--filter a,b] [--no-clock] [--policy permissive|legacy|restricted] [--no-warmup]   opt-in profile (not part of quick): ExecutionBudget overhead ON vs OFF, target below 3 percent
          ext       [--calls 1000000] [--rounds 7]   opt-in profile (not part of quick): host extension functions (EX9): per-call time and allocation versus built-ins, Warmup, start-up of N functions, concurrency
          perf      [--rounds 5] [--out f.json] [--against f.json] [--tolerance 0.10] [--scenario-tolerance 0.5] [--policy p] [--any-machine]   time gate (not part of quick): minimum over rounds, summed, against a file of the same machine
          allocprofile --filter <quick scenario>[,..] [--rounds 20] [--top 18]   opt-in (not part of quick): sampled allocation by type (GCAllocationTick), to choose what to optimise
          generate  --kind invoice|flat|deep|wide --mb 100 [--dir <temp>] [--seed 42] [--depth 1000]
        """;

    public static int Main(string[] args)
    {
        if (args.Length == 0 || args[0] is "-h" or "--help") { Console.WriteLine(Usage); return 0; }
        var cmd = args[0];
        var opts = ParseOptions(args.Skip(1).ToArray(), out var positional);
        int rc = 0;
        // Deep recursion scenarios need a large stack; run everything on one big-stack thread.
        var t = new Thread(() => rc = Dispatch(cmd, opts, positional), 1 << 30);
        t.Start(); t.Join();
        return rc;
    }

    private static int Dispatch(string cmd, Dictionary<string, string> o, List<string> pos)
    {
        double D(string k, double d) => o.TryGetValue(k, out var v) ? double.Parse(v, CultureInfo.InvariantCulture) : d;
        switch (cmd)
        {
            case "list":
                foreach (var s in Scenarios.All(D("scale", 1), 0)) Console.WriteLine($"{s.Group,-10} {s.Name}");
                return 0;
            case "compare":
                if (pos.Count != 2) { Console.Error.WriteLine("compare needs <baseline.json> <new.json>"); return 2; }
                return Compare.Run(pos[0], pos[1], D("threshold", 0.25), o.GetValueOrDefault("metric", "both")) > 0 ? 1 : 0;
            case "quick":
                return Quick.Run(o);
            case "compare-quick":
                if (pos.Count != 2) { Console.Error.WriteLine("compare-quick needs <baseline.json> <new.json>"); return 2; }
                return Compare.RunQuick(pos[0], BaselineFile.Load(pos[1]), D("threshold", 0.05), (long)D("floor", 4096)) > 0 ? 1 : 0;
            case "budget":
                return BudgetOverhead.Run(o);
            case "perf":
                return Perf.Run(o);
            case "allocprofile":
                return AllocProfile.Run(o);
            case "ext":
                return ExtensionBench.Run(o);
            case "generate":
            {
                var kind = o.GetValueOrDefault("kind", "flat");
                var dir = o.GetValueOrDefault("dir", Path.Combine(Path.GetTempPath(), "xslt-bench-data"));
                Directory.CreateDirectory(dir);
                var mb = D("mb", 10);
                var path = Path.Combine(dir, $"{kind}-{mb.ToString(CultureInfo.InvariantCulture)}mb.xml");
                var size = Generator.WriteFile(kind, (long)(mb * 1_000_000), path, (int)D("seed", 42), (int)D("depth", 1000));
                Console.WriteLine($"{path}  {size / 1_000_000.0:F1} MB");
                return 0;
            }
            case "run":
                return Run(o, D);
            default:
                Console.Error.WriteLine(Usage);
                return 2;
        }
    }

    private static int Run(Dictionary<string, string> o, Func<string, double, double> d)
    {
        double scale = d("scale", 1);
        var all = Scenarios.All(scale, (long)(d("big-mb", 0) * 1_000_000));
        var filters = o.TryGetValue("filter", out var f) ? f.Split(',', StringSplitOptions.RemoveEmptyEntries) : [];
        var selected = all.Where(s => (filters.Length == 0 || filters.Any(x => s.Name.Contains(x, StringComparison.OrdinalIgnoreCase)))
                                      && (!o.TryGetValue("group", out var g) || s.Group == g)).ToList();
        double budget = d("budget", 1.5);
        int maxIter = (int)d("max-iter", 25);
        var file = new BaselineFile
        {
            Created = DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'"),
            Machine = $"{Environment.ProcessorCount} cores, {RuntimeInformation.OSDescription.Trim()}, {RuntimeInformation.FrameworkDescription}, workstation non-concurrent GC",
            Scale = scale,
        };
        Console.WriteLine($"{"scenario",-36} {"iter",4} {"median ms",11} {"min ms",10} {"alloc KB",11} {"gc0/1/2",9} {"peakWS MB",9}");
        foreach (var s in selected)
        {
            var r = Harness.Measure(s, budget, maxIter);
            file.Results.Add(r);
            Console.WriteLine(r.Ok
                ? $"{r.Name,-36} {r.Iterations,4} {r.MedianMs,11:F2} {r.MinMs,10:F2} {r.AllocBytes / 1024.0,11:F0} {r.Gen0 + "/" + r.Gen1 + "/" + r.Gen2,9} {r.PeakWsMb,9:F0}"
                : $"{r.Name,-36} FAILED  {r.Error}");
            GC.Collect();
        }
        Console.WriteLine();
        Console.WriteLine("Top 10 by median time:");
        foreach (var r in file.Results.Where(r => r.Ok).OrderByDescending(r => r.MedianMs).Take(10)) Console.WriteLine($"  {r.Name,-36} {r.MedianMs,11:F1} ms");
        Console.WriteLine("Top 10 by allocated bytes:");
        foreach (var r in file.Results.Where(r => r.Ok).OrderByDescending(r => r.AllocBytes).Take(10)) Console.WriteLine($"  {r.Name,-36} {r.AllocBytes / 1048576.0,11:F1} MB");
        if (o.TryGetValue("out", out var outPath)) { file.Save(outPath); Console.WriteLine($"Saved {outPath}"); }
        return 0;
    }

    private static readonly HashSet<string> Flags = ["compare", "update-baseline", "no-clock", "steps", "no-warmup", "help", "gate"];

    private static Dictionary<string, string> ParseOptions(string[] args, out List<string> positional)
    {
        positional = [];
        var d = new Dictionary<string, string>();
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i].StartsWith("--"))
            {
                var key = args[i][2..];
                // a flag never consumes the next argument (it used to: `--no-clock --filter x` lost the filter)
                d[key] = !Flags.Contains(key) && i + 1 < args.Length && !args[i + 1].StartsWith("--") ? args[++i] : "true";
            }
            else positional.Add(args[i]);
        }
        return d;
    }
}
