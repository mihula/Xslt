using System.Diagnostics;
using System.Globalization;
using System.Text;
using Xslt.Transform;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Security;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;
using Xslt.XQuery;
using Xslt.XPath;

namespace SecurityFuzz;

/// <summary>
/// Seeded, deterministic mutation fuzzer. Every case runs on a worker thread with a large stack under a security policy with limits; the outcome must be
/// success or an <see cref="XPathErrorException"/> with an error code. Anything else (a NullReferenceException, an OutOfMemoryException, a hang beyond the
/// case timeout, ...) is a finding: its input is written to the crash directory (current-case.txt in UTF-16 so that lone surrogates survive, findings as lossy UTF-8). A stack overflow ends the process; the case that was running is in
/// <c>current-case.txt</c> there. The same seed and iteration count give the same cases.
/// </summary>
internal static class Fuzzer
{
    private sealed record Finding(string Key, string Kind, string Target, long Iteration, string Detail, string Input);

    private static readonly SecurityLimits FuzzLimits = new()
    {
        MaxEntityCharacters = 1_000_000, MaxExpressionDepth = 500, MaxSteps = 2_000_000, WallClockTimeout = TimeSpan.FromSeconds(3), MaxStringLength = 5_000_000, MaxSequenceLength = 2_000_000,
        MaxOutputCharacters = 10_000_000, RegexMatchTimeout = TimeSpan.FromSeconds(1), MaxMessages = 100, MaxMessageCharacters = 100_000, MaxNestedTransforms = 3,
    };

    private static readonly SecurityPolicy[] Policies =
    [
        // permissive reads (no network), no file writes, dynamic evaluation on, limits on
        SecurityPolicy.Permissive with { Limits = FuzzLimits, Write = new UriPolicy { Files = FileAccessMode.Deny } },
        // the secure preset with budgets and the dynamic features switched on, so that the nested-run paths are exercised too
        SecurityPolicy.Restricted with { Limits = FuzzLimits, Features = SecurityFeatures.DynamicEvaluation | SecurityFeatures.FnTransform },
        // the secure preset as shipped (dynamic features off)
        SecurityPolicy.Restricted with { Limits = FuzzLimits },
    ];

    private static readonly string IdentitySheet = Probes.Sheet("<xsl:copy-of select=\".\"/>");

