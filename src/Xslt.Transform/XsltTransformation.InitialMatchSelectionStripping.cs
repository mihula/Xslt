using Xslt.Transform.Whitespace;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.Transform;

public sealed partial class XsltTransformation
{
    /// <summary>
    /// S9b: the nodes of the initial match selection that come from the host are space-stripped like the initial context item and the documents
    /// loaded by doc() (XSLT 3.0 section 3.4): each node is replaced by the corresponding node of a stripped copy of its tree.
    /// </summary>
    private static ISequence StripInitialSelection(ISequence selection, SourceWhitespaceRules? rules)
    {
        if (rules == null) return selection;
        bool any = false;
        foreach (var item in selection) if (item is XdmNode) { any = true; break; }
        if (!any) return selection;
        var items = new List<IItem>(selection.Count);
        foreach (var item in selection)
        {
            if (item is XdmNode node)
            {
                if (SourceStripper.Strip(node, rules) is { } mapped) items.Add(mapped);   // a stripped whitespace-only text node drops out
            }
            else items.Add(item);
        }
        return new ArraySequence(items.ToArray());
    }
}
