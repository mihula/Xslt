using Xslt.XPath.Xdm;

namespace Xslt.Transform.Maps;

/// <summary>
/// Work package S4: how maps, arrays and other function items behave where XSLT turns a sequence into content. Arrays are flattened (their
/// members take their place); a map or any other function item cannot be added to a tree (XTDE0450) and has no atomized value (FOTY0013).
/// None of these items can arise in XSLT 2.0 mode, so the 2.0 paths through the sinks are unchanged.
/// </summary>
internal static class ItemRules
{
    /// <summary>The items of <paramref name="item"/> after flattening arrays, recursively.</summary>
    public static IEnumerable<IItem> Flatten(IItem item)
    {
        if (item is not XdmArray a) { yield return item; yield break; }
        RecursionGuard.Check();
        foreach (var member in a.Members)
            foreach (var m in member)
                foreach (var x in Flatten(m)) yield return x;
    }

    public static XsltDynamicException NotInTree(IItem item) =>
        new("XTDE0450", $"A {Describe(item)} cannot be added to a tree: the sequence constructor of an element, document or attribute produced a function item");

    public static XsltDynamicException NotAtomizable(IItem item) =>
        new("FOTY0013", $"A {Describe(item)} cannot be atomized");

    private static string Describe(IItem item) => item is XdmMap ? "map" : "function item";

    /// <summary>The sequence with every array replaced by its members; the same instance when it holds no array. A map or function item is FOTY0013.</summary>
    public static ISequence ExpandArrays(ISequence seq)
    {
        bool any = false;
        for (int i = 0; i < seq.Count; i++)
            if (seq[i] is XdmFunctionItem) { any = true; break; }
        if (!any) return seq;
        var b = new Seq.Builder();
        foreach (var item in seq)
            foreach (var x in Flatten(item))
            {
                if (x is XdmFunctionItem) throw NotAtomizable(x);
                b.Add(x);
            }
        return b.ToSequence();
    }
}