    public static int Run(Dictionary<string, string> o)
    {
        long seed = long.Parse(o.GetValueOrDefault("seed", "1"), CultureInfo.InvariantCulture);
        double seconds = o.TryGetValue("seconds", out var s) ? double.Parse(s, CultureInfo.InvariantCulture) : o.ContainsKey("iterations") ? double.MaxValue : 60;
        long maxIterations = o.TryGetValue("iterations", out var it) ? long.Parse(it, CultureInfo.InvariantCulture) : long.MaxValue;
        string target = o.GetValueOrDefault("target", "all");
        bool verbose = o.ContainsKey("verbose");
        double caseTimeout = double.Parse(o.GetValueOrDefault("case-timeout", "15"), CultureInfo.InvariantCulture);
        string crashDir = o.GetValueOrDefault("crash-dir", Path.Combine(Path.GetTempPath(), "securityfuzz-crashes"));
        Directory.CreateDirectory(crashDir);
        string currentFile = Path.Combine(crashDir, "current-case.txt");
        string[] targets = target == "all" ? ["xpath", "xquery", "xslt", "xml"] : target.Split(',');

        var rng = new Random(unchecked((int)seed) ^ (int)(seed >> 32));
        string? repo = Corpus.FindRepoRoot(o.GetValueOrDefault("repo"));
        if (repo == null) Console.WriteLine("warning: repo root not found, using the built-in seeds only (pass --repo)");
        var corpus = Corpus.Load(repo, o.GetValueOrDefault("corpus"), new Random(12345), verbose: true);   // fixed shuffle: the seed corpus does not depend on --seed
        Console.WriteLine($"seed={seed} seconds={(seconds == double.MaxValue ? "-" : seconds.ToString(CultureInfo.InvariantCulture))} iterations={(maxIterations == long.MaxValue ? "-" : maxIterations.ToString(CultureInfo.InvariantCulture))} targets={string.Join(',', targets)} crash-dir={crashDir}");

        var findings = new Dictionary<string, Finding>();
        var counts = new Dictionary<string, long>();
        var codes = new Dictionary<string, long>();
        int abandoned = 0;
        var clock = Stopwatch.StartNew();
        long iter = 0;
        for (; iter < maxIterations && clock.Elapsed.TotalSeconds < seconds; iter++)
        {
            string tgt = targets[rng.Next(targets.Length)];
            var seedList = tgt switch { "xpath" => corpus.XPath, "xquery" => corpus.XQuery, "xslt" => corpus.Xslt, _ => corpus.Xml };
            if (seedList.Count == 0) continue;
            string input = seedList[rng.Next(seedList.Count)];
            int rounds = rng.Next(5) == 0 ? 0 : 1 + rng.Next(4);
            if (rng.Next(8) == 0 && seedList.Count > 1) input = Splice(input, seedList[rng.Next(seedList.Count)], rng);
            input = Mutator.Mutate(input, rng, rounds);
            var policy = Policies[rng.Next(Policies.Length)];
            int xmlChoice = tgt == "xslt" && corpus.Xml.Count > 0 ? rng.Next(corpus.Xml.Count) : -1;
            string xml = xmlChoice >= 0 ? corpus.Xml[xmlChoice] : "<doc/>";
            string header = $"# target={tgt} seed={seed} iteration={iter} policy={Array.IndexOf(Policies, policy)}\n";
            File.WriteAllText(currentFile, header + input, Encoding.Unicode);

            string outcome = RunCase(tgt, input, xml, policy, caseTimeout, out Exception? error, out bool hung);
            counts[tgt] = counts.GetValueOrDefault(tgt) + 1;
            if (hung)
            {
                abandoned++;
                Record(findings, crashDir, new Finding($"hang:{tgt}", "HANG", tgt, iter, $"no result after {caseTimeout}s", input), verbose);
                if (abandoned >= 4) { Console.WriteLine("too many hung cases, stopping"); break; }
                continue;
            }
            if (outcome.StartsWith("code:", StringComparison.Ordinal)) { codes[outcome[5..]] = codes.GetValueOrDefault(outcome[5..]) + 1; continue; }
            if (outcome == "ok") { codes["(ok)"] = codes.GetValueOrDefault("(ok)") + 1; continue; }
            // unexpected
            string top = TopFrame(error);
            Record(findings, crashDir, new Finding($"{tgt}:{outcome}:{top}", outcome, tgt, iter, (error?.Message.Split('\n')[0] ?? "") + " @ " + top, input), verbose);
        }
        File.Delete(currentFile);

        Console.WriteLine();
        Console.WriteLine($"cases: {iter} in {clock.Elapsed.TotalSeconds:F1}s ({string.Join(", ", counts.Select(kv => kv.Key + "=" + kv.Value))}), hung threads abandoned: {abandoned}");
        Console.WriteLine("outcomes: " + string.Join(", ", codes.OrderByDescending(kv => kv.Value).Take(15).Select(kv => kv.Key + "=" + kv.Value)));
        if (findings.Count == 0) { Console.WriteLine("FINDINGS 0"); return 0; }
        Console.WriteLine($"FINDINGS {findings.Count}");
        foreach (var f in findings.Values) Console.WriteLine($"  [{f.Kind}] target={f.Target} iteration={f.Iteration}: {f.Detail}");
        Console.WriteLine($"inputs written to {crashDir}");
        return 1;
    }

    private static string Splice(string a, string b, Random r) => a[..r.Next(a.Length + 1)] + b[r.Next(b.Length + 1)..];

    private static string TopFrame(Exception? e)
    {
        for (var x = e; x != null; x = x.InnerException)
        {
            var frame = new StackTrace(x, false).GetFrames().FirstOrDefault(f => f.GetMethod()?.DeclaringType?.Namespace?.StartsWith("Xslt", StringComparison.Ordinal) == true)
                        ?? new StackTrace(x, false).GetFrames().FirstOrDefault();
            if (frame?.GetMethod() is { } m) return (m.DeclaringType?.Name ?? "?") + "." + m.Name;
        }
        return "?";
    }

