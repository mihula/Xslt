using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Xslt.XPath;
using Xslt.Transform;
using Xslt.XPath.Security;
using static Benchmarks.Data;

namespace Benchmarks;

/// <summary>
/// Opt-in profile (NOT part of <c>quick</c>): the cost of the <see cref="ExecutionBudget"/> when it is ON (<c>MaxSteps</c> set, optionally with a wall-clock deadline) against OFF
/// (no limits, the default path). Target from docs/security-analysis.md (SEC6, open question 5): below 3 percent. Run it on a quiet machine:
/// <c>dotnet run -c Release --project tools/Benchmarks -- budget [--rounds 21] [--scale 1] [--filter name] [--out budget.json]</c>.
/// Each scenario runs the same compiled stylesheet in alternating OFF/ON rounds (the order flips every round) so that frequency scaling and background load hit both sides equally;
/// the medians and the minima of the rounds are compared. Both are reported: the minimum is the better estimate on a loaded machine, the median on a quiet one.
/// </summary>
public static class BudgetOverhead
{
    private sealed record Case(string Name, string Decls, string Kind, double Mb, string? InitialTemplate = null);

    private static readonly Case[] Cases =
    [
        new("for-each-items", "<xsl:template match='/'><out><xsl:for-each select='/root/item'><r id='{@id}' v='{@value * 2}'><xsl:value-of select='.'/></r></xsl:for-each></out></xsl:template>", "flat", 2),
        new("identity-apply-templates", "<xsl:template match='@*|node()'><xsl:copy><xsl:apply-templates select='@*|node()'/></xsl:copy></xsl:template>", "flat", 2),
        new("template-modes", "<xsl:mode name='m' on-no-match='shallow-skip'/><xsl:template match='/'><xsl:apply-templates select='//item' mode='m'/></xsl:template><xsl:template match='item[@value > 500]' mode='m' priority='2'><hi><xsl:value-of select='@id'/></hi></xsl:template><xsl:template match='item' mode='m'><lo><xsl:value-of select='@id'/></lo></xsl:template>", "flat", 2),
        new("stylesheet-function-calls", "<xsl:function name='f:sq'><xsl:param name='n' as='xs:integer'/><xsl:sequence select='$n * $n'/></xsl:function><xsl:template name='main'><out><xsl:value-of select='sum(for $i in 1 to 400000 return f:sq($i))'/></out></xsl:template>", "flat", 0.01, "main"),
        new("function-recursion-5000", "<xsl:function name='f:sum'><xsl:param name='n' as='xs:integer'/><xsl:sequence select='if ($n = 0) then 0 else $n + f:sum($n - 1)'/></xsl:function><xsl:template name='main'><out><xsl:for-each select='1 to 40'><xsl:value-of select='f:sum(5000)'/></xsl:for-each></out></xsl:template>", "flat", 0.01, "main"),
        new("xpath-function-calls", "<xsl:template match='/'><out><xsl:value-of select='string-length(string-join(//item[position() &lt; 20000]/upper-case(substring(@name, 1, 5)), \",\"))'/></out></xsl:template>", "flat", 2),
        new("xpath-path-steps", "<xsl:template match='/'><out><xsl:value-of select='count(//item[@cat = \"c7\"]), count(/root/item/@name), sum(//item[@value > 500]/@value)'/></out></xsl:template>", "flat", 2),
        new("xpath-for-loop", "<xsl:template name='main'><out><xsl:value-of select='sum(for $i in 1 to 600000 return $i * 2)'/></out></xsl:template>", "flat", 0.01, "main"),
        new("sort-numeric", "<xsl:template match='/'><out><xsl:for-each select='/root/item'><xsl:sort select='@value' data-type='number'/><xsl:sort select='@id' data-type='number' order='descending'/><r><xsl:value-of select='@id'/></r></xsl:for-each></out></xsl:template>", "flat", 2),
        new("group-by", "<xsl:template match='/'><out><xsl:for-each-group select='/root/item' group-by='@key'><g k='{current-grouping-key()}' n='{count(current-group())}' s='{sum(current-group()/@value)}'/></xsl:for-each-group></out></xsl:template>", "flat", 2),
        new("keys", "<xsl:key name='k' match='item' use='@key'/><xsl:variable name='root' select='/'/><xsl:template match='/'><out><xsl:for-each select='1 to 20000'><xsl:value-of select='count(key(\"k\", concat(\"k\", . mod 5000), $root))'/></xsl:for-each></out></xsl:template>", "flat", 2),
        new("iterate", "<xsl:template match='/'><out><xsl:iterate select='/root/item'><xsl:param name='sum' select='0'/><xsl:on-completion><total><xsl:value-of select='$sum'/></total></xsl:on-completion><xsl:next-iteration><xsl:with-param name='sum' select='$sum + @value'/></xsl:next-iteration></xsl:iterate></out></xsl:template>", "flat", 2),
        new("realistic-invoice", Scenarios.InvoiceDecls(), "invoice", 2),
    ];

