using System.Diagnostics;
using System.Text;
using Xslt.Transform;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;
using Xslt.XPath.Security;
using Xslt.XPath.Xdm.Nodes;

namespace Benchmarks;

/// <summary>A scenario: <see cref="Setup"/> prepares inputs (not measured) and returns the action that is measured.</summary>
public sealed record Scenario(string Name, string Group, Func<Action> Setup);

/// <summary>Own small measurement harness (BenchmarkDotNet is not available offline): warm-up, adaptive iteration count, median time, allocations, GC counts, peak working set.</summary>
public static class Harness
{
    public static ScenarioResult Measure(Scenario s, double budgetSeconds, int maxIterations)
    {
        var result = new ScenarioResult { Name = s.Name, Group = s.Group };
        try
        {
            var action = s.Setup();
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();

            var sw = Stopwatch.StartNew();
            action();                                  // warm-up (JIT, caches); also decides the iteration count
            double warm = sw.Elapsed.TotalMilliseconds;
            int iterations = warm * 1.0 > budgetSeconds * 1000 ? 1 : (int)Math.Clamp(budgetSeconds * 1000 / Math.Max(warm, 0.05), 3, maxIterations);

            var times = new List<double>(iterations);
            var allocs = new List<long>(iterations);
            int g0 = GC.CollectionCount(0), g1 = GC.CollectionCount(1), g2 = GC.CollectionCount(2);
            for (int i = 0; i < iterations; i++)
            {
                long a0 = GC.GetTotalAllocatedBytes(true);
                sw.Restart();
                action();
                sw.Stop();
                allocs.Add(GC.GetTotalAllocatedBytes(true) - a0);
                times.Add(sw.Elapsed.TotalMilliseconds);
            }
            times.Sort(); allocs.Sort();
            result.Iterations = iterations;
            result.MedianMs = Math.Round(times[times.Count / 2], 3);
            result.MinMs = Math.Round(times[0], 3);
            result.AllocBytes = allocs[allocs.Count / 2];
            result.Gen0 = (int)Math.Round((GC.CollectionCount(0) - g0) / (double)iterations);
            result.Gen1 = (int)Math.Round((GC.CollectionCount(1) - g1) / (double)iterations);
            result.Gen2 = (int)Math.Round((GC.CollectionCount(2) - g2) / (double)iterations);
        }
        catch (Exception e)
        {
            result.Ok = false;
            result.Error = e.GetType().Name + ": " + e.Message.Split('\n')[0];
            if (result.Error.Length > 200) result.Error = result.Error[..200];
        }
        using (var p = Process.GetCurrentProcess()) result.PeakWsMb = Math.Round(p.PeakWorkingSet64 / 1048576.0, 1);
        return result;
    }
}

/// <summary>Fixed-iteration measurement of the quick profile: warm-up and iteration counts never depend on timing, so allocated bytes are reproducible.</summary>
public static class QuickHarness
{
    public const int Warmups = 2, Iterations = 3;

    public static ScenarioResult Measure(Scenario s)
    {
        var result = new ScenarioResult { Name = s.Name, Group = s.Group, Iterations = Iterations };
        try
        {
            var action = s.Setup();
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            for (int i = 0; i < Warmups; i++) action();
            var times = new List<double>(Iterations);
            var allocs = new List<long>(Iterations);
            var sw = new Stopwatch();
            int g0 = GC.CollectionCount(0), g1 = GC.CollectionCount(1), g2 = GC.CollectionCount(2);
            for (int i = 0; i < Iterations; i++)
            {
                long a0 = GC.GetTotalAllocatedBytes(true);
                sw.Restart();
                action();
                sw.Stop();
                allocs.Add(GC.GetTotalAllocatedBytes(true) - a0);
                times.Add(sw.Elapsed.TotalMilliseconds);
            }
            times.Sort(); allocs.Sort();
            result.MedianMs = Math.Round(times[times.Count / 2], 3);
            result.MinMs = Math.Round(times[0], 3);
            result.AllocBytes = allocs[allocs.Count / 2];
            result.Gen0 = (int)Math.Round((GC.CollectionCount(0) - g0) / (double)Iterations);
            result.Gen1 = (int)Math.Round((GC.CollectionCount(1) - g1) / (double)Iterations);
            result.Gen2 = (int)Math.Round((GC.CollectionCount(2) - g2) / (double)Iterations);
        }
        catch (Exception e)
        {
            result.Ok = false;
            result.Error = e.GetType().Name + ": " + e.Message.Split('\n')[0];
        }
        using (var p = Process.GetCurrentProcess()) result.PeakWsMb = Math.Round(p.PeakWorkingSet64 / 1048576.0, 1);
        return result;
    }
}

/// <summary>Input data and engine entry points shared by the scenarios. Documents are cached per (kind, size).</summary>
public static class Data
{
    private static readonly Dictionary<string, string> Texts = new();
    private static readonly Dictionary<string, XdmDocument> Docs = new();