    private static void Record(Dictionary<string, Finding> findings, string dir, Finding f, bool verbose)
    {
        if (findings.ContainsKey(f.Key)) return;
        findings[f.Key] = f;
        string file = Path.Combine(dir, $"finding-{findings.Count:D3}-{f.Kind.Replace(':', '_')}-{f.Target}.txt");
        File.WriteAllText(file, $"# {f.Kind} target={f.Target} iteration={f.Iteration}\n# {f.Detail}\n# key={f.Key}\n{f.Input}", new UTF8Encoding(false));
        Console.WriteLine($"FINDING [{f.Kind}] target={f.Target} iteration={f.Iteration}: {f.Detail} -> {Path.GetFileName(file)}");
    }

    private static string RunCase(string target, string input, string xml, SecurityPolicy policy, double timeoutSeconds, out Exception? error, out bool hung)
    {
        string result = "ok";
        Exception? caught = null;
        var th = new Thread(() =>
        {
            try { Execute(target, input, xml, policy); }
            catch (XPathErrorException e) { result = "code:" + e.ErrorCode; }
            catch (Exception e) when (e is System.Xml.XmlException && target == "xml") { result = "code:(xml-reader)"; }
            catch (Exception e) { result = "EXC:" + e.GetType().Name; caught = e; }
        }, 128 * 1024 * 1024) { IsBackground = true };
        th.Start();
        hung = !th.Join(TimeSpan.FromSeconds(timeoutSeconds));
        error = caught;
        return result;
    }

    /// <summary>The source document of an xslt case; a seed that is not well-formed (or has a DTD, which the tree builder prohibits by default) is replaced, since only the stylesheet is under test there.</summary>
    private static XdmDocument ParseOrDefault(string xml)
    {
        try { return XdmTreeBuilder.Parse(xml); } catch (System.Xml.XmlException) { return XdmTreeBuilder.Parse("<doc/>"); }
    }

    private static void Execute(string target, string input, string xml, SecurityPolicy policy)
    {
        switch (target)
        {
            case "xpath":
            {
                var ctx = new DynamicContext(XdmTreeBuilder.Parse("<doc><a x='1'>t</a><b/></doc>").Root) { Security = policy };
                XPathExpression.Compile(input, Probes.XPath31).Evaluate(ctx).ToString();
                break;
            }
            case "xquery":
            {
                var q = new XQueryCompiler { Security = policy }.Compile(input);
                var res = q.Evaluate(new DynamicContext(XdmTreeBuilder.Parse("<doc><a x='1'>t</a><b/></doc>").Root));
                for (int i = 0; i < res.Count && i < 1000; i++) _ = res[i].StringValue;
                break;
            }
            case "xslt":
            {
                var o = new XsltCompilerOptions { ProcessorVersion = XsltProcessorVersion.Xslt30, Security = SecurityPolicyBuilder.From(policy) };
                var exe = new XsltCompiler(o).Compile(new Uri("file:///test/main.xsl"), new MemoryStream(Encoding.UTF8.GetBytes(input)));
                var t = exe.CreateTransformation();
                t.InitialContextItem = ParseOrDefault(xml).Root;
                t.Security = SecurityPolicyBuilder.From(policy);
                t.MessageHandler = _ => { };
                t.ResultDocumentHandler = (_, _) => { };
                t.Transform().Serialize();
                break;
            }
            case "xml":
            {
                var doc = XdmTreeBuilder.Parse(input);
                var o = new XsltCompilerOptions { ProcessorVersion = XsltProcessorVersion.Xslt30, Security = SecurityPolicyBuilder.From(policy) };
                var t = new XsltCompiler(o).Compile(new Uri("file:///test/main.xsl"), new MemoryStream(Encoding.UTF8.GetBytes(IdentitySheet))).CreateTransformation();
                t.InitialContextItem = doc.Root;
                t.Security = SecurityPolicyBuilder.From(policy);
                t.Transform().Serialize();
                break;
            }
        }
    }
}