    // Off: the policy of --policy unmodified. Steps / StepsAndClock: the policy plus a budget that never fires. CarryOnly: the policy plus a limit that makes the contexts carry the policy but creates no budget.
    // Ref: the Permissive preset unmodified (only with --policy legacy|restricted): the reference for "what does the policy itself cost".
    private enum Mode { Off, Steps, StepsAndClock, CarryOnly, Ref }

    public static int Run(Dictionary<string, string> o)
    {
        int rounds = o.TryGetValue("rounds", out var r) ? int.Parse(r, CultureInfo.InvariantCulture) : 21;
        double scale = o.TryGetValue("scale", out var sc) ? double.Parse(sc, CultureInfo.InvariantCulture) : 1;
        double targetMs = o.TryGetValue("sample-ms", out var tm) ? double.Parse(tm, CultureInfo.InvariantCulture) : 120;
        var filters = o.TryGetValue("filter", out var f) ? f.Split(',', StringSplitOptions.RemoveEmptyEntries) : [];
        bool withClock = !o.ContainsKey("no-clock");
        bool warmup = !o.ContainsKey("no-warmup");
        var policyName = o.GetValueOrDefault("policy", "permissive").ToLowerInvariant();
        if (!TryParsePolicy(policyName, out var policy)) { Console.Error.WriteLine("--policy must be permissive, legacy or restricted"); return 2; }
        Policy = policy;
        bool withRef = policyName != "permissive";
        var modes = new List<Mode> { Mode.Off, Mode.CarryOnly, Mode.Steps };
        if (withClock) modes.Add(Mode.StepsAndClock);
        if (withRef) modes.Add(Mode.Ref);
        Console.WriteLine($"ExecutionBudget overhead profile (opt-in, not part of quick): policy {policyName}, {rounds} rotating rounds per scenario, samples of about {targetMs:F0} ms, scale {scale.ToString(CultureInfo.InvariantCulture)}");
        Console.WriteLine($"machine: {Environment.ProcessorCount} cores, {RuntimeInformation.OSDescription.Trim()}, {RuntimeInformation.FrameworkDescription}; other load on the machine distorts the result");
        Console.WriteLine("modes: off = the policy as is; carry = policy + MaxExpressionDepth (carries, no budget); on = policy + MaxSteps (budget)" + (withClock ? "; clk = on + wall clock" : "") + (withRef ? "; ref = Permissive unmodified (pol% = off against ref)" : ""));
        Console.WriteLine($"{"scenario",-36} {"off med ms",10} {"on med ms",10} {"med %",7} {"off min",9} {"on min",9} {"min %",7}   carry med/min %{(withClock ? "   clk med/min %" : "")}{(withRef ? "   pol med/min %" : "")}   GC pause ms off/carry/on{(withRef ? "/ref" : "")}   alloc KB off on carry{(withRef ? " ref" : "")}");

        var selected = Cases.Where(c => filters.Length == 0 || filters.Any(x => c.Name.Contains(x, StringComparison.OrdinalIgnoreCase))).ToList();
        if (selected.Count == 0) { Console.WriteLine("no scenario selected"); return 2; }
        // the first scenario of a process is unstable (analysis 1.4 (a): +-30 percent): the first selected case runs once more up front as a warm-up and is shown, but not counted
        var plan = new List<(Case C, bool Warm)>();
        if (warmup) plan.Add((selected[0], true));
        plan.AddRange(selected.Select(c => (c, false)));

        var sum = modes.ToDictionary(m => m, _ => (Med: 0.0, Min: 0.0));
        var perScenario = new List<(string Name, double Med, double Min, double PolMed, double PolMin)>();
        double Med(List<double> l) { var s = l.OrderBy(x => x).ToList(); return s[s.Count / 2]; }
        foreach (var (c, warm) in plan)
        {
            var doc = Doc(c.Kind, (long)(c.Mb * 1_000_000 * scale));
            var exe = Compile(Sheet(c.Decls));
            Action Make(Mode m) => () =>
            {
                var t = exe.CreateTransformation();
                var sec = m == Mode.Ref ? SecurityPolicyBuilder.Permissive : Security();
                switch (m)
                {
                    case Mode.CarryOnly:
                        sec.Limits = sec.Limits with { MaxExpressionDepth = 500 };   // sets a limit (so the policy is carried by the context copies) but creates no budget and checks nothing per item
                        break;
                    case Mode.Steps:
                    case Mode.StepsAndClock:
                        // far beyond anything the scenario consumes, so the budget never fires; only its bookkeeping is measured
                        sec.Limits = sec.Limits with { MaxSteps = long.MaxValue / 4, WallClockTimeout = m == Mode.StepsAndClock ? TimeSpan.FromHours(1) : null };
                        break;
                }
                t.Security = sec;
                t.InitialContextItem = doc.Root;
                if (c.InitialTemplate != null) t.InitialTemplate = new Xslt.XPath.Xdm.QName("", c.InitialTemplate);
                _ = t.Transform();
            };
            var act = modes.ToDictionary(m => m, Make);
            try { for (int i = 0; i < 3; i++) foreach (var m in modes) act[m](); }
            catch (Exception e) when (policyName != "permissive" && e.Message.StartsWith("XSEC", StringComparison.Ordinal))
            {
                Console.WriteLine($"{(warm ? "(warm-up) " : "") + c.Name,-36} DENIED by policy {policyName}, left out: {e.Message.Split('\n')[0]}");
                continue;
            }
            var sw = Stopwatch.StartNew();
            act[Mode.Off]();
            double oneMs = Math.Max(sw.Elapsed.TotalMilliseconds, 0.05);
            int inner = (int)Math.Clamp(Math.Round(targetMs / oneMs), 1, 200);
            var samples = modes.ToDictionary(m => m, _ => new List<double>());
            var pauseMs = modes.ToDictionary(m => m, _ => 0.0);
            double Sample(Mode m)
            {
                GC.Collect(0);
                var p0 = GC.GetTotalPauseDuration();
                var w = Stopwatch.StartNew();
                for (int i = 0; i < inner; i++) act[m]();
                var ms = w.Elapsed.TotalMilliseconds / inner;
                pauseMs[m] += (GC.GetTotalPauseDuration() - p0).TotalMilliseconds / inner;
                return ms;
            }
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            for (int round = 0; round < rounds; round++)
            {
                // the order rotates so that no variant is always first (cache and frequency effects)
                int k = round % modes.Count;
                foreach (var m in modes.Skip(k).Concat(modes.Take(k))) samples[m].Add(Sample(m));
            }
            double offMed = Med(samples[Mode.Off]), offMin = samples[Mode.Off].Min();
            double onMed = Med(samples[Mode.Steps]), onMin = samples[Mode.Steps].Min();
            double cMed = Med(samples[Mode.CarryOnly]), cMin = samples[Mode.CarryOnly].Min();
            string clkText = withClock ? $"   {(Med(samples[Mode.StepsAndClock]) / offMed - 1) * 100,6:F1} {(samples[Mode.StepsAndClock].Min() / offMin - 1) * 100,6:F1}" : "";
            double polMed = 0, polMin = 0;
            string polText = "";
            if (withRef)
            {
                polMed = offMed / Med(samples[Mode.Ref]) - 1; polMin = offMin / samples[Mode.Ref].Min() - 1;
                polText = $"   {polMed * 100,6:F1} {polMin * 100,6:F1}";
            }
            long Alloc(Action a) { a(); GC.Collect(); long a0 = GC.GetTotalAllocatedBytes(true); a(); return GC.GetTotalAllocatedBytes(true) - a0; }   // load-independent confirmation
            long aOff = Alloc(act[Mode.Off]), aOn = Alloc(act[Mode.Steps]), aCarry = Alloc(act[Mode.CarryOnly]);
            string refAlloc = withRef ? $" {Alloc(act[Mode.Ref]) / 1024.0:F0} ({(double)aOff / Alloc(act[Mode.Ref]) * 100 - 100:F1}% pol)" : "";
            string pause(Mode m) => (pauseMs[m] / rounds).ToString("F0", CultureInfo.InvariantCulture);
            Console.WriteLine($"{(warm ? "(warm-up) " : "") + c.Name,-36} {offMed,10:F2} {onMed,10:F2} {(onMed / offMed - 1) * 100,6:F1}% {offMin,9:F2} {onMin,9:F2} {(onMin / offMin - 1) * 100,6:F1}%   carry {(cMed / offMed - 1) * 100,6:F1} {(cMin / offMin - 1) * 100,6:F1}{clkText}{polText}   GC {pause(Mode.Off)}/{pause(Mode.CarryOnly)}/{pause(Mode.Steps)}{(withRef ? "/" + pause(Mode.Ref) : "")}   alloc {aOff / 1024.0:F0} {aOn / 1024.0:F0} ({(double)aOn / aOff * 100 - 100:F1}%) {aCarry / 1024.0:F0} ({(double)aCarry / aOff * 100 - 100:F1}%){refAlloc}");
            if (warm) continue;
            foreach (var m in modes) sum[m] = (sum[m].Med + Med(samples[m]), sum[m].Min + samples[m].Min());
            perScenario.Add((c.Name, onMed / offMed - 1, onMin / offMin - 1, polMed, polMin));
        }
        double aggMed = sum[Mode.Steps].Med / sum[Mode.Off].Med - 1, aggMin = sum[Mode.Steps].Min / sum[Mode.Off].Min - 1;
        Console.WriteLine();
        Console.WriteLine($"aggregate (sum of scenario times, warm-up excluded): median {aggMed * 100:F1} %, minimum {aggMin * 100:F1} %" + (withClock ? $"; with deadline: median {(sum[Mode.StepsAndClock].Med / sum[Mode.Off].Med - 1) * 100:F1} %, minimum {(sum[Mode.StepsAndClock].Min / sum[Mode.Off].Min - 1) * 100:F1} %" : ""));
        Console.WriteLine($"carry-only (a limit is set, so the policy is carried by every context copy, but there is no budget): median {(sum[Mode.CarryOnly].Med / sum[Mode.Off].Med - 1) * 100:F1} %, minimum {(sum[Mode.CarryOnly].Min / sum[Mode.Off].Min - 1) * 100:F1} %");
        Console.WriteLine($"worst scenario: median {perScenario.Max(p => p.Med) * 100:F1} %, minimum {perScenario.Max(p => p.Min) * 100:F1} %");
        if (withRef)
        {
            double polAggMed = sum[Mode.Off].Med / sum[Mode.Ref].Med - 1, polAggMin = sum[Mode.Off].Min / sum[Mode.Ref].Min - 1;
            Console.WriteLine($"policy {policyName} against Permissive (off against ref): aggregate median {polAggMed * 100:F1} %, minimum {polAggMin * 100:F1} %; worst scenario median {perScenario.Max(p => p.PolMed) * 100:F1} %, minimum {perScenario.Max(p => p.PolMin) * 100:F1} % (brief D1 margin: 3 % aggregate, 10 % per scenario)");
        }
        bool ok = aggMin < 0.03;
        Console.WriteLine(ok ? "RESULT: below the 3 percent target (aggregate, minimum-based)" : "RESULT: ABOVE the 3 percent target (aggregate, minimum-based); re-run on a quiet machine before concluding");
        if (withRef)
        {
            // LIM5, the flip gate of the brief (D1): the policy itself against Permissive, minimum-based: at most 3 percent in aggregate and 10 percent in any scenario
            double polAggMin = sum[Mode.Off].Min / sum[Mode.Ref].Min - 1, worst = perScenario.Max(p => p.PolMin);
            bool polOk = polAggMin <= 0.03 && worst <= 0.10;
            Console.WriteLine(polOk
                ? $"POLICY GATE ok: {policyName} against Permissive aggregate {polAggMin * 100:F1} % (limit 3), worst scenario {worst * 100:F1} % (limit 10), minimum-based"
                : $"POLICY GATE FAILED: {policyName} against Permissive aggregate {polAggMin * 100:F1} % (limit 3), worst scenario {worst * 100:F1} % (limit 10), minimum-based; re-run on a quiet machine before concluding");
            ok &= polOk;
        }
        return ok ? 0 : 1;
    }
}
