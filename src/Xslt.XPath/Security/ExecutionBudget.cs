namespace Xslt.XPath.Security;

/// <summary>
/// The execution budget of one run: a step (fuel) counter, an optional wall-clock deadline and an optional <see cref="CancellationToken"/>.
/// Engine code holds a nullable reference and calls <c>budget?.Tick()</c>; a run without any limit has no budget object at all (see <see cref="Create(long?, TimeSpan?, CancellationToken)"/>),
/// so the default path costs one null check at the tick sites and allocates nothing. The step counter is exact; the clock and the token are polled
/// every <see cref="PollInterval"/> steps. One budget may be shared by nested runs (fn:transform, xsl:evaluate): they consume the same fuel and deadline.
/// Single-threaded, like a run. Exhaustion throws <see cref="SecurityPolicyException"/> XSEC0003, cancellation XSEC0004.
/// </summary>
public sealed class ExecutionBudget
{
    /// <summary>Steps between two polls of the clock and the cancellation token (a power of two).</summary>
    public const int PollInterval = 1024;

    private long _fuel;
    private readonly long _deadline;   // Environment.TickCount64 value; long.MaxValue: none
    private readonly TimeSpan _timeout;
    private readonly long? _maxSteps;
    private readonly CancellationToken _token;

    private ExecutionBudget(long? maxSteps, TimeSpan? timeout, CancellationToken token)
    {
        _maxSteps = maxSteps;
        _fuel = maxSteps ?? long.MaxValue;
        _token = token;
        if (timeout is { } t) { _timeout = t; _deadline = Environment.TickCount64 + (long)Math.Ceiling(t.TotalMilliseconds); }
        else _deadline = long.MaxValue;
    }

    /// <summary>The budget for the given limits, or null when nothing is limited (no steps, no timeout, a token that cannot be cancelled).</summary>
    public static ExecutionBudget? Create(long? maxSteps, TimeSpan? wallClockTimeout, CancellationToken token = default) =>
        maxSteps == null && wallClockTimeout == null && !token.CanBeCanceled ? null : new ExecutionBudget(maxSteps, wallClockTimeout, token);

    /// <summary>The budget for <paramref name="limits"/> (<c>MaxSteps</c>, <c>WallClockTimeout</c>) and <paramref name="token"/>; null when unlimited.</summary>
    public static ExecutionBudget? Create(SecurityLimits limits, CancellationToken token = default) => Create(limits.MaxSteps, limits.WallClockTimeout, token);

    /// <summary>Steps still available (long.MaxValue when only a deadline or token applies).</summary>
    public long RemainingSteps => _fuel;

    /// <summary>Counts one step.</summary>
    public void Tick()
    {
        if (--_fuel < 0) Exhausted();
        if ((_fuel & (PollInterval - 1)) == 0) Poll();
    }

    /// <summary>Counts <paramref name="steps"/> steps at once (for a sort or other bulk work) and polls the clock and the token.</summary>
    public void Tick(long steps)
    {
        _fuel -= steps;
        if (_fuel < 0) Exhausted();
        Poll();
    }

    /// <summary>Checks the clock and the token now, without consuming a step.</summary>
    public void Poll()
    {
        if (_token.IsCancellationRequested) throw SecurityPolicyException.Cancelled("The transformation was cancelled");
        if (_deadline != long.MaxValue && Environment.TickCount64 >= _deadline)
            throw SecurityPolicyException.BudgetExhausted($"The wall-clock timeout of {_timeout.TotalSeconds:0.###} s was exceeded");
    }

    private void Exhausted() =>
        throw SecurityPolicyException.BudgetExhausted($"The step budget ({_maxSteps}) was exhausted (probable infinite loop or recursion)");
}
