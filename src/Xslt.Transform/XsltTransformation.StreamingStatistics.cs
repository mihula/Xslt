using Xslt.Transform;

namespace Xslt;

/// <summary>
/// T9: what the streaming executor did during one transformation. The differential gate of the conformance runner
/// (<c>XsltRunner --streaming-execution</c>) reads it to report how many tests actually ran through the streamed path.
/// Filled by the executor of <c>Streaming/Execution</c> (T3); stays empty while <see cref="XsltCompilerOptions.EnableStreaming"/> is off.
/// </summary>
public sealed class XsltStreamingStatistics
{
    /// <summary>True when at least one construct of the transformation was executed through the streaming cursor.</summary>
    public bool Streamed { get; private set; }

    /// <summary>Number of constructs executed through the streaming cursor.</summary>
    public int StreamedConstructs { get; private set; }

    /// <summary>Reason the streamed path was refused (the transformation then ran in memory), or null.</summary>
    public string? RefusedReason { get; private set; }

    /// <summary>T3: how often each refusal reason occurred (a construct that was not executed streamed).</summary>
    public IReadOnlyDictionary<string, int> RefusedReasons => _refused;
    private readonly Dictionary<string, int> _refused = [];

    /// <summary>Called by the streaming executor each time a construct runs through the streaming cursor.</summary>
    internal void RecordStreamed() { StreamedConstructs++; Streamed = true; }

    /// <summary>Called by the streaming executor when it falls back to in-memory execution.</summary>
    internal void RecordRefused(string reason) { RefusedReason ??= reason; _refused[reason] = _refused.GetValueOrDefault(reason) + 1; }
}

public sealed partial class XsltTransformation
{
    /// <summary>T9: statistics of the streaming executor for this transformation (read-only for hosts).</summary>
    public XsltStreamingStatistics StreamingStatistics { get; } = new();
}
