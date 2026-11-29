using System.Diagnostics;
using Xunit.Abstractions;
using Xslt.XPath.Functions;

namespace Xslt.XPath.Tests;

/// <summary>
/// RT-05 independent review of the regex cost rule (R4). The rule says that an accepted pattern builds in about a second and a half; these are the families the first version of the rule did not charge
/// and that took seconds to hours although they were accepted (each measured by building the translated pattern, Release, .NET 10, 24-core desktop, one core):
/// an exactly counted literal (<c>a{1}</c> to <c>a{64}</c>, which .NET writes out as a string and folds into its neighbours: <c>a{64}</c> 20 000 times 4 s, 100 000 times 100 s), adjacent loops that can be empty
/// (<c>a*b*c*</c> 34 000 times 16 s, <c>(a*)(b*)</c> 50 000 times 14 s; at the limit of the rule hours), and the case-insensitive class of a wide range (<c>[U+0100-U+FFEF]</c> 100 000 times 25 s).
/// </summary>
[Collection("RegexTiming")]
public sealed class RegexCostSoundnessReviewTests(ITestOutputHelper output) : IDisposable
{
    public void Dispose() { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); }   // the garbage of these tests (gigabytes) is gone before StreamingMemoryTests measure the live heap

    private static string Outcome(string pattern, string flags, int seconds = 40)
    {
        string result = "HANG";
        var thread = new Thread(() =>
        {
            try { RegexTranslator.Get(pattern, flags, true, true); result = "ok"; }
            catch (XPathErrorException e) { result = e.ErrorCode; }
            catch (Exception e) { result = e.GetType().Name; }
        }, 256 * 1024 * 1024) { IsBackground = true };
        thread.Start();
        return thread.Join(TimeSpan.FromSeconds(seconds)) ? result : "HANG";
    }

    private static string Repeat(string unit, int count) => string.Concat(Enumerable.Repeat(unit, count));

    /// <summary>Each of these was accepted and took from half a minute to hours; now it is refused by the translator, in far less than a second.</summary>
    [Theory]
    [InlineData("a{1}", 1_000_000, "")]
    [InlineData("a{2}", 1_000_000, "")]
    [InlineData("a{64}", 200_000, "")]
    [InlineData("a{1,1}", 1_000_000, "")]
    [InlineData(@"\.{3}", 500_000, "")]
    [InlineData("ab{2}", 500_000, "")]
    [InlineData("a*b*", 100_000, "")]
    [InlineData("a?b?", 100_000, "")]
    [InlineData("a*b+", 100_000, "")]
    [InlineData("a*b*c*", 100_000, "")]
    [InlineData("(a*)(b*)", 100_000, "")]
    [InlineData("(?:a*b*)", 100_000, "")]
    [InlineData("[ab]*[cd]*", 100_000, "")]
    [InlineData("a{0,5}b{0,5}", 100_000, "")]
    [InlineData("a*b*", 100_000, "i")]
    [InlineData("[Ā-￯]", 100_000, "i")]
    [InlineData("[^a-z]", 1_000_000, "i")]
    [InlineData("^$", 400_000, "m")]
    [InlineData("^$", 3_000_000, "")]
    public void TheFamiliesTheFirstRuleDidNotCharge_AreRefused(string unit, int count, string flags)
    {
        var sw = Stopwatch.StartNew();
        string code = Outcome(Repeat(unit, count), flags);
        output.WriteLine($"{count} x {unit} ({flags}): {code} after {sw.ElapsedMilliseconds} ms");
        Assert.Equal("XSEC0002", code);
        Assert.True(sw.ElapsedMilliseconds < 10_000, $"refused only after {sw.ElapsedMilliseconds} ms");
    }

    /// <summary>Two terms of the rule that no pin of RegexCostRuleTests depends on (a mutant without them survived there): the capturing group (30), and the case-insensitive letter (12).</summary>
    [Fact]
    public void TheGroupAndTheCaseLetterTerms_AreWhatRefuses_TheseTwo()
    {
        var sw = Stopwatch.StartNew();
        Assert.Equal("XSEC0002", Outcome(Repeat("()", 1_000_000), ""));       // 2 characters each: only the group term (about 32 units) puts it over
        Assert.Equal("XSEC0002", Outcome(Repeat("a", 3_000_000), "i"));       // 6 characters each, 18 million in all: only the letter term puts it over
        output.WriteLine($"refused after {sw.ElapsedMilliseconds} ms");
        Assert.True(sw.ElapsedMilliseconds < 10_000);
    }

    /// <summary>The terms that only these sizes depend on (mutants without them survived): a class atom (100), a negated case-insensitive class (200 more) and a loop node (4).</summary>
    [Fact]
    public void TheClassAndLoopNodeTerms_AreWhatRefuses_TheseThree()
    {
        Assert.Equal("XSEC0002", Outcome(Repeat("[ab]", 250_000), ""));          // 4 characters each, 1 million in all: only the class atom puts it over
        Assert.Equal("XSEC0002", Outcome(Repeat("[^a]", 70_000), "i"));          // about 80 characters each: only the case-insensitive negated class term puts it over
        Assert.Equal("XSEC0002", Outcome(Repeat("a+", 3_500_000), ""));          // 2 characters each, 7 million in all, no loop that can be empty: only the loop node puts it over
    }

    /// <summary>The same families at a size that is plainly legitimate (a thousand pieces) still build, and quickly.</summary>
    [Theory]
    [InlineData("a{1}", 5_000, "")]
    [InlineData("a{64}", 1_000, "")]
    [InlineData(@"\.{3}", 5_000, "")]
    [InlineData("a*b*", 5_000, "")]
    [InlineData("a*b*c*", 3_000, "")]
    [InlineData("(a*)(b*)", 5_000, "")]
    [InlineData("[ab]*[cd]*", 5_000, "")]
    [InlineData("a{0,5}b{0,5}", 5_000, "")]
    [InlineData("[Ā-￯]", 1_000, "i")]
    [InlineData("[^a-z-[b]]", 5_000, "i")]
    public void TheSameFamilies_AtAPlausibleSize_Build(string unit, int count, string flags)
    {
        var sw = Stopwatch.StartNew();
        string code = Outcome(Repeat(unit, count), flags);
        output.WriteLine($"{count} x {unit} ({flags}): {code} in {sw.ElapsedMilliseconds} ms");
        Assert.Equal("ok", code);
        Assert.True(sw.ElapsedMilliseconds < 5_000, $"{sw.ElapsedMilliseconds} ms");
    }

    /// <summary>Counted pieces that .NET does not write out stay free: a count above 64, a group with an exact count, a class with one, and loops that cannot be empty.</summary>
    [Fact]
    public void WhatIsLinear_StaysAccepted()
    {
        Assert.Equal("ok", Outcome(Repeat("a{65}", 3_000), ""));
        Assert.Equal("ok", Outcome(Repeat("(?:ab){2}", 3_000), ""));
        Assert.Equal("ok", Outcome(Repeat("[ab]{2}", 3_000), ""));
        // loops that cannot be empty (minimum 1 or more) are linear and are not counted: a+b+ builds in 8 ms at 12 000 times
        Assert.Equal("ok", Outcome(Repeat("a+b+", 100_000), ""));
        Assert.Equal("ok", Outcome(Repeat("[ab]+[cd]+", 50_000), ""));
        Assert.Equal("ok", Outcome(Repeat("a{100}b{100}", 10_000), ""));
        Assert.Equal("ok", Outcome("(a*)*" + Repeat("x", 100_000), ""));
        // loops in different top-level branches are different concatenations
        Assert.Equal("ok", Outcome(string.Join("|", Enumerable.Range(0, 20_000).Select(i => $"w{i}a*b*c*")), ""));
        // and so are the branches of a group: an alternation is one node to the enclosing concatenation, whatever its branches hold (30 000 branches with a loop each)
        Assert.Equal("ok", Outcome("^(" + string.Join("|", Enumerable.Range(0, 30_000).Select(i => $"k{i}x*")) + ")$", ""));
    }

    /// <summary>The cost of the conservatism: more than about 25 000 loops that can be empty in one concatenation are refused although some families of them are linear (ab*, a*?b*?, (a|b)*, (?:ab)*(?:cd)*, which build in 10 to 130 ms at the limit). Real patterns hold a few dozen.</summary>
    [Fact]
    public void TheLimitOnLoopsThatCanBeEmpty_IsAbout25000_PerConcatenation()
    {
        Assert.Equal("ok", Outcome(Repeat("ab*", 20_000), ""));
        Assert.Equal("XSEC0002", Outcome(Repeat("ab*", 30_000), ""));
        Assert.Equal("ok", Outcome("(?:" + Repeat("ab*", 12_000) + ")", ""));   // counted in its own concatenation and again in the enclosing one: a group of one branch is flattened by the constructor
        Assert.Equal("XSEC0002", Outcome("(?:" + Repeat("ab*", 30_000) + ")", ""));
    }

    /// <summary>The first sizes the rule accepts (measured on this machine at 80 to 90 percent of the refusal point) build in under a second or two; the limit here is eight seconds, for a slower or a loaded machine. About 15 s of CPU: behind XSLT_SLOW_TESTS=1, like the hostile-input suite (a full solution run loads the machine, and timing tests of other assemblies flake).</summary>
    [SlowTheory]
    [InlineData("a{1}", 60_000, "")]
    [InlineData("a{64}", 8_000, "")]
    [InlineData(@"\.{3}", 36_000, "")]
    [InlineData("a*b*", 11_000, "")]
    [InlineData("a?b?", 11_000, "")]
    [InlineData("a*b+", 11_000, "")]
    [InlineData("a*b*c*", 7_500, "")]
    [InlineData("(a*)(b*)", 10_000, "")]
    [InlineData("(?:a*b*)", 10_000, "")]
    [InlineData("[ab]*[cd]*", 11_000, "")]
    [InlineData("a{0,5}b{0,5}", 11_000, "")]
    [InlineData("[Ā-￯]", 4_000, "i")]
    [InlineData("[^a-z]", 40_000, "i")]
    public void AcceptedNearTheLimit_BuildsInBoundedTime(string unit, int count, string flags)
    {
        var sw = Stopwatch.StartNew();
        string code = Outcome(Repeat(unit, count), flags);
        output.WriteLine($"{count} x {unit} ({flags}): {code} in {sw.ElapsedMilliseconds} ms");
        Assert.True(sw.ElapsedMilliseconds < 8_000, $"{sw.ElapsedMilliseconds} ms ({code})");
    }

    /// <summary>The default-run version: a third of the first accepted sizes, a tenth of a second each.</summary>
    [Theory]
    [InlineData("a{64}", 3_000, "")]
    [InlineData("a*b*c*", 2_500, "")]
    [InlineData("(a*)(b*)", 3_500, "")]
    [InlineData("[0100-FFEF]", 1_300, "i")]
    [InlineData("[^a-z]", 14_000, "i")]
    public void AcceptedAtAThirdOfTheLimit_BuildsQuickly(string unit, int count, string flags)
    {
        var sw = Stopwatch.StartNew();
        string code = Outcome(Repeat(unit, count), flags);
        output.WriteLine($"{count} x {unit} ({flags}): {code} in {sw.ElapsedMilliseconds} ms");
        Assert.Equal("ok", code);
        Assert.True(sw.ElapsedMilliseconds < 5_000, $"{sw.ElapsedMilliseconds} ms");
    }

    [Theory]
    [InlineData(@"a\|b", "a", "", false)]
    [InlineData(@"a\|b", "a|b", "", true)]
    [InlineData(@"\(a\)", "a", "", false)]
    [InlineData(@"\(a\)", "(a)", "", true)]
    [InlineData(@"a\*", "aa", "", false)]
    [InlineData(@"a\+", "aa", "", false)]
    [InlineData(@"a\?", "a", "", false)]
    [InlineData(@"\[a\]", "[a]", "", true)]
    [InlineData(@"\[a\]", "a", "", false)]
    [InlineData(@"\^a", "a", "", false)]
    [InlineData(@"\^a", "^a", "", true)]
    [InlineData(@"a\$", "a", "", false)]
    [InlineData(@"a\$", "a$", "", true)]
    // NeedsEscape must keep '{' and '}' together: both emitted raw after an atom are a quantifier to .NET (a mutant without only one of them is equivalent, and survived RegexCostRuleTests and 150 000 random cases)
    [InlineData(@"a\{3\}", "a{3}", "", true)]
    [InlineData(@"a\{3\}", "aaa", "", false)]
    [InlineData(@"a\{2,3\}", "a{2,3}", "", true)]
    [InlineData(@"a\{2,3\}", "aa", "", false)]
    [InlineData("a{2}b", "aab", "", true)]
    [InlineData("a{2}b", "ab", "", false)]
    [InlineData(@"\.{3}", "...", "", true)]
    [InlineData(@"\.{3}", "..", "", false)]
    [InlineData("é{2}", "éé", "", true)]
    [InlineData("a{1,1}b", "ab", "", true)]
    [InlineData("(a*)(b*)c", "aabbc", "", true)]
    [InlineData("[Ā-ſ]+", "ā", "i", true)]
    [InlineData("[^a-z]", "Q", "i", false)]
    [InlineData("[^a-z]", "1", "i", true)]
    public void TheMatchingIsUnchanged(string pattern, string input, string flags, bool expected) =>
        Assert.Equal(expected, RegexTranslator.Get(pattern, flags, true, true).IsMatch(input));

    /// <summary>
    /// The class caps stop the translation before it allocates gigabytes. Allocation is sampled on the thread that does the work: <c>RegexCostRuleTests.NestedClassSubtractions_AddUp</c> samples
    /// <c>GC.GetAllocatedBytesForCurrentThread()</c> on the test thread while <c>Outcome</c> works on a thread of its own, so its assertion measures nothing (mutants of the class cap and of the
    /// enclosing-class carry survived it).
    /// </summary>
    [Fact]
    public void TheClassCaps_StopTheTranslation_BeforeItAllocatesGigabytes()
    {
        static (string Code, long Bytes) Run(string pattern)
        {
            string code = "?"; long delta = 0;
            var thread = new Thread(() =>
            {
                GC.Collect();
                long before = GC.GetAllocatedBytesForCurrentThread();
                try { RegexTranslator.Get(pattern, "", true, true); code = "ok"; }
                catch (XPathErrorException e) { code = e.ErrorCode; }
                delta = GC.GetAllocatedBytesForCurrentThread() - before;
            }, 256 * 1024 * 1024);
            thread.Start();
            thread.Join();
            return (code, delta);
        }

        // 400 levels of a subtraction, 60 \p{L} each: every level is far below the limit of one class, the enclosing classes have to count
        var nested = Run(Repeat("[" + Repeat(@"\p{L}", 60) + "-", 400) + "[q]" + Repeat("]", 400));
        output.WriteLine($"nested subtractions: {nested.Code}, {nested.Bytes >> 20} MB");
        Assert.Equal("XSEC0002", nested.Code);
        Assert.True(nested.Bytes < 64L << 20, $"{nested.Bytes >> 20} MB were allocated before the cap fired");

        // one class of 60 000 \p{L}: refused at the cap of a class, not after 3.5 GB
        var wide = Run("[" + Repeat(@"\p{L}", 60_000) + "]");
        output.WriteLine($"one wide class: {wide.Code}, {wide.Bytes >> 20} MB");
        Assert.Equal("XSEC0002", wide.Code);
        Assert.True(wide.Bytes < 64L << 20, $"{wide.Bytes >> 20} MB were allocated before the cap fired");
    }
}

/// <summary>A theory that runs only with <c>XSLT_SLOW_TESTS=1</c>, as the slow facts of the hostile-input suite (Transform tests) do.</summary>
public sealed class SlowTheoryAttribute : TheoryAttribute
{
    public SlowTheoryAttribute()
    {
        if (Environment.GetEnvironmentVariable("XSLT_SLOW_TESTS") != "1") Skip = "slow timing test: set XSLT_SLOW_TESTS=1 to run it";
    }
}
