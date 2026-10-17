using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Functions.Maps;

/// <summary>Argument checking shared by the map:* and array:* modules.</summary>
internal static class MapArrayHelpers
{
    public const string MapNamespace = "http://www.w3.org/2005/xpath-functions/map";
    public const string ArrayNamespace = "http://www.w3.org/2005/xpath-functions/array";
    public const XPathLanguageVersion Since = XPathLanguageVersion.XPath31;

    public static XPathDynamicException TypeErr(string fn, string msg) => new("XPTY0004", $"{fn}: {msg}");

    public static XdmMap MapArg(ISequence s, string fn) =>
        s.Count == 1 && s[0] is XdmMap m ? m : throw TypeErr(fn, "the argument must be a single map");

    public static XdmArray ArrArg(ISequence s, string fn) =>
        s.Count == 1 && s[0] is XdmArray a ? a : throw TypeErr(fn, "the argument must be a single array");

    public static XdmFunctionItem FuncArg(ISequence s, string fn) =>
        s.Count == 1 && s[0] is XdmFunctionItem f ? f : throw TypeErr(fn, "the argument must be a single function item");

    /// <summary>An xs:anyAtomicType argument: exactly one atomic value after atomization.</summary>
    public static IAtomicValue Key(ISequence s, string fn)
    {
        var atoms = Atomics.AtomizeToSequence(s);
        if (atoms.Count != 1) throw TypeErr(fn, "the key must be a single atomic value");
        return (IAtomicValue)atoms[0];
    }

    public static IAtomicValue[] Keys(ISequence s) => Atomics.Atomize(s);

    public static ISequence Concat(List<ISequence> parts)
    {
        var b = new Seq.Builder();
        foreach (var p in parts) b.AddRange(p);
        return b.ToSequence();
    }

    /// <summary>A callback result that must be exactly one xs:boolean.</summary>
    public static bool BoolArg(ISequence s, string fn) =>
        s.Count == 1 && s[0] is XsBoolean b ? b.Value : throw TypeErr(fn, "the callback must return a single xs:boolean");
}
