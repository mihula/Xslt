using System.Xml;
using System.Xml.Linq;
using Xslt.Transform.Compilation;
using Xslt.Transform.Streaming.Analysis;
using Xslt.Transform.Streaming.Execution;
using Xslt.Transform;

namespace Xslt;

/// <summary>The streamability verdict of one construct of a stylesheet (XSLT 3.0 section 19).</summary>
public enum StreamabilityVerdict
{
    /// <summary>The analysis did not look at the construct or could not decide: it is not executed streamed.</summary>
    NotAnalysed,
    /// <summary>The analysis found no violation of the streamability rules.</summary>
    Accepted,
    /// <summary>The analysis found at least one violation (a nested construct's violation rejects the enclosing ones too).</summary>
    Rejected,
}

/// <summary>Whether a construct of the report runs on the streaming cursor (as far as the compiler can tell before any run).</summary>
public enum StreamingExecutionStatus
{
    /// <summary>The construct is not declared streamable (for example an <c>xsl:source-document</c> without <c>streamable="yes"</c>): there is nothing to stream.</summary>
    NotApplicable,
    /// <summary>The construct runs on the streaming cursor (bounded memory).</summary>
    Streamed,
    /// <summary>The construct runs in memory, exactly as if it were not declared streamable; <see cref="StreamabilityEntry.FallbackReason"/> says why.</summary>
    InMemory,
}

/// <summary>A construct (template rule of a streamable mode, streamable accumulator, <c>xsl:source-document</c>, ...) and its verdict.</summary>
/// <param name="Construct">A short description, for example <c>xsl:template match='order'</c> or <c>xsl:source-document href='a.xml'</c>.</param>
/// <param name="Line">The line of the construct in its stylesheet module, or 0 when unknown.</param>
/// <param name="Verdict">The verdict.</param>
public sealed record StreamabilityEntry(string Construct, int Line, StreamabilityVerdict Verdict)
{
    /// <summary>
    /// Whether the construct runs on the streaming cursor. Decided at compile time from the same rules the executor applies, so it is the best case: a run can still
    /// fall back for a reason only the run knows (an href with a fragment, a document with a DOCTYPE, a sequence output), which
    /// <see cref="XsltTransformation.StreamingStatistics"/> reports. Without <see cref="XsltCompilerOptions.EnableStreaming"/> nothing is streamed.
    /// </summary>
    public StreamingExecutionStatus Execution { get; init; }

    /// <summary>For <see cref="StreamingExecutionStatus.InMemory"/> a short reason such as <c>analysis-rejected</c>, <c>for-each-sort</c> or <c>streaming-execution-off</c>; otherwise null.</summary>
    public string? FallbackReason { get; init; }
}

/// <summary>
/// What the streamability analysis decided for a compiled stylesheet. Empty unless the stylesheet was compiled at XSLT 3.0 with
/// <see cref="XsltCompilerOptions.EnableStreamabilityAnalysis"/> or <see cref="XsltCompilerOptions.EnableStreaming"/> set (the latter records the verdicts without
/// raising XTSE3430, which is what a host wants to inspect the result).
/// </summary>
public sealed class StreamabilityReport
{
    internal static StreamabilityReport Empty { get; } = new([]);

    internal StreamabilityReport(IReadOnlyList<StreamabilityEntry> entries) => Entries = entries;

    /// <summary>The analysed constructs in document order of their module (modules in the order the analysis visited them).</summary>
    public IReadOnlyList<StreamabilityEntry> Entries { get; }

    /// <summary>The streamable constructs that would run in memory (the ones the <see cref="XsltCompilerOptions.RequireStreamedExecution"/> option rejects).</summary>
    public IReadOnlyList<StreamabilityEntry> FallbackEntries => Entries.Where(e => e.Execution == StreamingExecutionStatus.InMemory).ToList();

    /// <summary>True when at least one construct was analysed and none was rejected or undecided.</summary>
    public bool AllAccepted => Entries.Count > 0 && Entries.All(e => e.Verdict == StreamabilityVerdict.Accepted);

    internal static StreamabilityReport From(StylesheetModel model)
    {
        var map = model.Streamability;
        if (map.Entries.Count == 0) return Empty;
        var xsl = XsltNs.Xsl;
        // Which constructs run on the cursor: the planned xsl:source-document instructions and the template rules their apply-templates reach.
        var status = new Dictionary<XElement, (StreamingExecutionStatus, string?)>();
        var streamedRules = new HashSet<XElement>();
        foreach (var element in map.Entries.Keys)
        {
            if (element.Name != xsl + "source-document") continue;
            if (!(element.Attribute("streamable")?.Value.Trim() is "yes" or "true" or "1")) { status[element] = (StreamingExecutionStatus.NotApplicable, null); continue; }
            if (!model.StreamingExecution) { status[element] = (StreamingExecutionStatus.InMemory, "streaming-execution-off"); continue; }
            var plan = StreamPlanBuilder.Build(element, model, out var reason);
            if (plan == null) { status[element] = (StreamingExecutionStatus.InMemory, reason); continue; }
            status[element] = (StreamingExecutionStatus.Streamed, null);
            foreach (var item in plan.Items.Values)
                if (item.Mode is { } mode)
                    foreach (var rule in model.RulesFor(mode).All.Select(r => r.Rule).Distinct())
                        if (StreamLinks.FindTemplate(rule) is { } t) streamedRules.Add(t);
        }
        var list = new List<StreamabilityEntry>(map.Entries.Count);
        foreach (var (element, verdict) in map.Entries)
        {
            var line = element is IXmlLineInfo { } info && info.HasLineInfo() ? info.LineNumber : 0;
            if (!status.TryGetValue(element, out var exec))
            {
                // rule of a streamable mode, accumulator, attribute set: only a rule reached by a planned apply-templates runs on the cursor
                if (element.Name == xsl + "template" && streamedRules.Contains(element)) exec = (StreamingExecutionStatus.Streamed, null);
                else if (!model.StreamingExecution) exec = (StreamingExecutionStatus.InMemory, "streaming-execution-off");
                else if (element.Name == xsl + "template") exec = (StreamingExecutionStatus.InMemory, "template-not-reached-by-a-streamed-apply-templates");
                else if (element.Name == xsl + "accumulator") exec = (StreamingExecutionStatus.InMemory, "accumulator-not-executed-streamed");
                else if (element.Name == xsl + "attribute-set") exec = (StreamingExecutionStatus.InMemory, "attribute-set-not-executed-streamed");
                else exec = (StreamingExecutionStatus.InMemory, "not-executed-streamed");
            }
            list.Add(new StreamabilityEntry(Describe(element), line, verdict switch
            {
                StreamabilityStatus.Accepted => StreamabilityVerdict.Accepted,
                StreamabilityStatus.Rejected => StreamabilityVerdict.Rejected,
                _ => StreamabilityVerdict.NotAnalysed,
            }) { Execution = exec.Item1, FallbackReason = exec.Item2 });
        }
        list.Sort((a, b) => a.Line != b.Line ? a.Line.CompareTo(b.Line) : string.CompareOrdinal(a.Construct, b.Construct));
        return new StreamabilityReport(list);
    }

    private static string Describe(XElement element)
    {
        var text = (element.GetPrefixOfNamespace(element.Name.Namespace) is { Length: > 0 } p ? p + ":" : "") + element.Name.LocalName;
        foreach (var name in new[] { "name", "match", "href" })
            if (element.Attribute(name) is { } a) return text + " " + name + "='" + a.Value + "'";
        return text;
    }
}
