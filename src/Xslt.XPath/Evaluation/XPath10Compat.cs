using Xslt.XPath.Ast;
using Xslt.XPath.Functions;
using Xslt.XPath.Parsing;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Evaluation;

/// <summary>
/// The XPath 1.0 compatibility rules (XPath 2.0 "backwards compatible behavior"), applied by the evaluator when
/// <see cref="StaticContext.XPath10Compatibility"/> is on: function argument conversion, general comparison,
/// and arithmetic / unary operand conversion.
/// </summary>
internal static class XPath10Compat
{
    // ------------------------------------------------------------------ number()

    internal static readonly XsDouble NaN = new(double.NaN);

    /// <summary>fn:number for one atomic value: casts to xs:double, NaN when the cast fails.</summary>
    internal static IAtomicValue Number(IAtomicValue a)
    {
        if (a is XsDouble) return a;
        try { return Atomics.Cast(a, XsType.Double); }
        catch (XPathException) { return NaN; }
    }

    /// <summary>
    /// Operand of arithmetic or unary +/-: the empty sequence becomes NaN, only the first item of a longer sequence is used,
    /// and strings, booleans and untyped values go through fn:number. Numeric and other (date, duration, ...) values are kept.
    /// </summary>
    internal static IAtomicValue ArithmeticOperand(ISequence s)
    {
        if (s.Count == 0) return NaN;
        var a = Atomics.AtomizeItem(s[0]);
        return a is XsString or XsBoolean or XsUntypedAtomic ? Number(a) : a;
    }

    // ------------------------------------------------------------------ function arguments

    // Parameter kinds, one letter per parameter ('-' = leave as is; missing letters = leave as is):
    //   A  single item or optional single item: only the first item is used
    //   S  xs:string?: first item; a non-string value goes through fn:string
    //   s  xs:string: like S, and the empty sequence becomes ""
    //   N  numeric?: first item; a non-numeric value goes through fn:number
    //   D  xs:double: like N, and the empty sequence becomes NaN
    private static readonly Dictionary<string, string> FnSignatures = new(StringComparer.Ordinal)
    {
        ["string"] = "A", ["number"] = "A", ["data"] = "-",
        ["string-length"] = "S", ["normalize-space"] = "S", ["upper-case"] = "S", ["lower-case"] = "S",
        ["substring"] = "sDD", ["substring-before"] = "SS", ["substring-after"] = "SS",
        ["contains"] = "SS", ["starts-with"] = "SS", ["ends-with"] = "SS",
        ["translate"] = "Sss", ["compare"] = "SS", ["codepoint-equal"] = "SS",
        ["string-to-codepoints"] = "S", ["matches"] = "Ss", ["replace"] = "Sss", ["tokenize"] = "Ss",
        ["string-join"] = "-s", ["normalize-unicode"] = "S",
        ["encode-for-uri"] = "S", ["iri-to-uri"] = "S", ["escape-html-uri"] = "S",
        ["doc"] = "S", ["doc-available"] = "S", ["resolve-uri"] = "SS",
        ["round"] = "N", ["floor"] = "N", ["ceiling"] = "N", ["abs"] = "N", ["round-half-to-even"] = "N",
        ["subsequence"] = "-DN",
        ["name"] = "A", ["local-name"] = "A", ["namespace-uri"] = "A", ["node-name"] = "A", ["root"] = "A",
        ["base-uri"] = "A", ["document-uri"] = "A", ["nilled"] = "A", ["lang"] = "SA", ["id"] = "-A", ["idref"] = "-A",
        ["index-of"] = "-A",
    };

    /// <summary>Converts the evaluated arguments of a call in place according to the compatibility function-conversion rules.</summary>
    internal static void ConvertArguments(QName name, ISequence[] args)
    {
        if (name.Namespace == FunctionLibrary.XsNamespace)
        {
            if (args.Length == 1) args[0] = ConvertArg('A', args[0]);
            return;
        }
        if (name.Namespace != FunctionLibrary.FnNamespace) return;
        if (name.Local == "concat")
        {
            for (int i = 0; i < args.Length; i++) args[i] = ConvertArg('A', args[i]);
            return;
        }
        if (!FnSignatures.TryGetValue(name.Local, out var sig)) return;
        for (int i = 0; i < args.Length && i < sig.Length; i++) args[i] = ConvertArg(sig[i], args[i]);
    }

