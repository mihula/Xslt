namespace Xslt.XPath.Security;

/// <summary>
/// The execution budget of one run: a step (fuel) counter, an optional wall-clock deadline and an optional <see cref="CancellationToken"/>.
/// Engine code holds a nullable reference and calls <c>budget?.Tick()</c>; a run without any limit has no budget object at all (see <see cref="Create(long?, TimeSpan?, CancellationToken)"/>),
/// so the default path costs one null check at the tick sites and allocates nothing. The step counter is exact; the clock and the token are polled
/// every <see cref="PollInterval"/> steps (and at every function call and bulk charge, see <see cref="TickAndPoll"/>). One budget may be shared by nested runs (fn:transform, xsl:evaluate): they consume the same fuel and deadline.
/// Single-threaded, like a run. Exhaustion throws <see cref="SecurityPolicyException"/> XSEC0003, cancellation XSEC0004.
/// </summary>
internal sealed class ExecutionBudget
{
    /// <summary>Steps between two polls of the clock and the cancellation token (a power of two). RT-08: 16, so that a run of a few expensive steps still meets its deadline (a poll is one token read and one clock read).</summary>
    public const int PollInterval = 16;

    private long _fuel;
    private readonly long _deadline;   // Environment.TickCount64 value; long.MaxValue: none
    private readonly TimeSpan _timeout;
    private readonly long? _maxSteps;
    private readonly CancellationToken _token;
    private int _depth = -1;   // the entry call of the run (outermost template or function) is not a recursion
    private readonly int _maxDepth;   // int.MaxValue: no recursion limit
    private long _nodeFuel = long.MaxValue;   // SECREV2-4: nodes that XQuery constructors may still build in this run (MaxNodes); long.MaxValue: not counted
    private long _maxNodes = long.MaxValue;

    private ExecutionBudget(long? maxSteps, TimeSpan? timeout, CancellationToken token, int? maxDepth)
    {
        _maxSteps = maxSteps;
        _maxDepth = maxDepth ?? int.MaxValue;
        _fuel = maxSteps ?? long.MaxValue;
        _token = token;
        if (timeout is { } t) { _timeout = t; _deadline = Environment.TickCount64 + (long)Math.Ceiling(t.TotalMilliseconds); }
        else _deadline = long.MaxValue;
    }

    /// <summary>The budget for the given limits, or null when nothing is limited (no steps, no timeout, a token that cannot be cancelled).</summary>
    public static ExecutionBudget? Create(long? maxSteps, TimeSpan? wallClockTimeout, CancellationToken token = default) => Create(maxSteps, wallClockTimeout, token, null);

    /// <summary>As above, with an optional limit on the nesting of template and function calls (<c>MaxRecursionDepth</c>, SEC12).</summary>
    public static ExecutionBudget? Create(long? maxSteps, TimeSpan? wallClockTimeout, CancellationToken token, int? maxRecursionDepth) =>
        maxSteps == null && wallClockTimeout == null && maxRecursionDepth == null && !token.CanBeCanceled ? null : new ExecutionBudget(maxSteps, wallClockTimeout, token, maxRecursionDepth);

    /// <summary>The budget for <paramref name="limits"/> (<c>MaxSteps</c>, <c>WallClockTimeout</c>, <c>MaxRecursionDepth</c>) and <paramref name="token"/>; null when unlimited.</summary>
    public static ExecutionBudget? Create(SecurityLimits limits, CancellationToken token = default)
    {
        var b = Create(limits.MaxSteps, limits.WallClockTimeout, token, limits.MaxRecursionDepth);
        if (limits.MaxNodes is { } nodes)
        {
            // SECREV2-4: a policy with MaxNodes gets a budget even without any other limit, so that the nodes built by XQuery constructors are counted per run.
            b ??= new ExecutionBudget(null, null, token, null);
            b._maxNodes = nodes; b._nodeFuel = nodes;
        }
        return b;
    }

    /// <summary>
    /// SECREV2-4: counts <paramref name="count"/> nodes built by an XQuery element or document constructor against <c>MaxNodes</c> for the whole run (XSEC0002 when exceeded);
    /// a constructor builds a tree of its own, so the per-tree check alone cannot see ten million small elements.
    /// </summary>
    internal void CountNodes(long count)
    {
        if ((_nodeFuel -= count) < 0) throw SecurityPolicyException.LimitExceeded($"More than {_maxNodes} nodes were constructed (MaxNodes)");
    }

    /// <summary>
    /// SEC12 (F6): enters one template rule or stylesheet function call. More than <c>MaxRecursionDepth</c> calls inside the outermost one is <c>XSEC0002</c>, long before the stack guard would fire.
    /// Callers pair it with <see cref="Leave"/> in a <c>finally</c>, and call it only after the checks that may throw before their <c>try</c>.
    /// </summary>
    public void Enter()
    {
        if (_depth > _maxDepth) TooDeep();   // the outermost call is not a recursion: MaxRecursionDepth = 100 allows 100 nested re-entries
        _depth++;
    }

    /// <summary>Leaves a call entered with <see cref="Enter"/>.</summary>
    public void Leave() => _depth--;

    private void TooDeep() =>
        throw SecurityPolicyException.LimitExceeded($"Recursion is too deep: more than {_maxDepth} nested template or function calls inside the outermost one (MaxRecursionDepth)");

    /// <summary>The cancellation token of the run (default when none): the network fetcher links it into an HTTP read (SEC12, F9).</summary>
    internal CancellationToken Token => _token;

    /// <summary>True when a token that can be cancelled or a wall-clock deadline is attached: the budget can stop work that has no step of its own (RT-05: a regular-expression match, see <see cref="LimitChecks.RegexTimeout"/>).</summary>
    internal bool Interruptible => _token.CanBeCanceled || _deadline != long.MaxValue;

    /// <summary>True when the token is cancelled or the deadline has passed (<see cref="Poll"/> throws in that case).</summary>
    internal bool Stopped => _token.IsCancellationRequested || (_deadline != long.MaxValue && Environment.TickCount64 >= _deadline);

    /// <summary>RT-05: how often the match slice of the regular expressions of this budget has doubled (0: the first slice); see <see cref="LimitChecks.RegexTimeout"/>. Single-threaded like the budget.</summary>
    internal int RegexLevel;

    /// <summary>Milliseconds left until the wall-clock deadline, or null without one (an expired deadline gives 0).</summary>
    internal long? MillisecondsLeft => _deadline == long.MaxValue ? null : Math.Max(0, _deadline - Environment.TickCount64);

    /// <summary>Steps still available (long.MaxValue when only a deadline or token applies).</summary>
    public long RemainingSteps => _fuel;

    /// <summary>Counts one step.</summary>
    public void Tick()
    {
        if (--_fuel < 0) Exhausted();
        if ((_fuel & (PollInterval - 1)) == 0) Poll();
    }

    /// <summary>Counts one step and always polls the clock and the token: for sites where one step can be expensive (a function call, RT-08).</summary>
    internal void TickAndPoll()
    {
        if (--_fuel < 0) Exhausted();
        Poll();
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
