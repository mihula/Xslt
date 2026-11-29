using System.Diagnostics;
using System.Text.RegularExpressions;
using Xunit.Abstractions;
using Xslt.XPath.Functions;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Tests;

/// <summary>
/// RT-05 review (R4): the translated regex is bounded by an estimated construction cost (<see cref="RegexTranslator.MaxCost"/>), not by its length. These are the regression pins of that rule:
/// the patterns that built before the length cap (and many more) still build, literal text is a linear run, and the families on which the .NET constructor is superlinear are refused
/// (non-catchable XSEC0002) long before they cost seconds. The numbers behind the weights are in docs/security.md, "Regular expressions under a token or a deadline".
/// </summary>
public sealed class RegexCostRuleTests(ITestOutputHelper output)
{
    private static string Outcome(string pattern, string flags = "")
    {
        string result = "HANG";
        var thread = new Thread(() =>
        {
            try { RegexTranslator.Get(pattern, flags, true, true); result = "ok"; }
            catch (XPathErrorException e) { result = e.ErrorCode; }
            catch (Exception e) { result = e.GetType().Name; }
        }, 256 * 1024 * 1024) { IsBackground = true };
        thread.Start();
        return thread.Join(TimeSpan.FromSeconds(90)) ? result : "HANG";
    }

    private static string Repeat(string unit, int count) => string.Concat(Enumerable.Repeat(unit, count));

    /// <summary>What the length cap of 524 288 characters refused: 41 times \w, 56 times \W, 71 times \p{L}, 156 times \C; every count here is at least 20 times higher than the first refusal and well below the measured maximum.</summary>
    [Theory]
    [InlineData(@"\w", 1000)]
    [InlineData(@"\W", 1000)]
    [InlineData(@"\p{L}", 1000)]
    [InlineData(@"\P{L}", 500)]
    [InlineData(@"\d", 10_000)]
    [InlineData(@"\D", 1000)]
    [InlineData(@"\C", 1000)]
    [InlineData(@"\S", 1000)]
    [InlineData(@"\s", 100_000)]
    [InlineData(@"\i", 5000)]
    [InlineData(@"\p{IsBasicLatin}", 100_000)]
    [InlineData(@"[\p{L}-[\p{N}]]", 1000)]
    [InlineData(@"[^\w]", 1000)]
    [InlineData(".", 100_000)]
    [InlineData("(.)", 100_000)]
    [InlineData(@"(\w)", 1000)]
    public void WhatTheLengthCapRefused_Builds(string unit, int count)
    {
        var sw = Stopwatch.StartNew();
        string code = Outcome(Repeat(unit, count));
        output.WriteLine($"{count} x {unit}: {code} in {sw.ElapsedMilliseconds} ms");
        Assert.Equal("ok", code);
    }

    [Fact]
    public void LiteralText_IsALinearRun_WhateverItsPunctuation()
    {
        // 21 characters, 8 of them were \uXXXX escapes (one node each, quadratic); now they are one string
        string text = Repeat("hello, world - x_y é ", 100_000);
        var sw = Stopwatch.StartNew();
        Assert.Equal("ok", Outcome(text));
        output.WriteLine($"{text.Length} characters of text: {sw.ElapsedMilliseconds} ms");
        Assert.True(sw.ElapsedMilliseconds < 20_000);
        Assert.Equal("ok", Outcome(Repeat("a", 10_000_000)));
        Assert.Equal("ok", Outcome(Repeat("é", 5_000_000)));
        Assert.Equal("ok", Outcome(Repeat("é", 1_000_000), "i"));
        Assert.Equal("ok", Outcome(Repeat("a b", 20_000), "q"));   // the q flag escapes every space
    }

    [Fact]
    public void CompactPatterns_CostNothing()
    {
        foreach (string p in new[] { "(a{1000}){1000}", ".{1,100000000}", @"\p{L}{1,2147483647}", @"(\w{1,40000}){1,40000}", "(a|b){1,1000000000}", "((a{100}){100}){100000}" })
            Assert.Equal("ok", Outcome(p));
    }

    [Fact]
    public void RealisticLargePatterns_Build()
    {
        var words = Enumerable.Range(0, 20_000).Select(i => "kw" + i.ToString("D6"));
        Assert.Equal("ok", Outcome("^(" + string.Join("|", words) + ")$"));
        var random = new Random(1);
        string Word() => new(Enumerable.Range(0, 8).Select(_ => (char)('a' + random.Next(26))).ToArray());
        Assert.Equal("ok", Outcome("^(" + string.Join("|", Enumerable.Range(0, 20_000).Select(_ => Word())) + ")$"));
        // a hundred host names, each with escaped dots, and a hundred alternatives of mixed classes
        Assert.Equal("ok", Outcome(string.Join("|", Enumerable.Range(0, 2000).Select(i => $"www{i}\\.example\\.com"))));
        Assert.Equal("ok", Outcome(string.Join("|", Enumerable.Range(0, 500).Select(i => $"[\\p{{L}}\\p{{N}}_-]{{1,{i % 40 + 1}}}@\\w+\\.(com|org)"))));
    }

