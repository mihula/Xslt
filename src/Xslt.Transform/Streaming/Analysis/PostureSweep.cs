namespace Xslt.Transform.Streaming.Analysis;

/// <summary>
/// The streamability of a construct: its posture and sweep (XSLT 3.0 sections 19.4 and 19.6). In addition to the spec's values there is
/// <see cref="Unknown"/>, an internal value for "the analysis does not know" (an unimplemented rule, an unknown function, an undeterminable type).
/// Combining anything with Unknown gives Unknown and Unknown is never a violation: a doubtful construct is accepted.
/// </summary>
internal readonly record struct PostureSweep(Posture Posture, Sweep Sweep)
{
    /// <summary>True for <see cref="Unknown"/>; Posture and Sweep are then meaningless.</summary>
    public bool IsUnknown { get; init; }

    /// <summary>Grounded and motionless: literals, variable references, constructs without operands.</summary>
    public static PostureSweep GroundedMotionless { get; } = new(Posture.Grounded, Sweep.Motionless);

    /// <summary>Grounded and consuming: sum(a/b), copy-of(.), count(*).</summary>
    public static PostureSweep GroundedConsuming { get; } = new(Posture.Grounded, Sweep.Consuming);

    /// <summary>Roaming and free-ranging: the result of every violated rule (the spec returns the two only together).</summary>
    public static PostureSweep NotStreamable { get; } = new(Posture.Roaming, Sweep.Freeranging);

    /// <summary>The analysis cannot tell. Accepted by <see cref="IsStreamable"/>, absorbing in every combination.</summary>
    public static PostureSweep Unknown { get; } = new(Posture.Grounded, Sweep.Motionless) { IsUnknown = true };

    /// <summary>
    /// False only for a definite violation: roaming posture or free-ranging sweep (19.6 note: either makes a construct non-streamable).
    /// Unknown is streamable.
    /// </summary>
    public bool IsStreamable => IsUnknown || (Posture != Posture.Roaming && Sweep != Sweep.Freeranging);

    /// <summary>A definite violation (the negation of <see cref="IsStreamable"/>), never true for Unknown.</summary>
    public bool IsViolation => !IsStreamable;

    /// <summary>Grounded: contains no streamed nodes. Unknown is not grounded (nothing is assumed about it).</summary>
    public bool IsGrounded => !IsUnknown && Posture == Posture.Grounded;

    /// <summary>Grounded and motionless, the requirement of attribute sets, accumulators and xsl:param defaults.</summary>
    public bool IsGroundedMotionless => IsGrounded && Sweep == Sweep.Motionless;

    /// <summary>A posture/sweep pair; roaming or free-ranging in either position gives <see cref="NotStreamable"/> (the spec's "inseparable pair").</summary>
    public static PostureSweep Of(Posture posture, Sweep sweep) =>
        posture == Posture.Roaming || sweep == Sweep.Freeranging ? NotStreamable : new(posture, sweep);

    /// <summary>The same posture with the wider of the two sweeps: the combination of the path and for-each rules ("wider of the sweeps").</summary>
    public PostureSweep WithSweep(Sweep sweep) => IsUnknown ? this : Of(Posture, SweepOps.Max(Sweep, sweep));

    public override string ToString() => IsUnknown ? "unknown" : $"{Posture.ToString().ToLowerInvariant()}/{Sweep.ToString().ToLowerInvariant()}";
}
