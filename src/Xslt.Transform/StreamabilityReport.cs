using System.Xml;
using System.Xml.Linq;
using Xslt.Transform.Streaming.Analysis;

namespace Xslt.Transform;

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

/// <summary>A construct (template rule of a streamable mode, streamable accumulator, <c>xsl:source-document</c>, ...) and its verdict.</summary>
/// <param name="Construct">A short description, for example <c>xsl:template match='order'</c> or <c>xsl:source-document href='a.xml'</c>.</param>
/// <param name="Line">The line of the construct in its stylesheet module, or 0 when unknown.</param>
/// <param name="Verdict">The verdict.</param>
public sealed record StreamabilityEntry(string Construct, int Line, StreamabilityVerdict Verdict);

/// <summary>
/// What the streamability analysis decided for a compiled stylesheet. Empty unless the stylesheet was compiled at XSLT 3.0 with
/// <see cref="XsltCompilerOptions.StreamabilityAnalysis"/> or <see cref="XsltCompilerOptions.StreamingExecution"/> set (the latter records the verdicts without
/// raising XTSE3430, which is what a host wants to inspect the result).
/// </summary>
public sealed class StreamabilityReport
{
    internal static StreamabilityReport Empty { get; } = new([]);

    internal StreamabilityReport(IReadOnlyList<StreamabilityEntry> entries) => Entries = entries;

    /// <summary>The analysed constructs in document order of their module (modules in the order the analysis visited them).</summary>
    public IReadOnlyList<StreamabilityEntry> Entries { get; }

    /// <summary>True when at least one construct was analysed and none was rejected or undecided.</summary>
    public bool AllAccepted => Entries.Count > 0 && Entries.All(e => e.Verdict == StreamabilityVerdict.Accepted);

    internal static StreamabilityReport From(StreamabilityMap map)
    {
        if (map.Entries.Count == 0) return Empty;
        var list = new List<StreamabilityEntry>(map.Entries.Count);
        foreach (var (element, status) in map.Entries)
        {
            var line = element is IXmlLineInfo { } info && info.HasLineInfo() ? info.LineNumber : 0;
            list.Add(new StreamabilityEntry(Describe(element), line, status switch
            {
                StreamabilityStatus.Accepted => StreamabilityVerdict.Accepted,
                StreamabilityStatus.Rejected => StreamabilityVerdict.Rejected,
                _ => StreamabilityVerdict.NotAnalysed,
            }));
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
