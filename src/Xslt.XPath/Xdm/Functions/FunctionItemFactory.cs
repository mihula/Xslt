using Xslt.XPath.Evaluation;

namespace Xslt.XPath.Xdm;

/// <summary>Creates function items for named functions: the function library first, then the host's <see cref="IFunctionItemResolver"/>.</summary>
internal static class FunctionItemFactory
{
    /// <summary>The function item for <paramref name="name"/> / <paramref name="arity"/> as seen from <paramref name="c"/>, or null when no such function exists.</summary>
    public static IItem? Lookup(QName name, int arity, DynamicContext c, bool dynamicLookup = false)
    {
        var lib = c.Functions;
        if (dynamicLookup && lib.TryGetLookupOverride(name, arity, out var chooser))
        {
            var chosen = chooser(c);
            if (chosen == null) return null;
            lib.TryGetSignature(name, arity, out var csig);
            return new BuiltInFunctionItem(name, arity, chosen, c, csig);
        }
        if (lib.TryGet(name, arity, out var fn))
        {
            lib.TryGetSignature(name, arity, out var sig);
            return new BuiltInFunctionItem(name, arity, fn, c, sig);
        }
        var resolved = c.FunctionItemResolver.Resolve(name, arity, c);
        if (resolved == null && SchemaCasting.TryGetConstructor(name, arity, c.Schema, c.Static.LanguageVersion, out var constructor))
            return new BuiltInFunctionItem(name, arity, constructor, c, null);   // the constructor function of a user-defined simple type
        return resolved;
    }
}
