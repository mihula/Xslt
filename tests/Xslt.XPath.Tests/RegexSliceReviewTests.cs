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
    public void ACharacterClass_IsAnAtom_AndTheCapStopsItWhileItIsRead()
    {
        // one class with 60 000 category escapes (a pattern of 300 KB): without a check inside the class every member is expanded first (measured: 3.5 GB allocated, 3 s, and
        // 200 000 escapes ran out of memory); with it the translation stops at the cap after a few MB
        string pattern = "[" + string.Concat(Enumerable.Repeat(@"\p{L}", 60_000)) + "]";
        GC.Collect();
        long before = GC.GetAllocatedBytesForCurrentThread();
        var sw = Stopwatch.StartNew();
        string code;
        try { RegexTranslator.Get(pattern, ""); code = "ok"; } catch (XPathErrorException e) { code = e.ErrorCode; }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        output.WriteLine($"class of 60000 escapes: {code} after {sw.ElapsedMilliseconds} ms, {allocated >> 20} MB");
        Assert.Equal("XSEC0002", code);
        Assert.True(allocated < 64L << 20, $"{allocated >> 20} MB were allocated before the cap fired");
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

