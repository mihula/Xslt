using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Functions;

/// <summary>
/// The XPath 2.0 function conversion rules (atomization, untypedAtomic to the expected type, numeric/URI promotion)
/// applied to one argument. All built-in functions go through these helpers.
/// </summary>
internal static class Conv
{
    public static XPathDynamicException TypeError(string fn, string msg) => new("XPTY0004", $"{fn}: {msg}");

    private static IAtomicValue? SingleAtom(ISequence arg, string fn)
    {
        if (Atomics.ContainsArray(arg)) arg = Atomics.AtomizeToSequence(arg);
        int n = arg.Count;
        if (n == 0) return null;
        if (n > 1) throw TypeError(fn, "a sequence of more than one item is not allowed as the argument");
        return Atomics.AtomizeItem(arg[0]);
    }

    // ---- xs:string

    private static string StringOf(IAtomicValue v, string fn) => v switch
    {
        XsString s => s.Value,
        XsUntypedAtomic u => u.Value,
        XsAnyUri a => a.Value,
        _ => throw TypeError(fn, $"expected xs:string but found {v.Type}"),
    };

    /// <summary>xs:string? parameter; null for the empty sequence.</summary>
    public static string? StringOpt(ISequence arg, string fn)
    {
        var a = SingleAtom(arg, fn);
        return a == null ? null : StringOf(a, fn);
    }

    public static string StringOrEmpty(ISequence arg, string fn) => StringOpt(arg, fn) ?? "";

    /// <summary>xs:string parameter (exactly one).</summary>
    public static string StringReq(ISequence arg, string fn) =>
        StringOpt(arg, fn) ?? throw TypeError(fn, "an empty sequence is not allowed as the argument");

    // ---- numerics

    public static double ToDouble(IAtomicValue v) => v switch
    {
        XsInteger i => i.Value,
        XsDecimal d => d.ToDouble(),
        XsFloat f => f.Value,
        XsDouble d => d.Value,
        XsBigInteger b => (double)b.Value,   // SEC12 (F7): an integer beyond 64 bits (xs:unsignedLong, parsed literals) converts like in Atomics
        _ => throw new InvalidOperationException(),
    };

    /// <summary>numeric? parameter: untypedAtomic becomes xs:double; other numeric types are kept.</summary>
    public static IAtomicValue? NumericOpt(ISequence arg, string fn)
    {
        var a = SingleAtom(arg, fn);
        if (a == null) return null;
        return NumericOf(a, fn);
    }

    public static IAtomicValue NumericOf(IAtomicValue a, string fn)
    {
        if (a is XsUntypedAtomic) return Atomics.Cast(a, XsType.Double);
        if (!AtomicTypes.IsNumeric(a)) throw TypeError(fn, $"expected a numeric value but found {a.Type}");
        return a;
    }

    /// <summary>xs:double? parameter (numeric promotion).</summary>
    public static double? DoubleOpt(ISequence arg, string fn)
    {
        var a = NumericOpt(arg, fn);
        return a == null ? null : ToDouble(a);
    }

    public static double DoubleReq(ISequence arg, string fn) =>
        DoubleOpt(arg, fn) ?? throw TypeError(fn, "an empty sequence is not allowed as the argument");

    /// <summary>xs:integer? parameter.</summary>
    public static long? IntegerOpt(ISequence arg, string fn)
    {
        var a = SingleAtom(arg, fn);
        if (a == null) return null;
        if (a is XsInteger i) return i.Value;
        if (a is XsUntypedAtomic) return ((XsInteger)Atomics.Cast(a, XsType.Integer)).Value;
        throw TypeError(fn, $"expected xs:integer but found {a.Type}");
    }

    public static long IntegerReq(ISequence arg, string fn) =>
        IntegerOpt(arg, fn) ?? throw TypeError(fn, "an empty sequence is not allowed as the argument");

    // ---- sequences

    /// <summary>xs:string* parameter.</summary>
    public static string[] Strings(ISequence arg, string fn)
    {
        int n = arg.Count;
        if (n == 0) return [];
        var r = new string[n];
        for (int i = 0; i < n; i++)
        {
            var item = arg[i];
            if (Atomics.IsTyped(item)) return StringsTyped(arg, fn);   // a typed node can atomize to several values (list types) or none
            r[i] = StringOf(Atomics.AtomizeItem(item), fn);
        }
        return r;
    }

    private static string[] StringsTyped(ISequence arg, string fn)
    {
        var values = Atomics.Atomize(arg);
        var r = new string[values.Length];
        for (int i = 0; i < r.Length; i++) r[i] = StringOf(values[i], fn);
        return r;
    }

    // ---- focus

    public static IItem ContextItem(DynamicContext c) => c.ContextItem ?? throw XPathEvaluator.NoContext();

    /// <summary>Optional node argument defaulting to the context item (which must then be a node).</summary>
    public static INode? NodeOrContext(DynamicContext c, ISequence[] args, string fn)
    {
        if (args.Length == 0)
            return ContextItem(c) as INode ?? throw TypeError(fn, "the context item is not a node");
        var a = args[0];
        if (a.Count == 0) return null;
        if (a.Count > 1) throw TypeError(fn, "a sequence of more than one item is not allowed as the argument");
        return a[0] as INode ?? throw TypeError(fn, "expected a node");
    }
}
