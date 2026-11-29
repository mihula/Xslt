using System.Text.RegularExpressions;

namespace Xslt.XPath.Security;

/// <summary>
/// SEC5: boundary checks of the resource limits in <see cref="SecurityLimits"/>. Every call site reads the limit once (a null test when no policy
/// or no limit is set) and only then does any further work, so the default path neither allocates nor measures anything.
/// </summary>
internal static class LimitChecks
{
    /// <summary>XSEC0004 when <paramref name="token"/> was cancelled (the compile-time check of RT-05); one flag read otherwise.</summary>
    public static void ThrowIfCancelled(CancellationToken token)
    {
        if (token.IsCancellationRequested) throw SecurityPolicyException.Cancelled("The compilation was cancelled");
    }

    /// <summary>RT-05: <see cref="Stream.CopyTo(Stream)"/> in 80 KB pieces with a poll of <paramref name="token"/> after each (a stream that never ends, or ends after gigabytes, is otherwise read into memory to the end).</summary>
    public static void CopyToPolling(Stream from, Stream to, CancellationToken token)
    {
        var chunk = new byte[81920];
        int n;
        while ((n = from.Read(chunk, 0, chunk.Length)) > 0)
        {
            to.Write(chunk, 0, n);
            ThrowIfCancelled(token);
        }
    }

    /// <summary>RT-05 review (R5): as <see cref="CopyToPolling(Stream, Stream, CancellationToken)"/>, polling a budget (token and wall-clock deadline); the plain <c>CopyTo</c> when there is no budget.</summary>
    public static void CopyToPolling(Stream from, Stream to, ExecutionBudget? budget)
    {
        if (budget is not { Interruptible: true }) { from.CopyTo(to); return; }
        var chunk = System.Buffers.ArrayPool<byte>.Shared.Rent(81920);   // pooled: a default-policy compilation has a deadline, so every module is copied through here
        try
        {
            int n;
            while ((n = from.Read(chunk, 0, chunk.Length)) > 0)
            {
                to.Write(chunk, 0, n);
                budget.Poll();
            }
        }
        finally { System.Buffers.ArrayPool<byte>.Shared.Return(chunk, clearArray: true); }   // RT-05 independent review: cleared, so the text of one stylesheet is not what the next renter of the shared pool finds in its array
    }

    /// <summary>RT-05 review (R5): as <see cref="ReadToEnd(TextReader, CancellationToken)"/>, polling a budget (token and wall-clock deadline); the plain <c>ReadToEnd</c> when it cannot stop anything.</summary>
    public static string ReadToEnd(TextReader reader, ExecutionBudget? budget)
    {
        if (budget is not { Interruptible: true }) return reader.ReadToEnd();
        var text = new System.Text.StringBuilder();
        var chunk = System.Buffers.ArrayPool<char>.Shared.Rent(8192);
        try
        {
            int n;
            while ((n = reader.Read(chunk, 0, 8192)) > 0)
            {
                text.Append(chunk, 0, n);
                budget.Poll();
            }
        }
        finally { System.Buffers.ArrayPool<char>.Shared.Return(chunk, clearArray: true); }
        return text.ToString();
    }

    /// <summary>RT-05: <see cref="TextReader.ReadToEnd"/>, in 8 K pieces with a poll of <paramref name="token"/> after each when it can be cancelled (a reader that never ends is otherwise read until memory runs out).</summary>
    public static string ReadToEnd(TextReader reader, CancellationToken token)
    {
        if (!token.CanBeCanceled) return reader.ReadToEnd();
        var text = new System.Text.StringBuilder();
        var chunk = new char[8192];
        int n;
        while ((n = reader.Read(chunk, 0, chunk.Length)) > 0)
        {
            text.Append(chunk, 0, n);
            ThrowIfCancelled(token);
        }
        return text.ToString();
    }

    /// <summary>The string length limit of the active policy, or null.</summary>
    public static long? MaxString(DynamicContext c) => c.Limits?.MaxStringLength;

    /// <summary>The sequence length limit of the active policy, or null.</summary>
    public static long? MaxSequence(DynamicContext c) => c.Limits?.MaxSequenceLength;

