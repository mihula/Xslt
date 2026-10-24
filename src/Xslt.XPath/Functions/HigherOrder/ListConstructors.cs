using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Functions.HigherOrder;

/// <summary>
/// The constructor functions of the built-in list types <c>xs:NMTOKENS</c>, <c>xs:IDREFS</c> and <c>xs:ENTITIES</c> (XPath 3.0): the
/// argument is split at white space and every token is constructed as the item type of the list; the result is the sequence of the items.
/// </summary>
internal static class ListConstructors
{
    private static readonly char[] Space = [' ', '\t', '\n', '\r'];

    public static void Register(FunctionRegistry r)
    {
        Add(r, "NMTOKENS", "NMTOKEN");
        Add(r, "IDREFS", "IDREF");
        Add(r, "ENTITIES", "ENTITY");
    }

    private static void Add(FunctionRegistry r, string list, string item)
    {
        var itemName = new QName(FunctionLibrary.XsNamespace, item);
        r.Register(new QName(FunctionLibrary.XsNamespace, list), 1, 1, (c, a) => Construct(c, a[0], itemName, list), XPathLanguageVersion.XPath30);
    }

    private static ISequence Construct(DynamicContext c, ISequence arg, QName itemName, string list)
    {
        if (arg.Count == 0) return Seq.Empty;
        if (arg.Count > 1) throw new XPathDynamicException("XPTY0004", $"xs:{list}: the argument must be a single atomic value");
        string text = Atomics.AtomizeItem(arg[0]).StringValue;
        var tokens = text.Split(Space, StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0) throw new XPathDynamicException("FORG0001", $"xs:{list}: the value must contain at least one token");
        if (!c.Functions.TryGet(itemName, 1, out var ctor)) throw new XPathDynamicException("XPST0017", $"No constructor for {itemName}");
        var b = new Seq.Builder();
        foreach (var t in tokens) b.AddRange(ctor(c, [XsString.Of(t)]));
        return b.ToSequence();
    }
}
