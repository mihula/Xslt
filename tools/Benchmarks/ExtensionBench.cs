using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using Xslt.Transform;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Extensions;
using Xslt.XPath.Xdm;
using static Benchmarks.Data;

namespace Benchmarks;

/// <summary>
/// Host extension functions (package EX9): the scenarios of the full profile (group <c>ext</c>), the single opt-in quick scenario and the opt-in <c>ext</c> command
/// (per-call time and allocation against built-in functions, warm-up effect, start-up cost of N functions, compiled versus reflection invoker, concurrency scaling).
/// </summary>
public static class ExtensionBench
{
    public const string Ns = "urn:bench:ext";

    /// <summary>A set with the benchmark functions: scalar string, long, double, bool, node sequence in and out, and an optional-context one.</summary>
    public static ExtensionFunctionSet Set(ExtensionInvokerMode mode = ExtensionInvokerMode.Compiled) => new ExtensionFunctionSetBuilder()
        .InvokerMode(mode)
        .Namespace(Ns, n => n
            .Function("len", (string s) => (long)s.Length)
            .Function("upper", (string s) => s.ToUpperInvariant())
            .Function("same", (string s) => s)
            .Function("inc", (long v) => v + 1)
            .Function("inc-int", (int v) => v + 1)
            .Function("sq", (double v) => v * v)
            .Function("not", (bool b) => !b)
            .Function("nodes-count", (Xslt.XPath.Xdm.INode[] nodes) => (long)nodes.Length)
            .Function("nodes-same", (Xslt.XPath.Xdm.INode[] nodes) => nodes)
            .Function("ctx", (ExtensionContext c) => c.HasContextItem ? 1L : 0L))
        .Build();

    /// <summary>A set of <paramref name="count"/> functions of mixed shapes (string, long, double, optional, params, sequence) in 10 namespaces.</summary>
    public static ExtensionFunctionSet ManyFunctions(int count, ExtensionInvokerMode mode = ExtensionInvokerMode.Compiled)
    {
        var b = new ExtensionFunctionSetBuilder().InvokerMode(mode);
        for (int i = 0; i < count; i++)
        {
            string ns = Ns + ":" + (i % 10), name = "f" + i;
            switch (i % 6)
            {
                case 0: b.Function(ns, name, (string s) => s + "x"); break;
                case 1: b.Function(ns, name, (long a, long c) => a + c); break;
                case 2: b.Function(ns, name, (double d) => d * 2); break;
                case 3: b.Function(ns, name, (string s, int n) => s.Length + n); break;
                case 4: b.Function(ns, name, (long[] v) => v.Length); break;
                default: b.Function(ns, name, (string s) => s.Split(' ')); break;
            }
        }
        return b.Build();
    }

    private static StaticContext Ctx(ExtensionFunctionSet set) =>
        StaticContext.CreateBuilder().LanguageVersion(XPathLanguageVersion.XPath31).AddNamespace("x", Ns).AddExtensionFunctions(set).Build();

    private static Action Loop(string xpath, ExtensionFunctionSet set, IItem? context = null)
    {
        var compiled = XPathExpression.Compile(xpath, Ctx(set));
        return () => { foreach (var _ in compiled.Evaluate(context)) { } };
    }

    private static string Calls(string call, int n) => $"count(for $i in 1 to {n} return {call})";

