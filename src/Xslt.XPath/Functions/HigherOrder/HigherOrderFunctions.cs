using Xslt.XPath.Ast;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Functions.Signatures;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Functions.HigherOrder;

/// <summary>
/// <c>fn:for-each</c>, <c>filter</c>, <c>fold-left</c>, <c>fold-right</c>, <c>for-each-pair</c> and <c>apply</c> (F&amp;O 3.1 section 16).
/// The function argument is coerced to its declared function type (arity and type errors are XPTY0004), as function items are called
/// through <see cref="XdmFunctionItem.Call(ISequence[], DynamicContext)"/>, which converts arguments and result.
/// </summary>
internal static class HigherOrderFunctions
{
    private static readonly SequenceType ForEachFn = SignatureParser.Type("function(item()) as item()*");
    private static readonly SequenceType FilterFn = SignatureParser.Type("function(item()) as xs:boolean");
    private static readonly SequenceType FoldLeftFn = SignatureParser.Type("function(item()*, item()) as item()*");
    private static readonly SequenceType FoldRightFn = SignatureParser.Type("function(item(), item()*) as item()*");
    private static readonly SequenceType PairFn = SignatureParser.Type("function(item(), item()) as item()*");
    private static readonly SequenceType AnyFn = SignatureParser.Type("function(*)");
    private static readonly SequenceType AnyArray = SignatureParser.Type("array(*)");

    /// <summary>Coerces the argument to a function item of the declared function type.</summary>
    internal static XdmFunctionItem Function(ISequence arg, SequenceType type, DynamicContext c, string fn)
    {
        var s = Coercion.Coerce(arg, type, c, $"the function argument of {fn}");
        return (XdmFunctionItem)s[0];
    }

    public static void Register(FunctionRegistry r)
    {
        var v30 = XPathLanguageVersion.XPath30;
        r.RegisterFn("for-each", 2, 2, static (c, a) => ForEach(c, a), v30);
        r.RegisterFn("filter", 2, 2, static (c, a) => Filter(c, a), v30);
        r.RegisterFn("fold-left", 3, 3, static (c, a) => FoldLeft(c, a), v30);
        r.RegisterFn("fold-right", 3, 3, static (c, a) => FoldRight(c, a), v30);
        r.RegisterFn("for-each-pair", 3, 3, static (c, a) => ForEachPair(c, a), v30);
        r.RegisterFn("apply", 2, 2, static (c, a) => Apply(c, a), XPathLanguageVersion.XPath31);
    }

    private static ISequence ForEach(DynamicContext c, ISequence[] a)
    {
        var f = Function(a[1], ForEachFn, c, "fn:for-each");
        var input = a[0];
        var b = new Seq.Builder();
        var args = new ISequence[1];
        for (int i = 0; i < input.Count; i++)
        {
            args[0] = input[i];
            b.AddRange(f.Call(args, c));
        }
        return b.ToSequence();
    }

    private static ISequence Filter(DynamicContext c, ISequence[] a)
    {
        var f = Function(a[1], FilterFn, c, "fn:filter");
        var input = a[0];
        var b = new Seq.Builder();
        var args = new ISequence[1];
        for (int i = 0; i < input.Count; i++)
        {
            var item = input[i];
            args[0] = item;
            var r = f.Call(args, c);
            if (r.Count == 1 && r[0] is XsBoolean { Value: true }) b.Add(item);
        }
        return b.ToSequence();
    }

    private static ISequence FoldLeft(DynamicContext c, ISequence[] a)
    {
        var f = Function(a[2], FoldLeftFn, c, "fn:fold-left");
        var input = a[0];
        var acc = a[1];
        for (int i = 0; i < input.Count; i++) acc = f.Call([acc, input[i]], c);
        return acc;
    }

    private static ISequence FoldRight(DynamicContext c, ISequence[] a)
    {
        var f = Function(a[2], FoldRightFn, c, "fn:fold-right");
        var input = a[0];
        var acc = a[1];
        for (int i = input.Count - 1; i >= 0; i--) acc = f.Call([input[i], acc], c);
        return acc;
    }

    private static ISequence ForEachPair(DynamicContext c, ISequence[] a)
    {
        var f = Function(a[2], PairFn, c, "fn:for-each-pair");
        var s1 = a[0]; var s2 = a[1];
        int n = Math.Min(s1.Count, s2.Count);
        var b = new Seq.Builder();
        for (int i = 0; i < n; i++) b.AddRange(f.Call([s1[i], s2[i]], c));
        return b.ToSequence();
    }

    private static ISequence Apply(DynamicContext c, ISequence[] a)
    {
        var f = Function(a[0], AnyFn, c, "fn:apply");
        var arr = (XdmArray)Coercion.Coerce(a[1], AnyArray, c, "the array argument of fn:apply")[0];
        if (arr.Size != f.Arity)
            throw new XPathDynamicException("FOAP0001", $"fn:apply: the array has {arr.Size} members but the function has arity {f.Arity}");
        var args = new ISequence[arr.Size];
        for (int i = 0; i < args.Length; i++) args[i] = arr.Members[i];
        return f.Call(args, c);
    }
}