    private static ISequence ConvertArg(char kind, ISequence arg)
    {
        if (kind == '-') return arg;
        int n = arg.Count;
        switch (kind)
        {
            case 'A':
                return n > 1 ? arg[0] : arg;
            case 'S' or 's':
                {
                    if (n == 0) return kind == 's' ? XsString.Empty : arg;
                    var item = arg[0];
                    if (item is INode) return item;
                    var a = (IAtomicValue)item;
                    return a is XsString or XsUntypedAtomic or XsAnyUri ? item : XsString.Of(a.StringValue);
                }
            default: // 'N' or 'D'
                {
                    if (n == 0) return kind == 'D' ? NaN : arg;
                    var a = Atomics.AtomizeItem(arg[0]);
                    return AtomicTypes.IsNumeric(a) ? a : Number(a);
                }
        }
    }

    // ------------------------------------------------------------------ general comparison

    private static BinaryOp ToValueOp(BinaryOp op) => op switch
    {
        BinaryOp.GenEq => BinaryOp.ValEq,
        BinaryOp.GenNe => BinaryOp.ValNe,
        BinaryOp.GenLt => BinaryOp.ValLt,
        BinaryOp.GenLe => BinaryOp.ValLe,
        BinaryOp.GenGt => BinaryOp.ValGt,
        _ => BinaryOp.ValGe,
    };

    private static bool IsSingleBoolean(ISequence s) => s.Count == 1 && s[0] is XsBoolean;

    private static bool IsRelational(BinaryOp valueOp) => valueOp is BinaryOp.ValLt or BinaryOp.ValLe or BinaryOp.ValGt or BinaryOp.ValGe;

    /// <summary>
    /// General comparison under XPath 1.0 rules: a single boolean operand converts the other operand to its effective boolean value;
    /// otherwise each pair is compared as numbers when either side is numeric (and always for the relational operators between
    /// strings, booleans and numbers), as booleans when either side is boolean, and as strings otherwise.
    /// </summary>
    internal static bool GeneralCompare(BinaryOp op, ISequence a, ISequence b)
    {
        var vop = ToValueOp(op);
        if (IsSingleBoolean(a) || IsSingleBoolean(b))
            return Atomics.ValueCompare(vop, XsBoolean.Of(Atomics.EffectiveBooleanValue(a)), XsBoolean.Of(Atomics.EffectiveBooleanValue(b)));
        int na = a.Count, nb = b.Count;
        if (na == 0 || nb == 0) return false;
        var bAtoms = new IAtomicValue[nb];
        for (int j = 0; j < nb; j++) bAtoms[j] = Atomics.AtomizeItem(b[j]);
        for (int i = 0; i < na; i++)
        {
            var x = Atomics.AtomizeItem(a[i]);
            for (int j = 0; j < nb; j++)
                if (Pair(vop, x, bAtoms[j])) return true;
        }
        return false;
    }

    private static bool Pair(BinaryOp vop, IAtomicValue x, IAtomicValue y)
    {
        bool nx = AtomicTypes.IsNumeric(x), ny = AtomicTypes.IsNumeric(y);
        if (nx || ny) return Atomics.ValueCompare(vop, Number(x), Number(y));
        bool bx = x is XsBoolean, by = y is XsBoolean;
        bool sx = x is XsString or XsUntypedAtomic, sy = y is XsString or XsUntypedAtomic;
        if (bx || by)
        {
            if ((bx || sx) && (by || sy))
                return Atomics.ValueCompare(vop, XsBoolean.Of(AtomicEbv(x)), XsBoolean.Of(AtomicEbv(y)));
        }
        else if (IsRelational(vop) && sx && sy)
        {
            return Atomics.ValueCompare(vop, Number(x), Number(y));
        }
        return Atomics.GeneralPair(vop, x, y);
    }

    private static bool AtomicEbv(IAtomicValue a) => a is XsBoolean b ? b.Value : a.StringValue.Length > 0;
}
