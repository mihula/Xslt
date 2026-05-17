namespace Xslt.Transform.Streaming.Analysis;

/// <summary>XSLT 3.0 section 19.6: how far evaluating a construct moves the current position in the streamed input. Ordered: wider is larger.</summary>
internal enum Sweep
{
    /// <summary>Evaluable without changing the position (only the current node's own properties, its ancestors and their attributes).</summary>
    Motionless,
    /// <summary>Reads the subtree of the current node once, moving from its start to its end.</summary>
    Consuming,
    /// <summary>May need information outside the current subtree: not streamable.</summary>
    Freeranging,
}

internal static class SweepOps
{
    public static Sweep Max(Sweep a, Sweep b) => a >= b ? a : b;
}
