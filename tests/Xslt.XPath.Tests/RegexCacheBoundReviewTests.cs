using System.Collections;
using System.Diagnostics;
using System.Reflection;
using Xunit.Abstractions;
using Xslt.XPath.Functions;

namespace Xslt.XPath.Tests;

/// <summary>
/// RT-05 independent review of R4: the regex cache is bounded by the characters it holds (<c>MaxCachedCharacters</c>, 32 M), beside the 512 entries. These pin the eviction, the
/// accounting under concurrency, and the cost of a workload that does not fit (every call builds again, no more).
/// The cache is process-wide: these run in the "Timing" collection (no other test runs at the same time), and the assertions still leave room for what an earlier test left.
/// </summary>
[CollectionDefinition("RegexTiming", DisableParallelization = true)]
public sealed class RegexTimingCollection;

[Collection("RegexTiming")]
public sealed class RegexCacheBoundReviewTests(ITestOutputHelper output) : IDisposable
{
    /// <summary>The cache and the garbage of these tests (up to a gigabyte of regexes) go before the next test class starts: StreamingMemoryTests measure the live heap.</summary>
    public void Dispose()
    {
        Reset();
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
    }

    private const long Bound = 1L << 25;
    private const int Threads = 4;   // few: the whole test suite shares the machine, and a busy one makes timing tests of other assemblies flaky

    private static readonly FieldInfo CharsField = typeof(RegexTranslator).GetField("_cachedCharacters", BindingFlags.NonPublic | BindingFlags.Static)!;
    private static readonly FieldInfo CacheField = typeof(RegexTranslator).GetField("Cache", BindingFlags.NonPublic | BindingFlags.Static)!;

    private static long Chars => (long)CharsField.GetValue(null)!;
    private static int Entries => ((ICollection)CacheField.GetValue(null)!).Count;

    private static void Reset()
    {
        var cache = CacheField.GetValue(null)!; cache.GetType().GetMethod("Clear", Type.EmptyTypes)!.Invoke(cache, null);
        CharsField.SetValue(null, 0L);
    }

    /// <summary>About 13 million translated characters (1 000 times \w), built in a fraction of a second, different for every <paramref name="n"/>.</summary>
    private static string Big(int n) => string.Concat(Enumerable.Repeat(@"\w", 1000)) + "x" + n;

    [Fact]
    public void Eviction_KeepsTheCharactersHeld_NearTheBound()
    {
        Reset();
        long max = 0;
        for (int i = 0; i < 8; i++)
        {
            var rx = RegexTranslator.Get(Big(i), "");
            long held = Chars;
            max = Math.Max(max, held);
            output.WriteLine($"{i}: {rx.ToString().Length} characters, held {held}, entries {Entries}");
        }
        // the check comes before the insert: at most the bound plus the entry just added (about 13 M) is held
        Assert.True(max <= Bound + 14_000_000, $"{max} characters held");
        Assert.True(Entries < 8, "nothing was ever evicted");
    }

    [Fact]
    public void AnEvictedRegex_IsStillCorrectWhenBuiltAgain()
    {
        Reset();
        var first = RegexTranslator.Get("a(b|c)d", "");
        for (int i = 0; i < 5; i++) RegexTranslator.Get(Big(100 + i), "");   // pushes the cache over the bound
        var again = RegexTranslator.Get("a(b|c)d", "");
        Assert.Matches(again, "xabdx");
        Assert.Matches(first, "xacdx");
        Assert.DoesNotMatch(again, "xaedx");
    }

    [Fact]
    public void ConcurrentUse_KeepsEveryRegexCorrect_AndTheAccountingSane()
    {
        Reset();
        var errors = new System.Collections.Concurrent.ConcurrentBag<string>();
        var workers = Enumerable.Range(0, Threads).Select(n => new Thread(() =>
        {
            var random = new Random(n);
            for (int i = 0; i < 250; i++)
            {
                int k = random.Next(700);   // more than the 512 entries: the cache is flushed over and over
                string pattern = $"p{k}[0-9]{{2}}(z|y)";
                try
                {
                    var rx = RegexTranslator.Get(pattern, "");
                    if (!rx.IsMatch($"p{k}12z") || rx.IsMatch($"p{k + 1}12z")) errors.Add($"wrong regex for {pattern}");
                    if (i % 120 == 0) RegexTranslator.Get(Big(n * 1000 + i), "");   // an entry that weighs a million characters now and then
                }
                catch (Exception e) { errors.Add($"{e.GetType().Name}: {e.Message}"); }
            }
        }, 16 * 1024 * 1024)).ToList();
        workers.ForEach(w => w.Start());
        workers.ForEach(w => w.Join());
        Assert.Empty(errors);
        output.WriteLine($"after the run: {Chars} characters counted, {Entries} entries");
        Assert.InRange(Chars, 0, Bound + Threads * 14_000_000L);   // the count may be off by what raced the flush, never by more than one entry per thread
        Assert.InRange(Entries, 0, 512 + Threads + 1);
    }

    [Fact]
    public void AWorkloadThatDoesNotFit_BuildsEveryTime_AndNothingElse()
    {
        Reset();
        var patterns = Enumerable.Range(0, 3).Select(i => Big(500 + i)).ToArray();   // three of 13 M characters: two fit, three do not
        var times = new List<long>();
        for (int round = 0; round < 3; round++)
            foreach (var p in patterns)
            {
                var sw = Stopwatch.StartNew();
                RegexTranslator.Get(p, "");
                times.Add(sw.ElapsedMilliseconds);
            }
        output.WriteLine(string.Join(" ", times.Select(t => t + " ms")));
        Assert.True(times.Max() < 5_000, $"the slowest build took {times.Max()} ms");
    }
}
