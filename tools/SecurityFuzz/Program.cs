using System.Globalization;
using Xslt;
using Xslt.XPath;

namespace SecurityFuzz;

public static class Program
{
    private const string Usage = """
        SecurityFuzz: hostile-input probes and a seeded fuzz harness for Xslt.XPath / Xslt.Transform / Xslt.XQuery (see docs/security.md, "Hostile-input tests and fuzzing")

        dotnet run -c Release --project tools/SecurityFuzz -- <command> [options]

          list                                         the probes
          probe   [--policy none|legacy|restricted|permissive] [--stack-kb 0] [--only a,b] [--skip a,b] [--depth N] [--include-known] [--quick]
                  runs the depth/size bombs one after the other, prints BEGIN/END lines, exit 0 when every result is allowed.
                  --stack-kb 0 runs on the main thread (the process default stack), N runs on a thread with an N KB stack.
                  A stack overflow kills this process: the last BEGIN without END names the culprit (that is what the tests rely on).
          fuzz    [--seed 1] [--seconds 60 | --iterations N] [--target all|xpath|xquery|xslt|xml] [--repo <repo root>] [--corpus <dir>]
                  [--crash-dir <dir>] [--case-timeout 15] [--verbose]
                  mutates seeds taken from the repo's test sources (and --corpus) and checks every outcome; exit 0 when clean, 1 on findings, 2 on usage errors.
                  Always run it under a hard timeout (the harness has its own, but a stack overflow or a native hang is outside its reach).
        """;

    public static int Main(string[] args)
    {
        if (args.Length == 0 || args[0] is "-h" or "--help") { Console.WriteLine(Usage); return 0; }
        var o = ParseOptions(args.Skip(1).ToArray());
        switch (args[0])
        {
            case "list":
                foreach (var p in Probes.All) Console.WriteLine($"{p.Group,-10} {p.Name,-36} depth={p.Depth} allowed={string.Join('|', p.Allowed)}");
                return 0;
            case "probe":
                return RunProbes(o);
            case "fuzz":
                return Fuzzer.Run(o);
            default:
                Console.Error.WriteLine(Usage);
                return 2;
        }
    }

    private static int RunProbes(Dictionary<string, string> o)
    {
        var policy = o.GetValueOrDefault("policy", "restricted") switch
        {
            "none" => (SecurityPolicy?)null,
            "legacy" => SecurityPolicy.Legacy,
            "permissive" => SecurityPolicy.Permissive,
            _ => SecurityPolicy.Restricted,
        };
        var only = o.TryGetValue("only", out var os) ? os.Split(',') : null;
        var skip = o.TryGetValue("skip", out var ss) ? ss.Split(',') : [];
        int? depth = o.TryGetValue("depth", out var ds) ? int.Parse(ds, CultureInfo.InvariantCulture) : null;
        int stackKb = o.TryGetValue("stack-kb", out var sk) ? int.Parse(sk, CultureInfo.InvariantCulture) : 0;
        bool includeKnown = o.ContainsKey("include-known"), quick = o.ContainsKey("quick");
        int failures = 0;
        void Body()
        {
            foreach (var p in Probes.All)
            {
                if (only != null && !only.Contains(p.Name)) continue;
                if (skip.Contains(p.Name)) continue;
                if (quick && p.Slow) continue;
                if (p.Known != null && !includeKnown) { Console.WriteLine($"SKIP {p.Name} known={p.Known}"); continue; }
                if (!Probes.Execute(p, depth is { } d && p.Depth > 1 ? Math.Min(d, p.Depth) : p.Depth, policy)) failures++;
            }
        }
        if (stackKb <= 0) Body();
        else { var t = new Thread(Body, stackKb * 1024); t.Start(); t.Join(); }
        Console.WriteLine(failures == 0 ? "ALL PASS" : $"FAILURES {failures}");
        return failures == 0 ? 0 : 1;
    }

    internal static Dictionary<string, string> ParseOptions(string[] args)
    {
        var d = new Dictionary<string, string>();
        for (int i = 0; i < args.Length; i++)
            if (args[i].StartsWith("--")) d[args[i][2..]] = i + 1 < args.Length && !args[i + 1].StartsWith("--") ? args[++i] : "true";
        return d;
    }
}
