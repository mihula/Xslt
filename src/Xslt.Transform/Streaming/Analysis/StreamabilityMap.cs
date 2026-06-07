using System.Xml.Linq;

namespace Xslt.Transform.Streaming.Analysis;

/// <summary>The streamability verdict of one construct, for execution (compile time stays conservative: a doubtful construct raises no error).</summary>
internal enum StreamabilityStatus
{
    /// <summary>The analysis did not look at the construct, or could not decide (analyzer exception, unknown posture): not to be executed streamed.</summary>
    NotAnalysed,
    /// <summary>The analysis found no violation.</summary>
    Accepted,
    /// <summary>The analysis found at least one violation in the construct.</summary>
    Rejected,
}

/// <summary>What the pass saw while it ran: which construct elements it analysed and which of them it could not decide.</summary>
internal sealed class ConstructLog
{
    private readonly Dictionary<XElement, bool> _decided = [];   // true: decided, false: undecided (unknown posture or analyzer exception)

    /// <summary>Records that the construct was analysed; an earlier "undecided" for the same element wins.</summary>
    public void Analysed(XElement construct) { if (!_decided.ContainsKey(construct)) _decided[construct] = true; }

    /// <summary>Records that the construct could not be decided.</summary>
    public void Undecided(XElement construct) => _decided[construct] = false;

    public IEnumerable<KeyValuePair<XElement, bool>> Items => _decided;
}

/// <summary>
/// Per-construct acceptance (declaration and instruction elements: template rules of streamable modes, streamable accumulators and attribute sets,
/// <c>xsl:source-document</c>) of one package, built by <see cref="StreamabilityPass"/> and held by <c>StylesheetModel.Streamability</c>.
/// A construct is <see cref="StreamabilityStatus.Rejected"/> when any violation lies in it (a nested construct's violation rejects the enclosing ones too),
/// <see cref="StreamabilityStatus.NotAnalysed"/> when it was undecided, otherwise <see cref="StreamabilityStatus.Accepted"/>.
/// </summary>
internal sealed class StreamabilityMap
{
    public static StreamabilityMap Empty { get; } = new(new Dictionary<XElement, StreamabilityStatus>());

    private readonly IReadOnlyDictionary<XElement, StreamabilityStatus> _status;

    private StreamabilityMap(IReadOnlyDictionary<XElement, StreamabilityStatus> status) => _status = status;

    /// <summary>The constructs the pass recorded with their status.</summary>
    public IReadOnlyDictionary<XElement, StreamabilityStatus> Entries => _status;

    /// <summary>The status of a construct; an element the pass did not record is <see cref="StreamabilityStatus.NotAnalysed"/>.</summary>
    public StreamabilityStatus Get(XElement construct) => _status.TryGetValue(construct, out var s) ? s : StreamabilityStatus.NotAnalysed;

    /// <summary>True only for an analysed construct without violations (what execution requires; doubtful counts as no).</summary>
    public bool IsAccepted(XElement construct) => Get(construct) == StreamabilityStatus.Accepted;

    internal static StreamabilityMap Build(ConstructLog log, IReadOnlyList<Violation> violations)
    {
        var violated = new HashSet<XElement>();
        foreach (var v in violations)
        {
            var el = v.At as XElement ?? v.At?.Parent;
            for (; el != null; el = el.Parent) violated.Add(el);
        }
        var map = new Dictionary<XElement, StreamabilityStatus>();
        foreach (var (el, decided) in log.Items)
            map[el] = violated.Contains(el) ? StreamabilityStatus.Rejected : decided ? StreamabilityStatus.Accepted : StreamabilityStatus.NotAnalysed;
        return new StreamabilityMap(map);
    }
}
