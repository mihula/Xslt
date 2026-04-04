using Xslt.XPath.Evaluation;

namespace Xslt.XPath.Xdm;

/// <summary>Creates function items for named functions: the function library first, then the host's <see cref="IFunctionItemResolver"/>.</summary>
internal static class FunctionItemFactory
{
    /// <summary>The function item for <paramref name="name"/> / <paramref name="arity"/> as seen from <paramref name="c"/>, or null when no such function exists.</summary>
    public static IItem? Lookup(QName name, int arity, DynamicContext c)
    {
        var lib = c.Functions;
        if (lib.TryGet(name, arity, out var fn))
        {
            lib.TryGetSignature(name, arity, out var sig);
            return new BuiltInFunctionItem(name, arity, fn, c, sig);
        }
        return c.FunctionItemResolver.Resolve(name, arity, c);
    }
}