    /// <summary>The node count limit of the active policy, or null. SECREV2-4: read from the policy (the run limits do not carry it), so only for operations that build a tree.</summary>
    public static long? MaxNodes(DynamicContext c) => c.SecurityState?.Policy.Limits.MaxNodes;

    /// <summary>The regex match timeout of the active policy (null when unset or not positive), clamped to what <see cref="Regex"/> accepts.</summary>
    public static TimeSpan? RegexTimeout(DynamicContext c)
    {
        var l = c.Limits;
        if (l == null) return null;
        var t = l.RegexMatchTimeout;   // already clamped by RunLimits.For
        return t == null && l.Budget is { Interruptible: true } b ? Slice(b) : t;
    }

    /// <summary>The first slice (milliseconds) of a regular-expression match under a budget that a token or deadline can stop (RT-05).</summary>
    private const int FirstRegexSliceMilliseconds = 250;

    /// <summary>
    /// RT-05: .NET interrupts a regular-expression match only through the match timeout, so under a budget that a cancellation token or a wall-clock deadline can stop, a match runs in slices:
    /// <c>250 ms</c>, doubling each time the match times out (<see cref="RegexRetry"/>). The budget is polled between slices, so a cancelled run stops within about the time the match has
    /// already taken; a catastrophic pattern under a policy without <c>RegexMatchTimeout</c> no longer outlives its token. A policy that sets the timeout keeps it exactly (it is the bound, a
    /// cancellation is seen after the match), and a budget without token and deadline (or no budget) is not sliced: nothing is retried there.
    /// </summary>
    private static TimeSpan Slice(ExecutionBudget budget)
    {
        long ms = (long)FirstRegexSliceMilliseconds << Math.Min(budget.RegexLevel, 20);
        if (budget.MillisecondsLeft is { } left && left < ms) ms = Math.Max(50, (left + 49) / 50 * 50);   // 50 ms steps: few distinct regex timeouts (the compiled regexes are cached per timeout)
        ms = Math.Min(ms, int.MaxValue - 1);
        return TimeSpan.FromMilliseconds(ms);
    }

    /// <summary>
    /// For an exception filter at the catch of a regular-expression function (<c>catch (RegexMatchTimeoutException e) when (RegexRetry(c, e))</c>): true when the timeout was only a slice of
    /// <see cref="Slice"/> (the policy sets no <c>RegexMatchTimeout</c>) and the budget is still running; the slice is doubled and the caller runs the whole function again with
    /// <see cref="Retried{TArg, T}"/> (the functions are pure). False: the catch below reports it, <see cref="RegexBudget(DynamicContext, RegexMatchTimeoutException)"/>. Never throws (it runs in a filter).
    /// </summary>
    public static bool RegexRetry(DynamicContext c, RegexMatchTimeoutException e)
    {
        var l = c.Limits;
        if (l?.RegexMatchTimeout != null || l?.Budget is not { Interruptible: true } b || b.Stopped) return false;
        b.RegexLevel++;
        return true;
    }

    /// <summary>
    /// Runs <paramref name="again"/> (the function the filter said to retry, a static lambda: a lambda that captures the arguments of the calling function would allocate its closure on every call, retry or not)
    /// and puts the slice back to the first one afterwards, so that the next match starts small again.
    /// </summary>
    public static T Retried<TArg, T>(DynamicContext c, TArg arg, Func<DynamicContext, TArg, T> again)
    {
        try { return again(c, arg); }
        finally { if (c.Limits?.Budget is { } b) b.RegexLevel = 0; }
    }

    /// <summary>XSEC0002 when a string of <paramref name="length"/> characters would exceed <paramref name="max"/>.</summary>
    public static void String(long length, long max)
    {
        if (length > max) throw SecurityPolicyException.LimitExceeded($"A string of {length} characters exceeds the limit of {max} (MaxStringLength)");
    }

    /// <summary>XSEC0002 when a sequence of <paramref name="length"/> items would exceed <paramref name="max"/>.</summary>
    public static void Sequence(long length, long max)
    {
        if (length > max) throw SecurityPolicyException.LimitExceeded($"A sequence of {length} items exceeds the limit of {max} (MaxSequenceLength)");
    }

