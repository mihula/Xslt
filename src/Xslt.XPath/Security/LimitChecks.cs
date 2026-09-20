using System.Text.RegularExpressions;
using Xslt.XPath.Evaluation;

namespace Xslt.XPath.Security;

/// <summary>
/// SEC5: boundary checks of the resource limits in <see cref="SecurityLimits"/>. Every call site reads the limit once (a null test when no policy
/// or no limit is set) and only then does any further work, so the default path neither allocates nor measures anything.
/// </summary>
internal static class LimitChecks
{
    /// <summary>The string length limit of the active policy, or null.</summary>
    public static long? MaxString(DynamicContext c) => c.Limits?.MaxStringLength;

    /// <summary>The sequence length limit of the active policy, or null.</summary>
    public static long? MaxSequence(DynamicContext c) => c.Limits?.MaxSequenceLength;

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
    public static void IntegerProduct(Xdm.IAtomicValue a, Xdm.IAtomicValue b, long maxDigits)
    {
        long bits = BitLength(a) + BitLength(b);
        long digits = (long)(bits * 0.30103);   // log10(2)
        if (digits > maxDigits) throw SecurityPolicyException.LimitExceeded($"An xs:integer of about {digits} digits exceeds the limit of {maxDigits} (MaxStringLength)");
    }

    private static long BitLength(Xdm.IAtomicValue v) => v switch
    {
        Xdm.XsBigInteger bi => (long)bi.Value.GetBitLength(),
        Xdm.XsInteger i => i.Value == long.MinValue ? 64 : 64 - System.Numerics.BitOperations.LeadingZeroCount((ulong)Math.Abs(i.Value)),
        _ => 64,
    };

    /// <summary>The XSEC0006 error for a regex that ran out of its time budget.</summary>
    public static SecurityPolicyException RegexBudget(RegexMatchTimeoutException e) =>
        SecurityPolicyException.RegexBudget($"The regular expression exceeded the match time limit of {e.MatchTimeout.TotalMilliseconds:0} ms (RegexMatchTimeout)");
}
