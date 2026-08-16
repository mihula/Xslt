using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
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

    private enum Mode { Off, Steps, StepsAndClock, CarryOnly }

    public static int Run(Dictionary<string, string> o)
    {
        int rounds = o.TryGetValue("rounds", out var r) ? int.Parse(r, CultureInfo.InvariantCulture) : 21;
        double scale = o.TryGetValue("scale", out var sc) ? double.Parse(sc, CultureInfo.InvariantCulture) : 1;
        double targetMs = o.TryGetValue("sample-ms", out var tm) ? double.Parse(tm, CultureInfo.InvariantCulture) : 120;
        var filters = o.TryGetValue("filter", out var f) ? f.Split(',', StringSplitOptions.RemoveEmptyEntries) : [];
        bool withClock = !o.ContainsKey("no-clock");
        Console.WriteLine($"ExecutionBudget overhead profile (opt-in, not part of quick): {rounds} alternating rounds per scenario, samples of about {targetMs:F0} ms, scale {scale.ToString(CultureInfo.InvariantCulture)}");
        Console.WriteLine($"machine: {Environment.ProcessorCount} cores, {RuntimeInformation.OSDescription.Trim()}, {RuntimeInformation.FrameworkDescription}; other load on the machine distorts the result");
        Console.WriteLine($"{"scenario",-28} {"off med ms",10} {"on med ms",10} {"med %",7} {"off min",9} {"on min",9} {"min %",7}   {(withClock ? "on+clock med %  min %" : "")}");
        double sumCarryMed = 0, sumCarryMin = 0, sumOffMed = 0, sumOnMed = 0, sumOffMin = 0, sumOnMin = 0, sumClkMed = 0, sumClkMin = 0;
        var perScenario = new List<(string Name, double Med, double Min)>();
        foreach (var c in Cases)
        {
            if (filters.Length > 0 && !filters.Any(x => c.Name.Contains(x, StringComparison.OrdinalIgnoreCase))) continue;
            var doc = Doc(c.Kind, (long)(c.Mb * 1_000_000 * scale));
            var exe = Compile(Sheet(c.Decls));
            Action Make(Mode m) => () =>
            {
                var t = exe.CreateTransformation();
                var sec = XsltSecurityOptions.Permissive;
                if (m != Mode.Off)
                {
                    // far beyond anything the scenario consumes, so the budget never fires; only its bookkeeping is measured
                    sec.Limits = m == Mode.CarryOnly
                        ? new SecurityLimits { MaxExpressionDepth = 500 }   // sets a limit (so the policy is carried by the context copies) but creates no budget and checks nothing per item
                        : new SecurityLimits { MaxSteps = long.MaxValue / 4, WallClockTimeout = m == Mode.StepsAndClock ? TimeSpan.FromHours(1) : null };
                }
                t.Security = sec;
                t.InitialContextItem = doc.Root;
                if (c.InitialTemplate != null) t.InitialTemplate = new Xslt.XPath.Xdm.QName("", c.InitialTemplate);
                _ = t.Transform();
            };
            var off = Make(Mode.Off); var on = Make(Mode.Steps); var clk = Make(Mode.StepsAndClock); var carry = Make(Mode.CarryOnly);
            for (int i = 0; i < 3; i++) { off(); on(); clk(); carry(); }
            var sw = Stopwatch.StartNew();
            off();
            double oneMs = Math.Max(sw.Elapsed.TotalMilliseconds, 0.05);
            int inner = (int)Math.Clamp(Math.Round(targetMs / oneMs), 1, 200);
            var sOff = new List<double>(); var sOn = new List<double>(); var sClk = new List<double>(); var sCarry = new List<double>();
            double Sample(Action a)
            {
                GC.Collect(0);
                var w = Stopwatch.StartNew();
                for (int i = 0; i < inner; i++) a();
                return w.Elapsed.TotalMilliseconds / inner;
            }
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            for (int round = 0; round < rounds; round++)
            {
                // the order rotates so that no variant is always first (cache and frequency effects)
                switch (round % 4)
                {
                    case 0: sOff.Add(Sample(off)); sOn.Add(Sample(on)); if (withClock) sClk.Add(Sample(clk)); sCarry.Add(Sample(carry)); break;
                    case 1: sCarry.Add(Sample(carry)); sOff.Add(Sample(off)); sOn.Add(Sample(on)); if (withClock) sClk.Add(Sample(clk)); break;
                    case 2: if (withClock) sClk.Add(Sample(clk)); sCarry.Add(Sample(carry)); sOff.Add(Sample(off)); sOn.Add(Sample(on)); break;
                    default: sOn.Add(Sample(on)); if (withClock) sClk.Add(Sample(clk)); sCarry.Add(Sample(carry)); sOff.Add(Sample(off)); break;
                }
            }
            double Med(List<double> l) { var s = l.OrderBy(x => x).ToList(); return s[s.Count / 2]; }
            double offMed = Med(sOff), onMed = Med(sOn), offMin = sOff.Min(), onMin = sOn.Min();
            double clkMed = withClock ? Med(sClk) : 0, clkMin = withClock ? sClk.Min() : 0;
            string clkText = (withClock ? $"{(clkMed / offMed - 1) * 100,13:F1}%  {(clkMin / offMin - 1) * 100,6:F1}%" : "") + $"   carry-only med {(Med(sCarry) / offMed - 1) * 100,6:F1}%  min {(sCarry.Min() / offMin - 1) * 100,6:F1}%";
            sumCarryMed += Med(sCarry); sumCarryMin += sCarry.Min();
            long Alloc(Action a) { GC.Collect(); long a0 = GC.GetTotalAllocatedBytes(true); a(); return GC.GetTotalAllocatedBytes(true) - a0; }   // load-independent confirmation
            long aOff = Alloc(off), aOn = Alloc(on), aCarry = Alloc(carry);
            Console.WriteLine($"{c.Name,-28} {offMed,10:F2} {onMed,10:F2} {(onMed / offMed - 1) * 100,6:F1}% {offMin,9:F2} {onMin,9:F2} {(onMin / offMin - 1) * 100,6:F1}%   {clkText}   alloc KB off {aOff / 1024.0:F0} on {aOn / 1024.0:F0} ({(double)aOn / aOff * 100 - 100:F1}%) carry {aCarry / 1024.0:F0} ({(double)aCarry / aOff * 100 - 100:F1}%)");
            sumOffMed += offMed; sumOnMed += onMed; sumOffMin += offMin; sumOnMin += onMin; sumClkMed += clkMed; sumClkMin += clkMin;
            perScenario.Add((c.Name, onMed / offMed - 1, onMin / offMin - 1));
        }
        if (perScenario.Count == 0) { Console.WriteLine("no scenario selected"); return 2; }
        double aggMed = sumOnMed / sumOffMed - 1, aggMin = sumOnMin / sumOffMin - 1;
        Console.WriteLine();
        Console.WriteLine($"aggregate (sum of scenario times): median {aggMed * 100:F1} %, minimum {aggMin * 100:F1} %" + (withClock ? $"; with deadline: median {(sumClkMed / sumOffMed - 1) * 100:F1} %, minimum {(sumClkMin / sumOffMin - 1) * 100:F1} %" : ""));
        Console.WriteLine($"carry-only (a limit is set, so the policy is carried by every context copy, but there is no budget): median {(sumCarryMed / sumOffMed - 1) * 100:F1} %, minimum {(sumCarryMin / sumOffMin - 1) * 100:F1} %");
        Console.WriteLine($"worst scenario: median {perScenario.Max(p => p.Med) * 100:F1} %, minimum {perScenario.Max(p => p.Min) * 100:F1} %");
        bool ok = aggMin < 0.03;
        Console.WriteLine(ok ? "RESULT: below the 3 percent target (aggregate, minimum-based)" : "RESULT: ABOVE the 3 percent target (aggregate, minimum-based); re-run on a quiet machine before concluding");
        return ok ? 0 : 1;
    }
}
