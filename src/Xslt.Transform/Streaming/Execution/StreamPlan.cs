using System.Runtime.CompilerServices;
using System.Xml.Linq;
using Xslt.Transform.Runtime;
using Path = Xslt.XPath.Ast.Path;

namespace Xslt.Transform.Streaming.Execution;

/// <summary>
/// Links the compiled instructions the streamed executor can run to their source elements (compiled instructions do not carry their
/// <see cref="XElement"/>). Filled only while <see cref="XsltCompilerOptions.StreamingExecution"/> is on; the plan builder reads it.
/// </summary>
internal static class StreamLinks
{
    private static readonly ConditionalWeakTable<XElement, Instruction> Table = new();

    public static void Register(XElement element, Instruction instruction) => Table.AddOrUpdate(element, instruction);

    public static Instruction? Find(XElement element) => Table.TryGetValue(element, out var i) ? i : null;
}

/// <summary>What a recognised instruction of a streamed <c>xsl:source-document</c> body does with the cursor.</summary>
internal enum PlanKind
{
    /// <summary><c>xsl:value-of select="P"</c>: the string values of the selected peers (child elements or attributes), joined with a space (shape 1).</summary>
    ValueOfPath,
    /// <summary><c>xsl:value-of select="f(P)"</c> with f one of count, exists, empty, sum, avg, min, max (shape 1).</summary>
    ValueOfAggregate,
    /// <summary><c>xsl:copy-of select="P"</c>: every selected child element is copied, one bounded window at a time (shape 1).</summary>
    CopyOf,
    /// <summary><c>xsl:for-each select="P"</c>: the body runs once per window of a selected child element (shape 2).</summary>
    ForEach,
}

/// <summary>One recognised instruction: its kind, the (driveable) path it selects and, for an aggregate, the function name.</summary>
internal sealed record PlanItem(PlanKind Kind, Path Path, string? Function = null);

/// <summary>
/// The recognised shape of one <c>xsl:source-document</c>: the instructions of its body that run on the cursor (all other
/// content of the body is literal result elements and text that the ordinary evaluator runs unchanged).
/// </summary>
internal sealed class StreamPlan(Dictionary<Instruction, PlanItem> items)
{
    public IReadOnlyDictionary<Instruction, PlanItem> Items { get; } = items;

    /// <summary>True when an item hands nodes (windows) to the ordinary evaluator: such a plan needs an output that does not keep node identity of the copies.</summary>
    public bool UsesWindows { get; } = items.Values.Any(i => i.Kind is PlanKind.CopyOf or PlanKind.ForEach);

    public int Count => Items.Count;

    /// <summary>The stylesheet strips whitespace-only text from every source element (<c>xsl:strip-space elements="*"</c>): the cursor does the same.</summary>
    public bool StripWhitespace { get; init; }
}