    /// <summary>The scenarios of the full profile (group <c>ext</c>); appended after all existing ones so the other scenarios are unchanged.</summary>
    public static void AddScenarios(List<Scenario> list, double scale)
    {
        int N(int n) => Math.Max(1, (int)(n * scale));
        void Add(string name, Func<Action> setup) => list.Add(new Scenario(name, "ext", setup));
        int n = N(200_000);
        Add("ext-call-string", () => Loop(Calls("x:upper(string($i))", n), Set()));
        Add("ext-builtin-string", () => Loop(Calls("upper-case(string($i))", n), Set()));
        Add("ext-call-string-length", () => Loop(Calls("x:len(string($i))", n), Set()));
        Add("ext-builtin-string-length", () => Loop(Calls("string-length(string($i))", n), Set()));
        Add("ext-call-long", () => Loop(Calls("x:inc($i)", n), Set()));
        Add("ext-call-int", () => Loop(Calls("x:inc-int($i)", n), Set()));
        Add("ext-builtin-abs", () => Loop(Calls("abs($i)", n), Set()));
        Add("ext-call-double", () => Loop(Calls("x:sq(xs:double($i))", n), Set()));
        Add("ext-call-bool", () => Loop(Calls("x:not($i = 1)", n), Set()));
        Add("ext-call-nodes", () =>
        {
            var doc = Doc("flat", (long)(2_000_000 * scale));
            return Loop($"let $nodes := (/root/item)[position() le 10] return {Calls("x:nodes-count($nodes) + count(x:nodes-same($nodes))", N(50_000))}", Set(), doc.Root);
        });
        Add("ext-call-context", () =>
        {
            var doc = Doc("flat", (long)(2_000_000 * scale));
            return Loop(Calls("x:ctx()", n), Set(), doc.Root);
        });
        Add("ext-call-reflection", () => Loop(Calls("x:upper(string($i))", N(20_000)), Set(ExtensionInvokerMode.Reflection)));
        Add("ext-xslt-function-vs-ext", () =>
        {
            var exe = new XsltCompiler(new XsltCompilerOptions { Security = XsltSecurityOptions.Permissive, ProcessorVersion = XsltProcessorVersion.Xslt30, ExtensionFunctions = Set() })
                .Compile(new Uri("file:///bench/main.xsl"), new MemoryStream(System.Text.Encoding.UTF8.GetBytes(Sheet(
                    $"<xsl:template name='main'><out><xsl:value-of select='count(for $i in 1 to {n} return x:inc($i))'/></out></xsl:template>").Replace("xmlns:f='urn:bench'", $"xmlns:f='urn:bench' xmlns:x='{Ns}'"))));
            return Transform(exe, null, false, "main");
        });
        Add("ext-xsl-function-call", () =>
            RunXslt(Sheet($"<xsl:function name='f:inc' as='xs:integer'><xsl:param name='v' as='xs:integer'/><xsl:sequence select='$v + 1'/></xsl:function><xsl:template name='main'><out><xsl:value-of select='count(for $i in 1 to {n} return f:inc($i))'/></out></xsl:template>"), null, false, "main"));
        Add("ext-build-1", () => () => { ManyFunctions(1); });
        Add("ext-build-50", () => () => { ManyFunctions(50); });
        Add("ext-build-500", () => () => { ManyFunctions(500); });
        Add("ext-warmup-50", () => () => { ManyFunctions(50).Warmup(); });
        Add("ext-static-context-500", () =>
        {
            var set = ManyFunctions(500);
            return () => { for (int i = 0; i < 20; i++) XPathExpression.Compile("1 + 1", Ctx(set)); };
        });
        Add("ext-concurrent-4", () =>
        {
            var compiled = XPathExpression.Compile(Calls("x:upper(string($i))", N(50_000)), Ctx(Set()));
            return () =>
            {
                var tasks = new Task[4];
                for (int t = 0; t < tasks.Length; t++) tasks[t] = Task.Factory.StartNew(() => { foreach (var _ in compiled.Evaluate((IItem?)null)) { } }, TaskCreationOptions.LongRunning);
                Task.WaitAll(tasks);
            };
        });
    }

    /// <summary>The one opt-in quick scenario: 2,000 calls of a string extension function (allocation per call is the metric).</summary>
    public static Scenario QuickScenario() => new("ext-call-string-quick", "ext", () => Loop(Calls("x:upper(string($i))", 2000), Set()));

    // ------------------------------------------------------------------ the opt-in 'ext' command

    private static double MinMs(Action a, int rounds)
    {
        double best = double.MaxValue;
        var sw = new Stopwatch();
        for (int i = 0; i < rounds; i++) { sw.Restart(); a(); sw.Stop(); best = Math.Min(best, sw.Elapsed.TotalMilliseconds); }
        return best;
    }

