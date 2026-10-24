using System.Text.RegularExpressions;
using Xslt.XPath.Evaluation;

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

    /// <summary>The string length limit of the active policy, or null.</summary>
    public static long? MaxString(DynamicContext c) => c.Limits?.MaxStringLength;

    /// <summary>The sequence length limit of the active policy, or null.</summary>
    public static long? MaxSequence(DynamicContext c) => c.Limits?.MaxSequenceLength;

    /// <summary>The node count limit of the active policy, or null. SECREV2-4: read from the policy (the run limits do not carry it), so only for operations that build a tree.</summary>
    public static long? MaxNodes(DynamicContext c) => c.SecurityState?.Policy.Limits.MaxNodes;

    /// <summary>The regex match timeout of the active policy (null when unset or not positive), clamped to what <see cref="Regex"/> accepts.</summary>
    public static TimeSpan? RegexTimeout(DynamicContext c) => c.Limits?.RegexMatchTimeout;   // already clamped by RunLimits.For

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

    /// <summary>The XSEC0006 error for a regex that ran out of its time budget.</summary>
    public static SecurityPolicyException RegexBudget(RegexMatchTimeoutException e) =>
        SecurityPolicyException.RegexBudget($"The regular expression exceeded the match time limit of {e.MatchTimeout.TotalMilliseconds:0} ms (RegexMatchTimeout)");
}