    /// <summary>Each of these took 1.2 to 6 s (or tens of seconds for a hostile size) to build before; they are refused, and the refusal comes from the translator, after a bounded amount of work.</summary>
    [Theory]
    [InlineData("escaped dots", @"\.", 200_000, "")]
    [InlineData("word and escaped dot", @"abcdefgh\.", 100_000, "")]
    [InlineData("one-character classes", "[é]", 200_000, "")]
    [InlineData("non-capturing groups", "(?:abc)", 200_000, "")]
    [InlineData("astral literals", "😀", 200_000, "")]
    [InlineData("letter and astral literal", "a😀", 200_000, "")]
    [InlineData("spaces with the q flag", " ", 3_000_000, "q")]
    [InlineData("dots", ".", 2_000_000, "")]
    [InlineData("capturing dots", "(.)", 1_000_000, "")]
    [InlineData("case-insensitive letters", "a", 5_000_000, "i")]
    public void TheQuadraticAndLargeFamilies_AreRefused(string name, string unit, int count, string flags)
    {
        string pattern = Repeat(unit, count);
        var sw = Stopwatch.StartNew();
        string code = Outcome(pattern, flags);
        output.WriteLine($"{name}: {count} x {unit}: {code} after {sw.ElapsedMilliseconds} ms");
        Assert.Equal("XSEC0002", code);
        Assert.True(sw.ElapsedMilliseconds < 15_000, $"{name} took {sw.ElapsedMilliseconds} ms to be refused");
    }

    [Fact]
    public void ARandomWordAlternation_IsBounded_ByItsBranches()
    {
        var random = new Random(7);
        string Word() => new(Enumerable.Range(0, 8).Select(_ => (char)('a' + random.Next(26))).ToArray());
        string pattern = string.Join("|", Enumerable.Range(0, 200_000).Select(_ => Word()));   // 1.8 MB; the constructor needs about 10 s for it
        var sw = Stopwatch.StartNew();
        Assert.Equal("XSEC0002", Outcome(pattern));
        output.WriteLine($"200 000 random words: refused after {sw.ElapsedMilliseconds} ms");
        Assert.True(sw.ElapsedMilliseconds < 10_000);
    }

    [Fact]
    public void ANegatedEscapeCostsAsMuchAsItTakesToTranslate()
    {
        // \S is 61 characters but takes the translator 0.5 ms (1 024 surrogate blocks): the length cap let 8 000 of them through (4 s), the cost caps them near 2 500
        var sw = Stopwatch.StartNew();
        Assert.Equal("XSEC0002", Outcome(Repeat(@"\S", 100_000)));
        output.WriteLine($"100 000 x \\S: refused after {sw.ElapsedMilliseconds} ms");
        Assert.True(sw.ElapsedMilliseconds < 10_000);
    }

    [Fact]
    public void NestedClassSubtractions_AddUp()
    {
        // each level is far below the limit of one class (about 460 \p{L}); together they are 400 levels of 60
        string pattern = Repeat("[" + Repeat(@"\p{L}", 60) + "-", 400) + "[q]" + Repeat("]", 400);
        GC.Collect();
        long before = GC.GetAllocatedBytesForCurrentThread();
        string code = Outcome(pattern);
        Assert.Equal("XSEC0002", code);
        Assert.True(GC.GetAllocatedBytesForCurrentThread() - before < 64L << 20, "the enclosing classes of a subtraction must count");
    }

    [Fact]
    public void AcceptedPatterns_BuildInBoundedTime()
    {
        // the accepted maximum of the families on which the constructor is superlinear: measured 0.5 to 1.8 s, with a margin of two for a slower or loaded machine
        string[] worst =
        [
            Repeat(@"\.", 50_000),
            Repeat(@"abcdefgh\.", 15_000),
            Repeat("(?:abc)", 35_000),
            string.Join("|", Enumerable.Range(0, 50_000).Select(i => new string((char)('a' + i % 26), 3) + (i * 7919 % 100_000).ToString("D5"))),
            Repeat(".", 400_000),
        ];
        foreach (string p in worst)
        {
            var sw = Stopwatch.StartNew();
            string code = Outcome(p);
            output.WriteLine($"{p.Length} characters: {code} in {sw.ElapsedMilliseconds} ms");
            if (code == "ok") Assert.True(sw.ElapsedMilliseconds < 6_000, $"{sw.ElapsedMilliseconds} ms");
        }
    }

    [Theory]
    [InlineData("a b-c,d_é😀", "a b-c,d_é😀", "", true)]
    [InlineData("é+", "ééé", "", true)]
    [InlineData("😀{2}", "😀😀", "", true)]
    [InlineData("😀{2}", "😀", "", false)]
    [InlineData("^[^é]$", "e", "", true)]
    [InlineData("É", "é", "i", true)]
    [InlineData("é", "É", "i", true)]
    [InlineData(@"\.", ".", "", true)]
    [InlineData(@"\.", "a", "", false)]
    [InlineData(@"a\|b", "a|b", "", true)]
    [InlineData(@"\{3\}", "{3}", "", true)]
    [InlineData("#a", "#a", "", true)]
    [InlineData("a b", "ab", "x", true)]
    [InlineData("a b", "a b", "", true)]
    [InlineData("a.b", "a.b", "q", true)]
    [InlineData("a.b", "axb", "q", false)]
    [InlineData(@"\\", "\\", "", true)]
    [InlineData("-_,;:<>=!@%&/~`'\"", "-_,;:<>=!@%&/~`'\"", "", true)]
    [InlineData("x(?:é)*y", "xéééy", "", true)]
    public void LiteralsAreMatchedAsBefore(string pattern, string input, string flags, bool expected)
    {
        Assert.Equal(expected, RegexTranslator.Get(pattern, flags, true, true).IsMatch(input));
    }
}