    private static long Alloc(Action a)
    {
        long before = GC.GetAllocatedBytesForCurrentThread();
        a();
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    private static double Median(List<double> v) { v.Sort(); return v[v.Count / 2]; }

    public static int Run(Dictionary<string, string> o)
    {
        int n = o.TryGetValue("calls", out var c) ? int.Parse(c, CultureInfo.InvariantCulture) : 1_000_000;
        int rounds = o.TryGetValue("rounds", out var r) ? int.Parse(r, CultureInfo.InvariantCulture) : 7;
        Console.WriteLine($"Host extension function profile (opt-in, not part of quick): {n:N0} calls per loop, best of {rounds} rounds");
        Console.WriteLine($"machine: {Environment.ProcessorCount} cores, {RuntimeInformation.OSDescription.Trim()}, {RuntimeInformation.FrameworkDescription}; other load distorts the times");
        var doc = Doc("flat", 200_000);
        var set = Set();
        set.Warmup();
        var reflection = Set(ExtensionInvokerMode.Reflection);
        reflection.Warmup();

        // 1. per-call time and allocation: loop minus the empty loop, divided by the number of calls
        Console.WriteLine();
        Console.WriteLine("1. per call (loop overhead subtracted)");
        Console.WriteLine($"{"expression",-52} {"ns/call",9} {"B/call",8}");
        var empty = Loop(Calls("string($i)", n), set);
        var emptyNum = Loop(Calls("$i", n), set);
        empty(); emptyNum();
        double emptyMs = MinMs(empty, rounds), emptyNumMs = MinMs(emptyNum, rounds);
        long emptyAlloc = Alloc(empty), emptyNumAlloc = Alloc(emptyNum);
        var cases = new (string Label, string Expr, bool Str, ExtensionFunctionSet S)[]
        {
            ("built-in string-length(string($i))", "string-length(string($i))", true, set),
            ("ext x:len (string -> long)", "x:len(string($i))", true, set),
            ("built-in upper-case(string($i))", "upper-case(string($i))", true, set),
            ("ext x:upper (string -> string)", "x:upper(string($i))", true, set),
            ("ext x:same (string -> string, identity)", "x:same(string($i))", true, set),
            ("built-in abs($i)", "abs($i)", false, set),
            ("ext x:inc (long -> long)", "x:inc($i)", false, set),
            ("ext x:inc-int (int -> int)", "x:inc-int($i)", false, set),
            ("built-in xs:double($i) (cast, argument preparation)", "xs:double($i)", false, set),
            ("ext x:sq (double -> double)", "x:sq(xs:double($i))", false, set),
            ("ext x:not (bool -> bool)", "x:not($i = 1)", false, set),
            ("ext x:ctx (ExtensionContext declared)", "x:ctx()", false, set),
            ("ext x:upper, reflection invoker", "x:upper(string($i))", true, reflection),
        };
        foreach (var (label, expr, str, s) in cases)
        {
            var loop = Loop(Calls(expr, n), s, doc.Root);
            loop();
            double ms = MinMs(loop, rounds); long alloc = Alloc(loop);
            double baseMs = str ? emptyMs : emptyNumMs; long baseAlloc = str ? emptyAlloc : emptyNumAlloc;
            Console.WriteLine($"{label,-52} {(ms - baseMs) * 1e6 / n,9:F1} {(alloc - baseAlloc) / (double)n,8:F1}");
        }
        int nn = Math.Max(1000, n / 20);
        var nodesLoop = Loop($"let $nodes := (/root/item)[position() le 10] return {Calls("x:nodes-count($nodes)", nn)}", set, doc.Root);
        var nodesBase = Loop($"let $nodes := (/root/item)[position() le 10] return {Calls("count($nodes)", nn)}", set, doc.Root);
        var nodesRet = Loop($"let $nodes := (/root/item)[position() le 10] return {Calls("count(x:nodes-same($nodes))", nn)}", set, doc.Root);
        nodesLoop(); nodesBase(); nodesRet();
        Console.WriteLine($"{"ext x:nodes-count (10 nodes in, long out) vs count()",-52} {(MinMs(nodesLoop, rounds) - MinMs(nodesBase, rounds)) * 1e6 / nn,9:F1} {(Alloc(nodesLoop) - Alloc(nodesBase)) / (double)nn,8:F1}");
        Console.WriteLine($"{"ext x:nodes-same (10 nodes in and out) vs count()",-52} {(MinMs(nodesRet, rounds) - MinMs(nodesBase, rounds)) * 1e6 / nn,9:F1} {(Alloc(nodesRet) - Alloc(nodesBase)) / (double)nn,8:F1}");

        // 2. warm-up: expression-tree compile and JIT of a fresh set's invoker
        Console.WriteLine();
        Console.WriteLine("2. Warmup (fresh set of 10 functions per sample, median of 15)");
        var coldFirst = new List<double>(); var warmupMs = new List<double>(); var warmFirst = new List<double>(); var secondCall = new List<double>();
        for (int i = 0; i < 15; i++)
        {
            foreach (bool warm in new[] { false, true })
            {
                var fresh = ManyFunctions(10);
                var expr = XPathExpression.Compile("Q{urn:bench:ext:1}f1(1, 2)", Ctx(fresh));
                var sw = Stopwatch.StartNew();
                if (warm) { fresh.Warmup(); warmupMs.Add(sw.Elapsed.TotalMilliseconds); sw.Restart(); }
                expr.Evaluate((IItem?)null);
                double first = sw.Elapsed.TotalMilliseconds;
                (warm ? warmFirst : coldFirst).Add(first);
                sw.Restart(); expr.Evaluate((IItem?)null); if (!warm) secondCall.Add(sw.Elapsed.TotalMilliseconds);
            }
        }
        Console.WriteLine($"first call without Warmup: {Median(coldFirst):F3} ms; second call: {Median(secondCall):F4} ms");
        Console.WriteLine($"Warmup() of 10 functions: {Median(warmupMs):F3} ms; first call after Warmup: {Median(warmFirst):F4} ms");

        // 3. start-up: building a set of N functions, registering it in a static context, compiling an expression
        Console.WriteLine();
        Console.WriteLine("3. start-up cost of a set of N functions (median of 9)");
        Console.WriteLine($"{"N",5} {"Build ms",9} {"Warmup ms",10} {"static ctx ms",14} {"compile '1+1' ms",17} {"compile no set ms",18}");
        var plain = StaticContext.CreateBuilder().LanguageVersion(XPathLanguageVersion.XPath31).Build();
        foreach (int count in new[] { 1, 50, 500 })
        {
            var build = new List<double>(); var warm = new List<double>(); var sctx = new List<double>(); var comp = new List<double>(); var compPlain = new List<double>();
            for (int i = 0; i < 9; i++)
            {
                var sw = Stopwatch.StartNew();
                var s = ManyFunctions(count);
                build.Add(sw.Elapsed.TotalMilliseconds);
                sw.Restart(); s.Warmup(); warm.Add(sw.Elapsed.TotalMilliseconds);
                sw.Restart(); var ctx = Ctx(s); sctx.Add(sw.Elapsed.TotalMilliseconds);
                sw.Restart(); XPathExpression.Compile("1 + 1", ctx); comp.Add(sw.Elapsed.TotalMilliseconds);
                sw.Restart(); XPathExpression.Compile("1 + 1", plain); compPlain.Add(sw.Elapsed.TotalMilliseconds);
            }
            Console.WriteLine($"{count,5} {Median(build),9:F2} {Median(warm),10:F2} {Median(sctx),14:F3} {Median(comp),17:F3} {Median(compPlain),18:F3}");
        }

        foreach (int big in new[] { 2000, 5000 })
        {
            var sw = Stopwatch.StartNew(); ManyFunctions(big); Console.WriteLine($"Build only, N = {big}: {sw.Elapsed.TotalMilliseconds:F1} ms (first sample, linear growth expected)");
        }

        // 4. concurrency: one compiled expression on 1..8 threads, calls per second and scaling
        Console.WriteLine();
        Console.WriteLine("4. concurrency (x:upper, one shared compiled expression and set)");
        var shared = XPathExpression.Compile(Calls("x:upper(string($i))", n / 4), Ctx(set));
        var sharedBuiltin = XPathExpression.Compile(Calls("upper-case(string($i))", n / 4), Ctx(set));
        Console.WriteLine($"{"threads",7} {"ext Mcalls/s",13} {"scaling",8} {"built-in Mcalls/s",18} {"scaling",8}");
        double ext1 = 0, bi1 = 0;
        foreach (int threads in new[] { 1, 2, 4, 8 }.Where(t => t <= Math.Max(2, Environment.ProcessorCount)))
        {
            double Rate(XPathExpression e)
            {
                double best = 0;
                for (int rep = 0; rep < 3; rep++)
                {
                    var tasks = new Task[threads];
                    var sw = Stopwatch.StartNew();
                    for (int t = 0; t < threads; t++) tasks[t] = Task.Factory.StartNew(() => { foreach (var _ in e.Evaluate((IItem?)null)) { } }, TaskCreationOptions.LongRunning);
                    Task.WaitAll(tasks);
                    best = Math.Max(best, threads * (n / 4) / sw.Elapsed.TotalSeconds / 1e6);
                }
                return best;
            }
            double ext = Rate(shared), bi = Rate(sharedBuiltin);
            if (threads == 1) { ext1 = ext; bi1 = bi; }
            Console.WriteLine($"{threads,7} {ext,13:F2} {ext / ext1,7:F2}x {bi,18:F2} {bi / bi1,7:F2}x");
        }
        return 0;
    }
}
