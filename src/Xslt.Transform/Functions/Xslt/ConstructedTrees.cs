using System.Runtime.CompilerServices;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.Transform.Functions.Defined;

/// <summary>
/// Remembers which documents were built by the transformation (temporary trees) as opposed to loaded from a URI: both can have
/// a base URI, but only loaded documents have a document URI. Weak, so trees are collected normally.
/// </summary>
internal static class ConstructedTrees
{
    private static readonly ConditionalWeakTable<XdmDocument, object> Trees = new();

    public static void Mark(XdmDocument document) => Trees.TryAdd(document, new object());

    public static bool IsConstructed(XdmDocument document) => Trees.TryGetValue(document, out _);
}
