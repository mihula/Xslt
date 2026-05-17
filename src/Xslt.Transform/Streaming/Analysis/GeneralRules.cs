namespace Xslt.Transform.Streaming.Analysis;

/// <summary>
/// One operand of a construct for the general streamability rules (19.8.1).
/// </summary>
/// <param name="Value">The posture and sweep of the operand (from the rules for the operand's own construct kind).</param>
/// <param name="Usage">The operand usage of its role.</param>
/// <param name="MayHaveChildren">False when the static type of the operand has an empty intersection with U{element(), document-node()}; an absorption usage then counts as inspection.</param>
/// <param name="HigherOrder">The operand may be evaluated more than once per evaluation of the construct (focus-changing operands, for/some/every return and satisfies, inline function bodies).</param>
/// <param name="ChoiceGroup">0 for none; operands with the same positive number are mutually exclusive (then/else, xsl:when/xsl:otherwise bodies, xsl:try/xsl:catch).</param>
internal readonly record struct Operand(PostureSweep Value, Usage Usage, bool MayHaveChildren = true, bool HigherOrder = false, int ChoiceGroup = 0);

/// <summary>The general streamability rules of XSLT 3.0 section 19.8.1, as a pure function over operands.</summary>
internal static class GeneralRules
{
    /// <summary>
    /// The adjusted sweep S' of an operand (19.8.1 step 1): free-ranging when the operand is free-ranging or roaming; its own sweep when grounded;
    /// otherwise from the table (climbing: absorption free-ranging; striding or crawling: absorption consuming; inspection and transmission keep S;
    /// navigation free-ranging). Unknown operands are handled by <see cref="Apply"/> and give motionless here.
    /// </summary>
    public static Sweep AdjustedSweep(in Operand o)
    {
        var v = o.Value;
        if (v.IsUnknown) return Sweep.Motionless;
        if (v.Sweep == Sweep.Freeranging || v.Posture == Posture.Roaming) return Sweep.Freeranging;
        if (v.Posture == Posture.Grounded) return v.Sweep;
        var usage = o.Usage == Usage.Absorption && !o.MayHaveChildren ? Usage.Inspection : o.Usage;
        return usage switch
        {
            Usage.Absorption => v.Posture == Posture.Climbing ? Sweep.Freeranging : Sweep.Consuming,
            Usage.Inspection or Usage.Transmission => v.Sweep,
            _ => Sweep.Freeranging,
        };
    }

    /// <summary>An operand is potentially consuming if its adjusted sweep is consuming, or its usage is transmission and it is not grounded.</summary>
    public static bool IsPotentiallyConsuming(in Operand o) =>
        AdjustedSweep(o) == Sweep.Consuming || (o.Usage == Usage.Transmission && !o.Value.IsGrounded && !o.Value.IsUnknown);

    /// <summary>
    /// The posture and sweep of a construct from its operands (19.8.1 step 2): no operands: grounded motionless; any free-ranging operand: roaming and
    /// free-ranging; several potentially consuming operands: the combined posture and widest sweep if they form one choice group, the common posture
    /// when all are motionless and equal, otherwise roaming and free-ranging; exactly one: roaming and free-ranging if higher-order, grounded and
    /// consuming for absorption or inspection, striding (the operand's adjusted sweep) for a crawling transmission operand of a function with a
    /// result of at most one item (<paramref name="resultAtMostOne"/>: head, exactly-one, zero-or-one), otherwise the operand's posture and adjusted
    /// sweep; none: grounded and motionless. If any operand is Unknown the result is Unknown.
    /// </summary>
    public static PostureSweep Apply(IReadOnlyList<Operand> operands, bool resultAtMostOne = false)
    {
        if (operands.Count == 0) return PostureSweep.GroundedMotionless;
        if (operands.Any(o => o.Value.IsUnknown)) return PostureSweep.Unknown;
        if (operands.Any(o => AdjustedSweep(o) == Sweep.Freeranging)) return PostureSweep.NotStreamable;

        var consuming = operands.Where(o => IsPotentiallyConsuming(o)).ToList();
        if (consuming.Count > 1)
        {
            if (consuming[0].ChoiceGroup != 0 && consuming.All(o => o.ChoiceGroup == consuming[0].ChoiceGroup))
            {
                var posture = PostureOps.Combine(consuming.Select(o => o.Value.Posture));
                var sweep = consuming.Select(o => AdjustedSweep(o)).Aggregate(Sweep.Motionless, SweepOps.Max);
                return PostureSweep.Of(posture, sweep);
            }
            if (consuming.All(o => AdjustedSweep(o) == Sweep.Motionless) && consuming.Select(o => o.Value.Posture).Distinct().Count() == 1)
                return PostureSweep.Of(consuming[0].Value.Posture, Sweep.Motionless);
            return PostureSweep.NotStreamable;
        }

        if (consuming.Count == 1)
        {
            var o = consuming[0];
            if (o.HigherOrder) return PostureSweep.NotStreamable;
            if (o.Usage is Usage.Absorption or Usage.Inspection) return PostureSweep.GroundedConsuming;
            var adjusted = AdjustedSweep(o);
            if (o.Value.Posture == Posture.Crawling && resultAtMostOne) return PostureSweep.Of(Posture.Striding, adjusted);
            return PostureSweep.Of(o.Value.Posture, adjusted);
        }
        return PostureSweep.GroundedMotionless;
    }
}