    /// <summary>
    /// RT-08: XSEC0002 when the product of two integers, at least one of them beyond 64 bits, would have more than <paramref name="maxDigits"/> decimal digits
    /// (<c>MaxStringLength</c>: no number may be longer than the longest permitted string). Judged by bit length before the multiplication, so the work is never done; the estimate
    /// can be off by one digit.
    /// </summary>
    /// <remarks>
    /// S1 calibration: the digit limit is the smaller of <c>MaxStringLength</c> and <see cref="MaxProductDigits"/> (1 000 000). Measured on the development machine (.NET 10, one core, one run each):
    /// multiplication grows by about n^1.6 (squaring a 5 M-digit number, 10 M digits of product, 6.8 s; 10 M digits 21 s; 25 M digits 84 s; a 50 M-digit pair, the S1 string limit, about four minutes),
    /// but <c>BigInteger.ToString</c> is quadratic (100 000 digits 0.46 s, 300 000 digits 4 s, 1 000 000 digits 47 s; 10 M digits would take over an hour), and every integer is eventually printed.
    /// One conversion is an uninterruptible step, so the cap is set where the slowest operation on a permitted value stays under a minute: at 1 M digits printing takes about 47 s and a multiplication under a second.
    /// Parsing is cheaper (1 M digits 0.7 s, growing by about n^1.5) and is guarded by <see cref="NumberLexical"/> (SECREV2-2).
    /// </remarks>
    public static void IntegerProduct(Xdm.IAtomicValue a, Xdm.IAtomicValue b, long maxDigits)
    {
        long bits = BitLength(a) + BitLength(b);
        long digits = (long)(bits * 0.30103);   // log10(2)
        long cap = Math.Min(maxDigits, MaxProductDigits);
        if (digits > cap) throw SecurityPolicyException.LimitExceeded($"An xs:integer of about {digits} digits exceeds the limit of {cap} (MaxStringLength, at most {MaxProductDigits})");
    }

    private static long BitLength(Xdm.IAtomicValue v) => v switch
    {
        Xdm.XsBigInteger bi => (long)bi.Value.GetBitLength(),
        Xdm.XsInteger i => i.Value == long.MinValue ? 64 : 64 - System.Numerics.BitOperations.LeadingZeroCount((ulong)Math.Abs(i.Value)),
        _ => 64,
    };

    /// <summary>
    /// SECREV2-2: XSEC0002 when the lexical form of an xs:integer or xs:decimal (a cast or constructor argument) has more than the digits a run under a policy may parse:
    /// the smaller of <c>MaxStringLength</c> (when set) and <see cref="MaxProductDigits"/>. Parsing a number of n digits is superlinear and one uninterruptible step (measured: 9 M digits over 100 s),
    /// and the value could not be printed or multiplied within the same bound anyway. The length of the string stands in for the digit count (an upper bound, whitespace and sign included).
    /// </summary>
    public static void NumberLexical(long length, long? maxString)
    {
        long cap = maxString is { } m ? Math.Min(m, MaxProductDigits) : MaxProductDigits;
        if (length > cap) throw SecurityPolicyException.LimitExceeded($"A number of {length} characters exceeds the limit of {cap} digits (MaxStringLength, at most {MaxProductDigits})");
    }

    /// <summary>Largest product of two integers (decimal digits of the result) a run with a string limit may compute; see <see cref="IntegerProduct"/>.</summary>
    public const long MaxProductDigits = 1_000_000;

    /// <summary>As <see cref="RegexBudget(RegexMatchTimeoutException)"/>, but a budget that was cancelled or whose deadline passed reports that first (XSEC0004, XSEC0003): the timeout was a slice of it (RT-05).</summary>
    public static SecurityPolicyException RegexBudget(DynamicContext c, RegexMatchTimeoutException e)
    {
        c.Limits?.Budget?.Poll();
        return RegexBudget(e);
    }

    /// <summary>The XSEC0006 error for a regex that ran out of its time budget.</summary>
    public static SecurityPolicyException RegexBudget(RegexMatchTimeoutException e) =>
        SecurityPolicyException.RegexBudget($"The regular expression exceeded the match time limit of {e.MatchTimeout.TotalMilliseconds:0} ms (RegexMatchTimeout)");
}
