using System.Runtime.CompilerServices;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Output;

/// <summary>
/// Text nodes that carry <c>disable-output-escaping</c> (XSLT 3.0, work package S7). In XSLT 3.0 the property belongs to the text node, so it survives
/// a pass through a sequence (a template with <c>as="text()"</c>, a function result) and takes effect when the node is finally written to a result tree;
/// every other way of writing the node (an attribute value, a temporary tree, <c>xsl:value-of</c>) ignores it.
/// </summary>
internal static class RawTextNodes
{
    private static readonly ConditionalWeakTable<object, object> Marks = new();

    public static void Mark(INode node) => Marks.AddOrUpdate(node, node);

    public static bool IsMarked(INode node) => Marks.TryGetValue(node, out _);
}
