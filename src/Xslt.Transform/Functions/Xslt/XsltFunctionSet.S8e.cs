using Xslt.XPath.Evaluation;
using Xslt.XPath.Functions;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Functions.Defined;

internal static partial class XsltFunctionSet
{
    /// <summary>The EXSLT common namespace.</summary>
    internal const string ExsltCommonNamespace = "http://exslt.org/common";

    /// <summary>
    /// XSLT 3.0 only: <c>exsl:node-set</c>, the widely supported EXSLT extension (used by DocBook). In XSLT 2.0 and later every
    /// temporary tree is already a node, so a sequence of nodes is returned as it is; any other argument becomes a document node holding its
    /// string value as one text node, as EXSLT specifies for a value that is not a node-set.
    /// </summary>
    internal static void RegisterS8e(FunctionLibrary l) =>
        l.Register(new QName(ExsltCommonNamespace, "node-set"), 1, 1, static (_, a) => ExsltNodeSet(a[0]));

    /// <summary>XSLT 3.0 static expressions (use-when, static variables): fn:available-system-properties needs no running transformation.</summary>
    internal static void RegisterStaticSystemProperties(FunctionLibrary l) =>
        l.RegisterFn("available-system-properties", 0, 0, static (_, _) =>
            new ArraySequence(AvailableSystemProperties(XsltProcessorVersion.Xslt30, null).Select(q => (IItem)XsQName.Of(q)).ToArray()));

    private static ISequence ExsltNodeSet(ISequence arg)
    {
        bool allNodes = true;
        foreach (var item in arg) if (item is not INode) { allNodes = false; break; }
        if (allNodes) return arg;
        var text = string.Concat(arg.Select(i => Atomics.AtomizeItem(i).StringValue));
        var b = new Xslt.XPath.Xdm.Nodes.XdmTreeBuilder();
        b.Text(text);
        return b.Complete().Root;
    }
}
