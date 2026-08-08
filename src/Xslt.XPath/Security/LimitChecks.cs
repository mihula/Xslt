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
    public static long? MaxString(DynamicContext c) => c.Security?.Limits.MaxStringLength;

    /// <summary>The sequence length limit of the active policy, or null.</summary>
    public static long? MaxSequence(DynamicContext c) => c.Security?.Limits.MaxSequenceLength;

    /// <summary>The regex match timeout of the active policy (null when unset or not positive), clamped to what <see cref="Regex"/> accepts.</summary>
    public static TimeSpan? RegexTimeout(DynamicContext c)
    {
        if (c.Security?.Limits.RegexMatchTimeout is not { } t || t <= TimeSpan.Zero) return null;
        var max = TimeSpan.FromMilliseconds(int.MaxValue - 1);
        return t > max ? max : t;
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

    /// <summary>The XSEC0006 error for a regex that ran out of its time budget.</summary>
    public static SecurityPolicyException RegexBudget(RegexMatchTimeoutException e) =>
        SecurityPolicyException.RegexBudget($"The regular expression exceeded the match time limit of {e.MatchTimeout.TotalMilliseconds:0} ms (RegexMatchTimeout)");
}
