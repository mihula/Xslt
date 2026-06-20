namespace Xslt.Transform;

/// <summary>
/// T9: what the streaming executor did during one transformation. The differential gate of the conformance runner
/// (<c>XsltRunner --streaming-execution</c>) reads it to report how many tests actually ran through the streamed path.
/// Until the executor (T3) exists nothing fills it: <see cref="Streamed"/> stays false and the counters stay 0.
/// </summary>
public sealed class XsltStreamingStats
{
    /// <summary>True when at least one construct of the transformation was executed through the streaming cursor.</summary>
    public bool Streamed { get; private set; }

    /// <summary>Number of constructs executed through the streaming cursor.</summary>
    public int StreamedConstructs { get; private set; }

    /// <summary>Reason the streamed path was refused (the transformation then ran in memory), or null.</summary>
    public string? RefusedReason { get; private set; }

    /// <summary>Called by the streaming executor each time a construct runs through the streaming cursor.</summary>
    internal void RecordStreamed() { StreamedConstructs++; Streamed = true; }

    /// <summary>Called by the streaming executor when it falls back to in-memory execution.</summary>
    internal void RecordRefused(string reason) => RefusedReason ??= reason;
}

public sealed partial class XsltTransformation
{
    /// <summary>T9: statistics of the streaming executor for this transformation (read-only for hosts; filled by T3).</summary>
    public XsltStreamingStats StreamingStats { get; } = new();
}
