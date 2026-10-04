using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Functions.FunctionItems;

/// <summary>
/// Work package X1: functions on function items that need nothing but the library and the function item hierarchy
/// (<c>fn:function-name</c>, <c>fn:function-arity</c>, <c>fn:function-lookup</c>), XPath 3.0 and later.
/// </summary>
internal sealed class FunctionItemFunctionsModule : IFunctionModule
{
    public void Register(FunctionRegistry r)
    {
        r.RegisterFn("function-name", 1, 1, static (_, a) => FunctionName(a[0]), XPathLanguageVersion.XPath30);
        r.RegisterFn("function-arity", 1, 1, static (_, a) => XsInteger.Of(Function(a[0], "fn:function-arity").Arity), XPathLanguageVersion.XPath30);
        r.RegisterFn("function-lookup", 2, 2, static (c, a) => Lookup(c, a[0], a[1]), XPathLanguageVersion.XPath30);
    }

    private static XdmFunctionItem Function(ISequence arg, string fn)
    {
        if (arg.Count != 1 || arg[0] is not XdmFunctionItem f) throw Conv.TypeError(fn, "a function item is required");
        return f;
    }

    private static ISequence FunctionName(ISequence arg)
    {
        var f = Function(arg, "fn:function-name");
        return f.Name is { } n ? XsQName.Of(n) : Seq.Empty;
    }

    /// <summary>
    /// <c>fn:function-lookup($name, $arity)</c>: the function of that name and arity in the static context (the library, then the host resolver),
    /// as a function item whose context-dependent behaviour uses the focus of this call; the empty sequence when there is none.
    /// </summary>
    private static ISequence Lookup(DynamicContext c, ISequence nameArg, ISequence arityArg)
    {
        if (nameArg.Count != 1 || Atomics.AtomizeItem(nameArg[0]) is not XsQName qn) throw Conv.TypeError("fn:function-lookup", "the name must be an xs:QName");
        long arity = Conv.IntegerReq(arityArg, "fn:function-lookup");
        if (arity < 0 || arity > int.MaxValue) return Seq.Empty;
        return FunctionItemFactory.Lookup(qn.Value, (int)arity, c, dynamicLookup: true) ?? Seq.Empty;
    }
}
