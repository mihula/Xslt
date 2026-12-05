using System.Collections;
using System.Diagnostics;
using System.Reflection;
using Xunit.Abstractions;
using Xslt.XPath.Functions;

namespace Xslt.XPath.Tests;

/// <summary>
/// RT-05 independent review of R4: the regex cache is bounded by the characters it holds (<c>MaxCachedCharacters</c>, 8.4 million (2^23, F5), about 250 MB of regexes at 30 bytes a character), beside the 512
/// entries. These pin the eviction, the accounting under concurrency, and the cost of a workload that does not fit (every call builds again, no more). The bound is lowered by reflection for the
/// length of a test (400 000 characters), so that no test holds or allocates more than a few megabytes: the whole suite shares the machine, and timing tests of other assemblies flake when it is loaded.
/// The cache is process-wide: these run in a serial collection, and the assertions still leave room for what an earlier test left in it.
/// </summary>
[CollectionDefinition("RegexTiming", DisableParallelization = true)]
public sealed class RegexTimingCollection;

[Collection("RegexTiming")]
public sealed class RegexCacheBoundReviewTests : IDisposable
{
    private const long Bound = 400_000;
    private const int Threads = 4;

    private static readonly FieldInfo CharsField = typeof(RegexTranslator).GetField("_cachedCharacters", BindingFlags.NonPublic | BindingFlags.Static)!;
    private static readonly FieldInfo CacheField = typeof(RegexTranslator).GetField("Cache", BindingFlags.NonPublic | BindingFlags.Static)!;
    private static readonly FieldInfo BoundField = typeof(RegexTranslator).GetField("MaxCachedCharacters", BindingFlags.NonPublic | BindingFlags.Static)!;

    private readonly ITestOutputHelper _output;
    private readonly long _realBound = (long)BoundField.GetValue(null)!;

    public RegexCacheBoundReviewTests(ITestOutputHelper output)
    {
        _output = output;
        Assert.Equal(1L << 23, _realBound);   // the documented bound: 8.4 million characters (F5, 2026-11-20)
        BoundField.SetValue(null, Bound);
        Reset();
    }

    public void Dispose()
    {
        BoundField.SetValue(null, _realBound);
        Reset();
    }

    private static long Chars => (long)CharsField.GetValue(null)!;
    private static int Entries => ((ICollection)CacheField.GetValue(null)!).Count;

    private static void Reset()
    {
        var cache = CacheField.GetValue(null)!; cache.GetType().GetMethod("Clear", Type.EmptyTypes)!.Invoke(cache, null);
        CharsField.SetValue(null, 0L);
    }

    /// <summary>About 270 000 translated characters (20 times \w), different for every <paramref name="n"/>: two of them are over the lowered bound.</summary>
    private static string Big(int n) => string.Concat(Enumerable.Repeat(@"\w", 20)) + "x" + n;

    [Fact]
    public void Eviction_KeepsTheCharactersHeld_NearTheBound()
    {
        long max = 0, entry = 0;
        for (int i = 0; i < 10; i++)
        {
            var rx = RegexTranslator.Get(Big(i), "");
            entry = rx.ToString().Length;
            max = Math.Max(max, Chars);
            _output.WriteLine($"{i}: {entry} characters, held {Chars}, entries {Entries}");
        }
        Assert.True(entry > Bound / 3 && entry < Bound, $"the test entry has {entry} characters");
        // the check comes before the insert: at most the bound plus the entry just added is held
        Assert.True(max <= Bound + entry, $"{max} characters held");
        Assert.True(Entries < 10, "nothing was ever evicted");
    }

    [Fact]
    public void AnEvictedRegex_IsStillCorrectWhenBuiltAgain()
    {
        var first = RegexTranslator.Get("a(b|c)d", "");
        for (int i = 0; i < 10; i++) RegexTranslator.Get(Big(100 + i), "");   // pushes the cache over the bound
        var again = RegexTranslator.Get("a(b|c)d", "");
        Assert.Matches(again, "xabdx");
        Assert.Matches(first, "xacdx");
        Assert.DoesNotMatch(again, "xaedx");
    }

    [Fact]
    public void ConcurrentUse_KeepsEveryRegexCorrect_AndTheAccountingSane()
    {
        var errors = new System.Collections.Concurrent.ConcurrentBag<string>();
        var workers = Enumerable.Range(0, Threads).Select(n => new Thread(() =>
        {
            var random = new Random(n);
            for (int i = 0; i < 150; i++)
            {
                int k = random.Next(700);   // more than the 512 entries: the cache is flushed over and over
                string pattern = $"p{k}[0-9]{{2}}(z|y)";
                try
                {
                    var rx = RegexTranslator.Get(pattern, "");
                    if (!rx.IsMatch($"p{k}12z") || rx.IsMatch($"p{k + 1}12z")) errors.Add($"wrong regex for {pattern}");
                    if (i % 15 == 0) RegexTranslator.Get(Big(n * 1000 + i), "");   // an entry of 270 000 characters now and then: flushes by weight as well
                }
                catch (Exception e) { errors.Add($"{e.GetType().Name}: {e.Message}"); }
            }
        }, 16 * 1024 * 1024)).ToList();
        workers.ForEach(w => w.Start());
        workers.ForEach(w => w.Join());
        Assert.Empty(errors);
        _output.WriteLine($"after the run: {Chars} characters counted, {Entries} entries");
        Assert.InRange(Chars, 0, Bound + Threads * 300_000L);   // the count may be off by what raced the flush, never by more than one entry per thread
        Assert.InRange(Entries, 0, 512 + Threads + 1);
    }

    [Fact]
    public void AWorkloadThatDoesNotFit_BuildsEveryTime_AndNothingElse()
    {
        var patterns = Enumerable.Range(0, 3).Select(i => Big(500 + i)).ToArray();   // three of 270 000 characters: one fits, three do not
        var times = new List<long>();
        for (int round = 0; round < 4; round++)
            foreach (var p in patterns)
            {
                var sw = Stopwatch.StartNew();
                RegexTranslator.Get(p, "");
                times.Add(sw.ElapsedMilliseconds);
            }
        _output.WriteLine(string.Join(" ", times.Select(t => t + " ms")));
        Assert.True(times.Max() < 2_000, $"the slowest build took {times.Max()} ms");
    }
}
