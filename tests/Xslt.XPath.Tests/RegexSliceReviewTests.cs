using System.Diagnostics;
using System.Text;
using Xunit.Abstractions;
using Xslt.XPath.Functions;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Tests;

/// <summary>
/// RT-05 independent review: regex slicing must not change results, and the translated-length cap must hold for every construct that expands (a character class is one atom).
/// </summary>
public sealed class RegexSliceReviewTests(ITestOutputHelper output)
{
    private static string Eval(string xpath, CancellationToken token = default)
    {
        var expr = XPathExpression.Compile(xpath);
        return string.Join("|", expr.Evaluate(new DynamicContext(), token).Select(i => i.StringValue));
    }

    private static string Bounded(Func<string> action, int seconds)
    {
        string result = "HANG";
        var t = new Thread(() =>
        {
            try { result = action(); }
            catch (XPathErrorException e) { result = e.ErrorCode; }
            catch (Exception e) { result = e.GetType().Name; }
        }, 64 * 1024 * 1024) { IsBackground = true };
        t.Start();
        return t.Join(TimeSpan.FromSeconds(seconds)) ? result : "HANG";
    }

    [Theory]
    [InlineData("string-length(replace(string-join((for $i in 1 to 300000 return 'ab'), ''), '(a)(b)', '$2$1'))")]
    [InlineData("count(tokenize(string-join((for $i in 1 to 300000 return 'ab'), ''), 'b'))")]
    [InlineData("matches(string-join((for $i in 1 to 300000 return 'ab'), ''), '^(ab)*$')")]
    [InlineData("replace('abracadabra', 'a(.)', '[$1]')")]
    [InlineData("string-join(tokenize('a1b22c333d', '[0-9]+'), ',')")]
    public void SameResult_WithAndWithoutToken(string xpath)
    {
        string plain = Eval(xpath);
        using var never = new CancellationTokenSource();
        var sw = Stopwatch.StartNew();
        string withToken = Eval(xpath, never.Token);
        output.WriteLine($"{xpath} => {plain.Length} chars, token run {sw.ElapsedMilliseconds} ms");
        Assert.Equal(plain, withToken);
    }

    [Fact]
    public void ACharacterClass_IsAnAtom_ButTheCapStillHolds()
    {
        // one class with 20 000 category escapes: 20 000 x ~7 500 chars would be 150 million characters in ONE atom
        string pattern = "[" + string.Concat(Enumerable.Repeat(@"\p{L}", 20_000)) + "]";
        var sw = Stopwatch.StartNew();
        string code = Bounded(() => { RegexTranslator.Get(pattern, ""); return "ok"; }, 60);
        output.WriteLine($"class of 20000 escapes: {code} after {sw.ElapsedMilliseconds} ms");
        Assert.Equal("XSEC0002", code);
    }

    [Fact]
    public void ANestedClassSubtraction_IsCapped()
    {
        string pattern = "[" + string.Concat(Enumerable.Repeat(@"\p{L}", 200)) + "-[" + string.Concat(Enumerable.Repeat(@"\p{N}", 200)) + "]]";
        var sw = Stopwatch.StartNew();
        string code = Bounded(() => { RegexTranslator.Get(pattern, ""); return "ok"; }, 60);
        output.WriteLine($"subtraction class: {code} after {sw.ElapsedMilliseconds} ms");
        Assert.Equal("XSEC0002", code);
    }

    [Theory]
    [InlineData(@"\i")]
    [InlineData(@"\c")]
    [InlineData(@"\I")]
    [InlineData(@"\C")]
    [InlineData(@"\w")]
    [InlineData(@"\W")]
    [InlineData(@"\s")]
    [InlineData(@"\d")]
    [InlineData(@"\p{L}")]
    [InlineData(@"\P{L}")]
    [InlineData(@"\p{IsBasicLatin}")]
    [InlineData(@"[\i-[:]]")]
    public void HowManyOfThemFit(string unit)
    {
        int lo = 1, hi = 2000;
        while (lo < hi)
        {
            int mid = (lo + hi + 1) / 2;
            string code = Bounded(() => { RegexTranslator.Get(string.Concat(Enumerable.Repeat(unit, mid)), ""); return "ok"; }, 60);
            if (code == "ok") lo = mid; else hi = mid - 1;
        }
        output.WriteLine($"{unit}: up to {lo} repetitions");
        Assert.True(lo >= 20, $"{unit} fits only {lo} times");
    }

    [Fact]
    public void LongLiteralAlternation_OfRealisticSize_IsAccepted()
    {
        // 20 000 keywords of ~10 chars (200 KB pattern): a legitimate large regex (word list)
        var words = Enumerable.Range(0, 20_000).Select(i => "kw" + i.ToString("D6"));
        string pattern = "^(" + string.Join("|", words) + ")$";
        var sw = Stopwatch.StartNew();
        string code = Bounded(() => { RegexTranslator.Get(pattern, ""); return "ok"; }, 60);
        output.WriteLine($"word list alternation, {pattern.Length} pattern chars: {code} after {sw.ElapsedMilliseconds} ms");
        Assert.Equal("ok", code);
    }

    [Fact]
    public void ARegexThatSucceededUnderTheCap_SameAnswerAsBefore()
    {
        Assert.Equal("true", Eval("string(matches('x', '[\\p{L}\\p{N}\\p{P}\\p{S}]'))"));
        Assert.Equal("true", Eval("string(matches('é', '\\p{L}+'))"));
    }
}

public sealed class RegexClassScaleProbe(ITestOutputHelper output)
{
    [Theory]
    [InlineData(5_000)]
    [InlineData(20_000)]
    [InlineData(60_000)]
    public void ClassOfManyEscapes_TimeAndMemoryBeforeTheCapFires(int n)
    {
        string pattern = "[" + string.Concat(Enumerable.Repeat(@"\p{L}", n)) + "]";
        GC.Collect();
        long before = GC.GetTotalAllocatedBytes(true);
        var sw = Stopwatch.StartNew();
        string code;
        try { RegexTranslator.Get(pattern, ""); code = "ok"; } catch (XPathErrorException e) { code = e.ErrorCode; }
        output.WriteLine($"{n} escapes (pattern {pattern.Length} chars): {code} after {sw.ElapsedMilliseconds} ms, allocated {(GC.GetTotalAllocatedBytes(true) - before) / (1 << 20)} MB");
    }
}

public sealed class RegexCapProbe(ITestOutputHelper output)
{
    [Theory]
    [InlineData(@"\w", 41)]
    [InlineData(@"\w", 60)]
    [InlineData(@"\w", 100)]
    [InlineData(@"\W", 100)]
    [InlineData(@"\p{L}", 100)]
    [InlineData(@"\c", 400)]
    public void ConstructionTime(string unit, int n)
    {
        string pattern = string.Concat(Enumerable.Repeat(unit, n));
        var sw = Stopwatch.StartNew();
        string code;
        try { RegexTranslator.Get(pattern, ""); code = "ok"; } catch (XPathErrorException e) { code = e.ErrorCode; }
        output.WriteLine($"{n} x {unit}: {code} after {sw.ElapsedMilliseconds} ms");
    }
}