    public static string Text(string kind, long bytes, int depth = 1000)
    {
        var key = $"{kind}:{bytes}:{depth}";
        if (!Texts.TryGetValue(key, out var t)) Texts[key] = t = Generator.ToText(kind, bytes, 42, depth);
        return t;
    }

    public static XdmDocument Doc(string kind, long bytes, int depth = 1000)
    {
        var key = $"{kind}:{bytes}:{depth}";
        if (!Docs.TryGetValue(key, out var d)) Docs[key] = d = XdmTreeBuilder.Parse(Text(kind, bytes, depth));
        return d;
    }

    public const string Ns = "xmlns:xsl='http://www.w3.org/1999/XSL/Transform' xmlns:xs='http://www.w3.org/2001/XMLSchema' xmlns:map='http://www.w3.org/2005/xpath-functions/map' xmlns:array='http://www.w3.org/2005/xpath-functions/array' xmlns:fn='http://www.w3.org/2005/xpath-functions' xmlns:f='urn:bench'";

    public static string Sheet(string declarations, string version = "3.0") => $"<xsl:stylesheet version='{version}' {Ns} exclude-result-prefixes='xs map array fn f'>{declarations}</xsl:stylesheet>";

    /// <summary>The security policy of every stylesheet scenario (LIM0): <see cref="SecurityPolicy.Permissive"/> unless <c>--policy</c> says otherwise.</summary>
    public static SecurityPolicy Policy { get; set; } = SecurityPolicy.Permissive;

    /// <summary>A fresh builder of <see cref="Policy"/> (for <see cref="SecurityPolicy.Permissive"/> equal to <c>SecurityPolicyBuilder.Permissive</c>).</summary>
    public static SecurityPolicyBuilder Security() => SecurityPolicyBuilder.From(Policy);

    public static bool TryParsePolicy(string? name, out SecurityPolicy policy)
    {
        switch ((name ?? "permissive").ToLowerInvariant())
        {
            case "permissive": policy = SecurityPolicy.Permissive; return true;
            case "legacy": policy = SecurityPolicy.Legacy; return true;
            case "restricted": policy = SecurityPolicy.Restricted; return true;
            default: policy = SecurityPolicy.Permissive; return false;
        }
    }

    /// <summary>When true, every <see cref="Transform"/> runs with a counting budget and adds the steps it consumed to <see cref="Steps"/> (the step pass of <c>quick --steps</c>).</summary>
    public static bool CountSteps { get; set; }
    public static long Steps { get; set; }
    private const long StepAllowance = long.MaxValue / 4;
    private static readonly System.Reflection.PropertyInfo? SharedBudgetProperty =
        typeof(XsltTransformation).GetProperty("SharedBudget", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);

    private static XsltCompilerOptions Options() => new() { Security = Security(), ProcessorVersion = XsltProcessorVersion.Xslt30 };

    public static XsltExecutable Compile(string xsl) => new XsltCompiler(Options()).Compile(new Uri("file:///bench/main.xsl"), new MemoryStream(Encoding.UTF8.GetBytes(xsl)));

    /// <summary>Runs the transformation of an already compiled stylesheet on a context document; optionally serializes the result.</summary>
    public static Action Transform(XsltExecutable exe, XdmDocument? doc, bool serialize = false, string? initialTemplate = null)
    {
        return () =>
        {
            var t = exe.CreateTransformation();
            t.Security = Security();
            ExecutionBudget? counter = null;
            if (CountSteps && SharedBudgetProperty != null)
            {
                // no engine change: the internal shared budget (the one fn:transform uses) is set by reflection; the policy's own limits stay in force
                counter = ExecutionBudget.Create(t.Security.Limits with { MaxSteps = StepAllowance }, default);
                SharedBudgetProperty.SetValue(t, counter);
            }
            if (doc != null) t.InitialContextItem = doc.Root;
            if (initialTemplate != null) t.InitialTemplate = new Xslt.XPath.Xdm.QName("", initialTemplate);
            try
            {
                var r = t.Transform();
                if (serialize) _ = r.Serialize();
            }
            finally { if (counter != null) Steps += StepAllowance - counter.RemainingSteps; }
        };
    }

    public static Action RunXslt(string xsl, XdmDocument? doc, bool serialize = false, string? initialTemplate = null) => Transform(Compile(xsl), doc, serialize, initialTemplate);

    /// <summary>XPath: compile once (setup), evaluate with the document as context item (measured). The result is enumerated so lazy evaluation is paid for.</summary>
    public static Action XPath(string expr, XdmDocument doc)
    {
        var compiled = XPathExpression.Compile(expr);
        return () => { var r = compiled.Evaluate(doc.Root); foreach (var _ in r) { } };
    }
}
