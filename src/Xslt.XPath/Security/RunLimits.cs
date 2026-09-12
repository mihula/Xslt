namespace Xslt.XPath.Security;

/// <summary>
/// The part of the limits of a run that the evaluator reads while it works, held flat so that a check site is one flag test and one load (LIM4a): the execution budget it ticks
/// and the limits on sequence length, string length and regular-expression match time. Immutable; null (not an empty object) when none of the four is set.
/// </summary>
internal sealed class RunLimits
{
    private RunLimits(ExecutionBudget? budget, long? maxSequenceLength, long? maxStringLength, TimeSpan? regexMatchTimeout)
    {
        Budget = budget; MaxSequenceLength = maxSequenceLength; MaxStringLength = maxStringLength; RegexMatchTimeout = regexMatchTimeout;
    }

    /// <summary>The execution budget of the run (shared by nested runs); null without a step, time, depth or token limit.</summary>
    public readonly ExecutionBudget? Budget;
    public readonly long? MaxSequenceLength;
    public readonly long? MaxStringLength;
    /// <summary>Stored already clamped to what <see cref="System.Text.RegularExpressions.Regex"/> accepts; null when unset or not positive.</summary>
    public readonly TimeSpan? RegexMatchTimeout;

    /// <summary>The limits to read for <paramref name="limits"/> and <paramref name="budget"/>, or null when there is nothing to read or tick.</summary>
    public static RunLimits? For(SecurityLimits limits, ExecutionBudget? budget)
    {
        TimeSpan? timeout = null;
        if (limits.RegexMatchTimeout is { } t && t > TimeSpan.Zero)
        {
            var max = TimeSpan.FromMilliseconds(int.MaxValue - 1);
            timeout = t > max ? max : t;
        }
        if (budget == null && limits.MaxSequenceLength == null && limits.MaxStringLength == null && timeout == null) return null;
        return new RunLimits(budget, limits.MaxSequenceLength, limits.MaxStringLength, timeout);
    }
}
